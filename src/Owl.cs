// Совёнок: летает по экрану, садится на окна и живёт своей жизнью. Звуков не издаёт, мышь и клавиатуру не занимает, в полноэкранных играх и фильмах прячется.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace NeoRing
{
    // Сам рисунок. Все движения заданы числами ниже, поэтому любую позу можно нарисовать отдельно.
    class OwlBody : FrameworkElement
    {
        public const double Side = 200, FootX = 100, FootY = 172; // точка, которой совёнок стоит
        public double Wing, Fly, Lean, Turn, Tilt, Lid, Hop, Grow = 1, Squash, Wave, Back; // Wing: взмах -1…1; Fly: крылья раскрыты 0…1; Turn: голова вбок; Lid: веки 0…1; Back: оборот вокруг себя 0…1
        public Vector Eye; public bool Glad, Wow, Music; public string Say; public double SayFor = 2.4, SayAge, Time; public readonly List<Bit> Bits = new List<Bit>();
        public class Bit { public string Kind; public double X, Y, Vx, Vy, Age, Life; } // сердечки, ноты и «z»
        static SolidColorBrush B(byte r, byte g, byte b) { var q = new SolidColorBrush(Hue.Rgb(r, g, b)); q.Freeze(); return q; }
        static SolidColorBrush A(byte a, byte r, byte g, byte b) { var q = new SolidColorBrush(Hue.Argb(a, r, g, b)); q.Freeze(); return q; }
        static Pen P(Brush b, double w) { var q = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; q.Freeze(); return q; }
        static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }
        // Плюшевый совёнок: цельный, как яичко, весь в белых пёрышках с малиновым краем, личико сердечком. Цвета свои, от гаммы программы не зависят.
        static readonly Geometry egg = G("M 0,-88 C 24,-88 40,-64 42.5,-38 C 45,-11 32,0 0,0 C -32,0 -45,-11 -42.5,-38 C -40,-64 -24,-88 0,-88 Z"), mask = G("M 0,-73.5 C 4,-78.5 17,-79.5 24.5,-73 C 33,-65.5 31,-53 21,-47.6 C 10,-42.6 -10,-42.6 -21,-47.6 C -31,-53 -33,-65.5 -24.5,-73 C -17,-79.5 -4,-78.5 0,-73.5 Z"),
            wing = G("M 0,-9 C 9,-18 25,-18 33,-9 C 39,-3 37,4 30,5 C 30,11 22,14 17,10 C 13,15 4,14 0,9 Z"), shut = G("M -2,-13 C 9,-14 15,2 10,15 C 7,22 -1,21 -4,14 C -7,5 -8,-6 -2,-13 Z"), hat = G("M -31,0 C -31,-19 -17,-30 0,-30 C 17,-30 31,-19 31,0 Z"), crown = G("M -25,1 C -26,-18 -18,-27 0,-27 C 18,-27 26,-18 25,1 C 12,5 -12,5 -25,1 Z"),
            heart = G("M 0,3 C -7,-2 -5,-8 -1.6,-7 C -.6,-6.7 0,-5.6 0,-5 C 0,-5.6 .6,-6.7 1.6,-7 C 5,-8 7,-2 0,3 Z"), beak = G("M -5.2,-53.6 C -5.6,-59.4 5.6,-59.4 5.2,-53.6 C 4.8,-50 1.8,-47.4 0,-44.8 C -1.8,-47.4 -4.8,-50 -5.2,-53.6 Z"), feather = G("M -5.6,-5 C -6,1 -3,5 0,5 C 3,5 6,1 5.6,-5 Z");
        static SolidColorBrush S(byte r, byte g, byte b, byte a = 255) { var q = new SolidColorBrush(Color.FromArgb(a, r, g, b)); q.Freeze(); return q; }
        static readonly Brush cream = S(0xDD, 0xCB, 0xD6), berry = S(0xC9, 0x24, 0x68), wine = S(0x9C, 0x12, 0x4A), fur = S(0xD8, 0x8F, 0xB3), foot = S(0xD0, 0x9C, 0xB2), pale = S(0xFD, 0xDC, 0xEA), knit = S(0xF7, 0xA6, 0xC8), knitLow = S(0xE8, 0x82, 0xB0), white = S(0xFF, 0xFF, 0xFF), eyes = S(0x17, 0x15, 0x1A), spark = S(0xFF, 0x9F, 0xCC), neon = S(0xC8, 0x34, 0x80), glow = S(0xFF, 0x3D, 0xA8, 30), straw = S(0xF0, 0xD9, 0xA8);
        static readonly Pen edge = P(S(0xD9, 0x6A, 0x9F), 1.3), rim = P(S(0xD0, 0x5C, 0x98), 1.4), core = P(S(0xFF, 0xD6, 0xEC, 90), .6), plume = P(S(0xB4, 0x46, 0x7E), 1.4), rib = P(knitLow, 1.5), strawEdge = P(S(0xB8, 0x92, 0x56), 1.2), weave = P(S(0xD6, 0xB6, 0x7C), 1.1);
        public int Hat = Worn(); // 0 без шапки, 1 вязаная, 2 соломенная
        public static int Worn() { return Saver.Set.OwlHat > 2 ? 0 : Math.Max(0, Saver.Set.OwlHat); }
        // Подробные части рисуются один раз и дальше кладутся готовой картинкой: иначе каждый взмах заново считал бы все пёрышки.
        static readonly Dictionary<string, ImageSource> baked = new Dictionary<string, ImageSource>();
        static void Part(DrawingContext d, string key, Rect box, Action<DrawingContext> draw)
        {
            ImageSource p; if (!baked.TryGetValue(key, out p)) { var v = new DrawingVisual(); using (var c = v.RenderOpen()) { c.PushTransform(new ScaleTransform(2.5, 2.5)); c.PushTransform(new TranslateTransform(-box.X, -box.Y)); draw(c); } var r = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(box.Width * 2.5), (int)(box.Height * 2.5), 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); baked[key] = p = r; }
            d.DrawImage(p, box);
        }
        // Неоновый свет: много тонких слоёв, к краю всё слабее. Розовый вокруг и голубой отсвет подальше, как у кольца.
        static void Neon(DrawingContext d, Geometry g, double wide)
        {
            for (int i = 12; i >= 1; i--) d.DrawGeometry(null, P(S(0x22, 0xE6, 0xFF, (byte)(4 + (12 - i) / 3)), wide * i / 12 * 2), g);
            for (int i = 9; i >= 1; i--) d.DrawGeometry(null, P(S(0xFF, 0x3D, 0xA8, (byte)(9 + (9 - i) * 3)), wide * .62 * i / 9 * 2), g);
        }
        static void Aura(DrawingContext d) { Neon(d, egg, 19); }
        // Пёрышки ложатся снизу вверх, каждое чуть по-своему, как на настоящей плюшевой игрушке.
        // Полоса пёрышек повторяется через Round1: сдвигая её, поворачиваем совёнка вокруг себя.
        const double Round1 = 104;
        static void Coat(DrawingContext d)
        {
            var rnd = new Random(7); var way = new double[12 * 10 * 3]; for (int i = 0; i < way.Length; i++) way[i] = rnd.NextDouble();
            for (int row = 11; row >= 0; row--) for (int i = -16; i <= 16; i++) { int n = (row * 10 + ((i % 10) + 10) % 10) * 3; d.PushTransform(new TranslateTransform(i * 10.4 + (row % 2) * 5.2 + way[n] * 1.8 - .9, -87 + row * 7.4 + way[n + 1] * 2.4 - 1.2)); d.PushTransform(new RotateTransform(way[n + 2] * 26 - 13)); d.DrawGeometry(cream, plume, feather); d.Pop(); d.Pop(); }
        }
        static void Skirt(DrawingContext d) { d.PushClip(egg); d.DrawEllipse(foot, null, new Point(0, 4), 44, 10); d.Pop(); d.DrawGeometry(null, rim, egg); d.DrawGeometry(null, core, egg); }
        static void Trunk(DrawingContext d) { Body1(d, 0); }
        static void Body1(DrawingContext d, double shift) { d.DrawGeometry(cream, null, egg); d.PushClip(egg); d.PushTransform(new TranslateTransform(shift, 0)); if (shift == 0) Coat(d); else Part(d, "coat", new Rect(-160, -96, 320, 100), Coat); d.Pop(); d.Pop(); Skirt(d); }
        static void Spread(DrawingContext d) { d.PushOpacity(.4); Neon(d, wing, 9); d.Pop(); d.DrawGeometry(cream, null, wing); d.PushClip(wing); foreach (double x in new[] { 32.0, 22, 12, 2 }) foreach (double y in new[] { -12.0, -3, 6 }) { d.PushTransform(new TranslateTransform(x + (y == -3 ? 4 : 0), y)); d.PushTransform(new RotateTransform(-90)); d.DrawGeometry(cream, plume, feather); d.Pop(); d.Pop(); } d.Pop(); d.DrawGeometry(null, rim, wing); d.DrawGeometry(null, core, wing); }
        static void Shut(DrawingContext d) { d.DrawGeometry(cream, null, shut); d.PushClip(shut); foreach (double y in new[] { 17.0, 9, 1, -7 }) foreach (double x in new[] { -5.0, 5, 15 }) { d.PushTransform(new TranslateTransform(x, y)); d.DrawGeometry(cream, plume, feather); d.Pop(); } d.Pop(); d.DrawGeometry(null, rim, shut); }
        static void Beak(DrawingContext d) { d.DrawGeometry(berry, P(wine, 1), beak); d.PushClip(beak); var rnd = new Random(3); for (int i = 0; i < 22; i++) d.DrawEllipse(i % 3 == 0 ? spark : wine, null, new Point(rnd.NextDouble() * 10 - 5, -58 + rnd.NextDouble() * 13), .5, .5); d.Pop(); } // с блёстками
        // Бутербродик: Snack — начинка (1 сыр, 2 огурчик, 3 ягоды, 4 колбаска, 5 ветчина), Bites — сколько раз откусил.
        public int Snack, Bites;
        // Чашка чая: Cup — сколько осталось (0 — чашки нет), Sip — насколько поднёс к клюву.
        public double Blush, Mark; // после поцелуя: румянец 0…1 и сколько секунд ещё виден след на щёчке
        static readonly Geometry lips = G("M -6.4,0 C -4.4,-3.2 -2,-4.6 0,-2.8 C 2,-4.6 4.4,-3.2 6.4,0 C 3,.5 -3,.5 -6.4,0 Z M -5.6,1.3 C -3,1.7 3,1.7 5.6,1.3 C 3.6,5 -3.6,5 -5.6,1.3 Z");
        public double Cup, Sip; bool Holds { get { return Snack > 0 || Cup > 0 || Game; } } public bool Game; // Game: играет в приставку
        void Tea(DrawingContext d)
        {
            d.PushTransform(new TranslateTransform(0, -27 - 13 * Sip)); d.PushTransform(new ScaleTransform(1.15, 1.15)); d.PushTransform(new ScaleTransform(1, 1 - .12 * Sip));
            Part(d, "cup", new Rect(-18, -14, 40, 28), delegate(DrawingContext c)
            {
                c.DrawGeometry(null, P(S(0x2B, 0xB7, 0xD6), 3.2), G("M 12,-5 C 21,-7 20,6 9,5.5")); c.DrawGeometry(S(0xD9, 0xF7, 0xFF), P(S(0x2B, 0xB7, 0xD6), 1.6), G("M -13,-8 C -13,3 -9,10 -4,11.4 L 4,11.4 C 9,10 13,3 13,-8 Z"));
                c.PushTransform(new TranslateTransform(0, 2.6)); c.PushTransform(new ScaleTransform(.95, .95)); c.DrawGeometry(S(0xFF, 0x5C, 0xA8), null, heart); c.Pop(); c.Pop(); c.DrawEllipse(S(0xF4, 0xFD, 0xFF), P(S(0x2B, 0xB7, 0xD6), 1.4), new Point(0, -8), 13, 3.6);
            });
            double full = .55 + .45 * Math.Min(1, Cup); d.DrawEllipse(S(0xB5, 0x62, 0x26), null, new Point(0, -7.9 + (1 - full) * 1.6), 11 * full, 2.5 * full); d.Pop(); d.Pop(); d.Pop();
        }
        // Приставка: на экранчике прыгает звёздочка через кубики.
        void Pad(DrawingContext d)
        {
            d.PushTransform(new TranslateTransform(0, -28)); Part(d, "pad", new Rect(-36, -16, 72, 32), delegate(DrawingContext c)
            {
                c.DrawRoundedRectangle(S(0x2C, 0x2A, 0x44), P(S(0x8C, 0x7B, 0xF0), 1.6), new Rect(-33, -13, 66, 26), 12, 12); c.DrawRoundedRectangle(S(0x0C, 0x14, 0x22), P(S(0x4F, 0x4A, 0x78), 1), new Rect(-19, -10, 38, 20), 2, 2);
                c.DrawRoundedRectangle(S(0xD9, 0xF7, 0xFF), null, new Rect(-30, -1.6, 9, 3.2), 1, 1); c.DrawRoundedRectangle(S(0xD9, 0xF7, 0xFF), null, new Rect(-27.1, -4.5, 3.2, 9), 1, 1); // крестовина
                c.DrawEllipse(S(0xFF, 0x5C, 0xA8), null, new Point(25.5, -4), 2, 2); c.DrawEllipse(S(0x5E, 0xE0, 0x9A), null, new Point(25.5, 4), 2, 2); c.DrawEllipse(S(0x22, 0xE6, 0xFF), null, new Point(21.8, 0), 1.8, 1.8); c.DrawEllipse(S(0xFF, 0xC2, 0x4D), null, new Point(29.2, 0), 1.8, 1.8);
            });
            d.PushClip(new RectangleGeometry(new Rect(-18, -9, 36, 18))); d.DrawRectangle(S(0x22, 0xE6, 0xFF), null, new Rect(-18, 6, 36, 1.2)); double run = Time * 14 % 18;
            for (int i = 0; i < 4; i++) d.DrawRectangle(S(0xFF, 0x5C, 0xA8), null, new Rect(-18 + i * 18 - run, 1.6, 4, 4.4));
            double way = Math.Abs(((run - 6 + 18) % 18) - 9) / 9, up = Math.Sin(Math.PI * Math.Min(1, (1 - way) * 1.1)) * 9; d.DrawEllipse(S(0xFF, 0xE0, 0x8A), null, new Point(-7, 4 - up), 2, 2); d.Pop(); d.Pop();
        }
        // Сладости: 6 печенька, 7 пончик, 8 мороженое, 9 кексик.
        static void Sweet(DrawingContext c, int what)
        {
            Brush choc = S(0x6B, 0x3E, 0x26), icing = S(0xFF, 0x9C, 0xCB), dough = S(0xE8, 0xB5, 0x70); Pen crust = P(S(0xB0, 0x74, 0x36), 1.5); Brush[] mix = { S(0xFF, 0xF0, 0xA0), S(0x7F, 0xE3, 0xEE), S(0xFF, 0xFF, 0xFF), S(0xA9, 0x9D, 0xEE) };
            if (what == 6) { c.DrawEllipse(dough, crust, new Point(0, 0), 15, 14.5); foreach (Point q in new[] { new Point(-7, -6), new Point(3, -9), new Point(8, -1), new Point(-2, 0), new Point(-9, 4), new Point(3, 8), new Point(9, 7) }) c.DrawEllipse(choc, null, q, 2.2, 2); }
            else if (what == 7)
            {
                var ring = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(), 16.5, 15), new EllipseGeometry(new Point(), 5, 4.4)); var top = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(0, -1), 14, 12.2), new EllipseGeometry(new Point(), 6, 5.4)); c.DrawGeometry(dough, crust, ring); c.DrawGeometry(icing, P(S(0xE0, 0x70, 0xA8), .9), top);
                for (int i = 0; i < 12; i++) { double w = i * Math.PI / 6 + .2, r = i % 2 == 0 ? 11.4 : 8.6; c.PushTransform(new TranslateTransform(Math.Cos(w) * r, Math.Sin(w) * r * .88 - .6)); c.PushTransform(new RotateTransform(i * 67)); c.DrawLine(P(mix[i % 4], 1.5), new Point(-1.3, 0), new Point(1.3, 0)); c.Pop(); c.Pop(); }
            }
            else if (what == 8)
            {
                Geometry cone = G("M -9.5,-3 L 9.5,-3 L 0,19 Z"); c.DrawGeometry(dough, crust, cone); c.PushClip(cone); for (int i = -3; i <= 4; i++) { c.DrawLine(P(S(0xC4, 0x88, 0x44), .9), new Point(i * 6 - 12, -4), new Point(i * 6 + 6, 20)); c.DrawLine(P(S(0xC4, 0x88, 0x44), .9), new Point(i * 6 + 12, -4), new Point(i * 6 - 6, 20)); } c.Pop();
                c.DrawEllipse(S(0xFF, 0xF3, 0xD8), P(S(0xE2, 0xC8, 0x98), 1), new Point(0, -8), 10.5, 8); c.DrawEllipse(icing, P(S(0xE0, 0x70, 0xA8), 1), new Point(0, -17), 8.4, 7.4); c.DrawEllipse(S(0xFF, 0xFF, 0xFF, 150), null, new Point(-3, -20), 2.2, 1.6); c.DrawEllipse(berry, null, new Point(1, -24.4), 2.4, 2.3);
            }
            else
            {
                c.DrawGeometry(S(0x7F, 0xD8, 0xE6), P(S(0x3E, 0x9C, 0xB4), 1.2), G("M -12.5,0 L 12.5,0 L 9.5,15 L -9.5,15 Z")); foreach (double x in new[] { -7.0, -2.4, 2.4, 7 }) c.DrawLine(P(S(0x3E, 0x9C, 0xB4), .9), new Point(x * 1.15, 1), new Point(x * .9, 14));
                c.DrawEllipse(icing, P(S(0xE0, 0x70, 0xA8), 1), new Point(0, -2), 15, 6); c.DrawEllipse(icing, P(S(0xE0, 0x70, 0xA8), 1), new Point(0, -8.5), 10.5, 5.4); c.DrawEllipse(icing, P(S(0xE0, 0x70, 0xA8), 1), new Point(0, -14.4), 6, 4.6); c.DrawEllipse(berry, P(wine, .8), new Point(0, -20), 3, 3); int k = 0; foreach (Point q in new[] { new Point(-9, -2), new Point(-3, 0), new Point(5, -1), new Point(10, -3), new Point(-5, -8), new Point(4, -9) }) c.DrawEllipse(mix[k++ % 4], null, q, 1.1, 1.1);
            }
        }
        void Food(DrawingContext d)
        {
            if (Snack > 5)
            {
                d.PushTransform(new TranslateTransform(0, Snack == 8 ? -22 : -28)); d.PushTransform(new ScaleTransform(1.12, 1.12)); var box = new Rect(-20, -28, 40, 50); Geometry rest = new RectangleGeometry(box); double lift = Snack == 8 ? -8 : Snack == 9 ? -5 : 0;
                foreach (Point q in new[] { new Point(1, -16), new Point(12, -9), new Point(-12, -8), new Point(4, -1) }.Take(Bites)) rest = new CombinedGeometry(GeometryCombineMode.Exclude, rest, new EllipseGeometry(new Point(q.X, q.Y + lift), 8.6, 8.6)); int what = Snack; d.PushClip(rest); Part(d, "snack" + what, box, delegate(DrawingContext c) { Sweet(c, what); }); d.Pop(); d.Pop(); d.Pop(); return;
            }
            d.PushTransform(new TranslateTransform(0, -27)); d.PushTransform(new ScaleTransform(1.12, 1.12)); Geometry left = Geometry.Empty, whole = new RectangleGeometry(new Rect(-24, -16, 48, 32)); left = whole; foreach (Point q in new[] { new Point(1, -17), new Point(16, -12), new Point(-14, -13), new Point(5, -2) }.Take(Bites)) left = new CombinedGeometry(GeometryCombineMode.Exclude, left, new EllipseGeometry(q, 10, 10));
            d.PushClip(left); Part(d, "snack" + Snack, new Rect(-24, -16, 48, 32), delegate(DrawingContext c)
            {
                // Ломтик хлеба с корочкой, начинка лежит сверху и видна целиком.
                Brush meat = S(0xDB, 0x74, 0x6C), fat = S(0xFB, 0xE0, 0xD6); c.DrawGeometry(S(0xF1, 0xD3, 0x9C), P(S(0xB5, 0x76, 0x3A), 2.2), G("M -16.5,14 L -16.5,-2 C -22,-5 -20,-14 -12,-14 L 12,-14 C 20,-14 22,-5 16.5,-2 L 16.5,14 C 16,15 -16,15 -16.5,14 Z")); foreach (Point q in new[] { new Point(-14, -9), new Point(14, -8), new Point(-13, 11), new Point(13, 11.5), new Point(1, 12.4) }) c.DrawEllipse(S(0xDD, 0xB5, 0x78), null, q, 1, .7);
                if (Snack != 3) foreach (int k in new[] { -1, 1 }) { c.PushTransform(new TranslateTransform(k * 12, k < 0 ? -7 : 7)); c.PushTransform(new RotateTransform(k * 50)); c.DrawEllipse(S(0x6F, 0xBE, 0x62), P(S(0x46, 0x90, 0x42), .8), new Point(), 3.4, 6); c.DrawLine(P(S(0x46, 0x90, 0x42), .7), new Point(0, -4), new Point(0, 4)); c.Pop(); c.Pop(); } // листики зелени
                if (Snack == 1) { c.PushTransform(new RotateTransform(-9)); c.DrawRoundedRectangle(S(0xFF, 0xCF, 0x4A), P(S(0xE3, 0xA6, 0x22), 1), new Rect(-12, -9.5, 24, 19), 1.5, 1.5); foreach (Point q in new[] { new Point(-6, -4), new Point(5, -5), new Point(0, 3.4), new Point(8, 4), new Point(-8, 5) }) c.DrawEllipse(S(0xEB, 0xB0, 0x2C), null, q, 2, 1.7); c.Pop(); }
                else if (Snack == 2) foreach (Point q in new[] { new Point(-7.5, -5), new Point(7, -5.4), new Point(-6.5, 5.4), new Point(7.5, 5) }) { c.DrawEllipse(S(0xCB, 0xEC, 0xA4), P(S(0x4F, 0x9A, 0x45), 1.5), q, 6.2, 5.8); for (int k = 0; k < 5; k++) c.DrawEllipse(S(0x9F, 0xCF, 0x72), null, new Point(q.X + Math.Cos(k * 1.257) * 2.7, q.Y + Math.Sin(k * 1.257) * 2.6), .8, .8); }
                else if (Snack == 3) { c.DrawGeometry(S(0xD6, 0x3A, 0x5C), null, G("M -13,-7 C -8,-12 9,-12 13,-7 C 15,0 14,8 9,10 C 2,12 -8,12 -12,8 C -15,3 -15,-3 -13,-7 Z")); int k = 0; foreach (Point q in new[] { new Point(-7, -5), new Point(1, -6.5), new Point(8, -3), new Point(-5, 4), new Point(3.5, 4.5) }) { c.DrawEllipse(k++ % 2 == 0 ? S(0x5B, 0x4C, 0xB8) : S(0xF2, 0x4A, 0x66), null, q, 3.4, 3.3); c.DrawEllipse(S(0xFF, 0xFF, 0xFF, 150), null, new Point(q.X - 1, q.Y - 1.2), .9, .8); } }
                else if (Snack == 4) foreach (Point q in new[] { new Point(-6.5, 4.4), new Point(6.8, 4), new Point(0, -4.4) }) { c.DrawEllipse(meat, P(S(0xA6, 0x3C, 0x3A), 1.4), q, 7.8, 7.4); foreach (Point w in new[] { new Point(-3.6, -2), new Point(1, -4), new Point(3.8, .4), new Point(-1, 1), new Point(-3, 4), new Point(2, 4.2) }) c.DrawEllipse(fat, null, new Point(q.X + w.X, q.Y + w.Y), 1, .9); }
                else { c.DrawGeometry(S(0xF4, 0xA3, 0xA6), P(fat, 1.8), G("M -13.5,-5 C -10,-11 -4,-7 0,-9.5 C 5,-12 11,-10 13.5,-5 C 15.5,0 12,3 13.5,7 C 9,12 4,8 0,10.5 C -5,12.5 -10,11 -13,7 C -11.5,3 -15.5,0 -13.5,-5 Z")); foreach (string f in new[] { "M -8,-7 C -4,-1 -10,3 -6,9", "M 0,-8 C 4,-2 -2,2 2,9", "M 8,-8.5 C 11,-2 5,2 9,8" }) c.DrawGeometry(null, P(S(0xDE, 0x78, 0x82), 1.3), G(f)); } // ветчина складками
            }); d.Pop(); d.Pop(); d.Pop();
        }
        // Большие мягкие наушники: дужка лежит по голове, чашки прижаты с боков.
        static void Phones(DrawingContext d)
        {
            Brush shell = S(0x7A, 0x5C, 0xC8), dark = S(0x46, 0x33, 0x86), soft = S(0xF0, 0xB4, 0xD2), cyan = S(0x7F, 0xE3, 0xEE); d.DrawGeometry(null, P(dark, 7.6), band); d.DrawGeometry(null, P(shell, 5.4), band); d.DrawGeometry(null, P(cyan, 1), band);
            foreach (int s in new[] { -1, 1 }) { d.PushTransform(new RotateTransform(s * -9, s * 37, -56)); d.DrawRoundedRectangle(soft, P(S(0xC8, 0x7A, 0xA6), 1), new Rect(s * 34 - 5, -71, 10, 30), 5, 5); d.DrawRoundedRectangle(shell, P(dark, 1.3), new Rect(s * 41 - 6.5, -70, 13, 28), 6.5, 6.5); d.DrawLine(P(cyan, 2), new Point(s * 42.5, -61), new Point(s * 42.5, -51)); d.Pop(); }
        }
        static readonly Geometry band = G("M -38,-62 C -36,-80 -20,-90 0,-90 C 20,-90 36,-80 38,-62");
        static void Knit(DrawingContext d)
        {
            for (int i = 0; i < 9; i++) { double w = i * Math.PI * 2 / 9; d.DrawEllipse(i % 2 == 0 ? knit : fur, null, new Point(Math.Cos(w) * 6, -36 + Math.Sin(w) * 6), 5.4, 5.4); } d.DrawEllipse(pale, null, new Point(-1, -38), 6.5, 6);
            d.DrawGeometry(knit, edge, hat); foreach (double q in new[] { -20.0, -10, 0, 10, 20 }) d.DrawLine(rib, new Point(q, -5), new Point(q * .45, -26)); d.DrawRoundedRectangle(fur, edge, new Rect(-33.5, -6, 67, 12), 6, 6); for (int i = -5; i <= 5; i++) d.DrawLine(rib, new Point(i * 5.6, -3), new Point(i * 5.6, 3));
        }
        static void Straw(DrawingContext d)
        {
            d.DrawEllipse(straw, strawEdge, new Point(0, 0), 45, 9.5); d.DrawGeometry(straw, strawEdge, crown); d.PushClip(crown); foreach (double q in new[] { -12.0, -17, -22 }) Arc(d, weave, new Point(-28, q), new Point(28, q), 70, SweepDirection.Counterclockwise); d.DrawRectangle(eyes, null, new Rect(-30, -8, 60, 7.5)); d.Pop(); Arc(d, weave, new Point(-39, 1), new Point(39, 1), 105, SweepDirection.Counterclockwise);
        }
        public const double Least = .4, Most = 1.2; public static double Size { get { double v = Saver.Set.OwlSize; return v <= 0 ? 1 : Math.Max(Least, Math.Min(Most, v)); } }
        public double Tuck; public bool Plaid; /* Plaid: спит не в кроватке, и одеяльце маленькое */ public double Hug; public bool Ski; public int Way = 1; // Hug: обнимает крыльями; Ski: на лыжах, Way: в какую сторону
        protected override void OnRender(DrawingContext d)
        {
            Brush line = B(0x22, 0xE6, 0xFF), gold = S(0xFF, 0xC2, 0x4D), pink = S(0xFF, 0x3D, 0x9A);
            double size = Size; d.PushTransform(new TranslateTransform(FootX, FootY)); d.PushTransform(new ScaleTransform(size, size)); d.PushTransform(new TranslateTransform(0, -Hop)); d.PushTransform(new ScaleTransform(Grow * (1 + Squash * .16), Grow * (1 - Squash * .16))); d.PushTransform(new RotateTransform(Lean + Tilt * .4, 0, -12 - 32 * Fly));
            if (Ski) foreach (int s in new[] { -1, 1 }) { double x = s * 13 - 2 * Way; d.DrawLine(P(berry, 4), new Point(x - 24, 1 + s), new Point(x + 22, 1 + s)); d.DrawLine(P(berry, 4), new Point(x + Way * 22, 1 + s), new Point(x + Way * 29, s - 5)); }
            d.PushOpacity(.38 + .12 * Math.Sin(Time * 1.4)); Part(d, "aura", new Rect(-64, -108, 128, 128), Aura); d.Pop(); // свет чуть дышит
            // Крылья за спиной видны только в полёте: сидя совёнок цельный
            if (Fly > .02) foreach (int s in new[] { -1, 1 }) { d.PushTransform(new TranslateTransform(s * 33, -42)); d.PushTransform(new ScaleTransform(s * (.2 + .9 * Fly), .5 + .6 * Fly)); d.PushTransform(new RotateTransform(-Wing * 40)); Part(d, "wing", new Rect(-10, -28, 58, 54), Spread); d.Pop(); d.Pop(); d.Pop(); }
            double round = Turn * .3 + Back * Math.PI * 2, shift1 = (round / (Math.PI * 2) * Round1) % Round1; if (Math.Abs(shift1) < .05) Part(d, "trunk", new Rect(-46, -90, 92, 92), Trunk); else Body1(d, shift1);
            // Личико: поворачивается и съезжает вбок, когда совёнок оглядывается
            if (Math.Cos(round) > .04) { d.PushClip(egg); d.PushTransform(new TranslateTransform(Math.Sin(round) * 38, 0)); d.PushTransform(new ScaleTransform(Math.Cos(round), 1)); d.PushTransform(new RotateTransform(Tilt * .5, 0, -60)); d.DrawGeometry(fur, null, mask);
            if (Glad || Blush > .02) foreach (int s in new[] { -1, 1 }) { d.PushOpacity(Glad ? 1 : Blush); d.DrawEllipse(spark, null, new Point(s * 19, -54), 4.4 + 1.8 * Blush, 2.6 + 1.2 * Blush); d.Pop(); }
            foreach (int s in new[] { -1, 1 })
            {
                var c = new Point(s * 11, -62); if (Glad) { Arc(d, P(eyes, 2.8), new Point(c.X - 6, c.Y + 2), new Point(c.X + 6, c.Y + 2), 6.6, SweepDirection.Clockwise); continue; }
                if (Lid > .85) { Arc(d, P(eyes, 2.6), new Point(c.X - 6, c.Y + 1), new Point(c.X + 6, c.Y + 1), 7.4, SweepDirection.Counterclockwise); continue; }
                double open = 1 - Lid, r = Wow ? 7.4 : 6.6; var at = new Point(c.X + Eye.X * 1.4, c.Y + Eye.Y * 1.4 * open); d.DrawEllipse(glow, null, new Point(at.X + s * .5, at.Y + .8 * open), r + 2.6, (r + 2.6) * open); d.DrawEllipse(neon, null, new Point(at.X + s * .9, at.Y + 1.3 * open), r + .8, (r + .8) * open); d.DrawEllipse(eyes, null, at, r, r * open);
                if (open > .4) foreach (Point q in new[] { new Point(-2.6, -2), new Point(.4, -3.8), new Point(2.8, -2.4) }) d.DrawEllipse(white, null, new Point(at.X + q.X, at.Y + q.Y), 1, 1.4);
            }
            Part(d, "beak", new Rect(-7, -60, 14, 17), Beak); if (Mark > 0) { d.PushOpacity(Math.Min(1, Mark / 4) * .92); d.PushTransform(new TranslateTransform(20, -50)); d.PushTransform(new RotateTransform(-14)); d.DrawGeometry(S(0xFF, 0x2E, 0x7E), null, lips); d.Pop(); d.Pop(); d.Pop(); } d.Pop(); d.Pop(); d.Pop(); d.Pop(); }
            if (Hat == 1 && !Music) { d.PushTransform(new TranslateTransform(0, -77)); d.PushTransform(new ScaleTransform(.82, .82)); Part(d, "knit", new Rect(-36, -49, 72, 58), Knit); d.Pop(); d.Pop(); }
            if (Hat == 2 && !Music) { d.PushTransform(new TranslateTransform(0, -78)); d.PushTransform(new RotateTransform(-4)); d.PushTransform(new ScaleTransform(.86, .86)); Part(d, "straw", new Rect(-47, -30, 94, 42), Straw); d.Pop(); d.Pop(); d.Pop(); }
            if (Music) Part(d, "phones", new Rect(-54, -102, 108, 66), Phones);
            // Крылышки спереди появляются, когда ими машут, обнимают или держат палки
            foreach (int s in new[] { -1, 1 })
            {
                double see = Ski ? 1 : Math.Min(1, Math.Max(Hug, s > 0 ? Wave : 0) * 2.5) * (1 - Fly); if (see < .02) continue; d.PushOpacity(see); d.PushTransform(new TranslateTransform(s * (38 - Hug * (Holds ? 3 : 9)), Snack > 0 || Game ? -29 : Cup > 0 ? -29 - 9 * Sip : -36)); d.PushTransform(new ScaleTransform(s, 1)); d.PushTransform(new RotateTransform(Ski ? -38 : Hug > Wave ? Hug * (Holds ? 54 : 66) : -Wave * 115, 0, -10));
                if (Ski) { d.DrawLine(P(S(0x9C, 0x86, 0x74), 2.2), new Point(4, 14), new Point(-14, 52)); d.DrawEllipse(eyes, null, new Point(-13, 49), 4.5, 2.6); } Part(d, "shut", new Rect(-10, -16, 24, 38), Shut); d.Pop(); d.Pop(); d.Pop(); d.Pop();
            }
            if (Cup > 0) Tea(d); if (Snack > 0) Food(d); if (Game) Pad(d); // держит перед собой, крылышки по бокам
            d.Pop(); d.Pop();
            foreach (Bit b in Bits)
            {
                double o = Math.Min(1, (b.Life - b.Age) / b.Life * 2.2); if (o <= 0) continue; d.PushOpacity(o); d.PushTransform(new TranslateTransform(b.X, b.Y));
                if (b.Kind == "heart") { d.PushTransform(new ScaleTransform(1.25, 1.25)); d.DrawGeometry(pink, null, heart); d.Pop(); } else if (b.Kind == "crumb") d.DrawEllipse(S(0xE3, 0xB2, 0x75), null, new Point(), 1.7, 1.4); else if (b.Kind == "steam") d.DrawEllipse(S(0xFF, 0xFF, 0xFF, 90), null, new Point(), 2.2 + b.Age * 1.6, 3 + b.Age * 2); else if (b.Kind == "snow") d.DrawEllipse(white, null, new Point(), 2.4, 2.4); else if (b.Kind == "star") { for (int i = 0; i < 2; i++) { d.DrawLine(P(gold, 1.8), new Point(i == 0 ? -4 : 0, i == 0 ? 0 : -4), new Point(i == 0 ? 4 : 0, i == 0 ? 0 : 4)); } } else Word(d, b.Kind, b.Kind == "z" ? 10 + b.Age * 4 : 17, line, new Point(-5, -10));
                d.Pop(); d.Pop();
            }
            d.Pop(); if (Tuck > .01) { d.PushOpacity(Math.Min(1, Tuck * 5)); if (Plaid) d.PushTransform(new ScaleTransform(.64, .9)); Bed.Quilt(d, Tuck); if (Plaid) d.Pop(); d.Pop(); } d.Pop(); d.Pop(); // одеяльце поверх всего и не подпрыгивает вместе с ним
            if (Say != null)
            {
                var t = Words(Say, 13, Brushes.White); double w = t.Width + 22, y = FootY - 26 - 124 * size; double o = Math.Min(1, SayAge * 6); d.PushOpacity(o); var box = new Rect(FootX - w / 2, y, w, 26); d.DrawRoundedRectangle(A(0xEE, 0x0B, 0x16, 0x24), P(line, 1.2), box, 12, 12); d.DrawText(t, new Point(box.X + 11, y + 4.5)); d.Pop();
            }
        }
        static void Arc(DrawingContext d, Pen p, Point a, Point b, double r, SweepDirection way) { var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(a, false, false); x.ArcTo(b, new Size(r, r), 0, false, way, true, false); } d.DrawGeometry(null, p, g); }
        FormattedText Words(string s, double size, Brush b) { return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Bahnschrift, Segoe UI Symbol, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip); }
        void Word(DrawingContext d, string s, double size, Brush b, Point at) { d.DrawText(Words(s, size, b), at); }
    }

    class Owl : Window
    {
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l); delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out Native.RECT r, int size);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetFlag(IntPtr h, int a, out int v, int size);

        public static Owl Now; readonly OwlBody body = new OwlBody(); readonly DispatcherTimer tick = new DispatcherTimer(DispatcherPriority.Render); readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); readonly Random rnd = new Random();
        double last, x, y; IntPtr hwnd; Spot seat; // x, y: где лапки, в точках экрана
        string act = "sit"; double age, span, rest, wink = 2, look; Point a, b, mid; bool leaving, loop, hidden, ringing; double quiet, check, bitAt; Native.POINT mouse;
        class Spot { public IntPtr On; public double X, Y, Dx; } // On: окно, на котором сидит; Dx: отступ от его левого края

        // ---- позвать и отпустить ----
        public static readonly Geometry Mark = Geometry.Parse("M 12,2.6 C 16.4,2.6 19.6,8 19.9,13.4 C 20.2,18.8 17,21.2 12,21.2 C 7,21.2 3.8,18.8 4.1,13.4 C 4.4,8 7.6,2.6 12,2.6 Z M 12,7.4 C 14,5.4 17.6,6.6 17.6,9.9 C 17.6,13.2 14.8,14.6 12,14.6 C 9.2,14.6 6.4,13.2 6.4,9.9 C 6.4,6.6 10,5.4 12,7.4 Z M 9.2,9.8 V 10.2 M 14.8,9.8 V 10.2 M 11.4,11.6 L 12,12.6 L 12.6,11.6 M 7.4,17.2 C 7.8,18.8 9.9,18.8 10.4,17.2 C 10.8,18.8 13.2,18.8 13.6,17.2 C 14.1,18.8 16.2,18.8 16.6,17.2");
        public static bool Here { get { return Now != null && !Now.leaving; } }
        public static void Toggle(Point? from = null) { if (Now != null && !Now.leaving) { Now.Bye(); Keep(false); } else { Come(from); Keep(true); } }
        static void Keep(bool on) { try { Saver.Set.Owl = on; Saver.Save(); } catch (Exception ex) { App.Notify("Совёнок не запомнился", ex.Message); } }
        public static void Back() { if (Saver.Set.Owl) Come(null); } // после перезапуска прилетает снова
        // Жёрдочка и кроватка из меню в середине кольца. Совёнка нет на экране: подарок запоминается, и он прилетает к нему.
        public static bool Has(bool bed) { return bed ? Bed.Now != null : Perch.Now != null; }
        public static void Give(bool bed, bool on, Point from)
        {
            if (!Here && on) { if (bed) Saver.Set.Bed = true; else Saver.Set.Perch = true; Toggle(from); return; }
            if (bed) Bed.Want(on); else Perch.Want(on); if (!on || !Here || Now.held) return; if (bed) Rest(); else Now.Fly(Now.Home() ?? Now.Pick()); Now.Say(bed ? "Моя кроватка! Спасибо!" : "Моя жёрдочка! Спасибо!");
        }
        static void Things() { if (Saver.Set.Perch) Perch.Put(); if (Saver.Set.Bed) Bed.Put(); }
        static void Come(Point? from)
        {
            if (Now != null) { Now.leaving = false; Things(); Now.Fly(Now.Home() ?? Now.Pick()); return; }
            Things(); var o = new Owl(); Now = o; Rect s = Area(from ?? new Point(WF.Cursor.Position.X, WF.Cursor.Position.Y)); o.x = from.HasValue ? from.Value.X : s.Right + 60; o.y = from.HasValue ? from.Value.Y + 30 : s.Top + s.Height * .35; if (from.HasValue) o.body.Grow = .25;
            o.Show(); o.Fly(o.Home() ?? o.Pick()); o.tick.Start();
        }
        void Bye() { leaving = true; foreach (Prop q in Prop.All.ToList()) q.Close(); Rect s = Area(new Point(x, y)); Say("Угу!"); Fly(new Spot { X = x < s.Left + s.Width / 2 ? s.Left - 200 : s.Right + 200, Y = s.Top + s.Height * .2 }); }
        static Rect Area(Point p) { var r = WF.Screen.FromPoint(new System.Drawing.Point((int)p.X, (int)p.Y)).WorkingArea; return new Rect(r.X, r.Y, r.Width, r.Height); }

        Owl()
        {
            Title = "Совёнок NeoRing"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false; ResizeMode = ResizeMode.NoResize; Width = Height = OwlBody.Side; WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -900; Cursor = Cursors.Hand; Content = body;
            SourceInitialized += delegate { hwnd = new WindowInteropHelper(this).Handle; Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x80 | 0x08000000); Put(); };
            tick.Interval = TimeSpan.FromMilliseconds(30); tick.Tick += delegate { double t = clock.Elapsed.TotalSeconds, dt = Math.Min(.1, t - last); last = t; try { Step(dt); } catch (Exception) { } }; Closed += delegate { tick.Stop(); if (Now == this) Now = null; };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { twice = e.ClickCount == 2; Native.GetCursorPos(out took); held = true; hauled = false; CaptureMouse(); };
            MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; Resize(e.Delta > 0 ? .05 : -.05); };
            MouseLeftButtonUp += delegate { Drop(); }; LostMouseCapture += delegate { if (held) Drop(); };
            MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Menu().IsOpen = true; };
        }
        bool held, hauled; Native.POINT took;
        void Drop() { if (!held) return; held = false; if (IsMouseCaptured) ReleaseMouseCapture(); if (hauled) { hauled = false; Fly(Near()); } else if (twice) Kiss(); else Pet(); }
        // Начинки: меню NeoRing не раскрывает вложенные списки, поэтому выбор открывается следом отдельным меню на том же месте.
        ContextMenu treat;
        ContextMenu Kitchen()
        {
            var m = new ContextMenu { PlacementTarget = this }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; m.Items.Add(new MenuItem { Header = "Чем угостим?", IsEnabled = false });
            string[] with = { "Бутербродик с сыром", "Бутербродик с огурчиком", "Бутербродик с ягодами", "Бутербродик с колбаской", "Бутербродик с ветчиной", "Печенька", "Пончик", "Мороженое", "Кексик" }; for (int i = 0; i < with.Length; i++) { int n = i + 1; var f = new MenuItem { Header = with[i] }; f.Click += delegate { m.IsOpen = false; Feed(n); }; m.Items.Add(f); } return m;
        }
        ContextMenu Menu()
        {
            var m = new ContextMenu { PlacementTarget = this }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)];
            Action<string, Action> add = (s, go) => { var i = new MenuItem { Header = s }; i.Click += delegate { go(); }; m.Items.Add(i); };
            // Пока он спит, предлагаем только тихое: разбудить его отсюда нельзя.
            if (act == "sleep") { if (!warm) add("Укрыть одеяльцем", Wrap); add("Тихонько погладить", Pet); add("Поцеловать на ночь", Kiss); }
            else
            {
                add(act == "miss" ? "Обнять" : "Погладить", Pet); add("Поцеловать", Kiss); add("Хочешь полетать?", delegate { Fly(Pick()); Say("Ура, полетели!"); }); add("Угостить вкусненьким…", delegate { m.IsOpen = false; Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { treat = Kitchen(); treat.IsOpen = true; })); }); add("Попьём чайок вместе?", Brew); add("Послушаем музыку?", delegate { Do("dance"); Say("С радостью!"); });
                if (body.Hat != 1) add("Примерим тёплую шапку?", delegate { Dress(1); }); if (body.Hat != 2) add("Примерим соломенную шляпу?", delegate { Dress(2); }); if (body.Hat != 0) add("Снимем шапку?", delegate { Dress(0); });
                if (!Saver.Set.OwlGame) add("Подарить приставку", Gift); // дальше играет сам, когда захочет
                add("Хочешь на лыжах?", delegate { if (seat != null && Prop.Of(seat.On) != null) { Fly(Ground(x)); next = "ski"; } else Do("ski"); Say("Давай!"); });
                if (Perch.Now != null) add("Посидишь на жёрдочке?", delegate { Fly(Home() ?? Pick()); }); else add("Вернуть жёрдочку", delegate { Perch.Want(true); Fly(Home() ?? Pick()); Say("Моя жёрдочка! Спасибо!"); });
                add("Может, поспишь?", Rest);
            }
            if (Bed.Now == null) add("Вернуть кроватку", delegate { Bed.Want(true); Rest(); Say("Моя кроватка! Спасибо!"); }); // и спящему тоже: он переберётся в неё и уснёт дальше
            foreach (int s in new[] { -1, 1 }) { int q = s; var i = new MenuItem { Header = q < 0 ? "Пусть будет поменьше" : "Пусть будет побольше", StaysOpenOnClick = true }; i.Click += delegate { Resize(q * .1); }; m.Items.Add(i); } add("До встречи, сов!", delegate { if (!leaving) Toggle(); }); return m;
        }
        static readonly string[] kind = { "Что?", "Угу!", "Круть!", "Сов!", "Уху-ху!", "Обнимаю!", "Ты супер!", "Ещё погладь!", "Попей водички", "Всё получится!" };
        void Pet()
        {
            hugged = DateTime.Now; if (act == "miss") { hoping = DateTime.MinValue; Later(); lull = true; Do("glad"); Say("Обнимашки!"); Burst("heart", 12); return; }
            bool asked = DateTime.Now < hoping; hoping = DateTime.MinValue; Later(); if (act == "sleep") { Say(dream[rnd.Next(dream.Length)]); Burst("heart", 3); return; } if (act == "fly" || act == "eat" || act == "tea" || act == "game") { Say(act == "eat" ? "Ням-ням!" : act == "tea" ? "Обнимаю!" : act == "game" ? "Смотри, как я умею!" : kind[0]); Burst("heart", 3); return; }
            Do("glad"); Say(asked ? thanks[rnd.Next(thanks.Length)] : kind[rnd.Next(kind.Length)]); Burst("heart", asked ? 12 : 6);
        }
        // Поцелуй: двойной щелчок или меню. Совёнок тянется навстречу, жмурится, на щёчке остаётся след, а потом целует в ответ.
        bool twice, back2; static readonly string[] kissed = { "Ой!", "Мур... угу!", "Ещё!", "Сов тает...", "Щекотно!" }, kisses = { "Чмок в ответ!", "И тебя чмок!", "Люблю тебя!", "Чмок-чмок!" };
        void Kiss()
        {
            hugged = DateTime.Now; hoping = DateTime.MinValue; Later(); body.Mark = 45; if (act == "sleep") { Say("М-м... чмок...", 3); Burst("heart", 4); return; } if (act == "fly" || act == "hover" || act == "eat" || act == "tea" || act == "game") { Say(kisses[rnd.Next(kisses.Length)]); Burst("heart", 6); return; }
            if (act == "miss") lull = true; back2 = false; Do("kiss"); Say(kissed[rnd.Next(kissed.Length)], 1.4); Burst("heart", 5);
        }
        public static void Smooch() { if (Now != null) Now.Kiss(); }
        // Долго спит один: просыпается в кроватке и тихонько просится на обнимашки. Обняли или нет, потом засыпает дальше.
        DateTime hugged = DateTime.Now, missed; bool lull;
        void Miss() { missed = DateTime.Now; Do("miss"); Say(miss[rnd.Next(miss.Length)], 14); }
        static readonly string[] miss = { "Обнимешь меня?", "Сов соскучился...", "Можно на ручки?", "Обнимашки?" };
        static readonly string[] dream = { "Хр-р... угу...", "М-м-м...", "Сов видит сон...", "Тепло..." }; // гладят спящего: не просыпается
        bool warm; void Wrap() { warm = true; span = Math.Max(span, age + 90); Say("Тепло...", 3); Burst("heart", 4); } // укрыли: спит ещё хотя бы полторы минуты
        static readonly string[] thanks = { "Спасибо! Ещё!", "Как приятно!", "Люблю тебя!", "Вот это да, круть!" }, please = { "Погладь меня?", "Можно погладиться?", "Сов хочет ласки...", "Погладишь?", "Чмокнешь в щёчку?" };
        // Днём, когда человек за компьютером, совёнок изредка сам просит погладить или угостить: примерно раз в час, без звука.
        DateTime askAt = DateTime.Now.AddMinutes(25), hoping; void Later() { askAt = DateTime.Now.AddMinutes(45 + rnd.Next(50)); }
        void Ask() { Later(); hoping = DateTime.Now.AddMinutes(1); bool hungry = rnd.Next(4) == 0 && DateTime.Now - fed > TimeSpan.FromHours(2); Do("wave"); Say(hungry ? (rnd.Next(2) == 0 ? "Хочу бутербродик!" : "Хочу сладенького!") : please[rnd.Next(please.Length)], 12); }
        // Просто болтает: раз в несколько минут, пока человек за компьютером. Одну и ту же фразу подряд не повторяет.
        static readonly string[] chat = { "Что?", "Угу!", "Круть!", "Сов!", "Уху-ху!", "Ты супер!", "Я тут!", "Как дела?", "Попей водички", "Всё получится!", "Красота!", "Хорошо сидим", "Обнимашки?", "Попьём чайок?", "Ого!", "Сов рядом", "Ты молодец!" };
        // Это говорит, только когда смотрит, как человек работает: мышь двигали только что.
        static readonly string[] work = { "Много всего...", "Ого, сколько дел!", "Ты так стараешься!", "Сов смотрит, как ты работаешь", "Трудимся!", "Вот это скорость!", "Не забудь отдохнуть" };
        DateTime talkAt = DateTime.Now.AddMinutes(2); string told;
        void Chat() { talkAt = DateTime.Now.AddMinutes(4 + rnd.Next(6)); string s; string[] from = quiet < 10 && rnd.Next(5) < 3 ? work : chat; do s = from[rnd.Next(from.Length)]; while (s == told); if (rnd.Next(7) == 0 && told != "Что?") s = "Что?"; told = s; Do(s == "Что?" || rnd.Next(2) == 0 ? "tilt" : "wave"); Say(s, 4); }
        // ---- бутербродик ----
        DateTime fed; int snack = 1; void Feed(int what) { snack = what; fed = DateTime.Now; hoping = DateTime.MinValue; Later(); if (act == "hover" || held) return; Do("eat"); if (act == "eat") Say(what > 5 ? "Сладенькое! Ура!" : "Ой, это мне?"); }
        void Eat()
        {
            int n = age < 1.6 ? 0 : Math.Min(5, 1 + (int)((age - 1.6) / 1.1)); body.Snack = n >= 5 ? 0 : snack; if (n == body.Bites) return; body.Bites = n; if (n > 0) Burst("crumb", 7); if (n == 1) Say("Ням-ням!"); else if (n == 3) Say("Вкуснятина!");
        }
        // ---- чаёк ----
        // Пьёт больше минуты: каждые 9 секунд глоток. Если его отвлекли, перенесли или угостили, возвращается и допивает.
        const double Long = 81; double left1; int sips;
        void Brew() { hoping = DateTime.MinValue; Later(); left1 = Long; sips = 0; if (act == "hover" || held) return; Do("tea"); if (act == "tea") Say("Чайок!", 4); }
        void Drink(double dt)
        {
            left1 -= dt; double gone = Long - left1, t = gone % 9; body.Cup = Math.Max(.05, left1 / Long); body.Sip = Soft((t - 5.6) / .7) * Soft((8.4 - t) / .7); int n = (int)((gone + .6) / 9); if (n == sips) return; sips = n; Burst("steam", 3);
            string s = n == 1 ? "Мур... то есть угу!" : n == 3 ? "Вкусный чайок" : n == 5 ? "Хорошо сидим" : n == 7 ? "Тепло стало" : null; if (s != null) Say(s, 3.5); if (n == 4 || n == 8) Burst("heart", 3);
        }
        void Say(string s, double time = 2.4) { body.Say = s; body.SayAge = 0; body.SayFor = time; }
        void Burst(string what, int n) { for (int i = 0; i < n; i++) body.Bits.Add(new OwlBody.Bit { Kind = what, X = (rnd.NextDouble() - .5) * 56, Y = -76 + rnd.NextDouble() * 20, Vx = (rnd.NextDouble() - .5) * 34, Vy = -26 - rnd.NextDouble() * 26, Life = 1.3 + rnd.NextDouble() * .8 }); }

        // ---- приставка ----
        // Её дарят один раз, дальше он и сам иногда садится поиграть.
        DateTime playAt; // когда ему снова захочется поиграть
        bool Bored() { if (!Saver.Set.OwlGame) return false; if (playAt == DateTime.MinValue) playAt = DateTime.Now.AddMinutes(2 + rnd.NextDouble() * 8); if (DateTime.Now < playAt) return false; playAt = DateTime.Now.AddMinutes(8 + rnd.NextDouble() * 22); return true; }
        void Gift() { playAt = DateTime.Now.AddMinutes(8 + rnd.NextDouble() * 22); Saver.Set.OwlGame = true; try { Saver.Save(); } catch (Exception ex) { App.Notify("Подарок совёнка не запомнился", ex.Message); } Do("game"); Say("Приставка! Это мне?!", 4); Burst("heart", 8); }
        int said; static readonly string[] level = { "Пиу-пиу!", "Ещё уровень!", "Почти-почти...", "Есть! Рекорд!", "Ой, упал", "Хочу ещё!" };
        void Play() { if (age < 1) said = 0; int n = (int)(age / 11); if (n == said) return; said = n; Say(level[rnd.Next(level.Length)], 3); if (rnd.Next(2) == 0) Burst("star", 3); }

        // ---- кроватка ----
        bool woke; bool Abed { get { return Bed.Now != null && seat != null && seat.On == Bed.Now.Hwnd; } } // woke: выспался и больше не укладывается, пока не улетит
        Spot Cosy() { if (Bed.Now == null) return null; Rect r = Bed.Now.Bar; return Free(r.Left + r.Width / 2, r.Top) ? new Spot { On = Bed.Now.Hwnd, Dx = r.Width / 2, X = r.Left + r.Width / 2, Y = r.Top } : null; }
        public static void Rest() { if (Now == null || Now.leaving || Now.held || Now.act == "hover") return; Now.left1 = 0; Now.woke = false; Spot s = Now.Abed ? null : Now.Cosy(); if (s == null) Now.Do("sleep"); else { Now.next = null; Now.Fly(s); Now.Say("Баиньки!"); } }
        // Кроватку несут вместе со спящим совёнком: он едет в ней точно, без отставания.
        public static void Ride(Prop p) { if (Now == null || !(p is Bed) || !Now.Abed || Now.Airy || Now.held) return; Rect r = p.Bar; Now.x = r.Left + r.Width / 2; Now.y = r.Top; Now.seat.Dx = r.Width / 2; Now.Put(); }

        // ---- занятия ----
        void Do(string what)
        {
            if (act == "fly" && what != "fly") { next = what; return; } if (what == "sleep") left1 = 0; if (what == "sit" && left1 > 2) what = "tea"; if (what == "sit" && Abed && !woke) what = "sleep"; act = what; age = 0; bitAt = 0; body.Bits.RemoveAll(q => q.Kind == "z"); look = (rnd.NextDouble() - .5) * 2; warm = false;
            span = what == "sit" ? 3 + rnd.NextDouble() * 6 : what == "tea" ? left1 : what == "sleep" ? (Abed ? 120 : 60) + rnd.NextDouble() * 90 : what == "dance" ? 40 + rnd.NextDouble() * 50 : what == "peck" ? 5 : what == "tilt" ? 3.5 : what == "spin" ? 2.6 : what == "glad" ? 2.6 : what == "kiss" ? 4.6 : what == "wow" ? 1.1 : what == "wave" ? 2.2 : what == "ski" ? 3.6 : what == "miss" ? 60 : what == "game" ? 60 + rnd.NextDouble() * 150 : what == "eat" ? 6.6 : 2; if (what == "ski") Slope();
        }
        // На лыжах едет туда, где больше места. На жёрдочке не покатаешься.
        void Slope()
        {
            Rect r; double left, right; if (seat == null || Prop.Of(seat.On) != null) { act = "wave"; span = 2.2; return; } if (seat.On != IntPtr.Zero) { if (!Top1(seat.On, out r)) return; left = seat.Dx; right = r.Width - seat.Dx; } else { r = Area(new Point(x, y - 20)); left = x - r.Left; right = r.Right - x; }
            way = right > left ? 1 : -1; if (Math.Max(left, right) < 140 * K) { act = "wave"; span = 2.2; }
        }
        int way = 1;
        // Размер: колёсиком над совёнком или в меню. Жёрдочка меняется вместе с ним.
        void Resize(double by)
        {
            double v = Math.Round(Math.Max(OwlBody.Least, Math.Min(OwlBody.Most, OwlBody.Size + by)), 2); if (v == OwlBody.Size) return; Saver.Set.OwlSize = v; foreach (Prop q in Prop.All) q.Fit(); body.InvalidateVisual();
            if (keep == null) { keep = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) }; keep.Tick += delegate { keep.Stop(); try { Saver.Save(); } catch (Exception ex) { App.Notify("Размер совёнка не запомнился", ex.Message); } }; } keep.Stop(); keep.Start();
        }
        DispatcherTimer keep; public static void Scale(double by) { if (Now != null) Now.Resize(by); }
        void Dress(int hat) { Saver.Set.OwlHat = hat; body.Hat = OwlBody.Worn(); body.InvalidateVisual(); try { Saver.Save(); } catch (Exception ex) { App.Notify("Наряд совёнка не запомнился", ex.Message); } }
        string next;
        static readonly string[] fun = { "tilt", "tilt", "ski", "ski", "spin", "hop", "wave", "shake", "dance", "peck", "wow", "sleep" };
        void Fly(Spot to)
        {
            seat = to; woke = false; a = new Point(x, y); b = new Point(to.X, to.Y); double way = (b - a).Length; act = "fly"; age = 0; span = leaving ? Math.Max(1.2, Math.Min(6, way / (380 * K))) : Math.Max(1.6, Math.Min(10, way / (190 * K))); Path1(way); loop = !leaving && way > 600 * K && rnd.Next(6) == 0; rest = (Prop.Of(to.On) != null ? 35 : 10) + rnd.NextDouble() * 25; body.Bits.RemoveAll(q => q.Kind == "z");
        }
        // Из случайных дуг берёт ту, на которой его видно всю дорогу: не за краем экрана и не в промежутке между мониторами.
        void Path1(double way)
        {
            int best = int.MaxValue; for (int i = 0; i < 40 && best > 0; i++)
            {
                double calm = 1 - i / 40.0; var m = new Point((a.X + b.X) / 2 + (rnd.NextDouble() - .5) * way * .4, (i < 24 ? Math.Min(a.Y, b.Y) : (a.Y + b.Y) / 2) - (70 + rnd.NextDouble() * 150) * K * calm + (i < 24 ? 0 : (rnd.NextDouble() - .5) * 900 * K)); int bad = 0;
                for (int k = 1; k < 24; k++) { double t = k / 24.0, u = 1 - t; if (!Seen1(u * u * a.X + 2 * u * t * m.X + t * t * b.X, u * u * a.Y + 2 * u * t * m.Y + t * t * b.Y)) bad++; } if (bad < best) { best = bad; mid = m; }
            }
        }
        // Весь ли совёнок на экранах, если лапки в этой точке.
        bool Seen1(double px, double py)
        {
            double s = OwlBody.Size * K; foreach (Point q in new[] { new Point(px - 40 * s, py - 88 * s), new Point(px + 40 * s, py - 88 * s), new Point(px - 40 * s, py - 4 * s), new Point(px + 40 * s, py - 4 * s) }) if (!WF.Screen.AllScreens.Any(z => z.Bounds.Contains((int)q.X, (int)q.Y))) return false; return true;
        }
        double K { get { return VisualTreeHelper.GetDpi(this).DpiScaleX; } }
        static double Soft(double t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }
        static double To(double from, double to, double step) { return from + (to - from) * Math.Min(1, step); }

        void Step(double dt)
        {
            check += dt; if (check > .4) { check = 0; Watch(); } if (hidden && act != "fly") return; // спрятан над фильмом или игрой, но начатый полёт заканчивает
            age += dt; body.Time += dt; body.SayAge += dt; if (body.Say != null && body.SayAge > body.SayFor) body.Say = null; body.Bits.RemoveAll(q => q.Age > q.Life); foreach (var q in body.Bits) { q.Age += dt; q.X += (q.Vx + Math.Sin(q.Age * 5) * 12) * dt; q.Y += q.Vy * dt; }
            if (held) { Native.POINT p; Native.GetCursorPos(out p); if (!hauled && Math.Abs(p.X - took.X) + Math.Abs(p.Y - took.Y) > 6) { hauled = true; act = "held"; body.Say = null; seat = null; } if (hauled) { double was = x; x = p.X; y = p.Y + 62 * K; body.Lean = To(body.Lean, Math.Max(-28, Math.Min(28, (x - was) * -1.6)), .25); } }
            if (Perch.Moving && act != "hover" && !held && !leaving && seat != null && seat.On == Perch.Now.Hwnd) { act = "hover"; age = 0; seat = null; next = null; from1 = new Point(x, y); body.Bits.RemoveAll(q => q.Kind == "z"); Say("Уи-и-и!"); }
            Pose(dt); if (act == "fly") Glide(); else if (act == "hover" && !held) Hover(dt); else if (!held) Live();
            Put(); body.InvalidateVisual(); var pace = TimeSpan.FromMilliseconds(Airy || held || act == "ski" || act == "eat" || body.Bits.Count > 0 && act != "sleep" && act != "dance" && act != "tea" ? 25 : act == "sleep" ? 100 : act == "sit" ? 75 : 40); if (tick.Interval != pace) tick.Interval = pace;
        }
        bool Airy { get { return act == "fly" || act == "hover"; } }
        // Жёрдочку несут: совёнок взлетает и неторопливо кружит там, где сидел, за ней не гонится. Когда её поставят, садится обратно.
        Point from1;
        void Hover(double dt)
        {
            if (!Perch.Moving) { Fly(Home() ?? Pick()); loop = false; return; } double s = OwlBody.Size * K, up = Soft(age / 2); Rect a = Area(new Point(from1.X, from1.Y - 20)); double cx = Math.Max(a.Left + 180 * s, Math.Min(a.Right - 180 * s, from1.X)), cy = Math.Max(a.Top + 145 * s, Math.Min(a.Bottom - 45 * s, from1.Y - 60 * s));
            double tx = from1.X + (cx + Math.Sin(age * .9) * 125 * s - from1.X) * up, ty = from1.Y + (cy + Math.Sin(age * 1.8) * 32 * s - from1.Y) * up, nx = To(x, tx, dt * 5), v = (nx - x) / K; x = nx; y = To(y, ty, dt * 5); body.Lean = To(body.Lean, Math.Max(-22, Math.Min(22, v * 1.8)), .2); body.Turn = To(body.Turn, Math.Max(-1, Math.Min(1, v / 4)), .2);
        }
        void Glide()
        {
            double t = Soft(age / span), u = 1 - t; Rect r; if (seat != null && seat.On != IntPtr.Zero && Top1(seat.On, out r)) b = new Point(r.Left + Math.Min(seat.Dx, Math.Max(20, r.Width - 30)), r.Top); // окно успели подвинуть
            double nx = u * u * a.X + 2 * u * t * mid.X + t * t * b.X, ny = u * u * a.Y + 2 * u * t * mid.Y + t * t * b.Y, v = nx - x; x = nx; y = ny + Math.Sin(age * 3.4) * 6 * K * (1 - Math.Abs(2 * t - 1));
            body.Lean = To(body.Lean, Math.Max(-22, Math.Min(22, v * 1.5 / K)), .2); body.Turn = To(body.Turn, Math.Max(-1, Math.Min(1, v / K / 4)), .2); if (loop && t > .35 && t < .75) body.Lean = Soft((t - .35) / .4) * 360 * Math.Sign(b.X - a.X); else if (loop && t >= .75 && Math.Abs(body.Lean) > 180) body.Lean = 0;
            if (age < span) return; if (leaving) { Close(); return; } x = b.X; y = b.Y; body.Lean = 0; body.Squash = 1; Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); string n = next; next = null; act = "sit"; Do(n ?? "sit"); if (loop) Burst("star", 5);
        }
        // Плавно ведёт все части к позе текущего занятия.
        void Pose(double dt)
        {
            double t = age, s = dt * 9; bool air = Airy || act == "held", nap = act == "sleep" && t > 1.2; body.Grow = To(body.Grow, act == "kiss" && (t < 1 || t > 1.7 && t < 2.4) ? 1.14 : 1, dt * (act == "kiss" ? 1 : 3)); body.Blush = To(body.Blush, act == "kiss" ? 1 : body.Mark > 25 ? .6 : 0, dt * 3); if (body.Mark > 0) body.Mark = Math.Max(0, body.Mark - dt); if (act == "kiss" && t > 1.8 && !back2) { back2 = true; Say(kisses[rnd.Next(kisses.Length)], 2.6); Burst("heart", 12); } body.Squash = To(body.Squash, act == "sit" || act == "tea" || nap ? Math.Sin(body.Time * 2.2) * .12 : act == "eat" && t > 1.6 ? Math.Sin(t * 17) * .16 : 0, s); body.Fly = To(body.Fly, air ? 1 : act == "shake" || act == "glad" && t < .9 ? .75 : 0, s * 1.3); body.Wing = Math.Sin(body.Time * (act == "held" ? 26 : air ? 15 : 24)) * (air ? 1 : .6);
            body.Glad = act == "glad" || act == "kiss" && t > .25 || act == "dance" && t % 2 > 1.4; body.Wow = act == "wow" || act == "held"; body.Music = act == "dance"; body.Hop = act == "hop" || act == "glad" && t < 1.4 ? Math.Abs(Math.Sin(t * 6.5)) * 16 : act == "dance" ? Math.Abs(Math.Sin(t * 5)) * 5 : To(body.Hop, 0, s);
            wink -= dt; if (wink < -.16) wink = 1.6 + rnd.NextDouble() * 4; double lid = act == "sleep" ? Soft(t / 1.4) : act == "tea" && body.Sip > .5 ? 1 : wink < 0 ? 1 : act == "miss" ? .35 : 0; body.Lid = act == "sleep" ? lid : To(body.Lid, lid, dt * 22);
            if (!air) { body.Lean = To(body.Lean, act == "dance" ? Math.Sin(t * 5) * 9 : act == "shake" ? Math.Sin(t * 30) * 4 : act == "ski" ? way * 9 : act == "eat" && t > 1.4 ? 3 * Math.Sin(t * 5.7) : act == "game" ? 3.5 * Math.Sin(t * 2.3) : act == "peck" ? 9 * Math.Max(0, Math.Sin(t * 7)) : 0, s * 1.6); body.Turn = To(body.Turn, act == "sit" ? look * .8 : act == "spin" ? 0 : act == "dance" ? Math.Sin(t * 2.5) * .7 : 0, s * .6); }
            body.Tilt = To(body.Tilt, act == "tilt" ? (look < 0 ? -34 : 34) * Soft(t * 3) * Soft((span - t) * 3) : act == "dance" ? Math.Sin(t * 5 + 1) * 12 : nap ? 9 : 0, s); body.Wave = To(body.Wave, act == "wave" ? .75 + Math.Sin(t * 13) * .22 : act == "miss" && t % 6 < 1.6 ? .6 + Math.Sin(t * 8) * .2 : 0, s * 1.5);
            // Голова делает полный круг, как умеют только совы: лицо уходит за край и появляется с другой стороны.
            if (act == "eat") Eat(); else { body.Snack = 0; body.Bites = 0; } if (act == "tea") Drink(dt); else { body.Cup = 0; body.Sip = 0; } body.Game = act == "game"; if (body.Game) Play(); body.Hug = To(body.Hug, act == "glad" && t > 1.2 || act == "kiss" && t > 2.4 || body.Snack > 0 || body.Cup > 0 || body.Game ? 1 : 0, s); body.Ski = act == "ski"; body.Way = way; body.Plaid = !Abed; body.Tuck = Airy || act == "held" || !Abed && !warm ? 0 : To(body.Tuck, act != "sleep" ? .4 : warm && Abed ? 1.3 : 1, dt * 3); if (act == "ski" && rnd.Next(3) == 0) body.Bits.Add(new OwlBody.Bit { Kind = "snow", X = -way * 26 + rnd.NextDouble() * 8, Y = -4, Vx = -way * (20 + rnd.NextDouble() * 40), Vy = -14 - rnd.NextDouble() * 26, Life = .8 });
            if (act == "spin") body.Back = Soft(t / span); else body.Back = 0;
            Native.GetCursorPos(out mouse); Vector e = act == "game" ? new Vector(Math.Sin(age * 2) * 40 * K, 200 * K) : new Vector(mouse.X - x, mouse.Y - (y - 62 * K)); double far = e.Length; e = far < 1 ? new Vector() : e / far * Math.Min(1, far / (120 * K)); body.Eye = body.Eye + (e - body.Eye) * Math.Min(1, dt * 8);
            bitAt -= dt; if (bitAt <= 0 && act == "tea") { bitAt = .9; body.Bits.Add(new OwlBody.Bit { Kind = "steam", X = (rnd.NextDouble() - .5) * 14, Y = -40 - 13 * body.Sip, Vy = -11, Life = 1.7 }); } if (bitAt <= 0 && (nap || act == "dance")) { bitAt = nap ? 1.5 : .55; body.Bits.Add(new OwlBody.Bit { Kind = nap ? "z" : rnd.Next(2) == 0 ? "♪" : "♫", X = nap ? 24 : (rnd.NextDouble() - .5) * 90, Y = -82, Vx = nap ? 9 : 0, Vy = -20, Life = 2.4 }); }
        }
        void Live()
        {
            if (seat != null && seat.On != IntPtr.Zero) { Rect r; if (!Top1(seat.On, out r)) { Say("Ой!"); Fly(Pick()); return; } double nx = r.Left + Math.Min(seat.Dx, Math.Max(20, r.Width - 30)); if (Math.Abs(nx - x) + Math.Abs(r.Top - y) > 260 * K) { Fly(seat); return; } x = To(x, nx, .5); y = To(y, r.Top, .5); } // сидит на окне и едет вместе с ним
            if (act == "ski" && age > .3) { double go = way * 150 * K * tick.Interval.TotalSeconds; Rect r; if (seat.On != IntPtr.Zero) { if (!Top1(seat.On, out r)) return; double to = seat.Dx + go; if (to < 40 * K || to > r.Width - 40 * K) age = span; else seat.Dx = to; } else { r = Area(new Point(x, y - 20)); if (x + go < r.Left + 50 * K || x + go > r.Right - 50 * K) age = span; else x += go; } }
            rest -= tick.Interval.TotalSeconds; if (age < span) return; if (act == "tea") { left1 = 0; Do("glad"); Say("Спасибо за чайок!", 4); Burst("heart", 9); return; } if (act == "game") { Do("glad"); Say("Победа!"); Burst("star", 9); return; } if (act == "eat") { Do("glad"); Say("Спасибо, круть!"); Burst("heart", 8); return; } if (act == "sit") { if (DateTime.Now >= askAt && quiet < 60) { Ask(); return; } if (DateTime.Now >= talkAt && quiet < 60) { Chat(); return; } if (Bored()) { Do("game"); return; } if (rest <= 0) { Fly(Pick()); return; } string f = quiet > 180 && rnd.Next(2) == 0 ? "sleep" : fun[rnd.Next(fun.Length)]; Spot c = f == "sleep" ? Cosy() : null; if (c != null && Area(new Point(x, y - 20)).Contains(new Point(c.X, c.Y - 20))) Fly(c); else Do(f); } else { if (lull && act == "glad") { lull = false; if (Abed) { Do("sleep"); Say("Теперь сладко спать...", 4); return; } } if (act == "sleep") { if (Abed && !woke && quiet > 120) { span = age + 60; return; } if (Abed && !woke && DateTime.Now - hugged > TimeSpan.FromMinutes(15) && DateTime.Now - missed > TimeSpan.FromMinutes(30)) { Miss(); return; } rest = Math.Min(rest, 4); if (Abed && !woke) { woke = true; Do("wave"); Say(DateTime.Now.Hour >= 5 && DateTime.Now.Hour < 12 ? "Доброе утро!" : "Сов выспался!", 4); return; } } Do("sit"); }
        }
        // Раз в полсекунды: не мешаем ли кому-нибудь.
        void Watch()
        {
            bool busy = Whole(); if (busy && leaving) { Close(); return; } if (busy != hidden) { hidden = busy; Visibility = busy ? Visibility.Hidden : Visibility.Visible; foreach (Prop q in Prop.All) q.Visibility = Visibility; }
            Native.POINT p; Native.GetCursorPos(out p); quiet = p.X == seen.X && p.Y == seen.Y ? quiet + .4 : 0; seen = p; bool ring = App.Opened; if (ring && !ringing && !leaving && !Airy && !held && (new Point(p.X, p.Y) - new Point(x, y - 40 * K)).Length < 330 * K) Fly(Pick()); ringing = ring; // кольцо открылось под ним: уступает место
            Above(); if (++looked % 4 == 0) Meet();
            if (!held && !Airy && seat != null && seat.On != IntPtr.Zero) { Rect r; if (Top1(seat.On, out r) && !Open1(seat.On, r.Left + Math.Min(seat.Dx, Math.Max(20, r.Width - 30)), r.Top)) Fly(Pick()); } // окно закрыли другим
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindow")] static extern IntPtr Next1(IntPtr h, uint how);
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "IsWindowVisible")] static extern bool Shown1(IntPtr h);
        // Другие окна «поверх всех» оказываются выше, когда их трогают. Тогда совёнок с жёрдочкой поднимаются обратно, но меню, подсказки и второй курсор не закрывают.
        void Above()
        {
            if (hidden || !Covered(hwnd) && !Prop.All.Any(q => Covered(q.Hwnd))) return;
            foreach (Prop q in Prop.All) Native.SetWindowPos(q.Hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13);
        }
        static bool Covered(IntPtr me)
        {
            Native.RECT m, r; if (!Native.GetWindowRect(me, out m)) return false; int left = 500; bool over = false;
            for (IntPtr h = Next1(me, 3); h != IntPtr.Zero && left-- > 0; h = Next1(h, 3))
            {
                if (!Shown1(h) || Now != null && h == Now.hwnd || Prop.Of(h) != null || !Native.GetWindowRect(h, out r) || r.L >= m.R || m.L >= r.R || r.T >= m.B || m.T >= r.B || (Native.GetWindowLong(h, -20) & 0x20) != 0) continue;
                var c = new System.Text.StringBuilder(64); Native.GetClassName(h, c, c.Capacity); string n = c.ToString(); if (n == "#32768" || n.StartsWith("tooltips_class")) return false;
                var s = HwndSource.FromHwnd(h); if (s != null && s.RootVisual != null && s.RootVisual.GetType().Name == "PopupRoot") return false; over = true;
            }
            return over;
        }
        Native.POINT seen;
        // Полноэкранная игра, фильм или показ на том же экране, где совёнок.
        bool Whole()
        {
            int s; if (Native.SHQueryUserNotificationState(out s) == 0 && (s == 3 || s == 4)) return true; IntPtr h = Native.GetForegroundWindow(); uint pid; if (h == IntPtr.Zero || Native.GetWindowThreadProcessId(h, out pid) == 0 || pid == me || (Native.GetWindowLong(h, -16) & 0xC00000) == 0xC00000) return false;
            var name = new StringBuilder(60); Native.GetClassName(h, name, 60); string n = name.ToString(); if (n == "Progman" || n == "WorkerW" || n.StartsWith("Shell_") || n.StartsWith("Windows.UI.Core") || n.StartsWith("XamlExplorer") || n.StartsWith("ForegroundStaging")) return false;
            Native.RECT r; if (!Native.GetWindowRect(h, out r)) return false; var m = WF.Screen.FromPoint(new System.Drawing.Point((int)x, (int)y - 20)).Bounds; return r.L <= m.Left && r.T <= m.Top && r.R >= m.Right && r.B >= m.Bottom;
        }
        void Put() { if (hwnd == IntPtr.Zero) return; double k = K; Native.SetWindowPos(hwnd, IntPtr.Zero, (int)Math.Round(x - OwlBody.FootX * k), (int)Math.Round(y - OwlBody.FootY * k), 0, 0, 0x15); }

        // ---- где посидеть ----
        // Видимый верхний край окна. false: окна больше нет, оно свёрнуто или развёрнуто на весь экран.
        static bool Top1(IntPtr h, out Rect r)
        {
            Prop own = Prop.Of(h); if (own != null) { r = own.Bar; return true; } r = Rect.Empty; int cloak; if (!Native.IsWindow(h) || !IsWindowVisible(h) || Native.IsIconic(h) || DwmGetFlag(h, 14, out cloak, 4) == 0 && cloak != 0) return false; Native.RECT q; if (DwmGetWindowAttribute(h, 9, out q, 16) != 0 && !Native.GetWindowRect(h, out q)) return false;
            uint pid; Native.GetWindowThreadProcessId(h, out pid); double pad = 0; if (pid == me) { var src = HwndSource.FromHwnd(h); if (src != null && src.RootVisual is NeoWindow) pad = (NeoFrame.Pad - 6) * VisualTreeHelper.GetDpi(src.RootVisual).DpiScaleX; } // у своих окон прозрачные края
            if (q.R - q.L < 240 + pad * 2 || q.B - q.T < 60) return false; r = new Rect(q.L + pad, q.T + pad, q.R - q.L - 2 * pad, q.B - q.T - 2 * pad); double room = r.Top - Area(r.TopLeft + new Vector(r.Width / 2, 0)).Top, tall = Tall; if (room > tall) return true;
            // Над своим окном места мало: совёнок садится пониже, на шапку, между названием и кнопками.
            if (pad == 0 || tall - room + 1 > 96 * pad / (NeoFrame.Pad - 6) || r.Width < 420) return false; r = new Rect(r.X, r.Y + tall - room + 1, r.Width, r.Height - tall + room - 1); return true;
        }
        static readonly uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        static bool Open1(IntPtr h, double px, double py)
        {
            if (Prop.Of(h) != null) return true; double k = Now == null ? 1 : Now.K * OwlBody.Size; bool self = false;
            // Свечение под лапками видно и ниже края окна. Там, где смотрим на самого совёнка или его вещи, проверяем рядом.
            foreach (Point q in new[] { new Point(0, 14), new Point(0, 14 + 45 * k), new Point(-95 * k, 14), new Point(95 * k, 14) })
            {
                IntPtr top = Native.WindowFromPoint(new Native.POINT { X = (int)(px + q.X), Y = (int)(py + q.Y) }); if (top != IntPtr.Zero) top = GetAncestor(top, 2); if (top == h) return true; if (Now == null || top != Now.hwnd && Prop.Of(top) == null) return false; self = true;
            }
            return self;
        }
        bool Free(double px, double py) { if (!App.Opened) return true; Native.POINT p; Native.GetCursorPos(out p); return (new Point(p.X, p.Y) - new Point(px, py)).Length > (App.RingFixed ? 130 : 330) * K; }
        static double Tall { get { return 95 * OwlBody.Size * (Now == null ? 1 : Now.K); } } // сколько места нужно совёнку над окном
        static bool Mine(IntPtr h) { uint pid; if (Native.GetWindowThreadProcessId(h, out pid) == 0 || pid != me) return false; var s = HwndSource.FromHwnd(h); return s != null && s.RootVisual is NeoWindow; }
        // Открылось новое окошко NeoRing: совёнок скоро прилетит на него посмотреть. Со сна и от чая не срывается.
        int looked; IntPtr guest; HashSet<IntPtr> met;
        void Meet()
        {
            var now = new HashSet<IntPtr>(Spots().Where(q => Mine(q.On)).Select(q => q.On)); if (met != null) foreach (IntPtr h in now) if (!met.Contains(h) && (seat == null || seat.On != h)) { guest = h; rest = Math.Min(rest, 1.5); if (act == "sit") span = Math.Min(span, age + 1.6); } if (met != null) now.UnionWith(met.Where(Native.IsWindow)); met = now;
        }
        List<Spot> Spots()
        {
            var l = new List<Spot>(); IntPtr own = hwnd; EnumWindows(delegate(IntPtr h, IntPtr z) { Rect r; var name = new StringBuilder(60); if (h == own || Prop.Of(h) != null || !Top1(h, out r)) return true; Native.GetClassName(h, name, 60); if (name.ToString() == "Progman" || name.ToString() == "WorkerW" || name.ToString().StartsWith("Shell_")) return true;
                bool cap = Mine(h) && r.Top - Area(r.TopLeft + new Vector(r.Width / 2, 0)).Top < Tall + 2; double a = cap ? Math.Min(230 * K, r.Width * .36) : 40, b = cap ? Math.Max(r.Width - 330 * K, r.Width * .42) : r.Width - 40;
                int from = rnd.Next(16); for (int i = 0; i < 16; i++) { double dx = a + ((from + i * 7) % 16 + rnd.NextDouble()) / 16 * (b - a); if (Open1(h, r.Left + dx, r.Top) && Free(r.Left + dx, r.Top)) { l.Add(new Spot { On = h, Dx = dx, X = r.Left + dx, Y = r.Top }); break; } } return true; }, IntPtr.Zero); return l;
        }
        Spot Ground(double px) { Rect s = Area(new Point(x, y - 20)); return new Spot { X = Math.Max(s.Left + 60, Math.Min(s.Right - 60, px)), Y = s.Bottom - 2 }; }
        Spot Home() { if (Perch.Now == null || Perch.Moving) return null; Rect r = Perch.Now.Bar; return Free(r.Left + r.Width / 2, r.Top) ? new Spot { On = Perch.Now.Hwnd, Dx = r.Width / 2, X = r.Left + r.Width / 2, Y = r.Top } : null; }
        // Чаще всего возвращается на свою жёрдочку. Сам на другой монитор не улетает.
        Spot Pick()
        {
            if (guest != IntPtr.Zero) { IntPtr h = guest; guest = IntPtr.Zero; Rect area = Area(new Point(x, y - 20)); Spot g = Spots().FirstOrDefault(q => q.On == h && area.Contains(new Point(q.X, q.Y))); if (g != null) return g; }
            Spot own = Home(); if (own != null && (seat == null || seat.On != own.On) && rnd.Next(10) < 6) return own;
            Rect s = Area(new Point(x, y - 20)); var l = Spots().Where(q => s.Contains(new Point(q.X, q.Y)) && (seat == null || q.On != seat.On || rnd.Next(4) == 0)).ToList(); if (l.Count > 0 && rnd.Next(10) < 7) return l[rnd.Next(l.Count)]; for (int i = 0; i < 12; i++) { var g = Ground(s.Left + 60 + rnd.NextDouble() * (s.Width - 120)); if (Free(g.X, g.Y)) return g; } return Ground(s.Left + 80);
        }
        // Отпустили после переноски: садится на то, что рядом под лапками.
        Spot Near()
        {
            Rect r; Spot best = null; double far = 170 * K; Spot soft = Cosy(); if (soft != null && (new Point(soft.X, soft.Y) - new Point(x, y)).Length < 110 * K) return soft; Spot own = Home(); if (own != null && (new Point(own.X, own.Y) - new Point(x, y)).Length < far) return own; foreach (Spot q in Spots()) if (Top1(q.On, out r)) { double dx = Math.Max(24, Math.Min(r.Width - 24, x - r.Left)), d = Math.Abs(r.Left + dx - x) + Math.Abs(r.Top - y); if (d < far && Open1(q.On, r.Left + dx, r.Top)) { far = d; best = new Spot { On = q.On, Dx = dx, X = r.Left + dx, Y = r.Top }; } } return best ?? Ground(x);
        }
    }

    // Вещи совёнка на экране: жёрдочка и кроватка. Их переносят мышью, место запоминается.
    abstract class Prop : Window
    {
        public static readonly List<Prop> All = new List<Prop>(); public static Prop Of(IntPtr h) { return h == IntPtr.Zero ? null : All.FirstOrDefault(q => q.Hwnd == h); }
        protected double x, y; protected bool held, moving; Native.POINT took; Point was; public IntPtr Hwnd; readonly FrameworkElement art; readonly double wide, high;
        protected double K { get { return VisualTreeHelper.GetDpi(this).DpiScaleX * OwlBody.Size; } }
        public abstract Rect Bar { get; } // куда совёнок ставит лапки
        protected abstract double Head { get; } // сколько места оставить сверху, чтобы он поместился
        protected abstract Point Place { get; set; }
        protected abstract Point First(Rect a);
        protected abstract void Off();
        protected virtual void More(Action<string, Action> add) { }
        protected static void Keep() { try { Saver.Save(); } catch (Exception ex) { App.Notify("Место для совёнка не запомнилось", ex.Message); } }
        protected Prop(string title, string tip, string off, FrameworkElement look, double w, double h)
        {
            art = look; wide = w; high = h; art.Width = w; art.Height = h; Title = title; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false; ResizeMode = ResizeMode.NoResize; Shape(); WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = 0; Cursor = Cursors.SizeAll; Content = art; ToolTip = tip;
            SourceInitialized += delegate
            {
                Hwnd = new WindowInteropHelper(this).Handle; Native.SetWindowLong(Hwnd, -20, Native.GetWindowLong(Hwnd, -20) | 0x80 | 0x08000000); var a = WF.Screen.PrimaryScreen.WorkingArea; Point p = Place;
                if (!WF.Screen.AllScreens.Any(q => q.WorkingArea.Contains((int)p.X + 60, (int)p.Y + 40)) || p.X == 0 && p.Y == 0) p = First(new Rect(a.X, a.Y, a.Width, a.Height)); x = p.X; y = p.Y; Set();
            };
            All.Add(this); Closed += delegate { All.Remove(this); };
            MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; Owl.Scale(e.Delta > 0 ? .05 : -.05); };
            MouseLeftButtonDown += delegate { Native.GetCursorPos(out took); was = new Point(x, y); moving = false; held = CaptureMouse(); };
            MouseMove += delegate { if (!held) return; Native.POINT p; Native.GetCursorPos(out p); if (Math.Abs(p.X - took.X) + Math.Abs(p.Y - took.Y) > 5) moving = true; Carry(was.X + p.X - took.X, was.Y + p.Y - took.Y); };
            MouseLeftButtonUp += delegate { ReleaseMouseCapture(); }; LostMouseCapture += delegate { if (!held) return; held = false; Place = new Point(x, y); Keep(); };
            MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true; var m = new ContextMenu { PlacementTarget = this }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)];
                Action<string, Action> add = (t, go) => { var i = new MenuItem { Header = t }; i.Click += delegate { go(); }; m.Items.Add(i); }; More(add); add(off, Off); m.IsOpen = true;
            };
        }
        void Shape() { double s = OwlBody.Size; Width = wide * s; Height = high * s; art.LayoutTransform = new ScaleTransform(s, s); }
        // Новый размер: подставка остаётся на том же месте.
        public void Fit() { double w = Width, h = Height, k = VisualTreeHelper.GetDpi(this).DpiScaleX; Shape(); x += (w - Width) * k / 2; y += (h - Height) * k; Set(); Place = new Point(x, y); }
        protected void Carry(double nx, double ny) { var a = WF.Screen.FromPoint(new System.Drawing.Point((int)(nx + wide * K / 2), (int)(ny + high * K / 2))).WorkingArea; x = Math.Max(a.Left - 10, Math.Min(a.Right - wide * K + 10, nx)); y = Math.Max(a.Top + Head * K, Math.Min(a.Bottom - high * K, ny)); Set(); }
        void Set() { Native.SetWindowPos(Hwnd, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y), 0, 0, 0x15); Owl.Ride(this); }
        protected static SolidColorBrush S(byte r, byte g, byte b) { var q = new SolidColorBrush(Color.FromRgb(r, g, b)); q.Freeze(); return q; }
    }

    // Жёрдочка: любимое место совёнка. Пока её несут, он летает сам по себе, а когда поставят, садится обратно.
    class Perch : Prop
    {
        public static Perch Now; const double Wide = 170, High = 104, BarY = 16;
        public override Rect Bar { get { return new Rect(x + 14 * K, y + BarY * K, (Wide - 28) * K, 10 * K); } }
        protected override double Head { get { return 110; } }
        protected override Point Place { get { return new Point(Saver.Set.PerchX, Saver.Set.PerchY); } set { Saver.Set.PerchX = value.X; Saver.Set.PerchY = value.Y; } }
        protected override Point First(Rect a) { return new Point(a.Right - 230 * K, a.Bottom - High * K); } // впервые: в правом нижнем углу
        public static bool Moving { get { return Now != null && Now.held && Now.moving; } } // её сейчас несут
        public static void Want(bool on) { Saver.Set.Perch = on; if (on) Put(); else if (Now != null) Now.Close(); Keep(); }
        public static void Put() { if (Now != null) return; Now = new Perch(); Now.Show(); }
        protected override void Off() { Want(false); }
        Perch() : base("Жёрдочка совёнка NeoRing", "Жёрдочка совёнка. Потяните, чтобы переставить", "Убрать жёрдочку", new Wood(), Wide, High) { Closed += delegate { if (Now == this) Now = null; }; }
        class Wood : FrameworkElement
        {
            protected override void OnRender(DrawingContext d)
            {
                Brush wood = S(0xB9, 0x7C, 0x4E), dark = S(0x7D, 0x4C, 0x2B), light = S(0xDB, 0xA3, 0x72), leaf = S(0x63, 0xC9, 0x8A), pink = S(0xF7, 0xA6, 0xC8); var edge = new Pen(dark, 1.4); double c = Wide / 2;
                d.DrawRoundedRectangle(wood, edge, new Rect(c - 5, BarY + 4, 10, 68), 3, 3); d.DrawLine(new Pen(light, 1.6), new Point(c - 1.5, BarY + 14), new Point(c - 1.5, BarY + 66)); // стойка
                d.DrawRoundedRectangle(wood, edge, new Rect(c - 34, High - 17, 68, 13), 6, 6); d.DrawRoundedRectangle(pink, null, new Rect(c - 27, High - 20, 54, 6), 3, 3); // подставка
                d.DrawRoundedRectangle(wood, edge, new Rect(14, BarY, Wide - 28, 11), 5.5, 5.5); d.DrawLine(new Pen(light, 2), new Point(22, BarY + 3.4), new Point(Wide - 30, BarY + 3.4)); d.DrawEllipse(light, edge, new Point(Wide - 18, BarY + 5.5), 4, 4.6); // перекладина
                foreach (int s in new[] { -1, 1 }) { d.PushTransform(new TranslateTransform(26, BarY + 1)); d.PushTransform(new RotateTransform(s * 38 - 20)); d.DrawEllipse(leaf, new Pen(S(0x3A, 0x92, 0x5E), 1), new Point(0, -7), 3.8, 7); d.Pop(); d.Pop(); }
                for (int i = 0; i < 5; i++) { double w = i * Math.PI * 2 / 5; d.DrawEllipse(pink, null, new Point(Wide - 34 + Math.Cos(w) * 4, BarY + 16 + Math.Sin(w) * 4), 3.2, 3.2); } d.DrawEllipse(S(0xFF, 0xD2, 0x5E), null, new Point(Wide - 34, BarY + 16), 2.6, 2.6);
            }
        }
    }

    // Кроватка: совёнок в ней спит под одеяльцем. Переносят её вместе с ним, он не просыпается.
    class Bed : Prop
    {
        public static Bed Now; const double Wide = 170, High = 130; public const double Lie = 104; // Lie: где у лежащего совёнка лапки
        public override Rect Bar { get { return new Rect(x + 10 * K, y + Lie * K, (Wide - 20) * K, 10 * K); } }
        protected override double Head { get { return 0; } }
        protected override Point Place { get { return new Point(Saver.Set.BedX, Saver.Set.BedY); } set { Saver.Set.BedX = value.X; Saver.Set.BedY = value.Y; } }
        // Впервые: внизу справа, левее жёрдочки, а если место занято ею, в левом углу.
        protected override Point First(Rect a)
        {
            var p = new Point(a.Right - 420 * K, a.Bottom - High * K); if (Perch.Now == null) return p; Rect b = Perch.Now.Bar; b.Inflate(20 * K, 110 * K); return b.IntersectsWith(new Rect(p.X, p.Y, Wide * K, High * K)) ? new Point(a.Left + 60 * K, p.Y) : p;
        }
        public static void Want(bool on) { Saver.Set.Bed = on; if (on) Put(); else if (Now != null) Now.Close(); Keep(); }
        public static void Put() { if (Now != null) return; Now = new Bed(); Now.Show(); }
        protected override void Off() { Want(false); }
        protected override void More(Action<string, Action> add) { add("Сов, не хочешь баиньки?", Owl.Rest); }
        Bed() : base("Кроватка совёнка NeoRing", "Кроватка совёнка. Потяните, чтобы переставить", "Убрать кроватку", new Cot(), Wide, High) { Closed += delegate { if (Now == this) Now = null; }; }

        // Одеяльце. up: 0 ровно застелено, 1 натянуто совёнку до груди. Начало координат там, где лапки.
        public static void Quilt(DrawingContext d, double up)
        {
            double t = -13 - 25 * up; Brush cloth = S(0x7B, 0x6C, 0xD6), dark = S(0x4A, 0x3E, 0x98), sheet = S(0xF4, 0xEE, 0xFF), star = S(0xFF, 0xE0, 0x8A), dot = S(0xA9, 0x9D, 0xEE);
            Func<double, double, Geometry> shape = (top, low) => { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(-75, low), true, true); c.LineTo(new Point(-75, -7), true, true); c.BezierTo(new Point(-74, -13), new Point(-60, -12), new Point(-50, top + 4), true, true); c.BezierTo(new Point(-30, top - 5), new Point(30, top - 5), new Point(50, top + 4), true, true); c.BezierTo(new Point(60, -12), new Point(74, -13), new Point(75, -7), true, true); c.LineTo(new Point(75, low), true, true); c.BezierTo(new Point(40, low + 5), new Point(-40, low + 5), new Point(-75, low), true, true); } g.Freeze(); return g; };
            Geometry all = shape(t, 11); d.DrawGeometry(cloth, new Pen(dark, 1.4), all); d.PushClip(all);
            for (int r = 0; r < 4; r++) for (int i = -3; i <= 3; i++) { var p = new Point(i * 23 + (r % 2 == 0 ? 0 : 11), 5 - r * 12); if (p.Y < t + 13) continue; if ((i + r) % 2 == 0) { d.DrawLine(new Pen(star, 1.6), new Point(p.X - 3, p.Y), new Point(p.X + 3, p.Y)); d.DrawLine(new Pen(star, 1.6), new Point(p.X, p.Y - 3), new Point(p.X, p.Y + 3)); } else d.DrawEllipse(dot, null, p, 1.8, 1.8); }
            var edge = new StreamGeometry(); using (var c = edge.Open()) { c.BeginFigure(new Point(-52, t + 7), false, false); c.BezierTo(new Point(-30, t - 1), new Point(30, t - 1), new Point(52, t + 7), true, true); } d.DrawGeometry(null, new Pen(sheet, 7), edge); d.Pop(); // отогнутый край простынки
        }
        class Cot : FrameworkElement
        {
            protected override void OnRender(DrawingContext d)
            {
                Brush wood = S(0xB9, 0x7C, 0x4E), dark = S(0x7D, 0x4C, 0x2B), light = S(0xDB, 0xA3, 0x72), pink = S(0xF7, 0xA6, 0xC8), white = S(0xF7, 0xF3, 0xFF); var edge = new Pen(dark, 1.4); double c = Wide / 2;
                foreach (int s in new[] { -1, 1 }) { d.DrawRoundedRectangle(wood, edge, new Rect(c + s * 66 - 5, 34, 10, 94), 4, 4); d.DrawEllipse(light, edge, new Point(c + s * 66, 32), 7, 7); } // столбики с шариками
                d.DrawGeometry(wood, edge, Geometry.Parse("M 24,96 L 24,42 C 34,40 38,8 85,8 C 132,8 136,40 146,42 L 146,96 Z")); d.DrawGeometry(null, new Pen(light, 2), Geometry.Parse("M 31,48 C 42,44 46,15 85,15 C 124,15 128,44 139,48")); // спинка
                d.DrawRoundedRectangle(white, new Pen(S(0xC9, 0xBC, 0xE6), 1.2), new Rect(c - 57, 40, 114, 50), 20, 20); d.DrawLine(new Pen(pink, 2), new Point(c - 49, 78), new Point(c - 49, 58)); d.DrawLine(new Pen(pink, 2), new Point(c + 49, 78), new Point(c + 49, 58)); // подушка
                d.DrawRoundedRectangle(white, new Pen(S(0xC9, 0xBC, 0xE6), 1.2), new Rect(c - 72, 86, 144, 26), 7, 7); d.DrawRoundedRectangle(wood, edge, new Rect(c - 74, 108, 148, 12), 4, 4); // матрас и рама
                d.PushTransform(new TranslateTransform(c, Lie)); Quilt(d, 0); d.Pop();
            }
        }
    }
}
