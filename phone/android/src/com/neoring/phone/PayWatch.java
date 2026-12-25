package com.neoring.phone;

import android.app.Notification;
import android.app.NotificationManager;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.os.Build;
import android.os.Bundle;
import android.provider.Settings;
import android.service.notification.NotificationListenerService;
import android.service.notification.StatusBarNotification;
import java.io.IOException;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.TreeMap;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * Оплаты из уведомлений банка и кошелька. По умолчанию служба выключена целиком: система о ней даже не знает.
 * Читаются уведомления только выбранных приложений. Остаются сумма, магазин и день, сам текст нигде не хранится.
 */
public class PayWatch extends NotificationListenerService {
    static final String MONO = "com.ftband.mono", PLAY = "com.google.android.gms";
    private static final long NEAR = 10 * 60_000, KEEP = 4 * 86400_000L;
    private static final ExecutorService work = Executors.newSingleThreadExecutor();
    /** Экран, который надо обновить после новой записи. */
    static volatile Runnable changed;

    // ---- Включение ----
    private static SharedPreferences prefs(Context c) { return c.getSharedPreferences("pay", Context.MODE_PRIVATE); }
    private static ComponentName me(Context c) { return new ComponentName(c, PayWatch.class); }
    /** В версии для Google Play этой службы нет. */
    static boolean offered(Context c) {
        try { c.getPackageManager().getServiceInfo(me(c), PackageManager.MATCH_DISABLED_COMPONENTS); return true; } catch (PackageManager.NameNotFoundException e) { return false; }
    }
    static boolean on(Context c) { return prefs(c).getBoolean("on", false) && offered(c); }
    static boolean allowed(Context c) { return c.getSystemService(NotificationManager.class).isNotificationListenerAccessGranted(me(c)); }
    static Set<String> apps(Context c) { return new HashSet<>(prefs(c).getStringSet("apps", new HashSet<>())); }
    static void enable(Context c, Set<String> apps) {
        SharedPreferences p = prefs(c);
        SharedPreferences.Editor e = p.edit().putBoolean("on", true).putStringSet("apps", new HashSet<>(apps));
        if (!on(c)) e.putLong("since", System.currentTimeMillis());
        e.apply();
        c.getPackageManager().setComponentEnabledSetting(me(c), PackageManager.COMPONENT_ENABLED_STATE_ENABLED, PackageManager.DONT_KILL_APP);
    }
    static void disable(Context c) {
        prefs(c).edit().clear().apply();
        c.getPackageManager().setComponentEnabledSetting(me(c), PackageManager.COMPONENT_ENABLED_STATE_DISABLED, PackageManager.DONT_KILL_APP);
    }
    static Intent settings(Context c) {
        return Build.VERSION.SDK_INT >= 30 ? new Intent(Settings.ACTION_NOTIFICATION_LISTENER_DETAIL_SETTINGS).putExtra(Settings.EXTRA_NOTIFICATION_LISTENER_COMPONENT_NAME, me(c).flattenToString())
                : new Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS);
    }
    static int count(Context c) { return prefs(c).getInt("count", 0); }

    /** Приложения телефона: сначала похожие на банк или кошелёк, потом остальные по алфавиту. */
    static List<String[]> choice(Context c) {
        PackageManager m = c.getPackageManager();
        TreeMap<String, String[]> l = new TreeMap<>();
        for (ResolveInfo r : m.queryIntentActivities(new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0)) {
            String id = r.activityInfo.packageName, name = r.activityInfo.applicationInfo.loadLabel(m).toString();
            if (!id.equals(c.getPackageName())) l.put((likely(id, name) ? "0" : "1") + name.toLowerCase(Locale.ROOT) + id, new String[]{id, name});
        }
        List<String[]> all = new ArrayList<>(l.values());
        try { ApplicationInfo g = m.getApplicationInfo(PLAY, 0); if (g.enabled) { int at = 0; while (at < all.size() && likely(all.get(at)[0], all.get(at)[1])) at++; all.add(at, new String[]{PLAY, "Сервисы Google Play"}); } } catch (PackageManager.NameNotFoundException ignored) { }
        return all;
    }
    static boolean likely(String id, String name) {
        String s = (id + " " + name).toLowerCase(Locale.ROOT);
        for (String x : new String[]{"bank", "банк", "privat24", "приват", "wallet", "кошел", "гаманец", "spay", "ftband", "пумб", "pumb", "ощад", "oschad", "sense", "izibank"}) if (s.contains(x)) return true;
        return false;
    }

    // ---- Уведомления ----
    /** Что пришло, пока служба не работала и ещё висит в шторке. */
    @Override public void onListenerConnected() {
        try { StatusBarNotification[] a = getActiveNotifications(); if (a != null) for (StatusBarNotification s : a) take(s); } catch (RuntimeException ignored) { } // доступ могли забрать прямо сейчас
    }
    @Override public void onNotificationPosted(StatusBarNotification s) { take(s); }
    private void take(StatusBarNotification s) {
        Context c = getApplicationContext();
        if (s == null || !on(c)) return;
        String from = s.getPackageName();
        if (!prefs(c).getStringSet("apps", new HashSet<>()).contains(from) || from.equals(MONO) && Bank.on(c)) return; // у monobank точнее выписка
        Notification n = s.getNotification();
        if ((n.flags & (Notification.FLAG_GROUP_SUMMARY | Notification.FLAG_ONGOING_EVENT)) != 0 || s.getPostTime() < prefs(c).getLong("since", Long.MAX_VALUE)) return;
        Bundle b = n.extras;
        CharSequence big = b.getCharSequence(Notification.EXTRA_BIG_TEXT), small = b.getCharSequence(Notification.EXTRA_TEXT), title = b.getCharSequence(Notification.EXTRA_TITLE);
        CharSequence text = big != null && big.length() > 0 ? big : small;
        String app = "";
        try { app = getPackageManager().getApplicationLabel(getPackageManager().getApplicationInfo(from, 0)).toString(); } catch (PackageManager.NameNotFoundException ignored) { }
        PayText p = PayText.read(title == null ? "" : title.toString(), text == null ? "" : text.toString(), app);
        if (p == null) return;
        long at = s.getPostTime(), stamp = n.when > 0 && Math.abs(n.when - at) < 86400_000L ? n.when : at;
        String id = Bank.id("pay:" + from + "|" + s.getKey() + "|" + stamp + "|" + p.cents); // то же уведомление, показанное ещё раз, даёт тот же номер
        work.execute(() -> { try { if (record(c, from, id, p, at)) { Outbox.retryLater(c); Runnable r = changed; if (r != null) r.run(); } } catch (IOException | JSONException | RuntimeException ignored) { } });
    }

    // ---- Одна покупка, одна запись ----
    // Недавнее: номер записи, сумма, время и кто уже сообщил. Нужно, чтобы кошелёк, банк и выписка monobank не записали одно и то же.
    private static JSONArray recent(Context c) throws JSONException {
        JSONArray a = new JSONArray(prefs(c).getString("recent", "[]")), l = new JSONArray();
        long old = System.currentTimeMillis() - KEEP;
        for (int i = 0; i < a.length(); i++) if (a.getJSONObject(i).getLong("at") > old) l.put(a.getJSONObject(i));
        return l;
    }
    private static boolean told(JSONObject o, String who) throws JSONException { JSONArray a = o.getJSONArray("by"); for (int i = 0; i < a.length(); i++) if (a.getString(i).equals(who)) return true; return false; }
    private static JSONObject twin(JSONArray l, String who, long cents, long at) throws JSONException {
        JSONObject best = null;
        for (int i = 0; i < l.length(); i++) {
            JSONObject o = l.getJSONObject(i); long d = Math.abs(o.getLong("at") - at);
            if (o.getLong("cents") == cents && d <= NEAR && !told(o, who) && (best == null || d < Math.abs(best.getLong("at") - at))) best = o;
        }
        return best;
    }
    static boolean record(Context c, String from, String id, PayText p, long at) throws IOException, JSONException {
        synchronized (Money.LOCK) {
            if (!on(c)) return false;
            JSONArray l = recent(c);
            for (int i = 0; i < l.length(); i++) if (l.getJSONObject(i).getString("id").equals(id) || told(l.getJSONObject(i), id)) return false;
            JSONObject t = twin(l, from, p.cents, at);
            boolean fresh = t == null;
            if (!fresh) t.getJSONArray("by").put(from).put(id);
            else {
                String day = java.time.Instant.ofEpochMilli(at).atZone(java.time.ZoneId.systemDefault()).toLocalDate().toString();
                if (!Money.pay(c, id, p.cents, p.shop, day)) return false;
                l.put(new JSONObject().put("id", id).put("cents", p.cents).put("at", at).put("by", new JSONArray().put(from)));
            }
            prefs(c).edit().putString("recent", l.toString()).putInt("count", count(c) + (fresh ? 1 : 0)).apply();
            return fresh;
        }
    }
    /** Операция из выписки monobank. Возвращает номер записи из уведомления о той же покупке или null. */
    static String same(Context c, String bankId, long cents, long at) {
        if (!on(c)) return null;
        try {
            JSONArray l = recent(c);
            JSONObject t = twin(l, MONO, cents, at);
            if (t != null) t.getJSONArray("by").put(MONO); else l.put(new JSONObject().put("id", bankId).put("cents", cents).put("at", at).put("by", new JSONArray().put(MONO)));
            prefs(c).edit().putString("recent", l.toString()).apply();
            return t == null ? null : t.getString("id");
        } catch (JSONException e) { return null; }
    }
}
