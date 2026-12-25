package com.neoring.phone;

import android.Manifest;
import android.app.Activity;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.graphics.ImageFormat;
import android.graphics.Rect;
import android.graphics.YuvImage;
import android.hardware.camera2.CameraAccessException;
import android.hardware.camera2.CameraCaptureSession;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraDevice;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.CaptureRequest;
import android.media.Image;
import android.media.ImageReader;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.HandlerThread;
import android.provider.Settings;
import android.util.Size;
import android.view.Gravity;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import java.io.ByteArrayOutputStream;
import java.nio.ByteBuffer;
import java.util.Arrays;

/** Камера телефона для компьютера. Включается только кнопкой, работает, пока открыт этот экран, и только по домашней сети.
 *  Если это разрешено здесь же, включить её может и кнопка «ВебКамера» на компьютере. */
public class CameraActivity extends Screen implements SurfaceHolder.Callback {
    private static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8;
    /** Одно включение: всё, что нужно закрыть, лежит здесь. */
    private final class Run {
        Proto.Video video; CameraDevice camera; ImageReader reader; HandlerThread thread; Handler work;
        Size size; int sensor; boolean front, web;
        volatile boolean closed;
    }
    private final Handler ui = new Handler(android.os.Looper.getMainLooper());
    private SurfaceView view;
    private TextView hint, sign;
    private Button power, turn, ask;
    static CameraActivity live;
    private boolean front, ready;
    private Run run;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        front = Outbox.prefs(this).getBoolean("cameraFront", true); live = this;
        view = new SurfaceView(this);
        view.setVisibility(android.view.View.INVISIBLE);
        FrameLayout f = new FrameLayout(this) {
            // Кадр виден целиком: столько же видит и компьютер.
            @Override protected void onLayout(boolean c, int l, int t, int r, int bt) {
                super.onLayout(c, l, t, r, bt);
                if (run == null || run.size == null) return;
                int w = r - l, h = bt - t;
                boolean side = angle(run) % 180 != 0;
                float sw = side ? run.size.getHeight() : run.size.getWidth(), sh = side ? run.size.getWidth() : run.size.getHeight(), k = Math.min(w / sw, h / sh);
                int vw = Math.round(sw * k), vh = Math.round(sh * k);
                view.layout((w - vw) / 2, (h - vh) / 2, (w + vw) / 2, (h + vh) / 2);
            }
        };
        
        f.addView(view);
        LinearLayout top = new LinearLayout(this), low = new LinearLayout(this);
        low.setOrientation(LinearLayout.VERTICAL);
        int p = dp(14);
        sign = new TextView(this);
        sign.setText("●  Компьютер видит камеру"); sign.setTextColor(Color.WHITE); sign.setTextSize(16); sign.setGravity(Gravity.CENTER); sign.setBackground(box(0xE65C1E46, MG)); sign.setPadding(p, p, p, p);
        sign.setVisibility(android.view.View.GONE);
        top.addView(sign, new LinearLayout.LayoutParams(-1, -2));
        hint = new TextView(this);
        hint.setTextColor(0xFFD8F6FF); hint.setTextSize(15); hint.setGravity(Gravity.CENTER); hint.setBackground(box(0xE6111A2B, 0xFF2B5C74)); hint.setPadding(p, p, p, p);
        low.addView(hint, new LinearLayout.LayoutParams(-1, -2));
        LinearLayout row = new LinearLayout(this);
        power = button(row, MG, 0); turn = button(row, CY, dp(10));
        power.setOnClickListener(v -> { if (run == null) begin(); else stop("Камера выключена.", 3); });
        turn.setOnClickListener(v -> {
            front = !front;
            Outbox.prefs(this).edit().putBoolean("cameraFront", front).apply();
            names();
            if (run != null) { stop(null, 0); begin(); }
        });
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(-1, -2);
        l.topMargin = dp(10);
        low.addView(row, l);
        LinearLayout more = new LinearLayout(this);
        ask = button(more, 0xFF2B5C74, 0);
        ask.setOnClickListener(v -> allow());
        low.addView(more, l);
        top.setPadding(p, p, p, p); low.setPadding(p, p, p, p);
        f.addView(top, new FrameLayout.LayoutParams(-1, -2, Gravity.TOP));
        f.addView(low, new FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM));
        setContentView(framed("Камера", f));
        view.getHolder().addCallback(this);
        names();
        hint.setText("Компьютер увидит то, что снимает камера. Работает она, только пока открыт этот экран. Звук не передаётся.");
    }
    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private android.graphics.drawable.Drawable box(int fill, int edge) { return Look.soft(this, fill, edge); }
    private Button button(LinearLayout to, int edge, int left) {
        Button b = new Button(this);
        b.setAllCaps(false); b.setTextSize(15); b.setTextColor(Color.WHITE); b.setBackground(box(0xFF111A2B, edge)); b.setStateListAnimator(null); b.setMinHeight(dp(52));
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(0, -1, 1);
        l.leftMargin = left;
        to.addView(b, l);
        return b;
    }
    private void names() {
        power.setText(run == null ? "Включить камеру" : "Выключить камеру");
        turn.setText(front ? "Сейчас: передняя" : "Сейчас: задняя");
        ask.setText(LinkService.wanted(this) ? "Кнопка «ВебКамера» на компьютере: включена" : "Разрешить включать с компьютера");
        turn.setContentDescription(front ? "Передняя камера. Нажмите, чтобы выбрать заднюю" : "Задняя камера. Нажмите, чтобы выбрать переднюю");
    }

    // ---- Включение и выключение ----
    private void begin() {
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) { requestPermissions(new String[]{Manifest.permission.CAMERA}, 1); return; }
        Run r = run = new Run();
        r.front = front; r.web = LinkService.want != 0;
        names();
        hint.setText("Связываюсь с компьютером…");
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        r.thread = new HandlerThread("camera");
        r.thread.start();
        r.work = new Handler(r.thread.getLooper());
        // Сначала связь, потом камера: без компьютера она не включится.
        r.work.post(() -> {
            try {
                Outbox.Link l = Outbox.link(this);
                if (Outbox.far || !Proto.local(l.pc.getAddress())) throw new Proto.Refused("Компьютер доступен только через интернет. Камера работает лишь в домашней сети Wi-Fi");
                Proto.Video v = l.proto.camera(l.pc, r.web);
                synchronized (r) { r.video = v; if (r.closed) v.close(); }
                ui.post(() -> { if (run == r) choose(r); });
            } catch (Exception e) { fail(r, Outbox.why(e) + "."); }
        });
    }
    private void fail(Run r, String s) { ui.post(() -> { if (run == r) stop(s, 0); }); }
    private void broken(Run r, String s) { ui.post(() -> { if (run == r) stop(s, 4); }); }
    /** Код для кнопки «ВебКамера»: 3 выключили на телефоне, 4 камера не работает, 0 ничего не сообщать. */
    private void stop(String why, int code) {
        Run r = run;
        if (r == null) return;
        run = null;
        if (r.web && code != 0) LinkService.tell(code);
        synchronized (r) { r.closed = true; if (r.video != null) r.video.close(); }
        if (r.camera != null) r.camera.close();
        if (r.reader != null) r.reader.close();
        r.thread.quitSafely();
        view.setVisibility(android.view.View.INVISIBLE);
        ready = false;
        sign.setVisibility(android.view.View.GONE);
        getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        names();
        if (why != null) hint.setText(why);
    }
    @Override protected void onStop() { super.onStop(); stop("Камера выключена, потому что экран был закрыт.", 3); }
    @Override protected void onDestroy() { if (live == this) live = null; super.onDestroy(); }
    /** Просьба компьютера: экран открыт, камера включается и это видно. */
    void web(int want) {
        front = want != 2;
        if (run != null && run.web && run.front == front) return;
        stop(null, 0); begin();
    }
    void webOff() { if (run != null && run.web) stop("Камеру выключили на компьютере.", 0); }
    private void allow() {
        if (LinkService.wanted(this)) {
            new android.app.AlertDialog.Builder(this).setMessage("Запретить компьютеру включать камеру? Постоянная связь с ним тоже выключится.").setNegativeButton("Оставить", null)
                    .setPositiveButton("Запретить", (d, w) -> { LinkService.set(this, false); names(); }).show();
            return;
        }
        new android.app.AlertDialog.Builder(this).setTitle("Кнопка «ВебКамера»").setMessage("Компьютер сможет попросить телефон включить камеру.\n\nЕсли NeoRing открыта на экране, камера включится сразу. Если нет, придёт уведомление, и решать будете вы.\n\nДля этого NeoRing будет держать связь с компьютером, а в шторке останется её значок.")
                .setNegativeButton("Отмена", null).setPositiveButton("Разрешить", (d, w) -> {
                    java.util.List<String> need = new java.util.ArrayList<>();
                    if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) need.add(Manifest.permission.CAMERA);
                    if (android.os.Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) need.add(Manifest.permission.POST_NOTIFICATIONS);
                    if (need.isEmpty()) allowed(); else requestPermissions(need.toArray(new String[0]), 2);
                }).show();
    }
    private void allowed() {
        LinkService.set(this, true);
        names();
        hint.setText(getSystemService(android.app.NotificationManager.class).areNotificationsEnabled() ? "Готово. Теперь камеру можно включить кнопкой «ВебКамера» на компьютере." : "Уведомления запрещены, поэтому камера включится с компьютера, только когда NeoRing открыта на экране.");
    }
    @Override public void onRequestPermissionsResult(int code, String[] p, int[] g) {
        if (code == 2) { if (g.length > 0) allowed(); return; }
        if (g.length == 0) return;
        if (g[0] == PackageManager.PERMISSION_GRANTED) { begin(); return; }
        hint.setText("Без доступа к камере показать её компьютеру нельзя.");
        if (LinkService.want != 0) LinkService.tell(3);
        if (!shouldShowRequestPermissionRationale(Manifest.permission.CAMERA)) startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", getPackageName(), null)));
    }

    // ---- Камера ----
    private String id;
    private void choose(Run r) {
        try {
            CameraManager m = getSystemService(CameraManager.class);
            id = null;
            for (String c : m.getCameraIdList()) {
                Integer face = m.getCameraCharacteristics(c).get(CameraCharacteristics.LENS_FACING);
                boolean fits = face != null && face == (r.front ? CameraCharacteristics.LENS_FACING_FRONT : CameraCharacteristics.LENS_FACING_BACK);
                if (id == null || fits) id = c;
                if (fits) break;
            }
            if (id == null) { stop("Камера не найдена.", 4); return; }
            CameraCharacteristics ch = m.getCameraCharacteristics(id);
            Integer o = ch.get(CameraCharacteristics.SENSOR_ORIENTATION), face = ch.get(CameraCharacteristics.LENS_FACING);
            r.sensor = o == null ? 90 : o;
            r.front = face != null && face == CameraCharacteristics.LENS_FACING_FRONT;
            for (Size s : ch.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP).getOutputSizes(ImageFormat.YUV_420_888)) if (r.size == null || off(s, r.web) < off(r.size, r.web)) r.size = s;
        } catch (CameraAccessException | RuntimeException e) { stop("Камера недоступна.", 4); return; }
        view.getHolder().setFixedSize(r.size.getWidth(), r.size.getHeight());
        view.setVisibility(android.view.View.VISIBLE);
        view.requestLayout();
        if (ready) open(r);
    }
    private static long off(Size s, boolean web) { if (web) return Math.abs((long) s.getWidth() * s.getHeight() - 1280 * 720) + Math.abs(s.getWidth() * 9L - s.getHeight() * 16L); return (s.getWidth() > 1920 || s.getHeight() > 1080 ? 100_000_000L : 0) + Math.abs((long) s.getWidth() * s.getHeight() - 1920 * 1080); }
    @Override public void surfaceCreated(SurfaceHolder h) { }
    @Override public void surfaceChanged(SurfaceHolder h, int f, int w, int v) {
        Run r = run;
        ready = r != null && r.size != null && w == r.size.getWidth() && v == r.size.getHeight();
        if (ready) open(r);
    }
    @Override public void surfaceDestroyed(SurfaceHolder h) { ready = false; stop("Камера выключена.", 3); }

    private void open(Run r) {
        if (r.reader != null) return;
        ImageReader in = r.reader = ImageReader.newInstance(r.size.getWidth(), r.size.getHeight(), ImageFormat.YUV_420_888, 2);
        in.setOnImageAvailableListener(x -> frame(r, x), r.work);
        try {
            getSystemService(CameraManager.class).openCamera(id, new CameraDevice.StateCallback() {
                @Override public void onOpened(CameraDevice c) {
                    if (run != r) { c.close(); return; }
                    r.camera = c;
                    try { start(r, c); } catch (CameraAccessException | RuntimeException e) { stop("Камера недоступна.", 4); }
                }
                @Override public void onDisconnected(CameraDevice c) { c.close(); broken(r, "Камеру заняла другая программа."); }
                @Override public void onError(CameraDevice c, int e) { c.close(); broken(r, "Камера недоступна."); }
            }, ui);
        } catch (CameraAccessException | RuntimeException e) { stop("Камера недоступна.", 4); }
    }
    @SuppressWarnings("deprecation")
    private void start(Run r, CameraDevice c) throws CameraAccessException {
        CaptureRequest.Builder q = c.createCaptureRequest(CameraDevice.TEMPLATE_RECORD);
        q.addTarget(view.getHolder().getSurface());
        q.addTarget(r.reader.getSurface());
        int[] af = getSystemService(CameraManager.class).getCameraCharacteristics(id).get(CameraCharacteristics.CONTROL_AF_AVAILABLE_MODES);
        if (af != null) for (int a : af) if (a == CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO) q.set(CaptureRequest.CONTROL_AF_MODE, a);
        c.createCaptureSession(Arrays.asList(view.getHolder().getSurface(), r.reader.getSurface()), new CameraCaptureSession.StateCallback() {
            @Override public void onConfigured(CameraCaptureSession s) {
                if (run != r) return;
                try { s.setRepeatingRequest(q.build(), null, null); } catch (CameraAccessException | RuntimeException e) { stop("Камера недоступна.", 4); return; }
                sign.setVisibility(android.view.View.VISIBLE);
                hint.setText("Картинка открыта на компьютере, фото делается там. Закроете этот экран, и камера выключится.");
            }
            @Override public void onConfigureFailed(CameraCaptureSession s) { broken(r, "Камера недоступна."); }
        }, ui);
    }

    // ---- Кадры ----
    /** На сколько градусов повернуть кадр по часовой стрелке, чтобы он стоял ровно. */
    private int angle(Run r) {
        int d = getDisplay0() * 90;
        return (r.front ? r.sensor + d : r.sensor - d + 360) % 360;
    }
    @SuppressWarnings("deprecation")
    private int getDisplay0() { return getWindowManager().getDefaultDisplay().getRotation(); }
    private byte[] y = new byte[0], uv = new byte[0], vv = new byte[0], out = new byte[0];
    private static byte[] take(ByteBuffer b, byte[] to) { int n = b.remaining(); if (to.length < n) to = new byte[n]; b.get(to, 0, n); return to; }

    /** Поток камеры сам ждёт ответа компьютера, поэтому при слабой связи кадры пропускаются, а не копятся. */
    private void frame(Run r, ImageReader in) {
        int w, h, ys, cs, cp;
        try (Image i = in.acquireLatestImage()) {
            if (i == null || r.closed) return;
            Image.Plane[] p = i.getPlanes();
            w = i.getWidth() & ~1; h = i.getHeight() & ~1; ys = p[0].getRowStride(); cs = p[1].getRowStride(); cp = p[1].getPixelStride();
            y = take(p[0].getBuffer(), y); uv = take(p[1].getBuffer(), uv); vv = take(p[2].getBuffer(), vv);
        } catch (IllegalStateException e) { return; }
        try {
            int a = angle(r);
            boolean side = a % 180 != 0;
            int ow = side ? h : w, oh = side ? w : h;
            if (out.length != w * h * 3 / 2) out = new byte[w * h * 3 / 2];
            turn(a, w, h, ow, ys, 1, y, null, out, 0);
            turn(a, w / 2, h / 2, ow / 2, cs, cp, vv, uv, out, w * h);
            ByteArrayOutputStream j = new ByteArrayOutputStream(400_000);
            new YuvImage(out, ImageFormat.NV21, ow, oh, null).compressToJpeg(new Rect(0, 0, ow, oh), r.web ? 75 : 82, j);
            if (!r.closed && !r.video.send(j.toByteArray())) fail(r, "Камеру выключили на компьютере.");
        } catch (Exception e) { if (!r.closed) fail(r, "Связь с компьютером прервалась. Камера выключена."); }
    }
    /** Поворачивает одну плоскость. b != null: пишет пары a, b подряд, как нужно NV21. */
    private static void turn(int angle, int w, int h, int ow, int row, int step, byte[] a, byte[] b, byte[] to, int at) {
        int per = b == null ? 1 : 2, dx, dy, from;
        switch (angle) {
            case 90: from = h - 1; dx = ow * per; dy = -per; break;
            case 180: from = (w * h - 1) * per; dx = -per; dy = -ow * per; break;
            case 270: from = (w - 1) * ow * per; dx = -ow * per; dy = per; break;
            default: from = 0; dx = per; dy = ow * per;
        }
        if (angle == 90) from *= per;
        for (int y = 0; y < h; y++) {
            int s = y * row, o = at + from + y * dy;
            if (b == null) for (int x = 0; x < w; x++, s += step, o += dx) to[o] = a[s];
            else for (int x = 0; x < w; x++, s += step, o += dx) { to[o] = a[s]; to[o + 1] = b[s]; }
        }
    }
}
