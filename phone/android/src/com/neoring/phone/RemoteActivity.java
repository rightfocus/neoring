package com.neoring.phone;

import android.app.AlertDialog;
import android.content.Intent;
import android.graphics.Insets;
import android.os.Build;
import android.os.Bundle;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.view.inputmethod.InputMethodManager;
import android.widget.CheckBox;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.TextView;

/** Пульт управления компьютером на весь экран. */
public class RemoteActivity extends Screen implements Remote.Listener {
    private static final float[] SPEEDS = {.5f, 1, 1.5f, 2, 3};
    private RemoteView view;
    private Remote remote;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        view = new RemoteView(this);
        view.speed = Outbox.prefs(this).getFloat("speed", 1);
        view.openSetup = () -> startActivity(new Intent(this, SetupActivity.class).putExtra("devices", true));
        view.back.up = this::back; view.sections.up = this::menu;
        RemoteView.Btn[] s = new RemoteView.Btn[1];
        s[0] = new RemoteView.Btn("Чувствительность мыши", null, () -> {
            int i = 0;
            while (i < SPEEDS.length && SPEEDS[i] <= view.speed + .01f) i++;
            view.speed = SPEEDS[i % SPEEDS.length];
            Outbox.prefs(this).edit().putFloat("speed", view.speed).apply();
            s[0].hint = speedName();
        });
        s[0].hint = speedName(); s[0].span = 4;
        RemoteView.Btn voice = new RemoteView.Btn("Голос", null, () -> startActivity(new Intent(this, RingActivity.class)));
        RemoteView.Btn enter = key(0x0D), quiet = key(0xAE), loud = key(0xAF);
        enter.text = "Enter"; enter.row = 0;
        quiet.text = "−"; loud.text = "+";
        for (RemoteView.Btn k : new RemoteView.Btn[]{quiet, loud}) { k.span = 1; k.hint = "звук"; k.row = 1; }
        // Порядок в списке и на экране. Третье значение: видна ли кнопка сразу.
        offer("Esc", "esc", true, key(0x1B)); offer("Все окна", "windows", true, key(0x5B, 0x09)); offer("Вставить", "paste", true, key(0x11, 0x56)); offer("Enter", "enter", true, enter);
        offer("Отменить", "undo", true, key(0x11, 0x5A)); offer("Пауза", "pause", true, key(0xB3)); offer("Голос", "voice", true, voice); offer("Звук − и +", "volume", true, quiet, loud);
        offer("Клавиатура", "keyboard", true, new RemoteView.Btn("", null, this::keyboard)); offer("Геймпад", "gamepad", true, new RemoteView.Btn("", null, () -> view.mode(true)));
        offer("Копия", "copy", false, key(0x11, 0x43)); offer("Вырезать", "cut", false, key(0x11, 0x58)); offer("Выделить всё", "all", false, key(0x11, 0x41)); offer("Сохранить", "save", false, key(0x11, 0x53));
        offer("Стол", "desktop", false, key(0x5B, 0x44)); offer("Стр. назад", "back", false, key(0xA6)); offer("Стр. вперёд", "forward", false, key(0xA7)); offer("Обновить", "refresh", false, key(0x74));
        offer("Tab", "tab", false, key(0x09)); offer("Пробел", "space", false, key(0x20)); offer("Delete", "delete", false, key(0x2E));
        offer("Трек дальше", "next", false, key(0xB0)); offer("Без звука", "mute", false, key(0xAD)); offer("Снимок", "shot", false, key(0x5B, 0x10, 0x53));
        offer("Чувствительность мыши", "speed", true, s[0]);
        show();
        view.menu.add(voice);
        view.menu.add(new RemoteView.Btn("Настройки", null, this::tune));
        view.tune.up = this::tune;
        joystick();
        view.modeChanged = this::mode; // пульт всегда открывается обычным, геймпад включают кнопкой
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
        if (view.game) upright = getResources().getConfiguration().orientation == android.content.res.Configuration.ORIENTATION_PORTRAIT;
        // Возвращаем тот вид, что был до геймпада, даже если телефон ещё держат набок.
        setRequestedOrientation(view.game ? android.content.pm.ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE : upright ? android.content.pm.ActivityInfo.SCREEN_ORIENTATION_PORTRAIT : android.content.pm.ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED);
    }
    private boolean upright;
    /** Из геймпада «Назад» ведёт в обычный пульт, а уже оттуда на прошлый экран. */
    @Override void back() { if (view.game) view.mode(false); else super.back(); }
    private String speedName() { return "×" + (view.speed == Math.round(view.speed) ? String.valueOf(Math.round(view.speed)) : String.valueOf(view.speed)); }
    // ---- Настройки джойстика ----
    private void joystick() {
        android.content.SharedPreferences p = Outbox.prefs(this);
        view.joy = p.getInt("joy", 100) / 100f; view.dead = p.getInt("joyDead", 7) / 100f; view.flip = p.getBoolean("joyFlip", false); view.swap = p.getBoolean("joySwap", false); view.buzz = p.getBoolean("joyBuzz", true);
        view.place();
    }
    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private void tune() {
        LinearLayout l = new LinearLayout(this);
        l.setOrientation(LinearLayout.VERTICAL); l.setPadding(dp(20), dp(4), dp(20), dp(4));
        AlertDialog[] me = new AlertDialog[1];
        if (!view.game) {
            android.widget.Button b = new android.widget.Button(this);
            b.setText("Выбрать кнопки пульта"); b.setAllCaps(false); b.setTextSize(16); b.setTextColor(0xFFFFFFFF); b.setBackground(Look.soft(this, 0xFF111A2B, Look.CY)); b.setStateListAnimator(null); b.setMinHeight(dp(52));
            b.setOnClickListener(v -> { me[0].dismiss(); choose(); });
            LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = dp(8);
            l.addView(b, p);
        }
        slider(l, "Скорость", "joy", 100, 30, 300);
        slider(l, "Не отвечать у центра", "joyDead", 7, 0, 40);
        check(l, "Вверх и вниз наоборот", "joyFlip", false);
        check(l, "Поменять стики местами в геймпаде", "joySwap", false);
        check(l, "Вибрация при нажатии", "joyBuzz", true);
        ScrollView s = new ScrollView(this); s.addView(l);
        me[0] = new AlertDialog.Builder(this).setTitle(view.game ? "Настройки джойстика" : "Настройки пульта").setView(s).setPositiveButton("Готово", null)
                .setNeutralButton("Сбросить джойстик", (d, w) -> { Outbox.prefs(this).edit().remove("joy").remove("joyDead").remove("joyFlip").remove("joySwap").remove("joyBuzz").apply(); joystick(); }).show();
    }
    private void slider(LinearLayout to, String name, String key, int normal, int min, int max) {
        TextView t = new TextView(this);
        t.setTextSize(15); t.setTextColor(0xFFD8F6FF); t.setPadding(0, dp(10), 0, 0);
        SeekBar b = new SeekBar(this);
        int now = Outbox.prefs(this).getInt(key, normal);
        t.setText(name + ": " + now + "%"); b.setContentDescription(name); b.setMax(max - min); b.setProgress(now - min); b.setPadding(dp(14), dp(12), dp(14), dp(12));
        b.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override public void onProgressChanged(SeekBar x, int v, boolean user) { t.setText(name + ": " + (v + min) + "%"); if (user) { Outbox.prefs(RemoteActivity.this).edit().putInt(key, v + min).apply(); joystick(); } }
            @Override public void onStartTrackingTouch(SeekBar x) { }
            @Override public void onStopTrackingTouch(SeekBar x) { }
        });
        to.addView(t); to.addView(b);
    }
    private void check(LinearLayout to, String name, String key, boolean normal) {
        CheckBox c = new CheckBox(this);
        c.setText(name); c.setTextSize(15); c.setTextColor(0xFFD8F6FF); c.setMinHeight(dp(48)); c.setChecked(Outbox.prefs(this).getBoolean(key, normal));
        c.setOnCheckedChangeListener((x, v) -> { Outbox.prefs(this).edit().putBoolean(key, v).apply(); joystick(); });
        to.addView(c);
    }
    private RemoteView.Btn key(int... vk) { return new RemoteView.Btn("", null, () -> remote.keys(vk)); }

    // ---- Какие кнопки показывать ----
    private static final class Offer {
        final String name, id; final boolean normal; final RemoteView.Btn[] keys; final int[] row;
        Offer(String name, String id, boolean normal, RemoteView.Btn... keys) { this.name = name; this.id = "remoteKey." + id; this.normal = normal; this.keys = keys; row = new int[keys.length]; for (int i = 0; i < keys.length; i++) row[i] = keys[i].row; }
    }
    private final java.util.List<Offer> offers = new java.util.ArrayList<>();
    private void offer(String name, String id, boolean normal, RemoteView.Btn... keys) { for (RemoteView.Btn k : keys) if (k.text.isEmpty()) k.text = name; offers.add(new Offer(name, id, normal, keys)); }
    private boolean shown(Offer o) { return Outbox.prefs(this).getBoolean(o.id, o.normal); }
    private void show() {
        view.release(); view.keys.clear();
        for (Offer o : offers) if (shown(o)) for (int i = 0; i < o.keys.length; i++) { o.keys[i].row = o.row[i]; view.keys.add(o.keys[i]); }
        view.place();
    }
    private void choose() {
        String[] names = new String[offers.size()]; boolean[] on = new boolean[names.length];
        for (int i = 0; i < names.length; i++) { names[i] = offers.get(i).name; on[i] = shown(offers.get(i)); }
        new AlertDialog.Builder(this).setTitle("Кнопки пульта")
                .setMultiChoiceItems(names, on, (d, i, v) -> { Outbox.prefs(this).edit().putBoolean(offers.get(i).id, v).apply(); show(); })
                .setPositiveButton("Готово", null)
                .setNeutralButton("Вернуть обычные", (d, w) -> { android.content.SharedPreferences.Editor e = Outbox.prefs(this).edit(); for (Offer o : offers) e.remove(o.id); e.apply(); show(); }).show();
    }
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
    @Override public void state(boolean on, String text) { boolean was = view.on; view.on = on; view.status = text; // без связи палец с кнопки не снимаем, иначе нажатие пропадает
         if (!on) { view.window = ""; if (was) view.release(); } view.invalidate(); }
    @Override public void stats(int cpu, int ram, String window) { view.cpu = cpu; view.ram = ram; view.window = window; view.invalidate(); }
}
