package com.neoring.phone;

import android.Manifest;
import android.accessibilityservice.AccessibilityService;
import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.media.AudioAttributes;
import android.media.AudioFocusRequest;
import android.media.AudioManager;
import android.media.MediaRecorder;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.view.HapticFeedbackConstants;
import android.view.KeyEvent;
import android.view.WindowManager;
import java.io.File;
import java.io.IOException;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

/** Прозрачное окно с кольцом поверх текущей программы. Пока оно на экране, можно писать звук. */
public class RingActivity extends Activity implements RingView.Listener {
    private final Handler ui = new Handler(Looper.getMainLooper());
    private RingView ring;
    private MediaRecorder rec;
    private File temp;
    private long started, created;
    private boolean leaving;
    private AudioManager audio;
    private AudioFocusRequest focus;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        created = SystemClock.uptimeMillis();
        audio = getSystemService(AudioManager.class);
        ring = new RingView(this);
        ring.listener = this;
        ring.frame = Outbox.frame(this);
        ring.centerIcon = getDrawable(R.drawable.ic_mic).mutate();
        ring.setItems(
                item(R.drawable.ic_mic, "Голосовое", "Записать и отправить на компьютер", this::record),
                item(R.drawable.ic_web, "Браузер", "Открыть браузер", () -> leave(() -> open(Intent.makeMainSelectorActivity(Intent.ACTION_MAIN, Intent.CATEGORY_APP_BROWSER)))),
                item(R.drawable.ic_music, "Музыка", "Пауза / играть", () -> leave(() -> media(KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE))),
                item(R.drawable.ic_next, "Дальше", "Следующий трек", () -> leave(() -> media(KeyEvent.KEYCODE_MEDIA_NEXT))),
                item(R.drawable.ic_mouse, "Пульт", "Мышь и джойстик компьютера", () -> leave(() -> open(new Intent(this, RemoteActivity.class)))),
                item(R.drawable.ic_link, "Связь", "Компьютер и настройки", () -> leave(() -> open(new Intent(this, SetupActivity.class)))),
                item(R.drawable.ic_shot, "Скриншот", "Снимок сразу в общую память", this::shot),
                item(R.drawable.ic_memory, "Память", "Общие скриншоты и промты", () -> leave(() -> open(new Intent(this, MemoryActivity.class)))),
                item(R.drawable.ic_server, "Сервер", "Действия на вашем VDS", () -> leave(() -> open(new Intent(this, ServerActivity.class)))),
                item(R.drawable.ic_volume, "Громкость", "Показать регулятор", () -> leave(() -> audio.adjustSuggestedStreamVolume(AudioManager.ADJUST_SAME, AudioManager.USE_DEFAULT_STREAM_TYPE, AudioManager.FLAG_SHOW_UI))),
                item(R.drawable.ic_lock, "Блокировка", "Выключить экран", () -> system(AccessibilityService.GLOBAL_ACTION_LOCK_SCREEN)));
        setContentView(ring);
        getWindow().setLayout(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT);
        ring.post(() -> ring.performHapticFeedback(HapticFeedbackConstants.LONG_PRESS));
        if (Outbox.waiting(this).length > 0) new Thread(() -> Outbox.flush(getApplicationContext())).start();
    }
    private RingView.Item item(int icon, String name, String hint, Runnable r) { return new RingView.Item(getDrawable(icon).mutate(), name, hint, r); }

    // Повторное нажатие двух кнопок: закончить запись или закрыть кольцо.
    @Override protected void onNewIntent(Intent i) {
        // Система могла восстановить окно ради этого же нажатия: тогда оно не должно его закрыть.
        if (SystemClock.uptimeMillis() - created < 500) return;
        if (rec != null) finishRecording(); else leave(null);
    }
    @Override public void onBackPressed() { if (rec != null) finishRecording(); else leave(null); }
    @Override public void center() { if (rec != null) finishRecording(); else record(); }
    @Override public void frame() { ring.frame = !ring.frame; Outbox.frame(this, ring.frame); }
    @Override public void outside() { if (rec == null) leave(null); }
    @Override public void cancel() {
        if (stop() != null) temp.delete();
        say("Запись удалена", "");
        ui.postDelayed(() -> leave(null), 700);
    }

    private void leave(Runnable then) {
        if (leaving) return;
        leaving = true;
        ring.close(() -> { if (then != null) then.run(); finish(); overridePendingTransition(0, 0); });
    }
    private void open(Intent i) {
        try { startActivity(i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); }
        catch (ActivityNotFoundException e) { android.widget.Toast.makeText(this, "Нет подходящей программы", android.widget.Toast.LENGTH_SHORT).show(); }
    }
    private void media(int key) {
        audio.dispatchMediaKeyEvent(new KeyEvent(KeyEvent.ACTION_DOWN, key));
        audio.dispatchMediaKeyEvent(new KeyEvent(KeyEvent.ACTION_UP, key));
    }
    private void system(int action) {
        if (KeysService.live == null) { say("Нужно разрешение", "Включите NeoRing в разделе «Связь»"); return; }
        leave(() -> KeysService.later(action));
    }
    private void shot() {
        if (KeysService.live == null || Build.VERSION.SDK_INT < 30) { system(AccessibilityService.GLOBAL_ACTION_TAKE_SCREENSHOT); return; }
        android.content.Context c = getApplicationContext();
        leave(() -> KeysService.shoot(b -> Share.image(c, b)));
    }
    private void say(String title, String hint) { ring.title = title; ring.hint = hint; ring.invalidate(); }

    private void record() {
        if (rec != null || leaving) return;
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 1);
            return;
        }
        temp = new File(getCacheDir(), "recording.m4a");
        MediaRecorder r = Build.VERSION.SDK_INT >= 31 ? new MediaRecorder(this) : new MediaRecorder();
        try {
            r.setAudioSource(MediaRecorder.AudioSource.MIC);
            r.setOutputFormat(MediaRecorder.OutputFormat.MPEG_4);
            r.setAudioEncoder(MediaRecorder.AudioEncoder.AAC);
            r.setAudioChannels(1);
            r.setAudioSamplingRate(44100);
            r.setAudioEncodingBitRate(96000);
            r.setMaxFileSize(60L * 1024 * 1024); // больше компьютер не примет, это около 80 минут
            r.setOnInfoListener((m, what, extra) -> { if (what == MediaRecorder.MEDIA_RECORDER_INFO_MAX_FILESIZE_REACHED) finishRecording(); });
            r.setOutputFile(temp);
            r.prepare();
            focus = new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT_EXCLUSIVE)
                    .setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build())
                    .setOnAudioFocusChangeListener(x -> { }).build();
            audio.requestAudioFocus(focus); // музыка на время записи замолчит
            r.start();
        } catch (IOException | RuntimeException e) {
            r.release();
            releaseFocus();
            say("Не удалось начать запись", "Возможно, микрофон занят");
            return;
        }
        rec = r;
        started = SystemClock.elapsedRealtime();
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        ring.recording = true;
        ring.centerIcon = getDrawable(R.drawable.ic_stop).mutate();
        tick();
    }
    @Override public void onRequestPermissionsResult(int code, String[] p, int[] r) {
        if (r.length > 0 && r[0] == PackageManager.PERMISSION_GRANTED) record();
        else say("Нет доступа к микрофону", "Разрешите его в настройках");
    }
    private void tick() {
        if (rec == null) return;
        long s = (SystemClock.elapsedRealtime() - started) / 1000;
        ring.level = (float) Math.min(1, Math.sqrt(rec.getMaxAmplitude() / 32767f) * 1.3);
        say(String.format(Locale.ROOT, "Запись %d:%02d", s / 60, s % 60), "Центр: стоп и отправить");
        ui.postDelayed(this::tick, 80);
    }
    private void releaseFocus() { if (focus != null) { audio.abandonAudioFocusRequest(focus); focus = null; } }

    /** Останавливает запись. Возвращает файл или null, если записать ничего не успели. */
    private File stop() {
        MediaRecorder r = rec;
        rec = null;
        boolean ok = true;
        try { r.stop(); } catch (RuntimeException e) { ok = false; temp.delete(); }
        r.release();
        releaseFocus();
        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        ring.recording = false; ring.level = 0;
        ring.centerIcon = getDrawable(R.drawable.ic_mic).mutate();
        return ok ? temp : null;
    }
    private void finishRecording() {
        File f = stop();
        if (f == null) { say("Слишком коротко", "Запись не сохранена"); return; }
        StringBuilder id = new StringBuilder();
        for (byte b : Proto.random16()) id.append(String.format("%02x", b));
        File to = new File(Outbox.dir(this), id + "_" + new SimpleDateFormat("yyyy-MM-dd HH-mm-ss", Locale.ROOT).format(new Date()) + ".m4a");
        if (!f.renameTo(to)) { say("Не удалось сохранить запись", "Проверьте свободное место"); return; }
        Outbox.retryLater(this); // если окно закроют раньше, чем запись уйдёт
        say("Отправляю…", "Ищу компьютер");
        new Thread(() -> {
            String error = Outbox.flush(getApplicationContext());
            ui.post(() -> {
                if (rec != null) return; // уже идёт следующая запись
                if (error == null) say("Сохранено", "Запись уже на компьютере"); else say("Отправлю позже", error);
                ring.performHapticFeedback(HapticFeedbackConstants.LONG_PRESS);
                ui.postDelayed(() -> { if (rec == null) leave(null); }, error == null ? 1300 : 2800);
            });
        }).start();
    }
    // Экран погас или открыли другую программу: записанное не теряем.
    @Override protected void onStop() {
        super.onStop();
        if (rec != null) finishRecording();
        if (!isFinishing()) finish();
    }
}
