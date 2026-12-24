package com.neoring.phone;

import android.animation.ValueAnimator;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.os.SystemClock;
import android.text.TextPaint;
import android.text.TextUtils;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import java.util.Date;
import java.util.Locale;

/** Неоновое кольцо: тот же рисунок, что у NeoRing на компьютере. */
class RingView extends View {
    static final int CY = 0x22E6FF, MG = 0xFF3DA8, BG = 0x090D18;
    static class Item {
        final Drawable icon; final String name, hint; final Runnable run;
        Item(Drawable i, String n, String h, Runnable r) { icon = i; name = n; hint = h; run = r; }
    }
    interface Listener { void center(); void outside(); void cancel(); void frame(); }

    Item[] items = {};
    Listener listener;
    Drawable centerIcon;
    /** Идёт запись: сектора гаснут, в центре кнопка «стоп». */
    boolean recording;
    boolean frame = true;   // рамка окошка под кольцом
    String title, hint;     // если заданы, показываются вместо названия сектора
    float level;            // громкость голоса 0..1
    private float shown;
    private int sel = -1;
    private boolean pressCenter, pressLow;
    private float[] heat = {};
    private final long t0 = SystemClock.uptimeMillis();
    private long closeT = -1;
    private Runnable closed;
    private final boolean still = !ValueAnimator.areAnimatorsEnabled();
    private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final TextPaint tp = new TextPaint(Paint.ANTI_ALIAS_FLAG);
    private final Path path = new Path();
    private final RectF r1 = new RectF(), r2 = new RectF();

    RingView(Context c) { super(c); setContentDescription("NeoRing"); }
    void setItems(Item... i) { items = i; heat = new float[i.length]; }
    void close(Runnable done) { if (closeT >= 0) return; closeT = SystemClock.uptimeMillis(); closed = done; invalidate(); }

    // Размеры те же, что на компьютере: внешний радиус рисунка 126, окно с текстом под ним.
    private float dp() { return getResources().getDisplayMetrics().density; }
    private float k() { return Math.min(Math.min(getWidth(), getHeight()) / 292f, 1.6f * dp()); }
    private float cy() { return getHeight() > getWidth() ? getHeight() * .47f : getHeight() / 2f - 20 * k(); }

    @Override public boolean onTouchEvent(MotionEvent e) {
        if (closeT >= 0) return true;
        float k = k(), x = (e.getX() - getWidth() / 2f) / k, y = (e.getY() - cy()) / k, r = (float) Math.hypot(x, y);
        int hit = -1, n = items.length;
        if (!recording && n > 0 && r > 50 && r < 134) hit = Math.floorMod(Math.round((float) (Math.atan2(y, x) / (Math.PI * 2) + .25) * n), n);
        boolean low = y > 206 && y < 262 && Math.abs(x) < 80; // кнопка под окошком
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN: pressCenter = r <= 50; pressLow = low; select(hit); break;
            case MotionEvent.ACTION_MOVE: select(hit); break;
            case MotionEvent.ACTION_CANCEL: select(-1); break;
            case MotionEvent.ACTION_UP:
                int s = hit; sel = -1;
                if (s >= 0) { performClick(); items[s].run.run(); }
                else if (r <= 50) { if (pressCenter) listener.center(); }
                else if (low) { if (pressLow) { if (recording) listener.cancel(); else listener.frame(); } }
                else listener.outside();
        }
        invalidate();
        return true;
    }
    @Override public boolean performClick() { return super.performClick(); }
    private void select(int i) { if (i != sel) { sel = i; if (i >= 0) performHapticFeedback(HapticFeedbackConstants.CLOCK_TICK); } }

    private static int color(int rgb, float a) { return (int) (Math.max(0, Math.min(1, a)) * 255) << 24 | rgb; }
    private void stroke(Canvas c, Path g, int rgb, float a, float w) { p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(w); p.setColor(color(rgb, a)); c.drawPath(g, p); }
    private void fill(Canvas c, Path g, int rgb, float a) { p.setStyle(Paint.Style.FILL); p.setColor(color(rgb, a)); c.drawPath(g, p); }
    private void glow(Canvas c, Path g, int rgb, float w, float power, float a) {
        stroke(c, g, rgb, .07f * power * a, w + 13); stroke(c, g, rgb, .13f * power * a, w + 7);
        stroke(c, g, rgb, .26f * power * a, w + 3); stroke(c, g, rgb, a, w);
    }
    private static float deg(double rad) { return (float) Math.toDegrees(rad); }
    private Path arc(float r, double a, double b) { path.reset(); r1.set(-r, -r, r, r); path.addArc(r1, deg(a), deg(b - a)); return path; }
    private Path sector(float in, float out, double a, double b, float gap) {
        double g1 = gap / in, g2 = gap / out;
        path.reset(); r1.set(-in, -in, in, in); r2.set(-out, -out, out, out);
        path.arcTo(r2, deg(a + g2), deg(b - a - 2 * g2), true);
        path.arcTo(r1, deg(b - g1), -deg(b - a - 2 * g1));
        path.close();
        return path;
    }
    private void icon(Canvas c, Drawable d, float x, float y, float size, int rgb, float a) {
        c.save(); c.translate(x, y); c.scale(size / 100, size / 100);
        d.setTint(color(rgb, a)); d.setBounds(-50, -50, 50, 50); d.draw(c); c.restore();
    }

    @Override protected void onDraw(Canvas c) {
        int n = items.length;
        long now = SystemClock.uptimeMillis();
        double t = still ? 2 : now / 1000.0 % 100000;
        float q = still ? 1 : Math.min(1, (now - t0) / 420f), s = still ? 1 : (float) Math.max(0, 1 + 2.4 * Math.pow(q - 1, 3) + 1.4 * Math.pow(q - 1, 2)), alpha = q;
        if (closeT >= 0) {
            float z = still ? 1 : Math.min(1, (now - closeT) / 160f);
            alpha *= 1 - z; s *= 1 + z * .12f;
            if (z >= 1) { Runnable r = closed; closed = null; if (r != null) post(r); return; }
        }
        c.save(); c.translate(getWidth() / 2f, cy()); c.scale(k(), k());
        c.saveLayerAlpha(-300, -300, 300, 400, (int) (alpha * 255));
        panel(c, q);
        c.scale(s, s); c.rotate((1 - s) * -40);
        double step = Math.PI * 2 / Math.max(1, n);
        float fade = recording ? .28f : 1;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++) {
                if ((i == sel) != (pass == 1)) continue;
                heat[i] += ((i == sel ? 1 : 0) - heat[i]) * (still ? 1 : .24f);
                float h = heat[i]; double a = i * step - Math.PI / 2;
                int rgb = h > .5f ? MG : CY;
                Path g = sector(55, 110 + h * 9, a - step / 2, a + step / 2, 2.2f);
                fill(c, g, BG, .86f); fill(c, g, rgb, (.07f + h * .25f) * fade); glow(c, g, rgb, 1.2f + h * .8f, .6f + h, fade);
                float o = 82 + h * 4;
                icon(c, items[i].icon, (float) Math.cos(a) * o, (float) Math.sin(a) * o, 28 + h * 6, h > .5f ? 0xFFFFFF : CY, fade);
            }
        p.setStyle(Paint.Style.FILL); p.setColor(color(BG, .6f)); c.drawCircle(0, 0, 48, p);
        for (int j = 0; j < 3; j++) { double b = t * .8 + j * Math.PI * 2 / 3; glow(c, arc(126, b, b + .9), j == 1 ? MG : CY, 2, 1, 1); }
        p.setStrokeWidth(1);
        for (int j = 0; j < 72; j++) {
            double b = j * Math.PI / 36 - t * .1; float in = j % 6 == 0 ? 115.5f : 118;
            p.setColor(color(CY, j % 6 == 0 ? .7f : .25f));
            c.drawLine((float) Math.cos(b) * 120, (float) Math.sin(b) * 120, (float) Math.cos(b) * in, (float) Math.sin(b) * in, p);
        }
        glow(c, arc(47, -t * 1.6, -t * 1.6 + 4), MG, 1.8f, 1, 1);
        shown += (level - shown) * .3f;
        if (recording) {
            p.setStyle(Paint.Style.FILL); p.setColor(color(MG, .22f)); c.drawCircle(0, 0, 20 + shown * 24, p);
            glow(c, arc(20 + shown * 24, 0, Math.PI * 1.999), MG, 1.5f, 1, 1);
        }
        if (centerIcon != null) icon(c, centerIcon, 0, 0, 34, recording ? 0xFFFFFF : MG, 1);
        if (sel >= 0) { double a = sel * step - Math.PI / 2; glow(c, arc(40, a - step / 2.4, a + step / 2.4), CY, 3, 1, 1); }
        c.restore(); c.restore();
        if (!still || recording) postInvalidateOnAnimation();
    }

    private void text(Canvas c, String s, float size, int rgb, float x, float y, float max, boolean bold) {
        tp.setTypeface(Typeface.create(bold ? "sans-serif-medium" : "sans-serif", Typeface.NORMAL)); tp.setTextSize(size); tp.setColor(color(rgb, 1));
        tp.setShadowLayer(frame ? 0 : 4, 0, 0, 0xFF000000); // без рамки текст лежит прямо на чужом экране
        c.drawText(TextUtils.ellipsize(s, tp, max, TextUtils.TruncateAt.END).toString(), x, y, tp);
    }
    private void cut(float x, float y, float w, float h, float k) {
        path.reset(); path.moveTo(x + k, y); path.lineTo(x + w, y); path.lineTo(x + w, y + h - k); path.lineTo(x + w - k, y + h); path.lineTo(x, y + h); path.lineTo(x, y + k); path.close();
    }
    private void panel(Canvas c, float q) {
        float w = 270 * Math.min(1, q * 1.4f), h = 56, x = -w / 2, y = 142;
        if (w < 50) return;
        cut(x, y, w, h, 13); fill(c, path, BG, frame ? .94f : .62f);
        if (frame) glow(c, path, CY, 1.2f, .8f, 1);
        if (q < .75f) return;
        String clock = String.format(Locale.ROOT, "%tR", new Date());
        tp.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL)); tp.setTextSize(19);
        float cw = tp.measureText(clock);
        text(c, clock, 19, CY, x + w - 14 - cw, y + 35, 200, true);
        p.setStyle(Paint.Style.FILL); p.setColor(color(CY, .35f)); c.drawRect(x + w - 25 - cw, y + 12, x + w - 24 - cw, y + h - 12, p);
        p.setColor(color(MG, 1)); c.drawRect(x + 13, y + 14, x + 16, y + h - 14, p);
        float room = w - cw - 58;
        text(c, sel >= 0 ? items[sel].name : title != null ? title : "NeoRing", 16, 0xFFFFFF, x + 24, y + 25, room, true);
        text(c, sel >= 0 ? items[sel].hint : hint != null ? hint : "Выберите сектор", 11.5f, 0xA9C4D6, x + 24, y + 42, room, false);
        if (recording) {
            cut(-70, 212, 140, 42, 10); fill(c, path, BG, .94f); glow(c, path, MG, 1.2f, .6f, 1);
            tp.setTextSize(14); text(c, "Удалить запись", 14, 0xFFFFFF, -tp.measureText("Удалить запись") / 2, 238, 140, true);
        } else {
            String s = frame ? "Убрать рамку" : "Вернуть рамку";
            cut(-62, 214, 124, 34, 9); fill(c, path, BG, frame ? .8f : .62f);
            if (frame) stroke(c, path, CY, .45f, 1);
            tp.setTextSize(12.5f); text(c, s, 12.5f, 0xA9C4D6, -tp.measureText(s) / 2, 235.5f, 140, false);
        }
    }
}
