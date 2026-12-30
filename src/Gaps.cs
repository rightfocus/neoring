// Разница цен одной монеты на Binance и HTX: график, сколько раз она бывала заметной и как долго держалась. Берутся открытые цены, ключ не нужен.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    class GapPoint { public DateTime At; public double By; } // By: на сколько процентов HTX дороже Binance, минус: дешевле
    class GapRun { public DateTime From, Till; public double Peak; public TimeSpan Long { get { return Till - From; } } }

    static class Gaps
    {
        public static readonly double[] Limits = { .05, .1, .3 };
        public static List<GapPoint> Of(string coin, RateSpan s)
        {
            Market a = Market.All.First(m => m.Id == "binance"), b = Market.All.First(m => m.Id == "htx"); if (!a.Knows(coin) || !b.Knows(coin)) return new List<GapPoint>();
            var x = Task.Run(() => a.Closes(coin, s)); var y = b.Closes(coin, s); Dictionary<long, double> p; try { p = x.Result; } catch (AggregateException ex) { throw ex.InnerException; }
            long now = Rates.Ms(DateTime.Now) / 1000, from = now - (long)s.Long.TotalSeconds; return p.Keys.Where(k => y.ContainsKey(k) && k >= from && k + s.Step * 60 <= now).OrderBy(k => k).Select(k => new GapPoint { At = Rates.Local((k + s.Step * 60) * 1000.0), By = (y[k] / p[k] - 1) * 100 }).ToList();
        }
        // Отрезки, когда разница держалась не меньше limit и не меняла сторону.
        public static List<GapRun> Runs(List<GapPoint> l, double limit, int step)
        {
            var r = new List<GapRun>(); GapRun now = null; foreach (GapPoint p in l)
            {
                bool big = Math.Abs(p.By) >= limit; if (now != null && (!big || Math.Sign(p.By) != Math.Sign(now.Peak) || (p.At - now.Till).TotalMinutes > step * 3)) now = null; if (!big) continue;
                if (now == null) r.Add(now = new GapRun { From = p.At.AddMinutes(-step), Peak = p.By }); now.Till = p.At; if (Math.Abs(p.By) > Math.Abs(now.Peak)) now.Peak = p.By;
            }
            return r;
        }
        public static string Pct(double v) { return Math.Abs(v).ToString("0.0##", Saver.Ru) + "%"; }
        public static string Last(TimeSpan t) { int m = Math.Max(1, (int)Math.Round(t.TotalMinutes)); return m < 60 ? m + " мин" : m < 1440 ? m / 60 + " ч" + (m % 60 > 0 ? " " + m % 60 + " мин" : "") : m / 1440 + " д" + (m % 1440 / 60 > 0 ? " " + m % 1440 / 60 + " ч" : ""); }
        static string Times(int n) { int a = n % 10, b = n % 100; return n + (a >= 2 && a <= 4 && (b < 12 || b > 14) ? " раза" : " раз"); }
        static string Who(double by) { return by < 0 ? "на HTX дешевле" : "на HTX дороже"; }
        static double Mid(List<double> l) { l.Sort(); return l[l.Count / 2]; }
        public static string Sum(List<GapPoint> l, double limit, RateSpan s)
        {
            if (l.Count == 0) return ""; var r = Runs(l, limit, s.Step); GapPoint top = l.OrderByDescending(p => Math.Abs(p.By)).First(), last = l[l.Count - 1]; int big1 = l.Count(p => Math.Abs(p.By) >= limit); string t = r.Count == 0 ? "Разницы от " + Pct(limit) + (s.Step == 1 ? " за это время не было." : " в замерах не было.") : s.Step == 1 ? "Разница от " + Pct(limit) + " появлялась " + Times(r.Count) + "." : "Разница от " + Pct(limit) + " была в " + big1 + " из " + l.Count + " замеров. Сколько она держалась, видно за час и за сутки: там цены сравниваются каждую минуту.";
            if (r.Count > 0 && s.Step == 1) { GapRun big = r.OrderByDescending(x => x.Long).First(); t += " Обычно держалась " + Last(TimeSpan.FromMinutes(Mid(r.Select(x => x.Long.TotalMinutes).ToList()))) + ", дольше всего " + Last(big.Long) + " (" + big.From.ToString("dd.MM HH:mm") + ")."; }
            t += "\nОбычная разница " + Pct(Mid(l.Select(p => Math.Abs(p.By)).ToList())) + ", самая большая " + Pct(top.By) + ": " + Who(top.By) + ", " + top.At.ToString("dd.MM HH:mm") + ".";
            return t + "\nПоследний замер, " + last.At.ToString("HH:mm") + ": " + (Math.Abs(last.By) < .0005 ? "цены одинаковые." : Who(last.By) + " на " + Pct(last.By) + (s.Step == 1 && r.Count > 0 && r[r.Count - 1].Till == last.At ? ", держится " + Last(r[r.Count - 1].Long) : "") + ".");
        }
    }

    // Ноль посередине: выше него дороже HTX, ниже Binance. Закрашено то, что больше выбранной разницы.
    class GapChart : FrameworkElement
    {
        static Brush B(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Hue.Argb(a, r, g, b)); x.Freeze(); return x; } static Pen P(Brush b, double w, bool dash) { var p = new Pen(b, w) { LineJoin = PenLineJoin.Round, DashStyle = dash ? new DashStyle(new double[] { 3, 3 }, 0) : DashStyles.Solid }; p.Freeze(); return p; }
        static readonly Brush Dim = B(255, 0x8F, 0xB4, 0xC8), Calm = B(0x50, 0x8F, 0xB4, 0xC8), Tip = B(0xF0, 0x0A, 0x22, 0x30), Back = B(1, 0, 0, 0); static readonly Pen Zero = P(B(0x90, 0x8F, 0xB4, 0xC8), 1, false), Edge = P(B(0x70, 0x8F, 0xB4, 0xC8), 1, true), Calm1 = P(B(0x80, 0x8F, 0xB4, 0xC8), 1, false), Up1 = P(RateChart.Two, 1, false), Down1 = P(RateChart.One, 1, false), Ring1 = P(Brushes.White, 2, false); static readonly Typeface Face = new Typeface("Bahnschrift");
        public List<GapPoint> L = new List<GapPoint>(); public double Limit = .1; public DateTime From, Till; public string Empty = ""; Point? mouse;
        public GapChart() { Height = 170; ClipToBounds = true; Focusable = false; MouseMove += delegate(object s, MouseEventArgs e) { mouse = e.GetPosition(this); InvalidateVisual(); }; MouseLeave += delegate { mouse = null; InvalidateVisual(); }; }
        static FormattedText T(string s, Brush b, double size = 12) { return new FormattedText(s, Saver.Ru, FlowDirection.LeftToRight, Face, size, b); }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight - 24; d.DrawRectangle(Back, null, new Rect(0, 0, ActualWidth, ActualHeight)); if (L.Count < 2 || w < 120) { var t = T(Empty, Dim, 14); d.DrawText(t, new Point(Math.Max(0, (w - t.Width) / 2), h / 2)); return; }
            double top = Math.Max(Limit * 1.25, L.Max(p => Math.Abs(p.By)) * 1.1), mid = h / 2, left = 62, right = w - 8, span = Math.Max(1, (Till - From).TotalSeconds); Func<DateTime, double> X = t => left + (right - left) * Math.Max(0, Math.Min(1, (t - From).TotalSeconds / span)); Func<double, double> Y = v => mid - v / top * (mid - 4);
            if (Math.Abs(Y(Limit) - 4) > 24) foreach (double v in new[] { top / 1.1, -top / 1.1 }) { var t = T((v > 0 ? "+" : "−") + Gaps.Pct(v), Dim); d.DrawText(t, new Point(left - 8 - t.Width, Math.Max(0, Math.Min(h - t.Height, Y(v) - t.Height / 2)))); }
            foreach (double v in new[] { Limit, 0, -Limit }) { double y = Math.Round(Y(v)) + .5; d.DrawLine(v == 0 ? Zero : Edge, new Point(left, y), new Point(right, y)); var t = T(v == 0 ? "0" : (v > 0 ? "+" : "−") + Gaps.Pct(v), Dim); if (v == 0 || Math.Abs(y - mid) > 15) d.DrawText(t, new Point(left - 8 - t.Width, y - t.Height / 2)); }
            var line = new StreamGeometry(); var area = new StreamGeometry(); var pts = L.Select(p => new Point(X(p.At), Y(p.By))).ToList(); using (var c = line.Open()) { c.BeginFigure(pts[0], false, false); c.PolyLineTo(pts.Skip(1).ToList(), true, true); } using (var c = area.Open()) { c.BeginFigure(new Point(pts[0].X, mid), true, true); c.PolyLineTo(pts.Concat(new[] { new Point(pts[pts.Count - 1].X, mid) }).ToList(), true, true); } line.Freeze(); area.Freeze();
            d.DrawGeometry(Calm, null, area); d.DrawGeometry(null, Calm1, line); double up = Math.Max(0, Y(Limit)), down = Math.Min(h, Y(-Limit)); d.PushClip(new RectangleGeometry(new Rect(left, 0, right - left, up))); d.DrawGeometry(RateChart.Two, null, area); d.DrawGeometry(null, Up1, line); d.Pop(); d.PushClip(new RectangleGeometry(new Rect(left, down, right - left, h - down))); d.DrawGeometry(RateChart.One, null, area); d.DrawGeometry(null, Down1, line); d.Pop();
            double days = (Till - From).TotalDays; int n = Math.Max(2, Math.Min(6, (int)((right - left) / 110))); for (int i = 0; i < n; i++) { DateTime t = From.AddSeconds(span * i / (n - 1)); var s = T(t.ToString(days <= 1.01 ? "HH:mm" : days <= 60 ? "dd.MM" : "MMM yy", Saver.Ru), Dim); d.DrawText(s, new Point(X(t) - (i == 0 ? 0 : i == n - 1 ? s.Width : s.Width / 2), h + 7)); }
            if (!mouse.HasValue || mouse.Value.X < left || mouse.Value.X > right) return; DateTime at = From.AddSeconds(span * (mouse.Value.X - left) / (right - left)); GapPoint m = L.OrderBy(p => Math.Abs((p.At - at).Ticks)).First(); double x = X(m.At); d.DrawLine(Zero, new Point(x, 0), new Point(x, h)); d.DrawEllipse(m.By < 0 ? RateChart.One : RateChart.Two, Ring1, new Point(x, Y(m.By)), 4, 4);
            var tip = T(m.At.ToString("dd.MM HH:mm") + "\n" + (Math.Abs(m.By) < .0005 ? "Цены одинаковые" : "На HTX " + (m.By < 0 ? "дешевле" : "дороже") + " на " + Gaps.Pct(m.By)), Brushes.White, 13); double tx = x + 12; if (tx + tip.Width + 20 > w) tx = x - 32 - tip.Width; d.DrawRoundedRectangle(Tip, Edge, new Rect(Math.Max(0, tx), 4, tip.Width + 20, tip.Height + 12), 10, 10); d.DrawText(tip, new Point(Math.Max(0, tx) + 10, 10));
        }
    }

    class GapPanel : StackPanel
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } readonly GapChart chart = new GapChart(); readonly TextBlock text = new TextBlock { Foreground = Brushes.White, FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 21, Margin = new Thickness(0, 6, 0, 0) }, how = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        readonly WrapPanel limits = new WrapPanel { Margin = new Thickness(0, 8, 0, 6) }; readonly Action keep; string key = ""; DateTime at; int turn; RateSpan span; public bool Gone;
        public GapPanel(Action keep)
        {
            this.keep = keep; Margin = new Thickness(0, 14, 0, 0); how.Foreground = Dim; var name = new TextBlock { Text = "Разница между биржами", FontSize = 16, Foreground = Brushes.White }; var side = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) }; foreach (var x in new[] { new { S = "вверх: на HTX дороже", B = RateChart.Two }, new { S = "вниз: на HTX дешевле", B = RateChart.One } }) { side.Children.Add(new System.Windows.Shapes.Rectangle { Width = 10, Height = 10, RadiusX = 3, RadiusY = 3, Fill = x.B, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }); side.Children.Add(new TextBlock { Text = x.S, FontSize = 13, Foreground = Dim, Margin = new Thickness(0, 0, 18, 0) }); }
            foreach (UIElement e in new UIElement[] { name, side, limits, chart, text, how }) Children.Add(e); Buttons();
        }
        double Limit { get { double v = Crypto.Set.Gap; return Gaps.Limits.Contains(v) ? v : .1; } }
        public void Look() { Buttons(); Show(); }
        void Buttons()
        {
            limits.Children.Clear(); foreach (double v in Gaps.Limits) { double one = v; var b = new Button { Content = "от " + Gaps.Pct(v), Height = 30, Margin = new Thickness(0, 0, 8, 0), Focusable = false, ToolTip = "Считать разницу, которая не меньше этой" }; AutomationProperties.SetName(b, "Разница от " + Gaps.Pct(v)); if (v == Limit) { b.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); b.Foreground = Brushes.White; } b.Click += delegate { Crypto.Set.Gap = one; keep(); Buttons(); Show(); }; limits.Children.Add(b); }
        }
        void Show() { chart.Limit = Limit; chart.InvalidateVisual(); if (span != null) text.Text = Gaps.Sum(chart.L, Limit, span); }
        // Цены меняются раз в минуту, чаще биржи не спрашиваем.
        public async void Load(string coin, RateSpan s)
        {
            string k = coin + "|" + s.Id; if (k == key && (DateTime.Now - at).TotalSeconds < 58) return; if (k != key) { chart.L = new List<GapPoint>(); chart.Empty = "Загружаю…"; text.Text = how.Text = ""; chart.InvalidateVisual(); } key = k; at = DateTime.Now; int me = ++turn; List<GapPoint> l = null; string bad = null;
            try { l = await Task.Run(() => Gaps.Of(coin, s)); } catch (Exception ex) { bad = ex.Message; } if (Gone || me != turn) return; if (l == null) { if (chart.L.Count == 0) { chart.Empty = bad; key = ""; } chart.InvalidateVisual(); return; }
            span = s; chart.L = l; chart.Till = DateTime.Now; chart.From = chart.Till - s.Long; chart.Empty = coin + " торгуется не на обеих биржах"; how.Text = l.Count == 0 ? "" : "Сравниваются цены последних сделок " + (s.Step == 1 ? "в конце каждой минуты" : s.Step < 60 ? "каждые " + s.Step + " минут" : s.Step == 60 ? "каждый час" : "раз в сутки") + ", более короткие скачки здесь не видны. Комиссии за покупку и продажу на двух биржах обычно вместе около 0,3%: разница меньше этой целиком уходит на них."; Show();
        }
    }
}
