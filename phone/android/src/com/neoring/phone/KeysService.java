package com.neoring.phone;

import android.accessibilityservice.AccessibilityService;
import android.content.Intent;
import android.media.AudioManager;
import android.os.Handler;
import android.os.Looper;
import android.view.KeyEvent;
import android.view.accessibility.AccessibilityEvent;

/** Ловит одновременное нажатие двух кнопок громкости поверх любых программ. */
public class KeysService extends AccessibilityService {
    static KeysService live;
    private static final int[] STREAMS = {AudioManager.STREAM_MUSIC, AudioManager.STREAM_RING};
    private final int[] before = new int[STREAMS.length];
    private final Handler ui = new Handler(Looper.getMainLooper());
    private boolean up, down, chord;
    private int swallowed; // клавиша, нажатие которой мы не отдали системе
    private AudioManager audio;

    @Override protected void onServiceConnected() { live = this; audio = getSystemService(AudioManager.class); up = down = chord = false; }
    @Override public void onDestroy() { if (live == this) live = null; super.onDestroy(); }
    @Override public void onAccessibilityEvent(AccessibilityEvent e) { }
    @Override public void onInterrupt() { }

    // Первую кнопку отдаём системе, чтобы громкость, камера и читалки работали как обычно.
    // Когда к ней добавилась вторая, открываем кольцо и возвращаем прежнюю громкость.
    @Override protected boolean onKeyEvent(KeyEvent e) {
        int k = e.getKeyCode();
        boolean isUp = k == KeyEvent.KEYCODE_VOLUME_UP;
        if (!isUp && k != KeyEvent.KEYCODE_VOLUME_DOWN) return false;
        if (e.getAction() == KeyEvent.ACTION_DOWN) {
            if (e.getRepeatCount() > 0) return swallowed == k;
            boolean other = isUp ? down : up;
            if (isUp) up = true; else down = true;
            if (!other) {
                chord = false; swallowed = 0;
                for (int i = 0; i < STREAMS.length; i++) before[i] = audio.getStreamVolume(STREAMS[i]);
                return false;
            }
            if (audio.getMode() != AudioManager.MODE_NORMAL) return false; // звонок: не мешаем
            swallowed = k;
            if (!chord) { chord = true; restore(); open(); }
            return true;
        }
        if (isUp) up = false; else down = false;
        boolean eat = swallowed == k;
        if (eat) swallowed = 0;
        if (chord && !up && !down) { chord = false; ui.postDelayed(this::restore, 60); }
        return eat;
    }
    private void restore() {
        for (int i = 0; i < STREAMS.length; i++)
            try { if (audio.getStreamVolume(STREAMS[i]) != before[i]) audio.setStreamVolume(STREAMS[i], before[i], 0); }
            catch (SecurityException ignored) { } // режим «Не беспокоить»
    }
    private void open() {
        startActivity(new Intent(this, RingActivity.class).putExtra("toggle", true)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_NO_ANIMATION));
    }
    interface Shot { void done(android.graphics.Bitmap b); }
    /** Снимок экрана после того, как кольцо исчезло. null: система не разрешила снимок. */
    static boolean shoot(Shot to) {
        KeysService s = live;
        if (s == null || android.os.Build.VERSION.SDK_INT < 30) return false;
        s.ui.postDelayed(() -> s.takeScreenshot(android.view.Display.DEFAULT_DISPLAY, s.getMainExecutor(), new TakeScreenshotCallback() {
            @Override public void onSuccess(ScreenshotResult r) {
                android.graphics.Bitmap b = android.graphics.Bitmap.wrapHardwareBuffer(r.getHardwareBuffer(), r.getColorSpace());
                to.done(b == null ? null : b.copy(android.graphics.Bitmap.Config.ARGB_8888, false));
                r.getHardwareBuffer().close();
            }
            @Override public void onFailure(int code) { to.done(null); }
        }), 450);
        return true;
    }
    /** Выполняет системное действие, когда кольцо уже исчезло с экрана. */
    static boolean later(int action) {
        KeysService s = live;
        if (s == null) return false;
        s.ui.postDelayed(() -> s.performGlobalAction(action), 450);
        return true;
    }
}
