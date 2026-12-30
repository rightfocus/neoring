// Наклон картинки с камеры телефона: четверти оборота кнопкой и точный угол ползунком.
// При небольшом наклоне картинка чуть увеличивается, чтобы по углам не было чёрного, как в редакторах фото.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NeoRing
{
    class Lean : StackPanel
    {
        public const double Most = 45;
        static readonly Dictionary<string, double[]> kept = new Dictionary<string, double[]>(); static bool fresh;
        // Для файла настроек: камера, четверти, угол.
        public static string Text
        {
            get { return string.Join(";", kept.Where(k => k.Value[0] != 0 || k.Value[1] != 0).OrderBy(k => k.Key).Select(k => k.Key + ":" + k.Value[0].ToString(CultureInfo.InvariantCulture) + ":" + k.Value[1].ToString(CultureInfo.InvariantCulture))); }
            set
            {
                kept.Clear(); foreach (string s in (value ?? "").Split(';')) { string[] p = s.Split(':'); int q; double t; if (p.Length == 3 && p[0].Length == 1 && int.TryParse(p[1], out q) && q >= 0 && q < 4 && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out t) && Math.Abs(t) <= Most) kept[p[0]] = new[] { q, t }; }
            }
        }
        string side; bool filling; public Action Changed;
        readonly Button turn = new Button { Content = "Повернуть", Height = 32, Padding = new Thickness(12, 0, 12, 0), Focusable = false, ToolTip = "Повернуть картинку на четверть оборота" }, zero = new Button { Content = "0°", Height = 32, MinWidth = 62, Padding = new Thickness(8, 0, 8, 0), Focusable = false, ToolTip = "Вернуть как было" };
        readonly Slider bar = new Slider { Minimum = -Most, Maximum = Most, SmallChange = .5, LargeChange = 5, Width = 180, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 10, 0), ToolTip = "Наклонить картинку. Колёсико мыши наклоняет точнее" };
        public int Quad { get { return (int)Of(side)[0]; } }
        public double Tilt { get { return Of(side)[1]; } }
        static double[] Of(string s) { double[] v; return kept.TryGetValue(s, out v) ? v : new double[] { 0, 0 }; }
        public Lean(string side)
        {
            Orientation = Orientation.Horizontal; Children.Add(turn); Children.Add(bar); Children.Add(zero); AutomationProperties.SetName(bar, "Наклон картинки"); Use(side);
            turn.Click += delegate { Set((Quad + 1) % 4, Tilt); }; zero.Click += delegate { Set(0, 0); };
            bar.ValueChanged += delegate { if (!filling) Set(Quad, Math.Abs(bar.Value) < .75 ? 0 : Math.Round(bar.Value * 2) / 2); };
        }
        public void Use(string s) { side = s; Show1(); }
        public void Set(int quad, double tilt) { kept[side] = new[] { quad, Math.Max(-Most, Math.Min(Most, tilt)) }; fresh = true; Show1(); if (Changed != null) Changed(); }
        void Show1() { filling = true; bar.Value = Tilt; filling = false; double a = Quad * 90 + Tilt; if (a > 180) a -= 360; zero.Content = a.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")) + "°"; }
        public static void Keep() { if (!fresh) return; fresh = false; try { Config.Save(); } catch (Exception) { } }

        // Насколько увеличить кадр w на h, чтобы наклонённый он закрыл свой прямоугольник целиком.
        public static double Fill(double w, double h, double tilt) { double t = Math.Abs(tilt) * Math.PI / 180; return Math.Cos(t) + Math.Sin(t) * Math.Max(w / h, h / w); }
        public static Drawing Bent(BitmapSource s, int quad, double tilt, bool mirror)
        {
            double w = s.PixelWidth, h = s.PixelHeight, W = quad % 2 == 1 ? h : w, H = quad % 2 == 1 ? w : h, z = Fill(w, h, tilt); var m = Matrix.Identity; m.Translate(-w / 2, -h / 2); m.Scale(mirror ? -z : z, z); m.Rotate(quad * 90 + tilt); m.Translate(W / 2, H / 2);
            var inner = new DrawingGroup { Transform = new MatrixTransform(m) }; inner.Children.Add(new ImageDrawing(s, new Rect(0, 0, w, h))); var all = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, W, H)) }; all.Children.Add(inner); all.Freeze(); return all;
        }
        public static BitmapSource Baked(BitmapSource s, int quad, double tilt, bool mirror)
        {
            bool side = quad % 2 == 1; var v = new DrawingVisual(); using (DrawingContext d = v.RenderOpen()) d.DrawDrawing(Bent(s, quad, tilt, mirror)); var r = new RenderTargetBitmap(side ? s.PixelHeight : s.PixelWidth, side ? s.PixelWidth : s.PixelHeight, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
        }
    }
}
