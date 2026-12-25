package com.neoring.phone;

import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;

/** Читает QR-код NeoRingLink с кадра камеры: версии 3-6, уровень M. Телефон можно держать как угодно, под углом тоже. */
final class Qr {
    private static final int[] DATA = {44, 64, 86, 108}, ECC = {26, 18, 24, 16}, BLOCKS = {1, 2, 2, 4};
    private static final int[] EXP = new int[512], LOG = new int[256];
    static { for (int i = 0, x = 1; i < 255; i++) { EXP[i] = EXP[i + 255] = x; LOG[x] = i; x <<= 1; if (x > 255) x ^= 0x11D; } }
    private static int mul(int a, int b) { return a == 0 || b == 0 ? 0 : EXP[LOG[a] + LOG[b]]; }
    private static int inv(int a) { return EXP[255 - LOG[a]]; }

    private final int w, h;
    private final boolean[] dark;

    /** gray: яркость, строка занимает stride байт. Возвращает текст или null. */
    static String read(byte[] gray, int stride, int w, int h) {
        String s = new Qr(gray, stride, w, h).decode();
        return s != null ? s : new Qr(smooth(gray, stride, w, h), w, w, h).decode();
    }
    /** В темноте кадр зернистый: усредняем соседние точки. */
    private static byte[] smooth(byte[] g, int stride, int w, int h) {
        byte[] o = new byte[w * h];
        for (int y = 1; y < h - 1; y++) {
            int i = y * stride, a = 0, b = 0;
            for (int x = 0; x < w; x++) {
                int c = (g[i - stride + x] & 255) + (g[i + x] & 255) + (g[i + stride + x] & 255);
                if (x > 1) o[y * w + x - 1] = (byte) ((a + b + c) / 9);
                a = b; b = c;
            }
        }
        return o;
    }

    // Порог свой для каждого места кадра: блики и неровный свет не мешают.
    private Qr(byte[] g, int stride, int w, int h) {
        this.w = w; this.h = h;
        dark = new boolean[w * h];
        int[] sum = new int[(w + 1) * (h + 1)];
        for (int y = 0; y < h; y++) for (int x = 0, row = 0; x < w; x++) { row += g[y * stride + x] & 255; sum[(y + 1) * (w + 1) + x + 1] = sum[y * (w + 1) + x + 1] + row; }
        int r = Math.max(8, Math.min(w, h) / 12);
        for (int y = 0; y < h; y++) {
            int a = Math.max(0, y - r), b = Math.min(h, y + r + 1);
            for (int x = 0; x < w; x++) {
                int c = Math.max(0, x - r), d = Math.min(w, x + r + 1), n = (b - a) * (d - c);
                int s = sum[b * (w + 1) + d] - sum[a * (w + 1) + d] - sum[b * (w + 1) + c] + sum[a * (w + 1) + c];
                dark[y * w + x] = (g[y * stride + x] & 255) * n * 100L < s * 92L;
            }
        }
    }
    private boolean at(double x, double y) { int a = (int) Math.floor(x), b = (int) Math.floor(y); return a >= 0 && b >= 0 && a < w && b < h && dark[b * w + a]; }

    private static final class P { double x, y, m; int n = 1; P(double x, double y, double m) { this.x = x; this.y = y; this.m = m; } }
    private static double dist(P a, P b) { return Math.hypot(a.x - b.x, a.y - b.y); }

    private static double ratio(int[] r) {
        int t = r[0] + r[1] + r[2] + r[3] + r[4];
        if (t < 9) return 0;
        double m = t / 7.0, e = m * .6;
        return Math.abs(r[0] - m) < e && Math.abs(r[1] - m) < e && Math.abs(r[2] - 3 * m) < 3 * e && Math.abs(r[3] - m) < e && Math.abs(r[4] - m) < e ? m : 0;
    }
    /** Проверяет узор 1:1:3:1:1 вдоль направления. Возвращает {сдвиг центра, размер квадратика} или null. */
    private double[] cross(double x, double y, int dx, int dy, double m) {
        int[] r = new int[5];
        int max = (int) (m * 6) + 4, i = 0, j = 1;
        while (i < max && at(x - dx * i, y - dy * i)) { r[2]++; i++; }
        while (r[1] < max && inside(x - dx * i, y - dy * i) && !at(x - dx * i, y - dy * i)) { r[1]++; i++; }
        while (r[0] < max && at(x - dx * i, y - dy * i)) { r[0]++; i++; }
        int left = r[2];
        while (j < max && at(x + dx * j, y + dy * j)) { r[2]++; j++; }
        int right = r[2] - left;
        while (r[3] < max && inside(x + dx * j, y + dy * j) && !at(x + dx * j, y + dy * j)) { r[3]++; j++; }
        while (r[4] < max && at(x + dx * j, y + dy * j)) { r[4]++; j++; }
        double k = ratio(r);
        return k == 0 ? null : new double[]{(right - left + 1) / 2.0, k};
    }
    private boolean inside(double x, double y) { return x >= 0 && y >= 0 && x < w && y < h; }

    private List<P> finders() {
        List<P> l = new ArrayList<>();
        for (int y = 1; y < h; y += 2) {
            int[] r = new int[5];
            int start = 0;
            boolean on = false;
            int len = 0;
            for (int x = 0; x <= w; x++) {
                boolean d = x < w && dark[y * w + x];
                if (x < w && d == on) { len++; continue; }
                System.arraycopy(r, 1, r, 0, 4); r[4] = len;
                if (on) {
                    double m = ratio(r);
                    if (m > 0) found(l, x - r[4] - r[3] - r[2] / 2.0, y + .5, m);
                }
                on = d; len = 1;
            }
        }
        l.removeIf(p -> p.n < 2);
        l.sort((a, b) -> b.n - a.n);
        return l.size() > 10 ? l.subList(0, 10) : l;
    }
    private void found(List<P> l, double x, double y, double m) {
        double[] v = cross(x, y, 0, 1, m);
        if (v == null) return;
        y = Math.floor(y) + .5 + v[0] - .5;
        double[] u = cross(x, y, 1, 0, m);
        if (u == null || Math.max(u[1], v[1]) > 2.2 * Math.min(u[1], v[1])) return;
        x = Math.floor(x) + .5 + u[0] - .5;
        m = (u[1] + v[1]) / 2;
        for (P p : l) if (Math.hypot(p.x - x, p.y - y) < 2.5 * p.m) { p.x = (p.x * p.n + x) / (p.n + 1); p.y = (p.y * p.n + y) / (p.n + 1); p.m = (p.m * p.n + m) / (p.n + 1); p.n++; return; }
        l.add(new P(x, y, m));
    }

    private String decode() {
        List<P> f = finders();
        List<P[]> tri = new ArrayList<>();
        List<double[]> score = new ArrayList<>();
        for (int i = 0; i < f.size(); i++) for (int j = i + 1; j < f.size(); j++) for (int k = j + 1; k < f.size(); k++) {
            P a = f.get(i), b = f.get(j), c = f.get(k);
            double ab = dist(a, b), bc = dist(b, c), ac = dist(a, c);
            // b — угол напротив самой длинной стороны
            if (ab >= bc && ab >= ac) { P t = b; b = c; c = t; } else if (bc >= ab && bc >= ac) { P t = b; b = a; a = t; }
            if ((a.x - b.x) * (c.y - b.y) - (a.y - b.y) * (c.x - b.x) < 0) { P t = a; a = c; c = t; }
            double s1 = dist(a, b), s2 = dist(b, c), d = dist(a, c), m = (a.m + b.m + c.m) / 3;
            double bad = Math.abs(s1 - s2) / Math.max(s1, s2) + Math.abs(d / Math.hypot(s1, s2) - 1) * 2 + (Math.max(a.m, Math.max(b.m, c.m)) / Math.min(a.m, Math.min(b.m, c.m)) - 1) * .5;
            if (bad > 1.6 || s1 < 12 * m || s2 < 12 * m) continue;
            tri.add(new P[]{b, a, c}); score.add(new double[]{bad, tri.size() - 1});
        }
        score.sort((p, q) -> Double.compare(p[0], q[0]));
        for (int i = 0; i < Math.min(6, score.size()); i++) {
            P[] t = tri.get((int) score.get(i)[1]);
            double est = (dist(t[0], t[1]) + dist(t[0], t[2])) / 2 / ((t[0].m + t[1].m + t[2].m) / 3) + 7;
            Integer[] v = {0, 1, 2, 3};
            Arrays.sort(v, (p, q) -> Double.compare(Math.abs(29 + 4 * p - est), Math.abs(29 + 4 * q - est)));
            for (int q = 0; q < 3; q++) { String s = grid(t[0], t[1], t[2], v[q]); if (s != null) return s; }
        }
        return null;
    }
    /** o — левый верхний узор, a — правый верхний, c — левый нижний. */
    private String grid(P o, P a, P c, int v) {
        int n = 29 + 4 * v;
        double k = n - 7, ux = (a.x - o.x) / k, uy = (a.y - o.y) / k, vx = (c.x - o.x) / k, vy = (c.y - o.y) / k;
        double ex = o.x + (ux + vx) * (n - 10), ey = o.y + (uy + vy) * (n - 10);
        // Малый узор в четвёртом углу показывает наклон телефона.
        List<double[]> hits = new ArrayList<>();
        for (double i = -7; i <= 7; i += .5) for (double j = -7; j <= 7; j += .5) {
            double x = ex + ux * i + vx * j, y = ey + uy * i + vy * j;
            int ok = 0;
            for (int p = -2; p <= 2; p++) for (int q = -2; q <= 2; q++) if (at(x + ux * p + vx * q, y + uy * p + vy * q) == (Math.max(Math.abs(p), Math.abs(q)) != 1)) ok++;
            if (ok >= 22) hits.add(new double[]{ok - Math.hypot(i, j) * .15, x, y});
        }
        hits.sort((p, q) -> Double.compare(q[0], p[0]));
        List<double[]> tries = new ArrayList<>();
        if (!hits.isEmpty()) {
            double[] b = hits.get(0); double sx = 0, sy = 0; int cnt = 0;
            for (double[] z : hits) if (Math.hypot(z[1] - b[1], z[2] - b[2]) < 1.2 * o.m) { sx += z[1]; sy += z[2]; cnt++; }
            tries.add(new double[]{sx / cnt, sy / cnt});
            for (int i = 1; i < Math.min(4, hits.size()); i++) tries.add(new double[]{hits.get(i)[1], hits.get(i)[2]});
        }
        tries.add(new double[]{ex, ey});
        for (double[] t : tries) {
            double[] m = warp(new double[]{3.5, n - 3.5, 3.5, n - 6.5}, new double[]{3.5, 3.5, n - 3.5, n - 6.5}, new double[]{o.x, a.x, c.x, t[0]}, new double[]{o.y, a.y, c.y, t[1]});
            if (m == null) continue;
            boolean[][] g = new boolean[n][n];
            for (int x = 0; x < n; x++) for (int y = 0; y < n; y++) {
                int d = 0;
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) {
                    double px = x + .5 + i * .22, py = y + .5 + j * .22, z = m[6] * px + m[7] * py + 1;
                    if (at((m[0] * px + m[1] * py + m[2]) / z, (m[3] * px + m[4] * py + m[5]) / z)) d++;
                }
                g[x][y] = d >= 5;
            }
            String s = bits(g, n, v);
            if (s != null) return s;
        }
        return null;
    }
    /** Перспектива по четырём точкам. */
    private static double[] warp(double[] x, double[] y, double[] u, double[] v) {
        double[][] a = new double[8][9];
        for (int i = 0; i < 4; i++) {
            a[i] = new double[]{x[i], y[i], 1, 0, 0, 0, -u[i] * x[i], -u[i] * y[i], u[i]};
            a[i + 4] = new double[]{0, 0, 0, x[i], y[i], 1, -v[i] * x[i], -v[i] * y[i], v[i]};
        }
        for (int c = 0; c < 8; c++) {
            int p = c;
            for (int r = c + 1; r < 8; r++) if (Math.abs(a[r][c]) > Math.abs(a[p][c])) p = r;
            if (Math.abs(a[p][c]) < 1e-9) return null;
            double[] t = a[p]; a[p] = a[c]; a[c] = t;
            for (int r = 0; r < 8; r++) if (r != c) { double f = a[r][c] / a[c][c]; for (int k = c; k < 9; k++) a[r][k] -= f * a[c][k]; }
        }
        double[] m = new double[8];
        for (int i = 0; i < 8; i++) m[i] = a[i][8] / a[i][i];
        return m;
    }

    private static boolean mask(int m, int x, int y) {
        switch (m) {
            case 0: return (x + y) % 2 == 0; case 1: return y % 2 == 0; case 2: return x % 3 == 0; case 3: return (x + y) % 3 == 0;
            case 4: return (x / 3 + y / 2) % 2 == 0; case 5: return x * y % 2 + x * y % 3 == 0; case 6: return (x * y % 2 + x * y % 3) % 2 == 0;
            default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
        }
    }
    private static String bits(boolean[][] g, int n, int v) {
        int f1 = 0, f2 = 0;
        for (int i = 0; i < 15; i++) {
            if (i < 6 ? g[8][i] : i == 6 ? g[8][7] : i == 7 ? g[8][8] : i == 8 ? g[7][8] : g[14 - i][8]) f1 |= 1 << i;
            if (i < 8 ? g[n - 1 - i][8] : g[8][n - 15 + i]) f2 |= 1 << i;
        }
        int best = 4, m = -1;
        for (int k = 0; k < 8; k++) {
            int r = k;
            for (int i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537;
            int f = (k << 10 | r) ^ 0x5412, d = Math.min(Integer.bitCount(f ^ f1), Integer.bitCount(f ^ f2));
            if (d < best) { best = d; m = k; }
        }
        if (m < 0) return null;
        int blocks = BLOCKS[v], per = DATA[v] / blocks, ecc = ECC[v], total = DATA[v] + ecc * blocks, at = 0;
        int[] code = new int[total];
        for (int right = n - 1; right >= 1; right -= 2) {
            if (right == 6) right = 5;
            for (int q = 0; q < n; q++) for (int j = 0; j < 2; j++) {
                int x = right - j, y = (right + 1 & 2) == 0 ? n - 1 - q : q;
                if (x == 6 || y == 6 || x < 9 && y < 9 || x < 9 && y >= n - 8 || x >= n - 8 && y < 9 || Math.abs(x - n + 7) <= 2 && Math.abs(y - n + 7) <= 2) continue;
                if (at < total * 8 && g[x][y] != mask(m, x, y)) code[at >> 3] |= 128 >> (at & 7);
                at++;
            }
        }
        byte[] data = new byte[DATA[v]];
        for (int b = 0; b < blocks; b++) {
            int[] c = new int[per + ecc];
            for (int i = 0; i < per; i++) c[i] = code[i * blocks + b];
            for (int i = 0; i < ecc; i++) c[per + i] = code[DATA[v] + i * blocks + b];
            if (!repair(c, ecc)) return null;
            for (int i = 0; i < per; i++) data[b * per + i] = (byte) c[i];
        }
        if ((data[0] & 0xF0) != 0x40) return null; // только байтовый режим
        int len = (data[0] & 15) << 4 | (data[1] & 255) >> 4;
        if (len + 2 > data.length) return null;
        byte[] s = new byte[len];
        for (int i = 0; i < len; i++) s[i] = (byte) ((data[i + 1] & 15) << 4 | (data[i + 2] & 255) >> 4);
        return new String(s, StandardCharsets.US_ASCII);
    }
    /** Код Рида-Соломона: исправляет до ecc/2 испорченных байт. */
    private static boolean repair(int[] c, int ecc) {
        int n = c.length;
        int[] s = new int[ecc];
        boolean clean = true;
        for (int i = 0; i < ecc; i++) { int v = 0; for (int x : c) v = mul(v, EXP[i]) ^ x; s[i] = v; if (v != 0) clean = false; }
        if (clean) return true;
        int[] a = new int[ecc + 1], b = new int[ecc + 1];
        a[0] = b[0] = 1;
        int l = 0, m = 1, bb = 1;
        for (int i = 0; i < ecc; i++) {
            int d = s[i];
            for (int j = 1; j <= l; j++) d ^= mul(a[j], s[i - j]);
            if (d == 0) { m++; continue; }
            int[] t = a.clone();
            int k = mul(d, inv(bb));
            for (int j = 0; j + m <= ecc; j++) a[j + m] ^= mul(k, b[j]);
            if (2 * l <= i) { l = i + 1 - l; b = t; bb = d; m = 1; } else m++;
        }
        if (l * 2 > ecc) return false;
        int[] o = new int[ecc];
        for (int i = 0; i < ecc; i++) for (int j = 0; j <= l && j <= i; j++) o[i] ^= mul(a[j], s[i - j]);
        int found = 0;
        for (int p = 0; p < n; p++) {
            int xi = EXP[(255 - p) % 255], v = 0, dv = 0, ov = 0;
            for (int j = l; j >= 0; j--) v = mul(v, xi) ^ a[j];
            if (v != 0) continue;
            for (int j = 1, pw = 1; j <= l; j += 2, pw = mul(pw, mul(xi, xi))) dv ^= mul(a[j], pw);
            for (int j = l - 1; j >= 0; j--) ov = mul(ov, xi) ^ o[j];
            if (dv == 0) return false;
            c[n - 1 - p] ^= mul(EXP[p % 255], mul(ov, inv(dv)));
            found++;
        }
        if (found != l) return false;
        for (int i = 0; i < ecc; i++) { int v = 0; for (int x : c) v = mul(v, EXP[i]) ^ x; if (v != 0) return false; }
        return true;
    }
}
