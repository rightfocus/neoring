// Цветовая гамма. Все цвета в коде записаны для гаммы «Неон», а здесь переводятся в выбранную.
// Голубые и розовые тона меняются, цвета со смыслом (зелёный «работает», красный «ошибка», жёлтый) остаются.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using GD = System.Drawing;

namespace NeoRing
{
    class Scheme
    {
        public string Id; public double A, B, Sat; // оттенки вместо голубого и розового, насыщенность
        public string Name { get; set; } public Brush One { get; set; } public Brush Two { get; set; } // свойства: для списка в настройках
        public Scheme(string id, string name, double a, double b, double sat) { Id = id; Name = name; A = a; B = b; Sat = sat; One = Paint(0x22, 0xE6, 0xFF); Two = Paint(0xFF, 0x3D, 0xA8); }
        Brush Paint(byte r, byte g, byte b) { var x = new SolidColorBrush(Hue.Turn(this, Color.FromRgb(r, g, b))); x.Freeze(); return x; }
        public override string ToString() { return Name; }
    }

    static class Hue
    {
        public static readonly Scheme[] All =
        {
            new Scheme("neon", "Неон", -1, -1, 1), new Scheme("ocean", "Океан", 212, 178, 1), new Scheme("emerald", "Изумруд", 150, 45, 1), new Scheme("gold", "Золото", 44, 18, 1),
            new Scheme("sunset", "Закат", 24, 345, 1), new Scheme("violet", "Фиалка", 268, 320, 1), new Scheme("rose", "Роза", 338, 280, .9), new Scheme("ice", "Лёд", 205, 205, .35)
        };
        // Читаем настройку сами: первые цвета нужны раньше, чем программа загрузит остальные настройки.
        public static readonly Scheme Now = Read();
        static Scheme Read()
        {
            try { foreach (string l in File.ReadAllLines(Config.FilePath, Encoding.UTF8)) if (l.StartsWith("colors=")) return Find(l.Substring(7).Trim()); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return All[0];
        }
        public static Scheme Find(string id) { return All.FirstOrDefault(s => s.Id == id) ?? All[0]; }

        public static Color Rgb(byte r, byte g, byte b) { return Turn(Now, Color.FromRgb(r, g, b)); }
        public static Color Argb(byte a, byte r, byte g, byte b) { return Turn(Now, Color.FromArgb(a, r, g, b)); }
        public static GD.Color Gd(byte r, byte g, byte b) { Color c = Rgb(r, g, b); return GD.Color.FromArgb(c.R, c.G, c.B); }
        // Цвета в разметке: #RRGGBB и #AARRGGBB.
        public static string Text(string s)
        {
            return Regex.Replace(s, "#([0-9A-Fa-f]{2})?([0-9A-Fa-f]{6})(?![0-9A-Fa-f])", m =>
            {
                int v = int.Parse(m.Groups[2].Value, NumberStyles.HexNumber); Color c = Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
                return "#" + m.Groups[1].Value + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            });
        }
        public static object Parse(string xaml) { return System.Windows.Markup.XamlReader.Parse(Text(xaml)); }

        static double Light(double r, double g, double b) { return .2126 * r * r + .7152 * g * g + .0722 * b * b; }
        public static Color Turn(Scheme s, Color c)
        {
            if (s.A < 0) return c;
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b)); if (d < .004) return c;
            double h = 60 * (max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d); if (h < 0) h += 360;
            double sat = d / max * s.Sat, to;
            if (h >= 170 && h <= 250) to = s.A + (h - 188) * .3; else if (h >= 290 && h <= 330) to = s.B + (h - 327) * .3; else return c;
            to = (to + 360) % 360; double was = Light(r, g, b); int i = (int)(to / 60); double f = to / 60 - i, p = max * (1 - sat), q = max * (1 - sat * f), t = max * (1 - sat * (1 - f));
            switch (i) { case 0: r = max; g = t; b = p; break; case 1: r = q; g = max; b = p; break; case 2: r = p; g = max; b = t; break; case 3: r = p; g = q; b = max; break; case 4: r = t; g = p; b = max; break; default: r = max; g = p; b = q; break; }
            // Тёмное должно остаться тёмным, а яркое ярким, иначе текст перестанет читаться.
            double now = Light(r, g, b);
            if (was < .2 && now > was) { double k = Math.Sqrt(was / now); r *= k; g *= k; b *= k; }
            else if (was >= .2) for (int n = 0; n < 20 && Light(r, g, b) < was * .62; n++) { r += (1 - r) * .06; g += (1 - g) * .06; b += (1 - b) * .06; }
            return Color.FromArgb(c.A, (byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
        }
    }
}
