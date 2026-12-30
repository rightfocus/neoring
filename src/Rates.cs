// График курса в окне «Криптовалюты» и метки: какой курс, на какой бирже и когда был. Метки лежат в Crypto.json и записью «Курсы криптовалют» в общей памяти.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    class RateMark { public string Coin = "", Market = "", Note = ""; public double Price; public long At; } // At: миллисекунды UTC
    class RateShape { public string Coin = "", Kind = "level"; public double P1, P2; public long At1, At2; } // нарисовано на графике: level это уровень цены P1, line это линия через две точки
    class RatePoint { public DateTime At; public double Price; } // время местное
    class RateLine { public string Title; public bool Second; public List<RatePoint> P = new List<RatePoint>(); }
    class RateSpan { public string Id, Name, Binance, Htx; public int Count; public TimeSpan Long; public int Step; public string StepB, StepH; } // Step: через сколько минут сравниваются цены двух бирж

    static class Rates
    {
        public const int Most = 1000; public const string Note = "Курсы криптовалют.txt"; static readonly DateTime Zero = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static readonly RateSpan[] Spans =
        {
            new RateSpan { Id = "hour", Name = "Час", Binance = "1m", Htx = "1min", Count = 60, Long = TimeSpan.FromHours(1), Step = 1, StepB = "1m", StepH = "1min" }, new RateSpan { Id = "day", Name = "Сутки", Binance = "5m", Htx = "5min", Count = 288, Long = TimeSpan.FromDays(1), Step = 1, StepB = "1m", StepH = "1min" },
            new RateSpan { Id = "week", Name = "Неделя", Binance = "1h", Htx = "60min", Count = 168, Long = TimeSpan.FromDays(7), Step = 15, StepB = "15m", StepH = "15min" }, new RateSpan { Id = "month", Name = "Месяц", Binance = "4h", Htx = "4hour", Count = 180, Long = TimeSpan.FromDays(30), Step = 60, StepB = "1h", StepH = "60min" },
            new RateSpan { Id = "year", Name = "Год", Binance = "1d", Htx = "1day", Count = 365, Long = TimeSpan.FromDays(365), Step = 1440, StepB = "1d", StepH = "1day" }
        };
        public static RateSpan Span(string id) { return Spans.FirstOrDefault(s => s.Id == id) ?? Spans[1]; }
        public static DateTime Local(double ms) { return Zero.AddMilliseconds(ms).ToLocalTime(); }
        public static long Ms(DateTime t) { return (long)(t.ToUniversalTime() - Zero).TotalMilliseconds; }
        public static string Say(double v, double step) { int n = step <= 0 ? 2 : Math.Max(0, Math.Min(10, (int)Math.Ceiling(-Math.Log10(step) - 1e-9))); return "$" + v.ToString("N" + n, Saver.Ru); }
        public static string Line(RateMark m) { return Local(m.At).ToString("dd.MM.yyyy HH:mm") + "  " + m.Coin + "  " + Crypto.Say(m.Price) + "  " + m.Market + (m.Note.Length > 0 ? "  " + m.Note : ""); }
        // Запись в памяти человек может дописывать сам, поэтому меняются только строки меток.
        static void Text(string was, string now)
        {
            string f = Path.Combine(MemoryStore.Dir, Note); if (!File.Exists(f)) { if (now == null) return; Directory.CreateDirectory(MemoryStore.Dir); File.WriteAllText(f, "Курсы криптовалют: мои метки\r\n" + now + "\r\n", new UTF8Encoding(false)); return; }
            var l = File.ReadAllText(f, Encoding.UTF8).Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList(); int i = was == null ? -1 : l.IndexOf(was); if (i >= 0) { if (now == null) l.RemoveAt(i); else l[i] = now; } else if (now != null) l.Add(now); else return; MemoryStore.SetText(f, string.Join("\r\n", l) + "\r\n");
        }
        public static void Add(IEnumerable<RateMark> l) { foreach (RateMark m in l) { if (Crypto.Set.Marks.Count >= Most) throw new InvalidOperationException("Меток уже " + Most + ", удалите лишние"); Crypto.Set.Marks.Add(m); Crypto.Save(); Text(null, Line(m)); } }
        public static void Remove(RateMark m) { Crypto.Set.Marks.Remove(m); Crypto.Save(); Text(Line(m), null); }
        public static void Rename(RateMark m, string note) { string was = Line(m); m.Note = note; Crypto.Save(); Text(was, Line(m)); }
    }

    // Колёсико меняет масштаб, зажатая левая кнопка двигает, двойной щелчок показывает всё. Пульт с телефона делает то же: джойстик двигает мышь, крутилка на нём это колёсико.
    // Tool: move, level, line или ruler. Правая кнопка мыши на линии убирает её. Наведите курсор: время и цена в этой точке. Кружки: сохранённые метки.
    class RateChart : FrameworkElement
    {
        static Brush B(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Hue.Argb(a, r, g, b)); x.Freeze(); return x; } static Pen P(Brush b, double w, bool dash = false) { var p = new Pen(b, w) { LineJoin = PenLineJoin.Round, DashStyle = dash ? new DashStyle(new double[] { 3, 2 }, 0) : DashStyles.Solid }; p.Freeze(); return p; }
        public static readonly Brush One = B(255, 0x22, 0xE6, 0xFF), Two = B(255, 0xFF, 0x3D, 0xA8); static readonly Brush Dim = B(255, 0x8F, 0xB4, 0xC8), Tip = B(0xF0, 0x0A, 0x22, 0x30), Back = B(1, 0, 0, 0); static readonly Pen Grid1 = P(B(0x2A, 0x8F, 0xB4, 0xC8), 1), Cross = P(B(0x90, 0x8F, 0xB4, 0xC8), 1), P1 = P(One, 2), P2 = P(Two, 2, true), Ring1 = P(Brushes.White, 2);
        static readonly Typeface Face = new Typeface("Bahnschrift"); const double Foot = 24, Top = 10; public List<RateLine> Lines = new List<RateLine>(); public List<RateMark> Marks = new List<RateMark>(); public string Empty = ""; public DateTime From, Till; Point? mouse;
        public List<RateShape> Shapes = new List<RateShape>(); public string Coin = "", Tool = "move"; public Action Drawn; DateTime a, b; bool near1; double L0, R0, Lo, Hi, H0; Point? grab; DateTime grabA; RateShape fresh; // a..b: что сейчас видно, near1: видна только часть
        static readonly Pen Level = P(B(255, 0xFF, 0xD1, 0x66), 1.6), Rule = P(B(255, 0xB9, 0x8C, 0xFF), 1.6); static readonly Brush Gold = B(255, 0xFF, 0xD1, 0x66), Lilac = B(0x22, 0xB9, 0x8C, 0xFF);
        public bool Near { get { return near1; } } public DateTime SeenFrom { get { return b > a ? a : From; } } public DateTime SeenTill { get { return b > a ? b : Till; } }
        public bool Look(DateTime x, DateTime y) { if (y <= From || x >= Till || Lines.Count == 0) return false; if (x < From) x = From; if (y > Till) y = Till; double least = (Till - From).TotalSeconds / 60, sec = Math.Max(least, (y - x).TotalSeconds); a = x; b = a.AddSeconds(sec); Fit(sec); near1 = sec < (Till - From).TotalSeconds * .999; InvalidateVisual(); return true; }
        // Новые данные. same: та же монета и тот же срок, тогда приближение остаётся.
        public void Range(DateTime from, DateTime till, bool same)
        {
            bool edge = near1 && b >= Till; TimeSpan long1 = b - a; From = from; Till = till; if (!same || !near1) { near1 = false; a = from; b = till; } else { if (edge || b > till) { b = till; a = b - long1; } if (a < from) { a = from; b = a + long1; } if (b > till) b = till; } if (!same) fresh = null;
        }
        public void Whole() { near1 = false; a = From; b = Till; InvalidateVisual(); }
        public void Zoom(double k, double x)
        {
            if (Lines.Count == 0 || R0 <= L0) return; double all = (Till - From).TotalSeconds, was = (b - a).TotalSeconds, now = Math.Max(all / 60, Math.Min(all, was * k)), part = Math.Max(0, Math.Min(1, (x - L0) / (R0 - L0))); a = a.AddSeconds((was - now) * part); b = a.AddSeconds(now); Fit(now); near1 = now < all * .999; if (!near1) Whole(); InvalidateVisual();
        }
        void Fit(double sec) { if (a < From) a = From; b = a.AddSeconds(sec); if (b > Till) { b = Till; a = b.AddSeconds(-sec); } }
        DateTime TimeAt(double x) { return a.AddSeconds((b - a).TotalSeconds * (x - L0) / Math.Max(1, R0 - L0)); } double PriceAt(double y) { return Hi - (Hi - Lo) * (y - Top) / Math.Max(1, H0 - Top); }
        double XOf(DateTime t) { return L0 + (R0 - L0) * (t - a).TotalSeconds / Math.Max(1, (b - a).TotalSeconds); } double YOf(double v) { return Top + (H0 - Top) * (Hi - v) / (Hi - Lo); }
        void Down(Point p)
        {
            if (Lines.Count == 0 || R0 <= L0) return; if (Tool == "move") { grab = p; grabA = a; return; } double v = PriceAt(p.Y); if (v <= 0) return; fresh = new RateShape { Coin = Coin, Kind = Tool, P1 = v, P2 = v, At1 = Rates.Ms(TimeAt(p.X)) }; fresh.At2 = fresh.At1; InvalidateVisual();
        }
        void Drag(Point p)
        {
            if (grab.HasValue) { double sec = (b - a).TotalSeconds; a = grabA.AddSeconds(-(p.X - grab.Value.X) / Math.Max(1, R0 - L0) * sec); Fit(sec); } else if (fresh != null && drawing) { double v = PriceAt(Math.Max(Top, Math.Min(H0, p.Y))); if (v <= 0) return; if (fresh.Kind == "level") fresh.P1 = v; fresh.P2 = v; fresh.At2 = Rates.Ms(TimeAt(Math.Max(L0, Math.Min(R0, p.X)))); }
        }
        // Линейка только показывает разницу и исчезает со следующим нажатием, остальное сохраняется.
        void Up() { grab = null; if (fresh == null || !drawing) return; drawing = false; if (fresh.Kind == "ruler") return; RateShape s = fresh; fresh = null; if (s.Kind == "line" && Math.Abs(XOf(Rates.Local(s.At1)) - XOf(Rates.Local(s.At2))) < 6) { InvalidateVisual(); return; } Shapes.Add(s); if (Drawn != null) Drawn(); InvalidateVisual(); }
        bool drawing;
        void Erase(Point p)
        {
            RateShape hit = Shapes.Where(s => Off(s, p) < 7).OrderBy(s => Off(s, p)).FirstOrDefault(); fresh = null; if (hit != null) { Shapes.Remove(hit); if (Drawn != null) Drawn(); } InvalidateVisual();
        }
        double Off(RateShape s, Point p) { if (s.Kind == "level") return Math.Abs(YOf(s.P1) - p.Y); Point u = At(s, true), v = At(s, false); Vector d = v - u, q = p - u; double t = d.LengthSquared < 1 ? 0 : Math.Max(0, Math.Min(1, (q.X * d.X + q.Y * d.Y) / d.LengthSquared)); return (q - d * t).Length; }
        Point At(RateShape s, bool first) { return new Point(XOf(Rates.Local(first ? s.At1 : s.At2)), YOf(first ? s.P1 : s.P2)); }
        public RateChart() { Height = 230; ClipToBounds = true; Focusable = false; MouseMove += delegate(object s, MouseEventArgs e) { mouse = e.GetPosition(this); if (IsMouseCaptured) Drag(mouse.Value); InvalidateVisual(); }; Tag = Isles.Fixed;
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (e.ClickCount == 2 && Tool == "move") { Whole(); return; } drawing = Tool != "move"; fresh = null; Down(e.GetPosition(this)); CaptureMouse(); }; MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ReleaseMouseCapture(); }; LostMouseCapture += delegate { Up(); };
            MouseRightButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Erase(e.GetPosition(this)); }; MouseWheel += delegate(object s, MouseWheelEventArgs e) { if (Keyboard.Modifiers != ModifierKeys.None || Lines.Count == 0) return; e.Handled = true; Zoom(Math.Pow(1.2, -e.Delta / 120.0), e.GetPosition(this).X); };
            MouseLeave += delegate { mouse = null; InvalidateVisual(); }; }
        static FormattedText T(string s, Brush b, double size = 12) { return new FormattedText(s, Saver.Ru, FlowDirection.LeftToRight, Face, size, b); }
        public static double Step(double range, int parts) { double x = range / parts, p = Math.Pow(10, Math.Floor(Math.Log10(x))), k = x / p; return p * (k <= 1 ? 1 : k <= 2 ? 2 : k <= 5 ? 5 : 10); }
        string When(DateTime t, bool full) { double d = (b - a).TotalDays; return t.ToString(full ? d > 60 ? "d MMMM yyyy" : "dd.MM HH:mm" : d <= 1.01 ? "HH:mm" : d <= 60 ? "dd.MM" : "MMM yy", Saver.Ru); }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight - Foot; d.DrawRectangle(Back, null, new Rect(0, 0, ActualWidth, ActualHeight)); if (b <= a) { a = From; b = Till; } var all = Lines.SelectMany(l => l.P).ToList(); if (near1) { var some = all.Where(p => p.At >= a && p.At <= b).ToList(); if (some.Count > 1) all = some; } if (all.Count < 2 || w < 120) { var t = T(Empty, Dim, 14); d.DrawText(t, new Point(Math.Max(0, (w - t.Width) / 2), h / 2)); return; }
            var marks = Marks.Where(m => { DateTime t = Rates.Local(m.At); return t >= a && t <= b && Lines.Any(l => l.Title == m.Market); }).ToList(); double lo = Math.Min(all.Min(p => p.Price), marks.Count > 0 ? marks.Min(m => m.Price) : double.MaxValue), hi = Math.Max(all.Max(p => p.Price), marks.Count > 0 ? marks.Max(m => m.Price) : 0); if (hi - lo < hi * 1e-6) { lo -= hi * .005; hi += hi * .005; } double pad = (hi - lo) * .06; lo -= pad; hi += pad;
            double step = Step(hi - lo, 4), left = 0; var ys = new List<double>(); for (double v = Math.Ceiling(lo / step) * step; v <= hi && ys.Count < 12; v += step) ys.Add(v); foreach (double v in ys) left = Math.Max(left, T(Rates.Say(v, step), Dim).Width); left += 10; double right = w - 8, span = Math.Max(1, (b - a).TotalSeconds); L0 = left; R0 = right; Lo = lo; Hi = hi; H0 = h;
            Func<DateTime, double> X = t => left + (right - left) * (t - a).TotalSeconds / span; Func<double, double> Y = v => Top + (h - Top) * (hi - v) / (hi - lo);
            foreach (double v in ys) { double y = Math.Round(Y(v)) + .5; d.DrawLine(Grid1, new Point(left, y), new Point(right, y)); var t = T(Rates.Say(v, step), Dim); d.DrawText(t, new Point(left - 8 - t.Width, y - t.Height / 2)); }
            int n = Math.Max(2, Math.Min(6, (int)((right - left) / 110))); for (int i = 0; i < n; i++) { DateTime t = a.AddSeconds(span * i / (n - 1)); var s = T(When(t, false), Dim); double x = X(t) - (i == 0 ? 0 : i == n - 1 ? s.Width : s.Width / 2); d.DrawText(s, new Point(x, h + 7)); }
            d.PushClip(new RectangleGeometry(new Rect(left, 0, Math.Max(0, right - left + 8), h)));
            foreach (RateLine l in Lines.Where(l => l.P.Count > 1)) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new Point(X(l.P[0].At), Y(l.P[0].Price)), false, false); c.PolyLineTo(l.P.Skip(1).Select(p => new Point(X(p.At), Y(p.Price))).ToList(), true, true); } g.Freeze(); d.DrawGeometry(null, l.Second ? P2 : P1, g); }
            foreach (RateMark m in marks) d.DrawEllipse(Lines.First(l => l.Title == m.Market).Second ? Two : One, Ring1, new Point(X(Rates.Local(m.At)), Y(m.Price)), 5, 5);
            foreach (RateShape s in Shapes)
            {
                if (s.Kind == "level") { double y = Y(s.P1); if (y < Top || y > h) continue; d.DrawLine(Level, new Point(left, y), new Point(right, y)); var t = T(Crypto.Say(s.P1), Gold); d.DrawText(t, new Point(right - t.Width - 4, y - t.Height - 2)); } else d.DrawLine(Level, At(s, true), At(s, false));
            }
            if (fresh != null)
            {
                Point u = At(fresh, true), v = At(fresh, false); if (fresh.Kind == "level") d.DrawLine(Level, new Point(left, v.Y), new Point(right, v.Y)); else if (fresh.Kind == "line") d.DrawLine(Level, u, v);
                else
                {
                    var box = new Rect(u, v); d.DrawRectangle(Lilac, null, box); d.DrawLine(Rule, u, v); double by = fresh.P2 - fresh.P1; TimeSpan took = TimeSpan.FromMilliseconds(Math.Abs(fresh.At2 - fresh.At1)); var t = T((by < 0 ? "−" : "+") + Crypto.Say(Math.Abs(by)) + "   " + Crypto.Move(by / fresh.P1 * 100) + "\n" + (took.TotalDays >= 1 ? (int)took.TotalDays + " д " + took.Hours + " ч" : took.TotalHours >= 1 ? (int)took.TotalHours + " ч " + took.Minutes + " мин" : (int)took.TotalMinutes + " мин"), Brushes.White, 13);
                    double bx = Math.Max(left, Math.Min(right - t.Width - 20, box.X + box.Width / 2 - t.Width / 2 - 10)), by1 = Math.Max(0, box.Y - t.Height - 16); if (box.Y < t.Height + 20) by1 = Math.Min(h - t.Height - 12, box.Bottom + 6); d.DrawRoundedRectangle(Tip, Grid1, new Rect(bx, by1, t.Width + 20, t.Height + 10), 10, 10); d.DrawText(t, new Point(bx + 10, by1 + 5));
                }
            }
            d.Pop(); if (mouse.HasValue && mouse.Value.X >= left && mouse.Value.X <= right && mouse.Value.Y >= Top && mouse.Value.Y <= h) { double my = mouse.Value.Y; d.DrawLine(Cross, new Point(left, my), new Point(right, my)); var t = T(Rates.Say(PriceAt(my), step / 10), Brushes.White); d.DrawRectangle(Tip, null, new Rect(Math.Max(0, left - 12 - t.Width), my - t.Height / 2 - 2, t.Width + 8, t.Height + 4)); d.DrawText(t, new Point(Math.Max(4, left - 8 - t.Width), my - t.Height / 2)); }
            if (grab.HasValue || fresh != null || !mouse.HasValue || mouse.Value.X < left || mouse.Value.X > right) return; DateTime at = a.AddSeconds(span * (mouse.Value.X - left) / (right - left)); var near = Lines.Where(l => l.P.Count > 1).Select(l => new { L = l, P = l.P.Where(p => p.At >= a && p.At <= b).DefaultIfEmpty(l.P[l.P.Count - 1]).OrderBy(p => Math.Abs((p.At - at).Ticks)).First() }).ToList(); double cx = X(near[0].P.At); d.DrawLine(Cross, new Point(cx, Top), new Point(cx, h));
            foreach (var x in near) d.DrawEllipse(x.L.Second ? Two : One, Ring1, new Point(X(x.P.At), Y(x.P.Price)), 4, 4); var text = near.Select(x => (Lines.Count > 1 ? x.L.Title + "  " : "") + Crypto.Say(x.P.Price)).ToList(); foreach (RateMark m in marks.Where(m => Math.Abs(X(Rates.Local(m.At)) - mouse.Value.X) < 7).Take(3)) text.Add("Метка " + Crypto.Say(m.Price) + (m.Note.Length > 0 ? ": " + (m.Note.Length > 30 ? m.Note.Substring(0, 30) + "…" : m.Note) : "")); text.Insert(0, When(near[0].P.At, true));
            var tip = T(string.Join("\n", text), Brushes.White, 13); double tx = cx + 12; if (tx + tip.Width + 20 > w) tx = cx - 32 - tip.Width; d.DrawRoundedRectangle(Tip, Grid1, new Rect(Math.Max(0, tx), Top, tip.Width + 20, tip.Height + 12), 10, 10); d.DrawText(tip, new Point(Math.Max(0, tx) + 10, Top + 6));
        }
    }

    // Плашка с графиком и список меток под ней.
    class RatePanel : StackPanel
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Wine { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } } readonly Action<string> say; readonly Window home; readonly ComboBox coin = new ComboBox { Width = 120, Height = 34, ToolTip = "Монета" }, where = new ComboBox { Width = 150, Height = 34, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Биржа" };
        readonly WrapPanel spans = new WrapPanel { Margin = new Thickness(0, 8, 0, 6) }, legend = new WrapPanel(); readonly StackPanel list = new StackPanel(); readonly RateChart chart = new RateChart(); readonly Button save = new Button { Content = "Сохранить метку", Height = 34, Foreground = Brushes.White, Background = Wine, ToolTip = "Запомнить курс на эту минуту" }; readonly TextBox note = new TextBox { Height = 34, MaxLength = 200, ToolTip = "Необязательно: пометка к метке" };
        List<Market> on = new List<Market>(); List<string> coins = new List<string>(); int turn; bool filling, saving, gone; readonly GapPanel gap; readonly CryptoAsk ask = new CryptoAsk(); public Action<string> More; public bool Gone { get { return gone; } set { gone = gap.Gone = ask.Gone = value; } }
        static TextBlock T(string s, double size, Brush b) { return new TextBlock { Text = s, FontSize = size, Foreground = b, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; }
        static Border Card(UIElement e) { return new Border { Child = e, Background = NeoWindow.Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(16, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8) }; }
        public RatePanel(Window w, Action<string> say)
        {
            home = w; this.say = say; AutomationProperties.SetName(coin, "Монета на графике"); AutomationProperties.SetName(where, "Биржа на графике"); AutomationProperties.SetName(note, "Пометка"); var top = new WrapPanel(); top.Children.Add(coin); top.Children.Add(where); var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0) }; save.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(save, Dock.Right); foot.Children.Add(save); var hint = T("Пометка", 13, Dim); hint.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(hint, Dock.Left); foot.Children.Add(hint); foot.Children.Add(note);
            var p = new StackPanel(); gap = new GapPanel(Keep); foreach (UIElement e in new UIElement[] { ask, top, spans, Tools(), legend, chart, foot, gap }) p.Children.Add(e); ask.Scene = Scene; ask.Do = Do; ask.Keep = Keep; Children.Add(Card(p)); Children.Add(list);
            coin.SelectionChanged += delegate { if (!filling && coin.SelectedItem != null) { Crypto.Set.Coin = (string)coin.SelectedItem; Keep(); Clear(); Load(); } }; where.SelectionChanged += delegate { if (!filling && where.SelectedIndex >= 0) { Crypto.Set.Where = where.SelectedIndex < on.Count ? on[where.SelectedIndex].Id : ""; Keep(); Clear(); Load(); } }; save.Click += delegate { Save(); }; note.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Save(); } };
        }
        // Чем работает мышь на графике. Нарисованное хранится вместе с монетой.
        WrapPanel Tools()
        {
            var r = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) }; var l = new List<Button>(); Action look = delegate { foreach (Button b in l) if ((string)b.Tag == chart.Tool) { b.Background = Wine; b.Foreground = Brushes.White; } else { b.ClearValue(Control.BackgroundProperty); b.ClearValue(Control.ForegroundProperty); } }; Func<string, string, Button> add = (s, tip) => { var b = new Button { Content = s, Height = 30, Margin = new Thickness(0, 0, 8, 4), Focusable = false, ToolTip = tip }; r.Children.Add(b); return b; };
            foreach (string[] t in new[] { new[] { "move", "Двигать", "Зажать и тянуть. Колёсико: масштаб, двойной щелчок: показать всё" }, new[] { "level", "Уровень", "Нажать на нужной цене" }, new[] { "line", "Линия", "Провести от точки до точки" }, new[] { "ruler", "Линейка", "Разница в цене, процентах и времени" } }) { string k = t[0]; var b = add(t[1], t[2]); b.Tag = k; l.Add(b); b.Click += delegate { chart.Tool = k; look(); chart.InvalidateVisual(); }; }
            add("Весь период", "Убрать приближение").Click += delegate { chart.Whole(); }; add("Выше", "Больше или меньше места для графика").Click += delegate(object s, RoutedEventArgs e) { bool tall = chart.Height < 300; chart.Height = tall ? 460 : 230; ((Button)s).Content = tall ? "Ниже" : "Выше"; };
            add("Стереть линии", "Одну линию можно убрать правой кнопкой мыши").Click += delegate { if (chart.Shapes.Count == 0) { say("Линий на этом графике нет"); return; } if (!NeoWindow.Confirm(home, "Стереть все линии на графике " + Crypto.Set.Coin + "?", "Стереть")) return; chart.Shapes.Clear(); Shaped(); chart.InvalidateVisual(); };
            chart.Drawn = Shaped; look(); return r;
        }
        RateScene Scene()
        {
            if (on.Count == 0 || Crypto.Set.Coin.Length == 0) throw new InvalidOperationException("Сначала добавьте монету"); return new RateScene { Coin = Crypto.Set.Coin, Coins = Crypto.Set.Pairs.Concat(new[] { Crypto.Set.Coin }).Distinct().ToList(), Market = Picked.Count > 1 ? "both" : Picked[0].Id, Markets = on.Select(m => m.Id).ToList(), Span = Rates.Span(Crypto.Set.Span).Id, Gap = Crypto.Set.Gap, From = chart.From, Till = chart.Till, A = chart.SeenFrom, B = chart.SeenTill, Lines = chart.Lines, Shapes = chart.Shapes.ToList(), Marks = Crypto.Set.Marks.Where(m => m.Coin == Crypto.Set.Coin).ToList() };
        }
        // Одно действие от ИИ. Ответ: почему не вышло.
        string Do(RateDo d)
        {
            switch (d.Act)
            {
                case "coin": case "add": string c = Crypto.Clean(d.Text); if (coins.Contains(c)) { Crypto.Set.Coin = c; Turn(); return null; } if (More == null) return "монеты " + c + " нет в списке"; More(c); return null;
                case "market": if (d.Text != "both" && !on.Any(m => m.Id == d.Text)) return "такой биржи здесь нет"; Crypto.Set.Where = d.Text == "both" ? "" : d.Text; Turn(); return null;
                case "span": Crypto.Set.Span = d.Text; Turn(); return null; case "gap": Crypto.Set.Gap = d.P1; Keep(); gap.Look(); return null;
                case "zoom": return chart.Look(d.T1, d.T2) ? null : "этого времени на графике нет"; case "whole": chart.Whole(); return null; case "erase": chart.Shapes.Clear(); Shaped(); chart.InvalidateVisual(); return null; case "mark": note.Text = d.Text; Save(); return null;
                case "level": case "line": if (chart.Shapes.Count >= 100) return "на графике уже 100 линий"; long at = Rates.Ms(DateTime.Now); chart.Shapes.Add(new RateShape { Coin = chart.Coin, Kind = d.Act, P1 = d.P1, P2 = d.Act == "level" ? d.P1 : d.P2, At1 = d.Act == "level" ? at : Rates.Ms(d.T1), At2 = d.Act == "level" ? at : Rates.Ms(d.T2) }); Shaped(); chart.InvalidateVisual(); return null;
            }
            return null;
        }
        // Монета, биржа или срок сменились не кнопкой.
        public void Turn() { Keep(); Clear(); Draw(); Fill(on, coins); Load(); }
        void Shaped() { string c = chart.Coin; Crypto.Set.Shapes.RemoveAll(x => x.Coin == c); Crypto.Set.Shapes.AddRange(chart.Shapes); Keep(); }
        string shown = "";
        void Keep() { try { Crypto.Save(); } catch (Exception ex) { say("Не сохранилось: " + ex.Message); } }
        void Clear() { chart.Lines = new List<RateLine>(); chart.Empty = "Загружаю…"; chart.InvalidateVisual(); }
        List<Market> Picked { get { var l = on.Where(m => m.Id == Crypto.Set.Where).ToList(); return l.Count > 0 ? l : on; } }
        // Вызывается после каждого обновления окна: подхватывает новые монеты и биржи.
        public void Fill(List<Market> now, List<string> mine)
        {
            on = now; coins = mine; var set = Crypto.Set; bool can = on.Count > 0 && coins.Count > 0; Children[0].Visibility = can ? Visibility.Visible : Visibility.Collapsed; filling = true; if (!coins.Contains(set.Coin)) set.Coin = coins.FirstOrDefault() ?? ""; if (!coin.Items.Cast<string>().SequenceEqual(coins)) { coin.Items.Clear(); foreach (string c in coins) coin.Items.Add(c); } coin.SelectedItem = set.Coin;
            var names = on.Select(m => m.Title).ToList(); if (on.Count > 1) names.Add("Обе биржи"); if (!where.Items.Cast<string>().SequenceEqual(names)) { where.Items.Clear(); foreach (string s in names) where.Items.Add(s); } int i = on.FindIndex(m => m.Id == set.Where); where.SelectedIndex = i >= 0 ? i : names.Count - 1; filling = false;
            spans.Children.Clear(); foreach (RateSpan s in Rates.Spans) { RateSpan one = s; var b = new Button { Content = s.Name, Height = 30, Margin = new Thickness(0, 0, 8, 0), Focusable = false }; if (Rates.Span(set.Span) == s) { b.Background = Wine; b.Foreground = Brushes.White; } b.Click += delegate { Crypto.Set.Span = one.Id; Keep(); Clear(); Fill(on, coins); Load(); }; spans.Children.Add(b); } List();
        }
        public async void Load()
        {
            string c = Crypto.Set.Coin; if (on.Count == 0 || c.Length == 0) return; int me = ++turn; RateSpan s = Rates.Span(Crypto.Set.Span); gap.Load(c, s); var l = Picked; if (chart.Lines.Count == 0) { chart.Empty = "Загружаю…"; chart.InvalidateVisual(); } var bad = new List<string>();
            var got = await Task.WhenAll(l.Select(m => Task.Run(() => { try { return m.Knows(c) ? new RateLine { Title = m.Title, Second = m.Id == "htx", P = m.History(c, s) } : null; } catch (Exception ex) { lock (bad) bad.Add(ex.Message); return null; } })));
            if (Gone || me != turn) return; var fine = got.Where(x => x != null && x.P.Count > 1).ToList(); if (bad.Count > 0) say(string.Join(". ", bad.Distinct())); if (fine.Count > 0 || bad.Count == 0) chart.Lines = fine; chart.Empty = bad.Count > 0 ? "График не загрузился" : c + " здесь не торгуется"; DateTime till = DateTime.Now; chart.Range(till - s.Long, till, shown == c + s.Id); shown = c + s.Id; foreach (RateLine x in chart.Lines) x.P = x.P.Where(p => p.At >= chart.From).ToList(); Draw();
            legend.Children.Clear(); foreach (RateLine x in chart.Lines.Where(x => x.P.Count > 0)) { var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 4) }; p.Children.Add(new System.Windows.Shapes.Line { X2 = 18, Y1 = 0, Y2 = 0, Stroke = x.Second ? RateChart.Two : RateChart.One, StrokeThickness = 2, StrokeDashArray = x.Second ? new DoubleCollection(new double[] { 3, 2 }) : null, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }); double a = x.P[0].Price, b = x.P[x.P.Count - 1].Price; p.Children.Add(T(x.Title + "  " + Crypto.Say(b) + (a > 0 ? "  " + Crypto.Move((b / a - 1) * 100) : ""), 14, Brushes.White)); legend.Children.Add(p); }
        }
        void Draw() { if (chart.Coin != Crypto.Set.Coin) { chart.Coin = Crypto.Set.Coin; chart.Shapes = Crypto.Set.Shapes.Where(x => x.Coin == chart.Coin).ToList(); } chart.Marks = Crypto.Set.Marks.Where(m => m.Coin == Crypto.Set.Coin).ToList(); chart.InvalidateVisual(); }
        async void Save()
        {
            if (saving) return; string c = Crypto.Set.Coin, text = note.Text.Trim(); var l = Picked; if (l.Count == 0 || c.Length == 0) return; saving = true; save.IsEnabled = false; var bad = new List<string>();
            // Курс берём в момент нажатия, а не с прошлого обновления.
            var got = await Task.WhenAll(l.Select(m => Task.Run(() => { try { Quote q; if (m.Quotes(new List<string> { c }).TryGetValue(c, out q)) return new RateMark { Coin = c, Market = m.Title, Price = q.Price, At = Rates.Ms(DateTime.Now), Note = text }; } catch (Exception ex) { lock (bad) bad.Add(ex.Message); } return null; })));
            saving = false; save.IsEnabled = true; if (Gone) return; var fine = got.Where(x => x != null).ToList(); if (fine.Count == 0) { say(bad.Count > 0 ? "Метка не сохранилась: " + bad[0] : "На этой бирже нет " + c); return; }
            try { Rates.Add(fine); note.Clear(); say("Метка сохранена: " + string.Join(", ", fine.Select(m => m.Market + " " + Crypto.Say(m.Price))) + (bad.Count > 0 ? ". " + bad[0] : "")); } catch (Exception ex) { say("Не сохранилось: " + ex.Message); } List(); Draw();
        }
        public void List()
        {
            if (list.IsKeyboardFocusWithin) return; list.Children.Clear(); var l = Crypto.Set.Marks.OrderByDescending(m => m.At).ToList(); if (l.Count == 0) { if (Children[0].Visibility == Visibility.Visible) list.Children.Add(new TextBlock { Text = "Меток пока нет. Нажмите «Сохранить метку», и здесь останется курс, биржа и время", Foreground = Dim, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 10) }); return; }
            list.Children.Add(new TextBlock { Text = "Мои метки", FontSize = 18, Foreground = Brushes.White, Margin = new Thickness(8, 4, 0, 8) });
            foreach (RateMark m in l)
            {
                RateMark one = m; var g = new Grid(); foreach (double x in new double[] { 64, 120, 84, 120, 0, 34 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(x) }); Action<int, UIElement> put = (i, e) => { Grid.SetColumn(e, i); g.Children.Add(e); }; put(0, T(m.Coin, 16, Brushes.White)); put(1, T(Crypto.Say(m.Price), 15, Brushes.White)); put(2, T(m.Market, 13, Dim)); put(3, T(Rates.Local(m.At).ToString("dd.MM.yy HH:mm"), 13, Dim));
                var t = new TextBox { Text = m.Note, MaxLength = 200, Height = 30, ToolTip = "Пометка, её можно менять", Margin = new Thickness(0, 0, 8, 0) }; AutomationProperties.SetName(t, "Пометка к " + m.Coin); Action keep = delegate { string s = t.Text.Trim(); if (s == one.Note || !Crypto.Set.Marks.Contains(one)) return; try { Rates.Rename(one, s); say("Пометка сохранена"); } catch (Exception ex) { say("Не сохранилось: " + ex.Message); } Draw(); }; t.LostKeyboardFocus += delegate { keep(); }; t.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; keep(); } }; put(4, t);
                var del = new Button { Content = "✕", Width = 26, Height = 26, Padding = new Thickness(0), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right, ToolTip = "Удалить метку" }; AutomationProperties.SetName(del, "Удалить метку " + m.Coin); del.Click += delegate { if (!NeoWindow.Confirm(home, "Удалить метку " + one.Coin + " " + Crypto.Say(one.Price) + " от " + Rates.Local(one.At).ToString("dd.MM.yy HH:mm") + "?", "Удалить")) return; try { Rates.Remove(one); say("Метка удалена"); } catch (Exception ex) { say("Не удалилось: " + ex.Message); } List(); Draw(); }; put(5, del); list.Children.Add(Card(g));
            }
        }
    }
}
