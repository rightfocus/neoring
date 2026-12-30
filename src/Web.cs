// Браузер внутри NeoRing: сайт в неоновой рамке, у каждого окна свой звук.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using GD = System.Drawing;

namespace NeoRing
{
    // Страницы показывает Microsoft Edge WebView2. Он есть в Windows, а две его библиотеки лежат внутри NeoRing.exe.
    static class Web
    {
        // Входы на сайты и история остаются в этой папке, отдельно от обычного браузера.
        static readonly string Dir = Path.Combine(Path.GetDirectoryName(Config.Exe), "Browser");
        // Крупные рекламные сети. Реклама, которую показывает сам сайт, например YouTube, остаётся.
        public static readonly string[] Ads = { "doubleclick.net", "googlesyndication.com", "googleadservices.com", "adservice.google.com", "adnxs.com", "adsrvr.org", "amazon-adsystem.com", "taboola.com", "outbrain.com", "criteo.com", "criteo.net", "pubmatic.com", "rubiconproject.com", "openx.net", "casalemedia.com", "moatads.com", "adform.net", "smartadserver.com", "mgid.com", "popads.net", "propellerads.com", "an.yandex.ru", "adfox.ru", "ads.vk.com" };

        static byte[] Part(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }
        public static void Prepare()
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object o, ResolveEventArgs e) { return e.Name.StartsWith("Microsoft.Web.WebView2.Core,") ? Assembly.Load(Part("WebView2.Core")) : null; };
        }
        static Task<CoreWebView2Environment> env;
        public static Task<CoreWebView2Environment> Env() { if (env == null || env.IsFaulted) env = Create(); return env; }
        public static void Forget() { env = null; }
        // Меню страницы, раскрытые списки, выбор файла и видео во весь экран рисует отдельный процесс, но для человека это всё тот же браузер NeoRing.
        static volatile HashSet<uint> ours = new HashSet<uint>();
        public static void Know(uint pid) { if (!ours.Contains(pid)) ours = new HashSet<uint>(ours) { pid }; }
        public static void Lose(uint pid) { ours = new HashSet<uint>(ours.Where(x => x != pid)); }
        public static bool Ours(uint pid) { return ours.Contains(pid); }
        static bool told;
        static Task<CoreWebView2Environment> Create()
        {
            Directory.CreateDirectory(Dir); string loader = Path.Combine(Dir, "WebView2Loader.dll"); byte[] b = Part("WebView2.Loader");
            if (!File.Exists(loader) || !File.ReadAllBytes(loader).SequenceEqual(b)) File.WriteAllBytes(loader, b);
            if (!told) { CoreWebView2Environment.SetLoaderDllFolderPath(Dir); told = true; } // второй раз нельзя: после смены прокси браузер запускается заново
            return CoreWebView2Environment.CreateAsync(null, Path.Combine(Dir, "Data"), new CoreWebView2EnvironmentOptions(Surf.Args, CultureInfo.CurrentUICulture.Name));
        }
    }

    // Неоновое окно, внутри которого живёт страница.
    abstract class PageWindow : NeoWindow
    {
        protected readonly Border place = new Border { Background = Dark, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 10, 0, 0) };
        protected readonly TextBlock hint = new TextBlock { Foreground = Brushes.White, FontSize = 16, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(30) };
        protected static readonly List<PageWindow> Alive1 = new List<PageWindow>(); // окна, у которых есть страница
        // Второй курсор (с телефона) над страницей. Windows о нём не знает, поэтому странице говорим сами.
        public static PageWindow Of(IntPtr h) { return Alive1.FirstOrDefault(w => w.hwnd == h && w.live && w.view != null); }
        DateTime hinted;
        public async void Hover(int x, int y, Action<int> shape)
        {
            try
            {
                if (closed || view == null) return; Native.RECT r; Native.GetWindowRect(hwnd, out r); double k = view.RasterizationScale, px = x < 0 && shape == null ? -20 : (x - r.L) / k, py = x < 0 && shape == null ? -20 : (y - r.T) / k; var c = view.CoreWebView2; var no = System.Globalization.CultureInfo.InvariantCulture;
                await c.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"mouseMoved\",\"x\":" + px.ToString("0.##", no) + ",\"y\":" + py.ToString("0.##", no) + "}");
                if (shape == null || (DateTime.Now - hinted).TotalMilliseconds < 90 || closed || view == null) return; hinted = DateTime.Now; double z = view.ZoomFactor;
                string s = await c.ExecuteScriptAsync("(function(){var e=document.elementFromPoint(" + (px / z).ToString("0.##", no) + "," + (py / z).ToString("0.##", no) + ");return e?getComputedStyle(e).cursor:''})()"); shape(s == "\"pointer\"" ? 1 : s == "\"text\"" ? 2 : 0);
            }
            catch (Exception) { } // страницу могли закрыть на полуслове
        }
        // Щелчок второго курсора по странице. В поле для текста нужна настоящая мышь: иначе печатать будет некуда.
        public async void Tap(int x, int y, int times, Action real)
        {
            bool sent = false; try
            {
                if (closed || view == null) return; Native.RECT r; Native.GetWindowRect(hwnd, out r); double k = view.RasterizationScale, px = (x - r.L) / k, py = (y - r.T) / k, z = view.ZoomFactor; var c = view.CoreWebView2; var no = System.Globalization.CultureInfo.InvariantCulture; string at = "\"x\":" + px.ToString("0.##", no) + ",\"y\":" + py.ToString("0.##", no);
                string s = await c.ExecuteScriptAsync("(function(){var e=document.elementFromPoint(" + (px / z).ToString("0.##", no) + "," + (py / z).ToString("0.##", no) + ");return !e?'':/^(IFRAME|SELECT)$/.test(e.tagName)||e.isContentEditable||e.closest('textarea,input:not([type=button]):not([type=submit]):not([type=checkbox]):not([type=radio])')?'real':''})()"); if (s == "\"real\"") { real(); return; } if (closed || view == null) return; sent = true;
                foreach (string what in new[] { "mouseMoved", "mousePressed", "mouseReleased" }) await c.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"" + what + "\"," + at + (what == "mouseMoved" ? "" : ",\"button\":\"left\",\"clickCount\":" + times) + "}");
            }
            catch (Exception) { if (!sent && !closed) real(); }
        }
        protected Window page; protected CoreWebView2Controller view; protected Task<CoreWebView2> starting; protected bool closed; IntPtr hwnd; protected bool full; GD.Rectangle put; protected bool live; // live: страница показана, а не подсказка
        protected PageWindow(string title) : base(title, true)
        {
            place.Child = hint; LocationChanged += delegate { Fit(); }; place.LayoutUpdated += delegate { Fit(); };
            IsVisibleChanged += delegate { if (page == null || closed) return; if (!IsVisible) page.Hide(); else if (live) Reveal(); };
            StateChanged += delegate { if (page == null || closed) return; if (WindowState != WindowState.Normal) page.Hide(); else if (live) Reveal(); }; // без рамки странице на экране делать нечего
            MinWidth = 440;
            Closed += delegate { closed = true; Alive1.Remove(this); var v = view; view = null; if (v != null) try { v.Close(); } catch (COMException) { } catch (InvalidOperationException) { } };
        }
        protected abstract void Setup(CoreWebView2Environment env, CoreWebView2 c);
        protected void Say(string s) { hint.Text = s; live = false; if (page != null) page.Hide(); }
        // Страница живёт в отдельном окне и крутиться вместе с рамкой не умеет: появляется, когда рамка встала, и уходит первой.
        protected override void Settled() { if (page != null && !closed && live && IsVisible) Reveal(); }
        protected override void Fading() { if (page != null) page.Hide(); }
        protected override double Best { get { return 880; } }
        protected void Reveal() { live = true; if (Moving || !IsVisible || Hidden || WindowState != WindowState.Normal) return; page.Show(); put = GD.Rectangle.Empty; Fit(); }
        protected Task<CoreWebView2> Start() { if (starting == null || starting.IsFaulted) starting = Create(); return starting; }
        // Окно с прозрачной рамкой не может показать страницу в себе, поэтому она живёт в отдельном окне точно над своим местом.
        async Task<CoreWebView2> Create()
        {
            CoreWebView2Environment env = await Web.Env();
            if (closed) throw new InvalidOperationException("Окно закрыто");
            if (page == null)
            {
                page = new Window { Owner = this, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Width = 10, Height = 10, Title = "Страница", Background = new SolidColorBrush(Hue.Rgb(9, 13, 24)) };
                hwnd = new WindowInteropHelper(page).EnsureHandle(); int round = 2, none = -2; Native.DwmSetWindowAttribute(hwnd, 33, ref round, 4); Native.DwmSetWindowAttribute(hwnd, 34, ref none, 4); // скруглить углы, убрать обводку
            }
            CoreWebView2Controller v = await env.CreateCoreWebView2ControllerAsync(hwnd);
            if (closed) { v.Close(); throw new InvalidOperationException("Окно закрыто"); }
            v.IsVisible = true; // создан в ещё скрытом окне и сам остался бы скрытым: страница загружалась бы, но не рисовалась
            v.DefaultBackgroundColor = Hue.Gd(9, 13, 24); view = v; if (!Alive1.Contains(this)) Alive1.Add(this); put = GD.Rectangle.Empty; CoreWebView2 c = v.CoreWebView2; uint host = c.BrowserProcessId; Web.Know(host);
            c.NavigationCompleted += delegate { Fit(); };
            c.ContainsFullScreenElementChanged += delegate { full = c.ContainsFullScreenElement; Fit(); };
            c.ProcessFailed += delegate(object s, CoreWebView2ProcessFailedEventArgs e)
            {
                if (e.ProcessFailedKind != CoreWebView2ProcessFailedKind.BrowserProcessExited) return;
                Web.Lose(host); view = null; starting = null; Web.Forget(); Dispatcher.BeginInvoke(new Action(delegate { if (!closed) Say("Страница неожиданно закрылась. Закройте это окно и откройте его снова."); }));
            };
            v.AcceleratorKeyPressed += delegate(object s, CoreWebView2AcceleratorKeyPressedEventArgs e)
            {
                if (e.KeyEventKind == CoreWebView2KeyEventKind.KeyDown && e.VirtualKey == 0x1B && full) Unfull();
                else if (e.KeyEventKind == CoreWebView2KeyEventKind.KeyDown && e.VirtualKey == 0x1B) { e.Handled = true; Dispatcher.BeginInvoke(new Action(HideAll)); } // во весь экран Esc сначала возвращает страницу на место
            };
            Setup(env, c); return c;
        }
        // Обычно страница сама выходит из полного экрана. Если она этого не сделала, возвращаем её на место сами.
        async void Unfull() { await Task.Delay(700); if (full && !closed) { full = false; Fit(); } }
        // Страница точно закрывает своё место в рамке, а видео во весь экран закрывает экран.
        protected override bool Shrinks { get { return false; } } // страница масштабируется сама
        protected virtual bool Inside { get { return false; } } // видео «во весь экран» раскрывается внутри окошка
        // Страница рисуется отдельно от окна, поэтому растёт само окно, а картинка внутри подстраивается.
        protected override bool Scalable { get { return false; } }
        protected override bool Wheeled(System.Windows.Input.MouseWheelEventArgs e) { double k = Turned(1, e.Delta); base.Unfull(); Hold(); Size1(Math.Min(SystemParameters.WorkArea.Width, Width * k), Math.Min(SystemParameters.WorkArea.Height, Height * k)); Soon1(); return true; }
        protected virtual double Zoom(double width) { return 0; } // масштаб страницы для такой ширины; 0: не трогать
        protected void Fit()
        {
            if (view == null || Moving || !IsLoaded || WindowState != WindowState.Normal || !place.IsVisible || place.ActualWidth < 10 || place.ActualHeight < 10) return;
            GD.Rectangle r; bool over = full && !Inside;
            if (over)
            {
                var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.RECT me; Native.GetWindowRect(new WindowInteropHelper(this).Handle, out me);
                Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (me.L + me.R) / 2, Y = (me.T + me.B) / 2 }, 2), ref mi); r = GD.Rectangle.FromLTRB(mi.mon.L, mi.mon.T, mi.mon.R, mi.mon.B);
            }
            else { Point a = place.PointToScreen(new Point(1, 1)), b = place.PointToScreen(new Point(place.ActualWidth - 1, place.ActualHeight - 1)); r = GD.Rectangle.FromLTRB((int)Math.Round(a.X), (int)Math.Round(a.Y), (int)Math.Round(b.X), (int)Math.Round(b.Y)); }
            if (r == put) return; bool size = r.Size != put.Size; put = r;
            Native.SetWindowPos(hwnd, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x14);
            double zoom = Zoom(r.Width / VisualTreeHelper.GetDpi(this).DpiScaleX); if (size && zoom > 0 && Math.Abs(view.ZoomFactor - zoom) > .004) view.ZoomFactor = zoom;
            if (size) view.Bounds = new GD.Rectangle(0, 0, r.Width, r.Height); else view.NotifyParentWindowPositionChanged();
        }
    }

    partial class BrowserWindow : PageWindow
    {
        static readonly List<BrowserWindow> all = new List<BrowserWindow>();
        public static BrowserWindow Last { get { return all.LastOrDefault(); } }

        // Сначала это одна строка для адреса. После Enter под ней появляется страница, целиком вписанная в окошко.
        public static BrowserWindow Waiting1 { get { return all.FirstOrDefault(w => !w.grown && w.address.Text.Trim().Length == 0); } }
        bool grown; double cap = double.PositiveInfinity; const double Thin = 440, Layout = 1040; // Layout: на такую ширину рассчитаны обычные сайты
        readonly TextBox address = new TextBox { Height = 34, FontSize = 15, MaxLength = 4000, Background = Brushes.Transparent, ToolTip = "Адрес сайта или что найти" };
        readonly TextBlock empty = new TextBlock { Text = "Адрес сайта или что найти", FontSize = 15, Opacity = .5 };
        readonly Button back = Icon("\uE72B", "Назад"), sound = Icon("\uE767", "Выключить звук в этом окне"), pin = Icon("\uE718", "Зафиксировать: окно останется поверх других программ и вернётся сюда после перезапуска"), star = Icon("\uE734", "Добавить в закладки"), marks = Icon("\uE728", "Закладки"), clip = Icon("\uE8B2", "Только видео: маленькое окошко с одним роликом"), more = Icon("\uE712", "Другие окна и действия"), shut = Icon("\uE8BB", "Закрыть");
        readonly Border strip = new Border { Background = new SolidColorBrush(Hue.Argb(0xEE, 0x0A, 0x11, 0x1E)), CornerRadius = new CornerRadius(21), Padding = new Thickness(4, 3, 6, 3), Height = 42 };
        readonly TextBlock grip = new TextBlock { Text = "\uE784", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, Width = 34, TextAlignment = TextAlignment.Center, Foreground = Cyan, VerticalAlignment = VerticalAlignment.Center };


        public BrowserWindow opener; Point? grab; bool pulled, muted, typing, quiet, blank; double near = 1, set1; string first = ""; Rect seat = Rect.Empty; // quiet: вернулось при запуске и молчит, пока в него не щёлкнут; near: масштаб, выбранный человеком; first: какой адрес просили; seat: где стоит
        readonly System.Windows.Controls.Primitives.Popup drop = new System.Windows.Controls.Primitives.Popup { AllowsTransparency = true, StaysOpen = true, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }; readonly StackPanel hints = new StackPanel(); int at = -1;
        readonly TextBox look = new TextBox { Height = 30, Width = 190, FontSize = 14, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center }; readonly TextBlock count1 = new TextBlock { Foreground = Brushes.White, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) }; readonly Border seek; string name = "Новое окно";

        static new Button Icon(string glyph, string tip)
        {
            var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Width = 36, Height = 34, Padding = new Thickness(0), Margin = new Thickness(2, 0, 2, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip, Focusable = false };
            System.Windows.Automation.AutomationProperties.SetName(b, tip); return b;
        }
        public BrowserWindow() : base("Браузер")
        {
            Naked(); Width = Thin; MinWidth = 380; MinHeight = 60; Height = MaxHeight = 42 + 2 * NeoFrame.Pad; hint.Text = "Открываю…"; hint.FontSize = 14; place.Margin = new Thickness(0, 6, 0, 0); all.Add(this); System.Windows.Automation.AutomationProperties.SetName(address, "Адрес сайта или поиск");
            var row = new DockPanel(); var hold = new Border { Background = Brushes.Transparent, Child = grip, Cursor = Cursors.SizeAll, ToolTip = "Потяните, чтобы сдвинуть окно. Двойной щелчок: на весь экран и обратно" }; DockPanel.SetDock(hold, Dock.Left); row.Children.Add(hold); DockPanel.SetDock(back, Dock.Left); row.Children.Add(back); foreach (Button b in new[] { shut, more, pin, sound, marks, star, clip }) { DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); } var line = new Grid { Cursor = Cursors.IBeam }; line.Children.Add(empty); line.Children.Add(address); row.Children.Add(line); strip.Child = row;
            var p = new DockPanel(); DockPanel.SetDock(strip, Dock.Top); p.Children.Add(strip); seek = Seek(); DockPanel.SetDock(seek, Dock.Top); p.Children.Add(seek); p.Children.Add(place); Body = p; back.IsEnabled = false;
            foreach (UIElement x in new UIElement[] { back, sound, pin, more, star, clip, place }) x.Visibility = Visibility.Collapsed; clip.Click += delegate { Film(true); }; SourceInitialized += delegate { HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(Sizing); }; SizeChanged += delegate { if (film) Dispatcher.BeginInvoke(new Action(delegate { if (film && !closed && Math.Abs(Height - FilmHigh(Width)) > 2) Height = Math.Max(MinHeight, FilmHigh(Width)); })); }; Drop(); LocationChanged += delegate { Seated(); }; SizeChanged += delegate { Seated(); };
            star.Click += delegate { Keep(); }; marks.Click += delegate { App.ShowMarks(this); }; Action look = delegate { Dispatcher.BeginInvoke(new Action(Star)); }; SiteMarks.Changed += look; Closed += delegate { SiteMarks.Changed -= look; };
            // Окно едет за любое место полоски, даже за адрес и кнопки: щелчок остаётся щелчком, а если потянуть, сдвинется окно.
            strip.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ClickCount == 2 && grown && !film && (e.OriginalSource == grip || e.OriginalSource == hold)) { e.Handled = true; grab = null; Hush1(); Spread1(); return; } grab = e.GetPosition(strip); };
            strip.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { grab = null; if (pulled) e.Handled = true; }; // окно тянули за кнопку: это не щелчок
            strip.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (grab == null) return; if (e.LeftButton != MouseButtonState.Pressed) { grab = null; return; } Vector v = e.GetPosition(strip) - grab.Value; if (Math.Abs(v.X) < 6 && Math.Abs(v.Y) < 6) { e.Handled = true; return; }
                double part = grab.Value.X / strip.ActualWidth; grab = null; e.Handled = true; pulled = true; try { if (Spread) Down1(PointToScreen(e.GetPosition(this)), part); Carry(e); } finally { pulled = false; if (Mouse.Captured != null) Mouse.Capture(null); }
            };
            pin.Click += delegate { Pin(!Pinned); };
            shut.Click += delegate { Shut(); };

            address.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { e.Handled = true; string u = drop.IsOpen && at >= 0 ? (string)((Border)hints.Children[at]).Tag : Target(address.Text); Hush1(); if (u != null) Pick(u); }
                else if ((e.Key == Key.Down || e.Key == Key.Up) && drop.IsOpen) { e.Handled = true; int n = hints.Children.Count; at = e.Key == Key.Down ? (at + 1) % n : at <= 0 ? n - 1 : at - 1; Lit(); }
                else if (e.Key == Key.Escape && drop.IsOpen) { e.Handled = true; Hush1(); }
            };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (!e.Handled && Hot(KeyInterop.VirtualKeyFromKey(e.Key), (Keyboard.Modifiers & ModifierKeys.Control) != 0, (Keyboard.Modifiers & ModifierKeys.Shift) != 0)) e.Handled = true; };
            Hint.Follow(empty, address); address.TextChanged += delegate { if (!address.IsKeyboardFocused) return; typing = true; Offer(); };
            address.GotKeyboardFocus += delegate { Dispatcher.BeginInvoke(new Action(address.SelectAll)); if (!grown) Offer(); };
            address.LostKeyboardFocus += delegate { typing = false; Hush1(); };
            back.Click += delegate { if (view != null) view.CoreWebView2.GoBack(); };
            more.Click += delegate { ContextMenu menu = List(); menu.PlacementTarget = more; menu.IsOpen = true; };
            sound.Click += delegate { Mute(!muted); };
            Activated += delegate { all.Remove(this); if (!closed) all.Add(this); };
            Loaded += delegate { if (ShowActivated && opener == null) address.Focus(); };
            Closed += delegate
            {
                all.Remove(this);
                Hush1(); if (Pinned) Pins(); if (SiteMarks.Good(Page)) { gone.Add(Page); if (gone.Count > 20) gone.RemoveAt(0); }
                if (opener != null && !opener.closed && (opener.Hidden || opener.WindowState == WindowState.Minimized)) opener.Wake(); // вернуться туда, откуда открылось окно входа
            };
            Sound();
        }
        public bool Alive { get { return !closed; } }
        // Звёздочка: сохранить открытую страницу или убрать её из закладок.
        string Here { get { return view != null ? view.CoreWebView2.Source : null; } }
        string last; public string Page { get { return last ?? (first.Length > 0 ? first : null); } } // что открыто, даже если страница ещё грузится
        void Keep()
        {
            try { SiteMark m = SiteMarks.Of(Here); if (m != null) SiteMarks.Drop(m.Id); else SiteMarks.Add(Here, view == null ? "" : view.CoreWebView2.DocumentTitle); } catch (Exception ex) { App.Notify("Закладка не сохранилась", ex.Message); }
        }
        void Star()
        {
            if (closed) return; bool good = SiteMarks.Good(Here), on = false; try { on = good && SiteMarks.Of(Here) != null; } catch (Exception) { } // причину покажет окно закладок
            star.IsEnabled = good; star.Content = on ? "\uE735" : "\uE734"; string t = on ? "Страница в закладках. Нажмите, чтобы убрать" : "Добавить в закладки (Ctrl+D)"; star.ToolTip = t; System.Windows.Automation.AutomationProperties.SetName(star, on ? "Убрать из закладок" : "Добавить в закладки"); if (on) star.Foreground = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)); else star.ClearValue(ForegroundProperty);
        }
        // Развёрнутое окно потянули: оно снова обычное и остаётся под мышью.
        void Down1(Point p, double part) { double d = VisualTreeHelper.GetDpi(this).DpiScaleX; Unfull(); UpdateLayout(); Left = p.X / d - NeoFrame.Pad - part * (Width - 2 * NeoFrame.Pad); Top = p.Y / d - NeoFrame.Pad - 21; }
        // Адрес введён: строка вырастает в окошко со страницей.
        void Grow()
        {
            if (grown) return; grown = true; foreach (UIElement x in new UIElement[] { back, pin, more, star, place }) x.Visibility = Visibility.Visible; marks.Visibility = Visibility.Collapsed; Sound();
            MaxHeight = double.PositiveInfinity; MinWidth = Thin; MinHeight = 240; Width = 620; Height = 440; UpdateLayout(); if (!Quiet) Arrange();
        }
        // Страница видна целиком, как на большом экране, только меньше. Чем шире окошко, тем крупнее.
        bool small; protected override double Zoom(double width) { if (film) return set1 = Math.Max(.5, Math.Min(1, width / 520)); return set1 = Math.Max(.25, Math.Min(4, Math.Max(.3, Math.Min(1, width / (small ? 520 : Layout))) * near)); }
        protected override bool Inside { get { return Pinned && !film; } } protected override bool PinShown { get { return false; } } protected override bool Movable { get { return false; } }
        protected override double Best { get { return Need; } }
        protected override bool Loose { get { return !film && base.Loose; } } // у ролика размер выбран человеком
        protected override Size Smallest { get { return grown && !film ? new Size(380, 215) : base.Smallest; } }
        protected override bool Tiles { get { return grown && !film; } }
        protected override void Narrow(double max) { base.Narrow(film ? max : Math.Min(max, cap)); if (film) Height = Math.Max(MinHeight, FilmHigh(Width)); }
        // Пустую строку не возвращаем вместе с кольцом: она откроется снова по кнопке.
        protected override void Away() { if (!grown && address.Text.Trim().Length == 0) Close(); else base.Away(); }
        // Окошек стало много: они встают плиткой по обе стороны от кольца.
        protected override int Crowded(Native.RECT work, Native.RECT? ring, double dpi)
        {
            if (!grown || film || Pinned && !ring.HasValue || all.Any(w => w != this && w.Spread && w.IsVisible && !w.Hidden && w.WindowState == WindowState.Normal)) return 2; var l = all.Where(w => w.grown && w.IsVisible && !w.Hidden && w.WindowState == WindowState.Normal).OrderBy(w => w.born).ToList(); if (!l.Contains(this)) return 2;
            var sides = new List<int[]>(); if (ring.HasValue) { sides.Add(new[] { work.L, ring.Value.L }); sides.Add(new[] { ring.Value.R, work.R }); } else sides.Add(new[] { work.L, work.R });
            int high = (work.B - work.T) / 2; var slots = new List<Native.RECT>();
            for (int row = 0; row < 2; row++) foreach (int[] s in sides) { int n = Math.Min(ring.HasValue ? 2 : 4, (int)((s[1] - s[0]) / (Thin * dpi))); for (int i = 0; i < n; i++) { int w = (s[1] - s[0]) / n; slots.Add(new Native.RECT { L = s[0] + i * w, R = s[0] + (i + 1) * w, T = work.T + row * high, B = work.T + (row + 1) * high }); } }
            var kept = l.Where(w => (w.Kept || w.film || w.Pinned && !w.Lent) && w != this).Select(w => { Native.RECT k; Native.GetWindowRect(new WindowInteropHelper(w).Handle, out k); return k; }).ToList(); l.RemoveAll(w => (w.Kept || w.film || w.Pinned && !w.Lent) && w != this); // передвинутые окна остаются на месте
            slots.RemoveAll(q => kept.Any(k => q.L < k.R && k.L < q.R && q.T < k.B && k.T < q.B)); if (l.Count > slots.Count) return 2;
            for (int i = 0; i < l.Count; i++)
            {
                BrowserWindow b = l[i]; Native.RECT q = slots[i]; b.cap = Math.Floor((q.R - q.L) / dpi); b.Height = Math.Max(b.MinHeight, Math.Floor(high / dpi)); if (b.Width > b.cap) b.Width = b.cap;
                Native.SetWindowPos(new WindowInteropHelper(b).Handle, IntPtr.Zero, q.L, q.T, 0, 0, 0x15);
            }
            return 1;
        }
        void Outside()
        {
            string u = view != null ? view.CoreWebView2.Source : Target(address.Text); if (u == "about:blank") u = null;
            try { Actions.OpenBrowser(u == null ? null : new List<string> { u }); } catch (Exception ex) { Say("Не получилось открыть: " + ex.Message); }
        }
        // Меню полоски: действия и остальные окна, у каждого можно выключить звук, не переходя в него.
        ContextMenu List()
        {
            var m = new ContextMenu(); m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)];
            Action<string, bool, Action> add = delegate(string s, bool on, Action a) { var i = new MenuItem { Header = s.Replace("_", "__"), IsEnabled = on }; i.Click += delegate { a(); }; m.Items.Add(i); };
            bool live = view != null; if (clip.Visibility == Visibility.Visible) add("Только видео", live, delegate { Film(true); }); add("Ещё одно окно", true, delegate { App.NewBrowser(); }); add("Промт в сессию", true, delegate { App.ShowPrompt(); }); add("Закладки", true, delegate { App.ShowMarks(this); }); add("История", true, delegate { App.ShowSurf("past", this); }); add("Загрузки", true, delegate { App.ShowSurf("load", this); }); add("Найти на странице", live, delegate { Seek1(true); }); add("Крупнее", live, delegate { Bigger(1); }); add("Мельче", live, delegate { Bigger(-1); }); add("Обновить страницу", live, delegate { view.CoreWebView2.Reload(); }); add("Вперёд", live && view.CoreWebView2.CanGoForward, delegate { view.CoreWebView2.GoForward(); }); if (gone.Count > 0) add("Вернуть закрытую страницу", true, Again); add("Печать и PDF", live, delegate { view.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser); }); add("Настройки браузера", true, delegate { App.ShowSurf("set", this); }); add("Открыть в обычном браузере", true, Outside); add("Свернуть", true, delegate { WindowState = WindowState.Minimized; });
            foreach (BrowserWindow x in all.Where(w => w != this).OrderBy(w => w.born)) { BrowserWindow to = x; string n = x.name.Length > 40 ? x.name.Substring(0, 40) + "…" : x.name; add("Перейти: " + n, true, to.Front); add((x.muted ? "Включить звук: " : "Выключить звук: ") + n, true, delegate { to.Mute(!to.muted); }); }
            return m;
        }
        // Адрес сайта как есть, остальное ищем в Google.
        public static string Target(string s)
        {
            s = s.Trim();
            return s.Length == 0 ? null : Space.Url(s) ?? Surf.Find(s);
        }


        public async void Go(string url)
        {
            first = url; last = null; address.Text = url; typing = false; Grow(); if (view == null) hint.Text = "Открываю…";
            try { CoreWebView2 c = await Start(); if (closed) return; c.Navigate(url); if (!IsVisible) { live = true; return; } Reveal(); if (quiet || Moving || !page.IsVisible) return; page.Activate(); view.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); }
            catch (WebView2RuntimeNotFoundException) { Say("Для сайтов внутри NeoRing нужен компонент Microsoft Edge WebView2. Пока его нет, нажмите «…» и «Открыть в обычном браузере»."); }
            catch (Exception ex) { if (!closed) Say("Не получилось открыть: " + ex.Message); }
        }


        // Место в ролике для истории: раз в пять секунд, а пока ролик нужно продолжить с сохранённого места, каждую секунду.
        void Seats(CoreWebView2 c)
        {
            int held = 0, seen = -1; string where = ""; bool asking = false; var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; int n = 0; Closed += delegate { t.Stop(); };
            t.Tick += async delegate
            {
                if (closed || view == null) { t.Stop(); return; } if (asking || !Surf.Now.Past && Surf.Want(c.Source) == 0) return; int want = Surf.Want(c.Source); if (want == 0 && ++n % 5 != 0) return; asking = true;
                try
                {
                    string s = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<string>(await c.ExecuteScriptAsync(Surf.Seat(want))) ?? ""; if (closed) return; if (want > 0 && s.Length == 0) Surf.Wait(c.Source); string[] p = s.Split(new[] { ' ' }, 3); int sec, len;
                    if (p.Length < 3 || !int.TryParse(p[0], out sec) || !int.TryParse(p[1], out len) || Surf.Key(p[2]) != Surf.Key(c.Source)) return;
                    if (want > 0) { if (sec >= want - 3 && sec <= want + 40) { if (++held >= 3) { held = 0; seen = sec; where = p[2]; Surf.Arrived(p[2]); } } else held = 0; return; } // сайт мог сам перемотать ролик в начало
                    bool moved = sec != seen || p[2] != where; seen = sec; where = p[2]; if (moved) Surf.Seated(p[2], sec, len); // ролик на паузе не затирает место, до которого досмотрели в телефоне
                }
                catch (Exception) { } // страницу закрыли на полуслове
                finally { asking = false; }
            };
            t.Start();
        }
        protected override void Setup(CoreWebView2Environment env, CoreWebView2 c)
        {
            Seats(c); FilmSetup(c); c.IsMuted = muted; c.Profile.PreferredTrackingPreventionLevel = Surf.Level; if (Surf.Now.Proxy == "own") c.Settings.IsGeneralAutofillEnabled = false; bool good = false;
            string on1 = ""; c.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e) { good = false; Seek1(false); on1 = Surf.Key(e.Uri); Surf.Back(e.Uri); }; c.NavigationCompleted += delegate(object s, CoreWebView2NavigationCompletedEventArgs e) { good = e.IsSuccess; if (good) Surf.Went(c.Source, c.DocumentTitle); };
            view.GotFocus += delegate { if (quiet) { quiet = false; Mute(false); } }; view.ZoomFactorChanged += delegate { double z = Zoom0; if (view == null || full || film || Math.Abs(view.ZoomFactor - set1) < .004) return; near = view.ZoomFactor / z; set1 = view.ZoomFactor; Pins(); };
            c.IsDocumentPlayingAudioChanged += delegate { Sound(); };
            c.DownloadStarting += delegate(object s, CoreWebView2DownloadStartingEventArgs e) { e.Handled = true; bool only = opener != null && !SiteMarks.Good(c.Source); if (only) Say("Скачиваю файл…"); Surf.Load(e.DownloadOperation, e.ResultFilePath, this, delegate { if (only && !closed) Dispatcher.BeginInvoke(new Action(Close)); }); }; // окно открылось только ради файла
            foreach (string h in Web.Ads) foreach (string mask in new[] { "*://" + h + "/*", "*://*." + h + "/*" }) c.AddWebResourceRequestedFilter(mask, CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            c.WebResourceRequested += delegate(object s, CoreWebView2WebResourceRequestedEventArgs e) { if (Surf.Now.Ads && e.ResourceContext != CoreWebView2WebResourceContext.Document) e.Response = env.CreateWebResourceResponse(null, 403, "Blocked", ""); };
            c.DocumentTitleChanged += delegate { Rename(c.DocumentTitle); if (good) Surf.Went(c.Source, c.DocumentTitle); Pins(); };
            c.SourceChanged += delegate { string k1 = Surf.Key(c.Source); if (k1 != on1) { on1 = k1; Surf.Back(c.Source); } if (SiteMarks.Good(c.Source)) last = c.Source; Pins(); if (!typing) address.Text = c.Source == "about:blank" ? "" : c.Source; Star(); };
            c.HistoryChanged += delegate { back.IsEnabled = c.CanGoBack; };
            c.IsMutedChanged += delegate { muted = c.IsMuted; Sound(); };
            c.WindowCloseRequested += delegate { Close(); };
            // Ссылки «в новом окне» и окна входа открываются такими же неоновыми окнами. Окна, которые сайт открывает сам, не показываем.
            c.NewWindowRequested += async delegate(object s, CoreWebView2NewWindowRequestedEventArgs e)
            {
                e.Handled = true; if (!e.IsUserInitiated) return;
                using (CoreWebView2Deferral wait = e.GetDeferral())
                    try
                    {
                        if (!e.WindowFeatures.HasSize && Twin(e.Uri, null) != null) { string to = e.Uri; await Task.Delay(1); if (!Fresh(to, null, this)) return; } // ждём, чтобы вопрос не держал страницу
                        BrowserWindow w = App.NewBrowser(null, this); w.first = e.Uri; w.small = e.WindowFeatures.HasSize; w.Grow(); w.Mute(muted); if (Pinned) w.Pin(true);
                        e.NewWindow = await w.Start(); w.Reveal();
                    }
                    catch (Exception ex) { Say("Не получилось открыть окно: " + ex.Message); }
            };
            view.AcceleratorKeyPressed += delegate(object s, CoreWebView2AcceleratorKeyPressedEventArgs e)
            {
                if (e.KeyEventKind != CoreWebView2KeyEventKind.KeyDown) return; bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0; if (Hot((int)e.VirtualKey, ctrl, shift)) { e.Handled = true; return; }
                if (ctrl && e.VirtualKey == 'L') { e.Handled = true; Dispatcher.BeginInvoke(new Action(delegate { Activate(); address.Focus(); })); }
                else if (ctrl && (e.VirtualKey == 'T' || e.VirtualKey == 'N')) { e.Handled = true; Dispatcher.BeginInvoke(new Action(delegate { App.NewBrowser(); })); }
                else if (ctrl && e.VirtualKey == 'D') { e.Handled = true; Dispatcher.BeginInvoke(new Action(Keep)); }
                else if (ctrl && e.VirtualKey == 'W') { e.Handled = true; Dispatcher.BeginInvoke(new Action(Shut)); }
            };
        }
        // ---- адрес: подсказки из закладок и истории ----
        void Drop()
        {
            var box = new Border { Child = hints, Background = new SolidColorBrush(Hue.Argb(0xF4, 0x0A, 0x11, 0x1E)), CornerRadius = new CornerRadius(16), Padding = new Thickness(6), Margin = new Thickness(0, 6, 0, 0) }; drop.Child = box; drop.PlacementTarget = strip; strip.SizeChanged += delegate { box.Width = strip.ActualWidth; }; LocationChanged += delegate { if (drop.IsOpen) { drop.HorizontalOffset += 1; drop.HorizontalOffset -= 1; } }; IsVisibleChanged += delegate { if (!IsVisible) Hush1(); };
        }
        const string Only = "film:"; // подсказка открывает сразу один ролик
        void Pick(string u) { bool only = u.StartsWith(Only); BrowserWindow w = Visit(only ? u.Substring(Only.Length) : u, this, this); if (only && w != null) w.Film(true); }
        void Hush1() { drop.IsOpen = false; at = -1; }
        void Offer()
        {
            string q = address.Text.Trim(); List<string[]> l = grown && q.Length == 0 ? new List<string[]>() : Surf.Hints(q); if (Clip(Target(q))) l.Insert(0, new[] { "\uE8B2", "Открыть только видео", Only + Target(q) }); hints.Children.Clear(); at = -1;
            foreach (string[] x in l)
            {
                string url = x[2]; var row = new DockPanel(); row.Children.Add(new TextBlock { Text = x[0], FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = Cyan, Width = 24, VerticalAlignment = VerticalAlignment.Center }); var host = new TextBlock { Text = SiteMarks.Host(url.StartsWith(Only) ? url.Substring(Only.Length) : url), FontSize = 12, Foreground = new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 130, TextTrimming = TextTrimming.CharacterEllipsis }; DockPanel.SetDock(host, Dock.Right); row.Children.Add(host); row.Children.Add(new TextBlock { Text = x[1], FontSize = 14, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                var b = new Border { Child = row, Tag = url, Background = Brushes.Transparent, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 7), Cursor = Cursors.Hand }; System.Windows.Automation.AutomationProperties.SetName(b, x[1]); b.MouseEnter += delegate { at = hints.Children.IndexOf(b); Lit(); }; b.MouseLeftButtonUp += delegate { Hush1(); Pick(url); }; hints.Children.Add(b);
            }
            drop.IsOpen = l.Count > 0 && IsVisible;
        }
        void Lit() { for (int i = 0; i < hints.Children.Count; i++) ((Border)hints.Children[i]).Background = i == at ? Calm : Brushes.Transparent; }

        // ---- одна страница, одно окно ----
        static BrowserWindow Twin(string url, BrowserWindow me) { string k = Surf.Key(url); return k.Length == 0 ? null : all.LastOrDefault(w => w != me && w.grown && !w.closed && (Surf.Key(w.last) == k || w.last == null && Surf.Key(w.first) == k)); }
        // Можно ли открывать: да, если такой страницы ещё нет или человек хочет ещё одну. Иначе покажем открытую.
        static bool Fresh(string url, BrowserWindow me, Window owner)
        {
            BrowserWindow w = Twin(url, me); if (w == null) return true; string said = TwinWindow.Ask(w.name, owner); if (said == "more") return true; if (said == "go" && !w.closed) { if (me != null && !me.grown && !me.closed) me.Close(); w.Front(); } return false;
        }
        // Открыть адрес в окне me, а если его нет, в новом.
        public static BrowserWindow Visit(string url, BrowserWindow me, Window owner)
        {
            if (me != null && me.closed) me = null; if (!Fresh(url, me, owner)) return null; if (me == null) return App.NewBrowser(url); me.Wake(); me.Go(url); return me;
        }
        public static CoreWebView2 Live { get { BrowserWindow w = all.LastOrDefault(x => x.view != null && !x.closed); return w == null ? null : w.view.CoreWebView2; } }
        static readonly List<string> gone = new List<string>();
        static void Again() { if (gone.Count == 0) return; string u = gone[gone.Count - 1]; gone.RemoveAt(gone.Count - 1); Visit(u, null, null); }
        void Shut() { if (Surf.Loads.Any(d => d.By == this && d.State == "run") && !Confirm(this, "Здесь ещё скачивается файл. Закрыть окно и прервать загрузку?", "Закрыть")) return; Close(); }

        // ---- закреплённые окошки: адрес, место и размер возвращаются после перезапуска ----
        static System.Windows.Threading.DispatcherTimer save; static bool coming;
        void Seated() { if (!IsLoaded || Spread || Lent || Hidden || Moving || WindowState != WindowState.Normal || double.IsNaN(Left)) return; seat = new Rect(Left, Top, Width, Height); Pins(); }
        void Pins()
        {
            if (coming || !Pinned && !Surf.Now.Pins.Any()) return; if (save == null) { save = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; save.Tick += delegate { save.Stop(); Pins1(); }; } save.Stop(); save.Start();
        }
        static void Pins1()
        {
            foreach (BrowserWindow w in all) if (w.Pinned && w.seat.IsEmpty) w.seat = new Rect(w.Left, w.Top, w.Width, w.Height);
            Surf.Pins(all.Where(w => w.Pinned && w.grown && SiteMarks.Good(w.Page)).OrderBy(w => w.born).Select(w => new SurfPin { Url = w.Page, Name = w.name, X = w.seat.X, Y = w.seat.Y, W = w.seat.Width, H = w.seat.Height, Near = Math.Round(w.near, 3), Film = w.film }).ToList());
        }
        // NeoRing запустился: окошки встают на свои места без звука. Звук включится, когда в окошко щёлкнут.
        public static void Back()
        {
            List<SurfPin> l = Surf.Now.Pins.ToList(); if (l.Count == 0) return; coming = true;
            try
            {
                foreach (SurfPin p in l)
                {
                    var w = new BrowserWindow { Quiet = true, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, near = p.Near > .2 && p.Near < 5 ? p.Near : 1, quiet = true, muted = true }; w.Rename(p.Name); w.Grow(); w.Width = Math.Max(w.MinWidth, Math.Min(4000, p.W)); w.Height = Math.Max(w.MinHeight, Math.Min(3000, p.H)); if (p.Film) w.FilmBack(p.W, p.H);
                    // экран могли отключить: тогда окошко встаёт на видное место
                    var v = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight); w.Left = Math.Max(v.Left - 20, Math.Min(v.Right - w.Width + 20, p.X)); w.Top = Math.Max(v.Top - 20, Math.Min(v.Bottom - w.Height + 20, p.Y));
                    w.seat = new Rect(w.Left, w.Top, w.Width, w.Height); w.Show(); w.Pin(true); Surf.Back(p.Url, true); w.Go(p.Url);
                }
            }
            finally { coming = false; }
        }
        // Прокси меняется только вместе с перезапуском браузера: закрываем страницы, ждём и открываем их снова.
        public static async Task Renew()
        {
            if (Alive1.Any(w => !(w is BrowserWindow))) throw new InvalidOperationException("сначала закройте окно камеры"); var l = Alive1.OfType<BrowserWindow>().Where(w => w.view != null).ToList();
            if (l.Count > 0)
            {
                CoreWebView2Environment env = await Web.Env(); var end = new TaskCompletionSource<bool>(); env.BrowserProcessExited += delegate { end.TrySetResult(true); };
                foreach (BrowserWindow w in l) { w.Say("Открываю заново…"); var v = w.view; w.view = null; w.starting = null; w.full = false; w.back.IsEnabled = false; v.Close(); }
                await Task.WhenAny(end.Task, Task.Delay(8000));
            }
            Web.Forget(); l.RemoveAll(w => w.closed || w.Page == null); await Task.WhenAll(l.Select(w => w.Start())); foreach (BrowserWindow w in l) if (!w.closed) w.Go(w.Page);
        }

        // ---- масштаб и поиск на странице ----
        double Zoom0 { get { double n = near; near = 1; double s = set1; try { return Zoom(Math.Max(1, place.ActualWidth - 2)); } finally { near = n; set1 = s; } } }
        protected override bool Wheeled(MouseWheelEventArgs e) { Bigger(e.Delta > 0 ? 1 : -1); return true; }
        void Bigger(int way) { if (film) { FilmSize(way == 0 ? 420 + FilmRim : way > 0 ? Width * 1.1 : Width / 1.1); return; } near = way == 0 ? 1 : Math.Max(.4, Math.Min(4, Math.Round(near * (way > 0 ? 1.15 : 1 / 1.15), 3))); if (view != null) { double z = Zoom(Math.Max(1, place.ActualWidth - 2)); view.ZoomFactor = z; } Pins(); }
        Border Seek()
        {
            System.Windows.Automation.AutomationProperties.SetName(look, "Найти на странице"); Button up = Icon("\uE70E", "Предыдущее совпадение"), down = Icon("\uE70D", "Следующее совпадение"), off = Icon("\uE711", "Закрыть поиск"); up.Click += delegate { if (view != null) view.CoreWebView2.Find.FindPrevious(); }; down.Click += delegate { if (view != null) view.CoreWebView2.Find.FindNext(); }; off.Click += delegate { Seek1(false); };
            look.TextChanged += delegate { Seek2(); }; look.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Seek1(false); } else if (e.Key == Key.Enter && view != null) { e.Handled = true; if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) view.CoreWebView2.Find.FindPrevious(); else view.CoreWebView2.Find.FindNext(); } };
            var row = new StackPanel { Orientation = Orientation.Horizontal }; foreach (UIElement x in new UIElement[] { look, count1, up, down, off }) row.Children.Add(x); return new Border { Child = row, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right, Background = new SolidColorBrush(Hue.Argb(0xEE, 0x0A, 0x11, 0x1E)), CornerRadius = new CornerRadius(19), Padding = new Thickness(8, 3, 4, 3), Margin = new Thickness(0, 6, 0, 0) };
        }
        bool counting; void Seek1(bool on)
        {
            if (on && film) return;
            if (on == (seek.Visibility == Visibility.Visible)) { if (on) { Activate(); look.Focus(); look.SelectAll(); } return; } seek.Visibility = on ? Visibility.Visible : Visibility.Collapsed; UpdateLayout(); Fit();
            if (on) { Activate(); look.Focus(); look.SelectAll(); if (look.Text.Length > 0) Seek2(); } else if (view != null) { try { view.CoreWebView2.Find.Stop(); } catch (Exception) { } count1.Text = ""; }
        }
        async void Seek2()
        {
            if (view == null || seek.Visibility != Visibility.Visible) return; CoreWebView2 c = view.CoreWebView2; string q = look.Text;
            try
            {
                if (!counting) { counting = true; EventHandler<object> n = delegate { Count2(); }; c.Find.MatchCountChanged += n; c.Find.ActiveMatchIndexChanged += n; }
                if (q.Trim().Length == 0) { c.Find.Stop(); count1.Text = ""; return; } CoreWebView2FindOptions o = c.Environment.CreateFindOptions(); o.FindTerm = q; o.ShouldHighlightAllMatches = true; o.SuppressDefaultFindDialog = true; await c.Find.StartAsync(o); if (q == look.Text) Count2();
            }
            catch (Exception ex) { count1.Text = "Не ищет: " + ex.Message; }
        }
        void Count2() { if (view == null || look.Text.Trim().Length == 0) return; int n = view.CoreWebView2.Find.MatchCount, i = view.CoreWebView2.Find.ActiveMatchIndex; count1.Text = n <= 0 ? "нет" : Math.Max(1, i) + " из " + n; }

        // Привычные сочетания. Работают и в адресе, и на самой странице.
        bool Hot(int k, bool ctrl, bool shift)
        {
            Action a = null; if (!ctrl || (Keyboard.Modifiers & ModifierKeys.Alt) != 0 || !grown) return false;
            if (k == 'F') a = delegate { Seek1(true); }; else if (k == 'H') a = delegate { App.ShowSurf("past", this); }; else if (k == 'J') a = delegate { App.ShowSurf("load", this); }; else if (k == 'T' && shift) a = Again;
            else if (k == 0xBB || k == 0x6B) a = delegate { Bigger(1); }; else if (k == 0xBD || k == 0x6D) a = delegate { Bigger(-1); }; else if (k == '0' || k == 0x60) a = delegate { Bigger(0); };
            if (a == null) return false; Dispatcher.BeginInvoke(a); return true;
        }
        // Зафиксированное окно остаётся на экране, когда NeoRing закрывается.
        void Pin(bool on)
        {
            Pinned = on; pin.Content = on ? "\uE840" : "\uE718"; string t = on ? "Окно зафиксировано. Нажмите, чтобы оно снова закрывалось вместе с NeoRing" : "Зафиксировать: окно останется поверх других программ и вернётся сюда после перезапуска"; pin.ToolTip = t; Pins(); Fit(); System.Windows.Automation.AutomationProperties.SetName(pin, on ? "Окно зафиксировано" : "Зафиксировать окно");
            if (on) pin.Foreground = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)); else pin.ClearValue(ForegroundProperty);
        }
        void Mute(bool on) { muted = on; if (!on) quiet = false; if (view != null) view.CoreWebView2.IsMuted = on; Sound(); BarLook(); }
        void Sound()
        {
            sound.Visibility = grown && (muted || view != null && view.CoreWebView2.IsDocumentPlayingAudio) ? Visibility.Visible : Visibility.Collapsed; sound.Content = muted ? "\uE74F" : "\uE767"; string t = muted ? "Включить звук в этом окне" : "Выключить звук в этом окне"; sound.ToolTip = t; System.Windows.Automation.AutomationProperties.SetName(sound, t);
if (muted) sound.Foreground = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)); else sound.ClearValue(ForegroundProperty);
        }
        void Rename(string s) { name = string.IsNullOrWhiteSpace(s) ? "Без названия" : s.Trim(); Caption(name.Length > 45 ? name.Substring(0, 45) + "…" : name); }
        static int count; readonly int born = ++count;
        public void Front() { Wake(); if (view != null && page.IsVisible) { page.Activate(); view.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); } else address.Focus(); }
    }
}
