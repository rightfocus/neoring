// Плавное движение задач на доске: карточка едет за мышью, соседние расступаются, при отпускании всё мягко встаёт на место.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NeoRing
{
    partial class BoardWindow
    {
        class Spot { public string Lane; public Point At; }
        readonly Canvas air = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Focusable = false }; // слой поверх доски, по нему карточка летит
        Border gap, taken; StackPanel homeCol; int homeAt; string flown; FrameworkElement ghost; Point ghostAt; Vector grip; bool small; // gap: пустое место, куда встанет карточка
        readonly Dictionary<string, FrameworkElement> flights = new Dictionary<string, FrameworkElement>(); string drawn; Dictionary<string, Spot> kept;
        static bool Moving { get { return SystemParameters.ClientAreaAnimation; } }
        static readonly IEasingFunction Soft = Frozen(); static IEasingFunction Frozen() { var e = new CubicEase { EasingMode = EasingMode.EaseOut }; e.Freeze(); return e; }
        static DoubleAnimation To(double from, double to, int ms) { return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Soft }; }

        void Fill() { if (gap != null || pulled >= 0) return; var was = kept ?? Seen(); kept = null; Redraw(); Glide(was); } // пока карточку несут, доска ждёт

        static List<FrameworkElement> Cards(Panel p) { return p.Children.OfType<FrameworkElement>().Where(e => e.Tag is string).ToList(); }
        // Где каждая карточка видна сейчас, вместе с движением, которое ещё не закончилось.
        Dictionary<string, Spot> Seen()
        {
            if (!IsVisible || !IsLoaded || !Moving || drawn == null) return null; var d = new Dictionary<string, Spot>();
            for (int i = 0; i < cols.Length && i < lane.Count; i++) { if (boxes[i].IsArrangeValid) d["|" + lane[i].Id] = new Spot { At = boxes[i].TranslatePoint(new Point(0, 0), air) }; foreach (FrameworkElement e in Cards(cols[i])) if (e.IsArrangeValid) d[(string)e.Tag] = new Spot { Lane = lane[i].Id, At = e.TranslatePoint(new Point(0, 0), air) }; }
            return d;
        }
        // Доска перерисована: каждая карточка едет со старого места на новое.
        void Glide(Dictionary<string, Spot> was)
        {
            string now = flow + "|" + Only; bool same = now == drawn && was != null && IsVisible; drawn = now; FrameworkElement g = ghost; string id = flown; ghost = null; flown = null;
            if (!same) { flights.Clear(); air.Children.Clear(); return; } UpdateLayout(); bool landed = false; var off = new Vector[cols.Length]; for (int i = 0; i < cols.Length; i++) { Spot b; if (was.TryGetValue("|" + lane[i].Id, out b)) off[i] = b.At - boxes[i].TranslatePoint(new Point(0, 0), air); } // насколько сдвинулась вся колонка: её задачи едут вместе с ней
            for (int i = 0; i < cols.Length; i++) foreach (FrameworkElement e in Cards(cols[i]))
            {
                string k = (string)e.Tag; Point p = e.TranslatePoint(new Point(0, 0), air); FrameworkElement f; Spot s;
                if (g != null && k == id) { landed = true; Fly(k, g, ghostAt, e, p); }
                else if (flights.TryGetValue(k, out f)) Fly(k, f, new Point(Canvas.GetLeft(f), Canvas.GetTop(f)), e, p);
                else if (was.TryGetValue(k, out s)) { if (s.Lane == lane[i].Id) Slide(e, s.At - p - off[i]); else { f = Shot(e); air.Children.Add(f); Fly(k, f, s.At, e, p); } }
            }
            if (g != null && !landed) Vanish(g);
            for (int i = 0; i < cols.Length; i++) { Slide(boxes[i], off[i]); if (lane[i].Id == front) { Border b = boxes[i]; Panel.SetZIndex(b, 5); b.Background = new SolidColorBrush(Hue.Rgb(0x12, 0x2C, 0x3A)); After(220, delegate { if (pulled >= 0) return; Panel.SetZIndex(b, 0); b.Background = Calm; }); } } front = null;
        }
        static void Slide(FrameworkElement e, Vector d)
        {
            if (Math.Abs(d.X) + Math.Abs(d.Y) < .5) return; var t = new TranslateTransform(); e.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.XProperty, To(d.X, 0, 200)); t.BeginAnimation(TranslateTransform.YProperty, To(d.Y, 0, 200));
        }
        void Fly(string id, FrameworkElement g, Point from, FrameworkElement card, Point to)
        {
            card.Visibility = Visibility.Hidden; flights[id] = g; Canvas.SetLeft(g, from.X); Canvas.SetTop(g, from.Y); int ms = (int)Math.Min(320, 180 + (to - from).Length / 4); g.BeginAnimation(Canvas.LeftProperty, To(from.X, to.X, ms)); g.BeginAnimation(Canvas.TopProperty, To(from.Y, to.Y, ms)); Size1(g, 1, ms); g.BeginAnimation(OpacityProperty, To(g.Opacity, card.Opacity, ms));
            After(ms + 20, delegate
            {
                FrameworkElement now; if (!flights.TryGetValue(id, out now) || now != g || !(g.Tag is int) ) return; int left = (int)g.Tag - 1; g.Tag = left; if (left > 0) return; // за это время могли направить в другое место
                flights.Remove(id); air.Children.Remove(g); foreach (StackPanel p in cols) foreach (FrameworkElement e in Cards(p)) if ((string)e.Tag == id) e.Visibility = Visibility.Visible;
            }); g.Tag = (g.Tag is int ? (int)g.Tag : 0) + 1;
        }
        void Vanish(FrameworkElement g) { g.BeginAnimation(OpacityProperty, To(g.Opacity, 0, 160)); Size1(g, .3, 160); After(180, delegate { air.Children.Remove(g); }); }
        static void After(int ms, Action a) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += delegate { t.Stop(); a(); }; t.Start(); }
        static void Size1(FrameworkElement g, double k, int ms) { var s = (ScaleTransform)g.RenderTransform; s.BeginAnimation(ScaleTransform.ScaleXProperty, To(s.ScaleX, k, ms)); s.BeginAnimation(ScaleTransform.ScaleYProperty, To(s.ScaleY, k, ms)); }
        // Снимок карточки, пока она на доске: снятая с доски теряет вид кнопок. Подложка нужна, чтобы сквозь неё не просвечивали соседние.
        FrameworkElement Shot(FrameworkElement e)
        {
            double w = e.ActualWidth, h = e.ActualHeight, k = 1; var from = PresentationSource.FromVisual(e); if (from != null) k = from.CompositionTarget.TransformToDevice.M11 * Zoomed; k = Math.Max(1, Math.Min(4, k)); var v = new DrawingVisual(); using (DrawingContext d = v.RenderOpen()) d.DrawRectangle(new VisualBrush(e) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(new Point(0, 0) + VisualTreeHelper.GetOffset(e), new Size(w, h)), Stretch = System.Windows.Media.Stretch.Fill }, null, new Rect(0, 0, w, h));
            var pic = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(w * k)), Math.Max(1, (int)Math.Ceiling(h * k)), 96 * k, 96 * k, PixelFormats.Pbgra32); pic.Render(v); pic.Freeze(); var g = new Grid { Width = w, Height = h, RenderTransform = new ScaleTransform(1, 1) };
            g.Children.Add(new Border { CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Hue.Rgb(0x12, 0x2C, 0x3A)) }); g.Children.Add(new Image { Source = pic, Stretch = System.Windows.Media.Stretch.Fill }); return g;
        }

        // ---- колонки ---- Колонку берут за название: она едет за мышью, соседние расступаются.
        int pulled = -1, spot; double hold, went; string front; // pulled: какую несут, spot: куда она встанет
        double Left1(int i) { return VisualTreeHelper.GetOffset(boxes[i]).X; }
        void TakeCol(int n, double x)
        {
            if (pulled >= 0 || gap != null || lane.Count < 2) return; pulled = spot = n; hold = x - Left1(n); went = 0; for (int i = 0; i < boxes.Length; i++) boxes[i].RenderTransform = new TranslateTransform();
            Border b = boxes[n]; Panel.SetZIndex(b, 10); b.Background = new SolidColorBrush(Hue.Rgb(0x12, 0x2C, 0x3A)); b.BorderBrush = new SolidColorBrush(BoardStore.Paint(lane[n].Id));
        }
        // x: где мышь по ширине доски, вместе с прокруткой.
        void CarryCol(double x)
        {
            if (pulled < 0) return; int n = pulled; double left = x - hold, wide1 = boxes[n].ActualWidth, want = left - Left1(n); went = Moving ? went + (want - went) * .5 : want; ((TranslateTransform)boxes[n].RenderTransform).X = went;
            int to = n; for (int i = 0; i < boxes.Length; i++) { double mid = Left1(i) + boxes[i].ActualWidth / 2; if (i > n && left + wide1 > mid) to++; else if (i < n && left < mid) to--; }
            if (to == spot) return; spot = to; double step = Left1(1) - Left1(0);
            for (int i = 0; i < boxes.Length; i++) if (i != n) { var t = (TranslateTransform)boxes[i].RenderTransform; double go = i > n && i <= to ? -step : i < n && i >= to ? step : 0; if (Moving) t.BeginAnimation(TranslateTransform.XProperty, To(t.X, go, 200)); else t.X = go; }
        }
        void LandCol(bool keep)
        {
            if (pulled < 0) return; int n = pulled, to = spot; string id = lane[n].Id; var l = lane.Select(p => p.Id).Where(s => s != id).ToList(); string before = to < l.Count ? l[to] : null; kept = Seen(); pulled = -1; front = id;
            foreach (Border b in boxes) { b.RenderTransform = Transform.Identity; Panel.SetZIndex(b, 0); } boxes[n].Background = Calm; boxes[n].BorderBrush = Brushes.Transparent; if (keep && to != n) Try(null, delegate { BoardStore.MoveCol(flow, id, before); }); Fill();
        }
        void Handle(FrameworkElement head, int n)
        {
            Point from = new Point(); bool down = false; head.Cursor = Cursors.SizeAll; head.ToolTip = "Потяните за название, чтобы переставить колонку";
            EventHandler step = delegate { double x = Mouse.GetPosition(wide).X; if (wide.ScrollableWidth > 0) { if (x < 30) wide.ScrollToHorizontalOffset(wide.HorizontalOffset - 8); else if (x > wide.ActualWidth - 30) wide.ScrollToHorizontalOffset(wide.HorizontalOffset + 8); } CarryCol(Mouse.GetPosition(grid).X); };
            Action<bool> end = delegate(bool keep) { down = false; if (pulled < 0) return; CompositionTarget.Rendering -= step; LandCol(keep); if (head.IsMouseCaptured) head.ReleaseMouseCapture(); };
            head.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { down = true; from = e.GetPosition(grid); };
            head.MouseMove += delegate(object o, MouseEventArgs e) { if (!down || pulled >= 0) return; if (e.LeftButton != MouseButtonState.Pressed) { down = false; return; } if (Math.Abs(e.GetPosition(grid).X - from.X) < 6 || !head.CaptureMouse()) return; TakeCol(n, from.X); if (pulled >= 0) CompositionTarget.Rendering += step; else head.ReleaseMouseCapture(); };
            head.MouseLeftButtonUp += delegate { end(true); }; head.LostMouseCapture += delegate { end(false); };
        }

        // Карточку взяли мышью: на её месте остаётся пустое, а сама она поднимается.
        void Lift(Border b, string id, Point at)
        {
            homeCol = b.Parent as StackPanel; if (homeCol == null || gap != null) return; Point p = b.TranslatePoint(new Point(0, 0), air); grip = at - p; FrameworkElement old; if (flights.TryGetValue(id, out old)) { flights.Remove(id); air.Children.Remove(old); b.Visibility = Visibility.Visible; }
            homeAt = Cards(homeCol).IndexOf(b); Color c = Hue.Rgb(0x22, 0xE6, 0xFF); taken = b; flown = id; ghostAt = p; small = false;
            b.RenderTransform = Transform.Identity; ghost = Shot(b); ghost.RenderTransformOrigin = new Point(Math.Max(0, Math.Min(1, grip.X / b.ActualWidth)), Math.Max(0, Math.Min(1, grip.Y / b.ActualHeight))); ((Border)((Grid)ghost).Children[0]).Effect = new DropShadowEffect { Color = c, BlurRadius = 24, ShadowDepth = 0, Opacity = .75 };
            gap = new Border { Height = b.ActualHeight, Margin = b.Margin, CornerRadius = b.CornerRadius, BorderThickness = new Thickness(1.5), BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, c.R, c.G, c.B)), Background = new SolidColorBrush(Color.FromArgb(0x16, c.R, c.G, c.B)) };
            int i = homeCol.Children.IndexOf(b); homeCol.Children.RemoveAt(i); homeCol.Children.Insert(i, gap); Canvas.SetLeft(ghost, p.X); Canvas.SetTop(ghost, p.Y); air.Children.Add(ghost); if (Moving) Size1(ghost, 1.03, 140);
        }
        // Один шаг: мышь в точке q.
        void CarryTo(Point q)
        {
            if (gap == null) return; Point want = q - grip; ghostAt = Moving ? ghostAt + (want - ghostAt) * .5 : want; Canvas.SetLeft(ghost, ghostAt.X); Canvas.SetTop(ghost, ghostAt.Y);
            Point v = wide.TranslatePoint(new Point(0, 0), air); int n = -1; if (q.X >= v.X && q.X <= v.X + wide.ActualWidth) for (int i = 0; i < boxes.Length; i++) if (new Rect(boxes[i].TranslatePoint(new Point(0, 0), air), boxes[i].RenderSize).Contains(q)) n = i;
            if ((n < 0) != small) { small = n < 0; Size1(ghost, small ? .6 : 1.03, Moving ? 140 : 1); } // над названиями досок и проектов карточка меньше, чтобы их было видно
            if (n < 0) { Place(homeCol, homeAt); return; }
            if (q.X < v.X + 30) wide.ScrollToHorizontalOffset(wide.HorizontalOffset - 8); else if (q.X > v.X + wide.ActualWidth - 30) wide.ScrollToHorizontalOffset(wide.HorizontalOffset + 8);
            var roll = cols[n].Parent as ScrollViewer; if (roll != null) { double y = q.Y - roll.TranslatePoint(new Point(0, 0), air).Y; if (y < 34) roll.ScrollToVerticalOffset(roll.VerticalOffset - 7); else if (y > roll.ActualHeight - 34) roll.ScrollToVerticalOffset(roll.VerticalOffset + 7); }
            Place(cols[n], Index(cols[n], want.Y, gap.Height));
        }
        // Сосед уступает место, когда край карточки прошёл его середину. Движение соседей в расчёт не берём, иначе они дрожали бы.
        int Index(StackPanel p, double top, double tall)
        {
            var l = Cards(p); double from = p.TranslatePoint(new Point(0, 0), air).Y, low = top + tall; Func<int, double> mid = i => from + VisualTreeHelper.GetOffset(l[i]).Y + l[i].ActualHeight / 2;
            if (gap.Parent != p) return Enumerable.Range(0, l.Count).Count(i => mid(i) < top + tall / 2);
            int g = Held(p), to = g; for (int i = 0; i < l.Count; i++) if (i >= g && low > mid(i)) to++; else if (i < g && top < mid(i)) to--; return to;
        }
        int Held(StackPanel p) { int n = 0; foreach (UIElement e in p.Children) { if (e == gap) return n; if (((FrameworkElement)e).Tag is string) n++; } return -1; }
        void Place(StackPanel p, int to)
        {
            if (gap.Parent == p && Held(p) == to) return; var was = Moving ? Seen() : null; var from = (StackPanel)gap.Parent; from.Children.Remove(gap); var l = Cards(p); p.Children.Insert(to < l.Count ? p.Children.IndexOf(l[to]) : l.Count > 0 ? p.Children.IndexOf(l[l.Count - 1]) + 1 : 0, gap);
            foreach (StackPanel x in new[] { from, p }) foreach (UIElement e in x.Children) if (e is TextBlock) e.Visibility = x == p ? Visibility.Collapsed : Visibility.Visible; // «Перетащите карточку сюда»
            if (was == null) return; UpdateLayout(); foreach (StackPanel x in from == p ? new[] { p } : new[] { from, p }) foreach (FrameworkElement e in Cards(x)) { Spot s; if (was.TryGetValue((string)e.Tag, out s)) { e.RenderTransform = Transform.Identity; Slide(e, s.At - e.TranslatePoint(new Point(0, 0), air)); } }
        }
        // Карточка, перед которой осталось место; null: место в самом конце.
        string Behind() { bool on = false; foreach (FrameworkElement e in ((StackPanel)gap.Parent).Children) { if (e == gap) on = true; else if (on && e.Tag is string) return (string)e.Tag; } return null; }
        // Отпустили: доска рисуется заново, а карточка долетает туда, где оказалась, или возвращается домой.
        void Land()
        {
            if (gap == null) return; kept = Seen(); ((Panel)gap.Parent).Children.Remove(gap); var l = Cards(homeCol); taken.RenderTransform = Transform.Identity; homeCol.Children.Insert(homeAt < l.Count ? homeCol.Children.IndexOf(l[homeAt]) : l.Count > 0 ? homeCol.Children.IndexOf(l[l.Count - 1]) + 1 : 0, taken); gap = null; taken = null; homeCol = null;
            ghost.BeginAnimation(OpacityProperty, null); Fill();
        }
        void Drag(Border b, string id)
        {
            Lift(b, id, TranslatePoint(grab, air)); if (gap == null) return;
            EventHandler step = delegate { if (PresentationSource.FromVisual(air) == null) return; Native.POINT p; if (Native.GetCursorPos(out p)) CarryTo(air.PointFromScreen(new Point(p.X, p.Y))); };
            GiveFeedbackEventHandler hand = delegate(object o, GiveFeedbackEventArgs e) { if (e.Effects == DragDropEffects.None) return; e.UseDefaultCursors = false; Mouse.SetCursor(Cursors.SizeAll); e.Handled = true; };
            CompositionTarget.Rendering += step; GiveFeedback += hand; try { DragDrop.DoDragDrop(this, new DataObject("NeoRing.Card", id), DragDropEffects.Move); } finally { CompositionTarget.Rendering -= step; GiveFeedback -= hand; Land(); }
        }
    }
}
