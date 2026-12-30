// Своя обработка дорожек «Студии», без сторонних плагинов: шумоподавление, эквалайзер, смягчение свистящих, компрессор, тепло, эхо и зал.
// Запись на диске не меняется: обработка звучит при игре и попадает в готовую песню.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    // Настройки одной дорожки. Всё от 0 до 1, у низа, середины и верха от -1 до 1. 0: не трогает звук.
    class Dress
    {
        public bool On = true; public double Clean, Low, Bass, Mid, Air, Ess, Press, Warm, Echo, Time = .35, Hall; // Time: секунды между повторами эха
        public bool Any() { return Clean > 0 || Low > 0 || Bass != 0 || Mid != 0 || Air != 0 || Ess > 0 || Press > 0 || Warm > 0 || Echo > 0 || Hall > 0; }
        public bool Works() { return On && Any(); }
        // Сколько секунд звук ещё тянется после конца дорожки.
        public double Tail() { return !On ? 0 : Math.Max(Hall > 0 ? 1 + 2.5 * Hall : 0, Echo > 0 ? Time * 6 : 0); }
        static double In(double v, double least, double most, double spare) { return double.IsNaN(v) ? spare : Math.Max(least, Math.Min(most, v)); }
        public Dress Fit() { Clean = In(Clean, 0, 1, 0); Low = In(Low, 0, 1, 0); Bass = In(Bass, -1, 1, 0); Mid = In(Mid, -1, 1, 0); Air = In(Air, -1, 1, 0); Ess = In(Ess, 0, 1, 0); Press = In(Press, 0, 1, 0); Warm = In(Warm, 0, 1, 0); Echo = In(Echo, 0, 1, 0); Time = In(Time, .08, .8, .35); Hall = In(Hall, 0, 1, 0); return this; }
        public void Take(Dress x) { Clean = x.Clean; Low = x.Low; Bass = x.Bass; Mid = x.Mid; Air = x.Air; Ess = x.Ess; Press = x.Press; Warm = x.Warm; Echo = x.Echo; Time = x.Time; Hall = x.Hall; }
    }

    // Сама обработка: помнит хвосты эха и зала, поэтому у каждой дорожки своя. Run зовёт драйвер звука, поэтому без новой памяти.
    class Rig
    {
        // Фильтр второго порядка на два канала.
        class Cut
        {
            double b0 = 1, b1, b2, a1, a2, l1, l2, r1, r2;
            void Put(double x0, double x1, double x2, double y0, double y1, double y2) { b0 = x0 / y0; b1 = x1 / y0; b2 = x2 / y0; a1 = y1 / y0; a2 = y2 / y0; }
            public void High(double hz, int rate) { double w = 2 * Math.PI * hz / rate, c = Math.Cos(w), s = Math.Sin(w) / 1.414; Put((1 + c) / 2, -1 - c, (1 + c) / 2, 1 + s, -2 * c, 1 - s); }
            public void Under(double hz, int rate) { double w = 2 * Math.PI * hz / rate, c = Math.Cos(w), s = Math.Sin(w) / 1.414; Put((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + s, -2 * c, 1 - s); }
            public void Peak(double hz, double db, int rate) { double a = Math.Pow(10, db / 40), w = 2 * Math.PI * hz / rate, c = Math.Cos(w), s = Math.Sin(w) / 1.6; Put(1 + s * a, -2 * c, 1 - s * a, 1 + s / a, -2 * c, 1 - s / a); }
            // side: 1 низ, -1 верх.
            public void Shelf(double hz, double db, int side, int rate)
            {
                double a = Math.Pow(10, db / 40), w = 2 * Math.PI * hz / rate, c = Math.Cos(w) * side, s = Math.Sin(w) * 1.414 * Math.Sqrt(a), p = a + 1, m = a - 1;
                Put(a * (p - m * c + s), 2 * a * (m - p * c) * side, a * (p - m * c - s), p + m * c + s, -2 * (m + p * c) * side, p + m * c - s);
            }
            public double L(double x) { double y = b0 * x + l1; l1 = b1 * x - a1 * y + l2; l2 = b2 * x - a2 * y; return y; }
            public double R(double x) { double y = b0 * x + r1; r1 = b1 * x - a1 * y + r2; r2 = b2 * x - a2 * y; return y; }
            public void Zero() { l1 = l2 = r1 = r2 = 0; }
        }
        class Comb { public readonly float[] D; int i; double low; public Comb(int n) { D = new float[n]; } public double Do(double x, double back) { double y = D[i]; low = y * .7 + low * .3; D[i] = (float)(x + low * back); if (++i == D.Length) i = 0; return y; } public void Zero() { Array.Clear(D, 0, D.Length); low = 0; } }
        class Pass { public readonly float[] D; int i; public Pass(int n) { D = new float[n]; } public double Do(double x) { double y = D[i]; D[i] = (float)(x + y * .5); if (++i == D.Length) i = 0; return y - x; } public void Zero() { Array.Clear(D, 0, D.Length); } }

        public readonly float[] L = new float[Mixer.Most], R = new float[Mixer.Most]; public readonly int Rate; public int Known; /* по скольким записям узнан шум */ long next = -1; readonly Hush hush;
        readonly Cut low = new Cut(), bass = new Cut(), mid = new Cut(), air = new Cut(), ess = new Cut(); readonly float[] el, er; int eat; double etime, el1, er1, nowEcho, nowHall, sharp, full, level, held = 1;
        readonly Comb[] cl, cr; readonly Pass[] pl, pr; double hLow, hBass, hMid, hAir; readonly double[] now = new double[6]; bool first = true; public bool Ease; /* включили на ходу: начать с ровного звука */ // now: к чему звук уже пришёл
        // Ползунок двигают на ходу: звук идёт к новому значению мелкими шагами, без щелчков.
        const int Step = 16; bool moving; double Slow(int i, double v, double k) { double x = now[i] + (v - now[i]) * k; if (first || Math.Abs(v - x) < .0005) x = v; if (x != v) moving = true; return now[i] = x; }
        static readonly int[] Combs = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 }, Passes = { 556, 441, 341, 225 };
        public Rig(int rate)
        {
            Rate = rate; hush = new Hush(rate); el = new float[rate + 8]; er = new float[rate + 8]; double k = rate / 44100.0; cl = Combs.Select(n => new Comb((int)(n * k))).ToArray(); cr = Combs.Select(n => new Comb((int)((n + 23) * k))).ToArray(); pl = Passes.Select(n => new Pass((int)(n * k))).ToArray(); pr = Passes.Select(n => new Pass((int)((n + 23) * k))).ToArray(); ess.Under(5200, rate);
            var all = new Dress { Clean = .5, Low = .5, Bass = .1, Mid = .1, Air = .1, Ess = .5, Press = .5, Warm = .5, Echo = .5, Hall = .5 }; L[0] = R[0] = .01f; Run(256, all); hush = new Hush(rate); Zero(); // первый вызов долгий, пусть он будет до звука
        }
        void Zero() { first = true; foreach (Cut c in new[] { low, bass, mid, air, ess }) c.Zero(); foreach (Comb c in cl) c.Zero(); foreach (Comb c in cr) c.Zero(); foreach (Pass c in pl) c.Zero(); foreach (Pass c in pr) c.Zero(); Array.Clear(el, 0, el.Length); Array.Clear(er, 0, er.Length); el1 = er1 = nowEcho = nowHall = sharp = full = level = 0; held = 1; etime = 0; Array.Clear(L, 0, L.Length); Array.Clear(R, 0, R.Length); }

        // Берёт дорожку с места at и кладёт готовый звук в L и R. Шумоподавление опаздывает на Hush.Lag, поэтому дорожка читается вперёд.
        public void Take(Lane q, Chain fx, long at, int n, bool patient, Dress d)
        {
            int ahead = d.Clean > 0 ? Hush.Lag : 0; if (next != at) { Zero(); if (Ease) { Ease = first = false; Array.Clear(now, 0, now.Length); } if (ahead > 0) { Source(q, fx, at, ahead, patient); Calm(ahead, d); } } next = at + n; Source(q, fx, at + ahead, n, patient); Run(n, d);
        }
        // Узнать шум заранее: самые тихие полсекунды записи, а не её начало, где человек уже может петь.
        public void Learn(Lane q)
        {
            int need = Math.Max(1, Rate / 2 / Clip.Cell); double best = double.MaxValue; long from = -1; foreach (Piece p in q.P) { float[] m = p.C.Peaks; if (m == null) continue; int a = (int)((p.From - p.C.Start + Clip.Cell - 1) / Clip.Cell) + 4, b = Math.Min(m.Length, (int)((p.To - p.C.Start) / Clip.Cell)) - 4; for (int i = a; i + need <= b; i += 4) { double top = 0; for (int k = i; k < i + need && top < best; k++) top = m[k] < 1e-6 ? double.MaxValue : Math.Max(top, m[k]); if (top < best) { best = top; from = p.C.Start + (long)i * Clip.Cell; } } }
            if (from < 0) return; var one = new Dress { Clean = .5 }; for (int k = 0; k < need; k++) { Mixer.Raw(q, from + k * Clip.Cell, L, R, Clip.Cell); Calm(Clip.Cell, one); }
        }
        void Source(Lane q, Chain fx, long at, int n, bool patient) { if (fx.Take(q, at, n, patient)) { Array.Copy(fx.L, L, n); Array.Copy(fx.R, R, n); fx.Leave(); } else Mixer.Raw(q, at, L, R, n); }
        // Полная тишина между записями не шум: по ней учиться нельзя.
        void Calm(int n, Dress d) { bool still = true; for (int i = 0; i < n && still; i++) still = L[i] == 0 && R[i] == 0; if (!still) hush.Run(L, R, n, true, d.Clean > 0 ? (float)d.Clean : -1); }
        void Run(int n, Dress d)
        {
            double Low1 = 0, bass1 = 0, mid1 = 0, air1 = 0, ess1 = d.Ess, press = 0, warm = 0, echo = d.Echo, hall = d.Hall, time = d.Time * Rate; Calm(n, d);
            double fast = 1 - Math.Exp(-1 / (.0008 * Rate)), slow = 1 - Math.Exp(-1 / (.06 * Rate)), grab = 1 - Math.Exp(-1 / (.006 * Rate)), free = 1 - Math.Exp(-1 / (.12 * Rate));
            double k0 = 1 - Math.Exp(-Step / (.02 * Rate)), bar = 0, ratio = 0, lift = 1, drive = 1, tame = 1, back = .74 + .2 * hall, step1 = (echo * .55 - nowEcho) / n, step2 = (hall * 1.8 - nowHall) / n; bool rings = echo > 0 || nowEcho > 0, room = hall > 0 || nowHall > 0; if (etime == 0) etime = time;
            for (int i = 0; i < n; i++)
            {
                if (i == 0 || moving && i % Step == 0)
                {
                    moving = false; Low1 = Slow(0, d.Low, k0); bass1 = Slow(1, d.Bass, k0); mid1 = Slow(2, d.Mid, k0); air1 = Slow(3, d.Air, k0); press = Slow(4, d.Press, k0); warm = Slow(5, d.Warm, k0); first = false;
                    if (Low1 != hLow) { hLow = Low1; low.High(Low1 < .05 ? 4 + 880 * Low1 : 40 + 160 * Low1, Rate); if (Low1 == 0) low.Zero(); } if (bass1 != hBass) { hBass = bass1; bass.Shelf(160, bass1 * 9, 1, Rate); if (bass1 == 0) bass.Zero(); } if (mid1 != hMid) { hMid = mid1; mid.Peak(1500, mid1 * 9, Rate); if (mid1 == 0) mid.Zero(); } if (air1 != hAir) { hAir = air1; air.Shelf(7500, air1 * 9, -1, Rate); if (air1 == 0) air.Zero(); }
                    double p1 = Math.Min(1, press * 20); bar = -10 - 22 * press; ratio = (1 - 1 / (1.5 + 3.5 * press)) * p1; lift = Math.Pow(10, -bar * ratio * .62 / 20); drive = 1 + 5 * warm; tame = Math.Pow(drive, -.72); // самое начало хода появляется плавно, а не сразу
                }
                double x = L[i], y = R[i]; if (Low1 > 0) { x = low.L(x); y = low.R(y); } if (bass1 != 0) { x = bass.L(x); y = bass.R(y); } if (mid1 != 0) { x = mid.L(x); y = mid.R(y); } if (air1 != 0) { x = air.L(x); y = air.R(y); }
                if (ess1 > 0) { double u = ess.L(x), v = ess.R(y), p = x - u, q = y - v, m = Math.Max(Math.Abs(p), Math.Abs(q)), w = Math.Max(Math.Abs(x), Math.Abs(y)); sharp += (m - sharp) * (m > sharp ? fast : slow); full += (w - full) * (w > full ? fast : slow); double over = sharp / (full + 1e-6) - (.6 - .3 * ess1); double g = over > 0 ? Math.Max(1 - .85 * ess1, 1 - over * 3 * ess1) : 1; held += (g - held) * (g < held ? fast * 4 / 5 : slow); x = u + p * held; y = v + q * held; }
                if (press > 0) { double m = Math.Max(Math.Abs(x), Math.Abs(y)); level += (m - level) * (m > level ? grab : free); double db = 20 * Math.Log10(level + 1e-9) - bar, g = lift * (db > 0 ? Math.Pow(10, -db * ratio / 20) : 1); x *= g; y *= g; }
                if (warm > 0) { x = Math.Tanh(x * drive) * tame; y = Math.Tanh(y * drive) * tame; }
                double a = x, b = y;
                if (rings)
                {
                    etime += (time - etime) * .0002; double at = eat - etime; if (at < 0) at += el.Length; int k = (int)at, k2 = k + 1 == el.Length ? 0 : k + 1; double f = at - k, p = el[k] * (1 - f) + el[k2] * f, q = er[k] * (1 - f) + er[k2] * f; el1 += (p - el1) * .35; er1 += (q - er1) * .35;
                    el[eat] = (float)(x + er1 * .42); er[eat] = (float)(y + el1 * .42); if (++eat == el.Length) eat = 0; nowEcho += step1; a += p * nowEcho; b += q * nowEcho;
                }
                if (room) { double s = (x + y) * .015 + 1e-15, p = 0, q = 0; for (int k = 0; k < 8; k++) { p += cl[k].Do(s, back); q += cr[k].Do(s, back); } for (int k = 0; k < 4; k++) { p = pl[k].Do(p); q = pr[k].Do(q); } nowHall += step2; a += p * nowHall; b += q * nowHall; }
                L[i] = Math.Abs(a) < 16 ? (float)a : 0; R[i] = Math.Abs(b) < 16 ? (float)b : 0;
            }
            nowEcho = echo * .55; nowHall = hall * 1.8;
        }
    }

    // Окно обработки одной дорожки.
    class DressWindow : NeoWindow
    {
        static readonly KeyValuePair<string, Dress>[] Sets = {
            new KeyValuePair<string, Dress>("Чистый голос", new Dress { Clean = .4, Low = .3, Mid = .15, Air = .25, Ess = .4, Press = .4, Hall = .12 }), new KeyValuePair<string, Dress>("Тёплый голос", new Dress { Clean = .3, Low = .2, Bass = .2, Air = .1, Ess = .35, Press = .45, Warm = .35, Hall = .18 }),
            new KeyValuePair<string, Dress>("Рэп", new Dress { Clean = .4, Low = .35, Mid = .25, Air = .3, Ess = .45, Press = .7, Warm = .25 }), new KeyValuePair<string, Dress>("Гитара", new Dress { Low = .2, Mid = .1, Air = .2, Press = .3, Warm = .15, Hall = .2 }),
            new KeyValuePair<string, Dress>("Большой зал", new Dress { Low = .25, Air = .15, Ess = .3, Press = .3, Hall = .6 }), new KeyValuePair<string, Dress>("Эхо", new Dress { Low = .25, Ess = .3, Press = .3, Echo = .5, Time = .38, Hall = .15 }) };
        readonly Dress d; readonly Action changed; readonly List<Action> fresh = new List<Action>(); bool filling; readonly CheckBox on = new CheckBox { Content = "Обработка включена", Foreground = Brushes.White, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        public readonly Track T;
        public DressWindow(Track t, Action changed, Action plugin) : base("Обработка: " + t.Name, true)
        {
            T = t; d = t.Dress; this.changed = changed; Width = 560; Height = 690; MinWidth = 440; MinHeight = 320; WindowStartupLocation = WindowStartupLocation.CenterOwner; var all = new StackPanel(); var sets = new WrapPanel();
            foreach (var x in Sets) { var p = x; var b = new Button { Content = p.Key, Margin = new Thickness(0, 0, 8, 8), Height = 32, Focusable = false }; b.Click += delegate { d.Take(p.Value); d.On = true; Fresh(); changed(); }; sets.Children.Add(b); }
            var none = new Button { Content = "Сбросить всё", Margin = new Thickness(0, 0, 8, 8), Height = 32, Focusable = false }; none.Click += delegate { d.Take(new Dress()); Fresh(); changed(); }; sets.Children.Add(none);
            on.ToolTip = "Выключите и включите во время игры, чтобы сравнить: как записано и как стало"; on.Click += delegate { d.On = on.IsChecked == true; changed(); }; var top = new DockPanel { Margin = new Thickness(0, 4, 0, 8) }; var plug = new Button { Content = "VST", Height = 32, Focusable = false, ToolTip = "Плагины этой дорожки. Они срабатывают раньше этой обработки" }; plug.Click += delegate { plugin(); }; DockPanel.SetDock(plug, Dock.Right); top.Children.Add(plug); top.Children.Add(on);
            all.Children.Add(sets); all.Children.Add(top); Func<double, string> per = v => Math.Round(v * 100) + "%", db = v => (v > 0 ? "+" : "") + Math.Round(v * 9, 1) + " дБ";
            var list = new StackPanel(); Action<string, string, double, double, double, Func<double, string>, Func<double>, Action<double>> add = (name, tip, least, most, usual, show, get, put) => list.Children.Add(Line(name, tip, least, most, usual, show, get, put));
            add("Шумоподавление", "убирает ровный шум и гул", 0, 1, 0, per, () => d.Clean, v => d.Clean = v); add("Срез гула", "убирает низкий гул и удары по микрофону", 0, 1, 0, per, () => d.Low, v => d.Low = v); add("Низ", "плотность и бас", -1, 1, 0, db, () => d.Bass, v => d.Bass = v); add("Середина", "разборчивость слов", -1, 1, 0, db, () => d.Mid, v => d.Mid = v); add("Верх", "воздух и звонкость", -1, 1, 0, db, () => d.Air, v => d.Air = v);
            add("Мягкие «с» и «ш»", "приглушает свистящие звуки", 0, 1, 0, per, () => d.Ess, v => d.Ess = v); add("Компрессор", "выравнивает тихое и громкое", 0, 1, 0, per, () => d.Press, v => d.Press = v); add("Тепло", "лёгкая ламповая окраска", 0, 1, 0, per, () => d.Warm, v => d.Warm = v); add("Эхо", "повторы голоса", 0, 1, 0, per, () => d.Echo, v => d.Echo = v); add("Пауза эха", "время между повторами", .08, .8, .35, v => Math.Round(v * 1000) + " мс", () => d.Time, v => d.Time = v); add("Зал", "звук как в большом помещении", 0, 1, 0, per, () => d.Hall, v => d.Hall = v);
            all.Children.Add(list); Body = new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 8, 0) }; Fresh();
        }
        void Fresh() { filling = true; on.IsChecked = d.On; foreach (Action a in fresh) a(); filling = false; }
        FrameworkElement Line(string name, string tip, double least, double most, double usual, Func<double, string> show, Func<double> get, Action<double> put)
        {
            var s = new Slider { Minimum = least, Maximum = most, SmallChange = .01, LargeChange = .05, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) }; AutomationProperties.SetName(s, name); var num = new TextBlock { Width = 62, FontSize = 13, Foreground = Brushes.White, Background = Brushes.Transparent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right, ToolTip = "Двойной щелчок: вернуть обычное" };
            var words = new TextBlock { Width = 200, FontSize = 14, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }; words.Inlines.Add(name); words.Inlines.Add(new System.Windows.Documents.LineBreak()); words.Inlines.Add(new System.Windows.Documents.Run(tip) { FontSize = 12, Foreground = new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)) });
            s.ValueChanged += delegate { num.Text = show(s.Value); if (filling) return; put(Math.Abs(s.Value) < .004 ? 0 : s.Value); changed(); }; num.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (e.ClickCount == 2) s.Value = usual; }; fresh.Add(delegate { s.Value = get(); num.Text = show(s.Value); });
            var p = new DockPanel { Margin = new Thickness(0, 4, 0, 4), Tag = Isles.Fixed }; DockPanel.SetDock(words, Dock.Left); DockPanel.SetDock(num, Dock.Right); p.Children.Add(words); p.Children.Add(num); p.Children.Add(s); return p;
        }
    }
}
