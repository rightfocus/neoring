// Новое окно встаёт на свободное место экрана и ничего не прячет. Если места мало, окна делят его между собой.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace NeoRing
{
    // Одно окно для раскладки, всё в точках экрана. Least: меньше нельзя, Good: при таком размере ничего не мельчает, Wish: какое нужно.
    class FitItem { public Size Least, Good, Wish; public Point At; }

    static class Fit
    {
        const double Eps = .5;
        static bool Cross(Rect a, Rect b) { return a.Left < b.Right - Eps && b.Left < a.Right - Eps && a.Top < b.Bottom - Eps && b.Top < a.Bottom - Eps; }
        // Свободные прямоугольники, которые уже некуда расширять.
        public static List<Rect> Free(Rect area, List<Rect> busy)
        {
            var b = busy.Where(r => Cross(r, area)).ToList(); var xs = new List<double> { area.Left, area.Right }; var ys = new List<double> { area.Top, area.Bottom }; foreach (Rect r in b) { xs.Add(r.Left); xs.Add(r.Right); ys.Add(r.Top); ys.Add(r.Bottom); }
            xs = xs.Where(x => x >= area.Left && x <= area.Right).Distinct().OrderBy(x => x).ToList(); ys = ys.Where(y => y >= area.Top && y <= area.Bottom).Distinct().OrderBy(y => y).ToList(); var all = new List<Rect>();
            for (int i = 0; i < xs.Count; i++) for (int j = i + 1; j < xs.Count; j++) for (int k = 0; k < ys.Count; k++) for (int n = k + 1; n < ys.Count; n++) { var r = new Rect(xs[i], ys[k], xs[j] - xs[i], ys[n] - ys[k]); if (r.Width > 60 && r.Height > 60 && !b.Any(q => Cross(q, r))) all.Add(r); }
            return all.Where(r => !all.Any(q => q != r && q.Contains(r))).ToList();
        }
        // Насколько окну хорошо в этом месте: 1, если оно целиком своего размера, 0, если не помещается.
        public static double Score(FitItem w, Rect r)
        {
            if (r.Width < w.Least.Width - Eps || r.Height < w.Least.Height - Eps) return 0;
            return Math.Min(1, Math.Min(r.Width / w.Wish.Width, r.Height / w.Wish.Height)) * Math.Pow(Math.Min(1, Math.Min(r.Width / w.Good.Width, r.Height / w.Good.Height)), 2);
        }
        // Поделить место между окнами. Порядок слева направо и сверху вниз остаётся прежним. null: все не помещаются.
        public static Rect[] Split(List<FitItem> l, Rect r)
        {
            var into = new Rect[l.Count]; return Part(l, Enumerable.Range(0, l.Count).ToList(), r, into, l.Count > 3 ? new[] { .5 } : new[] { .5, .45, .55, .4, .6, .35, .65, .3, .7 }) > 0 ? into : null;
        }
        static double Part(List<FitItem> l, List<int> who, Rect r, Rect[] into, double[] cuts)
        {
            if (who.Count == 1) { into[who[0]] = r; return Score(l[who[0]], r); }
            double best = 0; Rect[] kept = null;
            for (int way = 0; way < 2; way++)
            {
                bool side = way == 0; var order = who.OrderBy(i => side ? l[i].At.X : l[i].At.Y).ThenBy(i => i).ToList();
                for (int k = 1; k < order.Count; k++)
                {
                    var one = order.Take(k).ToList(); var two = order.Skip(k).ToList();
                    // Кроме ровных долей пробуем и такую, где одному окну достаётся ровно наименьшее.
                    var all = cuts.ToList(); if (one.Count == 1) all.Add(side ? (l[one[0]].Least.Width + 1) / r.Width : (l[one[0]].Least.Height + 1) / r.Height); if (two.Count == 1) all.Add(1 - (side ? (l[two[0]].Least.Width + 1) / r.Width : (l[two[0]].Least.Height + 1) / r.Height));
                    foreach (double c0 in all.Where(x => x > 0 && x < 1))
                    {
                        double c = who.Count > 2 && cuts.Length == 1 && c0 == .5 ? (double)k / who.Count : c0, cut = side ? r.Width * c : r.Height * c; Rect a = side ? new Rect(r.X, r.Y, cut, r.Height) : new Rect(r.X, r.Y, r.Width, cut), b = side ? new Rect(r.X + cut, r.Y, r.Width - cut, r.Height) : new Rect(r.X, r.Y + cut, r.Width, r.Height - cut);
                        var t = new Rect[into.Length]; double s = Part(l, one, a, t, cuts); if (s <= best) continue; s = Math.Min(s, Part(l, two, b, t, cuts)); if (s > best + .0001) { best = s; kept = t; }
                    }
                }
            }
            if (kept != null) foreach (int i in who) into[i] = kept[i]; return best;
        }
    }

    partial class NeoWindow
    {
        const double Tight = .68; // мельче содержимое не делаем: не прочитать
        protected bool Squeezed { get { return was0.HasValue; } }
        protected virtual bool Tiny { get { return false; } } // маленькая заметка: лежит поверх больших окон NeoRing и никогда не сворачивается
        protected virtual bool Shrinks { get { return ResizeMode == ResizeMode.CanResize; } } // можно ли уменьшить содержимое вместе с окном
        protected virtual Size Smallest { get { return Shrinks ? new Size(Scaled(Base.Width, Tight), Scaled(Base.Height, Tight)) : Base; } }
        protected virtual bool Loose { get { return ResizeMode == ResizeMode.CanResize && SizeToContent == SizeToContent.Manual; } }
        Size? least0; Rect? was0; bool fitting; // least0: обычные наименьшие размеры, was0: где и какого размера окно стояло, пока не потеснилось
        Size Base { get { return least0 ?? new Size(MinWidth, MinHeight); } }
        static double Scaled(double v, double z) { return 2 * NeoFrame.Pad + (v - 2 * NeoFrame.Pad) * z; }
        static Rect Dip(Native.RECT r) { return new Rect(r.L, r.T, Math.Max(0, r.R - r.L), Math.Max(0, r.B - r.T)); }
        FitItem Item(double dpi)
        {
            Native.RECT b = Box(this); var now = new Size(b.R - b.L, b.B - b.T); var at = new Point((b.L + b.R) / 2.0, (b.T + b.B) / 2.0); if (!Loose) return new FitItem { Least = now, Good = now, Wish = now, At = at };
            Size s = Smallest, g = Base; double w = was0.HasValue ? was0.Value.Width : wide > 0 ? wide : Width, h = was0.HasValue ? was0.Value.Height : Height; return new FitItem { Least = new Size(s.Width * dpi, s.Height * dpi), Good = new Size(Math.Max(s.Width, g.Width) * dpi, Math.Max(s.Height, g.Height) * dpi), Wish = new Size(Math.Max(w, g.Width) * dpi, Math.Max(h, g.Height) * dpi), At = at };
        }
        // Занять это место: окно не больше обычного и стоит как можно ближе к тому, где было.
        void Seat(Rect r, double dpi)
        {
            Native.RECT b = Box(this); var it = Item(dpi); if (pinned && !spot.HasValue) spot = new Rect(Left, Top, Width, Height); double w = Math.Floor(Math.Min(r.Width, it.Wish.Width)), h = Math.Floor(Math.Min(r.Height, it.Wish.Height));
            if (!was0.HasValue) was0 = new Rect(Left, Top, wide > 0 ? wide : Width, Height);
            if (Loose)
            {
                fitting = true; try { wide = 0; if (!least0.HasValue) least0 = new Size(MinWidth, MinHeight); Size s = Smallest; MinWidth = Math.Min(MinWidth, s.Width); MinHeight = Math.Min(MinHeight, s.Height); Width = w / dpi; Height = h / dpi; Zoomed1(); UpdateLayout(); } finally { fitting = false; }
            }
            double x = Math.Max(r.Left, Math.Min(r.Right - w, b.L)), y = Math.Max(r.Top, Math.Min(r.Bottom - h, b.T)); Native.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, (int)Math.Ceiling(x), (int)Math.Ceiling(y), 0, 0, 0x15);
        }
        // Окну тесно: содержимое чуть мельче, чтобы ничего не обрезалось. Стало просторнее: снова обычное.
        void Zoomed1()
        {
            if (!least0.HasValue || !Shrinks) return; Size s = least0.Value; double z = Math.Max(Tight, Math.Min(1, Math.Min((Width - 2 * NeoFrame.Pad) / (s.Width - 2 * NeoFrame.Pad), (Height - 2 * NeoFrame.Pad) / (s.Height - 2 * NeoFrame.Pad)))); z *= own; if (Math.Abs(z - zoomed) > .004) SetZoom(z);
        }
        void FitWatch()
        {
            SizeChanged += delegate { if (least0.HasValue && !fitting) Zoomed1(); }; Closed += delegate { Later1(); }; StateChanged += delegate { if (WindowState == WindowState.Minimized) Later1(); };
        }
        // Человек сам подвинул окно или поменял размер: возвращать его обратно уже не надо.
        void Mine1() { was0 = null; }
        static bool later; static void Later1()
        {
            if (later || Application.Current == null) return; later = true; Application.Current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(delegate { later = false; Ease(); }));
        }
        // Место освободилось: потеснившиеся окна возвращаются к своему размеру.
        static void Ease()
        {
            foreach (NeoWindow w in Seen1.Where(x => x.was0.HasValue).ToList())
            {
                double dpi = VisualTreeHelper.GetDpi(w).DpiScaleX; Rect q = w.was0.Value, to = new Rect(q.X * dpi, q.Y * dpi, q.Width * dpi, q.Height * dpi); var busy = Seen1.Where(x => x != w).Select(x => Dip(Box(x))).ToList(); if (Ring.HasValue) busy.Add(Dip(Ring.Value));
                if (busy.Any(b => b.Left < to.Right - 1 && to.Left < b.Right - 1 && b.Top < to.Bottom - 1 && to.Top < b.Bottom - 1)) { Rect a = w.Room1(busy, dpi, to); if (a.IsEmpty) continue; w.Seat(a, dpi); continue; }
                if (w.spot.HasValue && Math.Abs(w.spot.Value.X - q.X) < 2 && Math.Abs(w.spot.Value.Y - q.Y) < 2) w.spot = null; w.fitting = true; try { w.Width = q.Width; w.Height = q.Height; if (w.least0.HasValue) { if (w.Shrinks) w.SetZoom(w.own); w.MinWidth = w.least0.Value.Width; w.MinHeight = w.least0.Value.Height; w.least0 = null; } w.Left = q.X; w.Top = q.Y; w.was0 = null; } finally { w.fitting = false; }
            }
        }
        // Прежнее место занято, но рядом стало свободнее.
        Rect Room1(List<Rect> busy, double dpi, Rect want)
        {
            Native.RECT me = Box(this), area; if (!Area1(out area)) return Rect.Empty; Rect now = Dip(me); FitItem it = Item(dpi); double old = Fit.Score(it, now); var l = Fit.Free(Dip(area), busy).Select(r => new { R = r, S = Fit.Score(it, r) }).OrderByDescending(x => x.S).ThenBy(x => Math.Abs(x.R.X - want.X) + Math.Abs(x.R.Y - want.Y)).FirstOrDefault(); return l != null && l.S > old + .02 ? l.R : Rect.Empty;
        }
        // Место для окон на этом экране: с той стороны кольца, где просторнее. Полоса у кольца остаётся его кругам и кнопкам.
        bool Area1(out Native.RECT a)
        {
            Native.RECT me = Box(this); var mi = new Native.MONITORINFO(); mi.size = System.Runtime.InteropServices.Marshal.SizeOf(mi); a = me; if (!Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (me.L + me.R) / 2, Y = (me.T + me.B) / 2 }, 2), ref mi)) return false; a = mi.work;
            if (Ring.HasValue && Cross(Ring.Value, mi.work)) { int gap = (int)(190 * VisualTreeHelper.GetDpi(this).DpiScaleX), left = Ring.Value.L - a.L, right = a.R - Ring.Value.R; if (left > right) a.R = Ring.Value.L - (right >= gap ? 0 : gap); else a.L = Ring.Value.R + (left >= gap ? 0 : gap); } return a.R - a.L > 200;
        }
        // Закреплённые окна лежат выше остальных. Windows порой помнит это только на словах, поэтому поднимаем их каждый раз.
        static void Topping() { try { Topping1(); } finally { if (opened.Any(x => x.full.HasValue && x.IsVisible && !x.away)) App.RaiseRing(); } }
        static void Topping1() { foreach (NeoWindow w in opened.Where(x => x.pinned && x.IsVisible && !x.away).ToList()) { IntPtr h = new WindowInteropHelper(w).Handle; Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13); } foreach (NeoWindow w in opened.Where(x => x.Tiny && !x.pinned && x.IsVisible && !x.away).ToList()) Native.SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13); }
        // Окно выше экрана: сделать его по высоте экрана, иначе низ останется за краем.
        void Within(Native.RECT work, double dpi)
        {
            Native.RECT b = Box(this); if (!Loose || b.B - b.T <= work.B - work.T) return; double h = Math.Floor((work.B - work.T) / dpi); if (h < MinHeight) { Seat(new Rect(b.L, work.T, b.R - b.L, work.B - work.T), dpi); return; } Height = h; UpdateLayout();
        }
        // Место без наложений: сначала свободное, потом общее с соседями. false: на экране всем не хватает.
        // Закреплённые окна двигаем, только когда иначе никак: когда место освободится, они вернутся.
        bool Share(double dpi) { return Share(dpi, false) || Share(dpi, true); }
        bool Share(double dpi, bool also)
        {
            Native.RECT area; if (!Loose || !Area1(out area)) return false; Rect a = Dip(area); var near = Seen1.Where(w => w != this).ToList(); if (near.Count == 0) return false; FitItem mine = Item(dpi);
            var spot1 = Fit.Free(a, near.Select(w => Dip(Box(w))).ToList()).Select(r => new { R = r, S = Fit.Score(mine, r) }).OrderByDescending(x => x.S).FirstOrDefault(); if (spot1 != null && spot1.S >= .5 && !also) { Seat(spot1.R, dpi); return true; }
            var move = near.Where(w => (also || !w.pinned && !w.Tiny) && !w.full.HasValue && Cross(Box(w), area)).ToList(); if (move.Count > 5) return false; move.Add(this); var stay = near.Where(w => !move.Contains(w)).Select(w => Dip(Box(w))).ToList(); var items = move.Select(w => w.Item(dpi)).ToList(); Rect[] best = null; double top = 0;
            foreach (Rect r in Fit.Free(a, stay).OrderByDescending(r => r.Width * r.Height).Take(4)) { Rect[] l = Fit.Split(items, r); if (l == null) continue; double s = l.Select((q, i) => Fit.Score(items[i], q)).Min(); if (s > top) { top = s; best = l; } }
            if (best != null && (spot1 == null || top > spot1.S)) { for (int i = 0; i < move.Count; i++) move[i].Seat(best[i], dpi); return true; }
            if (spot1 != null && spot1.S > 0 && !also) { Seat(spot1.R, dpi); return true; } return false;
        }
    }
}
