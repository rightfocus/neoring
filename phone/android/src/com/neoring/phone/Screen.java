package com.neoring.phone;

import android.app.Activity;
import android.app.Dialog;
import android.content.Intent;
import android.graphics.Typeface;
import android.graphics.drawable.ColorDrawable;
import android.graphics.drawable.Drawable;
import android.os.Build;
import android.os.Bundle;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.view.Window;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.window.OnBackInvokedDispatcher;

/** Общее для всех экранов: полоса сверху с «Назад» и меню разделов, одинаковая работа системной кнопки «Назад». */
abstract class Screen extends Activity {
    private static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8, LINE = 0xFF2B5C74;
    private static final Object[][] SECTIONS = {
            {"Главное", R.drawable.ic_tile, SetupActivity.class, false}, {"Девайсы", R.drawable.ic_link, SetupActivity.class, true},
            {"Память", R.drawable.ic_memory, MemoryActivity.class, null}, {"Области", R.drawable.ic_spaces, SpacesActivity.class, null},
            {"Пульт", R.drawable.ic_mouse, RemoteActivity.class, null}, {"Камера", R.drawable.ic_camera, CameraActivity.class, null},
            {"Деньги", R.drawable.ic_money, MoneyActivity.class, null}, {"Grok", R.drawable.ic_grok, GrokActivity.class, null},
            {"Сервер", R.drawable.ic_server, ServerActivity.class, null}, {"Тюнер", R.drawable.ic_tuner, TunerActivity.class, null}, {"Кольцо", R.drawable.ic_mic, RingActivity.class, null}};
    private Dialog menu;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        if (Build.VERSION.SDK_INT >= 33) getOnBackInvokedDispatcher().registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::back);
    }
    /** Экран приложения сейчас открыт: только тогда камера включается без уведомления. */
    static Screen front;
    @Override protected void onResume() { super.onResume(); front = this; LinkService.start(this); if (LinkService.asked) LinkService.open(this); }
    @Override protected void onPause() { super.onPause(); if (front == this) front = null; }
    @SuppressWarnings("deprecation") @Override public void onBackPressed() { back(); }
    @Override protected void onDestroy() { if (menu != null) menu.dismiss(); super.onDestroy(); }

    /** На предыдущий экран приложения. Если его нет (открыли с виджета), то в главное меню. */
    void back() {
        if (isTaskRoot()) startActivity(new Intent(this, SetupActivity.class).putExtra("main", true));
        finish();
    }
    /** Название раздела в меню, где мы сейчас. */
    String section() { for (Object[] s : SECTIONS) if (s[2] == getClass()) return (String) s[0]; return ""; }

    private int px(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private Drawable edge(int fill, int line) { return Look.soft(this, fill, line); }
    private Button key(String s, int line) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setTextColor(0xFFFFFFFF); b.setSingleLine(); b.setBackground(edge(0xFF111A2B, line)); b.setStateListAnimator(null);
        b.setMinHeight(px(48)); b.setMinimumHeight(px(48)); b.setMinWidth(0); b.setMinimumWidth(0); b.setPadding(px(14), 0, px(14), 0);
        return b;
    }
    /** Полоса «Назад, название, Меню» над содержимым экрана. */
    LinearLayout framed(String title, View content) {
        LinearLayout all = new LinearLayout(this), bar = new LinearLayout(this);
        all.setOrientation(LinearLayout.VERTICAL); all.setFitsSystemWindows(true); all.setBackground(Look.haze());
        bar.setGravity(Gravity.CENTER_VERTICAL); bar.setPadding(px(10), px(6), px(10), px(4));
        Button back = key("‹", LINE);
        back.setTextSize(24); back.setIncludeFontPadding(false); back.setPadding(0, 0, 0, px(3)); back.setMinHeight(px(40)); back.setMinimumHeight(px(40)); back.setContentDescription("Назад");
        back.setId(R.id.back); back.setOnClickListener(v -> back());
        bar.addView(back, new LinearLayout.LayoutParams(px(42), px(40)));
        TextView t = new TextView(this);
        t.setText(title); t.setTextSize(20); t.setTextColor(0xFFFFFFFF); t.setSingleLine(); t.setEllipsize(TextUtils.TruncateAt.END); t.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(0, -2, 1);
        l.leftMargin = px(12); l.rightMargin = px(8);
        bar.addView(t, l);
        Button m = key("≡ Меню", LINE);
        m.setTextSize(14); m.setMinHeight(px(40)); m.setMinimumHeight(px(40)); m.setPadding(px(12), 0, px(12), 0);
        m.setContentDescription("Меню разделов"); m.setOnClickListener(v -> menu());
        bar.addView(m, new LinearLayout.LayoutParams(-2, px(40)));
        all.addView(bar, new LinearLayout.LayoutParams(-1, -2));
        all.addView(content, new LinearLayout.LayoutParams(-1, 0, 1));
        return all;
    }

    /** Меню разделов поверх экрана. */
    void menu() {
        if (menu != null) menu.dismiss();
        Dialog d = menu = new Dialog(this);
        d.requestWindowFeature(Window.FEATURE_NO_TITLE);
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL); box.setPadding(px(16), px(14), px(16), px(18)); box.setBackground(Look.sheet(this));
        TextView t = new TextView(this);
        t.setText("Куда перейти"); t.setTextSize(18); t.setTextColor(CY);
        box.addView(t);
        sections(box, section(), d::dismiss);
        ScrollView s = new ScrollView(this);
        s.addView(box);
        d.setContentView(s);
        d.getWindow().setBackgroundDrawable(new ColorDrawable(0));
        d.getWindow().setLayout(Math.min(getResources().getDisplayMetrics().widthPixels - px(24), px(440)), -2);
        d.show();
    }
    /** Плитки разделов в два столбца. Текущий раздел розовый и только закрывает меню. */
    void sections(LinearLayout to, String now, Runnable done) {
        LinearLayout row = null;
        int n = 0;
        for (Object[] s : SECTIONS) {
            boolean here = s[0].equals(now);
            if (done == null && s[2] == SetupActivity.class) continue; // на главном экране они уже есть вкладками
            Button b = key((String) s[0], here ? MG : LINE);
            Drawable i = getDrawable((int) s[1]).mutate();
            i.setTint(here ? MG : CY); i.setBounds(0, 0, px(24), px(24));
            b.setCompoundDrawables(i, null, null, null); b.setCompoundDrawablePadding(px(10)); b.setGravity(Gravity.CENTER_VERTICAL); b.setMinHeight(px(56)); b.setSelected(here);
            b.setOnClickListener(v -> {
                if (done != null) done.run();
                if (here) return;
                Intent go = new Intent(this, (Class<?>) s[2]);
                if (s[3] != null) go.putExtra((boolean) s[3] ? "devices" : "main", true);
                startActivity(go);
            });
            LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(0, -2, 1);
            if (n++ % 2 == 0) { row = new LinearLayout(this); LinearLayout.LayoutParams r = new LinearLayout.LayoutParams(-1, -2); r.topMargin = px(10); to.addView(row, r); }
            else l.leftMargin = px(10);
            row.addView(b, l);
        }
        if (n % 2 == 1) { LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(0, 0, 1); l.leftMargin = px(10); row.addView(new View(this), l); }
    }
}
