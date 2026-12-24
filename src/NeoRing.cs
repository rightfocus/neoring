// NeoRing: радиальное меню вокруг курсора по удержанию колёсика мыши.
// Код рассчитан на компилятор C# 5, встроенный в Windows (см. build.ps1).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("NeoRing")]
[assembly: AssemblyProduct("NeoRing")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace NeoRing
{
    static class Native
    {
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MSLL { public POINT pt; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO { public int size; public RECT mon, work; public uint flags; }

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
        [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, int d, UIntPtr extra);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int s);

        public static void Keys(params byte[] vks)
        {
            foreach (byte k in vks) keybd_event(k, 0, 0, UIntPtr.Zero);
            for (int i = vks.Length - 1; i >= 0; i--) keybd_event(vks[i], 0, 2, UIntPtr.Zero);
        }
    }

    class Item
    {
        public string Glyph, Name, Type, Target;
        public Item(string g, string n, string t, string x) { Glyph = g; Name = n; Type = t; Target = x; }
    }

    static class Config
    {
        public const int HoldMs = 200, Count = 9;
        public static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Exe), "NeoRing.ini");
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static List<Item> Items = Defaults();
        public static volatile bool Instant;

        // код действия, название, подсказка в меню
        public static readonly string[][] Types = {
            new[]{"run","Открыть программу, папку или сайт","Открыть"},
            new[]{"browser","Браузер и рабочие области","Браузер и рабочие области"},
            new[]{"music","Музыка: пауза / играть","Пауза / играть"},
            new[]{"next","Музыка: следующий трек","Следующий трек"},
            new[]{"volume","Громкость (колёсико) / без звука","Крутите колёсико, щелчок — без звука"},
            new[]{"shot","Скриншот области","Выделить область экрана"},
            new[]{"clip","Журнал буфера обмена (Win+V)","Журнал буфера обмена"},
            new[]{"desktop","Свернуть всё","Показать рабочий стол"},
            new[]{"lock","Заблокировать компьютер","Заблокировать компьютер"},
            new[]{"notes","Заметки","Мои заметки"},
            new[]{"life","Улучшить жизнь: заметки и ИИ","Заметки и подсказки ИИ"},
            new[]{"none","Скрыть сектор",""}
        };

        public static List<Item> Defaults()
        {
            return new List<Item> {
                new Item("\uE774","Браузер","browser",""),
                new Item("\uE8B7","Папки","run","explorer.exe"),
                new Item("\uEC4F","Музыка","music",""),
                new Item("\uE722","Скриншот","shot",""),
                new Item("\uE77F","Буфер","clip",""),
                new Item("\uE767","Громкость","volume",""),
                new Item("\uE70B","Заметки","notes",""),
                new Item("\uE72E","Блокировка","lock",""),
                new Item("\uEB51","Улучшить жизнь","life","")
            };
        }
        public static string Hint(Item i)
        {
            if (i.Type == "run") return i.Target;
            foreach (var t in Types) if (t[0] == i.Type) return t[2];
            return "";
        }
        public static List<Item> Visible(List<Item> l) { return l.Where(i => i.Type != "none").ToList(); }

        // Возвращает false, если файла настроек ещё нет (первый запуск).
        public static bool Load()
        {
            if (!File.Exists(FilePath)) return false;
            var list = Defaults();
            foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                int e = line.IndexOf('=');
                if (e < 1) continue;
                string k = line.Substring(0, e).Trim(), v = line.Substring(e + 1);
                int n;
                if (k == "instant") Instant = v.Trim() == "1";
                else if (int.TryParse(k, out n) && n >= 1 && n <= Count)
                {
                    string[] p = v.Split(new[] { '|' }, 4);
                    int code;
                    if (p.Length == 4 && int.TryParse(p[0], NumberStyles.HexNumber, null, out code) && code > 0 && code < 0xD800 | code >= 0xE000 && code <= 0xFFFF
                        && Types.Any(t => t[0] == p[2]))
                        list[n - 1] = new Item(((char)code).ToString(), p[1], p[2], p[3]);
                }
            }
            // Настройки прежней версии: сектор «Заметки» открывал Блокнот, теперь у программы свои заметки.
            if (!File.ReadAllText(FilePath).Contains("\n9="))
                foreach (Item i in list) if (i.Type == "run" && i.Target == "notepad.exe") { i.Type = "notes"; i.Target = ""; }
            if (Visible(list).Count >= 3) Items = list;
            return true;
        }
        public static void Save()
        {
            var sb = new StringBuilder("instant=" + (Instant ? "1" : "0") + "\r\n");
            for (int i = 0; i < Items.Count; i++)
                sb.AppendFormat("{0}={1:X4}|{2}|{3}|{4}\r\n", i + 1, (int)Items[i].Glyph[0], Items[i].Name.Replace('|', '/'), Items[i].Type, Items[i].Target);
            File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
        }
        public static bool AutoStart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("NeoRing") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("NeoRing", "\"" + Exe + "\"");
                    else k.DeleteValue("NeoRing", false);
                }
            }
        }
    }

    static class Actions
    {
        public static void Run(Item i)
        {
            try
            {
                switch (i.Type)
                {
                    case "music": Native.Keys(0xB3); break;
                    case "next": Native.Keys(0xB0); break;
                    case "volume": Native.Keys(0xAD); break;
                    case "clip": Native.Keys(0x5B, 0x56); break;
                    case "desktop": Native.Keys(0x5B, 0x44); break;
                    case "lock": Native.LockWorkStation(); break;
                    case "shot": Start("ms-screenclip:", ""); break;
                    case "browser": App.ShowBrowser(); break;
                    case "life": App.ShowLife(true); break;
                    case "notes": App.ShowLife(false); break;
                    case "run": Open(i.Target); break;
                }
            }
            catch (Exception ex) { App.Notify("Не получилось: " + i.Name, ex.Message); }
        }
        static void Start(string file, string args)
        {
            // Без этого Windows откроет новое окно позади текущего.
            Native.Keys(0xE8);
            Native.AllowSetForegroundWindow(-1);
            var si = new ProcessStartInfo(file, args) { UseShellExecute = true };
            try { if (Path.IsPathRooted(file) && File.Exists(file)) si.WorkingDirectory = Path.GetDirectoryName(file); }
            catch (ArgumentException) { }
            using (Process.Start(si)) { }
        }
        // urls == null: просто открыть браузер. Иначе открыть все адреса вместе, по возможности в новом окне.
        public static void OpenBrowser(List<string> urls)
        {
            string exe = null;
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice"))
            {
                string id = k == null ? null : k.GetValue("ProgId") as string;
                if (id != null)
                    using (var c = Registry.ClassesRoot.OpenSubKey(id + @"\shell\open\command"))
                    {
                        string cmd = c == null ? null : c.GetValue(null) as string;
                        if (cmd != null && cmd.StartsWith("\"") && cmd.IndexOf('"', 1) > 1) exe = cmd.Substring(1, cmd.IndexOf('"', 1) - 1);
                    }
            }
            if (exe != null && !File.Exists(exe)) exe = null;
            if (urls == null) { if (exe != null) Start(exe, ""); else Start("https://www.google.com", ""); return; }
            string b = exe == null ? "" : Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            if (new[] { "chrome", "msedge", "brave", "vivaldi", "opera", "browser", "chromium" }.Contains(b))
                Start(exe, "--new-window " + string.Join(" ", urls.Select(x => "\"" + x + "\"")));
            else foreach (string x in urls) Start(x, "");
        }
        public static void Open(string target)
        {
            string t = Environment.ExpandEnvironmentVariables(target.Trim());
            if (t.Length == 0) throw new Exception("В настройках не указано, что открывать.");
            if (t[0] == '"')
            {
                int e = t.IndexOf('"', 1);
                if (e > 0) { Start(t.Substring(1, e - 1), t.Substring(e + 1).Trim()); return; }
            }
            int s = t.IndexOf(' ');
            if (s < 0 || File.Exists(t) || Directory.Exists(t) || t.Contains("://")) Start(t, "");
            else Start(t.Substring(0, s), t.Substring(s + 1));
        }
    }

    // Рисует кольцо. Используется и в меню, и как предпросмотр в настройках.
    class Ring : FrameworkElement
    {
        public const double K = 1.25, Inner = 47 * K, Outer = 200 * K, Body = 130 * K;
        static readonly Color Cy = Color.FromRgb(0x22, 0xE6, 0xFF), Mg = Color.FromRgb(0xFF, 0x3D, 0xA8);
        static readonly Typeface Icons = new Typeface(new FontFamily("Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static readonly Typeface Txt = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Stopwatch Clock = Stopwatch.StartNew();

        public List<Item> Items = new List<Item>();
        public int Sel = -1;
        public int Panel; // 1 снизу, -1 сверху, 0 нет
        public bool Still = !SystemParameters.ClientAreaAnimation;
        // Номер сектора под точкой или -1.
        public int Hit(Point m)
        {
            double x = m.X - ActualWidth / 2, y = m.Y - ActualHeight / 2, r = Math.Sqrt(x * x + y * y); int n = Items.Count;
            return n == 0 || r < Inner || r > Body + 12 ? -1 : (((int)Math.Round((Math.Atan2(y, x) / (Math.PI * 2) + .25) * n)) % n + n) % n;
        }
        double[] heat = new double[Config.Count];
        double t0, closeT = -1;
        Action closed;
        bool running;

        public void Open() { t0 = Clock.Elapsed.TotalSeconds; closeT = -1; closed = null; Array.Clear(heat, 0, heat.Length); Animate(true); }
        public void Close(Action done) { closeT = Clock.Elapsed.TotalSeconds; closed = done; }
        public void Animate(bool on)
        {
            if (on == running) return;
            running = on;
            if (on) CompositionTarget.Rendering += Tick; else CompositionTarget.Rendering -= Tick;
        }
        void Tick(object s, EventArgs e)
        {
            InvalidateVisual();
            if (closeT >= 0 && Clock.Elapsed.TotalSeconds - closeT > .2)
            {
                Animate(false);
                Action a = closed; closed = null;
                if (a != null) a();
            }
        }

        static Brush B(Color c, double a) { var b = new SolidColorBrush(Color.FromArgb((byte)(Math.Max(0, Math.Min(1, a)) * 255), c.R, c.G, c.B)); b.Freeze(); return b; }
        static Pen P(Color c, double a, double w) { var p = new Pen(B(c, a), w); p.Freeze(); return p; }
        static Point At(double r, double a) { return new Point(Math.Cos(a) * r, Math.Sin(a) * r); }
        // Неоновое свечение: несколько широких прозрачных обводок под чёткой линией.
        static void Glow(DrawingContext d, Geometry g, Color c, double w, double power)
        {
            d.DrawGeometry(null, P(c, .07 * power, w + 13), g);
            d.DrawGeometry(null, P(c, .13 * power, w + 7), g);
            d.DrawGeometry(null, P(c, .26 * power, w + 3), g);
            d.DrawGeometry(null, P(c, 1, w), g);
        }
        static Geometry Arc(double r, double a, double b)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(At(r, a), false, false); c.ArcTo(At(r, b), new Size(r, r), 0, b - a > Math.PI, SweepDirection.Clockwise, true, false); }
            g.Freeze(); return g;
        }
        static Geometry Sector(double r1, double r2, double a, double b, double gap)
        {
            var g = new StreamGeometry();
            double g1 = gap / r1, g2 = gap / r2; bool big = b - a > Math.PI;
            using (var c = g.Open())
            {
                c.BeginFigure(At(r2, a + g2), true, true);
                c.ArcTo(At(r2, b - g2), new Size(r2, r2), 0, big, SweepDirection.Clockwise, true, false);
                c.LineTo(At(r1, b - g1), true, false);
                c.ArcTo(At(r1, a + g1), new Size(r1, r1), 0, big, SweepDirection.Counterclockwise, true, false);
            }
            g.Freeze(); return g;
        }
        FormattedText F(string s, Typeface f, double size, Brush b, double max)
        {
            var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, f, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (max > 0) { t.MaxTextWidth = max; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; }
            return t;
        }

        protected override void OnRender(DrawingContext d)
        {
            int n = Items.Count;
            if (n < 1) return;
            double now = Clock.Elapsed.TotalSeconds, t = Still ? 2 : now;
            double q = Still ? 1 : Math.Min(1, (now - t0) / .42);
            double p = Still ? 1 : Math.Max(0, 1 + 2.4 * Math.Pow(q - 1, 3) + 1.4 * Math.Pow(q - 1, 2));
            double alpha = q;
            if (closeT >= 0)
            {
                double z = Math.Min(1, (now - closeT) / .16);
                alpha *= 1 - z; p *= 1 + z * .12;
            }
            if (alpha <= 0) return;
            d.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
            d.PushOpacity(alpha);
            if (Panel != 0) DrawPanel(d, q);

            d.PushTransform(new ScaleTransform(K * p, K * p));
            d.PushTransform(new RotateTransform((1 - p) * -40));
            double step = Math.PI * 2 / n;
            for (int pass = 0; pass < 2; pass++) // выбранный сектор рисуем поверх соседей
                for (int i = 0; i < n; i++)
                {
                    if ((i == Sel) != (pass == 1)) continue;
                    heat[i] += ((i == Sel ? 1 : 0) - heat[i]) * (Still ? 1 : .24);
                    double h = heat[i], a = i * step - Math.PI / 2;
                    Color c = h > .5 ? Mg : Cy;
                    Geometry g = Sector(55, 110 + h * 9, a - step / 2, a + step / 2, 2.2);
                    d.DrawGeometry(B(Color.FromRgb(9, 13, 24), .86), null, g);
                    d.DrawGeometry(B(c, .07 + h * .25), null, g);
                    Glow(d, g, c, 1.2 + h * .8, .6 + h);
                    Point o = At(82 + h * 4, a);
                    var ic = F(Items[i].Glyph, Icons, 22 + h * 5, h > .5 ? Brushes.White : B(Cy, 1), 0);
                    d.PushTransform(new TranslateTransform(o.X, o.Y));
                    d.PushTransform(new RotateTransform((1 - p) * 40));
                    d.DrawText(ic, new Point(-ic.Width / 2, -ic.Height / 2));
                    d.Pop(); d.Pop();
                }
            d.DrawEllipse(B(Color.FromRgb(9, 13, 24), .45), null, new Point(), 48, 48);
            for (int j = 0; j < 3; j++) { double b = t * .8 + j * Math.PI * 2 / 3; Glow(d, Arc(126, b, b + .9), j == 1 ? Mg : Cy, 2, 1); }
            for (int j = 0; j < 72; j++) { double b = j * Math.PI / 36 - t * .1; d.DrawLine(P(Cy, j % 6 == 0 ? .7 : .25, 1), At(120, b), At(j % 6 == 0 ? 115.5 : 118, b)); }
            Glow(d, Arc(47, -t * 1.6, -t * 1.6 + 4), Mg, 1.8, 1);
            if (Sel >= 0 && Sel < n) { double a = Sel * step - Math.PI / 2; Glow(d, Arc(40, a - step / 2.4, a + step / 2.4), Cy, 3, 1); }
            d.Pop(); d.Pop(); d.Pop(); d.Pop();
        }

        // Нео-окно с названием пункта, подсказкой и часами.
        void DrawPanel(DrawingContext d, double q)
        {
            double w = 330 * Math.Min(1, q * 1.4), h = 64, x = -w / 2, y = Panel > 0 ? Body + 22 : -Body - 22 - h, cut = 14;
            if (w < 60) return;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x + cut, y), true, true);
                c.PolyLineTo(new[] { new Point(x + w, y), new Point(x + w, y + h - cut), new Point(x + w - cut, y + h), new Point(x, y + h), new Point(x, y + cut) }, true, false);
            }
            g.Freeze();
            d.DrawGeometry(B(Color.FromRgb(9, 13, 24), .92), null, g);
            Glow(d, g, Cy, 1.2, .8);
            if (q < .75) return;
            bool on = Sel >= 0 && Sel < Items.Count;
            string clock = DateTime.Now.ToString("HH:mm");
            var ct = F(clock, Txt, 22, B(Cy, 1), 0);
            d.DrawText(ct, new Point(x + w - 18 - ct.Width, y + h / 2 - ct.Height / 2));
            d.DrawLine(P(Cy, .35, 1), new Point(x + w - 32 - ct.Width, y + 14), new Point(x + w - 32 - ct.Width, y + h - 14));
            d.DrawRectangle(B(Mg, 1), null, new Rect(x + 16, y + 16, 3, h - 32));
            double room = w - ct.Width - 74;
            d.DrawText(F(on && Items[Sel].Name.Length > 0 ? Items[Sel].Name : "NeoRing", Txt, 18, Brushes.White, room), new Point(x + 28, y + 11));
            d.DrawText(F(on ? Config.Hint(Items[Sel]) : "Наведите на сектор", Txt, 12, B(Color.FromRgb(0xA9, 0xC4, 0xD6), 1), room), new Point(x + 28, y + 36));
        }
    }

    class Overlay : Window
    {
        const int W = 560, H = 580;
        readonly Ring ring = new Ring();
        readonly DispatcherTimer track = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        IntPtr hwnd; Native.POINT center; double scale = 1;
        public volatile bool IsOpen;

        public Overlay()
        {
            Title = "NeoRing"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false; Focusable = false;
            WindowStartupLocation = WindowStartupLocation.Manual; Width = W; Height = H; Content = ring;
            hwnd = new WindowInteropHelper(this).EnsureHandle();
            // не перехватывать клики, не брать фокус, не показывать в Alt+Tab
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x20 | 0x80 | 0x08000000);
            HwndSource.FromHwnd(hwnd).AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
            {
                if (m == 0x0312) { Dismiss(null); handled = true; }
                return IntPtr.Zero;
            });
            track.Tick += delegate { UpdateSel(); };
        }
        void Place() { Native.SetWindowPos(hwnd, new IntPtr(-1), center.X - (int)(W * scale / 2), center.Y - (int)(H * scale / 2), (int)(W * scale), (int)(H * scale), 0x10); }

        public void OpenAt(Native.POINT p)
        {
            if (IsOpen) return;
            IntPtr mon = Native.MonitorFromPoint(p, 2);
            var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi);
            Native.GetMonitorInfo(mon, ref mi);
            uint dx, dy;
            scale = Native.GetDpiForMonitor(mon, 0, out dx, out dy) == 0 ? dx / 96.0 : 1;
            // У края экрана сдвигаем меню внутрь и ставим курсор в его центр.
            int m = (int)((Ring.Body + 8) * scale);
            center.X = Math.Max(mi.mon.L + m, Math.Min(mi.mon.R - m, p.X));
            center.Y = Math.Max(mi.mon.T + m, Math.Min(mi.mon.B - m, p.Y));
            if (center.X != p.X || center.Y != p.Y) Native.SetCursorPos(center.X, center.Y);
            ring.Panel = center.Y + (Ring.Body + 95) * scale < mi.work.B ? 1 : -1;
            ring.Items = Config.Visible(Config.Items);
            ring.Sel = -1;
            ring.Open();
            IsOpen = true;
            Place(); Show(); Place();
            Native.RegisterHotKey(hwnd, 1, 0x4000, 0x1B);
            track.Start();
        }
        double UpdateSel()
        {
            Native.POINT p; Native.GetCursorPos(out p);
            double x = (p.X - center.X) / scale, y = (p.Y - center.Y) / scale, r = Math.Sqrt(x * x + y * y);
            int n = ring.Items.Count;
            ring.Sel = r < Ring.Inner || r > Ring.Outer ? -1 : (((int)Math.Round((Math.Atan2(y, x) / (Math.PI * 2) + .25) * n)) % n + n) % n;
            return r;
        }
        // keepInCenter: колёсико отпустили, не сдвинув мышь, значит меню остаётся открытым.
        public void Commit(bool keepInCenter)
        {
            if (!IsOpen) return;
            double r = UpdateSel();
            if (ring.Sel >= 0) Dismiss(ring.Items[ring.Sel]);
            else if (!keepInCenter || r > Ring.Outer) Dismiss(null);
        }
        public void Dismiss(Item run)
        {
            if (!IsOpen) return;
            IsOpen = false;
            track.Stop();
            Native.UnregisterHotKey(hwnd, 1);
            // Действие запускаем после исчезновения меню, чтобы оно не попало на скриншот.
            ring.Close(delegate { Hide(); if (run != null) Actions.Run(run); });
        }
        public void Wheel(int delta) { if (IsOpen) Native.Keys((byte)(delta > 0 ? 0xAF : 0xAE)); }
    }

    // Перехват мыши в отдельном потоке, чтобы анимация не тормозила курсор.
    class MouseHook
    {
        static readonly UIntPtr Mark = new UIntPtr(0x4E454F52);
        readonly Overlay ui;
        readonly Native.HookProc proc;
        readonly BlockingCollection<uint> inject = new BlockingCollection<uint>();
        WF.Timer hold; IntPtr hook;
        enum Mid { Idle, Pending, Opening, Passing, Again }
        Mid mid; Native.POINT start; bool eatLeft, eatRight;
        public volatile bool Enabled = true;

        public MouseHook(Overlay o)
        {
            ui = o; proc = Proc;
            new Thread(delegate() { foreach (uint f in inject.GetConsumingEnumerable()) Native.mouse_event(f, 0, 0, 0, Mark); }) { IsBackground = true }.Start();
            var th = new Thread(delegate()
            {
                hold = new WF.Timer { Interval = Config.HoldMs };
                hold.Tick += delegate { hold.Stop(); if (mid == Mid.Pending) OpenMenu(); };
                hook = Native.SetWindowsHookEx(14, proc, Native.GetModuleHandle(null), 0);
                if (hook == IntPtr.Zero) App.Notify("NeoRing", "Не удалось подключиться к мыши.");
                WF.Application.Run();
            }) { IsBackground = true, Priority = ThreadPriority.Highest };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
        }
        public void Stop() { if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook); }
        void Post(Action a) { ui.Dispatcher.BeginInvoke(DispatcherPriority.Send, a); }
        void OpenMenu() { mid = Mid.Opening; Native.POINT p = start; Post(delegate { ui.OpenAt(p); }); }
        static bool Gaming() { int s; return Native.SHQueryUserNotificationState(out s) == 0 && s == 3; }

        IntPtr Proc(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                var e = (Native.MSLL)Marshal.PtrToStructure(l, typeof(Native.MSLL));
                if ((ulong)e.extra.ToInt64() != Mark.ToUInt64() && Handle((int)w, e)) return new IntPtr(1);
            }
            return Native.CallNextHookEx(hook, code, w, l);
        }
        bool Handle(int msg, Native.MSLL e)
        {
            bool open = ui.IsOpen;
            switch (msg)
            {
                case 0x0200: // движение: раннее перетаскивание колёсиком отдаём программе
                    if (mid == Mid.Pending && Math.Abs(e.pt.X - start.X) + Math.Abs(e.pt.Y - start.Y) > 24)
                    { hold.Stop(); mid = Mid.Passing; inject.Add(0x20); }
                    return false;
                case 0x0207:
                    if (open) { mid = Mid.Again; return true; }
                    if (!Enabled || Gaming()) return false;
                    start = e.pt;
                    if (Config.Instant) OpenMenu(); else { mid = Mid.Pending; hold.Start(); }
                    return true;
                case 0x0208:
                    Mid was = mid; mid = Mid.Idle;
                    if (was == Mid.Idle) return false;
                    if (was == Mid.Pending) { hold.Stop(); inject.Add(0x20); inject.Add(0x40); }
                    else if (was == Mid.Passing) inject.Add(0x40);
                    else { bool keep = was == Mid.Opening; Post(delegate { ui.Commit(keep); }); }
                    return true;
                case 0x0201: if (open) { eatLeft = true; return true; } return false;
                case 0x0202: if (eatLeft) { eatLeft = false; Post(delegate { ui.Commit(false); }); return true; } return false;
                case 0x0204: if (open) { eatRight = true; return true; } return false;
                case 0x0205: if (eatRight) { eatRight = false; Post(delegate { ui.Dismiss(null); }); return true; } return false;
                case 0x020A: if (open) { int dl = (short)(e.data >> 16); Post(delegate { ui.Wheel(dl); }); return true; } return false;
            }
            return false;
        }
    }

    class Settings : NeoWindow
    {
        public const string Theme = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='TextBlock'><Setter Property='Foreground' Value='#D8F6FF'/></Style>
<Style TargetType='TextBox'><Setter Property='Background' Value='#DB0D1626'/><Setter Property='Foreground' Value='White'/><Setter Property='CaretBrush' Value='#22E6FF'/><Setter Property='BorderBrush' Value='#2B5C74'/><Setter Property='Padding' Value='6,0'/><Setter Property='Height' Value='32'/><Setter Property='VerticalContentAlignment' Value='Center'/>
<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1'><ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#22E6FF'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.55'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Button'><Setter Property='Background' Value='#DB0D1626'/><Setter Property='Foreground' Value='#22E6FF'/><Setter Property='BorderBrush' Value='#22E6FF'/><Setter Property='Height' Value='32'/><Setter Property='Padding' Value='16,0'/><Setter Property='Cursor' Value='Hand'/>
<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#FF3DA8'/><Setter Property='Foreground' Value='White'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#FF3DA8'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.55'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='CheckBox'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='Margin' Value='0,5'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' Background='#DB090D18'><Border x:Name='b' Margin='6,5,0,5' Width='18' Height='18' BorderBrush='#22E6FF' BorderThickness='1' Background='#DB0D1626'><Rectangle x:Name='m' Fill='#FF3DA8' Margin='3' Visibility='Hidden'/></Border><ContentPresenter Margin='10,0,10,0' VerticalAlignment='Center'/></StackPanel>
<ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='m' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#FF3DA8'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='b' Background='Transparent' Padding='8,6'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='#5C1E46'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBox'><Setter Property='Foreground' Value='White'/><Setter Property='Height' Value='32'/><Setter Property='MaxDropDownHeight' Value='340'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
<ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border x:Name='b' Background='#DB0D1626' BorderBrush='#2B5C74' BorderThickness='1'><Path Data='M0,0 L4,4 L8,0' Stroke='#22E6FF' StrokeThickness='1.5' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,8,0'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#22E6FF'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton>
<ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' Margin='8,0,22,0' VerticalAlignment='Center'/>
<Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False'><Border Background='#F50D1424' BorderBrush='#22E6FF' BorderThickness='1' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}'><ScrollViewer><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Border></Popup></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ListBoxItem'><Setter Property='Margin' Value='0,0,0,4'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='b' Background='#DB0D1626' BorderBrush='#1C3547' BorderThickness='1' Padding='10,9'><ContentPresenter/></Border>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#22E6FF'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#FF3DA8'/><Setter TargetName='b' Property='Background' Value='#E63A1632'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ToolTip'><Setter Property='Background' Value='#0D1424'/><Setter Property='BorderBrush' Value='#22E6FF'/></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#2B5C74' Margin='2,0,0,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
        public const string Glyphs = "\uE774\uE8B7\uEC4F\uE893\uE722\uE77F\uE767\uE70B\uE72E\uE7FC\uE715\uE8BD\uE8EF\uE943\uE713\uE80F\uE734\uE714\uE896\uE7F4\uE7E8\uE8EA\uE719\uE91B\uE721\uE716\uE70F\uE787\uEB51";
        class Row { public ComboBox Glyph, Type; public TextBox Name, Target; public Button Browse; }
        readonly List<Row> rows = new List<Row>();
        readonly Ring preview = new Ring { Width = 350, Height = 350 };
        readonly CheckBox instant = new CheckBox { Content = "Открывать сразу по щелчку, без удержания (обычный щелчок колёсиком перестанет работать)" };
        readonly CheckBox auto = new CheckBox { Content = "Запускать вместе с Windows" };
        readonly TextBlock msg = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        bool filling;

        public Settings() : base("Настройки NeoRing", false)
        {
            SizeToContent = SizeToContent.WidthAndHeight;
            var grid = new Grid();
            foreach (double w in new double[] { 62, 160, 290, 240, 40 }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            string[] heads = { "Значок", "Название", "Что делает", "Программа, папка или сайт" };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            for (int c = 0; c < heads.Length; c++) Put(grid, new TextBlock { Text = heads[c], FontSize = 12, Background = Dark, Padding = new Thickness(6, 3, 6, 3), VerticalAlignment = VerticalAlignment.Top }, 0, c);
            for (int i = 0; i < Config.Count; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
                var r = new Row { Glyph = new ComboBox { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16 }, Type = new ComboBox(), Name = new TextBox { MaxLength = 30 }, Target = new TextBox(), Browse = new Button { Content = "…", Padding = new Thickness(0), ToolTip = "Выбрать программу" } };
                foreach (char g in Glyphs) r.Glyph.Items.Add(g.ToString());
                foreach (var t in Config.Types) r.Type.Items.Add(t[1]);
                Put(grid, r.Glyph, i + 1, 0); Put(grid, r.Name, i + 1, 1); Put(grid, r.Type, i + 1, 2); Put(grid, r.Target, i + 1, 3); Put(grid, r.Browse, i + 1, 4);
                Row row = r;
                r.Glyph.SelectionChanged += delegate { Refresh(row); };
                r.Type.SelectionChanged += delegate { Refresh(row); };
                foreach (UIElement el in new UIElement[] { r.Glyph, r.Name, r.Type, r.Target, r.Browse })
                { el.MouseEnter += delegate { Highlight(row); }; el.GotKeyboardFocus += delegate { Highlight(row); }; }
                r.Browse.Click += delegate
                {
                    var d = new OpenFileDialog { Title = "Что открывать?", Filter = "Программы и ярлыки|*.exe;*.lnk;*.url;*.bat|Все файлы|*.*", DereferenceLinks = false };
                    if (d.ShowDialog(this) != true) return;
                    row.Target.Text = "\"" + d.FileName + "\"";
                    if (row.Name.Text.Length == 0) row.Name.Text = Path.GetFileNameWithoutExtension(d.FileName);
                };
                rows.Add(r);
            }
            var save = new Button { Content = "Сохранить", Background = new SolidColorBrush(Color.FromRgb(0x5C, 0x1E, 0x46)), Foreground = Brushes.White, Margin = new Thickness(10, 0, 0, 0), IsDefault = true };
            var reset = new Button { Content = "Вернуть исходные" };
            save.Click += delegate { Save(); };
            reset.Click += delegate { Fill(Config.Defaults()); Say("Исходные пункты подставлены. Нажмите «Сохранить».", false); };
            var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            DockPanel.SetDock(save, Dock.Right); DockPanel.SetDock(reset, Dock.Right);
            foot.Children.Add(save); foot.Children.Add(reset); foot.Children.Add(Plate(msg)); msg.HorizontalAlignment = HorizontalAlignment.Left;

            var right = new StackPanel { Width = 792 };
            right.Children.Add(grid); right.Children.Add(new Border { Height = 10 });
            right.Children.Add(instant); right.Children.Add(auto); right.Children.Add(foot);
            var left = new StackPanel { Width = 350, Margin = new Thickness(0, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(preview);
            left.Children.Add(Plate(new TextBlock { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 12, 20, 0), LineHeight = 21, Text = "Зажмите колёсико мыши, ведите к сектору и отпустите. Или отпустите на месте и щёлкните по нужному сектору." }));
            var root = new StackPanel { Orientation = Orientation.Horizontal };
            root.Children.Add(left); root.Children.Add(right);
            Body = root;

            instant.IsChecked = Config.Instant; auto.IsChecked = Config.AutoStart;
            Fill(Config.Items);
            preview.Open();
            Closed += delegate { preview.Animate(false); };
        }
        static void Put(Grid g, FrameworkElement e, int r, int c) { Grid.SetRow(e, r); Grid.SetColumn(e, c); e.Margin = new Thickness(0, 0, 8, 0); g.Children.Add(e); }
        void Say(string s, bool bad) { msg.Text = s; msg.Foreground = new SolidColorBrush(bad ? Color.FromRgb(0xFF, 0x7A, 0xC2) : Color.FromRgb(0x22, 0xE6, 0xFF)); }
        void Fill(List<Item> items)
        {
            filling = true;
            for (int i = 0; i < rows.Count; i++)
            {
                Item it = items[i]; Row r = rows[i];
                if (!r.Glyph.Items.Contains(it.Glyph)) r.Glyph.Items.Add(it.Glyph);
                r.Glyph.SelectedItem = it.Glyph; r.Name.Text = it.Name; r.Target.Text = it.Target;
                r.Type.SelectedIndex = Array.FindIndex(Config.Types, t => t[0] == it.Type);
            }
            filling = false;
            foreach (Row r in rows) Refresh(r);
        }
        List<Item> Read()
        {
            return rows.Select(r => new Item((string)r.Glyph.SelectedItem, r.Name.Text.Trim(), Config.Types[r.Type.SelectedIndex][0], r.Target.Text.Trim())).ToList();
        }
        void Refresh(Row r)
        {
            if (filling) return;
            r.Target.IsEnabled = r.Browse.IsEnabled = Config.Types[r.Type.SelectedIndex][0] == "run";
            preview.Items = Config.Visible(Read());
            Highlight(r);
        }
        void Highlight(Row r)
        {
            var all = Read(); int i = rows.IndexOf(r);
            preview.Sel = all[i].Type == "none" ? -1 : all.Take(i).Count(x => x.Type != "none");
            preview.InvalidateVisual();
        }
        void Save()
        {
            var list = Read();
            if (Config.Visible(list).Count < 3) { Say("Оставьте хотя бы три сектора.", true); return; }
            int bad = list.FindIndex(x => x.Type == "run" && x.Target.Length == 0);
            if (bad >= 0) { Say("Строка " + (bad + 1) + ": укажите, что открывать.", true); rows[bad].Target.Focus(); return; }
            try
            {
                Config.Items = list; Config.Instant = instant.IsChecked == true;
                Config.Save();
                if (Config.AutoStart != (auto.IsChecked == true)) Config.AutoStart = auto.IsChecked == true;
                Say("Сохранено.", false);
            }
            catch (Exception ex) { Say("Не удалось сохранить: " + ex.Message, true); }
        }
    }

    static class App
    {
        static WF.NotifyIcon tray; static Settings settings; static Life life; static BrowserWindow browser; static Application app;

        public static void Notify(string title, string text)
        {
            if (app != null) app.Dispatcher.BeginInvoke(new Action(delegate { if (tray != null) tray.ShowBalloonTip(5000, title, string.IsNullOrEmpty(text) ? " " : text, WF.ToolTipIcon.None); }));
        }
        static void ShowSettings()
        {
            if (settings == null) { settings = new Settings(); settings.Closed += delegate { settings = null; }; settings.Show(); }
            if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
            settings.Activate();
        }
        public static void ShowBrowser()
        {
            if (browser == null) { browser = new BrowserWindow(); browser.Closed += delegate { browser = null; }; browser.Show(); }
            if (browser.WindowState == WindowState.Minimized) browser.WindowState = WindowState.Normal;
            Native.Keys(0xE8);
            browser.Activate();
        }
        public static void ShowLife(bool ai)
        {
            if (life == null) { life = new Life(ai); life.Closed += delegate { life = null; }; life.Show(); }
            else life.SetMode(ai);
            if (life.WindowState == WindowState.Minimized) life.WindowState = WindowState.Normal;
            Native.Keys(0xE8); // иначе Windows может оставить окно позади текущего
            life.Activate();
        }
        static void Shot(FrameworkElement e, string file)
        {
            var bmp = new RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(e);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(file)) enc.Save(f);
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool first = !Config.Load();
            if (args.Length == 2 && args[0].StartsWith("--shot")) // снимок окна настроек в PNG, для проверки вёрстки
            {
                Window w = args[0] == "--shot" ? (Window)new Settings() : args[0] == "--shot-browser" ? new BrowserWindow() : args[0] == "--shot-space" ? (Window)new SpaceEditor(null) : new Life(args[0] == "--shot-life");
                w.Left = -4000; w.WindowStartupLocation = WindowStartupLocation.Manual; w.ShowInTaskbar = false; w.ShowActivated = false;
                w.Show();
                var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                tm.Tick += delegate { Shot((FrameworkElement)VisualTreeHelper.GetChild(w, 0), args[1]); Dispatcher.CurrentDispatcher.InvokeShutdown(); };
                if (args[1] != "-") tm.Start(); // "-": просто показать окно, для автотестов
                w.Closed += delegate { Dispatcher.CurrentDispatcher.InvokeShutdown(); };
                Dispatcher.Run(); return;
            }
            bool mine;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "NeoRing.ShowSettings", out mine))
            {
                if (!mine) { Native.AllowSetForegroundWindow(-1); signal.Set(); return; } // уже запущена: открыть настройки
                app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                try { if (Config.AutoStart) Config.AutoStart = true; } catch (Exception) { } // обновить путь, если файл перенесли
                var overlay = new Overlay();
                var mouse = new MouseHook(overlay);
                tray = new WF.NotifyIcon { Text = "NeoRing: зажмите колёсико мыши", Icon = System.Drawing.Icon.ExtractAssociatedIcon(Config.Exe), Visible = true };
                var menu = new WF.ContextMenuStrip { Renderer = new NeoMenu() };
                menu.Items.Add("Заметки", null, delegate { ShowLife(false); });
                menu.Items.Add("Улучшить жизнь", null, delegate { ShowLife(true); });
                menu.Items.Add("Настройки", null, delegate { ShowSettings(); });
                var on = new WF.ToolStripMenuItem("Включено") { Checked = true, CheckOnClick = true };
                on.CheckedChanged += delegate { mouse.Enabled = on.Checked; };
                menu.Items.Add(on);
                menu.Items.Add("Выход", null, delegate { app.Shutdown(); });
                tray.ContextMenuStrip = menu;
                tray.DoubleClick += delegate { ShowSettings(); };
                ThreadPool.RegisterWaitForSingleObject(signal, delegate { app.Dispatcher.BeginInvoke(new Action(ShowSettings)); }, null, -1, false);
                if (first)
                {
                    try { Config.Save(); } catch (Exception ex) { Notify("Настройки не сохраняются", ex.Message); }
                    ShowSettings();
                }
                app.Run();
                mouse.Stop();
                tray.Visible = false; tray.Dispose();
            }
        }
    }
}
