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
        static Task<CoreWebView2Environment> Create()
        {
            Directory.CreateDirectory(Dir); string loader = Path.Combine(Dir, "WebView2Loader.dll"); byte[] b = Part("WebView2.Loader");
            if (!File.Exists(loader) || !File.ReadAllBytes(loader).SequenceEqual(b)) File.WriteAllBytes(loader, b);
            CoreWebView2Environment.SetLoaderDllFolderPath(Dir);
            return CoreWebView2Environment.CreateAsync(null, Path.Combine(Dir, "Data"), new CoreWebView2EnvironmentOptions(null, CultureInfo.CurrentUICulture.Name));
        }
    }

    // Неоновое окно, внутри которого живёт страница.
    abstract class PageWindow : NeoWindow
    {
        protected readonly Border place = new Border { Background = Dark, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 10, 0, 0) };
        protected readonly TextBlock hint = new TextBlock { Foreground = Brushes.White, FontSize = 16, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(30) };
        protected Window page; protected CoreWebView2Controller view; protected Task<CoreWebView2> starting; protected bool closed; IntPtr hwnd; bool full; GD.Rectangle put; protected bool live; // live: страница показана, а не подсказка
        protected PageWindow(string title) : base(title, true)
        {
            place.Child = hint; LocationChanged += delegate { Fit(); }; place.LayoutUpdated += delegate { Fit(); };
            IsVisibleChanged += delegate { if (page == null || closed) return; if (!IsVisible) page.Hide(); else if (live) Reveal(); };
            StateChanged += delegate { if (page == null || closed) return; if (WindowState != WindowState.Normal) page.Hide(); else if (live) Reveal(); }; // без рамки странице на экране делать нечего
            MinWidth = 440;
            Closed += delegate { closed = true; var v = view; view = null; if (v != null) try { v.Close(); } catch (COMException) { } catch (InvalidOperationException) { } };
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
            v.DefaultBackgroundColor = Hue.Gd(9, 13, 24); view = v; put = GD.Rectangle.Empty; CoreWebView2 c = v.CoreWebView2; uint host = c.BrowserProcessId; Web.Know(host);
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
        protected virtual double Zoom(double width) { return 0; } // масштаб страницы для такой ширины; 0: не трогать
        protected void Fit()
        {
            if (view == null || Moving || !IsLoaded || WindowState != WindowState.Normal || !place.IsVisible || place.ActualWidth < 10 || place.ActualHeight < 10) return;
            GD.Rectangle r;
            if (full)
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

    class BrowserWindow : PageWindow
    {
        static readonly List<BrowserWindow> all = new List<BrowserWindow>();
        public static BrowserWindow Last { get { return all.LastOrDefault(); } }

        // Сначала это одна строка для адреса. После Enter под ней появляется страница, целиком вписанная в окошко.
        public static BrowserWindow Waiting1 { get { return all.FirstOrDefault(w => !w.grown && w.address.Text.Trim().Length == 0); } }
        bool grown; double cap = double.PositiveInfinity; const double Thin = 440, Layout = 1040; // Layout: на такую ширину рассчитаны обычные сайты
        readonly TextBox address = new TextBox { Height = 34, FontSize = 15, MaxLength = 4000, Background = Brushes.Transparent, ToolTip = "Адрес сайта или что найти" };
        readonly TextBlock empty = new TextBlock { Text = "Адрес сайта или что найти", FontSize = 15, Opacity = .5, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        readonly Button back = Icon("\uE72B", "Назад"), sound = Icon("\uE767", "Выключить звук в этом окне"), pin = Icon("\uE718", "Зафиксировать: окно останется на экране, когда NeoRing закроется"), more = Icon("\uE712", "Другие окна и действия"), shut = Icon("\uE8BB", "Закрыть");
        readonly Border strip = new Border { Background = new SolidColorBrush(Hue.Argb(0xEE, 0x0A, 0x11, 0x1E)), CornerRadius = new CornerRadius(21), Padding = new Thickness(4, 3, 6, 3), Height = 42 };
        readonly TextBlock grip = new TextBlock { Text = "\uE784", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, Width = 34, TextAlignment = TextAlignment.Center, Foreground = Cyan, VerticalAlignment = VerticalAlignment.Center };


        public BrowserWindow opener; Point? grab; bool pulled, muted, typing; string name = "Новое окно";

        static new Button Icon(string glyph, string tip)
        {
            var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Width = 36, Height = 34, Padding = new Thickness(0), Margin = new Thickness(2, 0, 2, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip, Focusable = false };
            System.Windows.Automation.AutomationProperties.SetName(b, tip); return b;
        }
        public BrowserWindow() : base("Браузер")
        {
            Naked(); Width = Thin; MinWidth = 380; MinHeight = 60; Height = MaxHeight = 42 + 2 * NeoFrame.Pad; hint.Text = "Открываю…"; hint.FontSize = 14; place.Margin = new Thickness(0, 6, 0, 0); all.Add(this); System.Windows.Automation.AutomationProperties.SetName(address, "Адрес сайта или поиск");
            var row = new DockPanel(); var hold = new Border { Background = Brushes.Transparent, Child = grip, Cursor = Cursors.SizeAll, ToolTip = "Потяните, чтобы сдвинуть окно" }; DockPanel.SetDock(hold, Dock.Left); row.Children.Add(hold); DockPanel.SetDock(back, Dock.Left); row.Children.Add(back); foreach (Button b in new[] { shut, more, pin, sound }) { DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); } var line = new Grid { Cursor = Cursors.IBeam }; line.Children.Add(empty); line.Children.Add(address); row.Children.Add(line); strip.Child = row;
            var p = new DockPanel(); DockPanel.SetDock(strip, Dock.Top); p.Children.Add(strip); p.Children.Add(place); Body = p; back.IsEnabled = false;
            foreach (UIElement x in new UIElement[] { back, sound, pin, more, place }) x.Visibility = Visibility.Collapsed;
            // Окно едет за любое место полоски, даже за адрес и кнопки: щелчок остаётся щелчком, а если потянуть, сдвинется окно.
            strip.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { grab = e.GetPosition(strip); };
            strip.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { grab = null; if (pulled) e.Handled = true; }; // окно тянули за кнопку: это не щелчок
            strip.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (grab == null) return; if (e.LeftButton != MouseButtonState.Pressed) { grab = null; return; } Vector v = e.GetPosition(strip) - grab.Value; if (Math.Abs(v.X) < 6 && Math.Abs(v.Y) < 6) { e.Handled = true; return; }
                grab = null; e.Handled = true; pulled = true; try { Carry(e); } finally { pulled = false; if (Mouse.Captured != null) Mouse.Capture(null); }
            };
            pin.Click += delegate { Pin(!Pinned); };
            shut.Click += delegate { Close(); };

            address.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; string u = Target(address.Text); if (u != null) Go(u); } };
            address.TextChanged += delegate { empty.Visibility = address.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (address.IsKeyboardFocused) typing = true; };
            address.GotKeyboardFocus += delegate { Dispatcher.BeginInvoke(new Action(address.SelectAll)); };
            address.LostKeyboardFocus += delegate { typing = false; };
            back.Click += delegate { if (view != null) view.CoreWebView2.GoBack(); };
            more.Click += delegate { ContextMenu menu = List(); menu.PlacementTarget = more; menu.IsOpen = true; };
            sound.Click += delegate { Mute(!muted); };
            Activated += delegate { all.Remove(this); if (!closed) all.Add(this); };
            Loaded += delegate { if (ShowActivated && opener == null) address.Focus(); };
            Closed += delegate
            {
                all.Remove(this);
                if (opener != null && !opener.closed && (opener.Hidden || opener.WindowState == WindowState.Minimized)) opener.Wake(); // вернуться туда, откуда открылось окно входа
            };
            Sound();
        }
        // Адрес введён: строка вырастает в окошко со страницей.
        void Grow()
        {
            if (grown) return; grown = true; foreach (UIElement x in new UIElement[] { back, sound, pin, more, place }) x.Visibility = Visibility.Visible;
            MaxHeight = double.PositiveInfinity; MinWidth = Thin; MinHeight = 240; Width = 620; Height = 440; UpdateLayout(); Arrange();
        }
        // Страница видна целиком, как на большом экране, только меньше. Чем шире окошко, тем крупнее.
        bool small; protected override double Zoom(double width) { return Math.Max(.3, Math.Min(1, width / (small ? 520 : Layout))); }
        protected override double Best { get { return Need; } }
        protected override void Narrow(double max) { base.Narrow(Math.Min(max, cap)); }
        // Пустую строку не возвращаем вместе с кольцом: она откроется снова по кнопке.
        protected override void Away() { if (!grown && address.Text.Trim().Length == 0) Close(); else base.Away(); }
        // Окошек стало много: они встают плиткой по обе стороны от кольца.
        protected override int Crowded(Native.RECT work, Native.RECT? ring, double dpi)
        {
            if (!grown || Pinned && !ring.HasValue) return 2; var l = all.Where(w => w.grown && w.IsVisible && !w.Hidden && w.WindowState == WindowState.Normal).OrderBy(w => w.born).ToList(); if (!l.Contains(this)) return 2;
            var sides = new List<int[]>(); if (ring.HasValue) { sides.Add(new[] { work.L, ring.Value.L }); sides.Add(new[] { ring.Value.R, work.R }); } else sides.Add(new[] { work.L, work.R });
            int high = (work.B - work.T) / 2; var slots = new List<Native.RECT>();
            for (int row = 0; row < 2; row++) foreach (int[] s in sides) { int n = Math.Min(ring.HasValue ? 2 : 4, (int)((s[1] - s[0]) / (Thin * dpi))); for (int i = 0; i < n; i++) { int w = (s[1] - s[0]) / n; slots.Add(new Native.RECT { L = s[0] + i * w, R = s[0] + (i + 1) * w, T = work.T + row * high, B = work.T + (row + 1) * high }); } }
            var kept = l.Where(w => (w.Kept || w.Pinned && !w.Lent) && w != this).Select(w => { Native.RECT k; Native.GetWindowRect(new WindowInteropHelper(w).Handle, out k); return k; }).ToList(); l.RemoveAll(w => (w.Kept || w.Pinned && !w.Lent) && w != this); // передвинутые окна остаются на месте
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
            bool live = view != null; add("Ещё одно окно", true, delegate { App.NewBrowser(); }); add("Обновить страницу", live, delegate { view.CoreWebView2.Reload(); }); add("Вперёд", live && view.CoreWebView2.CanGoForward, delegate { view.CoreWebView2.GoForward(); }); add("Открыть в обычном браузере", true, Outside); add("Свернуть", true, delegate { WindowState = WindowState.Minimized; });
            foreach (BrowserWindow x in all.Where(w => w != this).OrderBy(w => w.born)) { BrowserWindow to = x; string n = x.name.Length > 40 ? x.name.Substring(0, 40) + "…" : x.name; add("Перейти: " + n, true, to.Front); add((x.muted ? "Включить звук: " : "Выключить звук: ") + n, true, delegate { to.Mute(!to.muted); }); }
            return m;
        }
        // Адрес сайта как есть, остальное ищем в Google.
        public static string Target(string s)
        {
            s = s.Trim();
            return s.Length == 0 ? null : Space.Url(s) ?? "https://www.google.com/search?q=" + Uri.EscapeDataString(s);
        }


        public async void Go(string url)
        {
            address.Text = url; typing = false; Grow(); if (view == null) hint.Text = "Открываю…";
            try { CoreWebView2 c = await Start(); if (closed) return; c.Navigate(url); if (!IsVisible) { live = true; return; } Reveal(); if (Moving) return; page.Activate(); view.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); }
            catch (WebView2RuntimeNotFoundException) { Say("Для сайтов внутри NeoRing нужен компонент Microsoft Edge WebView2. Пока его нет, нажмите «…» и «Открыть в обычном браузере»."); }
            catch (Exception ex) { if (!closed) Say("Не получилось открыть: " + ex.Message); }
        }


        protected override void Setup(CoreWebView2Environment env, CoreWebView2 c)
        {
            c.IsMuted = muted;
            foreach (string h in Web.Ads) foreach (string mask in new[] { "*://" + h + "/*", "*://*." + h + "/*" }) c.AddWebResourceRequestedFilter(mask, CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            c.WebResourceRequested += delegate(object s, CoreWebView2WebResourceRequestedEventArgs e) { if (e.ResourceContext != CoreWebView2WebResourceContext.Document) e.Response = env.CreateWebResourceResponse(null, 403, "Blocked", ""); };
            c.DocumentTitleChanged += delegate { Rename(c.DocumentTitle); };
            c.SourceChanged += delegate { if (!typing) address.Text = c.Source == "about:blank" ? "" : c.Source; };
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
                        BrowserWindow w = App.NewBrowser(null, this); w.small = e.WindowFeatures.HasSize; w.Grow(); w.Mute(muted); if (Pinned) w.Pin(true);
                        e.NewWindow = await w.Start(); w.Reveal();
                    }
                    catch (Exception ex) { Say("Не получилось открыть окно: " + ex.Message); }
            };
            view.AcceleratorKeyPressed += delegate(object s, CoreWebView2AcceleratorKeyPressedEventArgs e)
            {
                if (e.KeyEventKind != CoreWebView2KeyEventKind.KeyDown) return; bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                if (ctrl && e.VirtualKey == 'L') { e.Handled = true; Dispatcher.BeginInvoke(new Action(delegate { Activate(); address.Focus(); })); }
                else if (ctrl && (e.VirtualKey == 'T' || e.VirtualKey == 'N')) { e.Handled = true; Dispatcher.BeginInvoke(new Action(delegate { App.NewBrowser(); })); }
                else if (ctrl && e.VirtualKey == 'W') { e.Handled = true; Dispatcher.BeginInvoke(new Action(Close)); }
            };
        }
        // Зафиксированное окно остаётся на экране, когда NeoRing закрывается.
        void Pin(bool on)
        {
            Pinned = on; pin.Content = on ? "\uE840" : "\uE718"; string t = on ? "Окно зафиксировано. Нажмите, чтобы оно снова закрывалось вместе с NeoRing" : "Зафиксировать: окно останется на экране, когда NeoRing закроется"; pin.ToolTip = t; System.Windows.Automation.AutomationProperties.SetName(pin, on ? "Окно зафиксировано" : "Зафиксировать окно");
            if (on) pin.Foreground = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)); else pin.ClearValue(ForegroundProperty);
        }
        void Mute(bool on) { muted = on; if (view != null) view.CoreWebView2.IsMuted = on; Sound(); }
        void Sound()
        {
            sound.Content = muted ? "\uE74F" : "\uE767"; string t = muted ? "Включить звук в этом окне" : "Выключить звук в этом окне"; sound.ToolTip = t; System.Windows.Automation.AutomationProperties.SetName(sound, t);
if (muted) sound.Foreground = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)); else sound.ClearValue(ForegroundProperty);
        }
        void Rename(string s) { name = string.IsNullOrWhiteSpace(s) ? "Без названия" : s.Trim(); Caption(name.Length > 45 ? name.Substring(0, 45) + "…" : name); }
        static int count; readonly int born = ++count;
        public void Front() { Wake(); if (view != null && page.IsVisible) { page.Activate(); view.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); } else address.Focus(); }
    }
}
