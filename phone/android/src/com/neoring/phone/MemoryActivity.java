package com.neoring.phone;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Bundle;
import android.text.InputType;
import android.util.LruCache;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.BaseAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.TextView;
import java.io.File;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.List;
import java.util.Locale;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** Общая память: одни и те же скриншоты и промты на всех устройствах. */
public class MemoryActivity extends Activity {
    private static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8, SOFT = 0xFFD8F6FF, DIM = 0xFF8FB4C8;
    interface Job { void run(Outbox.Link l) throws Exception; }
    private final ExecutorService net = Executors.newFixedThreadPool(2); // компьютер принимает до четырёх связей сразу
    private final LruCache<String, Bitmap> thumbs = new LruCache<String, Bitmap>(24 << 20) { @Override protected int sizeOf(String k, Bitmap b) { return b.getByteCount(); } };
    private final List<Proto.Item> items = new ArrayList<>();
    private final Cards cards = new Cards();
    private EditText prompt;
    private TextView status;
    private volatile Outbox.Link link;

    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private GradientDrawable frame(int color) { GradientDrawable g = new GradientDrawable(); g.setColor(0xFF111A2B); g.setStroke(dp(1), color); return g; }
    private TextView text(String s, float size, int color) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(color); return t; }
    private Button button(String s, int color, Runnable r) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(14); b.setTextColor(0xFFFFFFFF); b.setBackground(frame(color)); b.setStateListAnimator(null); b.setMinHeight(dp(44)); b.setMinimumHeight(dp(44)); b.setPadding(dp(6), 0, dp(6), 0);
        b.setOnClickListener(v -> r.run());
        return b;
    }
    private LinearLayout row(View... v) {
        LinearLayout r = new LinearLayout(this);
        for (int i = 0; i < v.length; i++) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -2, 1); if (i > 0) p.leftMargin = dp(8); r.addView(v[i], p); }
        return r;
    }
    private static void put(LinearLayout to, View v, int top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = top; to.addView(v, p); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setPadding(dp(16), dp(14), dp(16), 0);
        put(box, text("Общая память", 24, 0xFFFFFFFF), 0);
        prompt = new EditText(this);
        prompt.setHint("Напишите промт или заметку"); prompt.setHintTextColor(0xFF6F8FA2); prompt.setTextColor(0xFFFFFFFF); prompt.setTextSize(16); prompt.setBackground(frame(0xFF2B5C74));
        prompt.setPadding(dp(12), dp(10), dp(12), dp(10)); prompt.setMaxLines(5);
        prompt.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
        put(box, prompt, dp(10));
        put(box, row(button("Добавить", MG, this::addText), button("Картинка", CY, this::pick), button("Обновить", CY, this::load)), dp(8));
        put(box, text("Скриншот: снимите экран обычным способом телефона, затем «Поделиться» → NeoRing.", 13, DIM), dp(8));
        status = text("", 13, DIM);
        put(box, status, dp(8));
        ListView list = new ListView(this);
        list.setAdapter(cards); list.setDivider(null); list.setDividerHeight(dp(10)); list.setSelector(android.R.color.transparent); list.setClipToPadding(false); list.setPadding(0, dp(6), 0, dp(20));
        box.addView(list, new LinearLayout.LayoutParams(-1, 0, 1));
        LinearLayout root = new LinearLayout(this);
        root.setFitsSystemWindows(true);
        root.addView(box, new LinearLayout.LayoutParams(-1, -1));
        setContentView(root);
    }
    @Override protected void onStart() { super.onStart(); load(); }
    @Override protected void onDestroy() { super.onDestroy(); net.shutdownNow(); }

    private void say(String s) { runOnUiThread(() -> status.setText(s)); }
    private void work(Job j) {
        if (net.isShutdown()) return;
        net.execute(() -> {
            try { Outbox.Link l = link; if (l == null) link = l = Outbox.link(this); j.run(l); }
            catch (InterruptedException e) { }
            catch (Exception e) { if (!(e instanceof Proto.Refused)) link = null; say(Outbox.why(e) + "."); }
        });
    }
    private void load() {
        say("Обновляю…");
        link = null;
        work(l -> {
            String late = Outbox.waiting(this).length > 0 ? Outbox.flush(getApplicationContext()) : null;
            List<Proto.Item> n = l.proto.list(l.pc);
            runOnUiThread(() -> {
                items.clear(); items.addAll(n); cards.notifyDataSetChanged();
                status.setText(late != null ? late : n.isEmpty() ? "Здесь пока пусто. Добавьте промт или картинку." : "Всего: " + n.size());
            });
        });
    }
    private void addText() {
        String s = prompt.getText().toString().trim();
        if (s.isEmpty()) { prompt.requestFocus(); return; }
        try { Outbox.remember(this, s.getBytes(StandardCharsets.UTF_8), ".txt"); } catch (java.io.IOException e) { say("Не удалось сохранить текст."); return; }
        prompt.setText("");
        load();
    }
    private void pick() {
        try { startActivityForResult(new Intent(Intent.ACTION_GET_CONTENT).setType("image/*").addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true), 1); }
        catch (ActivityNotFoundException e) { say("Нет программы для выбора картинок."); }
    }
    @Override protected void onActivityResult(int r, int ok, Intent d) {
        if (ok != RESULT_OK || d == null) return;
        List<Uri> l = new ArrayList<>();
        if (d.getClipData() != null) for (int i = 0; i < d.getClipData().getItemCount(); i++) l.add(d.getClipData().getItemAt(i).getUri()); else if (d.getData() != null) l.add(d.getData());
        say("Добавляю…");
        net.execute(() -> {
            try { for (Uri u : l) Share.uri(this, u); runOnUiThread(this::load); }
            catch (java.io.IOException | RuntimeException e) { say("Не удалось добавить картинку."); }
        });
    }
    private void copy(Proto.Item i, boolean share) {
        say("Загружаю…");
        work(l -> {
            byte[] d = l.proto.get(l.pc, i.name, false);
            Intent s = new Intent(Intent.ACTION_SEND);
            ClipData clip;
            if (i.image()) {
                File f = new File(Files.dir(this), new File(i.name).getName());
                java.nio.file.Files.write(f.toPath(), d);
                clip = ClipData.newUri(getContentResolver(), i.name, Files.uri(f));
                s.setType(getContentResolver().getType(Files.uri(f))).putExtra(Intent.EXTRA_STREAM, Files.uri(f)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION).setClipData(clip);
            } else {
                String t = new String(d, StandardCharsets.UTF_8).replaceFirst("^\uFEFF", "");
                if (t.length() > 200_000) throw new Proto.Refused("Компьютер прислал слишком длинный текст");
                clip = ClipData.newPlainText("NeoRing", t);
                s.setType("text/plain").putExtra(Intent.EXTRA_TEXT, t);
            }
            runOnUiThread(() -> {
                if (share) { status.setText("Всего: " + items.size()); startActivity(Intent.createChooser(s, null)); }
                else { getSystemService(ClipboardManager.class).setPrimaryClip(clip); status.setText("Скопировано. Можно вставлять."); }
            });
        });
    }

    private class Cards extends BaseAdapter {
        @Override public int getCount() { return items.size(); }
        @Override public Object getItem(int i) { return items.get(i); }
        @Override public long getItemId(int i) { return i; }
        @Override public boolean areAllItemsEnabled() { return false; }
        @Override public boolean isEnabled(int i) { return false; }
        @Override public View getView(int n, View old, ViewGroup g) {
            Proto.Item i = items.get(n);
            LinearLayout c = new LinearLayout(MemoryActivity.this);
            c.setOrientation(LinearLayout.VERTICAL); c.setBackground(frame(0xFF2B5C74)); c.setPadding(dp(12), dp(12), dp(12), dp(12));
            if (i.image()) {
                ImageView v = new ImageView(MemoryActivity.this);
                v.setScaleType(ImageView.ScaleType.FIT_CENTER); v.setContentDescription(i.name);
                c.addView(v, new LinearLayout.LayoutParams(-1, dp(190)));
                String key = i.name + i.time;
                v.setTag(key);
                Bitmap b = thumbs.get(key);
                if (b != null) v.setImageBitmap(b);
                else work(l -> {
                    if (!v.isAttachedToWindow() && thumbs.get(key) != null) return;
                    byte[] d = l.proto.get(l.pc, i.name, true);
                    Bitmap x = BitmapFactory.decodeByteArray(d, 0, d.length);
                    if (x != null) { thumbs.put(key, x); runOnUiThread(() -> v.setImageBitmap(x)); }
                });
            } else { TextView t = text(i.text.replace("\uFEFF", ""), 15, SOFT); t.setMaxLines(8); t.setEllipsize(android.text.TextUtils.TruncateAt.END); put(c, t, 0); }
            TextView when = text(new SimpleDateFormat("d MMMM, HH:mm", new Locale("ru")).format(new Date(i.time)), 12, DIM);
            when.setGravity(Gravity.END);
            put(c, when, dp(8));
            put(c, row(button("Скопировать", MG, () -> copy(i, false)), button("Поделиться", CY, () -> copy(i, true))), dp(8));
            return c;
        }
    }
}
