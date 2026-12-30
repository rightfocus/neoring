// Цветовая гамма. Все цвета в коде записаны для гаммы «Неон», а здесь переводятся в выбранную.
// Голубые и розовые тона меняются, цвета со смыслом (зелёный «работает», красный «ошибка», жёлтый) остаются.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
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
        // Какой цвет «Неона» стоит за каждым выданным цветом: так уже нарисованное можно перекрасить в другую гамму.
        static readonly Dictionary<int, int> back = new Dictionary<int, int>();
        // Разметка, из которой сделаны стили, шаблоны и словари: при смене гаммы их собирают заново.
        static readonly ConditionalWeakTable<object, string> made = new ConditionalWeakTable<object, string>();
        // Читаем настройку сами: первые цвета нужны раньше, чем программа загрузит остальные настройки.
        static Scheme now = Read();
        public static Scheme Now { get { return now; } }
        static Scheme Read()
        {
            try { foreach (string l in File.ReadAllLines(Config.FilePath, Encoding.UTF8)) if (l.StartsWith("colors=")) return Find(l.Substring(7).Trim()); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return All[0];
        }
        public static Scheme Find(string id) { return All.FirstOrDefault(s => s.Id == id) ?? All[0]; }

        public static Color Rgb(byte r, byte g, byte b) { return Keep(Color.FromRgb(r, g, b)); }
        public static Color Argb(byte a, byte r, byte g, byte b) { return Keep(Color.FromArgb(a, r, g, b)); }
        static int Key(Color c) { return c.R << 16 | c.G << 8 | c.B; } // прозрачность не важна: гамма её не меняет
        static Color Keep(Color neon)
        {
            Color c = Turn(now, neon); int k = Key(c);
            lock (back) if (!back.ContainsKey(k)) back[k] = Key(neon);
            return c;
        }
        // Тот же цвет в нынешней гамме, если он из прежней; чужие цвета не меняются.
        static Color Again(Color c)
        {
            int n; lock (back) if (!back.TryGetValue(Key(c), out n)) return c;
            return Keep(Color.FromArgb(c.A, (byte)(n >> 16), (byte)(n >> 8), (byte)n));
        }
        static Brush Again(Brush b)
        {
            var s = b as SolidColorBrush;
            if (s != null) { Color c = Again(s.Color); if (c == s.Color) return b; var x = s.Clone(); x.Color = c; return x; }
            var g = b as GradientBrush;
            if (g != null)
            {
                var x = g.Clone(); bool any = false;
                foreach (GradientStop st in x.GradientStops) { Color c = Again(st.Color); if (c != st.Color) { st.Color = c; any = true; } }
                return any ? x : b;
            }
            return b;
        }

        // Новая гамма сразу видна везде: окна перекрашиваются на месте, написанное в них и начатая работа остаются.
        public static void Use(Scheme s)
        {
            if (s == now) return; now = s;
            if (Application.Current == null) return;
            var seen = new HashSet<DependencyObject>();
            foreach (Window w in Application.Current.Windows.Cast<Window>().ToList()) Repaint(w, seen);
        }
        static object Remake(object o) { string x; return o != null && made.TryGetValue(o, out x) ? Parse(x) : o; }
        static void Repaint(DependencyObject o, HashSet<DependencyObject> seen)
        {
            if (o == null || !seen.Add(o)) return;
            if (o is Window) Repaint(((Window)o).Resources); // у остальных словарь создался бы пустым на каждом элементе
            var change = new List<KeyValuePair<DependencyProperty, object>>(); var deeper = new List<DependencyObject>();
            var e = o.GetLocalValueEnumerator();
            while (e.MoveNext())
            {
                LocalValueEntry v = e.Current; if (v.Property.ReadOnly) continue;
                object to = v.Value;
                if (to is Brush) to = Again((Brush)to);
                else if (to is Style && NeoWindow.Plated((Style)to)) to = NeoWindow.PlateStyle();
                else if (to is FrameworkTemplate || to is Style || to is ResourceDictionary) to = Remake(to);
                else if (to is FrameworkElement || to is FrameworkContentElement) deeper.Add((DependencyObject)to); // подсказка, меню
                if (!ReferenceEquals(to, v.Value)) change.Add(new KeyValuePair<DependencyProperty, object>(v.Property, to));
            }
            foreach (var c in change) try { o.SetValue(c.Key, c.Value); } catch (Exception) { } // не перекрасилось одно место: остальное всё равно перекрашиваем
            foreach (DependencyObject d in deeper) Repaint(d, seen);
            if (o is Visual || o is System.Windows.Media.Media3D.Visual3D) for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Repaint(VisualTreeHelper.GetChild(o, i), seen);
            foreach (object c in LogicalTreeHelper.GetChildren(o)) if (c is DependencyObject) Repaint((DependencyObject)c, seen);
            var u = o as UIElement; if (u != null) u.InvalidateVisual(); // то, что рисуется само, берёт новые цвета
        }
        static void Repaint(ResourceDictionary r)
        {
            for (int i = 0; i < r.MergedDictionaries.Count; i++) { object n = Remake(r.MergedDictionaries[i]); if (n != r.MergedDictionaries[i]) r.MergedDictionaries[i] = (ResourceDictionary)n; else Repaint(r.MergedDictionaries[i]); }
            foreach (object k in r.Keys.Cast<object>().ToList()) { object v = r[k], n = v is Brush ? Again((Brush)v) : Remake(v); if (!ReferenceEquals(n, v)) r[k] = n; }
        }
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
        public static object Parse(string xaml) { object o = System.Windows.Markup.XamlReader.Parse(Text(xaml)); made.Add(o, xaml); return o; }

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
