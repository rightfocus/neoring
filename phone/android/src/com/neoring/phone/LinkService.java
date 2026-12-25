package com.neoring.phone;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.ServiceInfo;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.NetworkRequest;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.PowerManager;
import java.io.IOException;

/**
 * Ждёт просьбу компьютера включить камеру (кнопка «ВебКамера» в NeoRing). Работает, только если это разрешили в разделе «Камера».
 * Сама камеру не включает: открывает экран камеры, если приложение на виду, иначе спрашивает уведомлением.
 */
public class LinkService extends Service implements SharedPreferences.OnSharedPreferenceChangeListener {
    /** Чего ждёт компьютер: 0 ничего, 1 переднюю камеру, 2 заднюю. asked: на телефоне ещё не ответили. Меняются только в главном потоке. */
    static int want;
    static boolean asked;
    private static LinkService live;
    private static final int[] PAUSE = {3, 10, 30, 60, 120, 300};

    private final Handler ui = new Handler(Looper.getMainLooper());
    private final Object lock = new Object(), out = new Object();
    private volatile boolean alive = true;
    private volatile Proto.Channel link;
    private boolean hurry;
    private int tries;
    private final ConnectivityManager.NetworkCallback nets = new ConnectivityManager.NetworkCallback() {
        @Override public void onAvailable(Network n) { wake(); }
        @Override public void onLost(Network n) { drop(); }
    };

    static boolean wanted(Context c) { return Outbox.prefs(c).getBoolean("webcam", false); }
    static void set(Context c, boolean on) {
        Outbox.prefs(c).edit().putBoolean("webcam", on).apply();
        if (on) start(c); else c.stopService(new Intent(c, LinkService.class));
    }
    static void start(Context c) {
        if (live != null || !wanted(c) || Outbox.code(c).isEmpty()) return;
        try { c.startForegroundService(new Intent(c, LinkService.class)); } catch (RuntimeException ignored) { } // из фона нельзя: включится, когда откроют приложение
    }
    /** Ответ на просьбу: 2 жду человека, 3 отказ, 4 камера не работает. */
    static void tell(int code) {
        if (code != 2) { asked = false; if (live != null) live.unask(); }
        LinkService s = live;
        if (s != null) new Thread(() -> s.write(new byte[]{1, (byte) code})).start();
    }
    /** Человек открыл приложение или нажал на уведомление. */
    static void open(Screen s) {
        if (s instanceof CameraActivity) { asked = false; if (live != null) live.unask(); ((CameraActivity) s).web(want); }
        else s.startActivity(new Intent(s, CameraActivity.class));
    }

    @Override public IBinder onBind(Intent i) { return null; }
    @Override public void onCreate() {
        live = this;
        NotificationManager m = getSystemService(NotificationManager.class);
        m.createNotificationChannel(new NotificationChannel("link", "Связь с компьютером", NotificationManager.IMPORTANCE_MIN));
        m.createNotificationChannel(new NotificationChannel("webcam", "Просьба включить камеру", NotificationManager.IMPORTANCE_HIGH));
        Outbox.prefs(this).registerOnSharedPreferenceChangeListener(this);
        getSystemService(ConnectivityManager.class).registerNetworkCallback(new NetworkRequest.Builder().addTransportType(NetworkCapabilities.TRANSPORT_WIFI).removeCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET).build(), nets);
        new Thread(this::loop, "link").start();
    }
    @Override public int onStartCommand(Intent i, int flags, int id) {
        Notification n = new Notification.Builder(this, "link").setSmallIcon(R.drawable.ic_camera).setContentTitle("NeoRing на связи с компьютером").setContentText("Компьютер может попросить включить камеру")
                .setOngoing(true).setShowWhen(false).setContentIntent(PendingIntent.getActivity(this, 0, new Intent(this, CameraActivity.class), PendingIntent.FLAG_IMMUTABLE))
                .addAction(new Notification.Action.Builder(null, "Отключить", service("off", 1)).build()).build();
        try { if (Build.VERSION.SDK_INT >= 29) startForeground(2, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE); else startForeground(2, n); }
        catch (RuntimeException e) { stopSelf(); return START_NOT_STICKY; }
        String a = i == null ? null : i.getAction();
        if ("off".equals(a)) { set(this, false); return START_NOT_STICKY; }
        if ("no".equals(a) && asked) tell(3);
        if (!wanted(this)) { stopSelf(); return START_NOT_STICKY; }
        return START_STICKY;
    }
    private PendingIntent service(String action, int id) { return PendingIntent.getForegroundService(this, id, new Intent(this, LinkService.class).setAction(action), PendingIntent.FLAG_IMMUTABLE); }
    @Override public void onDestroy() {
        alive = false;
        if (live == this) live = null;
        Outbox.prefs(this).unregisterOnSharedPreferenceChangeListener(this);
        getSystemService(ConnectivityManager.class).unregisterNetworkCallback(nets);
        off();
        drop(); wake();
    }
    /** Выбрали другой компьютер: прежний больше не может ничего просить. */
    @Override public void onSharedPreferenceChanged(SharedPreferences p, String k) { if ("code".equals(k)) { off(); drop(); wake(); } }

    // ---- Просьбы ----
    private void ask(int front) {
        want = front; asked = true; tell(2);
        Screen s = Screen.front;
        if (s != null) { open(s); return; }
        PendingIntent yes = PendingIntent.getActivity(this, 3, new Intent(this, CameraActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE), no = service("no", 2);
        getSystemService(NotificationManager.class).notify(3, new Notification.Builder(this, "webcam").setSmallIcon(R.drawable.ic_camera).setContentTitle("Включить камеру?").setContentText("На компьютере нажали «ВебКамера»")
                .setCategory(Notification.CATEGORY_CALL).setAutoCancel(true).setContentIntent(yes).setDeleteIntent(no)
                .addAction(new Notification.Action.Builder(null, "Включить", yes).build()).addAction(new Notification.Action.Builder(null, "Не сейчас", no).build()).build());
    }
    private void unask() { getSystemService(NotificationManager.class).cancel(3); }
    private void off() {
        want = 0; asked = false; unask();
        if (CameraActivity.live != null) CameraActivity.live.webOff();
    }

    // ---- Связь ----
    private void wake() { synchronized (lock) { hurry = true; lock.notifyAll(); } }
    private void drop() { Proto.Channel l = link; if (l != null) new Thread(() -> { try { l.close(); } catch (IOException ignored) { } }).start(); }
    private void write(byte[] d) { Proto.Channel l = link; if (l != null) synchronized (out) { try { l.write(d); } catch (IOException e) { drop(); } } }
    private void loop() {
        PowerManager.WakeLock w = getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "neoring:link");
        w.setReferenceCounted(false);
        while (alive) {
            try {
                Outbox.Link l = Outbox.link(this);
                if (Outbox.far || !Proto.local(l.pc.getAddress())) throw new IOException("Камера работает только дома");
                Proto.Channel c = l.proto.wait(l.pc);
                link = c; tries = 0;
                while (alive) {
                    byte[] d = c.read();
                    w.acquire(10_000); // телефон мог спать
                    if (d[0] == 0) write(new byte[]{0});
                    else if (d[0] == 1 || d[0] == 2) { int f = d[0]; ui.post(() -> { if (alive) ask(f); }); }
                    else if (d[0] == 3) ui.post(this::off);
                }
            } catch (Exception ignored) { }
            Proto.Channel c = link;
            link = null;
            if (c != null) {
                try { c.close(); } catch (IOException ignored) { }
                ui.post(() -> { if (asked) { asked = false; want = 0; unask(); } }); // вопрос устарел, после восстановления связи компьютер спросит снова
            }
            synchronized (lock) {
                try { if (alive && !hurry) lock.wait(PAUSE[Math.min(tries++, PAUSE.length - 1)] * 1000L); else if (hurry) { tries = 0; lock.wait(500); } } catch (InterruptedException e) { return; }
                hurry = false;
            }
        }
    }
}
