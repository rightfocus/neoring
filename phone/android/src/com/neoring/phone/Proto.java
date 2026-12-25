package com.neoring.phone;

import java.io.ByteArrayOutputStream;
import java.io.DataInputStream;
import java.io.IOException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.SocketTimeoutException;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.Arrays;
import java.util.List;
import javax.crypto.Cipher;
import javax.crypto.Mac;
import javax.crypto.SecretKeyFactory;
import javax.crypto.spec.IvParameterSpec;
import javax.crypto.spec.PBEKeySpec;
import javax.crypto.spec.SecretKeySpec;

/**
 * Связь с программой NeoRing Link. Код сопряжения по сети не передаётся: из него обе стороны получают ключи.
 * Запрос:  "NRL1" тип(1) iv(16) длина(4) AES-CBC(данные) HMAC-SHA256(всё предыдущее)
 * Ответ:   то же с типом|0x80, HMAC считается от iv запроса и ответа. "NRLX": код не подошёл.
 * Начало:   тип 8, ответ: одноразовое число(16) и адрес для интернета. Подпись следующего запроса в том же соединении начинается с этого числа,
 *           поэтому перехваченный запрос нельзя повторить.
 * Память:  4 список; 5 добавить, данные как у записи; 6 получить: уменьшить(1) имя.
 * Запись:  id(16) длина имени(2) имя звук.   Поиск по UDP: "NRLQ" nonce(16) -> "NRLA" HMAC("NRLA" nonce)
 */
final class Proto {
    static final int PORT = 47800;
    static final byte PING = 1, UPLOAD = 2, CONTROL = 3, LIST = 4, ADD = 5, GET = 6, SERVER = 7, HELLO = 8, SPACES = 9, CAMERA = 10, GROK = 11, MONEY = 12, WAIT = 13;
    /** Привязывает соединения к Wi-Fi, чтобы данные не ушли в мобильную сеть. */
    interface Net { void bind(Socket s) throws IOException; void bind(DatagramSocket s) throws IOException; }
    static volatile Net net;
    /** NeoRingLink старше 1.3: одноразовых чисел не знает, говорим с ней по-прежнему, но только дома. */
    private static final class OldPc extends IOException { }
    /** Компьютер на связи, но выполнить просьбу не смог. */
    static final class Refused extends IOException { Refused(String s) { super(s); } }
    static final class Item { String name, text; int size; long time; boolean image() { return !name.toLowerCase(java.util.Locale.ROOT).endsWith(".txt"); } }
    static final class BadCode extends IOException { BadCode() { super("Код не подошёл"); } }

    /** Адрес для интернета «узел:порт», который сообщил компьютер. Пусто: доступ через интернет выключен. null: ещё не спрашивали. */
    volatile String wan;
    /** Имя компьютера. Присылает NeoRingLink 1.6 и новее. */
    volatile String name;
    private final SecretKeySpec enc, mac;
    private static final SecureRandom RND = new SecureRandom();

    Proto(String code) throws GeneralSecurityException {
        byte[] k = SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256")
                .generateSecret(new PBEKeySpec(code.toCharArray(), ascii("NeoRingLink"), 100000, 512)).getEncoded();
        enc = new SecretKeySpec(k, 0, 32, "AES");
        mac = new SecretKeySpec(k, 32, 32, "HmacSHA256");
    }

    /** Приводит введённый код к 12 знакам или возвращает null. */
    static String cleanCode(String s) {
        s = s.toUpperCase(java.util.Locale.ROOT).replaceAll("[\\s-]", "");
        return s.matches("[A-HJ-NP-Z2-9]{12}") ? s : null;
    }
    private static byte[] ascii(String s) { return s.getBytes(StandardCharsets.US_ASCII); }
    static byte[] random16() { byte[] b = new byte[16]; RND.nextBytes(b); return b; }
    private byte[] sign(byte[]... parts) throws GeneralSecurityException {
        Mac m = Mac.getInstance("HmacSHA256");
        m.init(mac);
        for (byte[] p : parts) m.update(p);
        return m.doFinal();
    }

    void ping(InetSocketAddress to) throws IOException, GeneralSecurityException { byte[] a = exchange(to, PING, new byte[1]); if (a.length > 0 && a.length < 200) name = new String(a, StandardCharsets.UTF_8); }

    void upload(InetSocketAddress to, byte[] id, String name, byte[] audio) throws IOException, GeneralSecurityException {
        byte[] n = name.getBytes(StandardCharsets.UTF_8);
        exchange(to, UPLOAD, ByteBuffer.allocate(18 + n.length + audio.length).put(id).putShort((short) n.length).put(n).put(audio).array());
    }

    /** Кладёт картинку или промт в общую память. */
    void add(InetSocketAddress to, byte[] id, String name, byte[] data) throws IOException, GeneralSecurityException {
        byte[] n = name.getBytes(StandardCharsets.UTF_8);
        needNew(exchange(to, ADD, ByteBuffer.allocate(18 + n.length + data.length).put(id).putShort((short) n.length).put(n).put(data).array()));
    }
    List<Item> list(InetSocketAddress to) throws IOException, GeneralSecurityException {
        byte[] a = exchange(to, LIST, new byte[1]);
        needNew(a);
        ByteBuffer b = ByteBuffer.wrap(a, 1, a.length - 1);
        List<Item> l = new java.util.ArrayList<>();
        try { while (b.hasRemaining()) { Item i = new Item(); i.name = str(b); i.size = b.getInt(); i.time = b.getLong(); i.text = str(b); l.add(i); } }
        catch (RuntimeException e) { throw new IOException("Компьютер ответил непонятно"); }
        return l;
    }
    byte[] get(InetSocketAddress to, String name, boolean small) throws IOException, GeneralSecurityException {
        byte[] n = name.getBytes(StandardCharsets.UTF_8);
        return exchange(to, GET, ByteBuffer.allocate(1 + n.length).put((byte) (small ? 1 : 0)).put(n).array());
    }
    /** Действия на сервере. Выполняет их компьютер, пароля у телефона нет. */
    byte[] server(InetSocketAddress to, int op, boolean flag, String... args) throws IOException, GeneralSecurityException {
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        o.write(op);
        for (String s : args) { byte[] b = s.getBytes(StandardCharsets.UTF_8); if (b.length > 60000) throw new Refused("Компьютер не примет такую длинную команду"); o.write(b.length >> 8); o.write(b.length); o.write(b); }
        o.write(flag ? 1 : 0);
        byte[] a = exchange(to, SERVER, o.toByteArray());
        needNew(a);
        return Arrays.copyOfRange(a, 1, a.length);
    }
    byte[] spaces(InetSocketAddress to, byte[] q) throws IOException, GeneralSecurityException { byte[] a = exchange(to, SPACES, q); needNew(a); return a; }
    byte[] grok(InetSocketAddress to, byte[] q) throws IOException, GeneralSecurityException { byte[] a = exchange(to, GROK, q); needNew(a); return a; }
    byte[] money(InetSocketAddress to, byte[] q) throws IOException, GeneralSecurityException { byte[] a = exchange(to, MONEY, q); needNew(a); return a; }
    static String str(ByteBuffer b) { byte[] s = new byte[b.getShort() & 0xFFFF]; b.get(s); return new String(s, StandardCharsets.UTF_8); }
    // Прежняя NeoRingLink отвечает на незнакомый запрос пустым «OK»: нельзя принять это за успех.
    private static void needNew(byte[] a) throws IOException { if (a.length == 0) throw new Refused("Компьютеру нужна новая версия NeoRingLink"); }

    private byte[] exchange(InetSocketAddress to, byte type, byte[] data) throws IOException, GeneralSecurityException {
        try (Socket s = new Socket()) { return talk(s, to, type, random16(), data, false); }
        catch (OldPc e) { try (Socket s = new Socket()) { return talk(s, to, type, random16(), data, true); } }
    }
    static boolean local(InetAddress a) { return a.isSiteLocalAddress() || a.isLinkLocalAddress() || a.isLoopbackAddress(); }

    /** Соединяется, получает одноразовое число и отправляет запрос. Возвращает то, что компьютер добавил после "OK". */
    private byte[] talk(Socket s, InetSocketAddress to, byte type, byte[] iv, byte[] data, boolean old) throws IOException, GeneralSecurityException {
        if (to.getAddress() == null) throw new IOException("Адрес не найден");
        boolean near = local(to.getAddress());
        if (near && net != null) net.bind(s);
        s.connect(to, near ? 2500 : 6000);
        s.setTcpNoDelay(true);
        s.setSoTimeout(near ? 5000 : 12000);
        if (old) { wan = ""; s.setSoTimeout(type == SERVER ? 90000 : 20000); return send(s, type, iv, data, new byte[0]); }
        byte[] hello = send(s, HELLO, random16(), new byte[1], new byte[0]);
        if (hello.length == 0 && near) throw new OldPc(); // ответ подписан, подделать его нельзя
        if (hello.length < 16) throw new Refused("Компьютеру нужна новая версия NeoRingLink");
        wan = new String(hello, 16, hello.length - 16, StandardCharsets.UTF_8);
        s.setSoTimeout(type == SERVER ? 90000 : near ? 20000 : 60000); // действие на сервере идёт до минуты
        return send(s, type, iv, data, Arrays.copyOf(hello, 16));
    }
    private byte[] send(Socket s, byte type, byte[] iv, byte[] data, byte[] once) throws IOException, GeneralSecurityException {
        Cipher c = Cipher.getInstance("AES/CBC/PKCS5Padding");
        c.init(Cipher.ENCRYPT_MODE, enc, new IvParameterSpec(iv));
        byte[] body = c.doFinal(data);
        byte[] head = ByteBuffer.allocate(25).put(ascii("NRL1")).put(type).put(iv).putInt(body.length).array();
        ByteArrayOutputStream out = new ByteArrayOutputStream(head.length + body.length + 32);
        out.write(head); out.write(body); out.write(sign(once, head, body));
        out.writeTo(s.getOutputStream());
        s.getOutputStream().flush();

        DataInputStream in = new DataInputStream(s.getInputStream());
        byte[] magic = new byte[4];
        in.readFully(magic);
        if (Arrays.equals(magic, ascii("NRLX"))) throw new BadCode();
        byte[] rest = new byte[21];
        in.readFully(rest);
        byte[] rh = ByteBuffer.allocate(25).put(magic).put(rest).array();
        int len = ByteBuffer.wrap(rh, 21, 4).getInt();
        if (len < 16 || len > 64 << 20) throw new IOException("Компьютер ответил непонятно");
        byte[] rb = new byte[len], rm = new byte[32];
        in.readFully(rb);
        in.readFully(rm);
        if (!MessageDigest.isEqual(rm, sign(iv, rh, rb)) || rh[4] != (byte) (type | 0x80)) throw new BadCode();
        c.init(Cipher.DECRYPT_MODE, enc, new IvParameterSpec(rh, 5, 16));
        byte[] answer = c.doFinal(rb);
        if (answer.length < 2 || answer[0] != 'O' || answer[1] != 'K')
            throw new Refused("Компьютер отказал: " + new String(answer, StandardCharsets.UTF_8).replaceFirst("^ERR ", ""));
        return Arrays.copyOfRange(answer, 2, answer.length);
    }

    /** Открывает канал управления мышью. */
    Channel control(InetSocketAddress to) throws IOException, GeneralSecurityException {
        try { return channel(to, CONTROL, false, 5000); } catch (OldPc e) { return channel(to, CONTROL, true, 5000); }
    }
    /** Соединение, по которому компьютер может попросить включить камеру. Раз в минуту он проверяет связь. */
    Channel wait(InetSocketAddress to) throws IOException, GeneralSecurityException { return channel(to, WAIT, false, 130_000); }
    private Channel channel(InetSocketAddress to, byte type, boolean old, int silence) throws IOException, GeneralSecurityException {
        Socket s = new Socket();
        try {
            byte[] iv = random16(), nonce = talk(s, to, type, iv, new byte[1], old);
            if (nonce.length != 16) throw new IOException("Компьютеру нужна новая версия NeoRingLink");
            s.setSoTimeout(silence);
            return new Channel(s, sign(ascii("c-enc"), iv, nonce), sign(ascii("c-mac"), iv, nonce), sign(ascii("s-enc"), iv, nonce), sign(ascii("s-mac"), iv, nonce));
        } catch (IOException | GeneralSecurityException | RuntimeException e) { s.close(); throw e; }
    }

    /** Открывает канал для кадров камеры. */
    Video camera(InetSocketAddress to, boolean web) throws IOException, GeneralSecurityException {
        Socket s = new Socket();
        try {
            byte[] iv = random16(), nonce;
            try { nonce = talk(s, to, CAMERA, iv, new byte[]{(byte) (web ? 2 : 0)}, false); } catch (OldPc e) { nonce = new byte[0]; }
            if (nonce.length != 16) throw new IOException("Компьютеру нужна новая версия NeoRingLink");
            s.setSoTimeout(8000);
            return new Video(s, sign(ascii("v-enc"), iv, nonce), sign(ascii("v-mac"), iv, nonce), sign(ascii("v-ack"), iv, nonce));
        } catch (IOException | GeneralSecurityException | RuntimeException e) { s.close(); throw e; }
    }
    /** Кадр: длина(4) iv(16) AES-CBC(JPEG) подпись(32). Ответ: 1 «дальше» или 2 «выключи», подпись(16). Номер кадра входит в подпись. */
    static final class Video implements java.io.Closeable {
        private final Socket s;
        private final DataInputStream in;
        private final SecretKeySpec key;
        private final Mac mac, ack;
        private long n;
        Video(Socket s, byte[] e, byte[] m, byte[] a) throws IOException, GeneralSecurityException { this.s = s; in = new DataInputStream(s.getInputStream()); key = new SecretKeySpec(e, "AES"); mac = Channel.mac(m); ack = Channel.mac(a); }
        /** Отправляет кадр и ждёт ответа. false: на компьютере закрыли окно. */
        boolean send(byte[] jpeg) throws IOException, GeneralSecurityException {
            byte[] iv = random16(), num = Channel.num(n++);
            Cipher c = Cipher.getInstance("AES/CBC/PKCS5Padding");
            c.init(Cipher.ENCRYPT_MODE, key, new IvParameterSpec(iv));
            byte[] d = c.doFinal(jpeg), h = ByteBuffer.allocate(4).putInt(d.length).array();
            mac.update(num); mac.update(h); mac.update(iv); mac.update(d);
            s.getOutputStream().write(ByteBuffer.allocate(52 + d.length).put(h).put(iv).put(d).put(mac.doFinal()).array());
            byte[] a = new byte[17];
            in.readFully(a);
            ack.update(num); ack.update(a[0]);
            if (!MessageDigest.isEqual(Arrays.copyOf(ack.doFinal(), 16), Arrays.copyOfRange(a, 1, 17))) throw new IOException("bad answer");
            return a[0] == 1;
        }
        @Override public void close() { try { s.close(); } catch (IOException ignored) { } }
    }

    /** Короткие сообщения с ключами на один сеанс. Кадр: длина(2) шифртекст подпись(16), номер кадра входит в подпись. */
    static final class Channel implements java.io.Closeable {
        private final Socket s;
        private final DataInputStream in;
        private final Mac outEnc, outMac, inEnc, inMac;
        private long outN, inN;
        Channel(Socket s, byte[] oe, byte[] om, byte[] ie, byte[] im) throws IOException, GeneralSecurityException {
            this.s = s; in = new DataInputStream(s.getInputStream());
            outEnc = mac(oe); outMac = mac(om); inEnc = mac(ie); inMac = mac(im);
        }
        private static Mac mac(byte[] k) throws GeneralSecurityException { Mac m = Mac.getInstance("HmacSHA256"); m.init(new SecretKeySpec(k, "HmacSHA256")); return m; }
        private static byte[] num(long n) { return ByteBuffer.allocate(8).putLong(n).array(); }
        private static void mask(Mac k, long n, byte[] d) {
            for (int o = 0; o < d.length; o += 32) {
                k.update(num(n)); k.update((byte) (o / 32));
                byte[] p = k.doFinal();
                for (int i = 0; i < 32 && o + i < d.length; i++) d[o + i] ^= p[i];
            }
        }
        private static byte[] tag(Mac k, long n, byte[] h, byte[] d) { k.update(num(n)); k.update(h); k.update(d); return Arrays.copyOf(k.doFinal(), 16); }
        /** Вызывать только из одного потока. Сообщение до 4096 байт. */
        void write(byte[] p) throws IOException {
            byte[] d = p.clone(), h = {(byte) (d.length >> 8), (byte) d.length};
            mask(outEnc, outN, d);
            s.getOutputStream().write(ByteBuffer.allocate(18 + d.length).put(h).put(d).put(tag(outMac, outN++, h, d)).array());
        }
        byte[] read() throws IOException {
            byte[] h = new byte[2];
            in.readFully(h);
            byte[] d = new byte[(h[0] & 255) << 8 | h[1] & 255], m = new byte[16];
            in.readFully(d); in.readFully(m);
            if (d.length == 0 || !MessageDigest.isEqual(m, tag(inMac, inN, h, d))) throw new IOException("Повреждённое сообщение");
            mask(inEnc, inN++, d);
            return d;
        }
        @Override public void close() throws IOException { s.close(); }
    }

    /** Ищет в сети компьютер с тем же кодом. Возвращает null, если никто не ответил. */
    InetAddress find(List<InetAddress> broadcast) throws IOException, GeneralSecurityException {
        byte[] nonce = random16(), good = sign(ascii("NRLA"), nonce);
        byte[] q = ByteBuffer.allocate(20).put(ascii("NRLQ")).put(nonce).array();
        try (DatagramSocket s = new DatagramSocket()) {
            if (net != null) net.bind(s);
            s.setBroadcast(true);
            s.setSoTimeout(600);
            for (int i = 0; i < 3; i++) {
                for (InetAddress a : broadcast)
                    try { s.send(new DatagramPacket(q, q.length, a, PORT)); } catch (IOException ignored) { }
                long end = System.nanoTime() + 600_000_000L;
                while (System.nanoTime() < end) {
                    DatagramPacket p = new DatagramPacket(new byte[64], 64);
                    try { s.receive(p); } catch (SocketTimeoutException e) { break; }
                    if (p.getLength() == 36 && MessageDigest.isEqual(good, Arrays.copyOfRange(p.getData(), 4, 36))) return p.getAddress();
                }
            }
        }
        return null;
    }
}
