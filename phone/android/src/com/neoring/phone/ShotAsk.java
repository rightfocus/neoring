package com.neoring.phone;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.ImageDecoder;
import android.graphics.PixelFormat;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Handler;
import android.os.Looper;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;
import java.io.IOException;

/** Карточка поверх других программ: «Сохранить в память NeoRing?» Да или Нет. Сама исчезает через 12 секунд. */
final class ShotAsk {
    private static final Handler UI = new Handler(Looper.getMainLooper());
    private static ShotAsk open;
    private final Context c;
    private final WindowManager wm;
    private final LinearLayout card;
    private final TextView title;
    private final Button yes, no;
    private final Runnable hide = this::hide;

    static void show(Context c, Uri shot) {
        if (open != null) open.hide();
        try { open = new ShotAsk(c, shot); } catch (RuntimeException e) { open = null; } // показ поверх окон запретили
    }
    private int dp(float v) { return Math.round(v * c.getResources().getDisplayMetrics().density); }
    private GradientDrawable frame(int fill, int line) { GradientDrawable g = new GradientDrawable(); g.setColor(fill); g.setStroke(dp(1.5f), line); return g; }
    private Button button(LinearLayout row, String s, int line, View.OnClickListener l) {
        Button b = new Button(c);
        b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setTextColor(0xFFFFFFFF); b.setBackground(frame(0xFF111A2B, line)); b.setStateListAnimator(null); b.setOnClickListener(l);
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, dp(48), 1);
        if (row.getChildCount() > 0) p.leftMargin = dp(10);
        row.addView(b, p);
        return b;
    }
    private ShotAsk(Context app, Uri shot) {
        c = app;
        wm = c.getSystemService(WindowManager.class);
        card = new LinearLayout(c);
        card.setBackground(frame(0xFA090D18, 0xFF22E6FF));
        card.setPadding(dp(12), dp(12), dp(12), dp(12));
        card.setGravity(Gravity.CENTER_VERTICAL);
        ImageView pic = new ImageView(c);
        pic.setScaleType(ImageView.ScaleType.CENTER_CROP);
        card.addView(pic, new LinearLayout.LayoutParams(dp(56), dp(92)));
        LinearLayout side = new LinearLayout(c), row = new LinearLayout(c);
        side.setOrientation(LinearLayout.VERTICAL);
        title = new TextView(c);
        title.setText("Сохранить в память NeoRing?"); title.setTextColor(0xFFFFFFFF); title.setTextSize(16);
        side.addView(title);
        yes = button(row, "Да", 0xFFFF3DA8, v -> save(shot));
        no = button(row, "Нет", 0xFF22E6FF, v -> hide());
        LinearLayout.LayoutParams rp = new LinearLayout.LayoutParams(-1, -2);
        rp.topMargin = dp(10);
        side.addView(row, rp);
        LinearLayout.LayoutParams sp = new LinearLayout.LayoutParams(0, -2, 1);
        sp.leftMargin = dp(12);
        card.addView(side, sp);

        // Окно не забирает ввод: под карточкой можно продолжать работать.
        WindowManager.LayoutParams p = new WindowManager.LayoutParams(Math.min(dp(400), c.getResources().getDisplayMetrics().widthPixels - dp(24)), -2,
                WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY, WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL, PixelFormat.TRANSLUCENT);
        p.gravity = Gravity.TOP | Gravity.CENTER_HORIZONTAL;
        p.y = dp(16);
        p.setTitle("NeoRing: скриншот");
        wm.addView(card, p);
        UI.postDelayed(hide, 12_000);
        new Thread(() -> {
            try {
                Bitmap b = ImageDecoder.decodeBitmap(ImageDecoder.createSource(c.getContentResolver(), shot), (d, i, s) -> { d.setAllocator(ImageDecoder.ALLOCATOR_SOFTWARE); d.setTargetSampleSize(Math.max(1, i.getSize().getWidth() / dp(56))); });
                UI.post(() -> pic.setImageBitmap(b));
            } catch (IOException | RuntimeException ignored) { } // вопрос понятен и без картинки
        }).start();
    }
    private void save(Uri shot) {
        UI.removeCallbacks(hide);
        yes.setEnabled(false); no.setEnabled(false);
        title.setText("Сохраняю…");
        new Thread(() -> {
            String s;
            try {
                Share.uri(c, shot);
                Outbox.retryLater(c); // если отправить сейчас не выйдет
                String e = Outbox.flush(c);
                s = e == null ? "Скриншот в памяти NeoRing" : "Отправлю позже: " + e;
            } catch (IOException | RuntimeException e) { s = "Не удалось прочитать скриншот"; }
            String done = s;
            UI.post(() -> { title.setText(done); yes.setVisibility(View.GONE); no.setVisibility(View.GONE); UI.postDelayed(hide, 1800); });
        }).start();
    }
    private void hide() {
        UI.removeCallbacks(hide);
        if (card.isAttachedToWindow()) wm.removeView(card);
        if (open == this) open = null;
    }
}
