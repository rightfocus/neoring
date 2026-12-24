package com.neoring.phone;

import android.animation.ValueAnimator;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.os.SystemClock;
import android.text.InputType;
import android.text.TextPaint;
import android.text.TextUtils;
import android.util.SparseArray;
import android.view.HapticFeedbackConstants;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.View;
import android.view.inputmethod.BaseInputConnection;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputConnection;
import java.util.ArrayList;
import java.util.Date;
import java.util.List;
import java.util.Locale;

/** Пульт: джойстик-реактор, тачпад и кнопки. Каждый палец работает независимо. */
class RemoteView extends View {
    private static final int CY = 0x22E6FF, MG = 0xFF3DA8, BG = 0x090D18, SOFT = 0xD8F6FF, DIM = 0x8FB4C8;
    static class Btn {
        String text; final Runnable down, up; final RectF r = new RectF(); boolean on; float heat;
        Btn(String t, Runnable d, Runnable u) { text = t; down = d; up = u; }
    }
    /** Чем занят палец. */
    private static class Finger { int role; Btn b; float x, y, x0, y0, far; long t; }
    private static final int STICK = 1, PAD = 2, SCROLL = 3, BUTTON = 4, TOP = 5;

    Remote remote;
    Runnable openSetup;
    float speed = 1;
    private boolean frame;
    private final Btn frameBtn = new Btn("", null, () -> frame(!frame));
    boolean on; String status = "", window = ""; int cpu, ram;
    final List<Btn> keys = new ArrayList<>();   // сетка быстрых кнопок
    final Btn[] mouse = {
            new Btn("ЛЕВАЯ", () -> remote.button(Remote.LEFT, true), () -> remote.button(Remote.LEFT, false)),
            new Btn("●", () -> remote.button(Remote.MIDDLE, true), () -> remote.button(Remote.MIDDLE, false)),
            new Btn("ПРАВАЯ", () -> remote.button(Remote.RIGHT, true), () -> remote.button(Remote.RIGHT, false))};
    private final SparseArray<Finger> fingers = new SparseArray<>();
    private final RectF pad = new RectF(), scroll = new RectF(), top = new RectF(), tmp = new RectF();
    private float sx, sy, sr, kx, ky, d, wheel, side, mx, my, cpuShown, ramShown;
    private int padCount, padMax; private long padDown, lastTap; private boolean armed, drag, padMoved;
    private final boolean still = !ValueAnimator.areAnimatorsEnabled();
    private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final TextPaint tp = new TextPaint(Paint.ANTI_ALIAS_FLAG);
    private final Path path = new Path();
    private int insL, insT, insR, insB;

    RemoteView(Context c) { super(c); d = getResources().getDisplayMetrics().density; setFocusable(true); setFocusableInTouchMode(true); setBackgroundColor(0xFF000000 | BG); setContentDescription("Пульт компьютера"); frame(Outbox.frame(c)); }
    private void frame(boolean f) { frame = f; frameBtn.text = f ? "Убрать рамку" : "Вернуть рамку"; if (f != Outbox.frame(getContext())) Outbox.frame(getContext(), f); }
    void insets(int l, int t, int r, int b) { insL = l; insT = t; insR = r; insB = b; place(); }
    @Override protected void onSizeChanged(int w, int h, int ow, int oh) { d = getResources().getDisplayMetrics().density; place(); }

    private void place() {
        float g = 12 * d, l = insL + g, t = insT + g / 2, r = getWidth() - insR - g, b = getHeight() - insB - g;
        if (r - l < 50 || b - t < 50) return;
        top.set(l, t, r, t + 40 * d);
        frameBtn.r.set(r - 196 * d, t + 3 * d, r - 76 * d, t + 35 * d);
        t = top.bottom + g;
        float w = r - l, h = b - t, mh = Math.max(48 * d, Math.min(76 * d, h * .16f)), sw = 46 * d;
        if (w > h) {
            float a = Math.min(w * .32f, h * 1.05f), c = Math.min(w * .32f, 420 * d);
            sr = Math.min(a, h) / 2 - 12 * d; sx = l + a / 2; sy = t + h / 2;
            mid(l + a + g, t, r - c - g, b, mh, sw, g);
            grid(r - c, t, r, b, 3, g * .7f);
        } else {
            float gh = Math.min(h * .27f, 5 * 58 * d), sh = Math.min(w * .82f, h * .36f);
            mid(l, t, r, b - gh - sh - 2 * g, mh, sw, g);
            grid(l, b - gh - sh - g, r, b - sh - g, 5, g * .6f);
            sr = sh / 2 - 8 * d; sx = (l + r) / 2; sy = b - sh / 2;
        }
        invalidate();
    }
    private void mid(float l, float t, float r, float b, float mh, float sw, float g) {
        pad.set(l, t, r - sw - g * .7f, b - mh - g); scroll.set(r - sw, t, r, b - mh - g);
        float w = r - l - 2 * g * .7f, x = l; float[] part = {.4f, .2f, .4f};
        for (int i = 0; i < 3; i++) { mouse[i].r.set(x, b - mh, x + w * part[i], b); x += w * part[i] + g * .7f; }
    }
    private void grid(float l, float t, float r, float b, int cols, float g) {
        int rows = (keys.size() + cols - 1) / cols;
        float w = (r - l - g * (cols - 1)) / cols, h = (b - t - g * (rows - 1)) / rows;
        for (int i = 0; i < keys.size(); i++) { float x = l + i % cols * (w + g), y = t + i / cols * (h + g); keys.get(i).r.set(x, y, x + w, y + h); }
    }

    // ---- Касания ----
    @Override public boolean onTouchEvent(MotionEvent e) {
        int i = e.getActionIndex();
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN: case MotionEvent.ACTION_POINTER_DOWN: down(e.getPointerId(i), e.getX(i), e.getY(i)); break;
            case MotionEvent.ACTION_MOVE: move(e); break;
            case MotionEvent.ACTION_UP: case MotionEvent.ACTION_POINTER_UP: up(e.getPointerId(i), false); break;
            case MotionEvent.ACTION_CANCEL: release(); break;
        }
        invalidate();
        return true;
    }
    /** Отпустить всё, например при сворачивании окна. */
    void release() { while (fingers.size() > 0) up(fingers.keyAt(0), true); }

    private void down(int id, float x, float y) {
        Finger f = new Finger();
        f.x = f.x0 = x; f.y = f.y0 = y; f.t = SystemClock.uptimeMillis();
        for (Btn b : mouse) if (b.r.contains(x, y)) f.b = b;
        for (Btn b : keys) if (b.r.contains(x, y)) f.b = b;
        if (frameBtn.r.contains(x, y)) f.b = frameBtn;
        if (f.b != null) { f.role = BUTTON; f.b.on = true; tick(); if (f.b.down != null) f.b.down.run(); }
        else if (pad.contains(x, y)) {
            f.role = PAD;
            if (padCount++ == 0) { padMax = 0; padDown = f.t; padMoved = false; armed = f.t - lastTap < 260; mx = my = 0; }
            padMax = Math.max(padMax, padCount);
        }
        else if (scroll.contains(x, y)) f.role = SCROLL;
        else if (top.contains(x, y)) f.role = TOP;
        else if (Math.hypot(x - sx, y - sy) < sr * 1.05 && !has(STICK)) { f.role = STICK; stick(f); removeCallbacks(repeat); post(repeat); }
        fingers.put(id, f);
    }
    private boolean has(int role) { for (int i = 0; i < fingers.size(); i++) if (fingers.valueAt(i).role == role) return true; return false; }
    private void tick() { performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP); }

    private void move(MotionEvent e) {
        float dx = 0, dy = 0;
        for (int i = 0; i < e.getPointerCount(); i++) {
            Finger f = fingers.get(e.getPointerId(i));
            if (f == null) continue;
            float x = e.getX(i), y = e.getY(i), ax = x - f.x, ay = y - f.y;
            f.x = x; f.y = y; f.far = (float) Math.max(f.far, Math.hypot(x - f.x0, y - f.y0));
            if (f.role == STICK) stick(f);
            else if (f.role == SCROLL) wheel(0, ay * 1.6f);
            else if (f.role == PAD) { dx += ax; dy += ay; if (f.far > 8 * d) padMoved = true; }
        }
        if (padCount == 0 || dx == 0 && dy == 0) return;
        if (padCount > 1) { if (padMoved) wheel(dx / padCount, dy / padCount); return; }
        if (padMax > 1) return; // второй палец уже убрали: курсор не дёргаем
        if (armed && padMoved && !drag) { drag = true; remote.button(Remote.LEFT, true); tick(); } // касание и сразу ведение = перетаскивание
        float v = (float) Math.hypot(dx, dy) / d, k = speed * 1.15f / d * (1 + Math.min(2.2f, v * .07f));
        mx += dx * k; my += dy * k;
        int ix = (int) mx, iy = (int) my; mx -= ix; my -= iy;
        remote.move(ix, iy);
    }
    private void wheel(float x, float y) {
        wheel += y / d * 3; side -= x / d * 3;
        int a = (int) (wheel / 30) * 30, b = (int) (side / 30) * 30;
        if (a != 0) { wheel -= a; remote.wheel(a); }
        if (b != 0) { side -= b; remote.sideWheel(b); }
    }
    private void up(int id, boolean cancel) {
        Finger f = fingers.get(id);
        fingers.remove(id);
        if (f == null) return;
        long now = SystemClock.uptimeMillis();
        boolean tap = !cancel && f.far < 8 * d && now - f.t < 260;
        switch (f.role) {
            case BUTTON: f.b.on = false; if (f.b.up != null && (!cancel || f.b.down != null)) f.b.up.run(); break;
            case STICK: kx = ky = 0; removeCallbacks(repeat); remote.stick(0, 0); if (tap) { remote.click(Remote.LEFT); tick(); } break;
            case TOP: if (tap && openSetup != null) openSetup.run(); break;
            case PAD:
                if (--padCount > 0) break;
                if (drag) { drag = false; remote.button(Remote.LEFT, false); }
                else if (!cancel && !padMoved && now - padDown < 300) {
                    remote.click(padMax > 1 ? Remote.RIGHT : Remote.LEFT);
                    lastTap = padMax > 1 ? 0 : now;
                }
        }
    }
    private void stick(Finger f) {
        float x = (f.x - f.x0) / (sr * .6f), y = (f.y - f.y0) / (sr * .6f), m = (float) Math.hypot(x, y);
        if (m > 1) { x /= m; y /= m; }
        kx = x; ky = y;
    }
    // Компьютер останавливает курсор сам, если эти сообщения перестали приходить.
    private final Runnable repeat = new Runnable() {
        @Override public void run() {
            float m = (float) Math.hypot(kx, ky);
            if (m < .07f) remote.stick(0, 0);
            else { float v = m * m * 1700 * speed; remote.stick(Math.round(kx / m * v), Math.round(ky / m * v)); }
            postDelayed(this, 16);
        }
    };

    // ---- Клавиатура ----
    @Override public boolean onCheckIsTextEditor() { return true; }
    @Override public InputConnection onCreateInputConnection(EditorInfo o) {
        o.inputType = InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS;
        o.imeOptions = EditorInfo.IME_FLAG_NO_EXTRACT_UI | EditorInfo.IME_FLAG_NO_FULLSCREEN | EditorInfo.IME_ACTION_NONE;
        return new BaseInputConnection(this, false) {
            private String typed = ""; // слово, которое клавиатура ещё может исправить
            private void replace(String s) {
                int same = 0;
                while (same < s.length() && same < typed.length() && s.charAt(same) == typed.charAt(same)) same++;
                for (int i = typed.length(); i > same; i--) remote.keys(0x08);
                if (s.length() > same) remote.text(s.substring(same));
                typed = s;
            }
            @Override public boolean setComposingText(CharSequence s, int c) { replace(s.toString()); return true; }
            @Override public boolean commitText(CharSequence s, int c) { replace(s.toString()); typed = ""; return true; }
            @Override public boolean finishComposingText() { typed = ""; return true; }
            @Override public boolean deleteSurroundingText(int b, int a) {
                typed = "";
                for (int i = 0; i < Math.min(b, 200); i++) remote.keys(0x08);
                for (int i = 0; i < Math.min(a, 200); i++) remote.keys(0x2E);
                return true;
            }
            @Override public boolean performEditorAction(int a) { remote.keys(0x0D); return true; }
        };
    }
    @Override public boolean onKeyDown(int k, KeyEvent e) {
        int vk = k == KeyEvent.KEYCODE_DEL ? 0x08 : k == KeyEvent.KEYCODE_FORWARD_DEL ? 0x2E : k == KeyEvent.KEYCODE_ENTER ? 0x0D : k == KeyEvent.KEYCODE_TAB ? 0x09
                : k == KeyEvent.KEYCODE_DPAD_LEFT ? 0x25 : k == KeyEvent.KEYCODE_DPAD_UP ? 0x26 : k == KeyEvent.KEYCODE_DPAD_RIGHT ? 0x27 : k == KeyEvent.KEYCODE_DPAD_DOWN ? 0x28 : 0;
        if (vk != 0) { remote.keys(vk); return true; }
        if (!e.isCtrlPressed() && !e.isSystem() && e.getUnicodeChar() >= 32) { remote.text(new String(Character.toChars(e.getUnicodeChar()))); return true; }
        return super.onKeyDown(k, e);
    }

    // ---- Рисунок ----
    private static int color(int rgb, float a) { return (int) (Math.max(0, Math.min(1, a)) * 255) << 24 | rgb; }
    private void line(int rgb, float a, float w) { p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(w * d); p.setColor(color(rgb, a)); }
    private void glow(Canvas c, int rgb, float w, float power) {
        line(rgb, .07f * power, w + 11); c.drawPath(path, p); line(rgb, .14f * power, w + 6); c.drawPath(path, p);
        line(rgb, .28f * power, w + 2.5f); c.drawPath(path, p); line(rgb, .35f + .65f * power, w); c.drawPath(path, p);
    }
    private void fill(Canvas c, int rgb, float a) { p.setStyle(Paint.Style.FILL); p.setColor(color(rgb, a)); c.drawPath(path, p); }
    private void arc(float r, float from, float sweep) { path.reset(); tmp.set(sx - r, sy - r, sx + r, sy + r); path.addArc(tmp, from, sweep); }
    private void cut(RectF r, float k) {
        path.reset(); path.moveTo(r.left + k, r.top); path.lineTo(r.right, r.top); path.lineTo(r.right, r.bottom - k); path.lineTo(r.right - k, r.bottom); path.lineTo(r.left, r.bottom); path.lineTo(r.left, r.top + k); path.close();
    }
    private float text(Canvas c, String s, float size, int rgb, float a, float x, float y, float max, int align) {
        tp.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL)); tp.setTextSize(size * d); tp.setColor(color(rgb, a));
        // Мелкие кнопки на телефоне: сначала уменьшаем шрифт, потом обрезаем.
        float w = tp.measureText(s);
        if (w > max) { tp.setTextSize(Math.max(9 * d, size * d * max / w)); s = TextUtils.ellipsize(s, tp, max, TextUtils.TruncateAt.END).toString(); w = tp.measureText(s); }
        c.drawText(s, align == 0 ? x : align == 1 ? x - w / 2 : x - w, y - (tp.ascent() + tp.descent()) / 2, tp);
        return w;
    }

    @Override protected void onDraw(Canvas c) {
        float t = still ? 2 : SystemClock.uptimeMillis() % 3600000 / 1000f;
        // сетка на фоне
        line(CY, .045f, 1);
        for (float x = getWidth() % (36 * d) / 2; x < getWidth(); x += 36 * d) c.drawLine(x, 0, x, getHeight(), p);
        for (float y = getHeight() % (36 * d) / 2; y < getHeight(); y += 36 * d) c.drawLine(0, y, getWidth(), y, p);

        float my = top.centerY(), l = top.left;
        path.reset(); path.addCircle(l + 8 * d, my, 4 * d, Path.Direction.CW); fill(c, on ? CY : MG, 1); glow(c, on ? CY : MG, 1, 1);
        float cw = text(c, String.format(Locale.ROOT, "%tR", new Date()), 22, CY, 1, top.right, my, 200 * d, 2);
        button(c, frameBtn, 12);
        float room = frameBtn.r.left - l - 36 * d;
        String head = on ? window.isEmpty() ? "На связи" : window : status + "  ·  нажмите, чтобы открыть «Связь»";
        text(c, head, 15, on ? SOFT : 0xFFFFFF, 1, l + 24 * d, my, room, 0);
        path.reset(); path.moveTo(l, top.bottom); path.lineTo(top.right, top.bottom); if (frame) glow(c, CY, .8f, .4f);

        reactor(c, t);

        // тачпад
        cut(pad, 18 * d); fill(c, CY, frame ? .035f : .02f); if (frame) glow(c, drag ? MG : CY, 1.2f, padCount > 0 ? 1 : .55f);
        c.save(); c.clipPath(path);
        float px = pad.centerX(), py = pad.centerY(), pr = Math.min(pad.width(), pad.height()) * .3f;
        line(CY, .16f, 1); c.drawCircle(px, py, pr, p); c.drawCircle(px, py, pr * .55f, p);
        c.drawLine(px - pr * 1.25f, py, px + pr * 1.25f, py, p); c.drawLine(px, py - pr * 1.25f, px, py + pr * 1.25f, p);
        for (int i = 0; i < fingers.size(); i++) {
            Finger f = fingers.valueAt(i);
            if (f.role != PAD) continue;
            path.reset(); path.addCircle(f.x, f.y, 26 * d, Path.Direction.CW); fill(c, MG, .12f); glow(c, MG, 1.4f, 1);
        }
        c.restore();
        if (pad.height() > 130 * d && padCount == 0)
            text(c, "касание: щелчок   ·   два пальца: прокрутка, правая кнопка", 11, DIM, .85f, px, pad.bottom - 16 * d, pad.width() - 30 * d, 1);

        // полоса прокрутки
        cut(scroll, 10 * d); fill(c, CY, .05f); boolean sc = has(SCROLL); if (frame) glow(c, sc ? MG : CY, 1.2f, sc ? 1 : .5f);
        float off = -(wheel % 30) / 30 * 14 * d;
        c.save(); c.clipRect(scroll);
        line(sc ? MG : CY, .5f, 1.5f);
        for (float y = scroll.top + off; y < scroll.bottom + 14 * d; y += 14 * d) c.drawLine(scroll.left + 14 * d, y, scroll.right - 14 * d, y, p);
        c.restore();

        for (Btn b : mouse) button(c, b, 14);
        for (Btn b : keys) button(c, b, 13);
        if (!still || fingers.size() > 0) postInvalidateOnAnimation();
    }
    private void button(Canvas c, Btn b, float size) {
        b.heat += ((b.on ? 1 : 0) - b.heat) * (still ? 1 : .35f);
        if (Math.abs(b.heat - (b.on ? 1 : 0)) > .02f) postInvalidateOnAnimation();
        int rgb = b.heat > .4f ? MG : CY;
        cut(b.r, Math.min(11 * d, b.r.height() * .3f)); fill(c, BG, .8f); fill(c, rgb, .06f + b.heat * .3f); if (frame) glow(c, rgb, 1, .35f + b.heat * .65f);
        text(c, b.text, size, b.heat > .4f ? 0xFFFFFF : SOFT, on ? 1 : .5f, b.r.centerX(), b.r.centerY(), b.r.width() - 10 * d, 1);
    }
    /** Джойстик. Внешние дуги: слева загрузка процессора, справа память компьютера. */
    private void reactor(Canvas c, float t) {
        float r = sr, m = (float) Math.hypot(kx, ky);
        cpuShown += ((on ? cpu : 0) - cpuShown) * .08f; ramShown += ((on ? ram : 0) - ramShown) * .08f;
        path.reset(); path.addCircle(sx, sy, r * .98f, Path.Direction.CW); fill(c, CY, .03f);
        arc(r * .96f, 100, 160); line(CY, .18f, 5); c.drawPath(path, p);
        arc(r * .96f, -80, 160); line(MG, .18f, 5); c.drawPath(path, p);
        arc(r * .96f, 100, Math.max(.1f, 1.6f * cpuShown)); glow(c, CY, 5, .8f);
        arc(r * .96f, 80, -Math.max(.1f, 1.6f * ramShown)); glow(c, MG, 5, .8f);
        line(CY, .5f, 1);
        for (int i = 0; i < 60; i++) {
            double a = i * Math.PI / 30 + t * .08; float in = r * (i % 5 == 0 ? .82f : .85f);
            c.drawLine(sx + (float) Math.cos(a) * in, sy + (float) Math.sin(a) * in, sx + (float) Math.cos(a) * r * .88f, sy + (float) Math.sin(a) * r * .88f, p);
        }
        for (int i = 0; i < 3; i++) { arc(r * .76f, -t * 34 + i * 120, 70); glow(c, i == 0 ? MG : CY, 1.6f, .8f); }
        // десять «катушек» реактора
        for (int i = 0; i < 10; i++) {
            float a = i * 36 + t * 7;
            path.reset(); tmp.set(sx - r * .68f, sy - r * .68f, sx + r * .68f, sy + r * .68f); path.arcTo(tmp, a, 25, true);
            tmp.set(sx - r * .54f, sy - r * .54f, sx + r * .54f, sy + r * .54f); path.arcTo(tmp, a + 25, -25); path.close();
            fill(c, CY, .1f + .3f * m); line(CY, .5f, 1); c.drawPath(path, p);
        }
        float x = sx + kx * r * .42f, y = sy + ky * r * .42f, kr = r * .3f;
        if (m > .05f) { path.reset(); path.moveTo(sx, sy); path.lineTo(x, y); glow(c, MG, 2, 1); }
        path.reset(); path.addCircle(x, y, kr, Path.Direction.CW); fill(c, BG, .95f); fill(c, m > .05f ? MG : CY, .2f + .25f * m); glow(c, m > .05f ? MG : CY, 2, 1);
        path.reset();
        for (int i = 0; i < 3; i++) { double a = -Math.PI / 2 + i * Math.PI * 2 / 3 + Math.PI; float ax = x + (float) Math.cos(a) * kr * .55f, ay = y + (float) Math.sin(a) * kr * .55f; if (i == 0) path.moveTo(ax, ay); else path.lineTo(ax, ay); }
        path.close(); glow(c, 0xFFFFFF, 1.6f, .6f);
        if (on) {
            text(c, "ЦП " + cpu + "%", 12, CY, 1, sx - r, sy + r * .97f, r * .8f, 0);
            text(c, "ОЗУ " + ram + "%", 12, MG, 1, sx + r, sy + r * .97f, r * .8f, 2);
        }
    }
}
