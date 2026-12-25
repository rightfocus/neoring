package com.neoring.phone;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.graphics.BitmapFactory;
import android.graphics.drawable.BitmapDrawable;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.InputType;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.GridLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import java.nio.ByteBuffer;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Рабочие области компьютера тем же кольцом, что и в NeoRing. Список общий: изменения видны с обеих сторон. */
public class SpacesActivity extends Activity implements RingView.Listener {
    private static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8, SOFT = 0xFFD8F6FF, MAX = 12, NEW = 255;
    private static class Space { String glyph, name, links; final List<String> texts = new ArrayList<>(); }
    private final ExecutorService net = Executors.newSingleThreadExecutor();
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final Runnable poll = this::load;
    private final List<Space> spaces = new ArrayList<>();
    private final Map<String, byte[]> icons = new LinkedHashMap<>();
    private byte[] seen = new byte[16];
    private RingView ring;
    private boolean visible, allowed, loaded, linked;
    private String pc = "";
    private String incoming; // ссылка из «Поделиться»

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        ring = new RingView(this);
        ring.setBackgroundColor(0xFF090D18);
        ring.listener = this;
        ring.frame = Outbox.frame(this);
        ring.centerIcon = getDrawable(R.drawable.ic_spaces).mutate();
        setContentView(ring);
        if (b == null) shared(getIntent());
        fill();
    }
    /** Прошлый список показываем сразу, не дожидаясь связи. Если он устарел, компьютер пришлёт новый. */
    private void recall() {
        try { read(ByteBuffer.wrap(java.nio.file.Files.readAllBytes(cache().toPath()))); } catch (java.io.IOException | RuntimeException e) { loaded = false; spaces.clear(); icons.clear(); seen = new byte[16]; }
        fill();
    }
    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); shared(i); if (loaded) offer(); }
    @Override protected void onStart() { super.onStart(); visible = true;
        if (!pc.equals(Outbox.code(this))) { pc = Outbox.code(this); linked = false; recall(); } // выбран другой компьютер
        load(); }
    @Override protected void onStop() { super.onStop(); visible = false; ui.removeCallbacks(poll); }
    @Override protected void onDestroy() { super.onDestroy(); net.shutdownNow(); }
    @Override public void center() { ui.removeCallbacks(poll); load(); }
    @Override public void outside() { if (!loaded) center(); }
    @Override public void cancel() { }
    @Override public void frame() { ring.frame = !ring.frame; Outbox.frame(this, ring.frame); ring.invalidate(); }

    private void shared(Intent i) {
        if (!Intent.ACTION_SEND.equals(i.getAction()) || (i.getFlags() & Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY) != 0) return;
        CharSequence t = i.getCharSequenceExtra(Intent.EXTRA_TEXT);
        Matcher m = Pattern.compile("https?://\\S+").matcher(t == null ? "" : t);
        if (m.find()) incoming = m.group(); else toast("Здесь нет ссылки");
    }
    private java.io.File cache() { return new java.io.File(getNoBackupFilesDir(), "spaces-" + Integer.toHexString(pc.hashCode())); }
    private void toast(String s) { Toast.makeText(this, s, Toast.LENGTH_LONG).show(); }
    private void say(String title, String hint) { ring.title = title; ring.hint = hint; ring.invalidate(); }

    // ---- Обмен с компьютером ----
    private void load() { ask(null, 0, seen, null); }
    private void ask(String ok, int op, byte[] at, byte[] tail) {
        if (!linked) say("Рабочие области", "Связываюсь с компьютером…");
        byte[] q = ByteBuffer.allocate(17 + (tail == null ? 0 : tail.length)).put((byte) op).put(at).put(tail == null ? new byte[0] : tail).array();
        String asked = pc;
        net.execute(() -> {
            try {
                Outbox.Link l = Outbox.link(this);
                ByteBuffer b = ByteBuffer.wrap(l.proto.spaces(l.pc, q));
                runOnUiThread(() -> { if (!asked.equals(pc)) return; linked = true; try { answer(b); } catch (RuntimeException e) { say("Рабочие области", "Компьютер ответил непонятно"); return; } if (ok != null) toast(ok); });
            } catch (Exception e) {
                String why = Outbox.why(e);
                runOnUiThread(() -> { linked = false; if (op != 0) { toast(why); load(); } else say(loaded ? "Рабочие области" : "Нажмите, чтобы повторить", why); });
            }
            // Пока экран открыт, следим за изменениями на компьютере.
            runOnUiThread(() -> { ui.removeCallbacks(poll); if (visible) ui.postDelayed(poll, 3000); });
        });
    }
    private void answer(ByteBuffer b) {
        if (b.get(0) == 1) {
            read(b);
            fill();
            byte[] all = b.array();
            java.io.File to = cache();
            net.execute(() -> { try { java.nio.file.Files.write(to.toPath(), all); } catch (java.io.IOException e) { to.delete(); } });
        }
        say("Рабочие области", allowed ? "Выберите сектор" : "Управление выключено на компьютере");
        offer();
    }
    private void read(ByteBuffer b) {
            b.get();
            b.get(seen = new byte[16]); // открытые окна помнят прежний отпечаток
            allowed = b.get() != 0;
            spaces.clear();
            for (int n = b.get(); n > 0; n--) { Space s = new Space(); s.glyph = Proto.str(b); s.name = Proto.str(b); s.links = Proto.str(b); spaces.add(s); }
            icons.clear();
            for (int n = b.get() & 255; n > 0; n--) { String g = Proto.str(b); byte[] p = new byte[b.getShort() & 0xFFFF]; b.get(p); icons.put(g, p); }
            if (b.hasRemaining()) for (Space s : spaces) for (int n = b.get(); n > 0; n--) s.texts.add(Proto.str(b));
            loaded = true;
    }
    private Drawable icon(String glyph) {
        byte[] p = icons.get(glyph);
        return p == null ? getDrawable(R.drawable.ic_spaces).mutate() : new BitmapDrawable(getResources(), BitmapFactory.decodeByteArray(p, 0, p.length)).mutate();
    }
    private void fill() {
        List<RingView.Item> l = new ArrayList<>();
        for (int i = 0; i < spaces.size(); i++) {
            Space s = spaces.get(i); int n = i;
            l.add(new RingView.Item(icon(s.glyph), s.name, "Открыть, дополнить, изменить", () -> open(n)));
        }
        if (loaded && spaces.size() < MAX) l.add(new RingView.Item(getDrawable(R.drawable.ic_add).mutate(), "Создать область", "Сайты, программы и тексты", () -> edit(NEW, new Space(), seen, null)));
        ring.setItems(l.toArray(new RingView.Item[0]));
    }

    // ---- Окна ----
    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private GradientDrawable box(int color) { GradientDrawable g = new GradientDrawable(); g.setColor(0xFF111A2B); g.setStroke(dp(1), color); return g; }
    private Button button(LinearLayout to, String s, int color, Runnable r) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setTextColor(0xFFFFFFFF); b.setBackground(box(color)); b.setStateListAnimator(null); b.setMinHeight(dp(48));
        b.setOnClickListener(v -> r.run());
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2);
        p.topMargin = dp(10);
        to.addView(b, p);
        return b;
    }
    private LinearLayout sheet() { LinearLayout f = new LinearLayout(this); f.setOrientation(LinearLayout.VERTICAL); f.setPadding(dp(20), dp(8), dp(20), dp(8)); return f; }
    private EditText field(LinearLayout to, String hint, String value, int type) {
        EditText e = new EditText(this);
        e.setHint(hint); e.setInputType(type); e.setText(value);
        to.addView(e, new LinearLayout.LayoutParams(-1, -2));
        return e;
    }
    private static final int PLAIN = InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI;

    /** Адрес сайта или null, если это программа или папка на компьютере. */
    private static String url(String s) {
        if (s.matches("(?i)https?://.+")) return s;
        return !s.contains("://") && s.matches("[\\w-]+(\\.[\\w-]+)+([/?#:].*)?") && !s.matches("(?i)[^/?#]+\\.(exe|lnk|bat|cmd|msc|url|txt|docx?|xlsx?|pdf)") ? "https://" + s : null;
    }
    private void open(int n) {
        Space s = spaces.get(n);
        byte[] at = seen;
        LinearLayout f = sheet();
        ScrollView v = new ScrollView(this);
        v.addView(f);
        AlertDialog d = new AlertDialog.Builder(this).setTitle(s.name).setView(v).setNegativeButton("Закрыть", null).create();
        boolean empty = s.links.isEmpty(); // сайтов нет: на компьютере покажется кольцо, вокруг него все области
        button(f, empty ? "Показать на компьютере" : "Открыть на компьютере", MG, () -> { d.dismiss(); toast("Передаю компьютеру…"); ask(empty ? "Кольцо открыто на компьютере" : "Открыто на компьютере", 3, at, new byte[]{(byte) n}); });
        if (empty && s.texts.isEmpty()) { TextView t = new TextView(this); t.setText("Здесь пока пусто. Добавьте сайт, программу или текст."); t.setTextColor(SOFT); t.setTextSize(15); t.setPadding(0, dp(12), 0, dp(4)); f.addView(t); }
        if (!empty) for (String x : s.links.split("\n")) {
            String u = url(x);
            TextView t = new TextView(this);
            t.setText(u == null ? x : x + "  ↗"); t.setTextSize(15); t.setTextColor(u == null ? SOFT : CY); t.setPadding(0, dp(12), 0, dp(12));
            if (u != null) { t.setContentDescription("Открыть на телефоне: " + x); t.setOnClickListener(y -> { try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(u))); } catch (ActivityNotFoundException e) { toast("Нет браузера"); } }); }
            f.addView(t);
        }
        for (String x : s.texts) {
            TextView t = new TextView(this);
            t.setText(x); t.setTextSize(15); t.setTextColor(SOFT); t.setTextIsSelectable(true); t.setBackground(box(0xFF2B5C74)); t.setPadding(dp(12), dp(10), dp(12), dp(10));
            LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2);
            p.topMargin = dp(10);
            f.addView(t, p);
        }
        EditText add = field(f, "Сайт, программа или текст", "", InputType.TYPE_CLASS_TEXT);
        button(f, "Добавить", CY, () -> { String x = add.getText().toString().trim(); if (x.isEmpty()) return; d.dismiss(); put(at, n, s.glyph, s.name, (s.links + "\n" + x).trim(), "Добавлено в «" + s.name + "»"); });
        button(f, "Изменить", 0xFF2B5C74, () -> { d.dismiss(); edit(n, s, at, null); });
        show(d);
    }
    private void show(AlertDialog d) { GradientDrawable g = new GradientDrawable(); g.setColor(0xFF090D18); g.setStroke(dp(1.5f), CY);
        d.getWindow().setBackgroundDrawable(new android.graphics.drawable.InsetDrawable(g, dp(16)));
        d.getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE | WindowManager.LayoutParams.SOFT_INPUT_STATE_HIDDEN); d.show(); }
    /** Список мог измениться, пока окно открыто: компьютер сверит отпечаток и не даст испортить чужую область. */
    private void put(byte[] at, int n, String glyph, String name, String links, String ok) {
        byte[] g = glyph.getBytes(java.nio.charset.StandardCharsets.UTF_8), a = name.getBytes(java.nio.charset.StandardCharsets.UTF_8), l = links.getBytes(java.nio.charset.StandardCharsets.UTF_8);
        if (l.length > 60000) { toast("Слишком длинный список"); return; }
        ask(ok, 1, at, ByteBuffer.allocate(7 + g.length + a.length + l.length).put((byte) n).putShort((short) g.length).put(g).putShort((short) a.length).put(a).putShort((short) l.length).put(l).array());
    }
    private void edit(int n, Space s, byte[] at, String link) {
        LinearLayout f = sheet();
        EditText name = field(f, "Название, например «Работа»", s.name == null ? "" : s.name, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
        EditText links = field(f, "Сайты, программы, тексты: по одному в строке", s.links == null ? link == null ? "" : link : s.links, PLAIN);
        links.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        links.setMaxLines(6);
        String[] pick = {s.glyph != null ? s.glyph : icons.containsKey("\uE734") ? "\uE734" : icons.keySet().iterator().next()};
        GridLayout grid = new GridLayout(this);
        grid.setColumnCount(6);
        List<ImageView> all = new ArrayList<>();
        for (String g : icons.keySet()) {
            ImageView i = new ImageView(this);
            i.setImageDrawable(icon(g)); i.setPadding(dp(9), dp(9), dp(9), dp(9)); i.setBackground(box(g.equals(pick[0]) ? MG : 0xFF2B5C74)); i.setContentDescription("Значок " + (all.size() + 1));
            i.setOnClickListener(v -> { pick[0] = g; for (ImageView o : all) o.setBackground(box(o == v ? MG : 0xFF2B5C74)); });
            GridLayout.LayoutParams p = new GridLayout.LayoutParams();
            p.width = p.height = dp(42); p.setMargins(0, dp(4), dp(4), 0);
            grid.addView(i, p);
            all.add(i);
        }
        f.addView(grid);
        ScrollView v = new ScrollView(this);
        v.addView(f);
        AlertDialog.Builder b = new AlertDialog.Builder(this).setTitle(n == NEW ? "Новая область" : "Изменить область").setView(v).setPositiveButton("Сохранить", null).setNegativeButton("Отмена", null);
        if (n != NEW) b.setNeutralButton("Удалить", (x, w) -> new AlertDialog.Builder(this).setMessage("Удалить рабочую область «" + s.name + "» и на компьютере?").setPositiveButton("Удалить", (y, z) -> ask("Удалено", 2, at, new byte[]{(byte) n})).setNegativeButton("Отмена", null).show());
        AlertDialog d = b.create();
        show(d);
        d.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(x -> {
            String a = name.getText().toString().trim(), l = links.getText().toString().trim();
            if (a.isEmpty() || a.length() > 30) { name.setError("От 1 до 30 знаков"); return; }
            d.dismiss();
            put(at, n, pick[0], a, l, "Сохранено");
        });
    }
    /** Ссылка пришла через «Поделиться»: спрашиваем, куда её положить. */
    private void offer() {
        if (incoming == null || !loaded) return;
        String link = incoming;
        incoming = null;
        byte[] at = seen;
        List<Space> now = new ArrayList<>(spaces);
        List<String> names = new ArrayList<>();
        for (Space s : spaces) names.add(s.name);
        if (spaces.size() < MAX) names.add("Создать новую область");
        new AlertDialog.Builder(this).setTitle("Куда добавить ссылку?").setItems(names.toArray(new String[0]), (d, i) -> {
            if (i == now.size()) edit(NEW, new Space(), at, link);
            else { Space s = now.get(i); put(at, i, s.glyph, s.name, (s.links + "\n" + link).trim(), "Добавлено в «" + s.name + "»"); }
        }).setNegativeButton("Отмена", null).show();
    }
}
