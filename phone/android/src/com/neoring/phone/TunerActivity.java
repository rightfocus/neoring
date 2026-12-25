package com.neoring.phone;

import android.Manifest;
import android.annotation.SuppressLint;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.media.AudioFormat;
import android.media.AudioManager;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.net.Uri;
import android.os.Bundle;
import android.os.SystemClock;
import android.provider.Settings;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;
import java.util.Arrays;
import java.util.Locale;

/** Гитарный тюнер, обычный строй EADGBE. Слушает, только пока открыт. Звук никуда не записывается и не отправляется. */
public class TunerActivity extends Screen {
    private static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8, OK = 0xFF3DFFA2, DIM = 0xFF8FB4C8, LINE = 0xFF2B5C74, BOX = 0xFF111A2B, RATE = 44100;
    private static final float[] HZ = {82.407f, 110, 146.832f, 195.998f, 246.942f, 329.628f};
    private static final String[] NOTE = {"E", "A", "D", "G", "B", "E"}, NAME = {"Ми", "Ля", "Ре", "Соль", "Си", "Ми"};
    private static final float EXACT = 5; // сотых полутона: точнее на слух не отличить

    private Dial dial;
    private TextView what, say;
    private Button auto, allow;
    private final Button[] keys = new Button[6];
    private int fixed = -1, string = -1; // выбранная вручную струна и та, которую слышим
    private volatile Thread ear;
    private boolean resumed, was;
    private final float[] last = new float[5];
    private int count, odd;
    private long heard;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        if (b != null) fixed = b.getInt("fixed", -1);
        LinearLayout all = new LinearLayout(this);
        all.setOrientation(LinearLayout.VERTICAL); all.setPadding(dp(16), 0, dp(16), dp(20));
        dial = new Dial(this);
        all.addView(dial, new LinearLayout.LayoutParams(-1, 0, 1));
        say = line(22, 0xFFFFFFFF); say.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE); all.addView(say);
        what = line(15, DIM); all.addView(what);
        allow = key("Разрешить микрофон", MG, this::ask); all.addView(allow, gap(-1, 12));
        LinearLayout row = new LinearLayout(this);
        for (int i = 0; i < 6; i++) {
            int n = i;
            keys[i] = key(NOTE[i] + "\n" + (6 - i), LINE, () -> pick(fixed == n ? -1 : n));
            keys[i].setContentDescription((6 - i) + "-я струна, " + NAME[i]);
            LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, dp(64), 1);
            if (i > 0) p.leftMargin = dp(6);
            row.addView(keys[i], p);
        }
        all.addView(row, gap(-1, 16));
        auto = key("", LINE, () -> pick(-1)); all.addView(auto, gap(-1, 10));
        setContentView(framed("Тюнер", all));
        pick(fixed);
    }
    @Override protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); b.putInt("fixed", fixed); }

    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private LinearLayout.LayoutParams gap(int w, int top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(w, -2); p.topMargin = dp(top); return p; }
    private TextView line(float size, int color) { TextView t = new TextView(this); t.setTextSize(size); t.setTextColor(color); t.setGravity(Gravity.CENTER); t.setPadding(0, dp(4), 0, 0); return t; }
    private Button key(String s, int color, Runnable r) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(16); b.setTextColor(0xFFFFFFFF); b.setBackground(Look.soft(this, BOX, color)); b.setStateListAnimator(null);
        b.setMinWidth(0); b.setMinimumWidth(0); b.setMinHeight(dp(48)); b.setPadding(dp(4), 0, dp(4), 0); b.setOnClickListener(v -> r.run());
        return b;
    }
    private void paint() {
        for (int i = 0; i < 6; i++) { keys[i].setBackground(Look.soft(this, BOX, i == fixed ? MG : i == string ? CY : LINE)); keys[i].setSelected(i == fixed); }
        auto.setText(fixed < 0 ? "Струна определяется сама" : "Определять струну самому тюнеру");
        auto.setBackground(Look.soft(this, BOX, fixed < 0 ? CY : LINE));
    }
    private void pick(int n) { fixed = n; string = n; forget(); quiet(); paint(); }
    private void forget() { count = odd = 0; was = false; }
    private void quiet() {
        dial.set(false, 0, "");
        say.setTextColor(0xFFFFFFFF);
        say.setText(fixed < 0 ? "Сыграйте одну струну" : "Сыграйте " + (6 - fixed) + "-ю струну");
        what.setText(fixed < 0 ? "Остальные прижмите ладонью. Если струна сильно расстроена, выберите её внизу." : NOTE[fixed] + " (" + NAME[fixed] + ")");
    }

    // ---- Микрофон ----
    private boolean allowed() { return checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED; }
    private void ask() { requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 1); }
    @Override public void onRequestPermissionsResult(int r, String[] p, int[] g) {
        if (g.length == 0) return;
        if (g[0] == PackageManager.PERMISSION_GRANTED) listen();
        else if (!shouldShowRequestPermissionRationale(Manifest.permission.RECORD_AUDIO)) startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", getPackageName(), null)));
    }
    @Override protected void onResume() { super.onResume(); resumed = true; listen(); }
    @Override protected void onPause() { super.onPause(); resumed = false; ear = null; string = fixed; forget(); paint(); }
    private void trouble(String s, String more) { dial.set(false, 0, ""); say.setTextColor(0xFFFFFFFF); say.setText(s); what.setText(more); }

    private void listen() {
        if (!resumed || ear != null) return;
        boolean ok = allowed();
        allow.setVisibility(ok ? View.GONE : View.VISIBLE);
        if (!ok) { trouble("Нужен микрофон", "Тюнер слушает струну, только пока открыт. Звук не записывается и не отправляется."); return; }
        if (RecordService.state == RecordService.RECORDING) { trouble("Идёт запись голоса", "Закончите её в Кольце и откройте тюнер снова."); return; }
        quiet();
        Thread t = new Thread(this::hear, "tuner");
        ear = t; t.start();
    }
    @SuppressLint("MissingPermission")
    private void hear() {
        Thread me = Thread.currentThread();
        Pitch pitch = new Pitch(RATE);
        float[] x = new float[pitch.size()], part = new float[2048];
        AudioRecord mic = null;
        try {
            // Без шумоподавления: оно принимает долгую ноту за помеху и глушит её.
            boolean raw = "true".equals(getSystemService(AudioManager.class).getProperty(AudioManager.PROPERTY_SUPPORT_AUDIO_SOURCE_UNPROCESSED));
            int need = Math.max(AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_FLOAT), part.length * 4 * 4);
            mic = new AudioRecord(raw ? MediaRecorder.AudioSource.UNPROCESSED : MediaRecorder.AudioSource.VOICE_RECOGNITION, RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_FLOAT, need);
            mic.startRecording();
            if (mic.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING) throw new IllegalStateException();
            int full = 0;
            while (ear == me) {
                int n = mic.read(part, 0, part.length, AudioRecord.READ_BLOCKING);
                if (n < 0) throw new IllegalStateException();
                System.arraycopy(x, n, x, 0, x.length - n); System.arraycopy(part, 0, x, x.length - n, n);
                full = Math.min(x.length, full + n);
                if (full < x.length) continue;
                float hz = pitch.find(x);
                runOnUiThread(() -> { if (ear == me) heard(hz); });
            }
        } catch (RuntimeException e) {
            runOnUiThread(() -> { if (ear == me) { ear = null; trouble("Микрофон занят", "Закройте программу, которая его использует, и откройте тюнер снова."); } });
        } finally { if (mic != null) mic.release(); }
    }

    /** Новое измерение, примерно двадцать раз в секунду. */
    private void heard(float hz) {
        long now = SystemClock.uptimeMillis();
        if (hz <= 0) { if (count > 0 && now - heard > 1500) { if (fixed < 0) string = -1; forget(); quiet(); paint(); } return; }
        // Одиночный скачок пропускаем, а повторный означает новую струну.
        if (count > 0 && Math.abs(Pitch.cents(hz, last[(count - 1) % last.length])) > 80) { if (++odd < 3) return; forget(); }
        odd = 0; heard = now;
        last[count++ % last.length] = hz;
        if (count < 3) return;
        float[] m = Arrays.copyOf(last, Math.min(count, last.length));
        Arrays.sort(m);
        float f = m[m.length / 2];
        int s = fixed;
        if (s < 0) { s = 0; for (int i = 1; i < 6; i++) if (Math.abs(Pitch.cents(f, HZ[i])) < Math.abs(Pitch.cents(f, HZ[s]))) s = i; }
        if (s != string) { string = s; paint(); }
        float c = Pitch.cents(f, HZ[s]);
        boolean ok = Math.abs(c) <= EXACT;
        dial.set(true, c, NOTE[s]);
        say.setText(ok ? "Настроено" : c < 0 ? "Подтяните струну" : "Ослабьте струну");
        say.setTextColor(ok ? OK : 0xFFFFFFFF);
        what.setText(String.format(new Locale("ru"), "%d-я струна, %s · %.1f Гц, нужно %.1f", 6 - s, NAME[s], f, HZ[s]));
        if (ok && !was) dial.performHapticFeedback(HapticFeedbackConstants.LONG_PRESS);
        was = ok;
    }

    /** Шкала со стрелкой: слева низко, справа высоко, посередине точно. */
    private static final class Dial extends View {
        private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final RectF r = new RectF();
        private boolean on; private float cents, shown; private String note = "";
        Dial(Context c) { super(c); setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO); }
        void set(boolean on, float cents, String note) { this.on = on; this.cents = Math.max(-50, Math.min(50, cents)); this.note = note; invalidate(); }
        @Override protected void onDraw(Canvas c) {
            float R = Math.min(getWidth() * .46f, getHeight() * .62f), x = getWidth() / 2f, y = getHeight() / 2f + R * .42f, u = R / 160;
            boolean ok = on && Math.abs(cents) <= EXACT;
            int col = ok ? OK : MG;
            shown += ((on ? cents : 0) - shown) * .25f;
            p.setStyle(Paint.Style.STROKE); p.setStrokeCap(Paint.Cap.ROUND);
            r.set(x - R, y - R, x + R, y + R);
            p.setStrokeWidth(10 * u); p.setColor(0x3322E6FF); c.drawArc(r, -90 - 60, 120, false, p);
            p.setColor(ok ? OK : 0x883DFFA2); c.drawArc(r, -90 - EXACT * 1.2f, EXACT * 2.4f, false, p);
            for (int i = -50; i <= 50; i += 10) {
                double a = Math.toRadians(-90 + i * 1.2); float in = R - (i % 50 == 0 ? 30 : 22) * u, out = R - 14 * u;
                p.setStrokeWidth(2 * u); p.setColor(i == 0 ? OK : 0x9922E6FF);
                c.drawLine(x + (float) Math.cos(a) * in, y + (float) Math.sin(a) * in, x + (float) Math.cos(a) * out, y + (float) Math.sin(a) * out, p);
            }
            if (on) {
                double a = Math.toRadians(-90 + shown * 1.2); float ex = x + (float) Math.cos(a) * R, ey = y + (float) Math.sin(a) * R;
                p.setStyle(Paint.Style.FILL);
                for (int i = 4; i >= 0; i--) { p.setColor(i == 0 ? col : col & 0xFFFFFF | 0x22000000); c.drawCircle(ex, ey, (9 + i * 4) * u, p); }
            }
            p.setStyle(Paint.Style.FILL); p.setTextAlign(Paint.Align.CENTER); p.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
            p.setTextSize(96 * u); p.setColor(on ? ok ? OK : 0xFFFFFFFF : LINE); c.drawText(on ? note : "–", x, y - 28 * u, p);
            p.setTextSize(17 * u); p.setColor(DIM);
            if (on) c.drawText(ok ? "точно" : (cents < 0 ? "ниже на " : "выше на ") + (Math.abs(cents) >= 50 ? "полтона и больше" : Math.round(Math.abs(cents)) + "% полутона"), x, y + 6 * u, p);
            p.setTextSize(14 * u); c.drawText("ниже", x - R * .8f, y - R * .28f, p); c.drawText("выше", x + R * .8f, y - R * .28f, p);
            if (Math.abs((on ? cents : 0) - shown) > .2f) postInvalidateOnAnimation();
        }
    }
}
