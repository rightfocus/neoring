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
        String text; final Runnable down; Runnable up; final RectF r = new RectF(); boolean on, lock, round; float heat; String hint; int span = 2, row = -1; // ширина: 2 обычная, 1 половина, 4 двойная; row: всегда справа в этой строке
        Btn(String t, Runnable d, Runnable u) { text = t; down = d; up = u; }
    }
    /** Чем занят палец. */
    private static class Finger { int role; Btn b; float x, y, x0, y0, far; long t; }
    private static final int STICK = 1, PAD = 2, SCROLL = 3, BUTTON = 4, TOP = 5, WALK = 6, CROSS = 7;

    Remote remote;
    Runnable openSetup;
    float speed = 1;                 // тачпад
    float joy = 1, dead = .07f;      // джойстик: скорость и доля хода у центра, на которую он не отвечает
    boolean flip, swap, buzz = true; // вверх и вниз наоборот, стики местами, вибрация
    boolean on; String status = "", window = ""; int cpu, ram;
    final Btn back = new Btn("‹", null, null), sections = new Btn("≡ Меню", null, null), plain = new Btn("Обычный пульт", null, () -> mode(false)), tune = new Btn("Настройки", null, null); // настройки джойстика // верхняя полоса
    final List<Btn> keys = new ArrayList<>();   // сетка быстрых кнопок
    final Btn[] mouse = {
            new Btn("ЛЕВАЯ", () -> remote.button(Remote.LEFT, true), () -> remote.button(Remote.LEFT, false)),
            new Btn("●", () -> remote.button(Remote.MIDDLE, true), () -> remote.button(Remote.MIDDLE, false)),
            new Btn("ПРАВАЯ", () -> remote.button(Remote.RIGHT, true), () -> remote.button(Remote.RIGHT, false))};
    // Режим геймпада. Игра на компьютере видит обычные клавиши и мышь, поэтому драйвер не нужен.
    private static final int[] WASD = {0x57, 0x44, 0x53, 0x41}, ARROWS = {0x26, 0x27, 0x28, 0x25}; // вверх, вправо, вниз, влево
    boolean game; Runnable modeChanged;
    private final Btn lt = play("LT", "прицел", () -> remote.button(Remote.RIGHT, true), () -> remote.button(Remote.RIGHT, false)), lb = play("LB", "Q", 0x51),
            rb = play("RB", "F", 0x46), rt = play("RT", "огонь", () -> remote.button(Remote.LEFT, true), () -> remote.button(Remote.LEFT, false)),
            ba = play("A", "пробел", 0x20), bb = play("B", "Ctrl", 0x11), bx = play("X", "R", 0x52), by = play("Y", "E", 0x45),
            run = play("Бег", "Shift", this::run, null);
    final List<Btn> menu = new ArrayList<>(); // середина геймпада
    private final Btn[] shoulders = {lt, lb, rb, rt}, face = {ba, bb, bx, by};
    private float wx, wy, wr, nx, ny, cx, cy, cr; private int walk, cross;
    { for (Btn b : face) b.round = true; menu.add(run); menu.add(play("Tab", null, 0x09)); menu.add(play("Esc", null, 0x1B)); menu.add(play("Enter", null, 0x0D)); }
    private Btn play(String t, String hint, int vk) { return play(t, hint, () -> remote.key(vk, true), () -> remote.key(vk, false)); }
    private static Btn play(String t, String hint, Runnable a, Runnable b) { Btn x = new Btn(t, a, b); x.hint = hint; return x; }
    private void run() { run.lock = !run.lock; remote.key(0x10, run.lock); }
    void mode(boolean g) { release(); game = g; place(); if (modeChanged != null) modeChanged.run(); }
    /** Нажимает и отпускает только то, что изменилось. Биты: вверх, вправо, вниз, влево. */
    private void hold(int[] vk, int was, int now) { for (int i = 0; i < 4; i++) if (((was ^ now) >> i & 1) != 0) remote.key(vk[i], (now >> i & 1) != 0); }
    /** Восемь направлений, около центра ничего. */
    private static int side(float x, float y, float dead) {
        float m = (float) Math.hypot(x, y);
        return m < dead ? 0 : (y < -.38f * m ? 1 : 0) | (x > .38f * m ? 2 : 0) | (y > .38f * m ? 4 : 0) | (x < -.38f * m ? 8 : 0);
    }
    private void walk(int now) { hold(WASD, walk, now); walk = now; }
    private void cross(int now) { if (now != cross && now != 0) tick(); hold(ARROWS, cross, now); cross = now; }
    private final SparseArray<Finger> fingers = new SparseArray<>();
    private final RectF pad = new RectF(), scroll = new RectF(), top = new RectF(), tmp = new RectF();
    private float sx, sy, sr, kx, ky, d, wheel, side, mx, my, cpuShown, ramShown;
    private int padCount, padMax; private long padDown, lastTap; private boolean armed, drag, padMoved;
    private final boolean still = !ValueAnimator.areAnimatorsEnabled();
    private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final TextPaint tp = new TextPaint(Paint.ANTI_ALIAS_FLAG);
    private final Path path = new Path();
    private int insL, insT, insR, insB;

    RemoteView(Context c) { super(c); d = getResources().getDisplayMetrics().density; setFocusable(true); setFocusableInTouchMode(true); setBackground(Look.haze()); setContentDescription("Пульт компьютера"); }
    void insets(int l, int t, int r, int b) { insL = l; insT = t; insR = r; insB = b; place(); }
    @Override protected void onSizeChanged(int w, int h, int ow, int oh) { d = getResources().getDisplayMetrics().density; place(); }

    void place() {
        float g = 12 * d, l = insL + g, t = insT + g / 2, r = getWidth() - insR - g, b = getHeight() - insB - g;
        if (r - l < 50 || b - t < 50) return;
        top.set(l, t, r, t + 44 * d);
        back.r.set(l, t, l + 40 * d, t + 38 * d); plain.r.set(r - 292 * d, t, r - 166 * d, t + 38 * d); sections.r.set(r - 158 * d, t, r - 74 * d, t + 38 * d);
        t = top.bottom + g;
        float w = r - l, h = b - t, mh = Math.max(48 * d, Math.min(76 * d, h * .16f)), sw = 46 * d;
        if (game) { game(l, t, r, b, g); invalidate(); return; }
        if (w > h) {
            float a = Math.min(w * .32f, h * 1.05f), c = keys.isEmpty() ? 0 : Math.min(w * .32f, 420 * d);
            sr = Math.min(a, h) / 2 - 12 * d; sx = l + a / 2; sy = t + h / 2;
            tune.r.set(l, t, l + 80 * d, t + 36 * d);
            mid(l + a + g, t, r - c - g, b, mh, sw, g);
            grid(keys, r - c, t, r, b, rows(keys, 3).size() > 6 ? 4 : 3, g * .7f); // набок строки высокие, а ширины на длинные слова не хватает
        } else {
            float gh = Math.min(h * .36f, rows(keys, 4).size() * Math.min(h * .0675f, 72 * d)), sh = Math.min(w * .82f, h * .36f);
            mid(l, t, r, b - gh - sh - 2 * g, mh, sw, g);
            grid(keys, l, b - gh - sh - g, r, b - sh - g, 4, g * .6f);
            sr = sh / 2 - 8 * d; sx = (l + r) / 2; sy = b - sh / 2;
            tune.r.set(r - 80 * d, b - sh, r, b - sh + 36 * d);
        }
        invalidate();
    }
    private void game(float l, float t, float r, float b, float g) {
        float w = r - l, sh = Math.min(48 * d, (b - t) * .18f), bw = Math.min(150 * d, (w - 3 * g) / 4);
        lt.r.set(l, t, l + bw, t + sh); lb.r.set(l + bw + g, t, l + 2 * bw + g, t + sh);
        rt.r.set(r - bw, t, r, t + sh); rb.r.set(r - 2 * bw - g, t, r - bw - g, t + sh);
        t += sh + g;
        float h = b - t;
        if (w > h) {
            float u = w / 100, y = t + h / 2;
            wx = l + 12.5f * u; wy = y; wr = Math.min(12 * u, h / 2);
            cx = l + 34 * u; cy = b - Math.min(8.5f * u, h / 2); cr = Math.min(8.5f * u, h / 2);
            sr = Math.min(9.5f * u, h / 2); sx = l + 66 * u; sy = b - sr;
            face(l + 87.5f * u, y, Math.min(12 * u, h / 2));
            grid(menu, l + 43.5f * u, t, l + 55.5f * u, b, 2, g * .6f);
        } else {
            float m = Math.min(60 * d, h * .12f), hh = h - 2 * m - g, q = Math.min(w / 4, hh / 4) - g / 2;
            wx = l + w / 4; wy = t + hh / 4; wr = q; face(l + w * .75f, wy, q);
            cx = wx; cy = t + hh * .75f; cr = q; sx = l + w * .75f; sy = cy; sr = q;
            grid(menu, l, b - 2 * m, r, b, 3, g * .6f);
        }
        if (swap) { float x = wx, y = wy, k = wr; wx = sx; wy = sy; wr = sr; sx = x; sy = y; sr = k; }
        if (android.os.Build.VERSION.SDK_INT >= 29) // стик у края экрана не должен вызывать жест «Назад»
            setSystemGestureExclusionRects(java.util.Arrays.asList(new android.graphics.Rect(0, 0, (int) (40 * d), getHeight()), new android.graphics.Rect(getWidth() - (int) (40 * d), 0, getWidth(), getHeight())));
    }
    private void face(float x, float y, float r) {
        float k = r * .37f, o = r - k;
        ba.r.set(x - k, y + o - k, x + k, y + o + k); by.r.set(x - k, y - o - k, x + k, y - o + k);
        bx.r.set(x - o - k, y - k, x - o + k, y + k); bb.r.set(x + o - k, y - k, x + o + k, y + k);
    }
    private void mid(float l, float t, float r, float b, float mh, float sw, float g) {
        pad.set(l, t, r - sw - g * .7f, b - mh - g); scroll.set(r - sw, t, r, b - mh - g);
        float w = r - l - 2 * g * .7f, x = l; float[] part = {.4f, .2f, .4f};
        for (int i = 0; i < 3; i++) { mouse[i].r.set(x, b - mh, x + w * part[i], b); x += w * part[i] + g * .7f; }
    }
    /** Раскладывает кнопки по строкам. Закреплённые стоят справа в своей строке, неполная строка растягивается. */
    private static List<List<Btn>> rows(List<Btn> keys, int cols) {
        List<List<Btn>> rows = new ArrayList<>();
        List<Btn> rest = new ArrayList<>(), right = new ArrayList<>();
        for (Btn k : keys) { k.r.setEmpty(); (k.row < 0 ? rest : right).add(k); }
        while (!rest.isEmpty() || !right.isEmpty()) {
            List<Btn> row = new ArrayList<>(), end = new ArrayList<>();
            int room = cols * 2;
            for (Btn k : right) if (k.row <= rows.size()) { end.add(k); room -= k.span; }
            while (!rest.isEmpty() && rest.get(0).span <= room) { Btn k = rest.remove(0); row.add(k); room -= k.span; }
            right.removeAll(end); row.addAll(end);
            if (row.isEmpty()) { for (Btn k : right) k.row = rows.size(); continue; } // выше ничего не осталось
            rows.add(row);
        }
        return rows;
    }
    private static void grid(List<Btn> keys, float l, float t, float r, float b, int cols, float g) {
        List<List<Btn>> rows = rows(keys, cols);
        if (rows.isEmpty()) return;
        float h = (b - t - g * (rows.size() - 1)) / rows.size(), y = t;
        for (List<Btn> row : rows) {
            int sum = 0;
            for (Btn k : row) sum += k.span;
            float half = (r - l + g) / sum, x = l;
            for (Btn k : row) { k.r.set(x, y, x + k.span * half - g, y + h); x += k.span * half; }
            y += h + g;
        }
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
    void release() { while (fingers.size() > 0) up(fingers.keyAt(0), true); if (run.lock) run(); }

    private void down(int id, float x, float y) {
        Finger f = new Finger();
        f.x = f.x0 = x; f.y = f.y0 = y; f.t = SystemClock.uptimeMillis();
        if (game) {
            for (Btn b : menu) if (b.r.contains(x, y)) f.b = b;
            for (Btn b : shoulders) if (b.r.contains(x, y)) f.b = b;
            for (Btn b : face) if (Math.hypot(x - b.r.centerX(), y - b.r.centerY()) < b.r.width() * .6f) f.b = b;
        } else {
            for (Btn b : mouse) if (b.r.contains(x, y)) f.b = b;
            for (Btn b : keys) if (b.r.contains(x, y)) f.b = b;
        }
        if (back.r.contains(x, y)) f.b = back; else if (sections.r.contains(x, y)) f.b = sections; else if (game && plain.r.contains(x, y)) f.b = plain; else if (!game && tune.r.contains(x, y)) f.b = tune;
        if (f.b != null) { f.role = BUTTON; f.b.on = true; tick(); if (f.b.down != null) f.b.down.run(); }
        else if (game && Math.hypot(x - wx, y - wy) < wr * 1.1 && !has(WALK)) { f.role = WALK; walk(f); }
        else if (game && Math.hypot(x - cx, y - cy) < cr * 1.1 && !has(CROSS)) { f.role = CROSS; cross(side(x - cx, y - cy, cr * .2f)); }
        else if (!game && pad.contains(x, y)) {
            f.role = PAD;
            if (padCount++ == 0) { padMax = 0; padDown = f.t; padMoved = false; armed = f.t - lastTap < 260; mx = my = 0; }
            padMax = Math.max(padMax, padCount);
        }
        else if (!game && scroll.contains(x, y)) f.role = SCROLL;
        else if (top.contains(x, y)) f.role = TOP;
        else if (Math.hypot(x - sx, y - sy) < sr * 1.05 && !has(STICK)) { f.role = STICK; stick(f); removeCallbacks(repeat); post(repeat); }
        fingers.put(id, f);
    }
    private boolean has(int role) { for (int i = 0; i < fingers.size(); i++) if (fingers.valueAt(i).role == role) return true; return false; }
    private void tick() { if (buzz) performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP); }

    private void move(MotionEvent e) {
        float dx = 0, dy = 0;
        for (int i = 0; i < e.getPointerCount(); i++) {
            Finger f = fingers.get(e.getPointerId(i));
            if (f == null) continue;
            float x = e.getX(i), y = e.getY(i), ax = x - f.x, ay = y - f.y;
            f.x = x; f.y = y; f.far = (float) Math.max(f.far, Math.hypot(x - f.x0, y - f.y0));
            if (f.role == STICK) stick(f);
            else if (f.role == WALK) walk(f);
            else if (f.role == CROSS) cross(side(x - cx, y - cy, cr * .2f));
            else if (f.role == SCROLL) wheel(0, ay * 1.6f);
            else if (f.role == PAD) { dx += ax; dy += ay; if (f.far > 8 * d) padMoved = true; }
        }
        if (padCount == 0 || dx == 0 && dy == 0) return;
        if (padCount > 1) { if (padMoved) wheel(dx / padCount, dy / padCount); return; }
        if (padMax > 1) return; // второй палец уже убрали: курсор не дёргаем
        if (armed && padMoved && !drag) { drag = true; remote.button(Remote.LEFT, true); tick(); } // касание и сразу ведение = перетаскивание
        float v = (float) Math.hypot(dx, dy) / d, k = speed * 2 / d * (1 + Math.min(2.5f, v * .09f));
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
            case STICK: kx = ky = 0; removeCallbacks(repeat); remote.stick(0, 0); if (tap && !game) { remote.click(Remote.LEFT); tick(); } break;
            case WALK: nx = ny = 0; walk(0); break;
            case CROSS: cross(0); break;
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
        // В пульте как «пупырышек» старых ноутбуков: опора там, куда поставили палец, ход короткий.
        float go = game ? sr * .6f : Math.min(44 * d, sr * .6f), x = (f.x - f.x0) / go, y = (f.y - f.y0) / go, m = (float) Math.hypot(x, y);
        if (m > 1) {
            x /= m; y /= m;
            if (!game) { f.x0 = f.x - x * go; f.y0 = f.y - y * go; } // опора едет за пальцем, поэтому разворот действует сразу
        }
        kx = x; ky = y;
    }
    private void walk(Finger f) {
        float x = (f.x - f.x0) / (wr * .5f), y = (f.y - f.y0) / (wr * .5f), m = (float) Math.hypot(x, y);
        if (m > 1) { x /= m; y /= m; }
        nx = x; ny = y;
        walk(side(x, y, .35f));
    }
    // Компьютер останавливает курсор сам, если эти сообщения перестали приходить.
    private final Runnable repeat = new Runnable() {
        @Override public void run() {
            float m = (float) Math.hypot(kx, ky);
            if (m <= dead) remote.stick(0, 0);
            else { float q = Math.min(1, (m - dead) / (1 - dead)), v = (game ? q * q * 1800 : 130 * q + 1650 * (float) Math.pow(q, 2.4)) * joy; remote.stick(Math.round(kx / m * v), Math.round((flip ? -ky : ky) / m * v)); }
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
        path.reset(); path.addRoundRect(r, k, k, Path.Direction.CW);
    }
    /** Пятно без обводки: слои, каждый чуть меньше прежнего, поэтому край растворяется. */
    private void soft(Canvas c, RectF r, float k, int rgb, float a) {
        float s = Math.min(1.3f * d, Math.min(r.width(), r.height()) / 20);
        p.setStyle(Paint.Style.FILL); p.setColor(color(rgb, Look.layer(a, 6)));
        for (int i = 0; i < 6; i++) c.drawRoundRect(r.left + i * s, r.top + i * s, r.right - i * s, r.bottom - i * s, k, k, p);
    }
    private void disc(Canvas c, float x, float y, float r, int rgb, float a) { tmp.set(x - r, y - r, x + r, y + r); soft(c, tmp, r, rgb, a); }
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
        float my = back.r.centerY(), l = back.r.right + 10 * d;
        nav(c, back, 24); nav(c, sections, 14);
        if (game) { plain.lock = true; nav(c, plain, 14); } // всегда розовая: по ней сразу видно, как вернуться
        path.reset(); path.addCircle(l + 8 * d, my, 4 * d, Path.Direction.CW); fill(c, on ? CY : MG, 1); glow(c, on ? CY : MG, 1, 1);
        text(c, String.format(Locale.ROOT, "%tR", new Date()), 22, CY, 1, top.right, my, 200 * d, 2);
        float room = (game ? plain : sections).r.left - l - 32 * d;
        String head = on ? window.isEmpty() ? "На связи" : window : status + "  ·  нажмите, чтобы открыть «Связь»";
        if (room > 40 * d) text(c, head, 15, on ? SOFT : 0xFFFFFF, 1, l + 24 * d, my, room, 0);
        

        if (game) {
            stick(c, wx, wy, wr, nx, ny, "ХОДИТЬ"); stick(c, sx, sy, sr, kx, ky, "КАМЕРА"); cross(c);
            for (Btn b : shoulders) button(c, b, 15);
            for (Btn b : face) button(c, b, 20);
            for (Btn b : menu) button(c, b, 13);
            if (!still || fingers.size() > 0) postInvalidateOnAnimation();
            return;
        }
        reactor(c, t);

        // тачпад
        soft(c, pad, 22 * d, drag ? MG : CY, padCount > 0 ? .13f : .08f); cut(pad, 22 * d);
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
        boolean sc = has(SCROLL); soft(c, scroll, 18 * d, sc ? MG : CY, sc ? .2f : .1f);
        float off = -(wheel % 30) / 30 * 14 * d;
        c.save(); c.clipRect(scroll);
        line(sc ? MG : CY, .5f, 1.5f);
        for (float y = scroll.top + off; y < scroll.bottom + 14 * d; y += 14 * d) c.drawLine(scroll.left + 14 * d, y, scroll.right - 14 * d, y, p);
        c.restore();

        for (Btn b : mouse) button(c, b, 14);
        for (Btn b : keys) button(c, b, b.span == 1 ? 20 : 13);
        nav(c, tune, 13);
        if (!still || fingers.size() > 0) postInvalidateOnAnimation();
    }
    private void stick(Canvas c, float x, float y, float r, float ax, float ay, String name) {
        float m = (float) Math.hypot(ax, ay);
        disc(c, x, y, r * .97f, CY, .1f);
        line(CY, .25f, 1); c.drawCircle(x, y, r * .7f, p);
        for (int i = 0; i < 4; i++) {
            float ux = i == 1 ? 1 : i == 3 ? -1 : 0, uy = i == 0 ? -1 : i == 2 ? 1 : 0, k = r * .84f, s = r * .06f;
            path.reset(); path.moveTo(x + ux * (k + s), y + uy * (k + s)); path.lineTo(x + ux * k - uy * s * 1.4f, y + uy * k + ux * s * 1.4f); path.lineTo(x + ux * k + uy * s * 1.4f, y + uy * k - ux * s * 1.4f); path.close();
            fill(c, ax * ux + ay * uy > .38f ? MG : CY, .9f);
        }
        float px = x + ax * r * .38f, py = y + ay * r * .38f;
        disc(c, px, py, r * .44f, Look.mix(BG, m > .05f ? MG : CY, .28f + .3f * m), .96f);
        text(c, name, 11, SOFT, on ? 1 : .5f, px, py, r * .74f, 1);
    }
    private void cross(Canvas c) {
        float a = cr * .33f, b = cr * .97f;
        path.reset(); path.moveTo(cx - a, cy - b); path.lineTo(cx + a, cy - b); path.lineTo(cx + a, cy - a); path.lineTo(cx + b, cy - a); path.lineTo(cx + b, cy + a); path.lineTo(cx + a, cy + a);
        path.lineTo(cx + a, cy + b); path.lineTo(cx - a, cy + b); path.lineTo(cx - a, cy + a); path.lineTo(cx - b, cy + a); path.lineTo(cx - b, cy - a); path.lineTo(cx - a, cy - a); path.close();
        fill(c, CY, .1f); line(CY, .04f, 9); c.drawPath(path, p); line(CY, .05f, 4); c.drawPath(path, p);
        for (int i = 0; i < 4; i++) {
            float ux = i == 1 ? 1 : i == 3 ? -1 : 0, uy = i == 0 ? -1 : i == 2 ? 1 : 0, k = cr * .6f, s = cr * .13f; boolean h = (cross >> i & 1) != 0;
            path.reset(); path.moveTo(cx + ux * (k + s), cy + uy * (k + s)); path.lineTo(cx + ux * k - uy * s, cy + uy * k + ux * s); path.lineTo(cx + ux * k + uy * s, cy + uy * k - ux * s); path.close();
            fill(c, h ? MG : SOFT, on ? 1 : .5f); if (h) glow(c, MG, 2, 1);
        }
    }
    /** «Назад» и «Меню» работают и без связи с компьютером, поэтому не бледнеют. */
    private void nav(Canvas c, Btn b, float size) { boolean was = on; on = true; button(c, b, size); on = was; }
    private void button(Canvas c, Btn b, float size) {
        boolean lit = b.on || b.lock;
        b.heat += ((lit ? 1 : 0) - b.heat) * (still ? 1 : .35f);
        if (Math.abs(b.heat - (lit ? 1 : 0)) > .02f) postInvalidateOnAnimation();
        int rgb = b.heat > .4f ? MG : CY;
        soft(c, b.r, b.round ? b.r.height() / 2 : Math.min(18 * d, b.r.height() / 2), Look.mix(0x141E33, rgb, .1f + b.heat * .4f), .9f);
        int ink = b.heat > .4f ? 0xFFFFFF : SOFT; float a = on ? 1 : .5f, x = b.r.centerX(), y = b.r.centerY(), w = b.r.width() - 10 * d;
        if (b.hint == null) text(c, b.text, size, ink, a, x, y, w, 1);
        else { text(c, b.text, size, ink, a, x, y - 7 * d, w, 1); text(c, b.hint, 11, ink, a, x, y + size * .5f * d + 3 * d, w, 1); }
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
            fill(c, CY, .16f + .3f * m);
        }
        float x = sx + kx * r * .42f, y = sy + ky * r * .42f, kr = r * .3f;
        if (m > .05f) { path.reset(); path.moveTo(sx, sy); path.lineTo(x, y); glow(c, MG, 2, 1); }
        disc(c, x, y, kr * 1.05f, Look.mix(BG, m > .05f ? MG : CY, .3f + .3f * m), .96f);
        path.reset();
        for (int i = 0; i < 3; i++) { double a = -Math.PI / 2 + i * Math.PI * 2 / 3 + Math.PI; float ax = x + (float) Math.cos(a) * kr * .55f, ay = y + (float) Math.sin(a) * kr * .55f; if (i == 0) path.moveTo(ax, ay); else path.lineTo(ax, ay); }
        path.close(); glow(c, 0xFFFFFF, 1.6f, .6f);
        if (on) {
            text(c, "ЦП " + cpu + "%", 12, CY, 1, sx - r, sy + r * .97f, r * .8f, 0);
            text(c, "ОЗУ " + ram + "%", 12, MG, 1, sx + r, sy + r * .97f, r * .8f, 2);
        }
    }
}
