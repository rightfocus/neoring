package com.neoring.phone;

import android.app.Activity;
import android.app.AlertDialog;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Bundle;
import android.text.InputType;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** Действия на VDS. Телефон просит компьютер по Wi-Fi, а тот входит на сервер по SSH. */
public class ServerActivity extends Activity {
    private static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8, SOFT = 0xFFD8F6FF, DIM = 0xFF8FB4C8;
    private final ExecutorService net = Executors.newSingleThreadExecutor();
    private LinearLayout acts;
    private TextView status, output;
    private boolean ready;

    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private GradientDrawable frame(int color) { GradientDrawable g = new GradientDrawable(); g.setColor(0xFF111A2B); g.setStroke(dp(1), color); return g; }
    private TextView text(String s, float size, int color) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(color); return t; }
    private Button button(String s, int color, View.OnClickListener l) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setTextColor(0xFFFFFFFF); b.setBackground(frame(color)); b.setStateListAnimator(null); b.setMinHeight(dp(48)); b.setMinimumHeight(dp(48));
        b.setOnClickListener(l);
        return b;
    }
    private static void put(LinearLayout to, View v, int top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = top; to.addView(v, p); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL); box.setPadding(dp(18), dp(16), dp(18), dp(24));
        put(box, text("Сервер", 24, 0xFFFFFFFF), 0);
        put(box, status = text("", 14, DIM), dp(4));
        put(box, output = text("", 12.5f, SOFT), dp(12));
        output.setTypeface(Typeface.MONOSPACE); output.setTextIsSelectable(true); output.setBackground(frame(0xFF2B5C74)); output.setPadding(dp(12), dp(12), dp(12), dp(12)); output.setVisibility(View.GONE);
        acts = new LinearLayout(this); acts.setOrientation(LinearLayout.VERTICAL);
        put(box, acts, dp(4));
        put(box, button("Добавить действие", MG, v -> edit("", "", "", false)), dp(16));
        put(box, button("Обновить", CY, v -> load()), dp(8));
        ScrollView s = new ScrollView(this);
        s.setFitsSystemWindows(true); s.addView(box);
        setContentView(s);
    }
    @Override protected void onStart() { super.onStart(); load(); }
    @Override protected void onDestroy() { super.onDestroy(); net.shutdownNow(); }

    private void show(String s) { output.setText(s); output.setVisibility(View.VISIBLE); }
    private void load() { ask(1, false); }
    /** Любой ответ, кроме вывода команды, содержит свежий список действий. */
    private void ask(int op, boolean flag, String... args) {
        status.setText("Связываюсь с компьютером…");
        net.execute(() -> {
            try {
                Outbox.Link l = Outbox.link(this);
                ByteBuffer b = ByteBuffer.wrap(l.proto.server(l.pc, op, flag, args));
                runOnUiThread(() -> fill(b));
            } catch (Exception e) { runOnUiThread(() -> status.setText(Outbox.why(e) + ".")); }
        });
    }
    private void fill(ByteBuffer b) {
        String who = Proto.str(b);
        ready = !who.isEmpty();
        status.setText(ready ? "Вход выполнен: " + who : "Вход не выполнен. Откройте на компьютере NeoRingLink → «Сервер» и войдите там: пароль останется на компьютере.");
        acts.removeAllViews();
        while (b.hasRemaining()) {
            String id = Proto.str(b), name = Proto.str(b), cmd = Proto.str(b); boolean ask = b.get() != 0;
            LinearLayout r = new LinearLayout(this);
            Button run = button(name, ready ? CY : 0xFF2B5C74, v -> start(id, name, ask)), more = button("⋮", 0xFF2B5C74, v -> edit(id, name, cmd, ask));
            more.setContentDescription("Изменить: " + name);
            r.addView(run, new LinearLayout.LayoutParams(0, -2, 1));
            LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(dp(52), -2); p.leftMargin = dp(8);
            r.addView(more, p);
            put(acts, r, dp(8));
        }
    }
    private void start(String id, String name, boolean ask) {
        if (!ready) { show("Сначала войдите на сервер на компьютере: NeoRingLink → «Сервер»."); return; }
        if (ask) new AlertDialog.Builder(this).setMessage("Выполнить «" + name + "» на сервере?").setPositiveButton("Выполнить", (d, w) -> run(id, name)).setNegativeButton("Отмена", null).show();
        else run(id, name);
    }
    private void run(String id, String name) {
        show("Выполняю «" + name + "»…");
        net.execute(() -> {
            String s;
            try { Outbox.Link l = Outbox.link(this); s = new String(l.proto.server(l.pc, 2, false, id), StandardCharsets.UTF_8); }
            catch (Exception e) { s = Outbox.why(e) + "."; }
            String t = s;
            runOnUiThread(() -> show(name + "\n\n" + t));
        });
    }
    private EditText field(LinearLayout to, String hint, String value, int type) {
        EditText e = new EditText(this);
        e.setHint(hint); e.setInputType(type); e.setText(value);
        put(to, e, dp(8));
        return e;
    }
    private void edit(String id, String name, String cmd, boolean ask) {
        LinearLayout f = new LinearLayout(this);
        f.setOrientation(LinearLayout.VERTICAL); f.setPadding(dp(20), dp(8), dp(20), 0);
        EditText n = field(f, "Название", name, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
        EditText c = field(f, "Команда для сервера", cmd, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        c.setTypeface(Typeface.MONOSPACE); c.setTextSize(14); c.setMaxLines(8);
        CheckBox q = new CheckBox(this);
        q.setText("Спрашивать перед запуском"); q.setChecked(ask);
        put(f, q, dp(8));
        AlertDialog.Builder d = new AlertDialog.Builder(this).setTitle(id.isEmpty() ? "Новое действие" : "Изменить действие").setView(f)
                .setPositiveButton("Сохранить", (x, w) -> {
                    if (n.getText().toString().trim().isEmpty() || c.getText().toString().trim().isEmpty()) { show("Заполните название и команду."); return; }
                    ask(3, q.isChecked(), id, n.getText().toString(), c.getText().toString());
                }).setNegativeButton("Отмена", null);
        if (!id.isEmpty()) d.setNeutralButton("Удалить", (x, w) -> ask(4, false, id));
        AlertDialog a = d.create();
        a.getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        a.show();
    }
}
