// Общий неоновый вид: рамка окон, вопрос «да/нет», меню в трее.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using WF = System.Windows.Forms;
using GD = System.Drawing;

namespace NeoRing
{
    // Вместо рамки: тёмная дымка, которая к краям растворяется в рабочем столе. Внутри она плотная, чтобы текст читался поверх значков.
    class NeoFrame : FrameworkElement
    {
        public const double Pad = 14; public bool Clear; // Clear: видно только содержимое, дымки вокруг нет
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 90 || h < 90) return;
            // Невидимая кромка: за неё можно тянуть, меняя размер.
            d.DrawRectangle(null, new Pen(new SolidColorBrush(Hue.Argb(1, 0, 0, 0)), 12), new Rect(Pad, Pad, w - 2 * Pad, h - 2 * Pad));
            if (Clear) return;
            var haze = new SolidColorBrush(Hue.Argb(0x26, 0x0A, 0x11, 0x1E)); haze.Freeze();
            for (int i = 0; i < 17; i++) { double m = 1 + i * 1.9; d.DrawRoundedRectangle(haze, null, new Rect(m, m, w - 2 * m, h - 2 * m), 44 - i, 44 - i); }
            double r = Math.Min(190, Math.Min(w, h) / 2 - 24); if (r < 30) return;
            Tint(d, new Point(r + 24, r + 24), r, Hue.Rgb(0xFF, 0x3D, 0xA8)); Tint(d, new Point(w - r - 24, h - r - 24), r, Hue.Rgb(0x22, 0xE6, 0xFF));
        }
        static void Tint(DrawingContext d, Point o, double r, Color c)
        {
            var b = new RadialGradientBrush(Color.FromArgb(0x1C, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B)); b.Freeze(); d.DrawEllipse(b, null, o, r, r);
        }
    }

    // Вращающийся «реактор» рядом с заголовком.
    class NeoCore : FrameworkElement
    {
        public NeoCore()
        {
            Width = Height = 40;
            if (!SystemParameters.ClientAreaAnimation) return;
            var turn = new RotateTransform(0, 20, 20); RenderTransform = turn;
            Loaded += delegate { turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(6))) { RepeatBehavior = RepeatBehavior.Forever }); };
            Unloaded += delegate { turn.BeginAnimation(RotateTransform.AngleProperty, null); };
        }
        protected override void OnRender(DrawingContext d)
        {
            var o = new Point(20, 20); Brush cy = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), mg = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8));
            d.DrawEllipse(new SolidColorBrush(Hue.Argb(0xDB, 9, 13, 24)), null, o, 20, 20);
            d.DrawEllipse(null, new Pen(cy, 2) { DashStyle = new DashStyle(new double[] { 11, 6 }, 0) }, o, 17, 17);
            d.DrawEllipse(null, new Pen(mg, 2) { DashStyle = new DashStyle(new double[] { 15, 5 }, 0) }, o, 11, 11);
            d.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(Hue.Argb(0x60, 0x22, 0xE6, 0xFF)), 5), o, 4, 4);
        }
    }

    class NeoWindow : Window
    {
        readonly TextBlock caption = new TextBlock { FontSize = 20, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        DockPanel head; readonly NeoFrame frame = new NeoFrame();
        readonly ContentControl body = new ContentControl { Focusable = false };

        public NeoWindow(string title, bool resizable)
        {
            Resources.MergedDictionaries.Add(Settings.Skin());
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; UseLayoutRounding = true;
            FontFamily = new FontFamily("Bahnschrift, Segoe UI"); FontSize = 14; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = resizable ? ResizeMode.CanResize : ResizeMode.CanMinimize;
            if (resizable) WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), ResizeBorderThickness = new Thickness(NeoFrame.Pad + 5) });
            Caption(title);
            Loaded += delegate { if (ShowActivated && Owner == null) { opened.Add(this); if (ground == IntPtr.Zero) ground = Native.GetForegroundWindow(); Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(Arrange)); } };
            Loaded += delegate { Bloom(); }; Closed += delegate { opened.Remove(this); }; IsVisibleChanged += delegate { if (IsVisible) watch.Start(); };
            // Раскрытый список и вопрос «да/нет» закрываются по Esc сами, сюда нажатие тогда не доходит.
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape && Owner == null) { e.Handled = true; HideAll(); if (!opened.Contains(this)) Away(); } };
            StateChanged += delegate { if (WindowState == WindowState.Normal) Dispatcher.BeginInvoke(new Action(Arrange)); };

            var close = Sys("\uE8BB", "Закрыть"); var min = Sys("\uE921", "Свернуть"); grow = Sys("\uE922", "Развернуть на весь экран"); grow.Visibility = Visibility.Collapsed; grow.Click += delegate { Full(!full.HasValue); };
            close.Click += delegate { Close(); }; min.Click += delegate { WindowState = WindowState.Minimized; };
            var bar = new DockPanel { Background = Brushes.Transparent, Height = 44, Margin = new Thickness(NeoFrame.Pad + 22, NeoFrame.Pad + 8, NeoFrame.Pad + 22, 0) };
            DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(grow, Dock.Right); DockPanel.SetDock(min, Dock.Right);
            var core = new NeoCore { Margin = new Thickness(0, 0, 8, 0) }; DockPanel.SetDock(core, Dock.Left); Plate(caption); caption.HorizontalAlignment = HorizontalAlignment.Left;
            bar.Children.Add(close); bar.Children.Add(grow); bar.Children.Add(min); bar.Children.Add(core); bar.Children.Add(caption);
            bar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ClickCount == 2 && grow.Visibility == Visibility.Visible) Full(!full.HasValue); else Carry(e); };

            head = bar; var inner = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); inner.Children.Add(bar);
            body.Margin = new Thickness(NeoFrame.Pad + 22, 8, NeoFrame.Pad + 22, NeoFrame.Pad + 22); inner.Children.Add(body);
            var root = new Grid { RenderTransformOrigin = new Point(.5, .5) };
            root.Children.Add(frame); root.Children.Add(inner);
            Content = root;
            skin = root;
            if (SystemParameters.ClientAreaAnimation && !Blooms)
            {
                var z = new ScaleTransform(); root.RenderTransform = z;
                Loaded += delegate
                {
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var time = new Duration(TimeSpan.FromMilliseconds(220));
                    root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time));
                    z.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(.94, 1, time) { EasingFunction = ease });
                    z.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.94, 1, time) { EasingFunction = ease });
                };
            }
        }
        // ---- на весь экран ----
        // full: где окно стояло до этого. Панель задач остаётся видна.
        readonly Button grow; Rect? full;
        protected void Growable() { grow.Visibility = Visibility.Visible; }
        void Full(bool on)
        {
            if (on == full.HasValue) return;
            if (!on) { Rect r = full.Value; full = null; Width = r.Width; Height = r.Height; Left = r.X; Top = r.Y; }
            else
            {
                // Кольцу рядом с таким окном места нет: оно закрывается, а окно остаётся.
                if (App.RingOpen) { bool p = pinned; pinned = true; try { App.CloseRing(); } finally { pinned = p; } }
                var mi = new Native.MONITORINFO(); mi.size = System.Runtime.InteropServices.Marshal.SizeOf(mi); IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle; Native.RECT me = Box(this);
                if (!Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (me.L + me.R) / 2, Y = (me.T + me.B) / 2 }, 2), ref mi)) return;
                full = new Rect(Left, Top, Width, Height); Native.SetWindowPos(h, IntPtr.Zero, mi.work.L, mi.work.T, mi.work.R - mi.work.L, mi.work.B - mi.work.T, 0x14);
            }
            grow.Content = on ? "\uE923" : "\uE922"; string tip = on ? "Вернуть прежний размер" : "Развернуть на весь экран"; grow.ToolTip = tip; System.Windows.Automation.AutomationProperties.SetName(grow, tip);
        }
        // ---- окна NeoRing не ложатся друг на друга ----
        static readonly List<NeoWindow> opened = new List<NeoWindow>();
        // Окна видны, только пока человек в NeoRing: закрылось кольцо, нажат Esc или впереди оказалась другая программа — они прячутся.
        // Ничего не пропадает: написанное и запущенная работа остаются, а следующий вызов кольца возвращает окна.
        bool away, once; double wide; static IntPtr ground; // once: вопрос «да/нет», его не возвращают; ground: что было впереди, когда окно показали
        static readonly System.Windows.Threading.DispatcherTimer watch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        // Blooms: окно раскрывается и гаснет теми же движениями, что и кольцо.
        protected virtual bool Blooms { get { return GetType() != typeof(NeoWindow); } } // вопрос «да/нет» появляется спокойно
        // Moving: окно ещё раскрывается или уже гаснет. Settled: встало на место, Fading: начало гаснуть.
        protected bool Moving { get; private set; }
        protected virtual void Settled() { }
        protected virtual void Fading() { }
        void Coming() { if (Blooms && SystemParameters.ClientAreaAnimation) Moving = true; }
        // Закреплённое окно остаётся на экране, когда NeoRing закрывается, и лежит поверх других программ.
        bool pinned; protected bool Pinned { get { return pinned; } set
            {
                pinned = value; Topmost = value; IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                for (int i = 0; i < 3 && ((Native.GetWindowLong(h, -20) & 8) != 0) != value; i++) { Native.SetWindowPos(h, new IntPtr(value ? -2 : -1), 0, 0, 0, 0, 0x13); Native.SetWindowPos(h, new IntPtr(value ? -1 : -2), 0, 0, 0, 0, 0x13); } // первый раз Windows поднимает только страницу внутри окна
            }
        }
        readonly Grid skin;
        class RingEase : EasingFunctionBase { protected override double EaseInCore(double q) { return Math.Max(0, 1 + 2.4 * Math.Pow(q - 1, 3) + 1.4 * Math.Pow(q - 1, 2)); } protected override Freezable CreateInstanceCore() { return new RingEase(); } }
        void Bloom()
        {
            if (!Blooms || !SystemParameters.ClientAreaAnimation) return;
            Moving = true; var z = new ScaleTransform(); var r = new RotateTransform(); var both = new TransformGroup(); both.Children.Add(z); both.Children.Add(r); skin.RenderTransform = both;
            var time = new Duration(TimeSpan.FromMilliseconds(420)); var ease = new RingEase { EasingMode = EasingMode.EaseIn }; var grow = new DoubleAnimation(0, 1, time) { EasingFunction = ease };
            grow.Completed += delegate { if (skin.RenderTransform != both) return; skin.RenderTransform = Transform.Identity; Moving = false; Settled(); };
            skin.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time)); r.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-40, 0, time) { EasingFunction = ease });
            z.BeginAnimation(ScaleTransform.ScaleXProperty, grow); z.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        }
        void Fade()
        {
            Moving = true; Fading(); var z = new ScaleTransform(); skin.RenderTransform = z; var time = new Duration(TimeSpan.FromMilliseconds(160)); var grow = new DoubleAnimation(1, 1.12, time);
            var fade = new DoubleAnimation(0, time); fade.Completed += delegate { if (away && skin.RenderTransform == z) Hide(); };
            z.BeginAnimation(ScaleTransform.ScaleXProperty, grow); z.BeginAnimation(ScaleTransform.ScaleYProperty, grow); skin.BeginAnimation(OpacityProperty, fade);
        }
        protected virtual void Away() { if (once) { Close(); return; } away = true; if (Blooms && SystemParameters.ClientAreaAnimation && IsVisible && WindowState == WindowState.Normal) Fade(); else Hide(); }
        protected virtual bool Aside { get { return true; } } // встаёт сбоку от кольца; иначе ждёт, пока его позовут
        public bool Hidden { get { return away; } }
        public static int Busy1; // пока открыто своё чёрное окно с паролем, прятаться нельзя
        public void Wake()
        {
            ground = Native.GetForegroundWindow(); bool was = away; away = false; front = this; if (was) Coming(); if (!IsVisible) Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; if (was) { Arrange(); Bloom(); }
            Native.Keys(0xE8); Activate(); // иначе Windows может оставить окно позади текущего
        }
        static NeoWindow() { watch.Tick += delegate { Guard(Native.GetForegroundWindow()); }; }
        static readonly HashSet<string> Shell = new HashSet<string> { "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "ForegroundStaging", "LockScreenControllerProxyWindow", "#32768" };
        static void Guard(IntPtr h)
        {
            if (!opened.Any(w => w.IsVisible)) { watch.Stop(); return; } uint pid; if (App.RingOpen || Busy1 > 0 || h == IntPtr.Zero || Native.GetWindowThreadProcessId(h, out pid) == 0) return;
            if (pid == System.Diagnostics.Process.GetCurrentProcess().Id || Web.Ours(pid)) { ground = h; return; } if (h == ground) return;
            var c = new System.Text.StringBuilder(64); Native.GetClassName(h, c, c.Capacity); if (Shell.Contains(c.ToString())) return; // панель задач и переключатель окон ещё не другая программа
            HideAll();
        }
        public static bool Any { get { return opened.Any(w => w.away || w.IsVisible); } }
        // Кольцо открылось: окна возвращаются и встают по бокам от него.
        // Кому рядом с кольцом тесно, тот ждёт: кольцо подвинется, только когда кнопку мыши отпустят (all).
        public static void Return(bool all)
        {
            foreach (NeoWindow w in opened.ToList())
            {
                if (!all && w.away && w.Aside && w.Need > Room) continue;
                if (!w.Aside) { if (w.IsVisible) w.Away(); continue; } if (w.away) { w.away = false; w.Coming(); bool a = w.ShowActivated; w.ShowActivated = false; w.Show(); w.ShowActivated = a; w.Bloom(); }
                if (w.WindowState == WindowState.Normal) w.Arrange();
            }
            if (opened.Any(w => w.IsVisible)) watch.Start();
        }
        // Закреплённое окно уступает кольцу место, а когда кольцо закрылось, возвращается туда, где стояло.
        Rect? spot; protected bool Lent { get { return spot.HasValue; } }
        public static void Restore() { foreach (NeoWindow w in opened) { if (w.spot.HasValue && w.pinned && w.WindowState == WindowState.Normal) { w.wide = 0; w.Width = w.spot.Value.Width; w.Height = w.spot.Value.Height; w.Left = w.spot.Value.X; w.Top = w.spot.Value.Y; } w.spot = null; } }
        public static bool Waiting { get { return opened.Any(w => w.away && w.Aside); } }
        // Сколько места нужно окну сбоку от кольца: Need, чтобы ничего не обрезалось, Best, чтобы было удобно.
        static NeoWindow front; public static double Room = double.PositiveInfinity;
        protected virtual double Need { get { return SizeToContent == SizeToContent.Manual || SizeToContent == SizeToContent.Height ? MinWidth : ActualWidth; } }
        protected virtual double Best { get { return Need; } }
        static List<NeoWindow> Seen1 { get { return opened.Where(w => w.IsVisible && !w.away && w.WindowState == WindowState.Normal).ToList(); } }
        public static double Wants(bool best = true) { var l = Seen1; return l.Count == 0 ? 0 : l.Max(w => best && w == front ? Math.Max(w.Need, w.Best) : w.Need); }
        public static void Rearrange() { foreach (NeoWindow w in Seen1.OrderBy(x => x == front)) w.Arrange(); }
        public static void HideAll()
        {
            foreach (NeoWindow w in opened.ToList()) { if (w.away || w.pinned) continue; foreach (Window q in w.OwnedWindows.OfType<NeoWindow>().ToList()) q.Close(); w.Away(); }
        }
        // Общие для всех окон мягкие формы: Calm — реплика или карточка, Mine — своя реплика.
        public static readonly CornerRadius Round = new CornerRadius(18);
        public static readonly Brush Calm = Frozen(0x1F, 0x7F, 0xC8, 0xE8), Mine = Frozen(0x42, 0xFF, 0x3D, 0xA8), Cyan = Frozen(0xFF, 0x22, 0xE6, 0xFF);
        static Brush Frozen(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Hue.Argb(a, r, g, b)); x.Freeze(); return x; }
        // Окно без заголовка и дымки: видно только то, что внутри.
        protected void Naked() { frame.Clear = true; frame.InvalidateVisual(); head.Visibility = Visibility.Collapsed; body.Margin = new Thickness(NeoFrame.Pad); }
        // Места нет. 0: свернуть тех, кто мешает; 1: окна потеснились, искать место снова; 2: лечь сверху.
        bool kept; protected bool Kept { get { return kept; } } // место выбрал человек: окно уступает только кольцу
        protected void Carry(MouseEventArgs e) { if (e.LeftButton != MouseButtonState.Pressed || full.HasValue) return; double x = Left, y = Top; DragMove(); if (Left != x || Top != y) kept = true; }
        protected virtual int Crowded(Native.RECT work, Native.RECT? ring, double dpi) { return 0; }
        static Native.RECT Box(Window w) { Native.RECT r; Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(w).Handle, out r); return r; }
        static bool Cross(Native.RECT a, Native.RECT b) { return a.L < b.R && b.L < a.R && a.T < b.B && b.T < a.B; }
        // Встать на ближайшее свободное место. Если места на экране нет, мешающие окна сворачиваются.
        public static Native.RECT? Ring; // место открытого кольца: окна встают сбоку от него
        public static Native.RECT[] Boxes() { return opened.Where(w => w.IsVisible && !w.away && w.WindowState == WindowState.Normal).Select(w => Box(w)).ToArray(); }
        // Сколько места по ширине есть для окна; без кольца оно не ограничено.
        protected virtual void Narrow(double max) { if (Width > max) { if (wide == 0) wide = Width; Width = max; } else if (wide > 0 && max >= wide) { Width = wide; wide = 0; } }
        public void Arrange()
        {
            if (!opened.Contains(this) || WindowState != WindowState.Normal) return;
            if (full.HasValue) { if (!Ring.HasValue) return; Full(false); UpdateLayout(); } // рядом с кольцом окно снова обычное
            Native.RECT me = Box(this); var mi = new Native.MONITORINFO(); mi.size = System.Runtime.InteropServices.Marshal.SizeOf(mi);
            if (!Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (me.L + me.R) / 2, Y = (me.T + me.B) / 2 }, 2), ref mi)) return;
            Native.RECT? ring = Ring;
            // Кольцо на другом экране: окно идёт к нему, если его не поставили туда, где оно есть, нарочно.
            if (ring.HasValue && !Cross(ring.Value, mi.work) && !kept && !pinned)
            {
                var o = new Native.MONITORINFO(); o.size = mi.size; IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (ring.Value.L + ring.Value.R) / 2, Y = (ring.Value.T + ring.Value.B) / 2 }, 2), ref o))
                {
                    Native.SetWindowPos(h, IntPtr.Zero, o.work.L + 1, o.work.T + 1, 0, 0, 0x15); UpdateLayout(); me = Box(this); mi = o; // сначала перейти: у экрана может быть другой масштаб
                    Native.SetWindowPos(h, IntPtr.Zero, (o.work.L + o.work.R - me.R + me.L) / 2, (o.work.T + o.work.B - me.B + me.T) / 2, 0, 0, 0x15); me = Box(this);
                }
            }
            if (ring.HasValue && !Cross(ring.Value, mi.work)) ring = null;
            if (pinned && ring.HasValue) { if (!Cross(ring.Value, me)) return; if (!spot.HasValue) spot = new Rect(Left, Top, Width, Height); }
            if (Kept && !(ring.HasValue && Cross(ring.Value, me))) return;
            Narrow(ring.HasValue ? Math.Max(ring.Value.L - mi.work.L, mi.work.R - ring.Value.R) / VisualTreeHelper.GetDpi(this).DpiScaleX : double.PositiveInfinity);
            UpdateLayout(); me = Box(this);
            var stay = new List<Native.RECT>(); if (ring.HasValue) stay.Add(ring.Value);
            var others = opened.Where(w => w != this && w.IsVisible && !w.away && w.WindowState == WindowState.Normal).ToList();
            Native.RECT to; bool free = Spot(mi.work, me, others.Select(Box).Concat(stay).ToList(), out to);
            int way = free ? 0 : Crowded(mi.work, ring, VisualTreeHelper.GetDpi(this).DpiScaleX);
            if (way == 1) { UpdateLayout(); me = Box(this); free = Spot(mi.work, me, others.Select(Box).Concat(stay).ToList(), out to); }
            if (!free) Spot(mi.work, me, stay, out to);
            Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, IntPtr.Zero, to.L, to.T, 0, 0, 0x15);
            // Мешающее окно сначала отходит на свободное место и сворачивается, только если такого нет.
            if (!free && way != 2) foreach (NeoWindow w in others) if (!w.pinned && Cross(to, Box(w)))
            {
                Native.RECT q; if (Spot(mi.work, Box(w), others.Where(x => x != w).Select(Box).Concat(stay).Concat(new[] { to }).ToList(), out q)) Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(w).Handle, IntPtr.Zero, q.L, q.T, 0, 0, 0x15);
                else w.WindowState = WindowState.Minimized;
            }
        }
        public static bool Spot(Native.RECT area, Native.RECT me, List<Native.RECT> others, out Native.RECT best)
        {
            int w = me.R - me.L, h = me.B - me.T, x0 = Math.Max(area.L, Math.Min(area.R - w, me.L)), y0 = Math.Max(area.T, Math.Min(area.B - h, me.T));
            var xs = new List<int> { x0, area.L, area.R - w }; var ys = new List<int> { y0, area.T, area.B - h };
            foreach (Native.RECT o in others) { xs.Add(o.L - w); xs.Add(o.R); ys.Add(o.T - h); ys.Add(o.B); }
            best = new Native.RECT { L = x0, T = y0, R = x0 + w, B = y0 + h }; double min = double.MaxValue;
            foreach (int x in xs) foreach (int y in ys)
            {
                var r = new Native.RECT { L = x, T = y, R = x + w, B = y + h }; double d = Math.Pow(x - x0, 2) + Math.Pow(y - y0, 2);
                if (d >= min || (x != x0 || y != y0) && (x < area.L || r.R > area.R || h <= area.B - area.T && (y < area.T || r.B > area.B)) || others.Any(o => Cross(r, o))) continue;
                best = r; min = d;
            }
            return min < double.MaxValue;
        }

        static Button Sys(string glyph, string tip) { var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Width = 34, Height = 30, Padding = new Thickness(0), Margin = new Thickness(8, 0, 0, 0), ToolTip = tip, Focusable = false }; System.Windows.Automation.AutomationProperties.SetName(b, tip); return b; }
        protected void Caption(string s) { Title = s; caption.Text = s; }
        protected UIElement Body { set { body.Content = value; } }

        public static readonly Brush Dark = new SolidColorBrush(Hue.Argb(0xDB, 9, 13, 24));
        // Текст, лежащий прямо на рабочем столе: тёмная подложка по размеру строки, у пустого текста её нет.
        public static TextBlock Plate(TextBlock t)
        {
            var s = new Style(typeof(TextBlock));
            s.Setters.Add(new Setter(TextBlock.BackgroundProperty, new DynamicResourceExtension("plate"))); s.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(8, 4, 8, 4)));
            s.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Hue.Rgb(0xD8, 0xF6, 0xFF))));
            var e = new Trigger { Property = TextBlock.TextProperty, Value = "" }; e.Setters.Add(new Setter(TextBlock.BackgroundProperty, Brushes.Transparent)); s.Triggers.Add(e);
            t.Style = s; return t;
        }

        public static bool Confirm(Window owner, string text, string yes)
        {
            var w = new NeoWindow("Подождите", false) { Owner = owner, WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, Topmost = owner == null, SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false, once = true };
            var ok = new Button { Content = yes, Margin = new Thickness(0, 0, 8, 0) }; var no = new Button { Content = "Отмена", IsCancel = true, IsDefault = true };
            ok.Click += delegate { w.DialogResult = true; };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) }; row.Children.Add(ok); row.Children.Add(no);
            var p = new StackPanel { Width = 360 }; p.Children.Add(Plate(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 21 })); p.Children.Add(row);
            w.Body = p;
            return w.ShowDialog() == true;
        }
    }

    // Меню значка в трее.
    class NeoMenu : WF.ToolStripProfessionalRenderer
    {
        class Colors : WF.ProfessionalColorTable
        {
            static readonly GD.Color Bg = Hue.Gd(9, 13, 24), Hot = Hue.Gd(92, 30, 70), Line = Hue.Gd(20, 30, 48), Pink = Hue.Gd(255, 61, 168);
            public override GD.Color ToolStripDropDownBackground { get { return Bg; } }
            public override GD.Color ImageMarginGradientBegin { get { return Bg; } }
            public override GD.Color ImageMarginGradientMiddle { get { return Bg; } }
            public override GD.Color ImageMarginGradientEnd { get { return Bg; } }
            public override GD.Color MenuBorder { get { return Line; } }
            public override GD.Color MenuItemBorder { get { return Hot; } }
            public override GD.Color MenuItemSelected { get { return Hot; } }
            public override GD.Color CheckBackground { get { return Pink; } }
            public override GD.Color CheckSelectedBackground { get { return Pink; } }
        }
        public NeoMenu() : base(new Colors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e) { e.TextColor = Hue.Gd(216, 246, 255); base.OnRenderItemText(e); }
    }
}
