package com.neoring.phone;

import android.content.Context;
import android.util.AtomicFile;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** Доходы и расходы. Живут на телефоне и работают без связи, а при связи сводятся с Money.json на компьютере. */
final class Money {
    static final long MAX = 100_000_000_000_000L;
    static final Object LOCK = new Object();

    private static AtomicFile file(Context c) { return new AtomicFile(new File(c.getFilesDir(), "money.json")); }
    /** Все записи, вместе с удалёнными. Если файл повреждён, бросает ошибку: молча начинать с нуля нельзя. */
    static List<JSONObject> all(Context c) throws IOException {
        synchronized (LOCK) {
            List<JSONObject> l = new ArrayList<>();
            byte[] d;
            try { d = file(c).readFully(); } catch (java.io.FileNotFoundException e) { return l; }
            try { JSONArray a = new JSONArray(new String(d, StandardCharsets.UTF_8)); for (int i = 0; i < a.length(); i++) l.add(a.getJSONObject(i)); }
            catch (JSONException e) { throw new IOException("Записи на телефоне не читаются"); }
            return l;
        }
    }
    private static void save(Context c, Iterable<JSONObject> l) throws IOException {
        JSONArray a = new JSONArray();
        for (JSONObject o : l) a.put(o);
        AtomicFile f = file(c);
        FileOutputStream s = f.startWrite();
        try { s.write(a.toString().getBytes(StandardCharsets.UTF_8)); f.finishWrite(s); } catch (IOException e) { f.failWrite(s); throw e; }
    }
    static boolean live(JSONObject o) {
        String k = o.optString("kind");
        if (o.optBoolean("deleted")) return false;
        long v = o.optLong("cents");
        return k.equals("cur") || o.optString("day").length() == 10 && Math.abs(v) <= MAX && (k.equals("fix") || v > 0 && (k.equals("in") || k.equals("out")));
    }
    static long effect(JSONObject o) { long v = o.optLong("cents"); switch (o.optString("kind")) { case "in": case "fix": return v; case "out": return -v; default: return 0; } }
    static long total(List<JSONObject> l) { long s = 0; for (JSONObject o : l) if (live(o)) s += effect(o); return s; }
    static String sign(List<JSONObject> l) {
        long at = 0; String s = "₴";
        for (JSONObject o : l) if (live(o) && o.optString("kind").equals("cur") && !o.optString("text").isEmpty() && o.optLong("changed") > at) { at = o.optLong("changed"); s = o.optString("text"); }
        return s;
    }
    static String say(long cents, String sign) {
        long a = Math.abs(cents);
        return (cents < 0 ? "−" : "") + String.format(Locale.ROOT, "%,d", a / 100).replace(',', '\u00A0') + (a % 100 > 0 ? String.format(Locale.ROOT, ",%02d", a % 100) : "") + "\u00A0" + sign;
    }
    private static final Pattern SUM = Pattern.compile("([\\d \u00A0]*\\d)(?:[.,](\\d{1,2}))?\\s*(тыс\\S*|к|k)?\\s*(₴|грн\\.?|\\$|€|₽|руб\\.?|zł|£|₸|br)?");
    /** «1 200,50», «20 тыс», «85» в копейках. -1, если это не сумма. */
    static long parse(String s) {
        Matcher m = SUM.matcher(s.trim().toLowerCase(Locale.ROOT));
        if (!m.matches()) return -1;
        try {
            java.math.BigDecimal v = new java.math.BigDecimal(m.group(1).replaceAll("[ \u00A0]", "") + "." + (m.group(2) == null ? "0" : m.group(2))).movePointRight(m.group(3) == null ? 2 : 5);
            return v.compareTo(java.math.BigDecimal.valueOf(MAX)) > 0 ? -1 : v.longValue();
        } catch (NumberFormatException e) { return -1; }
    }

    private static void touch(JSONObject o) throws JSONException { o.put("changed", Math.max(o.optLong("changed") + 1, System.currentTimeMillis())); }
    static void add(Context c, String kind, long cents, String text, String day) throws IOException {
        synchronized (LOCK) {
            List<JSONObject> l = all(c);
            try {
                if (kind.equals("cur")) for (JSONObject o : l) if (live(o) && o.optString("kind").equals("cur")) { o.put("deleted", true); touch(o); }
                StringBuilder id = new StringBuilder();
                for (byte b : Proto.random16()) id.append(String.format("%02x", b));
                JSONObject o = new JSONObject().put("id", id.toString()).put("kind", kind).put("cents", cents).put("text", text).put("day", day).put("deleted", false);
                touch(o); l.add(o);
            } catch (JSONException e) { throw new IOException(e); }
            save(c, l); dirty(c, true);
        }
        Outbox.retryLater(c);
    }
    /** Добавляет операции из банка. Уже известные, в том числе удалённые, не возвращает, но уточняет сумму, если её не меняли руками. */
    static int bank(Context c, List<JSONObject> fresh) throws IOException {
        if (fresh.isEmpty()) return 0;
        synchronized (LOCK) {
            List<JSONObject> l = all(c);
            java.util.Map<String, JSONObject> known = new java.util.HashMap<>();
            for (JSONObject o : l) known.put(o.optString("id"), o);
            int n = 0; boolean more = false;
            try {
                for (JSONObject x : fresh) {
                    JSONObject o = known.get(x.optString("id"));
                    long at = x.optLong("at"); x.remove("at"); // время нужно только для сверки
                    if (o == null) {
                        // О той же покупке уже сказало уведомление: оставляем запись банка, она точнее. Если ту удалили руками, не возвращаем.
                        String twin = x.optString("kind").equals("out") ? PayWatch.same(c, x.optString("id"), x.optLong("cents"), at) : null;
                        JSONObject t = twin == null ? null : known.get(twin);
                        if (t != null) { if (t.optBoolean("deleted")) x.put("deleted", true); else { t.put("deleted", true); touch(t); } }
                        touch(x); l.add(x); known.put(x.optString("id"), x); n++;
                    }
                    else if (!o.optBoolean("deleted") && o.optLong("cents") == o.optLong("bankCents") && o.optLong("cents") != x.optLong("cents")) { o.put("cents", x.optLong("cents")).put("bankCents", x.optLong("cents")); touch(o); more = true; }
                }
            } catch (JSONException e) { throw new IOException(e); }
            if (n > 0 || more) { save(c, l); dirty(c, true); }
            return n;
        }
    }
    /** Оплата из уведомления. false: такая запись уже есть или деньги ведутся не в гривнах. */
    static boolean pay(Context c, String id, long cents, String shop, String day) throws IOException {
        synchronized (LOCK) {
            List<JSONObject> l = all(c);
            if (!sign(l).equals("₴")) return false;
            for (JSONObject o : l) if (o.optString("id").equals(id)) return false;
            try { JSONObject o = new JSONObject().put("id", id).put("kind", "out").put("cents", cents).put("text", shop).put("day", day).put("deleted", false).put("source", "pay"); touch(o); l.add(o); } catch (JSONException e) { throw new IOException(e); }
            save(c, l); dirty(c, true);
            return true;
        }
    }
    static void delete(Context c, String id) throws IOException {
        synchronized (LOCK) {
            List<JSONObject> l = all(c);
            try { for (JSONObject o : l) if (o.optString("id").equals(id)) { o.put("deleted", true); touch(o); } } catch (JSONException e) { throw new IOException(e); }
            save(c, l); dirty(c, true);
        }
        Outbox.retryLater(c);
    }

    /** Есть записи, которых компьютер ещё не видел. */
    static boolean waiting(Context c) { return Outbox.prefs(c).getBoolean("money", false); }
    private static void dirty(Context c, boolean on) { Outbox.prefs(c).edit().putBoolean("money", on).apply(); }
    private static boolean newer(JSONObject a, JSONObject b) { long x = a.optLong("changed"), y = b.optLong("changed"); return x > y || x == y && a.optBoolean("deleted") && !b.optBoolean("deleted"); }
    /** Отдаёт компьютеру все записи и забирает общий список. То, что записали во время обмена, не теряется. */
    static void sync(Context c, Proto proto, java.net.InetSocketAddress pc) throws IOException, java.security.GeneralSecurityException {
        JSONArray mine = new JSONArray();
        long old = System.currentTimeMillis() - 30L * 86400000;
        for (JSONObject o : all(c)) if (!o.optBoolean("deleted") || o.optLong("changed") > old) mine.put(o);
        byte[] a = proto.money(pc, mine.toString().getBytes(StandardCharsets.UTF_8));
        LinkedHashMap<String, JSONObject> r = new LinkedHashMap<>();
        try { JSONArray j = new JSONArray(new String(a, StandardCharsets.UTF_8)); for (int i = 0; i < j.length(); i++) r.put(j.getJSONObject(i).getString("id"), j.getJSONObject(i)); }
        catch (JSONException e) { throw new Proto.Refused("Компьютер прислал непонятный список"); }
        synchronized (LOCK) {
            boolean more = false;
            for (JSONObject o : all(c)) {
                if (o.optBoolean("deleted") && o.optLong("changed") <= old) continue;
                JSONObject y = r.get(o.optString("id"));
                if (y == null || newer(o, y)) { r.put(o.optString("id"), o); more = true; }
            }
            save(c, r.values()); dirty(c, more);
        }
    }
}
