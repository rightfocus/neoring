package com.neoring.phone;

import android.content.Context;
import android.content.SharedPreferences;
import java.util.ArrayList;
import java.util.List;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** Компьютеры, с которыми связан телефон. Работает всегда один, выбранный: его код и адреса лежат в тех же настройках, что и раньше. */
final class Devices {
    static final class Pc {
        String code = "", name = "", last = "", address = "", wan = "";
        String title() { return name.isEmpty() ? "Компьютер " + code.substring(0, 4) + "…" : name; }
    }
    private Devices() { }

    static synchronized List<Pc> list(Context c) {
        SharedPreferences p = Outbox.prefs(c);
        List<Pc> l = new ArrayList<>();
        try {
            JSONArray a = new JSONArray(p.getString("devices", "[]"));
            for (int i = 0; i < a.length(); i++) {
                JSONObject o = a.getJSONObject(i);
                Pc d = new Pc();
                d.code = o.getString("code"); d.name = o.optString("name"); d.last = o.optString("last"); d.address = o.optString("address"); d.wan = o.optString("wan");
                if (d.code.equals(Proto.cleanCode(d.code))) l.add(d);
            }
        } catch (JSONException e) { l.clear(); }
        String code = Outbox.code(c);
        if (code.isEmpty()) return l;
        Pc now = find(l, code);
        if (now == null) { now = new Pc(); now.code = code; l.add(now); }
        now.last = p.getString("last", ""); now.address = p.getString("address", ""); now.wan = p.getString("wan", "");
        return l;
    }
    static Pc find(List<Pc> l, String code) { for (Pc d : l) if (d.code.equals(code)) return d; return null; }
    private static String json(List<Pc> l) {
        JSONArray a = new JSONArray();
        try { for (Pc d : l) a.put(new JSONObject().put("code", d.code).put("name", d.name).put("last", d.last).put("address", d.address).put("wan", d.wan)); }
        catch (JSONException e) { throw new IllegalStateException(e); }
        return a.toString();
    }

    /** Выбирает компьютер, новый добавляет в список. Вызывать через Outbox.use: во время обмена менять компьютер нельзя. */
    static synchronized void use(Context c, Pc d) {
        List<Pc> l = list(c);
        Pc old = find(l, d.code);
        if (old == null) l.add(d); else { l.set(l.indexOf(old), d); if (d.name.isEmpty()) d.name = old.name; if (d.wan.isEmpty()) d.wan = old.wan; }
        Outbox.prefs(c).edit().putString("devices", json(l)).putString("code", d.code).putString("last", d.last).putString("address", d.address).putString("wan", d.wan).commit();
    }
    static synchronized void remove(Context c, String code) {
        List<Pc> l = list(c);
        l.remove(find(l, code));
        SharedPreferences.Editor e = Outbox.prefs(c).edit().putString("devices", json(l));
        if (code.equals(Outbox.code(c))) e.remove("code").remove("last").remove("address").remove("wan");
        e.commit();
        new java.io.File(c.getNoBackupFilesDir(), "spaces-" + Integer.toHexString(code.hashCode())).delete(); // его список областей
    }
    /** Выбранный компьютер ответил: запоминаем имя. Прежняя запись о нём же, со старым кодом, больше не нужна. */
    static synchronized void met(Context c, String code, String name) {
        if (name == null || name.isEmpty() || !code.equals(Outbox.code(c))) return;
        List<Pc> l = list(c);
        Pc now = find(l, code);
        boolean stale = l.removeIf(d -> d != now && d.name.equals(name) && !d.last.isEmpty() && d.last.equals(now.last));
        if (!stale && now.name.equals(name)) return;
        now.name = name;
        Outbox.prefs(c).edit().putString("devices", json(l)).apply();
    }
}
