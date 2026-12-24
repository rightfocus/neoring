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
 * Запись:  id(16) длина имени(2) имя звук.   Поиск по UDP: "NRLQ" nonce(16) -> "NRLA" HMAC("NRLA" nonce)
 */
final class Proto {
    static final int PORT = 47800;
    static final byte PING = 1, UPLOAD = 2, CONTROL = 3;
    static final class BadCode extends IOException { BadCode() { super("Код не подошёл"); } }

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

    void ping(InetAddress to) throws IOException, GeneralSecurityException { exchange(to, PING, new byte[1]); }

    void upload(InetAddress to, byte[] id, String name, byte[] audio) throws IOException, GeneralSecurityException {
        byte[] n = name.getBytes(StandardCharsets.UTF_8);
        exchange(to, UPLOAD, ByteBuffer.allocate(18 + n.length + audio.length).put(id).putShort((short) n.length).put(n).put(audio).array());
    }

    private void exchange(InetAddress to, byte type, byte[] data) throws IOException, GeneralSecurityException {
        try (Socket s = new Socket()) { talk(s, to, type, random16(), data); }
    }

    /** Один запрос и ответ. Возвращает то, что компьютер добавил после "OK". */
    private byte[] talk(Socket s, InetAddress to, byte type, byte[] iv, byte[] data) throws IOException, GeneralSecurityException {
        Cipher c = Cipher.getInstance("AES/CBC/PKCS5Padding");
        c.init(Cipher.ENCRYPT_MODE, enc, new IvParameterSpec(iv));
        byte[] body = c.doFinal(data);
        byte[] head = ByteBuffer.allocate(25).put(ascii("NRL1")).put(type).put(iv).putInt(body.length).array();
        s.connect(new InetSocketAddress(to, PORT), 2500);
        s.setSoTimeout(20000);
        ByteArrayOutputStream out = new ByteArrayOutputStream(head.length + body.length + 32);
        out.write(head); out.write(body); out.write(sign(head, body));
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
        if (len < 16 || len > 65536) throw new IOException("Компьютер ответил непонятно");
        byte[] rb = new byte[len], rm = new byte[32];
        in.readFully(rb);
        in.readFully(rm);
        if (!MessageDigest.isEqual(rm, sign(iv, rh, rb)) || rh[4] != (byte) (type | 0x80)) throw new BadCode();
        c.init(Cipher.DECRYPT_MODE, enc, new IvParameterSpec(rh, 5, 16));
        byte[] answer = c.doFinal(rb);
        if (answer.length < 2 || answer[0] != 'O' || answer[1] != 'K')
            throw new IOException("Компьютер отказал: " + new String(answer, StandardCharsets.UTF_8).replaceFirst("^ERR ", ""));
        return Arrays.copyOfRange(answer, 2, answer.length);
    }

    /** Открывает канал управления мышью. */
    Channel control(InetAddress to) throws IOException, GeneralSecurityException {
        Socket s = new Socket();
        try {
            byte[] iv = random16(), nonce = talk(s, to, CONTROL, iv, new byte[1]);
            if (nonce.length != 16) throw new IOException("Компьютеру нужна новая версия NeoRingLink");
            s.setTcpNoDelay(true);
            s.setSoTimeout(5000);
            return new Channel(s, sign(ascii("c-enc"), iv, nonce), sign(ascii("c-mac"), iv, nonce), sign(ascii("s-enc"), iv, nonce), sign(ascii("s-mac"), iv, nonce));
        } catch (IOException | GeneralSecurityException | RuntimeException e) { s.close(); throw e; }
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
