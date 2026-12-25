package com.neoring.phone;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Insets;
import android.os.Build;
import android.os.Bundle;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.view.inputmethod.InputMethodManager;

/** Пульт управления компьютером на весь экран. */
public class RemoteActivity extends Activity implements Remote.Listener {
    private static final float[] SPEEDS = {.5f, 1, 1.5f, 2.2f};
    private RemoteView view;
    private Remote remote;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        view = new RemoteView(this);
        view.speed = Outbox.prefs(this).getFloat("speed", 1);
        view.openSetup = () -> startActivity(new Intent(this, SetupActivity.class));
        hold("NeoRing", () -> remote.neoRing());
        key("Все окна", 0x5B, 0x09); key("Стол", 0x5B, 0x44);
        key("Копия", 0x11, 0x43); key("Вставить", 0x11, 0x56); key("Отменить", 0x11, 0x5A);
        key("Esc", 0x1B); key("Enter", 0x0D); key("Назад", 0xA6);
        key("Тише", 0xAE); key("Громче", 0xAF); key("Пауза", 0xB3);
        RemoteView.Btn[] s = new RemoteView.Btn[1];
        view.keys.add(s[0] = new RemoteView.Btn(speedName(), null, () -> {
            int i = 0;
            while (i < SPEEDS.length && SPEEDS[i] <= view.speed + .01f) i++;
            view.speed = SPEEDS[i % SPEEDS.length];
            Outbox.prefs(this).edit().putFloat("speed", view.speed).apply();
            s[0].text = speedName();
        }));
        view.keys.add(new RemoteView.Btn("Текст", null, this::keyboard));
        RemoteView.Btn voice = new RemoteView.Btn("Голос", null, () -> startActivity(new Intent(this, RingActivity.class)));
        view.keys.add(voice);
        view.keys.add(new RemoteView.Btn("Геймпад", null, () -> view.mode(true)));
        view.menu.add(1, view.keys.get(0));
        view.menu.add(voice);
        view.menu.add(s[0]); // скорость камеры та же, что у курсора
        view.game = Outbox.prefs(this).getBoolean("gamepad", false);
        view.modeChanged = this::mode;
        mode();
        view.setOnApplyWindowInsetsListener((v, i) -> {
            // Панели скрыты, учитываем только вырез камеры.
            if (Build.VERSION.SDK_INT >= 30) { Insets c = i.getInsets(WindowInsets.Type.displayCutout()); view.insets(c.left, c.top, c.right, c.bottom); }
            else if (i.getDisplayCutout() != null) view.insets(i.getDisplayCutout().getSafeInsetLeft(), i.getDisplayCutout().getSafeInsetTop(), i.getDisplayCutout().getSafeInsetRight(), i.getDisplayCutout().getSafeInsetBottom());
            return i;
        });
        setContentView(view);
        view.requestFocus();
    }
    /** Геймпад держат двумя руками, поэтому экран поворачивается набок. */
    private void mode() {
        Outbox.prefs(this).edit().putBoolean("gamepad", view.game).apply();
        setRequestedOrientation(view.game ? android.content.pm.ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE : android.content.pm.ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED);
    }
    private String speedName() { return "Ход ×" + (view.speed == Math.round(view.speed) ? String.valueOf(Math.round(view.speed)) : String.valueOf(view.speed)); }
    private void hold(String name, Runnable r) { view.keys.add(new RemoteView.Btn(name, null, r)); }
    private void key(String name, int... vk) { hold(name, () -> remote.keys(vk)); }
    private void keyboard() {
        InputMethodManager m = getSystemService(InputMethodManager.class);
        view.requestFocus();
        boolean open = Build.VERSION.SDK_INT >= 30 && view.getRootWindowInsets() != null && view.getRootWindowInsets().isVisible(WindowInsets.Type.ime());
        if (open) m.hideSoftInputFromWindow(view.getWindowToken(), 0); else m.showSoftInput(view, 0);
    }
    @SuppressWarnings("deprecation")
    @Override public void onWindowFocusChanged(boolean f) {
        super.onWindowFocusChanged(f);
        if (!f) { view.release(); return; }
        if (Build.VERSION.SDK_INT >= 30) {
            WindowInsetsController c = getWindow().getInsetsController();
            c.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
            c.hide(WindowInsets.Type.systemBars());
        } else view.setSystemUiVisibility(View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_STABLE);
    }
    @Override protected void onStart() { super.onStart(); remote = new Remote(this, this); view.remote = remote; }
    @Override protected void onStop() { super.onStop(); view.release(); remote.close(); view.on = false; }
    @Override public void state(boolean on, String text) { view.on = on; view.status = text; if (!on) { view.window = ""; view.release(); } view.invalidate(); }
    @Override public void stats(int cpu, int ram, String window) { view.cpu = cpu; view.ram = ram; view.window = window; view.invalidate(); }
}
