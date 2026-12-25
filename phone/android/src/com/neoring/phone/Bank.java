package com.neoring.phone;

import android.app.job.JobInfo;
import android.app.job.JobParameters;
import android.app.job.JobScheduler;
import android.app.job.JobService;
import android.content.ComponentName;
import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.KeyStore;
import java.security.MessageDigest;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Date;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * Траты из monobank по личному токену (https://api.monobank.ua/docs). Только чтение выписки: переводов здесь нет.
 * Токен зашифрован ключом, который не покидает телефон, и уходит только банку. Банк отвечает не чаще раза в минуту.
 */
public class Bank extends JobService {
    static final String BASE = "https://api.monobank.ua";
    static final int PAUSE = 61_000;
    private static final Object LOCK = new Object();
    static final class Account { String id, name; boolean use; }
    /** Токен не подошёл: повторять бесполезно. */
    static final class Denied extends IOException { Denied() { super("Банк не принял токен. Получите новый и подключите ещё раз"); } }

    // ---- Токен ----
    private static SecretKey key(boolean make) throws GeneralSecurityException, IOException {
        KeyStore k = KeyStore.getInstance("AndroidKeyStore");
        k.load(null);
        SecretKey s = (SecretKey) k.getKey("neoring-mono", null);
        if (s != null || !make) return s;
        KeyGenerator g = KeyGenerator.getInstance("AES", "AndroidKeyStore");
        g.init(new KeyGenParameterSpec.Builder("neoring-mono", KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT).setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return g.generateKey();
    }
    private static SharedPreferences prefs(Context c) { return c.getSharedPreferences("bank", Context.MODE_PRIVATE); }
    static boolean on(Context c) { return prefs(c).contains("token"); }
    private static String token(Context c) throws GeneralSecurityException, IOException {
        byte[] d = Base64.decode(prefs(c).getString("token", ""), Base64.NO_WRAP);
        SecretKey k = key(false);
        if (d.length < 13 || k == null) throw new Denied();
        Cipher x = Cipher.getInstance("AES/GCM/NoPadding");
        x.init(Cipher.DECRYPT_MODE, k, new GCMParameterSpec(128, d, 0, 12));
        return new String(x.doFinal(d, 12, d.length - 12), StandardCharsets.UTF_8);
    }

    // ---- Банк ----
    private static String get(String path, String token) throws IOException {
        HttpURLConnection h = (HttpURLConnection) new URL(BASE + path).openConnection();
        try {
            h.setConnectTimeout(15000); h.setReadTimeout(20000); h.setInstanceFollowRedirects(false); // токен не должен уйти по чужому адресу
            h.setRequestProperty("X-Token", token); h.setRequestProperty("User-Agent", "NeoRing");
            int r = h.getResponseCode();
            if (r == 401 || r == 403) throw new Denied();
            if (r == 429) throw new IOException("Банк просит подождать минуту");
            if (r != 200) throw new IOException("Банк ответил ошибкой " + r);
            ByteArrayOutputStream o = new ByteArrayOutputStream();
            try (InputStream in = h.getInputStream()) { byte[] b = new byte[16384]; for (int n; (n = in.read(b)) > 0; ) { o.write(b, 0, n); if (o.size() > 8 << 20) throw new IOException("Банк прислал слишком длинный ответ"); } }
            return new String(o.toByteArray(), StandardCharsets.UTF_8);
        } finally { h.disconnect(); }
    }
    /** Проверяет токен и возвращает гривневые счета. Токен пока не сохраняется. */
    static List<Account> accounts(String token, Set<String> own) throws IOException {
        try {
            JSONObject o = new JSONObject(get("/personal/client-info", token));
            List<Account> l = new ArrayList<>();
            JSONArray a = o.optJSONArray("accounts"), jars = o.optJSONArray("jars");
            for (int i = 0; a != null && i < a.length(); i++) {
                JSONObject x = a.getJSONObject(i);
                if (!x.optString("iban").isEmpty()) own.add(x.optString("iban"));
                if (x.optInt("currencyCode") != 980) continue;
                Account n = new Account();
                n.id = x.getString("id");
                JSONArray pan = x.optJSONArray("maskedPan");
                String type = x.optString("type"), last = pan != null && pan.length() > 0 ? pan.getString(0) : "";
                n.name = (type.equals("fop") ? "Счёт ФОП" : type.equals("white") ? "Белая карта" : type.equals("black") ? "Чёрная карта" : type.equals("platinum") ? "Платиновая карта" : type.equals("eAid") ? "єПідтримка" : "Карта " + type) + (last.length() >= 4 ? " ··" + last.substring(last.length() - 4) : "");
                n.use = !type.equals("fop");
                l.add(n);
            }
            for (int i = 0; jars != null && i < jars.length(); i++) { String t = jars.getJSONObject(i).optString("title").trim(); if (t.length() > 2) own.add("jar:" + t); }
            return l;
        } catch (JSONException e) { throw new IOException("Банк ответил непонятно"); }
    }
    static void connect(Context c, String token, List<Account> use, Set<String> own, boolean income) throws GeneralSecurityException, IOException {
        Cipher x = Cipher.getInstance("AES/GCM/NoPadding");
        x.init(Cipher.ENCRYPT_MODE, key(true));
        byte[] e = x.doFinal(token.getBytes(StandardCharsets.UTF_8)), iv = x.getIV(), all = Arrays.copyOf(iv, iv.length + e.length);
        System.arraycopy(e, 0, all, iv.length, e.length);
        {
            Set<String> ids = new HashSet<>();
            long now = System.currentTimeMillis() / 1000;
            SharedPreferences was = prefs(c);
            java.util.Map<String, Long> from = new java.util.HashMap<>(), at = new java.util.HashMap<>();
            for (Account a : use) { from.put(a.id, was.getLong("from:" + a.id, now)); at.put(a.id, was.getLong("at:" + a.id, now)); } // новый токен вместо отозванного: перерыв не теряем
            SharedPreferences.Editor p = was.edit().clear().putLong("asked", was.getLong("asked", 0)).putString("token", Base64.encodeToString(all, Base64.NO_WRAP)).putStringSet("own", own).putBoolean("income", income).putLong("start", now);
            for (Account a : use) { ids.add(a.id); p.putLong("from:" + a.id, from.get(a.id)).putLong("at:" + a.id, at.get(a.id)); }
            p.putStringSet("accounts", ids).apply();
        }
        schedule(c);
    }
    static void disconnect(Context c) {
        c.getSystemService(JobScheduler.class).cancel(4);
        prefs(c).edit().clear().apply();
        try { KeyStore k = KeyStore.getInstance("AndroidKeyStore"); k.load(null); k.deleteEntry("neoring-mono"); } catch (GeneralSecurityException | IOException ignored) { }
    }
    static boolean denied(Context c) { return prefs(c).getBoolean("denied", false); }
    static String status(Context c) {
        SharedPreferences p = prefs(c);
        String e = p.getString("error", "");
        long t = p.getLong("done", 0);
        return !e.isEmpty() ? e : t == 0 ? "Первая проверка скоро" : "Проверено " + new SimpleDateFormat("d.MM в HH:mm", Locale.ROOT).format(new Date(t));
    }

    /** Забирает новые операции по всем выбранным счетам. Возвращает, сколько записей добавлено. */
    static int sync(Context c) throws IOException, GeneralSecurityException {
        synchronized (LOCK) {
            SharedPreferences p = prefs(c);
            if (!on(c)) return 0;
            int added = 0;
            try {
                String token = token(c);
                Set<String> own = p.getStringSet("own", new HashSet<>());
                boolean income = p.getBoolean("income", false);
                for (String id : new java.util.TreeSet<>(p.getStringSet("accounts", new HashSet<>()))) {
                    long at = p.getLong("at:" + id, 0), start = p.getLong("start", 0), first = p.getLong("from:" + id, start), now = System.currentTimeMillis() / 1000;
                    // Смотрим и трое суток назад: сумма удержания могла уточниться.
                    long from = Math.max(first, at - 3 * 86400);
                    while (true) {
                        long to = Math.min(now, from + 30 * 86400L), end = to;
                        while (true) {
                            calm(p);
                            JSONArray a = new JSONArray(get("/personal/statement/" + id + "/" + from + "/" + end, token));
                            if (p.getLong("start", 0) != start) return added; // отключили или подключили заново, пока ждали
                            added += Money.bank(c, records(a, own, income, first));
                            if (a.length() < 500) break;
                            long old = a.getJSONObject(a.length() - 1).getLong("time");
                            if (old >= end) break;
                            end = old;
                        }
                        p.edit().putLong("at:" + id, to).apply();
                        if (to >= now) break;
                        from = to;
                    }
                }
                p.edit().putLong("done", System.currentTimeMillis()).remove("error").apply();
            } catch (JSONException e) { p.edit().putString("error", "Банк ответил непонятно").apply(); throw new IOException("Банк ответил непонятно"); }
            catch (Denied e) { p.edit().putString("error", e.getMessage()).putBoolean("denied", true).apply(); c.getSystemService(JobScheduler.class).cancel(4); throw e; }
            Outbox.retryLater(c); // уточнённая сумма тоже должна дойти до компьютера
            return added;
        }
    }
    /** Не чаще одного запроса выписки в минуту: такое правило у банка. */
    private static void calm(SharedPreferences p) throws IOException {
        long now = System.currentTimeMillis(), last = p.getLong("asked", 0), wait = last > now ? 0 : last + PAUSE - now;
        if (wait > 0) try { Thread.sleep(wait); } catch (InterruptedException e) { throw new IOException("Проверка прервана"); }
        p.edit().putLong("asked", System.currentTimeMillis()).apply();
    }
    static List<JSONObject> records(JSONArray a, Set<String> own, boolean income, long start) throws JSONException {
        List<JSONObject> l = new ArrayList<>();
        SimpleDateFormat day = new SimpleDateFormat("yyyy-MM-dd", Locale.ROOT);
        for (int i = 0; i < a.length(); i++) {
            JSONObject x = a.getJSONObject(i);
            long v = x.getLong("amount"), t = x.getLong("time");
            if (v == 0 || t < start || v > 0 && !income || Math.abs(v) > Money.MAX || mine(x, own)) continue;
            String s = x.optString("description").trim(), note = x.isNull("comment") ? "" : x.optString("comment").trim();
            s = (s + (note.isEmpty() ? "" : ", " + note)).replaceAll("\\s+", " ");
            l.add(new JSONObject().put("id", id("mono:" + x.getString("id"))).put("kind", v < 0 ? "out" : "in").put("cents", Math.abs(v)).put("text", s.length() > 190 ? s.substring(0, 190) : s).put("day", day.format(new Date(t * 1000))).put("deleted", false).put("bank", "mono").put("bankCents", Math.abs(v)).put("at", t * 1000));
        }
        return l;
    }
    /** Перевод самому себе: между своими картами или на свою банку. Это не трата. */
    private static boolean mine(JSONObject x, Set<String> own) {
        String iban = x.optString("counterIban");
        if (!iban.isEmpty() && own.contains(iban)) return true;
        if (x.optInt("mcc") != 4829) return false;
        String d = x.optString("description").trim();
        for (String s : own) if (s.startsWith("jar:") && (d.endsWith("«" + s.substring(4) + "»") || d.equals("На " + s.substring(4)) || d.endsWith("\"" + s.substring(4) + "\""))) return true;
        return false;
    }
    /** Постоянный номер записи: одна и та же операция всегда даёт один и тот же. */
    static String id(String bank) {
        try {
            StringBuilder b = new StringBuilder();
            for (byte x : Arrays.copyOf(MessageDigest.getInstance("SHA-256").digest(bank.getBytes(StandardCharsets.UTF_8)), 16)) b.append(String.format("%02x", x));
            return b.toString();
        } catch (GeneralSecurityException e) { throw new IllegalStateException(e); }
    }

    // ---- Проверка в фоне, примерно раз в полчаса ----
    static void schedule(Context c) {
        JobScheduler s = c.getSystemService(JobScheduler.class);
        if (on(c) && !denied(c) && s.getPendingJob(4) == null) s.schedule(new JobInfo.Builder(4, new ComponentName(c, Bank.class)).setPeriodic(30 * 60_000).setRequiredNetworkType(JobInfo.NETWORK_TYPE_ANY).setPersisted(true).build());
    }
    private Thread work;
    @Override public boolean onStartJob(JobParameters p) {
        work = new Thread(() -> { try { sync(getApplicationContext()); } catch (IOException | GeneralSecurityException | RuntimeException ignored) { } jobFinished(p, false); });
        work.start();
        return true;
    }
    @Override public boolean onStopJob(JobParameters p) { if (work != null) work.interrupt(); return false; }
}
