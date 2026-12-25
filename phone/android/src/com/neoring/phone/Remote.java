package com.neoring.phone;

import android.content.Context;
import android.os.Handler;
import android.os.Looper;
import java.io.IOException;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;

/** Держит связь с компьютером и сам восстанавливает её после обрыва. */
final class Remote {
    interface Listener { void state(boolean on, String text); void stats(int cpu, int ram, String window); }
    static final int LEFT = 0, RIGHT = 1, MIDDLE = 2;
    private final Context c;
    private final Listener l;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final LinkedBlockingQueue<byte[]> q = new LinkedBlockingQueue<>();
    private volatile boolean run = true, on;
    private volatile Proto.Channel ch;

    Remote(Context c, Listener l) { this.c = c.getApplicationContext(); this.l = l; new Thread(this::loop, "remote").start(); }
    void close() { run = false; Proto.Channel x = ch; new Thread(() -> { try { if (x != null) x.close(); } catch (IOException ignored) { } }).start(); }

    private void put(byte... m) { if (on) q.add(m); }
    private static byte[] two(int op, int a, int b) { return ByteBuffer.allocate(5).put((byte) op).putShort(clip(a)).putShort(clip(b)).array(); }
    private static short clip(int v) { return (short) Math.max(-32000, Math.min(32000, v)); }
    void move(int dx, int dy) { if (dx != 0 || dy != 0) put(two(1, dx, dy)); }
    void button(int b, boolean down) { put((byte) 2, (byte) b, (byte) (down ? 1 : 0)); }
    void click(int b) { button(b, true); button(b, false); }
    void wheel(int d) { if (d != 0) put(two(3, d, 0)); }
    void sideWheel(int d) { if (d != 0) put(two(4, d, 0)); }
    void stick(int vx, int vy) { put(two(7, vx, vy)); }
    /** Показать кольцо NeoRing. Если она закрыта, компьютер её запустит. */
    void neoRing() { put((byte) 9); }
    void key(int vk, boolean down) { put((byte) 5, (byte) vk, (byte) (down ? 1 : 0)); }
    void keys(int... vk) { for (int k : vk) key(k, true); for (int i = vk.length - 1; i >= 0; i--) key(vk[i], false); }
    void text(String s) {
        for (int i = 0; i < s.length(); i += 500) {
            byte[] t = s.substring(i, Math.min(s.length(), i + 500)).getBytes(StandardCharsets.UTF_8);
            put(ByteBuffer.allocate(t.length + 1).put((byte) 6).put(t).array());
        }
    }

    private void tell(boolean ok, String s) { on = ok; ui.post(() -> { if (run) l.state(ok, s); }); }
    private void loop() {
        while (run) {
            String why = "Связь прервалась, подключаюсь снова";
            tell(false, "Ищу компьютер…");
            try (Proto.Channel x = Outbox.control(c)) {
                ch = x;
                q.clear();
                tell(true, "На связи");
                Thread reader = new Thread(() -> read(x));
                reader.start();
                byte[] next = null;
                while (run && reader.isAlive()) {
                    byte[] m = next != null ? next : q.poll(1, TimeUnit.SECONDS);
                    next = null;
                    if (m == null) m = new byte[]{8}; // «я на связи»
                    // Накопившиеся движения складываем, чтобы курсор не отставал от пальца.
                    if (m[0] == 1) while ((next = q.poll()) != null && next[0] == 1) {
                        ByteBuffer a = ByteBuffer.wrap(m), b = ByteBuffer.wrap(next);
                        m = two(1, a.getShort(1) + b.getShort(1), a.getShort(3) + b.getShort(3));
                    }
                    x.write(m);
                }
            } catch (Proto.BadCode e) { why = "Код не подошёл, проверьте его в «Связи»";
            } catch (IOException e) { if (!on && e.getMessage() != null && e.getMessage().startsWith("Компьютер")) why = e.getMessage();
            } catch (GeneralSecurityException e) { why = "Ошибка шифрования"; 
            } catch (InterruptedException e) { return; }
            tell(false, why);
            try { Thread.sleep(1500); } catch (InterruptedException e) { return; }
        }
    }
    private void read(Proto.Channel x) {
        try {
            while (run) {
                byte[] d = x.read();
                if (d[0] == 1 && d.length >= 3) {
                    String t = new String(d, 3, d.length - 3, StandardCharsets.UTF_8);
                    ui.post(() -> { if (run) l.stats(d[1], d[2], t); });
                }
            }
        } catch (IOException e) { try { x.close(); } catch (IOException ignored) { } }
    }
}
