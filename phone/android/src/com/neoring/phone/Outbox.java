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
                InetAddress pc = connect(c, code);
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
    static final class Link { Proto proto; InetAddress pc; }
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
            InetAddress pc = connect(c, code);
            if (pc == null) throw new IOException("Компьютер не найден в сети");
            return proto.control(pc);
        }
    }

    private static InetAddress connect(Context c, String code) throws IOException, GeneralSecurityException {
        Wifi.use(c);
        if (!code.equals(protoCode)) { proto = new Proto(code); protoCode = code; }
        SharedPreferences p = prefs(c);
        Proto.BadCode bad = null;
        for (String a : new String[]{p.getString("last", ""), p.getString("address", "")}) {
            if (a.isEmpty()) continue;
            InetAddress to = InetAddress.getByName(a);
            try { proto.ping(to); p.edit().putString("last", a).apply(); return to; }
            catch (Proto.BadCode e) { bad = e; }
            catch (IOException ignored) { }
        }
        InetAddress found = proto.find(broadcasts());
        if (found != null) { proto.ping(found); p.edit().putString("last", found.getHostAddress()).apply(); return found; }
        if (bad != null) throw bad;
        return null;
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
        c.getSystemService(JobScheduler.class).schedule(new JobInfo.Builder(1, new ComponentName(c, SendJob.class))
                .setRequiredNetworkType(JobInfo.NETWORK_TYPE_UNMETERED).setPersisted(true)
                .setBackoffCriteria(60_000, JobInfo.BACKOFF_POLICY_LINEAR).build());
    }
}
