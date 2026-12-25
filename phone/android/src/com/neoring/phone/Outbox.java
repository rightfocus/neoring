package com.neoring.phone;

import android.app.job.JobInfo;
import android.app.job.JobScheduler;
import android.content.ComponentName;
import android.content.Context;
import android.content.SharedPreferences;
import java.io.File;
import java.io.IOException;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.nio.file.Files;
import java.security.GeneralSecurityException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/** Очередь записей. Файл удаляется с телефона только после подтверждения от компьютера. */
final class Outbox {
    private static final Object LOCK = new Object();
    private static Proto proto;
    private static String protoCode;

    static SharedPreferences prefs(Context c) { return c.getSharedPreferences("link", Context.MODE_PRIVATE); }
    /** Показывать ли неоновые рамки: общая настройка кольца и пульта. */
    static boolean frame(Context c) { return prefs(c).getBoolean("frame", true); }
    static void frame(Context c, boolean on) { prefs(c).edit().putBoolean("frame", on).apply(); }
    static String code(Context c) { return prefs(c).getString("code", ""); }
    static File dir(Context c) { File d = new File(c.getFilesDir(), "outbox"); d.mkdirs(); return d; }
    static File[] waiting(Context c) {
        File[] f = dir(c).listFiles((d, n) -> !n.endsWith(".tmp"));
        if (f == null) return new File[0];
        Arrays.sort(f);
        return f;
    }

    /** Отправляет всё накопленное. Возвращает null при успехе или понятную причину неудачи. Не вызывать из главного потока. */
    static String flush(Context c) {
        synchronized (LOCK) {
            String code = code(c);
            if (code.isEmpty()) return "Компьютер ещё не подключён";
            try {
                InetSocketAddress pc = connect(c, code);
                if (pc == null) return "Компьютер не найден в сети";
                for (File f : waiting(c)) {
                    // Имя файла: <id из 32 знаков>_<дата>.m4a, сортировка по времени не важна.
                    String n = f.getName();
                    byte[] id = new byte[16];
                    for (int i = 0; i < 16; i++) id[i] = (byte) Integer.parseInt(n.substring(i * 2, i * 2 + 2), 16);
                    byte[] data = Files.readAllBytes(f.toPath());
                    if (n.endsWith(".m4a")) proto.upload(pc, id, n.substring(33), data); else proto.add(pc, id, n.substring(33), data);
                    if (!f.delete()) throw new IOException("Не удалось убрать отправленную запись");
                }
                return null;
            } catch (Proto.BadCode e) {
                return "Код не подошёл, проверьте его в разделе «Связь»";
            } catch (IOException e) {
                return e.getMessage() != null && e.getMessage().startsWith("Компьютер") ? e.getMessage() : "Нет связи с компьютером";
            } catch (GeneralSecurityException e) {
                return "Ошибка шифрования: " + e.getMessage();
            }
        }
    }

    /** Кладёт содержимое в очередь для общей памяти. ext: .png, .jpg или .txt */
    static void remember(Context c, byte[] data, String ext) throws IOException {
        if (data.length > 60 << 20) throw new IOException("Файл больше 60 МБ");
        StringBuilder id = new StringBuilder();
        for (byte b : Proto.random16()) id.append(String.format("%02x", b));
        File to = new File(dir(c), id + "_" + new java.text.SimpleDateFormat("yyyy-MM-dd HH-mm-ss", java.util.Locale.ROOT).format(new java.util.Date()) + ext), tmp = new File(to.getPath() + ".tmp");
        Files.write(tmp.toPath(), data);
        if (!tmp.renameTo(to)) throw new IOException("Не удалось сохранить на телефоне");
        retryLater(c);
    }
    static final class Link { Proto proto; InetSocketAddress pc; }
    static Link link(Context c) throws IOException, GeneralSecurityException {
        synchronized (LOCK) {
            String code = code(c);
            if (code.isEmpty()) throw new IOException("Компьютер ещё не подключён");
            Link l = new Link();
            l.pc = connect(c, code); l.proto = proto;
            if (l.pc == null) throw new IOException("Компьютер не найден в сети");
            return l;
        }
    }
    static String why(Exception e) {
        if (e instanceof Proto.BadCode) return "Код не подошёл, проверьте его в разделе «Связь»";
        return e.getMessage() != null && e.getMessage().startsWith("Компьютер") ? e.getMessage() : "Нет связи с компьютером";
    }

    /** Канал управления компьютером. Бросает IOException с понятным текстом. */
    static Proto.Channel control(Context c) throws IOException, GeneralSecurityException {
        synchronized (LOCK) {
            String code = code(c);
            if (code.isEmpty()) throw new IOException("Компьютер ещё не подключён");
            InetSocketAddress pc = connect(c, code);
            if (pc == null) throw new IOException("Компьютер не найден в сети");
            return proto.control(pc);
        }
    }

    /** Последняя удачная связь шла через интернет. */
    static volatile boolean far;
    private static long farUntil, farNet;

    private static InetSocketAddress address(String a) throws IOException {
        int i = a.lastIndexOf(':');
        int port = Proto.PORT;
        if (i > 0 && a.indexOf(':') == i) try { port = Integer.parseInt(a.substring(i + 1)); a = a.substring(0, i); } catch (NumberFormatException e) { throw new IOException("Компьютер: проверьте адрес"); }
        if (port < 1 || port > 65535) throw new IOException("Компьютер: проверьте адрес");
        return new InetSocketAddress(InetAddress.getByName(a), port);
    }
    private static InetSocketAddress connect(Context c, String code) throws IOException, GeneralSecurityException {
        long wifi = Wifi.use(c);
        if (!code.equals(protoCode)) { proto = new Proto(code); protoCode = code; }
        SharedPreferences p = prefs(c);
        String wan = p.getString("wan", "");
        // Дома связь прямая. Без Wi-Fi, или если в этой же сети недавно помог только интернет, начинаем с него.
        boolean first = !wan.isEmpty() && (wifi == 0 || wifi == farNet && android.os.SystemClock.elapsedRealtime() < farUntil);
        Proto.BadCode[] bad = {null};
        InetSocketAddress r = first ? internet(p, wan, wifi, bad) : null;
        if (r == null) r = near(p, bad);
        if (r == null && !first && !wan.isEmpty()) r = internet(p, wan, wifi, bad);
        if (r == null && bad[0] != null) throw bad[0];
        if (r != null && proto.wan != null && !proto.wan.equals(wan)) p.edit().putString("wan", proto.wan).apply();
        if (r != null) Devices.met(c, code, proto.name);
        return r;
    }
    /** Переключает на другой компьютер. Ждёт конца текущего обмена, поэтому не из главного потока. */
    static void use(Context c, Devices.Pc d) { synchronized (LOCK) { farUntil = 0; Devices.use(c, d); } }
    static void forget(Context c, String code) { synchronized (LOCK) { Devices.remove(c, code); } }
    /** Отвечает ли компьютер, который сейчас не выбран. Ничего не меняет. */
    static boolean online(Context c, Devices.Pc d) throws GeneralSecurityException {
        Wifi.use(c);
        Proto p = new Proto(d.code);
        for (String a : new String[]{d.last, d.address, d.wan}) {
            if (a.isEmpty()) continue;
            try { p.ping(address(a)); return true; } catch (IOException ignored) { }
        }
        try { InetAddress f = p.find(broadcasts()); if (f != null) { p.ping(new InetSocketAddress(f, Proto.PORT)); return true; } } catch (IOException ignored) { }
        return false;
    }
    private static InetSocketAddress internet(SharedPreferences p, String wan, long wifi, Proto.BadCode[] bad) throws GeneralSecurityException {
        try {
            InetSocketAddress to = address(wan);
            proto.ping(to);
            far = true; farNet = wifi; farUntil = android.os.SystemClock.elapsedRealtime() + 300_000;
            return to;
        } catch (Proto.BadCode e) { bad[0] = e; } catch (IOException ignored) { }
        return null;
    }
    private static InetSocketAddress near(SharedPreferences p, Proto.BadCode[] bad) throws IOException, GeneralSecurityException {
        String last = p.getString("last", ""), typed = p.getString("address", "");
        for (String a : last.equals(typed) ? new String[]{last} : new String[]{last, typed}) {
            if (a.isEmpty()) continue;
            try {
                InetSocketAddress to = address(a);
                proto.ping(to);
                far = !Proto.local(to.getAddress());
                p.edit().putString("last", a).apply();
                return to;
            }
            catch (Proto.BadCode e) { bad[0] = e; }
            catch (Proto.Refused e) { throw e; } // компьютер найден, но версия старая
            catch (IOException ignored) { }
        }
        InetAddress found = proto.find(broadcasts());
        if (found == null) return null;
        InetSocketAddress to = new InetSocketAddress(found, Proto.PORT);
        proto.ping(to);
        far = false;
        p.edit().putString("last", found.getHostAddress()).apply();
        return to;
    }
    private static List<InetAddress> broadcasts() throws IOException {
        List<InetAddress> l = new ArrayList<>();
        for (NetworkInterface n : Collections.list(NetworkInterface.getNetworkInterfaces())) {
            if (!n.isUp() || n.isLoopback()) continue;
            for (InterfaceAddress a : n.getInterfaceAddresses())
                if (a.getAddress() instanceof Inet4Address && a.getBroadcast() != null) l.add(a.getBroadcast());
        }
        l.add(InetAddress.getByName("255.255.255.255"));
        return l;
    }

    /** Повторять отправку в фоне, пока очередь не опустеет. */
    static void retryLater(Context c) {
        if (waiting(c).length == 0) return;
        JobScheduler jobs = c.getSystemService(JobScheduler.class);
        // Срочная попытка: наш поток система может заморозить, как только закроется окно.
        if (android.os.Build.VERSION.SDK_INT >= 31)
            jobs.schedule(new JobInfo.Builder(2, new ComponentName(c, SendJob.class)).setRequiredNetworkType(JobInfo.NETWORK_TYPE_ANY).setExpedited(true).build());
        jobs.schedule(new JobInfo.Builder(1, new ComponentName(c, SendJob.class))
                .setRequiredNetworkType(prefs(c).getString("wan", "").isEmpty() ? JobInfo.NETWORK_TYPE_UNMETERED : JobInfo.NETWORK_TYPE_ANY).setPersisted(true)
                .setBackoffCriteria(60_000, JobInfo.BACKOFF_POLICY_LINEAR).build());
    }
}
