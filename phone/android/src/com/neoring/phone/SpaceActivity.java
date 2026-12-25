package com.neoring.phone;

import android.Manifest;
import android.app.AlertDialog;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.database.Cursor;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.drawable.BitmapDrawable;
import android.graphics.drawable.Drawable;
import android.media.AudioAttributes;
import android.media.MediaPlayer;
import android.media.MediaRecorder;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.provider.OpenableColumns;
import android.text.InputType;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.HorizontalScrollView;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Date;
import java.util.List;
import java.util.Locale;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** Рабочая область на весь экран: чаты, тексты, файлы, сайты. Сюда же добавляются фото, файлы, аудио и тексты. */
public class SpaceActivity extends Screen {
    private static final int CY = Look.CY, MG = Look.MG, SOFT = 0xFFD8F6FF, DIM = 0xFF8FB4C8, LINE = 0xFF2B5C74, BOX = 0xFF111A2B, LIMIT = 40 << 20;
    private static final String IMAGE = "(?i).+\\.(png|jpe?g|gif|bmp|webp)", AUDIO = "(?i).+\\.(m4a|mp3|wav|ogg|oga|opus|aac|flac|amr|3gp)";
    private static final String[] TABS = {"Всё", "Чаты", "Файлы", "Тексты", "Сайты"};
    private static final class Row { int kind, count; String name, title, who, last; long time; }
    private final ExecutorService net = Executors.newSingleThreadExecutor(), pics = Executors.newSingleThreadExecutor();
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final Runnable poll = this::load, tick = this::tick;
    private final android.util.LruCache<String, Bitmap> thumbs = new android.util.LruCache<String, Bitmap>(24 << 20) { @Override protected int sizeOf(String k, Bitmap b) { return b.getByteCount(); } };
    private final List<Row> rows = new ArrayList<>();
    private final Button[] tabs = new Button[TABS.length];
    private LinearLayout list, page, add, voice, top;
    private Button edit;
    private ScrollView listScroll, pageScroll;
    private TextView status, clock;
    private String pc, id = "", links = "", want = "";
    private byte[] was = {};
    private int turn, tab; // ответ на прошлый запрос не должен попасть на другую страницу
    private boolean loaded, visible;
    private MediaRecorder rec;
    private File temp;
    private long since;
    private MediaPlayer player;
    private String playing = "";
    private interface Reply { void run(byte[] d) throws Exception; }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        pc = Outbox.code(this);
        temp = new File(getCacheDir(), "area.m4a");
        LinearLayout all = column();
        top = column();
        LinearLayout head = new LinearLayout(this); head.setGravity(Gravity.CENTER_VERTICAL); head.setPadding(dp(16), 0, dp(12), dp(4));
        byte[] pic = getIntent().getByteArrayExtra("icon");
        ImageView icon = new ImageView(this);
        icon.setImageDrawable(pic == null ? getDrawable(R.drawable.ic_spaces) : new BitmapDrawable(getResources(), BitmapFactory.decodeByteArray(pic, 0, pic.length)));
        icon.setColorFilter(CY); head.addView(icon, new LinearLayout.LayoutParams(dp(30), dp(30)));
        status = text("", 13.5f, DIM); status.setPadding(dp(12), 0, dp(8), 0);
        head.addView(status, new LinearLayout.LayoutParams(0, -2, 1));
        Button go = button("На компьютере", CY, () -> { status.setText("Открываю на компьютере…"); ask(11, false, "", "", false, d -> status.setText("Открыто на компьютере"), null); }); edit = button("Изменить", LINE, () -> { setResult(RESULT_OK, new Intent().putExtra("name", getIntent().getStringExtra("name"))); finish(); });
        go.setContentDescription("Открыть область на компьютере"); go.setTextSize(13.5f); edit.setTextSize(13.5f);
        head.addView(go); head.addView(edit);
        all.addView(head);
        LinearLayout strip = new LinearLayout(this); strip.setPadding(dp(12), dp(2), dp(12), dp(4));
        for (int i = 0; i < TABS.length; i++) { int n = i; tabs[i] = button(TABS[i], LINE, () -> { tab = n; draw(); listScroll.scrollTo(0, 0); }); tabs[i].setTextSize(14); tabs[i].setMinHeight(dp(44)); tabs[i].setMinimumHeight(dp(44)); strip.addView(tabs[i]); }
        HorizontalScrollView h = new HorizontalScrollView(this); h.setHorizontalScrollBarEnabled(false); h.addView(strip); top.addView(h);
        all.addView(top);
        list = column(); page = column();
        listScroll = scroll(list); pageScroll = scroll(page);
        pageScroll.setVisibility(View.GONE);
        all.addView(listScroll, new LinearLayout.LayoutParams(-1, 0, 1));
        all.addView(pageScroll, new LinearLayout.LayoutParams(-1, 0, 1));
        add = new LinearLayout(this); add.setPadding(dp(10), dp(6), dp(10), dp(8));
        act("Фото", R.drawable.ic_photo, () -> pick(true)); act("Файл", R.drawable.ic_file, () -> pick(false)); act("Аудио", R.drawable.ic_mic, this::record); act("Текст", R.drawable.ic_text, this::write);
        all.addView(add);
        voice = new LinearLayout(this); voice.setGravity(Gravity.CENTER_VERTICAL); voice.setPadding(dp(16), dp(10), dp(16), dp(12)); voice.setVisibility(View.GONE);
        clock = text("", 18, 0xFFFFFFFF); voice.addView(clock, new LinearLayout.LayoutParams(0, -2, 1));
        voice.addView(button("Удалить", LINE, () -> stop(false))); voice.addView(button("Готово", MG, () -> stop(true)));
        all.addView(voice);
        bar = new LinearLayout(this); bar.setPadding(dp(12), dp(6), dp(12), dp(8)); bar.setVisibility(View.GONE);
        cancel = button("Отмена", LINE, this::undo); ok = button("Сохранить", MG, () -> { Edit x = editing; if (x != null) save(x, () -> { }); });
        LinearLayout.LayoutParams half = new LinearLayout.LayoutParams(0, -2, 1); half.rightMargin = dp(8);
        bar.addView(cancel, half); bar.addView(ok, new LinearLayout.LayoutParams(0, -2, 1));
        all.addView(bar);
        page.setFocusableInTouchMode(true); page.setDefaultFocusHighlightEnabled(false); // иначе текст сам забрал бы курсор
        setContentView(framed(getIntent().getStringExtra("name"), all));
        if (b != null) { id = b.getString("id", ""); tab = b.getInt("tab"); }
        draw();
    }
    @Override protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); b.putString("id", id); b.putInt("tab", tab); }
    @Override String section() { return "Области"; }
    private boolean reading() { return pageScroll.getVisibility() == View.VISIBLE; }
    @Override void back() {
        if (!reading()) { super.back(); return; }
        Edit x = unsaved();
        if (x != null) { save(x, this::back); return; } // уходя, ничего не теряем
        leave();
    }
    private void leave() {
        if (editing != null) end(editing);
        turn++; edits.clear(); page.removeAllViews(); quiet();
        pageScroll.setVisibility(View.GONE); listScroll.setVisibility(View.VISIBLE); top.setVisibility(View.VISIBLE); edit.setVisibility(View.VISIBLE); add.setVisibility(rec == null ? View.VISIBLE : View.GONE);
        load();
    }
    @Override protected void onStart() {
        super.onStart();
        if (!pc.equals(Outbox.code(this))) { finish(); return; } // выбран другой компьютер
        visible = true;
        if (!reading()) load();
    }
    // Вне экрана Android микрофон не даёт: то, что уже записано, сохраняем.
    @Override protected void onStop() { super.onStop(); visible = false; ui.removeCallbacks(poll); stop(true); quiet();
        for (Edit x : new ArrayList<>(edits)) if (x.dirty() && !x.now().isEmpty() && (x.name != null || isFinishing())) save(x, null); // начатый новый текст ждёт возвращения
    }
    @Override protected void onDestroy() { super.onDestroy(); net.shutdown(); pics.shutdownNow(); }

    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private LinearLayout column() { LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.VERTICAL); return l; }
    private ScrollView scroll(LinearLayout in) { in.setPadding(dp(14), 0, dp(14), dp(24)); ScrollView s = new ScrollView(this); s.addView(in); return s; }
    private Drawable box(int fill, int line) { return Look.soft(this, fill, line); }
    private TextView text(String s, float size, int color) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(color); t.setLineSpacing(0, 1.12f); return t; }
    private static void put(LinearLayout to, View v, int top, int left, int right) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = top; p.leftMargin = left; p.rightMargin = right; to.addView(v, p); }
    private Button button(String s, int line, Runnable r) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setTextColor(0xFFFFFFFF); b.setSingleLine(); b.setBackground(box(BOX, line)); b.setStateListAnimator(null); b.setMinHeight(dp(48)); b.setMinimumHeight(dp(48)); b.setMinWidth(0); b.setMinimumWidth(0); b.setPadding(dp(14), 0, dp(14), 0);
        b.setOnClickListener(v -> r.run());
        return b;
    }
    private void act(String s, int icon, Runnable r) {
        Button b = button(s, MG, r);
        Drawable i = getDrawable(icon).mutate(); i.setTint(0xFFFFFFFF); i.setBounds(0, 0, dp(24), dp(24));
        b.setCompoundDrawables(null, i, null, null); b.setCompoundDrawablePadding(dp(2)); b.setTextSize(13); b.setPadding(dp(4), dp(9), dp(4), dp(7)); b.setContentDescription("Добавить: " + s);
        add.addView(b, new LinearLayout.LayoutParams(0, dp(66), 1));
    }
    private void toast(String s) { Toast.makeText(this, s, Toast.LENGTH_LONG).show(); }

    // ---- Обмен ----
    /** Запрос: действие, отпечаток списка, номер, номер области на компьютере, имя, файл, признак, уменьшить ли. */
    private byte[] query(int op, String area, boolean chat, String name, String file, boolean small) {
        byte[] i = area.getBytes(StandardCharsets.UTF_8), n = name.getBytes(StandardCharsets.UTF_8), f = file.getBytes(StandardCharsets.UTF_8), seen = getIntent().getByteArrayExtra("seen");
        return ByteBuffer.allocate(26 + i.length + n.length + f.length).put((byte) op).put(seen).put((byte) getIntent().getIntExtra("n", 0))
                .putShort((short) i.length).put(i).putShort((short) n.length).put(n).putShort((short) f.length).put(f).put((byte) (chat ? 1 : 0)).put((byte) (small ? 1 : 0)).array();
    }
    private byte[] call(byte[] q) throws Exception {
        byte[] a = fetch(q);
        if (a[0] != 3) throw new Proto.Refused("Компьютеру нужна новая версия NeoRingLink");
        return Arrays.copyOfRange(a, 1, a.length);
    }
    /** Связь моргнула: эти просьбы можно спокойно повторить, кроме добавления текста и открытия на компьютере. */
    private byte[] fetch(byte[] q) throws IOException, java.security.GeneralSecurityException {
        Outbox.Link l = Outbox.link(this);
        try { return l.proto.spaces(l.pc, q); }
        catch (Proto.Refused | Proto.BadCode e) { throw e; }
        catch (IOException e) { if (q[0] >= 10) throw e; l = Outbox.link(this); return l.proto.spaces(l.pc, q); }
    }
    private void ask(int op, boolean chat, String name, String file, boolean small, Reply ok, Runnable bad) { ask(op, chat, name, file, small, new byte[0], ok, bad); }
    private void ask(int op, boolean chat, String name, String file, boolean small, byte[] more, Reply ok, Runnable bad) {
        int mine = turn;
        (small ? pics : net).execute(() -> {
            try { byte[] q = query(op, id, chat, name, file, small), all = Arrays.copyOf(q, q.length + more.length); System.arraycopy(more, 0, all, q.length, more.length); byte[] a = call(all); runOnUiThread(() -> { if (mine != turn || isDestroyed()) return; try { ok.run(a); } catch (Exception e) { status.setText("Компьютер ответил непонятно."); } }); }
            catch (Exception e) { String why = Outbox.why(e); runOnUiThread(() -> { if (mine != turn) return; if (!small) status.setText(why + "."); if (bad != null) bad.run(); }); }
        });
    }

    // ---- Содержимое области ----
    private void load() {
        ui.removeCallbacks(poll);
        if (!loaded) status.setText("Связываюсь с компьютером…");
        Runnable again = () -> { ui.removeCallbacks(poll); if (visible && !reading()) ui.postDelayed(poll, 5000); };
        ask(4, true, "", "", false, d -> {
            again.run();
            String mark = Arrays.toString(Outbox.areaWaiting(this, id));
            if (loaded && Arrays.equals(d, was) && mark.equals(want)) { state(); return; }
            was = d; loaded = true;
            ByteBuffer b = ByteBuffer.wrap(d);
            id = Proto.str(b); links = Proto.str(b);
            want = Arrays.toString(Outbox.areaWaiting(this, id));
            rows.clear();
            for (int n = b.getShort() & 0xFFFF; n > 0; n--) { Row r = new Row(); r.kind = b.get(); r.name = Proto.str(b); r.title = Proto.str(b); r.who = Proto.str(b); r.last = Proto.str(b); r.time = b.getLong(); r.count = b.getInt(); rows.add(r); }
            state(); draw();
        }, again);
    }
    private void state() {
        long last = 0; for (Row r : rows) last = Math.max(last, r.time);
        int wait = id.isEmpty() ? 0 : Outbox.areaWaiting(this, id).length;
        status.setText(wait > 0 ? "Ждёт отправки: " + wait : last == 0 ? "Область пока пустая" : "Обновлено " + day(last));
    }
    private int count(int kind) { int n = 0; if (kind == 4) return links.isEmpty() ? 0 : links.split("\n").length; for (Row r : rows) if (r.kind == (kind == 1 ? 1 : kind == 2 ? 3 : 2)) n++; return n; }
    private void draw() {
        list.removeAllViews();
        for (int i = 0; i < tabs.length; i++) { int n = i == 0 ? 0 : count(i); tabs[i].setText(TABS[i] + (n > 0 ? "  " + n : "")); tabs[i].setBackground(box(BOX, i == tab ? MG : LINE)); tabs[i].setSelected(i == tab); }
        if (!loaded) return;
        if ((tab == 0 || tab == 2) && count(2) > 0) files();
        for (int k = 1; k <= 3; k += 2) if ((tab == 0 || tab == k) && count(k) > 0) {
            if (tab == 0) head(TABS[k]);
            for (Row r : rows) if (r.kind == (k == 1 ? 1 : 2))
                card(k == 1 ? R.drawable.ic_chat : R.drawable.ic_text, r.title.isEmpty() ? "Без названия" : r.title, r.last, (r.who.isEmpty() ? "" : who(r.who) + " · ") + (k == 1 ? "сообщений: " + r.count + " · " : "") + day(r.time), () -> show(r));
        }
        if ((tab == 0 || tab == 4) && !links.isEmpty()) {
            if (tab == 0) head("Сайты и программы");
            for (String x : links.split("\n")) {
                String u = SpacesActivity.url(x);
                card(R.drawable.ic_web, x.replaceFirst("(?i)^https?://(www\\.)?", "").replaceFirst("/$", ""), "", u == null ? "Открывается только на компьютере" : "Открыть на телефоне", u == null ? null : () -> view(new Intent(Intent.ACTION_VIEW, Uri.parse(u)), "Нет браузера"));
            }
        }
        if (tab == 0 ? rows.isEmpty() && links.isEmpty() : count(tab) == 0)
            put(list, text(tab == 0 ? "Здесь пока пусто.\n\nДобавьте фото, файл, аудио или текст кнопками внизу. Всё сохранится и на компьютере." : tab == 1 ? "Чатов пока нет. Они появятся, когда вы начнёте чат в этой области на компьютере." : tab == 2 ? "Файлов пока нет. Добавьте их кнопками внизу." : tab == 3 ? "Текстов пока нет. Нажмите «Текст» внизу." : "Сайтов пока нет. Добавьте их кнопкой «Изменить» вверху.", 15, DIM), dp(24), dp(6), dp(6));
    }
    /** Картинки сеткой по три, остальные файлы карточками. */
    private void files() {
        if (tab == 0) head("Файлы");
        LinearLayout line = null; int n = 0, side = (getResources().getDisplayMetrics().widthPixels - dp(28)) / 3;
        for (Row r : rows) if (r.kind == 3 && r.name.matches(IMAGE)) {
            if (tab == 0 && n == 6) break; // остальные на вкладке «Файлы»
            if (n++ % 3 == 0) put(list, line = new LinearLayout(this), dp(6), 0, 0);
            ImageView v = new ImageView(this);
            v.setScaleType(ImageView.ScaleType.CENTER_CROP); v.setBackground(box(BOX, LINE)); v.setContentDescription("Картинка " + r.name);
            v.setOutlineProvider(new android.view.ViewOutlineProvider() { @Override public void getOutline(View x, android.graphics.Outline o) { o.setRoundRect(0, 0, x.getWidth(), x.getHeight(), dp(16)); } }); v.setClipToOutline(true);
            v.setOnClickListener(x -> open("", r.name)); v.setOnLongClickListener(x -> { drop(r); return true; });
            LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(side - dp(6), side - dp(6)); p.leftMargin = p.rightMargin = dp(3);
            line.addView(v, p);
            thumb(v, "", r.name, r.time, null);
        }
        int m = 0;
        for (Row r : rows) if (r.kind == 3 && !r.name.matches(IMAGE)) {
            if (tab == 0 && m++ == 4) break;
            boolean audio = r.name.matches(AUDIO);
            View c = card(audio ? R.drawable.ic_play : R.drawable.ic_file, r.name, "", (audio ? "Аудио · " : "") + size(r.count) + " · " + day(r.time), () -> { if (audio) play("", r.name); else open("", r.name); });
            c.setOnLongClickListener(x -> { drop(r); return true; });
        }
        if (tab == 2) put(list, text("Чтобы убрать файл, нажмите на него и подержите.", 12.5f, DIM), dp(14), dp(6), dp(6));
        else if (count(2) > Math.min(n, 6) + Math.min(m, 4)) put(list, button("Показать все файлы", LINE, () -> { tab = 2; draw(); listScroll.scrollTo(0, 0); }), dp(6), 0, 0);
    }
    private void drop(Row r) {
        new AlertDialog.Builder(this).setMessage("Убрать «" + r.name + "» из области? На компьютере файл останется в папке «Удалённые».").setNegativeButton("Оставить", null)
                .setPositiveButton("Убрать", (d, w) -> ask(9, false, "", r.name, false, x -> load(), null)).show();
    }
    private void thumb(ImageView v, String chat, String f, long time, Runnable bad) {
        String key = chat + "/" + f + "/" + time;
        Bitmap b = thumbs.get(key);
        if (b != null) { v.setImageBitmap(b); return; }
        ask(6, true, chat, f, true, d -> { Bitmap x = BitmapFactory.decodeByteArray(d, 0, d.length); if (x != null) { thumbs.put(key, x); v.setImageBitmap(x); } }, bad);
    }
    static String size(long n) { return n < 1024 ? n + " Б" : n < 1 << 20 ? n / 1024 + " КБ" : String.format(new Locale("ru"), "%.1f МБ", n / 1048576f); }
    private static String who(String s) { return s.equals("grok") ? "Grok" : s.equals("claude") ? "Claude" : s; }
    private static String day(long t) {
        Date d = new Date(t); SimpleDateFormat k = new SimpleDateFormat("yyyyMMdd", Locale.ROOT); String x = k.format(d), clock = new SimpleDateFormat("HH:mm", Locale.ROOT).format(d);
        return x.equals(k.format(new Date())) ? "сегодня, " + clock : x.equals(k.format(new Date(System.currentTimeMillis() - 86400000L))) ? "вчера, " + clock : new SimpleDateFormat("d MMMM, HH:mm", new Locale("ru")).format(d);
    }
    private void head(String s) { put(list, text(s, 17, CY), dp(16), dp(6), 0); }
    private View card(int icon, String title, String more, String info, Runnable r) {
        LinearLayout c = new LinearLayout(this), in = column();
        c.setGravity(Gravity.CENTER_VERTICAL); c.setBackground(box(BOX, LINE)); c.setPadding(dp(16), dp(13), dp(16), dp(13));
        ImageView i = new ImageView(this); i.setImageDrawable(getDrawable(icon).mutate()); i.setColorFilter(CY);
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(dp(26), dp(26)); p.rightMargin = dp(14); c.addView(i, p);
        TextView t = text(title, 16, 0xFFFFFFFF); t.setMaxLines(2); t.setEllipsize(TextUtils.TruncateAt.END); in.addView(t);
        if (!more.isEmpty()) { TextView m = text(more, 14, SOFT); m.setMaxLines(2); m.setEllipsize(TextUtils.TruncateAt.END); put(in, m, dp(3), 0, 0); }
        put(in, text(info, 12.5f, DIM), dp(4), 0, 0);
        c.addView(in, new LinearLayout.LayoutParams(0, -2, 1));
        if (r != null) c.setOnClickListener(v -> r.run());
        put(list, c, dp(8), 0, 0);
        return c;
    }

    // ---- Добавление ----
    private void pick(boolean photo) {
        Intent i = photo && Build.VERSION.SDK_INT >= 33 ? new Intent(android.provider.MediaStore.ACTION_PICK_IMAGES).putExtra(android.provider.MediaStore.EXTRA_PICK_IMAGES_MAX, 20).setType("image/*")
                : new Intent(Intent.ACTION_GET_CONTENT).setType(photo ? "image/*" : "*/*").addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true);
        try { startActivityForResult(i, 1); } catch (ActivityNotFoundException e) { toast("На телефоне нет программы для выбора файлов"); }
    }
    @Override protected void onActivityResult(int q, int code, Intent d) {
        super.onActivityResult(q, code, d);
        if (q != 1 || code != RESULT_OK || d == null) return;
        List<Uri> l = new ArrayList<>();
        if (d.getClipData() != null) for (int i = 0; i < d.getClipData().getItemCount(); i++) l.add(d.getClipData().getItemAt(i).getUri()); else if (d.getData() != null) l.add(d.getData());
        send(() -> { String bad = null; for (Uri u : l) try { take(u); } catch (IOException | RuntimeException | OutOfMemoryError e) { bad = e instanceof IOException && e.getMessage() != null ? e.getMessage() : "Не удалось прочитать файл"; } return bad; });
    }
    private interface Job { String run() throws Exception; }
    /** Готовит файлы и сразу пробует отправить. Без связи они остаются в очереди и уйдут сами. */
    private void send(Job j) {
        status.setText("Добавляю…");
        android.content.Context c = getApplicationContext();
        net.execute(() -> {
            String said;
            try {
                String bad = j.run(), e = Outbox.flush(c);
                said = bad != null ? bad : e == null ? "Добавлено в область" : "Сохранено на телефоне, отправлю позже: " + e;
            } catch (Exception e) { said = e instanceof Proto.Refused || e.getMessage() == null ? Outbox.why(e) : e.getMessage(); }
            String s = said;
            runOnUiThread(() -> { Toast.makeText(c, s, Toast.LENGTH_LONG).show(); if (!isDestroyed() && visible && !reading()) load(); });
        });
    }
    /** Номер области нужен до отправки. У области без чатов и текстов его ещё нет: просим компьютер дать. */
    private String area() throws Exception {
        if (id.isEmpty()) try { id = Proto.str(ByteBuffer.wrap(call(query(8, "", false, "", "", false)))); } catch (Proto.Refused e) { throw e; } catch (IOException e) { throw new IOException("Эта область ещё пустая: для первого файла нужна связь с компьютером"); }
        return id;
    }
    private void take(Uri u) throws Exception {
        // Только чужие content://: свой внутренний файл отправить нельзя.
        if (!"content".equals(u.getScheme()) || "com.neoring.phone.files".equals(u.getAuthority())) throw new IOException("Недопустимый адрес");
        String name = null, type = getContentResolver().getType(u);
        try (Cursor c = getContentResolver().query(u, new String[]{OpenableColumns.DISPLAY_NAME}, null, null, null)) { if (c != null && c.moveToFirst()) name = c.getString(0); }
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        try (InputStream in = getContentResolver().openInputStream(u)) {
            if (in == null) throw new IOException("Нет файла");
            byte[] b = new byte[65536];
            for (int n; (n = in.read(b)) > 0; ) { o.write(b, 0, n); if (o.size() > LIMIT) throw new IOException("Файл больше 40 МБ не поместится: " + (name == null ? "" : name)); }
        }
        byte[] d = o.toByteArray();
        if (name == null || name.isEmpty()) name = stamp("Файл");
        if (type != null && (type.equals("image/heic") || type.equals("image/heif"))) { // такие снимки Windows без добавок не показывает
            Bitmap b = android.graphics.ImageDecoder.decodeBitmap(android.graphics.ImageDecoder.createSource(ByteBuffer.wrap(d)), (x, y, z) -> x.setAllocator(android.graphics.ImageDecoder.ALLOCATOR_SOFTWARE));
            ByteArrayOutputStream j = new ByteArrayOutputStream(); b.compress(Bitmap.CompressFormat.JPEG, 92, j); d = j.toByteArray(); name = name.replaceFirst("(?i)\\.hei[cf]$", "") + ".jpg";
        }
        if (name.matches("\\d+\\.\\w+") && type != null && type.startsWith("image/")) name = stamp("Фото") + name.substring(name.lastIndexOf('.')); // выбор фото вместо имени даёт номер
        if (name.lastIndexOf('.') < 1 && type != null) { String e = android.webkit.MimeTypeMap.getSingleton().getExtensionFromMimeType(type); if (e != null) name += "." + e; }
        Outbox.area(getApplicationContext(), area(), name, d);
    }
    private static String stamp(String s) { return s + " " + new SimpleDateFormat("yyyy-MM-dd HH-mm-ss", Locale.ROOT).format(new Date()); }

    // ---- Правка на месте ----
    /** Текст или своё сообщение, которое можно править прямо на странице. У нового текста имени ещё нет. */
    private final class Edit {
        EditText e; boolean chat, busy; String name, old, shown = ""; int n; Runnable then;
        String now() { return e.getText().toString().trim(); }
        boolean dirty() { return !now().equals(shown); }
    }
    private final List<Edit> edits = new ArrayList<>();
    private Edit editing;
    private LinearLayout bar;
    private Button cancel, ok;
    /** Выглядит как обычный текст. По нажатию курсор встаёт в это место и открывается клавиатура. */
    private EditText field(boolean chat, String name, int n, String old, float size) {
        Edit x = new Edit(); EditText e = x.e = new EditText(this);
        x.chat = chat; x.name = name; x.n = n; x.old = old; x.shown = old.replace("\r\n", "\n").trim();
        e.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES); e.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_EXTRACT_UI | android.view.inputmethod.EditorInfo.IME_FLAG_NO_FULLSCREEN);
        e.setBackground(null); e.setPadding(0, 0, 0, 0); e.setGravity(Gravity.TOP); e.setTextSize(size); e.setTextColor(SOFT); e.setHintTextColor(DIM); e.setLineSpacing(0, 1.12f); e.setText(x.shown);
        e.setOnFocusChangeListener((v, on) -> { if (on) begin(x); });
        edits.add(x);
        return e;
    }
    private void begin(Edit x) {
        Edit last = editing;
        editing = x; bar.setVisibility(View.VISIBLE); busy();
        if (last != null && last != x) save(last, null); // перешли к другому сообщению: прежнее сохраняем
    }
    private void busy() { boolean on = editing == null || !editing.busy; ok.setEnabled(on); cancel.setEnabled(on); ok.setText(on ? "Сохранить" : "Сохраняю…"); }
    private void end(Edit x) {
        if (editing != x) return;
        editing = null; bar.setVisibility(View.GONE);
        getSystemService(android.view.inputmethod.InputMethodManager.class).hideSoftInputFromWindow(x.e.getWindowToken(), 0);
        page.requestFocus();
    }
    private void undo() {
        Edit x = editing;
        if (x == null) return;
        x.e.setText(x.shown); end(x);
        if (x.name == null) leave();
    }
    /** Сохраняет на компьютере. Если не вышло, написанное остаётся на экране. then: что сделать после удачи. */
    private void save(Edit x, Runnable then) {
        String t = x.now(), bad = null;
        if (x.busy) { if (then != null) x.then = then; return; }
        if (!x.dirty()) { if (then != null) { end(x); then.run(); } return; }
        if (t.isEmpty()) bad = "Пустой текст сохранить нельзя";
        else if (t.getBytes(StandardCharsets.UTF_8).length > 60000) bad = "Слишком длинный текст";
        if (bad != null) { toast(bad); keep(x); return; }
        x.busy = true; x.then = then; busy();
        Runnable no = () -> { x.busy = false; x.then = null; keep(x); toast("Не сохранено. " + status.getText()); };
        if (x.name == null) { ask(10, false, "", t, false, r -> { id = Proto.str(ByteBuffer.wrap(r)); x.busy = false; x.shown = t; toast("Текст добавлен"); end(x); leave(); }, no); return; }
        byte[] a = x.old.getBytes(StandardCharsets.UTF_8), b = t.getBytes(StandardCharsets.UTF_8);
        ask(12, x.chat, x.name, "", false, ByteBuffer.allocate(8 + a.length + b.length).putInt(x.n).putInt(a.length).put(a).put(b).array(), r -> {
            x.busy = false; x.old = x.shown = t; busy();
            if (!x.chat) status.setText(t.split("\n", 2)[0]);
            Runnable next = x.then; x.then = null;
            if (next != null) save(x, next); // пока сохраняли, могли дописать
        }, no);
    }
    private void keep(Edit x) { if (!edits.contains(x)) return; editing = x; bar.setVisibility(View.VISIBLE); busy(); }
    private Edit unsaved() { for (Edit x : edits) if (x.busy || x.dirty()) return x; return null; }
    private void write() {
        open();
        status.setText("Новый текст");
        EditText e = field(false, null, 0, "", 16); e.setHint("Пишите здесь. Первая строка станет названием"); e.setMinLines(8);
        put(page, e, dp(10), dp(4), dp(4));
        e.requestFocus();
        e.post(() -> getSystemService(android.view.inputmethod.InputMethodManager.class).showSoftInput(e, 0));
    }

    // ---- Аудио ----
    @SuppressWarnings("deprecation") private void record() {
        if (rec != null) return;
        if (RecordService.state == RecordService.RECORDING || RecordService.state == RecordService.STARTING) { toast("Сейчас идёт запись в кольце"); return; }
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) { requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 1); return; }
        quiet();
        MediaRecorder r = Build.VERSION.SDK_INT >= 31 ? new MediaRecorder(this) : new MediaRecorder();
        try {
            r.setAudioSource(MediaRecorder.AudioSource.MIC); r.setOutputFormat(MediaRecorder.OutputFormat.MPEG_4); r.setAudioEncoder(MediaRecorder.AudioEncoder.AAC);
            r.setAudioChannels(1); r.setAudioSamplingRate(44100); r.setAudioEncodingBitRate(96000); r.setMaxFileSize(LIMIT - (1 << 20));
            r.setOnInfoListener((m, what, x) -> { if (what == MediaRecorder.MEDIA_RECORDER_INFO_MAX_FILESIZE_REACHED) stop(true); });
            r.setOutputFile(temp); r.prepare(); r.start();
        } catch (IOException | RuntimeException e) { r.release(); toast("Не удалось начать запись: возможно, микрофон занят"); return; }
        rec = r; since = SystemClock.elapsedRealtime();
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        add.setVisibility(View.GONE); voice.setVisibility(View.VISIBLE); tick();
    }
    @Override public void onRequestPermissionsResult(int code, String[] p, int[] r) { if (r.length > 0 && r[0] == PackageManager.PERMISSION_GRANTED) record(); else toast("Без доступа к микрофону записать аудио нельзя"); }
    private void tick() { ui.removeCallbacks(tick); if (rec == null) return; long s = (SystemClock.elapsedRealtime() - since) / 1000; clock.setText(String.format(Locale.ROOT, "●  Запись %d:%02d", s / 60, s % 60)); ui.postDelayed(tick, 250); }
    private void stop(boolean keep) {
        if (rec == null) return;
        MediaRecorder r = rec; rec = null; boolean ok = true;
        try { r.stop(); } catch (RuntimeException e) { ok = false; }
        r.release();
        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        voice.setVisibility(View.GONE); add.setVisibility(reading() ? View.GONE : View.VISIBLE);
        if (!keep || !ok) { temp.delete(); toast(keep ? "Слишком коротко, запись не сохранена" : "Запись удалена"); return; }
        File done = new File(getCacheDir(), "area-" + SystemClock.elapsedRealtime() + ".m4a"); String name = stamp("Аудио") + ".m4a";
        if (!temp.renameTo(done)) { toast("Не удалось сохранить запись"); return; }
        android.content.Context c = getApplicationContext();
        // Файл стираем, только когда он уже в очереди: без связи с пустой областью запись останется в общих голосовых.
        send(() -> {
            byte[] d = java.nio.file.Files.readAllBytes(done.toPath());
            String said = null;
            try { Outbox.area(c, area(), name, d); }
            catch (Exception e) { StringBuilder x = new StringBuilder(); for (byte b : Proto.random16()) x.append(String.format("%02x", b)); java.nio.file.Files.write(new File(Outbox.dir(c), x + "_" + name.substring(6)).toPath(), d); Outbox.retryLater(c); said = "Область недоступна, запись уйдёт в голосовые сообщения"; }
            done.delete();
            return said;
        });
    }
    private void quiet() { if (player != null) { player.release(); player = null; } if (!playing.isEmpty()) { playing = ""; if (loaded && !reading()) state(); } }
    /** Повторное нажатие останавливает. */
    private void play(String chat, String f) {
        String key = chat + "/" + f;
        if (key.equals(playing)) { quiet(); return; }
        quiet(); playing = key; status.setText("Загружаю аудио…");
        ask(6, true, chat, f, false, d -> {
            if (!key.equals(playing) || !visible) return;
            File to = new File(Files.dir(this), new File(f).getName());
            java.nio.file.Files.write(to.toPath(), d);
            MediaPlayer p = player = new MediaPlayer();
            p.setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build());
            p.setOnCompletionListener(x -> quiet());
            p.setOnErrorListener((x, a, b) -> { quiet(); toast("Телефон не смог проиграть это аудио"); return true; });
            try { p.setDataSource(to.getPath()); p.prepare(); p.start(); status.setText("Играет. Нажмите ещё раз, чтобы остановить"); }
            catch (IOException e) { quiet(); toast("Телефон не смог проиграть это аудио"); }
        }, () -> playing = "");
    }

    // ---- Один чат или текст ----
    private void show(Row r) {
        boolean chat = r.kind == 1;
        open();
        status.setText("Загружаю…");
        ask(5, chat, r.name, "", false, d -> {
            String s = new String(d, StandardCharsets.UTF_8);
            status.setText(r.title);
            if (chat) chat(r.name, r.who, new JSONObject(s)); else page(r, s);
        }, null);
    }
    private void open() {
        turn++; ui.removeCallbacks(poll); quiet();
        edits.clear(); page.removeAllViews();
        listScroll.setVisibility(View.GONE); top.setVisibility(View.GONE); edit.setVisibility(View.GONE); add.setVisibility(View.GONE); pageScroll.setVisibility(View.VISIBLE); pageScroll.scrollTo(0, 0);
        page.requestFocus();
    }
    private void hint(String s) { put(page, text(s, 12.5f, DIM), dp(2), dp(4), dp(4)); }
    private void page(Row r, String s) {
        page.removeAllViews();
        hint("Нажмите на текст, чтобы изменить");
        EditText e = field(false, r.name, 0, s, 16); e.setMinHeight(dp(240)); // нажать можно и под коротким текстом
        put(page, e, dp(8), dp(4), dp(4));
    }
    private void chat(String name, String who, JSONObject o) throws JSONException {
        JSONArray all = o.getJSONArray("Messages");
        for (int i = 0; i < all.length(); i++) {
            JSONObject m = all.getJSONObject(i);
            boolean mine = m.optBoolean("Mine");
            LinearLayout c = column();
            c.setBackground(box(mine ? 0xFF2A1530 : BOX, mine ? MG : LINE)); c.setPadding(dp(16), dp(12), dp(16), dp(12));
            String at = m.isNull("At") ? "" : m.optString("At").replace('T', ' '), body = m.isNull("Text") ? "" : m.optString("Text").trim();
            c.addView(text((mine ? "Вы" : who(who)) + (at.length() >= 16 ? " · " + at.substring(8, 10) + "." + at.substring(5, 7) + " " + at.substring(11, 16) : ""), 12.5f, mine ? SOFT : DIM));
            if (mine && !body.isEmpty()) { if (edits.isEmpty()) hint("Нажмите на своё сообщение, чтобы изменить"); put(c, field(true, name, i, body, 15.5f), dp(4), 0, 0); }
            else if (!body.isEmpty()) { TextView t = text("", 15.5f, SOFT); t.setText(GrokActivity.rich(body)); t.setTextIsSelectable(true); put(c, t, dp(4), 0, 0); }
            JSONArray files = m.optJSONArray("Files");
            for (int k = 0; files != null && k < files.length(); k++) file(c, name, files.getString(k));
            put(page, c, dp(10), mine ? dp(36) : 0, mine ? 0 : dp(20));
        }
        pageScroll.post(() -> pageScroll.fullScroll(View.FOCUS_DOWN)); // последние сообщения внизу
    }
    private void file(LinearLayout to, String chat, String f) {
        boolean audio = f.matches(AUDIO);
        TextView t = text((audio ? "▶  " : "📎 ") + f, 14.5f, CY);
        t.setPadding(0, dp(12), 0, dp(12)); t.setOnClickListener(v -> { if (audio) play(chat, f); else open(chat, f); }); t.setContentDescription((audio ? "Послушать " : "Открыть файл ") + f);
        if (f.matches(IMAGE)) {
            ImageView v = new ImageView(this);
            v.setAdjustViewBounds(true); v.setMaxHeight(dp(360)); v.setMinimumHeight(dp(80)); v.setContentDescription("Картинка " + f); v.setOnClickListener(x -> open(chat, f));
            put(to, v, dp(8), 0, 0);
            thumb(v, chat, f, 0, () -> { to.removeView(v); to.addView(t); });
        } else to.addView(t);
    }
    private void open(String chat, String f) {
        CharSequence before = status.getText();
        status.setText("Загружаю файл…");
        ask(6, true, chat, f, false, d -> {
            File to = new File(Files.dir(this), new File(f).getName());
            java.nio.file.Files.write(to.toPath(), d);
            status.setText(before);
            view(new Intent(Intent.ACTION_VIEW).setDataAndType(Files.uri(to), getContentResolver().getType(Files.uri(to))).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION), "На телефоне нет программы для такого файла");
        }, null);
    }
    private void view(Intent i, String no) { try { startActivity(i); } catch (ActivityNotFoundException e) { toast(no); } }
}
