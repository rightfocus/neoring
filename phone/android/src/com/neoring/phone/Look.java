package com.neoring.phone;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.ColorFilter;
import android.graphics.Paint;
import android.graphics.PixelFormat;
import android.graphics.RadialGradient;
import android.graphics.Rect;
import android.graphics.Shader;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;

/** Вид без рамок: мягкие пятна с растворяющимися краями на тёмной дымке. */
final class Look {
    static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8, BG = 0xFF090D18;

    static int mix(int a, int b, float k) {
        return Color.argb(Color.alpha(a), Math.round(Color.red(a) + (Color.red(b) - Color.red(a)) * k), Math.round(Color.green(a) + (Color.green(b) - Color.green(a)) * k), Math.round(Color.blue(a) + (Color.blue(b) - Color.blue(a)) * k));
    }
    /** Прозрачность одного слоя, чтобы n слоёв вместе дали a. */
    static float layer(float a, int n) { return 1 - (float) Math.pow(1 - Math.min(.995f, a), 1f / n); }

    /** Пятно вместо кнопки, поля или карточки. line задаёт оттенок: розовый у главного, голубой у живого, остальные нейтральные. */
    static Drawable soft(Context c, int fill, int line) {
        int rgb = line == MG ? mix(fill, MG, .45f) : line == CY ? mix(fill, CY, .24f) : mix(fill, 0xFF9FC4E8, .1f);
        return new Soft(c.getResources().getDisplayMetrics().density, rgb);
    }
    /** Плотное пятно для окон поверх экрана: сквозь него ничего не должно просвечивать. */
    static GradientDrawable sheet(Context c) {
        GradientDrawable g = new GradientDrawable(GradientDrawable.Orientation.TL_BR, new int[]{0xFF10203A, 0xFF101528, 0xFF251231});
        g.setCornerRadius(24 * c.getResources().getDisplayMetrics().density);
        return g;
    }
    static Drawable haze() { return new Haze(); }

    private static final class Soft extends Drawable {
        private static final int N = 7;
        private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final float d;
        private final int rgb;
        private float lift;
        Soft(float d, int rgb) { this.d = d; this.rgb = rgb; }
        @Override public void draw(Canvas c) {
            Rect b = getBounds();
            float step = Math.min(1.1f * d, Math.min(b.width(), b.height()) / 24f);
            int col = mix(rgb, 0xFFFFFFFF, lift);
            p.setColor(Color.argb(Math.round(255 * layer(Color.alpha(rgb) / 255f * .94f, N)), Color.red(col), Color.green(col), Color.blue(col)));
            for (int i = 0; i < N; i++) c.drawRoundRect(b.left + i * step, b.top + i * step, b.right - i * step, b.bottom - i * step, 18 * d, 18 * d, p);
        }
        @Override public boolean isStateful() { return true; }
        @Override protected boolean onStateChange(int[] s) {
            float was = lift; lift = 0;
            for (int x : s) if (x == android.R.attr.state_pressed) lift = .18f; else if (x == android.R.attr.state_focused) lift = Math.max(lift, .1f);
            if (was == lift) return false;
            invalidateSelf();
            return true;
        }
        @Override public void setAlpha(int a) { }
        @Override public void setColorFilter(ColorFilter f) { p.setColorFilter(f); }
        @Override public int getOpacity() { return PixelFormat.TRANSLUCENT; }
    }
    private static final class Haze extends Drawable {
        private final Paint a = new Paint(), b = new Paint();
        @Override protected void onBoundsChange(Rect r) {
            float m = Math.max(1, Math.max(r.width(), r.height()));
            a.setShader(new RadialGradient(r.left, r.top + r.height() * .12f, m * .62f, 0x3022A6FF, 0x0022A6FF, Shader.TileMode.CLAMP));
            b.setShader(new RadialGradient(r.right, r.top + r.height() * .86f, m * .62f, 0x38FF3DA8, 0x00FF3DA8, Shader.TileMode.CLAMP));
        }
        @Override public void draw(Canvas c) { Rect r = getBounds(); c.save(); c.clipRect(r); c.drawColor(BG); c.drawRect(r, a); c.drawRect(r, b); c.restore(); }
        @Override public void setAlpha(int x) { }
        @Override public void setColorFilter(ColorFilter f) { }
        @Override public int getOpacity() { return PixelFormat.OPAQUE; }
    }
}
