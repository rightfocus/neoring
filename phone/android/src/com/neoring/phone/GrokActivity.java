package com.neoring.phone;

import android.app.AlertDialog;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.graphics.Typeface;
import android.os.Bundle;
import android.speech.RecognizerIntent;
import android.text.InputType;
import android.text.SpannableStringBuilder;
import android.text.Spanned;
import android.text.TextUtils;
import android.text.style.ForegroundColorSpan;
import android.text.style.StyleSpan;
import android.text.style.TypefaceSpan;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.List;
import java.util.Locale;
import java.util.TreeMap;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** Сессии Grok Build на компьютере: задания текстом или голосом, ответы, разрешения на каждое действие. */
public class GrokActivity extends Screen {
    private static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8, SOFT = 0xFFD8F6FF, DIM = 0xFF8FB4C8, LINE = 0xFF2B5C74, BOX = 0xFF111A2B;
    private final ExecutorService net = Executors.newSingleThreadExecutor();
    private final TreeMap<Integer, View> rows = new TreeMap<>();
    private final List<String> folders = new ArrayList<>();
    private LinearLayout list, chat, log, asks;
    private ScrollView listScroll, logScroll;
    private TextView status, head;
    private EditText input, voice;
    private Button send, auto;
    private String pc, id;
    private volatile int turn; // страница сменилась: ответы для прежней не нужны
    private boolean busy, autoOn, open, resumed;
    private interface Reply { void run(JSONObject o) throws JSONException; }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        pc = Outbox.code(this);
        LinearLayout all = column();
        status = text("", 14, DIM);
        status.setPadding(dp(16), dp(2), dp(16), dp(6));
        all.addView(status);
        list = column(); list.setPadding(dp(16), 0, dp(16), dp(28));
        listScroll = new ScrollView(this); listScroll.addView(list);
        all.addView(listScroll, new LinearLayout.LayoutParams(-1, 0, 1));
        chat = column(); chat.setVisibility(View.GONE);
        head = text("", 13, DIM); head.setPadding(dp(16), 0, dp(16), dp(4)); chat.addView(head);
        log = column(); log.setPadding(dp(16), 0, dp(16), dp(12));
        logScroll = new ScrollView(this); logScroll.addView(log);
        logScroll.addOnLayoutChangeListener((v, l, t, r, m, ol, ot, or, om) -> { int less = (om - ot) - (m - t); if (om > ot && less > 0) logScroll.post(() -> logScroll.scrollBy(0, less)); }); // клавиатура и вопрос не закрывают последний ответ
        chat.addView(logScroll, new LinearLayout.LayoutParams(-1, 0, 1));
        asks = column(); asks.setPadding(dp(16), 0, dp(16), 0); chat.addView(asks);
        LinearLayout foot = column(); foot.setPadding(dp(16), dp(8), dp(16), dp(10)); 
        input = field(foot, "Что сделать?", true); input.setMaxLines(5);
        LinearLayout r = new LinearLayout(this);
        auto = button("", LINE, this::askAuto);
        send = button("Отправить", MG, () -> { if (busy) act("stop", null, null); else say(); });
        r.addView(button("Голос", CY, () -> speak(input)), part(1)); r.addView(auto, part(1.5f)); r.addView(send, part(1.3f));
        put(foot, r, dp(8));
        chat.addView(foot);
        all.addView(chat, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(framed("Grok", all));
        id = b == null ? null : b.getString("id");
    }
    @Override protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); b.putString("id", id); }
    @Override void back() {
        if (id == null) { super.back(); return; }
        id = null; turn++;
        getSystemService(android.view.inputmethod.InputMethodManager.class).hideSoftInputFromWindow(input.getWindowToken(), 0);
        page();
    }
    @Override protected void onStart() {
        super.onStart();
        if (!pc.equals(Outbox.code(this))) { finish(); return; } // выбран другой компьютер
        resumed = true; turn++; page();
    }
    @Override protected void onStop() { super.onStop(); resumed = false; turn++; }
    @Override protected void onDestroy() { super.onDestroy(); net.shutdownNow(); }

    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private LinearLayout column() { LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.VERTICAL); return l; }
    private android.graphics.drawable.Drawable box(int fill, int line) { return Look.soft(this, fill, line); }
    private TextView text(CharSequence s, float size, int color) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(color); t.setLineSpacing(0, 1.12f); return t; }
    private static void put(LinearLayout to, View v, int top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = top; to.addView(v, p); }
    private LinearLayout.LayoutParams part(float w) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -2, w); p.rightMargin = dp(4); p.leftMargin = dp(4); return p; }
    private Button button(String s, int line, Runnable r) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setTextColor(0xFFFFFFFF); b.setBackground(box(BOX, line)); b.setStateListAnimator(null); b.setMinHeight(dp(48)); b.setMinWidth(0); b.setMinimumWidth(0); b.setPadding(dp(6), 0, dp(6), 0);
        b.setOnClickListener(v -> r.run());
        return b;
    }
    private EditText field(LinearLayout to, String hint, boolean many) {
        EditText e = new EditText(this);
        e.setHint(hint); e.setTextColor(0xFFFFFFFF); e.setHintTextColor(DIM); e.setTextSize(16); e.setBackground(box(BOX, LINE)); e.setPadding(dp(12), dp(10), dp(12), dp(10));
        e.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES | (many ? InputType.TYPE_TEXT_FLAG_MULTI_LINE : 0));
        put(to, e, dp(4));
        return e;
    }
    /** Слова распознаёт голосовой ввод самого телефона: микрофон включает он, а не NeoRing. */
    private void speak(EditText to) {
        voice = to;
        try { startActivityForResult(new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM).putExtra(RecognizerIntent.EXTRA_LANGUAGE, "ru-RU").putExtra(RecognizerIntent.EXTRA_PROMPT, "Скажите, что сделать"), 1); }
        catch (ActivityNotFoundException e) { status.setText("На телефоне нет голосового ввода. Можно нажать микрофон на клавиатуре."); }
    }
    @Override protected void onActivityResult(int q, int code, Intent d) {
        super.onActivityResult(q, code, d);
        List<String> l = d == null ? null : d.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS);
        if (code != RESULT_OK || l == null || l.isEmpty() || voice == null) return;
        String was = voice.getText().toString().trim();
        voice.setText(was.isEmpty() ? l.get(0) : was + " " + l.get(0)); voice.setSelection(voice.length());
    }

    private static JSONObject q(String op, String id) { try { return new JSONObject().put("op", op).put("id", id); } catch (JSONException e) { throw new RuntimeException(e); } }
    private JSONObject exchange(JSONObject q) throws Exception {
        Outbox.Link l = Outbox.link(this);
        return new JSONObject(new String(l.proto.grok(l.pc, q.toString().getBytes(StandardCharsets.UTF_8)), StandardCharsets.UTF_8));
    }
    private void ask(JSONObject q, Reply ok, Runnable bad) {
        int mine = turn;
        net.execute(() -> {
            try { JSONObject o = exchange(q); runOnUiThread(() -> { if (mine != turn) return; try { ok.run(o); } catch (JSONException e) { status.setText("Компьютер ответил непонятно."); } }); }
            catch (Exception e) { String why = Outbox.why(e); runOnUiThread(() -> { if (mine != turn) return; status.setText(why + "."); if (bad != null) bad.run(); }); }
        });
    }
    private void act(String op, String key, Object v) { try { ask(key == null ? q(op, id) : q(op, id).put(key, v), o -> { }, null); } catch (JSONException e) { throw new RuntimeException(e); } }

    private void page() {
        boolean one = id != null;
        listScroll.setVisibility(one ? View.GONE : View.VISIBLE); chat.setVisibility(one ? View.VISIBLE : View.GONE);
        status.setText("Связываюсь с компьютером…");
        if (one) watch(); else load();
    }

    // ---- Список ----
    private void load() {
        ask(q("list", ""), o -> {
            list.removeAllViews(); folders.clear();
            JSONArray f = o.getJSONArray("folders"), s = o.getJSONArray("sessions");
            for (int i = 0; i < f.length(); i++) folders.add(f.getString(i));
            put(list, button("＋  Новое задание", MG, this::create), dp(6));
            for (int i = 0; i < s.length(); i++) card(s.getJSONObject(i));
            status.setText(s.length() == 0 ? "Сессий пока нет. Начните с нового задания." : "Сессии Grok Build на компьютере");
        }, null);
    }
    private static String last(String path) { String p = path.replaceAll("[\\\\/]+$", ""); return p.substring(Math.max(p.lastIndexOf('\\'), p.lastIndexOf('/')) + 1); }
    private void card(JSONObject s) throws JSONException {
        boolean ask = s.getBoolean("ask"), work = s.getBoolean("busy");
        LinearLayout c = column();
        c.setBackground(box(BOX, ask ? MG : work ? CY : LINE)); c.setPadding(dp(14), dp(12), dp(14), dp(12));
        String t = s.getString("title").trim(), key = s.getString("id"); long at = s.getLong("time");
        TextView v = text(t.isEmpty() ? "Без названия" : t, 16, 0xFFFFFFFF); v.setMaxLines(2); v.setEllipsize(TextUtils.TruncateAt.END); c.addView(v);
        put(c, text(last(s.getString("cwd")) + (at > 0 ? " · " + new SimpleDateFormat("d MMMM, HH:mm", new Locale("ru")).format(new Date(at)) : ""), 12.5f, DIM), dp(5));
        if (ask || work || s.getBoolean("open")) put(c, text(ask ? "Ждёт вашего разрешения" : work ? "Работает…" : "Открыта на компьютере", 13, ask ? MG : CY), dp(4));
        c.setOnClickListener(x -> show(key));
        put(list, c, dp(10));
    }
    private void create() {
        LinearLayout f = column(); f.setPadding(dp(20), dp(8), dp(20), dp(8));
        EditText name = field(f, "Название проекта", false), what = field(f, "Что сделать? Например: игра «Змейка», открывается в браузере", true);
        what.setMinLines(3); what.setMaxLines(8); what.setGravity(android.view.Gravity.TOP);
        String[] cwd = {""};
        LinearLayout r = new LinearLayout(this);
        Button[] pick = {null};
        pick[0] = button("Папка: новая", LINE, () -> {
            List<String> n = new ArrayList<>(); n.add("Новая папка для проекта"); n.addAll(folders);
            new AlertDialog.Builder(this).setTitle("Где работать?").setItems(n.toArray(new String[0]), (d, i) -> { cwd[0] = i == 0 ? "" : n.get(i); name.setVisibility(i == 0 ? View.VISIBLE : View.GONE); pick[0].setText(i == 0 ? "Папка: новая" : "Папка: " + last(n.get(i))); }).show();
        });
        r.addView(button("Голос", CY, () -> speak(what)), part(1)); r.addView(pick[0], part(1.6f));
        put(f, r, dp(8));
        put(f, text("Grok спросит вас здесь, прежде чем менять файлы и выполнять команды. Смотреть файлы он может без вопроса.", 13, DIM), dp(10));
        ScrollView v = new ScrollView(this); v.addView(f);
        AlertDialog d = new AlertDialog.Builder(this).setTitle("Новое задание").setView(v).setPositiveButton("Начать", null).setNegativeButton("Отмена", null).create();
        d.getWindow().setBackgroundDrawable(new android.graphics.drawable.InsetDrawable(Look.sheet(this), dp(16)));
        d.getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        d.show();
        d.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(x -> {
            String n = name.getText().toString().trim(), t = what.getText().toString().trim();
            if (cwd[0].isEmpty() && n.isEmpty()) { name.setError("Придумайте название"); return; }
            if (t.isEmpty()) { what.setError("Напишите, что сделать"); return; }
            x.setEnabled(false); status.setText("Передаю компьютеру…");
            try { ask(q("new", "").put("name", n).put("cwd", cwd[0]).put("text", t), o -> { d.dismiss(); show(o.getString("id")); }, () -> { x.setEnabled(true); what.setError(status.getText()); }); }
            catch (JSONException e) { throw new RuntimeException(e); }
        });
    }

    // ---- Сессия ----
    private void show(String key) { id = key; turn++; input.setText(""); page(); }
    private void say() {
        String t = input.getText().toString().trim();
        if (t.isEmpty()) return;
        send.setEnabled(false);
        try { ask(q("send", id).put("text", t), o -> { input.setText(""); send.setEnabled(true); }, () -> send.setEnabled(true)); } catch (JSONException e) { throw new RuntimeException(e); }
    }
    private void askAuto() {
        if (autoOn) { act("auto", "on", false); return; }
        new AlertDialog.Builder(this).setTitle("Работать без вопросов?").setMessage("В этой сессии Grok сам будет менять файлы и выполнять любые команды на компьютере, не спрашивая вас. Вернуть вопросы можно этой же кнопкой.")
                .setPositiveButton("Да, без вопросов", (d, w) -> act("auto", "on", true)).setNegativeButton("Нет, спрашивать", null).show();
    }
    /** Держит связь, пока сессия на экране: компьютер отвечает сразу, как только появилось новое. */
    private void watch() {
        rows.clear(); log.removeAllViews(); asks.removeAllViews(); head.setText(""); paint(false, false, false);
        int mine = turn; String key = id;
        new Thread(() -> {
            long since = 0; String now = key;
            while (mine == turn) {
                try {
                    JSONObject o = exchange(q("state", now).put("since", since).put("wait", since == 0 ? 0 : 8));
                    since = o.getLong("rev"); now = o.getString("id");
                    runOnUiThread(() -> { if (mine == turn) try { draw(o); } catch (JSONException e) { status.setText("Компьютер ответил непонятно."); } });
                } catch (Exception e) {
                    String why = Outbox.why(e);
                    runOnUiThread(() -> { if (mine == turn) status.setText(why + ". Пробую ещё…"); });
                    try { Thread.sleep(3000); } catch (InterruptedException x) { return; }
                }
            }
        }).start();
    }
    private void paint(boolean work, boolean free, boolean elsewhere) {
        busy = work; autoOn = free; open = elsewhere;
        send.setText(work ? "Стоп" : "Отправить"); auto.setText(free ? "Без вопросов" : "Спрашивает"); auto.setBackground(box(BOX, free ? MG : LINE));
        auto.setContentDescription(free ? "Сейчас работает без вопросов. Вернуть вопросы" : "Сейчас спрашивает разрешение. Изменить");
    }
    private void draw(JSONObject o) throws JSONException {
        id = o.getString("id");
        paint(o.getBoolean("busy"), o.getBoolean("auto"), o.getBoolean("open"));
        head.setText(o.getString("title").trim() + "\n" + o.getString("cwd"));
        boolean end = log.getHeight() - logScroll.getScrollY() - logScroll.getHeight() < dp(120);
        JSONArray l = o.getJSONArray("log"), a = o.getJSONArray("ask");
        int first = o.getInt("first");
        while (!rows.isEmpty() && rows.firstKey() < first) log.removeView(rows.pollFirstEntry().getValue());
        for (int i = 0; i < l.length(); i++) row(l.getJSONObject(i));
        asks.removeAllViews();
        if (a.length() > 0) question(a.getJSONObject(0));
        status.setText(a.length() > 0 ? "Grok ждёт вашего ответа" : busy ? "Grok работает…" : open ? "Открыта на компьютере: здесь можно смотреть. Чтобы писать отсюда, закройте её там." : "Готов к заданию");
        if (l.length() > 0 && end) logScroll.post(() -> logScroll.scrollTo(0, log.getHeight()));
    }
    private void row(JSONObject e) throws JSONException {
        int n = e.getInt("n"); String k = e.getString("k"), t = e.getString("t").trim(); boolean tool = k.equals("t"), mine = k.equals("u");
        TextView v = (TextView) rows.get(n);
        if (v == null) {
            v = text("", tool ? 13 : 15.5f, tool ? DIM : k.equals("e") ? MG : SOFT);
            v.setTextIsSelectable(true);
            if (tool) { v.setMaxLines(3); v.setEllipsize(TextUtils.TruncateAt.END); v.setPadding(dp(12), dp(2), 0, dp(2)); }
            else { v.setBackground(box(mine ? 0xFF2A1530 : BOX, mine || k.equals("e") ? MG : LINE)); v.setPadding(dp(12), dp(10), dp(12), dp(10)); }
            LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2);
            p.topMargin = dp(tool ? 4 : 10); if (mine) p.leftMargin = dp(36);
            log.addView(v, rows.headMap(n).size(), p);
            rows.put(n, v);
        }
        v.setText(tool ? (e.getBoolean("d") ? "✓ " : "… ") + t : mine ? t : rich(t));
    }
    /** Жирный текст и код из разметки ответа. */
    static CharSequence rich(String s) {
        SpannableStringBuilder b = new SpannableStringBuilder();
        java.util.regex.Matcher m = java.util.regex.Pattern.compile("\\*\\*([^*\\n]+)\\*\\*|```[^\\n]*\\n(.*?)(?:```|$)|`([^`\\n]+)`|(?m:^#{1,4} +(.+)$)", java.util.regex.Pattern.DOTALL).matcher(s);
        int at = 0;
        while (m.find()) {
            b.append(s, at, m.start()); at = m.end();
            boolean bold = m.group(1) != null || m.group(4) != null; int from = b.length();
            b.append(m.group(1) != null ? m.group(1) : m.group(2) != null ? m.group(2) : m.group(3) != null ? m.group(3) : m.group(4).split("\n", 2)[0]);
            if (m.group(4) != null && m.group(4).indexOf('\n') >= 0) at = m.start(4) + m.group(4).indexOf('\n');
            b.setSpan(bold ? new StyleSpan(Typeface.BOLD) : new TypefaceSpan("monospace"), from, b.length(), Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
            if (!bold) b.setSpan(new ForegroundColorSpan(CY), from, b.length(), Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
        }
        return b.append(s, at, s.length());
    }
    private void question(JSONObject a) throws JSONException {
        String key = a.getString("id");
        LinearLayout c = column(); c.setBackground(box(0xFF1C1030, MG)); c.setPadding(dp(12), dp(10), dp(12), dp(10));
        c.addView(text(a.getString("title"), 16, 0xFFFFFFFF));
        TextView d = text(a.getString("detail"), 13.5f, SOFT); d.setTypeface(Typeface.MONOSPACE); d.setTextIsSelectable(true);
        ScrollView s = new ScrollView(this) { @Override protected void onMeasure(int w, int h) { super.onMeasure(w, View.MeasureSpec.makeMeasureSpec(dp(190), View.MeasureSpec.AT_MOST)); } };
        s.addView(d); put(c, s, dp(6));
        LinearLayout r = new LinearLayout(this);
        r.addView(button("Разрешить", CY, () -> answer(key, true)), part(1)); r.addView(button("Отклонить", MG, () -> answer(key, false)), part(1));
        put(c, r, dp(8));
        put(asks, c, dp(6));
    }
    private void answer(String key, boolean yes) { asks.removeAllViews(); try { ask(q("answer", id).put("ask", key).put("yes", yes), o -> { }, null); } catch (JSONException e) { throw new RuntimeException(e); } }
}
