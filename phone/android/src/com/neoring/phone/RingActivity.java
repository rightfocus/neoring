package com.neoring.phone;

import android.Manifest;
import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.media.AudioManager;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.view.HapticFeedbackConstants;
import android.view.KeyEvent;
import android.view.WindowManager;
import java.util.Locale;

/** Прозрачное окно с кольцом поверх текущей программы. Пишет звук служба RecordService. */
public class RingActivity extends Activity implements RingView.Listener {
    private final Handler ui = new Handler(Looper.getMainLooper());
    private RingView ring;
    private final Runnable tick = this::tick;
    private long created;
    private boolean leaving;
    private AudioManager audio;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        created = SystemClock.uptimeMillis();
        audio = getSystemService(AudioManager.class);
        ring = new RingView(this);
        ring.listener = this;
        ring.centerIcon = getDrawable(R.drawable.ic_mic).mutate();
        ring.setItems(
                item(R.drawable.ic_mic, "Голосовое", "Записать и отправить на компьютер", this::record),
                item(R.drawable.ic_web, "Браузер", "Открыть браузер", () -> go(Intent.makeMainSelectorActivity(Intent.ACTION_MAIN, Intent.CATEGORY_APP_BROWSER))),
                item(R.drawable.ic_music, "Музыка", "Пауза / играть", () -> leave(() -> media(KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE))),
                item(R.drawable.ic_next, "Дальше", "Следующий трек", () -> leave(() -> media(KeyEvent.KEYCODE_MEDIA_NEXT))),
                item(R.drawable.ic_money, "Деньги", "Записать доход или расход", () -> go(new Intent(this, QuickMoney.class))),
                item(R.drawable.ic_tuner, "Тюнер", "Настроить гитару", () -> go(new Intent(this, TunerActivity.class))),
                item(R.drawable.ic_mouse, "Пульт", "Мышь и джойстик компьютера", () -> go(new Intent(this, RemoteActivity.class))),
                item(R.drawable.ic_link, "Связь", "Компьютер и настройки", () -> go(new Intent(this, SetupActivity.class))),
                item(R.drawable.ic_spaces, "Области", "Рабочие области компьютера", () -> go(new Intent(this, SpacesActivity.class))),
                item(R.drawable.ic_camera, "Камера", "Показать компьютеру", () -> go(new Intent(this, CameraActivity.class))),
                item(R.drawable.ic_memory, "Память", "Общие скриншоты и промты", () -> go(new Intent(this, MemoryActivity.class))),
                item(R.drawable.ic_server, "Сервер", "Действия на вашем VDS", () -> go(new Intent(this, ServerActivity.class))),
                item(R.drawable.ic_volume, "Громкость", "Показать регулятор", () -> leave(() -> audio.adjustSuggestedStreamVolume(AudioManager.ADJUST_SAME, AudioManager.USE_DEFAULT_STREAM_TYPE, AudioManager.FLAG_SHOW_UI))));
        setContentView(ring);
        getWindow().setLayout(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT);
        ring.post(() -> ring.performHapticFeedback(HapticFeedbackConstants.LONG_PRESS));
        // Прошлый результат уже неинтересен, а идущую запись показываем.
        if (RecordService.state >= RecordService.SENT) RecordService.state = RecordService.IDLE;
        ring.post(tick);
        // Запись начинается сразу, только если нажали микрофон на нашем виджете: снаружи .RingVoice недоступен.
        if (b == null && getIntent().getComponent() != null && getIntent().getComponent().getClassName().endsWith(".RingVoice")) ring.post(this::record);
        if (Outbox.waiting(this).length > 0) new Thread(() -> Outbox.flush(getApplicationContext())).start();
    }
    private RingView.Item item(int icon, String name, String hint, Runnable r) { return new RingView.Item(getDrawable(icon).mutate(), name, hint, r); }

    // Повторное нажатие на плитку или иконку: закончить запись или закрыть кольцо.
    @Override protected void onNewIntent(Intent i) {
        // Система могла восстановить окно ради этого же нажатия: тогда оно не должно его закрыть.
        if (SystemClock.uptimeMillis() - created < 500) return;
        if (recording()) { RecordService.finish(); tick(); } else leave(null);
    }
    @Override public void onBackPressed() { leave(null); }
    @Override public void center() { if (recording()) { RecordService.finish(); tick(); } else record(); }
    @Override public void outside() { leave(null); }
    @Override public void cancel() {
        RecordService.cancel();
        tick();
        say("Запись удалена", "");
        ui.postDelayed(() -> leave(null), 700);
    }

    private void leave(Runnable then) {
        if (leaving) return;
        leaving = true;
        if (recording()) android.widget.Toast.makeText(this, "Запись продолжается. Чтобы закончить, откройте кольцо.", android.widget.Toast.LENGTH_LONG).show();
        ring.close(() -> { if (then != null) then.run(); finish(); overridePendingTransition(0, 0); });
    }
    /** На экране блокировки без отпечатка или пароля работают только голос, музыка и громкость. */
    private void go(Intent i) {
        android.app.KeyguardManager k = getSystemService(android.app.KeyguardManager.class);
        if (!k.isKeyguardLocked()) { leave(() -> open(i)); return; }
        k.requestDismissKeyguard(this, new android.app.KeyguardManager.KeyguardDismissCallback() { @Override public void onDismissSucceeded() { leave(() -> open(i)); } });
    }
    private void open(Intent i) {
        try { startActivity(i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); }
        catch (ActivityNotFoundException e) { android.widget.Toast.makeText(this, "Нет подходящей программы", android.widget.Toast.LENGTH_SHORT).show(); }
    }
    private void media(int key) {
        audio.dispatchMediaKeyEvent(new KeyEvent(KeyEvent.ACTION_DOWN, key));
        audio.dispatchMediaKeyEvent(new KeyEvent(KeyEvent.ACTION_UP, key));
    }
    private void say(String title, String hint) { ring.title = title; ring.hint = hint; ring.invalidate(); }

    private void record() {
        if (leaving || recording() || RecordService.state == RecordService.STARTING) return;
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 1);
            return;
        }
        RecordService.start(this);
        tick();
    }
    @Override public void onRequestPermissionsResult(int code, String[] p, int[] r) {
        if (r.length > 0 && r[0] == PackageManager.PERMISSION_GRANTED) record();
        else say("Нет доступа к микрофону", "Разрешите его в настройках");
    }
    /** Показывает, что делает служба записи, пока ей есть что сказать. */
    private void tick() {
        ui.removeCallbacks(tick);
        if (leaving) return;
        int st = RecordService.state;
        boolean rec = st == RecordService.RECORDING;
        if (rec != ring.recording) {
            ring.recording = rec; ring.level = 0;
            ring.centerIcon = getDrawable(rec ? R.drawable.ic_stop : R.drawable.ic_mic).mutate();
            if (rec) getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); else getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        }
        switch (st) {
            case RecordService.RECORDING:
                long s = (SystemClock.elapsedRealtime() - RecordService.started) / 1000;
                ring.level = RecordService.level();
                say(String.format(Locale.ROOT, "Запись %d:%02d", s / 60, s % 60), "Центр: стоп, мимо: свернуть");
                break;
            case RecordService.SENDING: say("Отправляю…", "Кольцо можно закрыть"); break;
            case RecordService.SENT: done("Сохранено", "Запись уже на компьютере", 1300); return;
            case RecordService.LATER: done("Отправлю позже", RecordService.error, 2800); return;
            case RecordService.FAILED: RecordService.state = RecordService.IDLE; say("Не удалось записать", RecordService.error); return;
            case RecordService.SHORT: RecordService.state = RecordService.IDLE; say("Слишком коротко", "Запись не сохранена"); return;
            case RecordService.IDLE: return;
        }
        ui.postDelayed(tick, 80);
    }
    private void done(String title, String hint, int wait) {
        RecordService.state = RecordService.IDLE;
        say(title, hint);
        ring.performHapticFeedback(HapticFeedbackConstants.LONG_PRESS);
        ui.postDelayed(() -> { if (RecordService.state == RecordService.IDLE) leave(null); }, wait);
    }
    private static boolean recording() { return RecordService.state == RecordService.RECORDING; }
    @Override protected void onStart() { super.onStart(); RecordService.shown = true; }
    // Окно закрывается, а запись продолжается в службе.
    @Override protected void onStop() {
        super.onStop();
        RecordService.shown = false;
        ui.removeCallbacks(tick);
        if (!isFinishing()) finish();
    }
}
