// QR-код для подключения телефона: версии 3-6, уровень M, байтовый режим. Стандарт ISO 18004, читает его phone/.../Qr.java.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace NeoRingLink
{
    static class Qr
    {
        static readonly int[] Data = { 44, 64, 86, 108 }, Ecc = { 26, 18, 24, 16 }, Blocks = { 1, 2, 2, 4 };
        static int Mul(int a, int b) { int r = 0; for (int i = 7; i >= 0; i--) { r = r << 1 ^ (r >> 7) * 0x11D; if ((b >> i & 1) != 0) r ^= a; } return r; }
        static byte[] Rs(byte[] d, int n)
        {
            var g = new int[n]; g[n - 1] = 1; int root = 1;
            for (int i = 0; i < n; i++) { for (int j = 0; j < n; j++) { g[j] = Mul(g[j], root); if (j + 1 < n) g[j] ^= g[j + 1]; } root = Mul(root, 2); }
            var r = new int[n];
            foreach (byte b in d) { int f = b ^ r[0]; Array.Copy(r, 1, r, 0, n - 1); r[n - 1] = 0; for (int i = 0; i < n; i++) r[i] ^= Mul(g[i], f); }
            return r.Select(x => (byte)x).ToArray();
        }
        static bool Mask(int m, int x, int y)
        {
            switch (m)
            {
                case 0: return (x + y) % 2 == 0; case 1: return y % 2 == 0; case 2: return x % 3 == 0; case 3: return (x + y) % 3 == 0;
                case 4: return (x / 3 + y / 2) % 2 == 0; case 5: return x * y % 2 + x * y % 3 == 0; case 6: return (x * y % 2 + x * y % 3) % 2 == 0;
                default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
            }
        }
        // Матрица [x, y], true — тёмный квадратик. null: текст слишком длинный.
        public static bool[,] Make(string text)
        {
            byte[] s = Encoding.ASCII.GetBytes(text);
            int v = Array.FindIndex(Data, c => s.Length + 2 <= c); if (v < 0) return null;
            var bits = new List<bool>();
            Action<int, int> put = (val, len) => { for (int i = len - 1; i >= 0; i--) bits.Add((val >> i & 1) != 0); };
            put(4, 4); put(s.Length, 8); foreach (byte b in s) put(b, 8);
            put(0, 4); for (int pad = 0xEC; bits.Count < Data[v] * 8; pad ^= 0xEC ^ 0x11) put(pad, 8);
            var all = new byte[Data[v]]; for (int i = 0; i < bits.Count; i++) if (bits[i]) all[i >> 3] |= (byte)(128 >> (i & 7));
            int per = Data[v] / Blocks[v];
            var ds = Enumerable.Range(0, Blocks[v]).Select(i => all.Skip(i * per).Take(per).ToArray()).ToArray();
            var es = ds.Select(d => Rs(d, Ecc[v])).ToArray();
            var code = new List<byte>();
            for (int i = 0; i < per; i++) foreach (var d in ds) code.Add(d[i]);
            for (int i = 0; i < Ecc[v]; i++) foreach (var e in es) code.Add(e[i]);

            int n = 29 + v * 4; var m = new bool[n, n]; var fix = new bool[n, n];
            Action<int, int, bool> set = (x, y, on) => { if (x >= 0 && y >= 0 && x < n && y < n) { m[x, y] = on; fix[x, y] = true; } };
            for (int i = 0; i < n; i++) { set(6, i, i % 2 == 0); set(i, 6, i % 2 == 0); }
            foreach (var c in new[] { new[] { 3, 3 }, new[] { n - 4, 3 }, new[] { 3, n - 4 } })
                for (int dx = -4; dx <= 4; dx++) for (int dy = -4; dy <= 4; dy++) { int r = Math.Max(Math.Abs(dx), Math.Abs(dy)); set(c[0] + dx, c[1] + dy, r != 2 && r != 4); }
            for (int dx = -2; dx <= 2; dx++) for (int dy = -2; dy <= 2; dy++) set(n - 7 + dx, n - 7 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            Action<int> format = k =>
            {
                int d = k, r = d; for (int i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537;
                int f = (d << 10 | r) ^ 0x5412;
                Func<int, bool> b = i => (f >> i & 1) != 0;
                for (int i = 0; i < 6; i++) set(8, i, b(i));
                set(8, 7, b(6)); set(8, 8, b(7)); set(7, 8, b(8));
                for (int i = 9; i < 15; i++) set(14 - i, 8, b(i));
                for (int i = 0; i < 8; i++) set(n - 1 - i, 8, b(i));
                for (int i = 8; i < 15; i++) set(8, n - 15 + i, b(i));
                set(8, n - 8, true);
            };
            format(0);
            int at = 0;
            for (int right = n - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int q = 0; q < n; q++) for (int j = 0; j < 2; j++)
                    {
                        int x = right - j, y = (right + 1 & 2) == 0 ? n - 1 - q : q;
                        if (!fix[x, y]) { if (at < code.Count * 8) m[x, y] = (code[at >> 3] >> (7 - (at & 7)) & 1) != 0; at++; }
                    }
            }
            bool[,] best = null; int low = int.MaxValue;
            for (int k = 0; k < 8; k++)
            {
                format(k); var t = (bool[,])m.Clone();
                for (int x = 0; x < n; x++) for (int y = 0; y < n; y++) if (!fix[x, y] && Mask(k, x, y)) t[x, y] ^= true;
                int p = Penalty(t, n); if (p < low) { low = p; best = t; }
            }
            return best;
        }
        static int Penalty(bool[,] t, int n)
        {
            int p = 0, dark = 0;
            for (int a = 0; a < n; a++) for (int o = 0; o < 2; o++)
                {
                    int run = 0; bool last = false; int bits = 0;
                    for (int b = 0; b < n; b++)
                    {
                        bool c = o == 0 ? t[b, a] : t[a, b];
                        if (b > 0 && c == last) run++; else run = 1; last = c;
                        if (run == 5) p += 3; else if (run > 5) p++;
                        bits = (bits << 1 | (c ? 1 : 0)) & 0x7FF; if (b >= 10 && (bits == 0x5D0 || bits == 0x05D)) p += 40;
                    }
                }
            for (int x = 0; x < n; x++) for (int y = 0; y < n; y++)
                {
                    if (t[x, y]) dark++;
                    if (x > 0 && y > 0 && t[x, y] == t[x - 1, y] && t[x, y] == t[x, y - 1] && t[x, y] == t[x - 1, y - 1]) p += 3;
                }
            return p + Math.Abs(dark * 20 - n * n * 10) / (n * n) * 10;
        }
        public static ImageSource Picture(string text)
        {
            var m = Make(text); if (m == null) return null;
            int n = m.GetLength(0); var g = new GeometryGroup { FillRule = FillRule.Nonzero };
            for (int x = 0; x < n; x++) for (int y = 0; y < n; y++) if (m[x, y]) g.Children.Add(new RectangleGeometry(new Rect(x + 4, y + 4, 1.01, 1.01)));
            var d = new DrawingGroup();
            d.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, n + 8, n + 8))));
            d.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(9, 13, 24)), null, g));
            var i = new DrawingImage(d); i.Freeze(); return i;
        }
    }
}
