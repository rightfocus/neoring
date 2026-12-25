package com.neoring.phone;

import android.Manifest;
import android.app.job.JobInfo;
import android.app.job.JobParameters;
import android.app.job.JobScheduler;
import android.app.job.JobService;
import android.content.BroadcastReceiver;
import android.content.ComponentName;
import android.content.ContentUris;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.database.Cursor;
import android.net.Uri;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.provider.MediaStore;
import android.provider.Settings;
import java.util.Locale;

/** Система будит эту задачу, когда в галерее появляется картинка. Если это новый скриншот, спрашиваем о нём. */
public class ShotJob extends JobService {
    private static final Uri IMAGES = MediaStore.Images.Media.EXTERNAL_CONTENT_URI;

    /** После перезагрузки телефона и обновления программы слежение нужно включить заново. */
    public static class Boot extends BroadcastReceiver { @Override public void onReceive(Context c, Intent i) { watch(c); LinkService.start(c); } }

    static String photos() { return Build.VERSION.SDK_INT >= 33 ? Manifest.permission.READ_MEDIA_IMAGES : Manifest.permission.READ_EXTERNAL_STORAGE; }
    static boolean canRead(Context c) { return c.checkSelfPermission(photos()) == PackageManager.PERMISSION_GRANTED; }
    /** В версии для Google Play этих разрешений нет, и вопроса о скриншоте тоже. */
    static boolean offered(Context c) { return Privacy.declared(c, photos()); }
    static boolean wanted(Context c) { return Outbox.prefs(c).getBoolean("shots", false); }
    static boolean ready(Context c) { return offered(c) && wanted(c) && canRead(c) && Settings.canDrawOverlays(c); }
    static void set(Context c, boolean on) {
        Outbox.prefs(c).edit().putBoolean("shots", on).putLong("shotFrom", System.currentTimeMillis() / 1000).apply();
        watch(c);
    }
    static void watch(Context c) {
        JobScheduler s = c.getSystemService(JobScheduler.class);
        if (!ready(c)) s.cancel(3); else if (s.getPendingJob(3) == null) next(c);
    }
    private static void next(Context c) {
        c.getSystemService(JobScheduler.class).schedule(new JobInfo.Builder(3, new ComponentName(c, ShotJob.class))
                .addTriggerContentUri(new JobInfo.TriggerContentUri(IMAGES, JobInfo.TriggerContentUri.FLAG_NOTIFY_FOR_DESCENDANTS))
                .setTriggerContentUpdateDelay(200).setTriggerContentMaxDelay(1000).build());
    }

    @Override public boolean onStartJob(JobParameters p) {
        Context c = getApplicationContext();
        new Thread(() -> {
            Uri u = null;
            try { if (ready(c)) u = fresh(c); } catch (RuntimeException ignored) { } // доступ могли забрать прямо сейчас
            Uri shot = u;
            new Handler(Looper.getMainLooper()).post(() -> {
                if (shot != null) ShotAsk.show(c, shot);
                if (ready(c)) next(c); // изменения, случившиеся за время работы, система передаст следующей задаче
                jobFinished(p, false);
            });
        }).start();
        return true;
    }
    @Override public boolean onStopJob(JobParameters p) { return false; }

    /** Самый новый скриншот, о котором ещё не спрашивали. Старше минуты не предлагаем. */
    private static synchronized Uri fresh(Context c) {
        long now = System.currentTimeMillis() / 1000, from = Math.max(now - 60, Outbox.prefs(c).getLong("shotFrom", 0)), seen = Outbox.prefs(c).getLong("shotId", 0);
        String where = Build.VERSION.SDK_INT >= 29 ? MediaStore.MediaColumns.RELATIVE_PATH : MediaStore.MediaColumns.DATA;
        try (Cursor q = c.getContentResolver().query(IMAGES, new String[]{MediaStore.MediaColumns._ID, where, MediaStore.MediaColumns.DISPLAY_NAME},
                MediaStore.MediaColumns.DATE_ADDED + ">=? AND " + MediaStore.MediaColumns._ID + ">?", new String[]{"" + from, "" + seen}, MediaStore.MediaColumns._ID + " DESC")) {
            while (q != null && q.moveToNext()) {
                String s = (q.getString(1) + "/" + q.getString(2)).toLowerCase(Locale.ROOT);
                if (!s.contains("screenshot") && !s.contains("скриншот")) continue;
                Outbox.prefs(c).edit().putLong("shotId", q.getLong(0)).apply();
                return ContentUris.withAppendedId(IMAGES, q.getLong(0));
            }
        }
        return null;
    }
}
