// Окошко с программой: любая программа Windows живёт в рамке NeoRing, как сайт в окошке браузера. В одной рамке может быть несколько программ: рядом, друг под другом или вкладками.
// Чужое окно не вшивается внутрь: оно лежит точно на своём месте и ездит вместе с рамкой. Зависнет или закроется программа, NeoRing это не заденет, и наоборот.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace NeoRing
{
    // Что запоминается. Target: чем открыть снова, Key: файл программы. Hwnd, Pid и дальше: каким было окно, пока оно в рамке. Если NeoRing закроют силой, при следующем запуске оно вернётся к этому виду. G: номер общего окошка, если программ в нём несколько.
    class WidgetSave { public string Target = "", Key = "", Title = ""; public double X, Y, W, H; public bool Pin; public long Hwnd; public long Pid; public int Style; public int L, T, R, B; public bool Big, Top; public int G; public double Share; public int Flow; public bool On; }

    // Чужие окна: найти, узнать чьё, поставить на место.
    static class Alien
    {
        delegate bool Each(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Each f, IntPtr p);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int how);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint what);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Native.RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Native.POINT p);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out Native.RECT v, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, uint f, StringBuilder s, ref int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref int n, StringBuilder s);
        public const uint Quiet = 0x4010; // не ждать чужую программу и не забирать у неё клавиши

        public static uint Pid(IntPtr h) { uint p; return Native.GetWindowThreadProcessId(h, out p) == 0 ? 0 : p; }
        // У программ из Магазина окно держит общая служба, а сама программа сидит внутри.
        static uint Real(IntPtr h) { uint own = Pid(h), real = own; if (Class(h) == "ApplicationFrameWindow") EnumChildWindows(h, delegate(IntPtr c, IntPtr p) { uint q = Pid(c); if (q == 0 || q == own) return true; real = q; return false; }, IntPtr.Zero); return real; }
        public static string Class(IntPtr h) { var s = new StringBuilder(100); Native.GetClassName(h, s, s.Capacity); return s.ToString(); }
        // file: программа на диске; again: чем открыть её снова.
        public static void Who(IntPtr h, out string file, out string again)
        {
            file = again = ""; IntPtr p = OpenProcess(0x1000, false, Real(h)); if (p == IntPtr.Zero) return;
            try { int n = 1000; var s = new StringBuilder(n); if (QueryFullProcessImageName(p, 0, s, ref n)) file = again = s.ToString(); n = 300; s = new StringBuilder(n); if (GetApplicationUserModelId(p, ref n, s) == 0 && s.Length > 0) again = "shell:AppsFolder\\" + s; } finally { CloseHandle(p); }
        }
        // Обычные окна программ, которые видно на панели задач.
        public static List<IntPtr> All()
        {
            var l = new List<IntPtr>(); uint me = (uint)Process.GetCurrentProcess().Id; EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                int cloak, ex; uint pid = Pid(h); if (!IsWindowVisible(h) || pid == 0 || pid == me || Web.Ours(pid) || Plug.Ours(pid)) return true; ex = Native.GetWindowLong(h, -20); if ((ex & 0x80) != 0 || GetWindow(h, 4) != IntPtr.Zero && (ex & 0x40000) == 0) return true;
                if (DwmGetWindowAttribute(h, 14, out cloak, 4) == 0 && cloak != 0 || Class(h) == "Progman" || Class(h) == "WorkerW" || Seen.Title(h).Length == 0) return true; Native.RECT r; if (!Native.IsIconic(h) && (!Native.GetWindowRect(h, out r) || r.R - r.L < 60 || r.B - r.T < 40)) return true; l.Add(h); return true;
            }, IntPtr.Zero); return l;
        }
        // Видимая часть окна: у многих программ вокруг есть ещё прозрачная кромка для мыши.
        public static bool Shape(IntPtr h, out Native.RECT all, out Native.RECT seen) { seen = new Native.RECT(); if (!Native.GetWindowRect(h, out all)) return false; if (DwmGetWindowAttribute(h, 9, out seen, 16) != 0 || seen.R <= seen.L) seen = all; return true; }
        // Заголовок рисует Windows, а не сама программа. Только такой можно убрать: у остальных он часть содержимого.
        public static bool Plain(IntPtr h) { Native.RECT r, c; var p = new Native.POINT(); if ((Native.GetWindowLong(h, -16) & 0x00C00000) != 0x00C00000 || Class(h) == "ApplicationFrameWindow" || !Native.GetWindowRect(h, out r) || !GetClientRect(h, out c) || !ClientToScreen(h, ref p)) return false; return p.Y - r.T >= 20; }
        public static Point Inside(IntPtr h) { Native.RECT c; return GetClientRect(h, out c) ? new Point(c.R - c.L, c.B - c.T) : new Point(); }
        // false: Windows не разрешила, обычно потому, что программа запущена от имени администратора.
        public static bool Put(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f) { return SetWindowPos(h, after, x, y, w, hh, f) || Marshal.GetLastWin32Error() != 5; }
        public static ImageSource Icon(string file)
        {
            try { if (!File.Exists(file)) return null; using (var i = System.Drawing.Icon.ExtractAssociatedIcon(file)) { if (i == null) return null; var b = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; } } catch (Exception) { return null; }
        }
        public static void Open(string target)
        {
            if (target.StartsWith("shell:")) { using (Process.Start(new ProcessStartInfo("explorer.exe", target))) { } return; }
            var s = new ProcessStartInfo(target) { UseShellExecute = true }; string d = Path.GetDirectoryName(target); if (!string.IsNullOrEmpty(d)) s.WorkingDirectory = d; using (Process.Start(s)) { }
        }
        // Вернуть окну заголовок, место и размер, какими они были до рамки.
        public static void Back(WidgetSave a)
        {
            IntPtr h = new IntPtr(a.Hwnd); if (a.Hwnd == 0 || !Native.IsWindow(h) || Pid(h) != a.Pid) return; if (a.Style != 0) Native.SetWindowLong(h, -16, Native.GetWindowLong(h, -16) | a.Style & 0x00C40000);
            if (!a.Top) Put(h, new IntPtr(-2), 0, 0, 0, 0, 3 | Quiet); if (Native.IsIconic(h) || !IsWindowVisible(h)) ShowWindowAsync(h, 4); if (a.R > a.L) Put(h, IntPtr.Zero, a.L, a.T, a.R - a.L, a.B - a.T, 0x24 | Quiet); if (a.Big) ShowWindowAsync(h, 3);
        }
    }

    // Одна программа внутри окошка: её место, выбор и само чужое окно.
    class Spot
    {
        static readonly Brush Dark = NeoWindow.Dark; readonly ProgWindow own; public readonly Border place = new Border { Background = Dark }; public readonly Border host = new Border(); public readonly Button cross;
        // stage: окно программы; it: какой она была и как её открыть. shown: программу сейчас видно, moved: когда мы её двигали, calm: до этого времени не судим о ней, она ещё выполняет сказанное. NeedW, NeedH: меньше этого программа быть не хочет. Share: доля места рядом с другими.
        public IntPtr stage; public WidgetSave it = new WidgetSave(); public bool shown, drawn, picking, Off; bool vast; int tries, grown; Native.RECT laid; DateTime moved, named; public DateTime calm; public int turn; public double NeedW, NeedH, Share = 1; public string Name = ""; public ImageSource Pic;
        public Spot(ProgWindow owner) { own = owner; cross = ProgWindow.Mini("\uE8BB", "Убрать это место из окошка"); cross.HorizontalAlignment = HorizontalAlignment.Right; cross.VerticalAlignment = VerticalAlignment.Top; cross.Margin = new Thickness(0, 4, 4, 0); cross.Click += delegate { own.Drop1(this); }; var g = new Grid(); g.Children.Add(host); g.Children.Add(cross); place.Child = g; place.SizeChanged += delegate { own.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Lay)); }; }
        bool Gone1 { get { return Off || own.closed; } } public bool Live { get { return stage != IntPtr.Zero; } } public double MinW { get { return Math.Max(NeedW, picking ? 270 : 120); } } public double MinH { get { return Math.Max(NeedH, picking ? 120 : 80); } }
        void Note(string s, bool again = false)
        {
            drawn = false; own.Face(); var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12) }; p.Children.Add(new TextBlock { Text = s, FontSize = 15, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center }); var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
            if (again && it.Target.Length > 0) { var b = new Button { Content = "Открыть снова", Margin = new Thickness(4) }; b.Click += delegate { Launch(it.Target, it.Key); }; row.Children.Add(b); } if (again) { var c = new Button { Content = "Выбрать другую", Margin = new Thickness(4) }; c.Click += delegate { Choose(); }; row.Children.Add(c); } p.Children.Add(row); host.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p, VerticalContentAlignment = VerticalAlignment.Center };
        }

        // ---- выбор программы ----
        public async void Choose()
        {
            int n = ++turn; Name = "Какую программу вставить?"; Pic = null; picking = true; Note("Смотрю, что открыто…"); drawn = true; own.Mins(); var busy = new HashSet<IntPtr>(ProgWindow.Every.Select(q => q.stage));
            var l = await Task.Run(() => Alien.All().Where(h => !busy.Contains(h)).Select(h => { string f, a; Alien.Who(h, out f, out a); return new { H = h, Title = Seen.Title(h), App = Seen.App(h), Icon = Alien.Icon(f) }; }).ToList()); if (n != turn || Gone1) return;
            var p = new StackPanel { Margin = new Thickness(14, 12, 14, 12) }; Action<string> title = s => p.Children.Add(new TextBlock { Text = s, FontSize = 13, Opacity = .75, Margin = new Thickness(4, 4, 0, 8) });
            var file = new Button { Content = "Открыть программу с компьютера…", Height = 42, FontSize = 15, Margin = new Thickness(0, 0, 0, 10) }; file.Click += delegate { var d = new OpenFileDialog { Title = "Какую программу вставить?", Filter = "Программы и ярлыки|*.exe;*.lnk", DereferenceLinks = false }; if (d.ShowDialog(own) == true) Launch(d.FileName, ""); }; p.Children.Add(file);
            title(l.Count > 0 ? "Или выберите из открытых" : "Открытых программ нет. Запустите нужную или перетащите сюда её ярлык"); foreach (var x in l)
            {
                IntPtr h = x.H; var row = new DockPanel(); var pic = new Image { Source = x.Icon, Width = 26, Height = 26, Margin = new Thickness(0, 0, 12, 0) }; DockPanel.SetDock(pic, Dock.Left); row.Children.Add(pic); var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; two.Children.Add(new TextBlock { Text = x.Title, FontSize = 15, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }); if (x.App.Length > 0 && x.App != x.Title) two.Children.Add(new TextBlock { Text = x.App, FontSize = 12, Opacity = .7, TextTrimming = TextTrimming.CharacterEllipsis }); row.Children.Add(two);
                var b = new Button { Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 7, 14, 7), MinHeight = 46, Margin = new Thickness(0, 0, 0, 6), ToolTip = x.Title }; AutomationProperties.SetName(b, x.Title); b.Click += delegate { if (!Native.IsWindow(h)) { Choose(); return; } Take(h, null, true); }; p.Children.Add(b);
            }
            if (l.Count > 0) p.Children.Add(new TextBlock { Text = "Сюда можно перетащить и ярлык программы", FontSize = 13, Opacity = .6, Margin = new Thickness(4, 4, 0, 0), TextWrapping = TextWrapping.Wrap }); host.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p };
        }
        // Открыть программу и дождаться её окна. key: файл программы, если он известен. have: подойдёт и уже открытое окно.
        public async void Launch(string target, string key, bool have = false)
        {
            int n = ++turn; string file = key.Length > 0 ? key : Path.GetExtension(target).ToLowerInvariant() == ".exe" ? target : ""; Name = Path.GetFileNameWithoutExtension(target.StartsWith("shell:") ? file : target); drawn = false; Note("Открываю программу…"); var before = new HashSet<IntPtr>(Alien.All());
            Func<IntPtr, bool> same = h => { string f, a; Alien.Who(h, out f, out a); return file.Length > 0 && string.Equals(f, file, StringComparison.OrdinalIgnoreCase); }; Func<IntPtr, bool> free = h => !ProgWindow.Every.Any(q => q.stage == h);
            if (have) { IntPtr h = before.FirstOrDefault(q => free(q) && same(q)); if (h != IntPtr.Zero) { Take(h, null, false); return; } }
            try { Alien.Open(target); } catch (Exception ex) { it.Target = target; it.Key = file; Note("Программа не открылась: " + ex.Message, true); return; }
            // Заставка живёт недолго, поэтому берём окно, которое простояло хотя бы секунду. Если новое окно не появилось, программа открылась в уже имеющемся.
            var since = new Dictionary<IntPtr, DateTime>(); var clock = Stopwatch.StartNew(); while (clock.Elapsed.TotalSeconds < 40)
            {
                await Task.Delay(250); if (n != turn || Gone1) return; var now = Alien.All().Where(free).ToList(); foreach (IntPtr h in since.Keys.Where(h => !now.Contains(h)).ToList()) since.Remove(h); foreach (IntPtr h in now) if (!before.Contains(h) && !since.ContainsKey(h)) since[h] = DateTime.Now;
                var ripe = since.Where(x => (DateTime.Now - x.Value).TotalSeconds >= 1).Select(x => x.Key).ToList(); IntPtr got = ripe.FirstOrDefault(same); if (got == IntPtr.Zero && clock.Elapsed.TotalSeconds > 4 && ripe.Count == 1) got = ripe[0]; if (got == IntPtr.Zero && clock.Elapsed.TotalSeconds > 6) got = now.FirstOrDefault(h => before.Contains(h) && same(h)); if (got != IntPtr.Zero) { Take(got, null, !own.Silent, target); return; }
            }
            it.Target = target; it.Key = file; Note("Окно программы так и не появилось. Если она открылась, выберите её из списка.", true);
        }

        // ---- программа в рамке ----
        // was: каким окно было до рамки, если оно уже без заголовка.
        public void Take(IntPtr h, WidgetSave was, bool focus, string target = null)
        {
            turn++; Native.RECT r, seen; if (ProgWindow.Every.Any(q => q != this && q.stage == h) || !Alien.Shape(h, out r, out seen)) { Choose(); return; } string file, again; Alien.Who(h, out file, out again);
            bool plain = Alien.Plain(h), icon1 = Native.IsIconic(h), big = Alien.IsZoomed(h); if (was == null) was = new WidgetSave { Style = plain || icon1 && Alien.Class(h) != "ApplicationFrameWindow" ? Native.GetWindowLong(h, -16) & 0x00C40000 : 0, L = icon1 || big ? 0 : r.L, T = icon1 || big ? 0 : r.T, R = icon1 || big ? 0 : r.R, B = icon1 || big ? 0 : r.B, Big = big, Top = (Native.GetWindowLong(h, -20) & 8) != 0 };
            was.Hwnd = h.ToInt64(); was.Pid = Alien.Pid(h); was.Key = file; was.Target = target != null && target.ToLowerInvariant().EndsWith(".lnk") ? target : again; was.Title = Seen.Title(h); it = was;
            if (!Alien.Put(h, IntPtr.Zero, 0, 0, 0, 0, 0x7 | Alien.Quiet)) { it.Hwnd = 0; Note("Эта программа запущена от имени администратора, и Windows не разрешает её двигать. Откройте её обычным способом или выберите другую.", true); return; }
            stage = h; drawn = picking = vast = false; tries = grown = 0; NeedW = NeedH = 0; laid = new Native.RECT(); host.Child = null; Pic = Alien.Icon(file); if (own.cur != this && own.Flow == 2 && focus) own.cur = this; own.Mins(); own.UpdateLayout(); Named();
            if (icon1 || big) Alien.ShowWindowAsync(h, icon1 ? 4 : 9); calm = DateTime.Now.AddMilliseconds(icon1 || big ? 500 : 150); shown = true; bare = false; own.Taken(); Lay(); ProgWindow.Keep(); if (focus) Alien.SetForegroundWindow(h);
        }
        bool bare; // заголовок уже убран. У свёрнутого окна его видно только после того, как оно развернётся
        void Bare() { if (bare || Native.IsIconic(stage) || Alien.IsZoomed(stage)) return; bare = true; if (!Alien.Plain(stage)) return; Point full = (Native.GetWindowLong(stage, -16) & 0x40000) == 0 ? Alien.Inside(stage) : new Point(); if (it.Style == 0) it.Style = Native.GetWindowLong(stage, -16) & 0x00C40000; Native.SetWindowLong(stage, -16, Native.GetWindowLong(stage, -16) & ~0x00C40000); Alien.Put(stage, IntPtr.Zero, 0, 0, 0, 0, 0x27 | Alien.Quiet); ProgWindow.Keep();
            // Окно, которое нельзя растягивать, видно целиком: рамка подстраивается под него.
            if (full.X < 60 || full.Y < 40 || own.Wide || place.ActualWidth < 20) return; double dpi = VisualTreeHelper.GetDpi(own).DpiScaleX; own.Suit(this, full.X / dpi, full.Y / dpi);
        }
        // Отпустить программу: она снова обычное окно.
        public void Free() { if (!Live) return; stage = IntPtr.Zero; Alien.Back(it); it.Hwnd = 0; it.Style = 0; NeedW = NeedH = 0; own.Mins(); ProgWindow.Keep(); }
        void Named() { named = DateTime.Now; string t = Seen.Title(stage); if (t.Length == 0 || t == Name) return; Name = it.Title = t; own.Face(); }
        bool Ready { get { return Live && own.IsVisible && !own.Hidden && own.WindowState == WindowState.Normal && own.Seen1(this); } }
        public void Raise() { if (!Live || !shown) return; Alien.Put(stage, new IntPtr(-1), 0, 0, 0, 0, 3 | Alien.Quiet); if (!own.Topmost) Alien.Put(stage, new IntPtr(-2), 0, 0, 0, 0, 3 | Alien.Quiet); } // просто «наверх» Windows чужому окну не даёт, а через «поверх всех» и обратно даёт
        public void Under(IntPtr after) { Alien.Put(stage, after, 0, 0, 0, 0, 3 | Alien.Quiet); }
        // true: программа на месте, можно смотреть, кто впереди и не сдвинулась ли она.
        public bool Watch()
        {
            if (!Live) return false; if (!Native.IsWindow(stage)) { Gone(); return false; }
            bool see = Ready && !own.Moving1, small = Native.IsIconic(stage), quiet = DateTime.Now < calm; if ((DateTime.Now - named).TotalSeconds > 1) Named();
            // Рамка и программа сворачиваются и возвращаются вместе, с какой бы стороны это ни сделали.
            if (see != shown) { shown = see; calm = DateTime.Now.AddMilliseconds(600); if (see) { Alien.ShowWindowAsync(stage, 4); laid = new Native.RECT(); own.Above(); Lay(); } else Alien.ShowWindowAsync(stage, 7); return false; }
            if (quiet) { if (see && !small) { Bare(); Lay(); } return false; }
            if (see && small) { shown = false; calm = DateTime.Now.AddMilliseconds(600); own.WindowState = WindowState.Minimized; return false; }
            if (!see && !small && !own.Moving1) { calm = DateTime.Now.AddMilliseconds(600); if (!own.Seen1(this)) own.Pick(this); else if (own.Hidden) own.Wake(); else if (own.WindowState == WindowState.Minimized) own.WindowState = WindowState.Normal; return false; } if (!see) return false; Bare(); return true;
        }
        public bool Over() { IntPtr h = own.Me; for (int i = 0; i < 2000 && (h = Alien.GetWindow(h, 3)) != IntPtr.Zero; i++) if (h == stage) return true; return false; } // программа лежит над рамкой, а не под ней
        // Программа сама сдвинулась, раскрылась или не захотела стать такой маленькой.
        public static Func<bool> Held = () => (Native.GetAsyncKeyState(1) & 0x8000) != 0; bool pulling;
        public void Match(IntPtr now)
        {
            Native.RECT r, s; if (!Alien.Shape(stage, out r, out s)) return; var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); bool screen = Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (s.L + s.R) / 2, Y = (s.T + s.B) / 2 }, 2), ref mi) && s.L <= mi.mon.L && s.T <= mi.mon.T && s.R >= mi.mon.R && s.B >= mi.mon.B;
            if (Alien.IsZoomed(stage)) { calm = DateTime.Now.AddMilliseconds(400); Alien.ShowWindowAsync(stage, 9); laid = new Native.RECT(); own.Whole(); return; } // раскрыли на весь экран: раскрывается рамка
            if (screen && !(laid.L <= mi.mon.L && laid.R >= mi.mon.R)) { vast = true; return; } if (vast) { vast = false; laid = new Native.RECT(); Lay(); return; } // видео или игра во весь экран: не мешаем
            if (pulling && !Held()) { pulling = false; tries = 0; laid = new Native.RECT(); Lay(); return; } int w = laid.R - laid.L, h = laid.B - laid.T, dw = s.R - s.L - w, dh = s.B - s.T - h; if (w <= 0 || (DateTime.Now - moved).TotalMilliseconds < 300) return; if (s.L == laid.L && s.T == laid.T && dw == 0 && dh == 0) { tries = grown = 0; return; }
            double dpi = VisualTreeHelper.GetDpi(own).DpiScaleX; if (Held())
            {
                if (now != stage || own.Wide) return; int dx = s.L - laid.L, dy = s.T - laid.T; laid = s; if (dw == 0 && dh == 0) { own.Pull(this, dx / dpi, dy / dpi); return; } // тянут за собственный заголовок программы: рамка едет следом
                // Край программы лежит поверх края рамки, поэтому растягивают обычно её. Рамка растягивается вместе с ней, а на точное место программа встанет, когда кнопку отпустят.
                pulling = true; tries = grown = 0; own.Stretch(this, dw != 0 ? dx / dpi : 0, dh != 0 ? dy / dpi : 0, dw / dpi, dh / dpi); return;
            }
            if ((dw > 2 || dh > 2) && tries == 1 && grown < 3 && !own.Wide) { grown++; own.Grow(this, dw > 2 ? dw / dpi : 0, dh > 2 ? dh / dpi : 0); tries = 0; return; }
            if (tries++ > 3) return; laid = new Native.RECT(); Lay();
        }
        void Gone()
        {
            stage = IntPtr.Zero; own.Mins(); it.Hwnd = 0; it.Style = 0; ProgWindow.Keep(); int n = ++turn; Note("Программа закрылась", true); if (!own.IsVisible || own.Hidden) return; string key = it.Key; var before = new HashSet<IntPtr>(Alien.All());
            // Закрылась заставка или окно входа: следом появляется главное окно той же программы.
            int left1 = 12; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; t.Tick += delegate { if (n != turn || Gone1 || --left1 < 0) { t.Stop(); return; } IntPtr h = Alien.All().FirstOrDefault(q => { if (before.Contains(q) || ProgWindow.Every.Any(x => x.stage == q)) return false; string f, a; Alien.Who(q, out f, out a); return f.Length > 0 && f == key; }); if (h != IntPtr.Zero) { t.Stop(); Take(h, null, false); } }; t.Start();
        }
        public void Lay()
        {
            if (!Ready || own.Moving1 || own.dragged == this || pulling || vast || place.ActualWidth < 20 || place.ActualHeight < 20 || PresentationSource.FromVisual(place) == null || Native.IsIconic(stage) || Alien.IsZoomed(stage)) return; Point a = place.PointToScreen(new Point(0, 0)), b = place.PointToScreen(new Point(place.ActualWidth, place.ActualHeight)); var t = new Native.RECT { L = (int)Math.Round(a.X), T = (int)Math.Round(a.Y), R = (int)Math.Round(b.X), B = (int)Math.Round(b.Y) };
            if (t.L == laid.L && t.T == laid.T && t.R == laid.R && t.B == laid.B) return; Native.RECT r, s; if (!Alien.Shape(stage, out r, out s)) return; laid = t; moved = DateTime.Now; int l = s.L - r.L, up = s.T - r.T, right = r.R - s.R, low = r.B - s.B; if (l < 0 || l > 40 || right < 0 || right > 40 || up < 0 || up > 40 || low < 0 || low > 40) l = up = right = low = 0;
            Alien.Put(stage, IntPtr.Zero, t.L - l, t.T - up, t.R - t.L + l + right, t.B - t.T + up + low, 0x4 | Alien.Quiet);
        }
    }

    class ProgWindow : NeoWindow
    {
        static readonly List<ProgWindow> all = new List<ProgWindow>(); static DispatcherTimer save; static bool coming; public const int Most = 6;
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Widgets.json"); public static IEnumerable<Spot> Every { get { return all.SelectMany(w => w.slots); } }
        // Человек щёлкнул по программе в рамке: он всё ещё в NeoRing, остальные окна не прячутся.
        public static bool Ours(uint pid) { return Every.Any(s => s.Live && s.it.Pid == pid); }

        // Пока программу выбирают, сверху строка с вопросом. Потом остаются тонкая рамка и ручка: потянуть значит сдвинуть, щёлкнуть значит закрепить. Кнопки выезжают над ручкой под мышью.
        readonly Border strip = new Border { Background = new SolidColorBrush(Hue.Argb(0xEE, 0x0A, 0x11, 0x1E)), CornerRadius = new CornerRadius(17), Padding = new Thickness(14, 2, 5, 2), Margin = new Thickness(0, 4, 0, 5), Height = 34 }, edge = new Border { Height = Thin, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Cursor = Cursors.SizeAll, Visibility = Visibility.Collapsed }, knob = new Border { Width = 56, Height = 5, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
        readonly Border ring = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(2) }, shell = new Border { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Padding = new Thickness(5, 0, 5, 5) }, bar = new Border { Background = new SolidColorBrush(Hue.Argb(0xE8, 0x07, 0x0C, 0x16)), CornerRadius = new CornerRadius(15), Padding = new Thickness(8, 2, 4, 2), Height = 30, BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Hue.Argb(0x2C, 0x22, 0xE6, 0xFF)) };
        readonly Popup over = new Popup { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Custom, PopupAnimation = PopupAnimation.None }; readonly DispatcherTimer lookout = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; readonly TextBlock ask = new TextBlock { FontSize = 14, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; const double Small = 160, Low = 110, Thin = 16, Tabs = 28; Point? press; int off; ContextMenu menu;
        readonly TextBlock name = new TextBlock { FontSize = 13, MaxWidth = 170, Margin = new Thickness(2, 0, 6, 0), Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly StackPanel chips = new StackPanel { Orientation = Orientation.Horizontal }, tabs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 0, 0, 0) }; readonly Button pin = Mini("\uE718", ""), plus = Mini("\uE710", "Добавить программу в это окошко"), more = Mini("\uE712", "Другие действия"), shut = Mini("\uE8BB", "Закрыть окошко. Программы останутся открытыми сами по себе");
        readonly DispatcherTimer hold = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
        // cur: с какой программой работали последней, во вкладках видно именно её. Flow: 0 рядом, 1 друг под другом, 2 вкладками.
        readonly List<Spot> slots = new List<Spot>(); readonly Grid field = new Grid { Margin = new Thickness(2) }; public Spot cur, dragged; public int Flow; public bool closed; IntPtr front; bool topped; int beat; string told = ""; Rect seat = Rect.Empty;

        public static Button Mini(string glyph, string tip) { var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Width = 28, Height = 24, Padding = new Thickness(0), Margin = new Thickness(1, 0, 1, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip, Focusable = false }; AutomationProperties.SetName(b, tip); return b; }
        public ProgWindow() : base("Окошко с программой", true)
        {
            Naked(); Width = 560; Height = 460; AllowDrop = true; all.Add(this); slots.Add(cur = new Spot(this));
            var row = new StackPanel { Orientation = Orientation.Horizontal }; foreach (UIElement x in new UIElement[] { chips, name, pin, plus, more, shut }) row.Children.Add(x); bar.Child = row; over.Child = bar; over.PlacementTarget = edge; over.CustomPopupPlacementCallback = (size, target, o) => new[] { new CustomPopupPlacement(new Point((target.Width - size.Width) / 2, 3 - size.Height), PopupPrimaryAxis.Horizontal), new CustomPopupPlacement(new Point((target.Width - size.Width) / 2, target.Height), PopupPrimaryAxis.Horizontal) };
            var shut1 = Mini("\uE8BB", "Закрыть окошко"); shut1.Click += delegate { Close(); }; var top = new DockPanel(); DockPanel.SetDock(shut1, Dock.Right); top.Children.Add(shut1); top.Children.Add(ask); strip.Child = top; strip.Cursor = Cursors.SizeAll; strip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { Carry(e); };
            var line = new Grid(); line.Children.Add(knob); line.Children.Add(tabs); edge.Child = line; edge.MouseEnter += delegate { off = 0; if (press == null) Peep(true); }; edge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { press = e.GetPosition(this); edge.CaptureMouse(); e.Handled = true; };
            edge.MouseMove += delegate(object s, MouseEventArgs e) { if (press == null || e.LeftButton != MouseButtonState.Pressed) return; Vector v = e.GetPosition(this) - press.Value; if (Math.Abs(v.X) + Math.Abs(v.Y) < 4) return; over.IsOpen = false; lookout.Start(); edge.ReleaseMouseCapture(); press = null; Carry(e); };
            edge.MouseLeftButtonUp += delegate { bool click = press != null; edge.ReleaseMouseCapture(); press = null; if (click) Nail(!Pinned); }; edge.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Menu(edge); };
            lookout.Tick += delegate { if (edge.IsMouseOver || bar.IsMouseOver || menu != null && menu.IsOpen) { off = 0; return; } if (++off < 4 && IsVisible) return; Peep(false); }; IsVisibleChanged += delegate { if (!IsVisible) over.IsOpen = false; };
            var g = new Grid(); g.Children.Add(field); ring.IsHitTestVisible = false; g.Children.Add(ring); var p = new DockPanel(); DockPanel.SetDock(strip, Dock.Top); DockPanel.SetDock(edge, Dock.Top); p.Children.Add(strip); p.Children.Add(edge); p.Children.Add(g); shell.Child = p; Body = shell; Slim(new Thickness(0), new Thickness(7, 0, 7, 7));
            shut.Click += delegate { Close(); }; pin.Click += delegate { Nail(!Pinned); }; plus.Click += delegate { Add(); }; more.Click += delegate { Menu(more); };
            DragOver += delegate(object s, DragEventArgs e) { e.Effects = Dropped(e) != null ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; }; Drop += delegate(object s, DragEventArgs e) { string f = Dropped(e); if (f == null) return; e.Handled = true; Spot q = slots.FirstOrDefault(x => !x.Live && x.place.IsMouseOver) ?? slots.FirstOrDefault(x => !x.Live) ?? Add(false); if (q != null) q.Launch(f, ""); };
            LocationChanged += delegate { Lay(); Seated(); }; SizeChanged += delegate { Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { Lay(); Seated(); })); };
            Activated += delegate { Above(); }; hold.Tick += delegate { Tick(); }; Closed += delegate { over.IsOpen = false; lookout.Stop(); hold.Stop(); foreach (Spot s in slots.ToList()) { s.turn++; s.Free(); } closed = true; all.Remove(this); Keep(); }; Build(); cur.Choose();
        }
        // Ручка и плашка с кнопками видны, только пока мышь над ними: плавно появляются и плавно гаснут.
        void Peep(bool on)
        {
            Glide(knob, on ? .75 : 0, null); if (on) { if (!over.IsOpen) { bar.BeginAnimation(OpacityProperty, null); bar.Opacity = 0; over.IsOpen = true; } lookout.Start(); Glide(bar, .85, null); }
            else { lookout.Stop(); Glide(bar, 0, delegate { if (!lookout.IsEnabled) over.IsOpen = false; }); }
        }
        static void Glide(UIElement e, double to, Action done) { var a = new DoubleAnimation(to, new Duration(TimeSpan.FromMilliseconds(to > 0 ? 160 : 320))); if (done != null) a.Completed += delegate { done(); }; e.BeginAnimation(OpacityProperty, a); }
        protected override bool Shrinks { get { return false; } } protected override bool Scalable { get { return false; } } protected override bool PinShown { get { return false; } } protected override bool Movable { get { return false; } } protected override double Best { get { return 560; } }
        protected override void Settled() { Lay(); Seated(); }
        public bool Wide { get { return Spread; } } public bool Silent { get { return Quiet; } } public void Whole() { Spread1(); } public bool Moving1 { get { return Moving; } } public IntPtr Me { get { return new WindowInteropHelper(this).Handle; } } bool Many { get { return slots.Count > 1; } }
        public static ProgWindow Empty1 { get { return all.FirstOrDefault(w => !w.Many && !w.cur.Live && w.cur.drawn); } }
        static string Dropped(DragEventArgs e) { var f = e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null; return f != null && f.Length == 1 && new[] { ".exe", ".lnk" }.Contains(Path.GetExtension(f[0]).ToLowerInvariant()) ? f[0] : null; }

        // Закреплённое окошко видно по яркой рамке.
        public void Face()
        {
            if (closed) return; bool on = Pinned, live = slots.Any(x => x.Live); pin.Content = on ? "\uE840" : "\uE718"; string s = on ? "Открепить: окошко будет прятаться вместе с кольцом" : "Закрепить: окошко останется поверх других программ и вернётся сюда после перезапуска"; pin.ToolTip = s; AutomationProperties.SetName(pin, s); ring.BorderBrush = new SolidColorBrush(Hue.Argb(on ? (byte)0xE0 : (byte)0x55, 0x22, 0xE6, 0xFF)); knob.Background = new SolidColorBrush(Hue.Argb(on ? (byte)0xC0 : (byte)0x88, 0x22, 0xE6, 0xFF));
            strip.Visibility = live ? Visibility.Collapsed : Visibility.Visible; edge.Visibility = live ? Visibility.Visible : Visibility.Collapsed; edge.Height = Many && Flow == 2 ? Tabs : Thin; if (!live) over.IsOpen = false; ask.Text = Many ? "Окошко с программами" : cur.Name; name.Text = cur.Name; name.Visibility = Many ? Visibility.Collapsed : Visibility.Visible; plus.Visibility = slots.Count < Most ? Visibility.Visible : Visibility.Collapsed; Title = live ? string.Join(" + ", slots.Where(x => x.Live).Select(x => x.Name)) : "Окошко с программой";
            string now = string.Join("|", slots.Select(x => x.Name + (x == cur) + (x.Pic == null))) + Flow; foreach (Spot x in slots) { x.cross.Visibility = Many && !x.Live ? Visibility.Visible : Visibility.Collapsed; x.host.Margin = new Thickness(0, Many && x.picking ? 24 : 0, 0, 0); } if (now == told) return; told = now; chips.Children.Clear(); tabs.Children.Clear(); foreach (Spot x in slots) { chips.Children.Add(Chip(x)); if (Many && Flow == 2) tabs.Children.Add(Chip(x)); }
        }
        // Значок программы: нажать значит перейти к ней, правая кнопка открывает действия только с ней.
        Button Chip(Spot s)
        {
            var b = Mini("\uE737", s.Name); if (s.Pic != null) b.Content = new Image { Source = s.Pic, Width = 16, Height = 16 }; if (Many && s == cur) b.Background = new SolidColorBrush(Hue.Argb(0x44, 0x22, 0xE6, 0xFF)); if (!Many) b.IsHitTestVisible = false; b.Click += delegate { Pick(s); if (s.Live) Alien.SetForegroundWindow(s.stage); };
            b.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; ContextMenu m = Blank(b); Item(m, "Заменить другой программой", true, delegate { s.Free(); Pick(s); s.Choose(); }); Item(m, "Убрать из окошка", true, delegate { Drop1(s); }); Item(m, "Закрыть программу", s.Live, delegate { Shut(s); Drop1(s); }); m.IsOpen = true; }; return b;
        }
        static void Shut(Spot s) { IntPtr h = s.stage; if (h == IntPtr.Zero) return; s.Free(); Alien.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
        void Nail(bool on) { Pinned = on; Face(); if (on) { Hold(); Seated(); } Above(); Keep(); }

        // ---- несколько программ ----
        // Во вкладках окна лежат друг на друге, видно верхнее. Пока на вкладке выбирают программу, остальные свёрнуты, иначе они закрыли бы список.
        public bool Seen1(Spot s) { return Flow != 2 || !Many || s == cur || cur.Live; }
        public void Pick(Spot s) { if (!slots.Contains(s)) return; cur = s; if (Flow == 2) { Shade(); Above(); } Face(); Keep(); }
        void Shade() { foreach (Spot s in slots) s.place.Visibility = Flow != 2 || !Many || s == cur ? Visibility.Visible : Visibility.Hidden; }
        void Build()
        {
            field.Children.Clear(); field.ColumnDefinitions.Clear(); field.RowDefinitions.Clear(); bool side = Flow == 0; for (int i = 0; i < slots.Count; i++)
            {
                Spot s = slots[i]; Grid.SetColumn(s.place, 0); Grid.SetRow(s.place, 0); if (Flow != 2 && Many)
                {
                    if (i > 0) { if (side) field.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) }); else field.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Gap) }); var cut = new GridSplitter { Background = new SolidColorBrush(Hue.Argb(0x44, 0x22, 0xE6, 0xFF)), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext, ResizeDirection = side ? GridResizeDirection.Columns : GridResizeDirection.Rows, Focusable = false, Cursor = side ? Cursors.SizeWE : Cursors.SizeNS }; if (side) Grid.SetColumn(cut, i * 2 - 1); else Grid.SetRow(cut, i * 2 - 1); cut.DragCompleted += delegate { Shares(); Keep(); }; field.Children.Add(cut); }
                    if (side) { field.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(s.Share, GridUnitType.Star) }); Grid.SetColumn(s.place, i * 2); } else { field.RowDefinitions.Add(new RowDefinition { Height = new GridLength(s.Share, GridUnitType.Star) }); Grid.SetRow(s.place, i * 2); }
                }
                field.Children.Add(s.place);
            }
            Shade(); Mins();
        }
        const double Gap = 4;
        void Shares() { if (Flow == 2 || !Many) return; double sum = slots.Sum(s => Long(s)); if (sum < 40) return; foreach (Spot s in slots) s.Share = Math.Max(.05, Long(s) * slots.Count / sum); }
        double Long(Spot s) { return Flow == 0 ? s.place.ActualWidth : s.place.ActualHeight; }
        // Меньше этого окошко не сделать: иначе какая-то программа не поместится.
        public void Mins()
        {
            if (closed) return; Face(); Rect work = SystemParameters.WorkArea; double gaps = Gap * (slots.Count - 1), up = (slots.Any(s => s.Live) ? edge.Height : 43) + 9; double w = Flow == 0 ? slots.Sum(s => s.MinW) + gaps : slots.Max(s => s.MinW), h = Flow == 1 ? slots.Sum(s => s.MinH) + gaps : slots.Max(s => s.MinH); if (Flow == 2 && Many) w = Math.Max(w, slots.Count * 30 + 80);
            if (Many && Flow != 2) for (int i = 0; i < slots.Count; i++) if (Flow == 0) { if (field.ColumnDefinitions.Count > i * 2) field.ColumnDefinitions[i * 2].MinWidth = slots[i].MinW; } else if (field.RowDefinitions.Count > i * 2) field.RowDefinitions[i * 2].MinHeight = slots[i].MinH; if (!Spread) { MinWidth = Math.Min(work.Width, Math.Max(Small, w + 14)); MinHeight = Math.Min(work.Height, Math.Max(Low, h + up)); }
        }
        public void Grow(Spot s, double dw, double dh) { Rect work = SystemParameters.WorkArea; if (dw > 0) s.NeedW = s.place.ActualWidth + dw; if (dh > 0) s.NeedH = s.place.ActualHeight + dh; double w = Width + dw, h = Height + dh; Mins(); Width = Math.Min(work.Width, w); Height = Math.Min(work.Height, h); }
        // Программу растянули за её край. x, y: на сколько уехал левый верхний угол, dw, dh: на сколько вырос размер.
        public void Stretch(Spot s, double x, double y, double dw, double dh)
        {
            int i = slots.IndexOf(s); if (dw < 0) s.NeedW = 0; if (dh < 0) s.NeedH = 0; if (Many && Flow != 2)
            {
                double more = Flow == 0 ? dw : dh; var len = slots.Select(q => Math.Max(40, Long(q) + (q == s ? more : 0))).ToList(); double sum = len.Sum(); for (int k = 0; k < slots.Count; k++) { slots[k].Share = Math.Max(.05, len[k] * slots.Count / sum); var g = new GridLength(slots[k].Share, GridUnitType.Star); if (Flow == 0) field.ColumnDefinitions[k * 2].Width = g; else field.RowDefinitions[k * 2].Height = g; }
                if (i > 0) { if (Flow == 0) x = 0; else y = 0; } // край между программами: окошко растёт, а не сдвигается
            }
            double w = Width + dw, h = Height + dh; Mins(); w = Math.Max(MinWidth, w); h = Math.Max(MinHeight, h); dragged = s; try { if (x != 0) Left += x; if (y != 0) Top += y; Width = w; Height = h; } finally { dragged = null; }
        }
        // Программа, размер которой менять нельзя: одна, она задаёт размер окошка, среди других только просит себе места.
        public void Suit(Spot s, double w, double h) { Rect work = SystemParameters.WorkArea; double dw = w - s.place.ActualWidth, dh = h - s.place.ActualHeight; if (Many) { dw = Math.Max(0, dw); dh = Math.Max(0, dh); } s.NeedW = w; s.NeedH = h; double nw = Width + dw, nh = Height + dh; Mins(); Width = Math.Min(work.Width, Math.Max(MinWidth, nw)); Height = Math.Min(work.Height, Math.Max(MinHeight, nh)); }
        public void Taken() { if (!Pinned) Nail(true); else Above(); hold.Start(); }
        Spot Add() { return Add(true); }
        // Новое место: окошко становится больше, чтобы первой программе не стало тесно.
        Spot Add(bool ask1)
        {
            if (slots.Count >= Most) return null; Shares(); Rect work = SystemParameters.WorkArea; double w = Width, h = Height; if (!Many && Flow != 2 && !Spread) Flow = w * 2 > work.Width && h * 2 <= work.Height ? 1 : 0; int n = slots.Count; var s = new Spot(this); slots.Add(s); cur = s; Build(); if (!Spread) { if (Flow == 0) Width = Math.Min(work.Width, Math.Max(MinWidth, w * (n + 1) / n)); if (Flow == 1) Height = Math.Min(work.Height, Math.Max(MinHeight, h * (n + 1) / n)); Inside(); } if (ask1) s.Choose(); Above(); return s;
        }
        void Inside() { Rect v = SystemParameters.WorkArea; if (Left < v.Left - 40 || Left > v.Right) return; if (Left + Width > v.Right) Left = Math.Max(v.Left, v.Right - Width); if (Top + Height > v.Bottom) Top = Math.Max(v.Top, v.Bottom - Height); } // на другом экране место не трогаем
        public void Drop1(Spot s)
        {
            if (!slots.Contains(s)) return; if (!Many) { Close(); return; } Shares(); double cut = Long(s) + Gap, w = Width, h = Height; bool all1 = Spread || Flow == 2; s.turn++; s.Free(); s.Off = true; int i = slots.IndexOf(s); slots.Remove(s); if (cur == s) cur = slots[Math.Min(i, slots.Count - 1)]; Build(); if (!all1) { if (Flow == 0) Width = Math.Max(MinWidth, w - cut); else Height = Math.Max(MinHeight, h - cut); } Above(); Keep();
        }
        void Order(int flow)
        {
            if (Flow == flow) return; Rect work = SystemParameters.WorkArea; double w = field.ActualWidth, h = field.ActualHeight, ew = Width - w, eh = Height - h; int n = slots.Count; if (Flow == 0) w = (w - Gap * (n - 1)) / n; if (Flow == 1) h = (h - Gap * (n - 1)) / n; w = Math.Max(w, 340); h = Math.Max(h, 280); /* после деления на части окошко не должно остаться крошечным */ if (flow == 0) w = w * n + Gap * (n - 1); if (flow == 1) h = h * n + Gap * (n - 1); Flow = flow; foreach (Spot s in slots) s.Share = 1; Build(); if (!Spread) { Width = Math.Min(work.Width, Math.Max(MinWidth, w + ew)); Height = Math.Min(work.Height, Math.Max(MinHeight, h + eh)); Inside(); } Above(); Keep();
        }

        // ---- порядок окон ----
        void Tick()
        {
            if (!slots.Any(s => s.Live)) { hold.Stop(); return; } var good = slots.ToList().Where(s => s.Watch()).ToList(); if (good.Count == 0) return; IntPtr now = Native.GetForegroundWindow(); if (topped != Topmost) Above();
            if (now != front) { front = now; Spot s = good.FirstOrDefault(x => x.stage == now); if (s != null) { if (cur != s) Pick1(s); IntPtr last = now; foreach (Spot x in good) if (x != s) { x.Under(last); last = x.stage; } Native.SetWindowPos(Me, now, 0, 0, 0, 0, 0x13); if (last != now) Native.SetWindowPos(Me, last, 0, 0, 0, 0, 0x13); } else if (now == Me) Above(); }
            if (++beat % 10 == 0 && good.Any(s => !s.Over())) Above(); foreach (Spot s in good) if (s.Live) s.Match(now);
        }
        void Pick1(Spot s) { if (Flow == 2 && !cur.Live) return; cur = s; Shade(); Face(); Keep(); }
        public void Above() { if (closed) return; topped = Topmost; if (Me == IntPtr.Zero || !slots.Any(s => s.Live)) return; foreach (Spot s in slots.OrderBy(s => s == cur)) s.Raise(); if (App.RingOpen) App.RaiseRing(); }
        public void Pull(Spot s, double dx, double dy) { dragged = s; try { Left += dx; Top += dy; } finally { dragged = null; } Hold(); } // тянут за собственный заголовок программы
        void Lay() { foreach (Spot s in slots) s.Lay(); }
        static ContextMenu Blank(UIElement at) { var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; return m; }
        static void Item(ContextMenu m, string s, bool on, Action go) { var i = new MenuItem { Header = s, IsEnabled = on }; i.Click += delegate { go(); }; m.Items.Add(i); }
        void Menu(UIElement at)
        {
            ContextMenu m = menu = Blank(at); bool live = slots.Any(s => s.Live); Item(m, Pinned ? "Открепить" : "Закрепить", live, delegate { Nail(!Pinned); }); if (slots.Count < Most) Item(m, "Добавить программу", live, delegate { Add(); });
            if (Many) { string[] how = { "Рядом", "Друг под другом", "Вкладками" }; for (int i = 0; i < 3; i++) { int k = i; Item(m, (Flow == i ? "✓ " : "") + how[i], true, delegate { Order(k); }); } foreach (Spot s in slots) { Spot q = s; Item(m, "Убрать «" + (q.Name.Length > 30 ? q.Name.Substring(0, 29) + "…" : q.Name) + "»", true, delegate { Drop1(q); }); } } else Item(m, "Другая программа", live, delegate { cur.Free(); cur.Choose(); });
            Item(m, "Ещё одно окошко", true, delegate { App.NewWidget(); }); Item(m, "На весь экран и обратно", live, Spread1); Item(m, Many ? "Закрыть окошко, программы оставить" : "Закрыть окошко, программу оставить", true, Close); Item(m, Many ? "Закрыть и окошко, и программы" : "Закрыть и окошко, и программу", live, delegate { foreach (Spot s in slots.ToList()) Shut(s); Close(); }); m.IsOpen = true;
        }

        // ---- место, размер и программы возвращаются после перезапуска ----
        void Seated() { if (!IsLoaded || Spread || Lent || Squeezed || Hidden || Moving || WindowState != WindowState.Normal || double.IsNaN(Left)) return; seat = new Rect(Left, Top, Width, Height); Keep(); }
        public static void Keep() { if (coming) return; if (save == null) { save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; save.Tick += delegate { save.Stop(); Keep1(); }; } save.Stop(); save.Start(); }
        static void Keep1()
        {
            int g = 0; foreach (ProgWindow w in all) { g++; if (w.seat.IsEmpty && w.IsLoaded && !double.IsNaN(w.Left)) w.seat = new Rect(w.Left, w.Top, w.Width, w.Height); foreach (Spot s in w.slots) { WidgetSave a = s.it; if (!w.seat.IsEmpty) { a.X = w.seat.X; a.Y = w.seat.Y; a.W = w.seat.Width; a.H = w.seat.Height; } a.Pin = w.Pinned; a.G = w.Many ? g : 0; a.Share = s.Share; a.Flow = w.Flow; a.On = s == w.cur; } }
            try { var l = all.Where(w => !w.seat.IsEmpty).SelectMany(w => w.slots).Where(s => s.it.Target.Length > 0).Select(s => s.it).ToList(); if (l.Count > 0 || File.Exists(FilePath)) SongStore.Write(FilePath, new JavaScriptSerializer().Serialize(l)); } catch (Exception ex) { App.Notify("Окошко с программой не запомнилось", ex.Message); }
        }
        public static void Back()
        {
            if (!File.Exists(FilePath)) return; var l = new JavaScriptSerializer().Deserialize<List<WidgetSave>>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new List<WidgetSave>(); coming = true; try
            {
                foreach (WidgetSave a in l) if (!a.Pin) Alien.Back(a); int one = -1; foreach (var set in l.Where(a => a.Pin && !string.IsNullOrEmpty(a.Target)).GroupBy(a => a.G > 0 ? a.G : one--).ToList())
                {
                    WidgetSave a = set.First(); var w = new ProgWindow { Quiet = true, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual }; w.cur.turn++; w.cur.picking = false; w.Flow = Math.Max(0, Math.Min(2, a.Flow)); foreach (WidgetSave b in set.Take(Most)) { b.Key = b.Key ?? ""; Spot s = b == a ? w.cur : new Spot(w); if (b != a) w.slots.Add(s); s.it = b; s.Name = b.Title ?? ""; s.Share = b.Share > .04 && b.Share < 20 ? b.Share : 1; } w.cur = w.slots.FirstOrDefault(s => s.it.On) ?? w.cur; w.Build();
                    w.Width = Math.Max(w.MinWidth, Math.Min(6000, a.W)); w.Height = Math.Max(w.MinHeight, Math.Min(4000, a.H)); var v = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight); w.Left = Math.Max(v.Left - 20, Math.Min(v.Right - w.Width + 20, a.X)); w.Top = Math.Max(v.Top - 20, Math.Min(v.Bottom - w.Height + 20, a.Y));
                    w.Show(); w.Nail(true); w.seat = new Rect(w.Left, w.Top, w.Width, w.Height); foreach (Spot s in w.slots.ToList()) { IntPtr h = new IntPtr(s.it.Hwnd); if (s.it.Hwnd != 0 && Native.IsWindow(h) && Alien.Pid(h) == s.it.Pid) s.Take(h, s.it, false); else { s.it.Hwnd = 0; s.it.Style = 0; s.Launch(s.it.Target, s.it.Key, true); } }
                }
            }
            finally { coming = false; } Keep();
        }
    }
}
