package com.neoring.phone;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.ImageFormat;
import android.graphics.drawable.GradientDrawable;
import android.hardware.camera2.CameraAccessException;
import android.hardware.camera2.CameraCaptureSession;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraDevice;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.CaptureRequest;
import android.hardware.camera2.params.StreamConfigurationMap;
import android.media.Image;
import android.media.ImageReader;
import android.os.Bundle;
import android.os.Handler;
import android.os.HandlerThread;
import android.util.Size;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.view.View;
import android.widget.FrameLayout;
import android.widget.TextView;
import java.util.Arrays;

/** Наводит камеру на QR-код в окне NeoRingLink. Кадры никуда не сохраняются и не отправляются. */
public class ScanActivity extends Screen implements SurfaceHolder.Callback {
    private HandlerThread thread;
    private Handler work;
    private CameraDevice camera;
    private ImageReader reader;
    private SurfaceView view;
    private TextView hint;
    private Size size;
    private String id;
    private int sensor;
    private boolean ready, visible;
    private volatile boolean done;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        view = new SurfaceView(this);
        FrameLayout f = new FrameLayout(this) {
            // Кадр заполняет экран без искажений, лишнее уходит за края.
            @Override protected void onLayout(boolean c, int l, int t, int r, int bt) {
                super.onLayout(c, l, t, r, bt);
                if (size == null) return;
                int w = r - l, h = bt - t;
                int turn = getDisplay() == null ? 0 : getDisplay().getRotation() * 90;
                boolean side = (sensor + turn) % 180 != 0;
                float sw = side ? size.getHeight() : size.getWidth(), sh = side ? size.getWidth() : size.getHeight(), k = Math.max(w / sw, h / sh);
                int vw = Math.round(sw * k), vh = Math.round(sh * k);
                view.layout((w - vw) / 2, (h - vh) / 2, (w + vw) / 2, (h + vh) / 2);
            }
        };
        f.setBackgroundColor(Color.BLACK);
        f.addView(view);
        float d = getResources().getDisplayMetrics().density;
        View frame = new View(this);
        GradientDrawable g = new GradientDrawable();
        g.setStroke(Math.round(5 * d), 0x5522E6FF); g.setCornerRadius(28 * d);
        frame.setBackground(g);
        f.addView(frame, new FrameLayout.LayoutParams(Math.round(250 * d), Math.round(250 * d), Gravity.CENTER));
        hint = new TextView(this);
        hint.setText("Наведите камеру на QR-код в окне NeoRingLink на компьютере");
        hint.setTextColor(Color.WHITE); hint.setTextSize(16); hint.setGravity(Gravity.CENTER); hint.setBackgroundColor(0xE6111A2B);
        int p = Math.round(16 * d);
        hint.setPadding(p, p, p, p);
        FrameLayout.LayoutParams l = new FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM);
        l.setMargins(p, p, p, p * 4);
        f.addView(hint, l);
        setContentView(framed("QR-код", f));

        try {
            CameraManager m = getSystemService(CameraManager.class);
            for (String c : m.getCameraIdList()) {
                Integer face = m.getCameraCharacteristics(c).get(CameraCharacteristics.LENS_FACING);
                if (id == null || face != null && face == CameraCharacteristics.LENS_FACING_BACK) { id = c; if (face != null && face == CameraCharacteristics.LENS_FACING_BACK) break; }
            }
            if (id == null) { fail("Камера не найдена"); return; }
            CameraCharacteristics ch = m.getCameraCharacteristics(id);
            Integer o = ch.get(CameraCharacteristics.SENSOR_ORIENTATION);
            sensor = o == null ? 90 : o;
            StreamConfigurationMap map = ch.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP);
            // Около 1280x720: мелкие квадратики видны, а разбор кадра быстрый.
            for (Size s : map.getOutputSizes(ImageFormat.YUV_420_888)) if (size == null || off(s) < off(size)) size = s;
        } catch (CameraAccessException | RuntimeException e) { fail("Камера недоступна"); return; }
        view.getHolder().setFixedSize(size.getWidth(), size.getHeight());
        view.getHolder().addCallback(this);
    }
    private static long off(Size s) { return Math.abs((long) s.getWidth() * s.getHeight() - 1280 * 720) + (s.getWidth() * 9 == s.getHeight() * 16 ? 0 : 200_000); }
    private void fail(String s) { hint.setText(s + ". Введите код вручную."); }

    @Override protected void onStart() {
        super.onStart();
        visible = true;
        thread = new HandlerThread("scan");
        thread.start();
        work = new Handler(thread.getLooper());
        open();
    }
    @Override protected void onStop() {
        super.onStop();
        visible = false;
        close();
        thread.quitSafely();
    }
    private void close() {
        if (camera != null) { camera.close(); camera = null; }
        if (reader != null) { reader.close(); reader = null; }
    }
    @Override public void surfaceCreated(SurfaceHolder h) { }
    @Override public void surfaceChanged(SurfaceHolder h, int f, int w, int v) { if (!ready && w == size.getWidth() && v == size.getHeight()) { ready = true; open(); } }
    @Override public void surfaceDestroyed(SurfaceHolder h) { ready = false; close(); }

    private void open() {
        if (!ready || !visible || reader != null || done) return;
        ImageReader r = reader = ImageReader.newInstance(size.getWidth(), size.getHeight(), ImageFormat.YUV_420_888, 2);
        r.setOnImageAvailableListener(this::frame, work);
        try {
            getSystemService(CameraManager.class).openCamera(id, new CameraDevice.StateCallback() {
                @Override public void onOpened(CameraDevice c) {
                    if (r != reader) { c.close(); return; }
                    camera = c;
                    try { start(c, r); } catch (CameraAccessException | RuntimeException e) { fail("Камера недоступна"); }
                }
                @Override public void onDisconnected(CameraDevice c) { c.close(); if (camera == c) { camera = null; fail("Камеру заняла другая программа"); } }
                @Override public void onError(CameraDevice c, int e) { c.close(); if (camera == c) camera = null; fail("Камера недоступна"); }
            }, new Handler(getMainLooper()));
        } catch (CameraAccessException | RuntimeException e) { fail("Камера недоступна"); }
    }
    @SuppressWarnings("deprecation") // новый способ есть только с Android 9 и ничего не меняет
    private void start(CameraDevice c, ImageReader r) throws CameraAccessException {
        CaptureRequest.Builder q = c.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW);
        q.addTarget(view.getHolder().getSurface());
        q.addTarget(r.getSurface());
        int[] af = getSystemService(CameraManager.class).getCameraCharacteristics(id).get(CameraCharacteristics.CONTROL_AF_AVAILABLE_MODES);
        if (af != null) for (int a : af) if (a == CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE) q.set(CaptureRequest.CONTROL_AF_MODE, a);
        c.createCaptureSession(Arrays.asList(view.getHolder().getSurface(), r.getSurface()), new CameraCaptureSession.StateCallback() {
            @Override public void onConfigured(CameraCaptureSession s) {
                if (camera != c) return;
                try { s.setRepeatingRequest(q.build(), null, null); } catch (CameraAccessException | RuntimeException e) { fail("Камера недоступна"); }
            }
            @Override public void onConfigureFailed(CameraCaptureSession s) { fail("Камера недоступна"); }
        }, new Handler(getMainLooper()));
    }

    private byte[] gray = new byte[0];
    private void frame(ImageReader r) {
        int stride, w, h;
        try (Image i = r.acquireLatestImage()) {
            if (i == null || done) return;
            java.nio.ByteBuffer b = i.getPlanes()[0].getBuffer();
            stride = i.getPlanes()[0].getRowStride(); w = i.getWidth(); h = i.getHeight();
            if (gray.length < stride * h) gray = new byte[stride * h];
            b.get(gray, 0, Math.min(b.remaining(), gray.length));
        } catch (IllegalStateException e) { return; } // окно уже закрывается
        String s = Qr.read(gray, stride, w, h);
        if (s == null) return;
        boolean ours = Pairing.parse(s) != null;
        if (ours) done = true;
        runOnUiThread(() -> {
            if (!ours) { hint.setText("Это другой QR-код. Нужен код из окна NeoRingLink."); return; }
            if (isFinishing()) return;
            view.performHapticFeedback(HapticFeedbackConstants.LONG_PRESS);
            setResult(RESULT_OK, new Intent().putExtra("pair", s));
            finish();
        });
    }
}
