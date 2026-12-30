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

    // Бледная подсказка в пустом поле. Стоит ровно там, где появится первая буква: место берём у самого поля.
    static class Hint
    {
        public static void Follow(TextBlock t, TextBox box)
        {
            t.HorizontalAlignment = HorizontalAlignment.Left; t.VerticalAlignment = VerticalAlignment.Top; t.IsHitTestVisible = false;
            Action put = delegate
            {
                var on = t.Parent as UIElement; if (on == null || !box.IsLoaded || box.ActualWidth == 0 || box.Text.Length > 0) return; Rect r = box.GetRectFromCharacterIndex(0); if (r.IsEmpty || double.IsInfinity(r.X) || double.IsNaN(r.X)) return;
                Point p = box.TranslatePoint(r.TopLeft, on); double line = double.IsNaN(t.LineHeight) ? t.FontFamily.LineSpacing * t.FontSize : t.LineHeight; var m = new Thickness(Math.Max(0, p.X), Math.Max(0, p.Y + (r.Height - line) / 2), 12, 0); if (t.Margin != m) t.Margin = m;
                double room = box.ActualHeight - r.Y; t.MaxHeight = Math.Max(1, Math.Floor((room + 1) / line)) * line + 1; // только целые строки, за край поля не выходит
            };
            Action soon = delegate { t.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (box.Text.Length == 0) box.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, put); };
            box.Loaded += delegate { soon(); }; box.SizeChanged += delegate { soon(); }; box.IsVisibleChanged += delegate { soon(); }; box.TextChanged += delegate { soon(); };
        }
    }

    partial class NeoWindow : Window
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
            Caption(title); SourceInitialized += delegate { System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle).AddHook(Mute); };
            Loaded += delegate { if ((ShowActivated || Quiet) && Owner == null) { opened.Add(this); if (ground == IntPtr.Zero) ground = Native.GetForegroundWindow(); if (Quiet) { kept = true; return; } Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(Arrange)); } };
            Loaded += delegate { Bloom(); }; Closed += delegate { opened.Remove(this); }; FitWatch(); ScaleWatch(); Activated += delegate { Dispatcher.BeginInvoke(new Action(Topping)); }; IsVisibleChanged += delegate { if (IsVisible) watch.Start(); };
            // Раскрытый список и вопрос «да/нет» закрываются по Esc сами, сюда нажатие тогда не доходит.
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape && Owner == null) { e.Handled = true; HideAll(); if (!opened.Contains(this)) Away(); } };
            StateChanged += delegate { if (WindowState == WindowState.Normal) Dispatcher.BeginInvoke(new Action(Arrange)); else if (WindowState == WindowState.Maximized) Dispatcher.BeginInvoke(new Action(Snapped)); };

            var close = Sys("\uE8BB", "Закрыть"); var min = Sys("\uE921", "Свернуть"); grow = Sys("\uE922", "Развернуть на весь экран"); grow.Visibility = resizable ? Visibility.Visible : Visibility.Collapsed; Loaded += delegate { if (SizeToContent != SizeToContent.Manual || Owner != null) grow.Visibility = Visibility.Collapsed; }; grow.Click += delegate { Full(!full.HasValue); };
            var send = Sys("\uE724", "Промт в сессию"); send.Click += delegate { App.ShowPrompt(); }; Loaded += delegate { if (this is HandoffWindow || System.Windows.Interop.ComponentDispatcher.IsThreadModal) send.Visibility = Visibility.Collapsed; };
            pin0 = Sys("\uE718", ""); pin0.Click += delegate { Pinned = !pinned; }; Pin0(); Loaded += delegate { if (!PinShown || Owner != null || System.Windows.Interop.ComponentDispatcher.IsThreadModal) pin0.Visibility = Visibility.Collapsed; };
            close.Click += delegate { Close(); }; min.Click += delegate { WindowState = WindowState.Minimized; };
            var bar = new DockPanel { Background = Brushes.Transparent, Height = 44, Margin = new Thickness(NeoFrame.Pad + 22, NeoFrame.Pad + 8, NeoFrame.Pad + 22, 0) };
            DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(grow, Dock.Right); DockPanel.SetDock(min, Dock.Right); DockPanel.SetDock(send, Dock.Right); DockPanel.SetDock(pin0, Dock.Right); seats = Sys("\uE80A", "Расположение полей и кнопок"); seats.Click += delegate { Shelf1(shelf == null || shelf.Visibility != Visibility.Visible); }; DockPanel.SetDock(seats, Dock.Right); seats.Visibility = Visibility.Collapsed; Loaded += delegate { if (isles.Count > 0) seats.Visibility = Visibility.Visible; };
            Plate(caption); caption.HorizontalAlignment = HorizontalAlignment.Left;
            bar.Children.Add(close); bar.Children.Add(grow); bar.Children.Add(min); bar.Children.Add(send); bar.Children.Add(pin0); bar.Children.Add(seats); bar.Children.Add(caption); caption.TextTrimming = TextTrimming.CharacterEllipsis;
            bar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ClickCount == 2 && grow.Visibility == Visibility.Visible) Full(!full.HasValue); else Carry(e); };

            head = bar; tools = bar; inner = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); inner.Children.Add(bar);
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
        readonly Button grow, pin0, seats; Rect? full;
        // ---- масштаб, как в телефоне: за уголок окно со всем содержимым становится больше или меньше ----
        readonly DockPanel inner, tools; double zoomed = 1; bool hold; Point grab; Size taken; double before;
        protected double Zoomed { get { return zoomed; } }
        // Рамка вокруг окна не растёт, поэтому размеры пересчитываются за её вычетом.
        protected double Big(double v) { return 2 * NeoFrame.Pad + (v - 2 * NeoFrame.Pad) * zoomed; }
        protected double Plain(double v) { return 2 * NeoFrame.Pad + (v - 2 * NeoFrame.Pad) / zoomed; }
        protected void SetZoom(double z) { zoomed = z; inner.LayoutTransform = new ScaleTransform(z, z); double m = NeoFrame.Pad * (1 - z); inner.Margin = new Thickness(m); }
        protected void Size1(double w, double h) { Width = Math.Max(MinWidth, w); Height = Math.Max(MinHeight, h); wide = 0; }
        protected void Unfull() { if (full.HasValue) Full(false); } protected bool Spread { get { return full.HasValue; } } protected void Spread1() { Full(!full.HasValue); }
        protected Button Tool(string glyph, string tip) { var b = Sys(glyph, tip); DockPanel.SetDock(b, Dock.Right); tools.Children.Insert(tools.Children.Count - 1, b); return b; }
        protected void GrowShown(bool yes) { grow.Visibility = yes ? Visibility.Visible : Visibility.Collapsed; }
        // drag: окно тянут, масштаб меняется вживую; done: отпустили.
        protected void Corner(Action<double> drag, Action done)
        {
            var path = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 14 2 L 2 14 M 14 8 L 8 14"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Stroke = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var g = new Border { Child = path, Background = Brushes.Transparent, Width = 30, Height = 30, Cursor = Cursors.SizeNWSE, ToolTip = "Потяните: всё окно станет крупнее или мельче. За края окна меняется его форма", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, NeoFrame.Pad + 6, NeoFrame.Pad + 6) }; System.Windows.Automation.AutomationProperties.SetName(g, "Масштаб окна");
            Func<MouseEventArgs, Point> at = e => { Point p = PointToScreen(e.GetPosition(this)); double d = VisualTreeHelper.GetDpi(this).DpiScaleX; return new Point(p.X / d, p.Y / d); };
            g.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; Unfull(); grab = at(e); taken = new Size(ActualWidth, ActualHeight); before = zoomed; hold = g.CaptureMouse(); };
            g.MouseMove += delegate(object o, MouseEventArgs e) { if (!hold) return; Point p = at(e); drag(before * (taken.Width + taken.Height + p.X - grab.X + p.Y - grab.Y) / (taken.Width + taken.Height)); };
            g.MouseLeftButtonUp += delegate { g.ReleaseMouseCapture(); }; g.LostMouseCapture += delegate { if (hold) { hold = false; done(); } };
            WindowChrome.SetIsHitTestVisibleInChrome(g, true); ((Grid)Content).Children.Add(g);
        }
        protected void Growable() { grow.Visibility = Visibility.Visible; }
        // Окно без рамки занимает экран вплотную, и за края его тогда не тянут.
        Thickness? slim; Thickness rim; // тонкая рамка: без полей вокруг содержимого, rim: за какую кромку тянут, чтобы изменить размер
        protected void Slim(Thickness? margin, Thickness edge) { slim = margin; rim = edge; if (!Spread) Bare1(false); }
        void Bare1(bool on) { if (!frame.Clear) return; body.Margin = on ? new Thickness(4) : slim ?? new Thickness(NeoFrame.Pad); WindowChrome c = WindowChrome.GetWindowChrome(this); if (c != null) c.ResizeBorderThickness = on ? new Thickness(0) : slim.HasValue ? rim : new Thickness(NeoFrame.Pad + 5); }
        // Окно притянули к верху экрана, и Windows раскрыла его сама. NeoRing такого вида не знает: страницы и программы внутри пропадают, поэтому раскрываем по-своему, на том же экране.
        void Snapped()
        {
            if (WindowState != WindowState.Maximized) return; Native.RECT r = Box(this); WindowState = WindowState.Normal; if (!full.HasValue && ResizeMode == ResizeMode.CanResize && grow.Visibility == Visibility.Visible) Full(true, new Native.POINT { X = (r.L + r.R) / 2, Y = (r.T + r.B) / 2 });
        }
        // Показать окно. Раскрытое самой Windows нельзя показать «без внимания»: на этом программа падала целиком.
        void Show1(bool quiet) { bool a = ShowActivated; ShowActivated = WindowState == WindowState.Maximized || a && !quiet; try { Show(); } finally { ShowActivated = a; } }
        void Full(bool on, Native.POINT? at = null)
        {
            if (on == full.HasValue) return;
            if (!on) { Rect r = full.Value; full = null; Bare1(false); Width = r.Width; Height = r.Height; Left = r.X; Top = r.Y; }
            else
            {
                // Кольцу рядом с таким окном места нет: оно закрывается, а окно остаётся. Закреплённое кольцо никуда не уходит и лежит сверху.
                if (App.RingOpen && !App.RingFixed) { bool p = pinned; pinned = true; try { App.CloseRing(); } finally { pinned = p; } }
                var mi = new Native.MONITORINFO(); mi.size = System.Runtime.InteropServices.Marshal.SizeOf(mi); IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle; Native.RECT me = Box(this);
                if (!Native.GetMonitorInfo(Native.MonitorFromPoint(at ?? new Native.POINT { X = (me.L + me.R) / 2, Y = (me.T + me.B) / 2 }, 2), ref mi)) return;
                full = new Rect(Left, Top, Width, Height); Bare1(true); Native.SetWindowPos(h, IntPtr.Zero, mi.work.L, mi.work.T, mi.work.R - mi.work.L, mi.work.B - mi.work.T, 0x14); App.RaiseRing();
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
        protected bool Quiet; // окно вернулось само при запуске: не забирает клавиатуру и встаёт туда, где стояло
        protected virtual void Settled() { }
        protected virtual void Fading() { }
        void Coming() { if (Blooms && SystemParameters.ClientAreaAnimation) Moving = true; }
        // Булавка есть у каждого окна. PinShown: false, если у окна своя.
        protected virtual bool PinShown { get { return true; } } protected virtual string PinTip { get { return "Закрепить: окно останется на экране, когда NeoRing закроется"; } }
        void Pin0() { string s = pinned ? "Закреплено на экране. Нажмите, чтобы отпустить" : PinTip; pin0.Content = pinned ? "\uE840" : "\uE718"; if (pinned) { pin0.Background = new SolidColorBrush(Hue.Rgb(0xC2, 0x2F, 0x80)); pin0.Foreground = Brushes.White; } else { pin0.ClearValue(BackgroundProperty); pin0.ClearValue(ForegroundProperty); } pin0.ToolTip = s; System.Windows.Automation.AutomationProperties.SetName(pin0, s); }
        // Закреплённое окно остаётся на экране, когда NeoRing закрывается, и лежит поверх других программ.
        bool pinned; protected bool Pinned { get { return pinned; } set
            {
                pinned = value; Topmost = value; Pin0(); IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                for (int i = 0; i < 3 && ((Native.GetWindowLong(h, -20) & 8) != 0) != value; i++) { Native.SetWindowPos(h, new IntPtr(value ? -2 : -1), 0, 0, 0, 0, 0x13); Native.SetWindowPos(h, new IntPtr(value ? -1 : -2), 0, 0, 0, 0, 0x13); } if (value) Topping(); // первый раз Windows поднимает только страницу внутри окна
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
            ground = Native.GetForegroundWindow(); bool was = away; away = false; front = this; if (was) Coming(); if (!IsVisible) Show1(false); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; if (was) { Arrange(); Bloom(); }
            Native.Keys(0xE8); Activate(); // иначе Windows может оставить окно позади текущего
        }
        static NeoWindow() { watch.Tick += delegate { Guard(Native.GetForegroundWindow()); }; }
        static readonly HashSet<string> Shell = new HashSet<string> { "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "ForegroundStaging", "LockScreenControllerProxyWindow", "#32768" };
        static void Guard(IntPtr h)
        {
            if (!opened.Any(w => w.IsVisible)) { watch.Stop(); return; } uint pid; if (App.RingOpen || Busy1 > 0 || h == IntPtr.Zero || Native.GetWindowThreadProcessId(h, out pid) == 0) return;
            if (pid == System.Diagnostics.Process.GetCurrentProcess().Id || Web.Ours(pid) || ProgWindow.Ours(pid) || Plug.Ours(pid)) { ground = h; return; } if (h == ground) return;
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
                if (!w.Aside) { if (w.IsVisible) w.Away(); continue; } if (w.away) { w.away = false; w.Coming(); w.Show1(true); w.Bloom(); }
                if (w.WindowState == WindowState.Normal) w.Arrange();
            }
            if (opened.Any(w => w.IsVisible)) watch.Start();
        }
        // Закреплённое окно уступает кольцу место, а когда кольцо закрылось, возвращается туда, где стояло.
        Native.RECT home; Rect? spot; protected bool Lent { get { return spot.HasValue; } }
        public static void Restore() { foreach (NeoWindow w in opened) w.Unlend(); }
        void Unlend() { if (spot.HasValue && pinned && WindowState == WindowState.Normal) { wide = 0; Width = spot.Value.Width; Height = spot.Value.Height; Left = spot.Value.X; Top = spot.Value.Y; was0 = null; } spot = null; }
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
        // Берутся заново при каждом обращении: после смены гаммы новые реплики и карточки уже в новых цветах.
        public static Brush Calm { get { return Frozen(0x1F, 0x7F, 0xC8, 0xE8); } }
        public static Brush Mine { get { return Frozen(0x42, 0xFF, 0x3D, 0xA8); } }
        public static Brush Cyan { get { return Frozen(0xFF, 0x22, 0xE6, 0xFF); } }
        static Brush Frozen(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Hue.Argb(a, r, g, b)); x.Freeze(); return x; }
        // Windows пищит, когда щёлкают по окну, которое ждёт ответа в другом окошке, и на незнакомое сочетание с Alt. NeoRing работает молча.
        static IntPtr Mute(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x20) { int v = unchecked((int)l.ToInt64()), hit = (short)(v & 0xFFFF), act = (v >> 16) & 0xFFFF; if (hit == -2 && act != 0x200) { handled = true; return new IntPtr(1); } }
            else if (msg == 0x106 && w.ToInt64() != 32) handled = true;
            else if (msg == 0x231 || msg == 0x232) { var s = System.Windows.Interop.HwndSource.FromHwnd(h); var n = s == null ? null : s.RootVisual as NeoWindow; afoot = msg == 0x231 ? n : null; if (n != null && msg == 0x232) { n.Mine1(); n.Beside1(); } } // окно взяли мышью или отпустили
            return IntPtr.Zero;
        }
        // Afoot: окно, которое сейчас несут или тянут за край. Cards: «Информация про вашу жизнь» и уведомления у кольца, в точках экрана.
        protected static NeoWindow afoot; public static NeoWindow Afoot { get { return afoot != null && afoot.IsVisible ? afoot : null; } } public static Rect[] Cards = new Rect[0];
        // Окно поставили рядом с карточкой и задели её краем: сдвигается окно, а карточка остаётся на месте. Закрыли больше половины: значит, так и хотели.
        protected void Beside1()
        {
            if (Cards.Length == 0 || full.HasValue || !IsVisible || WindowState != WindowState.Normal) return; double pad = NeoFrame.Pad * VisualTreeHelper.GetDpi(this).DpiScaleX; Rect me = Dip(Box(this)); if (me.Width <= 2 * pad || me.Height <= 2 * pad) return; me.Inflate(-pad, -pad);
            var hit = Cards.Where(c => c.IntersectsWith(me)).ToList(); if (hit.Count == 0) return; double over = 0, whole = 0; Rect u = Rect.Empty; foreach (Rect c in hit) { Rect x = Rect.Intersect(c, me); over += x.Width * x.Height; whole += c.Width * c.Height; u.Union(c); } if (over > whole * .5) return;
            var mi = new Native.MONITORINFO(); mi.size = System.Runtime.InteropServices.Marshal.SizeOf(mi); if (!Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (int)(me.X + me.Width / 2), Y = (int)(me.Y + me.Height / 2) }, 2), ref mi)) return; Rect work = Dip(mi.work), ring = Ring.HasValue ? Dip(Ring.Value) : Rect.Empty; bool near = ring.IntersectsWith(me);
            Vector best = new Vector(); double least = double.MaxValue; foreach (Vector v in new[] { new Vector(u.Left - 4 - me.Right, 0), new Vector(u.Right + 4 - me.Left, 0), new Vector(0, u.Top - 4 - me.Bottom), new Vector(0, u.Bottom + 4 - me.Top) })
            {
                Rect r = me; r.Offset(v); if (v.Length >= least || r.Left < work.Left || r.Top < work.Top || r.Right > work.Right || r.Bottom > work.Bottom || Cards.Any(c => c.IntersectsWith(r)) || !near && ring.IntersectsWith(r)) continue; least = v.Length; best = v;
            }
            if (least < double.MaxValue) { Native.RECT b = Box(this); Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, IntPtr.Zero, (int)Math.Round(b.L + best.X), (int)Math.Round(b.T + best.Y), 0, 0, 0x15); }
        }
        // Окно без заголовка и дымки: видно только то, что внутри.
        // Окно без дымки: видно только содержимое, а строка с названием и кнопками проявляется, когда она нужна.
        Border veil; protected void Ghost() { frame.Clear = true; frame.InvalidateVisual(); veil = new Border { Height = 44, CornerRadius = new CornerRadius(22), VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Margin = new Thickness(NeoFrame.Pad + 8, NeoFrame.Pad + 8, NeoFrame.Pad + 8, 0), Background = new SolidColorBrush(Hue.Argb(0xD8, 0x0B, 0x14, 0x22)) }; ((Grid)Content).Children.Insert(1, veil); }
        protected void Ghost(double o) { head.Opacity = veil.Opacity = o; } protected double HeadEnd { get { return NeoFrame.Pad + 8 + 44 + 10; } }
        protected void Naked() { frame.Clear = true; frame.InvalidateVisual(); head.Visibility = Visibility.Collapsed; body.Margin = new Thickness(NeoFrame.Pad); }
        // Места нет. 0: свернуть тех, кто мешает; 1: окна потеснились, искать место снова; 2: лечь сверху.
        bool kept; protected bool Kept { get { return kept; } } protected void Hold() { kept = true; } // место выбрал человек: окно уступает только кольцу
        protected void Carry(MouseEventArgs e) { if (e.LeftButton != MouseButtonState.Pressed || full.HasValue) return; double x = Left, y = Top; DragMove(); if (Left != x || Top != y) { kept = true; Mine1(); } }
        // Открытые окна NeoRing, кроме этого и закреплённых.
        public static List<NeoWindow> Near(NeoWindow me) { return Seen1.Where(w => w != me && !w.pinned && !w.full.HasValue).ToList(); }
        public Native.RECT Place { get { return Box(this); } }
        // Поставить окно сюда или на ближайшее свободное место: не на кольцо и не на другое окно.
        public void Put(double x, double y, double w, double h)
        {
            if (!opened.Contains(this) || !IsVisible || WindowState != WindowState.Normal) return; double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX; wide = 0; if (ResizeMode == ResizeMode.CanResize) { if (SizeToContent == SizeToContent.Manual || SizeToContent == SizeToContent.Height) Width = Math.Max(MinWidth, w / dpi); if (SizeToContent == SizeToContent.Manual) Height = Math.Max(MinHeight, h / dpi); UpdateLayout(); }
            var mi = new Native.MONITORINFO(); mi.size = System.Runtime.InteropServices.Marshal.SizeOf(mi); if (!Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (int)(x + w / 2), Y = (int)(y + h / 2) }, 2), ref mi)) return;
            Native.RECT me = Box(this), to; me = new Native.RECT { L = (int)x, T = (int)y, R = (int)x + me.R - me.L, B = (int)y + me.B - me.T }; var busy = Seen1.Where(q => q != this).Select(q => Box(q)).ToList(); if (Ring.HasValue) busy.Add(Ring.Value);
            if (!Spot(mi.work, me, busy, out to)) { Arrange(); return; } kept = true; Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, IntPtr.Zero, to.L, to.T, 0, 0, 0x15);
        }
        protected virtual int Crowded(Native.RECT work, Native.RECT? ring, double dpi) { return 0; }
        static Native.RECT Box(Window w) { Native.RECT r; Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(w).Handle, out r); return r; }
        static bool Cross(Native.RECT a, Native.RECT b) { return a.L < b.R && b.L < a.R && a.T < b.B && b.T < a.B; }
        // Встать на ближайшее свободное место. Если места на экране нет, мешающие окна сворачиваются.
        public static Native.RECT Core; // само кольцо с подписью и кнопками под ним. Закреплённое окно уступает только его, а не всю полосу экрана сверху донизу
        public static Native.RECT? Ring; // место открытого кольца: окна встают сбоку от него
        public static Native.RECT[] Boxes() { return opened.Where(w => w.IsVisible && !w.away && w.WindowState == WindowState.Normal).Select(w => Box(w)).ToArray(); }
        // Сколько места по ширине есть для окна; без кольца оно не ограничено.
        protected virtual void Narrow(double max) { if (Width > max) { if (wide == 0) wide = Width; Width = max; } else if (wide > 0 && max >= wide) { Width = wide; wide = 0; } }
        bool put; // окно уже стоит на месте, выбранном рядом с кольцом
        public void Arrange()
        {
            if (!opened.Contains(this) || WindowState != WindowState.Normal) return;
            if (full.HasValue) { if (!Ring.HasValue || App.RingFixed) return; Full(false); UpdateLayout(); } // рядом с кольцом окно снова обычное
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
            if (pinned && ring.HasValue)
            {
                ring = Core; if (spot.HasValue && !Cross(Core, home)) { Unlend(); return; } // кольцо ушло: окно сразу возвращается на своё место
                if (!Cross(Core, me)) return; if (!spot.HasValue) { spot = new Rect(Left, Top, Width, Height); home = me; }
            }
            if (Kept && !(ring.HasValue && Cross(ring.Value, me))) return;
            Narrow(ring.HasValue ? Math.Max(ring.Value.L - mi.work.L, mi.work.R - ring.Value.R) / VisualTreeHelper.GetDpi(this).DpiScaleX : double.PositiveInfinity);
            UpdateLayout(); Within(mi.work, VisualTreeHelper.GetDpi(this).DpiScaleX); me = Box(this);
            var stay = new List<Native.RECT>(); if (ring.HasValue) stay.Add(ring.Value);
            var others = opened.Where(w => w != this && w.IsVisible && !w.away && w.WindowState == WindowState.Normal).ToList();
            // Новое окно встаёт к краю, противоположному кольцу: круги вокруг кольца остаются на местах.
            Func<Native.RECT, Native.RECT> edge = r => { if (!ring.HasValue || kept || pinned || put && !Cross(ring.Value, r)) return r; int wide1 = r.R - r.L; bool left = ring.Value.L - mi.work.L > mi.work.R - ring.Value.R; r.L = left ? mi.work.L : mi.work.R - wide1; r.R = r.L + wide1; return r; }; me = edge(me);
            Native.RECT to; bool free = Spot(mi.work, me, others.Select(Box).Concat(stay).ToList(), out to);
            int way = free ? 0 : Crowded(mi.work, ring, VisualTreeHelper.GetDpi(this).DpiScaleX);
            if (way == 1) { UpdateLayout(); me = edge(Box(this)); free = Spot(mi.work, me, others.Select(Box).Concat(stay).ToList(), out to); }
            bool tiles = Tiles && others.All(w => w.Tiles); // окна браузера сами делят обе стороны кольца
            if (!free && way != 2 && !tiles && !others.Any(w => Keeps(w)) && Share(VisualTreeHelper.GetDpi(this).DpiScaleX)) { put = ring.HasValue; return; }
            if (!free && way != 2)
            {
                NeoWindow pair = others.FirstOrDefault(w => Keeps(w) && !w.pinned && Cross(Box(w), mi.work)); Native.RECT a = mi.work; if (ring.HasValue) { if (ring.Value.L - a.L > a.R - ring.Value.R) a.R = ring.Value.L; else a.L = ring.Value.R; }
                if (pair != null && Halve(pair, a)) { foreach (NeoWindow w in others) if (w != pair && !w.pinned && !w.Tiny && (Cross(Box(w), Box(this)) || Cross(Box(w), Box(pair)))) w.WindowState = WindowState.Minimized; return; }
            }
            if (!free) Spot(mi.work, me, stay, out to); put = ring.HasValue;
            Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, IntPtr.Zero, to.L, to.T, 0, 0, 0x15);
            // Мешающее окно сначала отходит на свободное место и сворачивается, только если такого нет.
            if (!free && way != 2) foreach (NeoWindow w in others) if (!w.pinned && !w.full.HasValue && Cross(to, Box(w)))
            {
                Native.RECT q; if (Spot(mi.work, Box(w), others.Where(x => x != w).Select(Box).Concat(stay).Concat(new[] { to }).ToList(), out q)) Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(w).Handle, IntPtr.Zero, q.L, q.T, 0, 0, 0x15);
                else if (!w.Tiny) w.WindowState = WindowState.Minimized;
            }
            if (ring.HasValue) Clear(ring.Value, mi.work, VisualTreeHelper.GetDpi(this).DpiScaleX);
        }
        // Область и сессия нужны вместе: из области берут материал для просьбы. Им обеим находится место, ни одна не сворачивается.
        protected virtual bool Keeps(NeoWindow w) { return false; }
        // Два окна делят место пополам: область слева, сессия справа.
        bool Halve(NeoWindow pair, Native.RECT a)
        {
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, all = (a.R - a.L) / dpi; if (MinWidth + pair.MinWidth > all) return false; NeoWindow l = this is Room ? this : pair, r = l == this ? pair : this;
            double first = Math.Max(l.MinWidth, Math.Min(all - r.MinWidth, Math.Floor(all / 2))); l.Narrow(first); r.Narrow(Math.Floor(all - first)); l.UpdateLayout(); r.UpdateLayout(); Native.RECT p = Box(l), q = Box(r);
            Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(l).Handle, IntPtr.Zero, a.L, Math.Max(a.T, Math.Min(a.B - p.B + p.T, p.T)), 0, 0, 0x15); Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(r).Handle, IntPtr.Zero, a.R - q.R + q.L, Math.Max(a.T, Math.Min(a.B - q.B + q.T, q.T)), 0, 0, 0x15); return true;
        }
        // Окна с обеих сторон кольца не оставили места кругам и кнопкам: остаётся то, с которым работают, остальные сворачиваются. Окна браузера стоят плиткой, их не трогаем.
        protected virtual bool Tiles { get { return false; } }
        void Clear(Native.RECT ring, Native.RECT work, double dpi)
        {
            if (Tiny) return; var l = opened.Where(w => w.IsVisible && !w.away && !w.Tiny && w.WindowState == WindowState.Normal && Cross(Box(w), work)).ToList(); int left = ring.L - work.L, right = work.R - ring.R, mid = (ring.L + ring.R) / 2;
            foreach (NeoWindow w in l) { Native.RECT b = Box(w); if ((b.L + b.R) / 2 < mid) left = Math.Min(left, ring.L - b.R); else right = Math.Min(right, b.L - ring.R); }
            if (Math.Max(left, right) >= 190 * dpi || l.Any(w => w != this && !w.pinned && !w.Tiles) && Share(dpi)) return; NeoWindow stay = l.Contains(front) ? front : l.LastOrDefault(); if (stay == null) return; Native.RECT s = Box(stay); bool side = (s.L + s.R) / 2 < mid;
            foreach (NeoWindow w in l) { Native.RECT b = Box(w); if (w != stay && !w.pinned && !w.Tiles && !stay.Keeps(w) && (b.L + b.R) / 2 < mid != side) w.WindowState = WindowState.Minimized; }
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

        static Button Sys(string glyph, string tip) { var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Width = 34, Height = 30, Padding = new Thickness(0), Margin = new Thickness(5, 0, 0, 0), ToolTip = tip, Focusable = false }; System.Windows.Automation.AutomationProperties.SetName(b, tip); return b; }
        protected void Caption(string s) { Title = s; caption.Text = s; }
        protected virtual bool Movable { get { return true; } } // поля окна можно переставлять, зажав их
        // Слой поверх содержимого окна.
        protected void Over(UIElement air) { var v = (UIElement)body.Content; body.Content = null; var g = new Grid(); g.Children.Add(v); g.Children.Add(air); body.Content = g; }
        bool shelved; protected UIElement Body { set { body.Content = value; if (!shelved && Movable && GetType() != typeof(NeoWindow)) { shelved = true; Isles.All(GetType().Name, value, Shelf2, isles); } } }
        // ---- расположение полей: подержать поле и перенести, потом сохранить или вернуть ----
        protected readonly List<Isles> isles = new List<Isles>(); DockPanel shelf; TextBlock said1; Button put1, back1; System.Windows.Threading.DispatcherTimer bye1;
        protected Isles Island(string key, Panel p, bool live = false, params UIElement[] still) { var x = new Isles(GetType().Name + "." + key, p, Shelf2, live, still); isles.Add(x); return x; }
        void Shelf2() { Shelf1(true); }
        void Shelf1(bool on)
        {
            if (!on) { if (shelf != null) shelf.Visibility = Visibility.Collapsed; return; }
            if (shelf == null)
            {
                shelf = new DockPanel { Margin = new Thickness(NeoFrame.Pad + 22, 6, NeoFrame.Pad + 40, NeoFrame.Pad + 14) }; put1 = new Button { Content = "Сохранить расположение", Foreground = Brushes.White, Margin = new Thickness(0, 0, 8, 4), Height = 32, Focusable = false }; back1 = new Button { Content = "Вернуть расположение", Margin = new Thickness(0, 0, 8, 4), Height = 32, Focusable = false }; said1 = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Left }); var row = new WrapPanel(); row.Children.Add(put1); row.Children.Add(back1); DockPanel.SetDock(said1, Dock.Top); shelf.Children.Add(said1); shelf.Children.Add(row); DockPanel.SetDock(shelf, Dock.Bottom); inner.Children.Insert(inner.Children.IndexOf(body), shelf);
                put1.Click += delegate { try { Isles.Save(isles); Bye1("Расположение сохранено"); } catch (Exception ex) { said1.Text = "Не сохранилось: " + ex.Message; } }; back1.Click += delegate { if (isles.Any(x => x.Fresh)) { Isles.Back(isles, true); Bye1("Вернулось сохранённое расположение"); return; } Isles.Back(isles, false); try { Isles.Save(isles); Bye1("Всё на своих первых местах"); } catch (Exception ex) { said1.Text = "Не сохранилось: " + ex.Message; } };
                bye1 = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) }; bye1.Tick += delegate { bye1.Stop(); Shelf1(false); };
            }
            bye1.Stop(); bool fresh = isles.Any(x => x.Fresh), any = isles.Any(x => x.Moved); shelf.Visibility = Visibility.Visible; put1.IsEnabled = fresh; back1.IsEnabled = fresh || any; back1.ToolTip = fresh ? "Вернуть, как было сохранено" : "Вернуть, как было с самого начала"; said1.Text = fresh ? "Поля переставлены. Сохраните, чтобы они так и остались" : "Подержите любое поле или кнопку и перенесите на другое место";
        }
        void Bye1(string s) { said1.Text = s; put1.IsEnabled = back1.IsEnabled = false; bye1.Stop(); bye1.Start(); }

        public static Brush Dark { get { return new SolidColorBrush(Hue.Argb(0xDB, 9, 13, 24)); } }
        // Текст, лежащий прямо на рабочем столе: тёмная подложка по размеру строки, у пустого текста её нет.
        public static TextBlock Plate(TextBlock t) { t.Style = PlateStyle(); return t; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Style, object> plates = new System.Runtime.CompilerServices.ConditionalWeakTable<Style, object>();
        public static bool Plated(Style s) { object x; return plates.TryGetValue(s, out x); } // при смене гаммы подложку делают заново
        public static Style PlateStyle()
        {
            var s = new Style(typeof(TextBlock));
            s.Setters.Add(new Setter(TextBlock.BackgroundProperty, new DynamicResourceExtension("plate"))); s.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(8, 4, 8, 4)));
            s.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Hue.Rgb(0xD8, 0xF6, 0xFF))));
            var e = new Trigger { Property = TextBlock.TextProperty, Value = "" }; e.Setters.Add(new Setter(TextBlock.BackgroundProperty, Brushes.Transparent)); s.Triggers.Add(e);
            plates.Add(s, null); return s;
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
            static GD.Color Bg { get { return Hue.Gd(9, 13, 24); } }
            static GD.Color Hot { get { return Hue.Gd(92, 30, 70); } }
            static GD.Color Line { get { return Hue.Gd(20, 30, 48); } }
            static GD.Color Pink { get { return Hue.Gd(255, 61, 168); } }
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
