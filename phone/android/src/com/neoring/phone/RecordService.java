package com.neoring.phone;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.media.AudioAttributes;
import android.media.AudioFocusRequest;
import android.media.AudioManager;
import android.media.MediaRecorder;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.PowerManager;
import android.os.SystemClock;
import android.service.quicksettings.TileService;
import java.io.File;
import java.io.IOException;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

/** Запись голоса и её отправка. Живёт отдельно от кольца, поэтому окно можно свернуть, а экран погасить. */
public class RecordService extends Service {
    static final int IDLE = 0, STARTING = 1, RECORDING = 2, SENDING = 3, SENT = 4, LATER = 5, FAILED = 6, SHORT = 7;
    /** Меняется только в главном потоке, кольцо читает это состояние. */
    static int state = IDLE;
    static String error = "";
    static long started;
    /** Кольцо на экране и само покажет результат. */
    static boolean shown;
    private static RecordService live;

    private final Handler ui = new Handler(Looper.getMainLooper());
    private MediaRecorder rec;
    private File temp;
    private AudioFocusRequest focus;
    private PowerManager.WakeLock wake;

    /** Вызывать, пока кольцо видно: из фона Android микрофон не даёт. */
    static void start(Context c) {
        if (state == STARTING || state == RECORDING) return;
        state = STARTING;
        try { c.startForegroundService(new Intent(c, RecordService.class)); }
        catch (RuntimeException e) { fail("Телефон не разрешил запись"); }
    }
    static void finish() { if (live != null) live.end(); }
    static void cancel() { if (live != null && live.rec != null) { if (live.stop()) live.temp.delete(); state = IDLE; live.quit(); } }
    static float level() {
        try { return live == null || live.rec == null ? 0 : (float) Math.min(1, Math.sqrt(live.rec.getMaxAmplitude() / 32767f) * 1.3); }
        catch (RuntimeException e) { return 0; }
    }
    private static void fail(String why) { state = FAILED; error = why; }

    @Override public IBinder onBind(Intent i) { return null; }
    @Override public void onCreate() { live = this; temp = new File(getCacheDir(), "recording.m4a"); }
    @Override public void onDestroy() {
        if (rec != null) end();
        if (live == this) live = null;
        release();
    }
    @Override public int onStartCommand(Intent i, int flags, int id) {
        try {
            if (Build.VERSION.SDK_INT >= 30) startForeground(1, note(), ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE); else startForeground(1, note());
        } catch (RuntimeException e) { fail("Телефон не разрешил запись"); stopSelf(); return START_NOT_STICKY; }
        if (i != null && "stop".equals(i.getAction())) { if (rec != null) end(); else if (state != SENDING) quit(); }
        else if (rec == null) begin();
        return START_NOT_STICKY;
    }
    private Notification note() {
        NotificationManager m = getSystemService(NotificationManager.class);
        m.createNotificationChannel(new NotificationChannel("rec", "Запись голоса", NotificationManager.IMPORTANCE_LOW));
        PendingIntent open = PendingIntent.getActivity(this, 0, new Intent(this, RingActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE);
        PendingIntent stop = PendingIntent.getForegroundService(this, 1, new Intent(this, RecordService.class).setAction("stop"), PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Builder(this, "rec").setSmallIcon(R.drawable.ic_mic).setContentTitle("NeoRing записывает голос").setContentText("Нажмите, чтобы открыть кольцо")
                .setOngoing(true).setUsesChronometer(true).setContentIntent(open).addAction(new Notification.Action.Builder(null, "Стоп и отправить", stop).build()).build();
    }

    @SuppressWarnings("deprecation")
    private void begin() {
        MediaRecorder r = Build.VERSION.SDK_INT >= 31 ? new MediaRecorder(this) : new MediaRecorder();
        try {
            r.setAudioSource(MediaRecorder.AudioSource.MIC);
            r.setOutputFormat(MediaRecorder.OutputFormat.MPEG_4);
            r.setAudioEncoder(MediaRecorder.AudioEncoder.AAC);
            r.setAudioChannels(1);
            r.setAudioSamplingRate(44100);
            r.setAudioEncodingBitRate(96000);
            r.setMaxFileSize(60L * 1024 * 1024); // больше компьютер не примет, это около 80 минут
            r.setOnInfoListener((m, what, extra) -> { if (what == MediaRecorder.MEDIA_RECORDER_INFO_MAX_FILESIZE_REACHED) end(); });
            r.setOutputFile(temp);
            r.prepare();
            focus = new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT_EXCLUSIVE)
                    .setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build())
                    .setOnAudioFocusChangeListener(x -> { }).build();
            getSystemService(AudioManager.class).requestAudioFocus(focus); // музыка на время записи замолчит
            r.start();
        } catch (IOException | RuntimeException e) {
            r.release();
            releaseFocus();
            fail("Возможно, микрофон занят");
            quit();
            return;
        }
        rec = r;
        if (wake == null) { wake = getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "neoring:voice"); wake.setReferenceCounted(false); }
        wake.acquire(100 * 60_000L);
        started = SystemClock.elapsedRealtime();
        state = RECORDING;
        tile();
    }
    private void releaseFocus() { if (focus != null) { getSystemService(AudioManager.class).abandonAudioFocusRequest(focus); focus = null; } }
    private void release() { if (wake != null && wake.isHeld()) wake.release(); }
    private void tile() { try { TileService.requestListeningState(this, new ComponentName(this, RingTile.class)); } catch (RuntimeException ignored) { } } // плитку могли не добавить

    /** Возвращает false, если записать ничего не успели. */
    private boolean stop() {
        MediaRecorder r = rec;
        rec = null;
        boolean ok = true;
        try { r.stop(); } catch (RuntimeException e) { ok = false; temp.delete(); }
        r.release();
        releaseFocus();
        return ok;
    }
    private void end() {
        if (rec == null) return;
        if (!stop()) { state = SHORT; quit(); return; }
        StringBuilder id = new StringBuilder();
        for (byte b : Proto.random16()) id.append(String.format("%02x", b));
        File to = new File(Outbox.dir(this), id + "_" + new SimpleDateFormat("yyyy-MM-dd HH-mm-ss", Locale.ROOT).format(new Date()) + ".m4a");
        if (!temp.renameTo(to)) { fail("Проверьте свободное место"); quit(); return; }
        Outbox.retryLater(this); // если отправить сейчас не выйдет
        state = SENDING;
        tile();
        Context c = getApplicationContext();
        new Thread(() -> {
            String e = Outbox.flush(c);
            ui.post(() -> {
                if (!shown) Share.toast(c, e == null ? "Запись уже на компьютере" : "Запись отправлю позже: " + e);
                if (rec != null || state == STARTING) return; // уже идёт следующая запись
                state = e == null ? SENT : LATER;
                error = e == null ? "" : e;
                quit();
            });
        }).start();
    }
    private void quit() { release(); tile(); stopForeground(STOP_FOREGROUND_REMOVE); stopSelf(); }
}
