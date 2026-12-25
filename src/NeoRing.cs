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
[assembly: AssemblyVersion("2.0.0.0")]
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
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int v, int size);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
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
        public const int HoldMs = 200, RightMs = 500, Count = 14;
        public static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        internal static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Exe), "NeoRing.ini");
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static List<Item> Items = Defaults();
        public static volatile bool Instant, Right = true, Wheel = true; // Wheel: кольцо открывает колёсико. Right: кольцо открывает и долгое удержание правой кнопки
        // Чем соединять кольцо с рабочими областями.
        public static readonly string[][] LineTypes = { new[]{"rope","Канатик"}, new[]{"rays","Лучи пунктиром"}, new[]{"none","Без линий"} };
        public static string Colors = "neon"; // цветовая гамма, см. Hue
        public static string Code = ""; // папка с кодом программы, которую меняет окно «Изменить NeoRing»
        public static int Agree; // шаги ИИ на сервере. 0: спрашивать об изменениях, 1: только об опасных, 2: всегда соглашаться
        public static string Lines = "rope"; public static bool Money = true; // Money: показывать сумму сбережений у кольца
       
        public static volatile string Ai = "claude"; // кто отвечает: claude или grok

        // код действия, название, подсказка в меню
        public static readonly string[][] Types = {
            new[]{"run","Открыть программу, папку или сайт","Открыть"},
            new[]{"browser","Браузер","Сайты внутри NeoRing"},
            new[]{"music","Музыка: пауза / играть","Пауза / играть"},
            new[]{"next","Музыка: следующий трек","Следующий трек"},
            new[]{"volume","Громкость: ползунок и колёсико","Щёлкните и крутите колёсико"},
            new[]{"shot","Скриншот области","Выделите область, снимок откроется в Paint"},
            new[]{"clip","Журнал буфера обмена (Win+V)","Журнал буфера обмена"},
            new[]{"desktop","Свернуть всё","Показать рабочий стол"},
            new[]{"lock","Заблокировать компьютер","Заблокировать компьютер"},
            new[]{"notes","Заметки","Мои заметки"},
            new[]{"life","Улучшить жизнь: заметки и ИИ","Заметки и подсказки ИИ"},
            new[]{"guide","Что дальше? Подсказка ИИ по окну","ИИ посмотрит на окно и подскажет шаг"},
            new[]{"memory","Общая память: снимки и промты","Снимки и промты"},
            new[]{"webcam","ВебКамера","Камера телефона: фото и видео"},
            new[]{"photo","Сделать фото","Камера: посмотреть на себя и снять"},
            new[]{"remind","Напоминания","О чём и когда напомнить"},
            new[]{"templates","Шаблоны действий","Программы, папки и файлы одним нажатием"},
            new[]{"claude","Claude Code: сессии","Создать сессию и управлять"},
            new[]{"grok","Grok Build: сессии","Создать сессию и управлять"},
            new[]{"cursor","Cursor: сессии","Создать сессию и управлять"},
            new[]{"money","Сбережения, доходы и расходы","Сколько есть и куда уходит"},
            new[]{"act","Выполнить действия","Просьба словами: найти, написать, отправить"},
            new[]{"tuner","Гитарный тюнер","Настроить гитару по микрофону"},
            new[]{"server","Сервер (VDS)","Действия на вашем сервере"},
            new[]{"voice","Голосовая команда","Скажите, что сделать"},
            new[]{"none","Скрыть сектор",""}
        };

        public static List<Item> Defaults()
        {
            return new List<Item> {
                new Item("\uE774","Браузер","browser",""),
                new Item("\uE8B7","Папки","run","explorer.exe"),
                new Item("\uEC4F","Музыка","music",""),
                new Item("\uE8B8","Скриншот","shot",""),
                new Item("\uE77F","Буфер","clip",""),
                new Item("\uE767","Громкость","volume",""),
                new Item("\uE70B","Заметки","notes",""),
                new Item("\uE72E","Блокировка","lock",""),
                new Item("\uEB51","Улучшить жизнь","life",""),
                new Item("\uE897","Что дальше?","guide",""),
                new Item("\uE8F1","Память","memory",""),
                new Item("\uE968","Сервер","server",""),
                new Item("\uE720","Голос","voice",""),
                new Item("\uE722","Фото","photo","")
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
                else if (k == "right") Right = v.Trim() != "0";
                else if (k == "wheel") Wheel = v.Trim() != "0";
                else if (k == "colors") Colors = Hue.Find(v.Trim()).Id;
                else if (k == "code") { string c = v.Trim(); if (c.Length > 3 && Path.IsPathRooted(c)) Code = c; }
                else if (k == "memory") { string d = v.Trim(); try { if (d.Length > 3 && Path.IsPathRooted(d)) MemoryStore.Dir = Path.GetFullPath(d); } catch (Exception) { } }
                else if (k == "money") Money = v.Trim() != "0";
                else if (k == "ai") { if (v.Trim() == "grok" || v.Trim() == "claude") Ai = v.Trim(); }
                else if (k == "agree") Agree = v.Trim() == "2" ? 2 : v.Trim() == "1" ? 1 : 0;
                else if (k == "lines") { if (LineTypes.Any(t => t[0] == v.Trim())) Lines = v.Trim(); }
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
            // Раньше фотоаппарат стоял у скриншота, а у фото была рамка. Меняем местами, если человек не выбирал значки сам.
            Item shot = list.FirstOrDefault(i => i.Type == "shot" && i.Glyph == "\uE722"), photo = list.FirstOrDefault(i => i.Type == "photo" && i.Glyph == "\uE8B8"); if (shot != null && photo != null) { shot.Glyph = "\uE8B8"; photo.Glyph = "\uE722"; }
            if (Visible(list).Count >= 3) Items = list;
            return true;
        }
        public static void Save()
        {
            var sb = new StringBuilder("instant=" + (Instant ? "1" : "0") + "\r\nright=" + (Right ? "1" : "0") + "\r\nwheel=" + (Wheel ? "1" : "0") + "\r\nlines=" + Lines + "\r\nmoney=" + (Money ? "1" : "0") + (Code.Length > 0 ? "\r\ncode=" + Code : "") + (MemoryStore.Custom ? "\r\nmemory=" + MemoryStore.Dir : "") + "\r\ncolors=" + Colors + "\r\nagree=" + Agree + "\r\nai=" + Ai + "\r\n");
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

    // Снимок области: «Ножницы» кладут картинку в буфер, а мы сразу открываем её в Paint.
    static class Shot
    {
        static DispatcherTimer wait;
        // done == null: сохранить и открыть в Paint. Иначе снимок получает тот, кто его заказал.
        public static void Take(Action<IDataObject> done = null) { App.Clear(delegate { Snip(done); }); }
        static void Snip(Action<IDataObject> done)
        {
            if (wait != null) wait.Stop(); // новый снимок отменяет прежнее ожидание
            uint seen = Native.GetClipboardSequenceNumber(); DateTime since = DateTime.Now; bool got = false;
            Actions.Start("ms-screenclip:", "");
            var t = wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            t.Tick += delegate
            {
                // Esc в «Ножницах» буфер не меняет: тогда просто перестаём ждать.
                if ((DateTime.Now - since).TotalSeconds > 60) { t.Stop(); return; }
                uint now = Native.GetClipboardSequenceNumber();
                if (now == seen && !got) return;
                try
                {
                    IDataObject d = Clipboard.GetDataObject();
                    if (d == null || !Has(d)) { seen = now; got = false; return; } // скопировали текст, а не снимок
                    if (!got) { got = true; return; } // ещё один тик: «Ножницы» могут сами сохранить файл
                    t.Stop();
                    if (done != null) done(d); else Edit(Saved(Folder(), since) ?? Save(d, Folder("NeoRing")));
                }
                catch (COMException) { } // буфер занят другой программой, повторим
                catch (Exception ex) { t.Stop(); App.Notify("Снимок не открылся", ex.Message + " Он остался в буфере обмена."); }
            };
            t.Start();
        }
        static string Folder(string name = "Screenshots") { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), name); }
        public static bool Has(IDataObject d) { return d.GetDataPresent("PNG") || d.GetDataPresent(DataFormats.Bitmap); }
        // Файл, который «Ножницы» только что сохранили сами, чтобы не делать вторую копию.
        static string Saved(string dir, DateTime since)
        {
            if (!Directory.Exists(dir)) return null;
            FileInfo f = new DirectoryInfo(dir).GetFiles("*.png").OrderByDescending(x => x.CreationTime).FirstOrDefault();
            return f != null && f.CreationTime >= since && f.Length > 0 ? f.FullName : null;
        }
        static string Save(IDataObject d, string dir)
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "Снимок " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
            Write(d, file); return file;
        }
        public static void Write(IDataObject d, string file)
        {
            var png = d.GetData("PNG") as Stream;
            BitmapSource b = png != null ? BitmapFrame.Create(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad) : (BitmapSource)d.GetData(DataFormats.Bitmap);
            // Без прозрачности: у картинок из буфера она часто заполнена нулями.
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0)));
            using (var s = File.Create(file)) e.Save(s);
        }
        static void Edit(string file)
        {
            try { Actions.Start("mspaint.exe", "\"" + file + "\""); }
            catch (System.ComponentModel.Win32Exception) { Actions.Start(file, ""); } // Paint удалён: программа для картинок по умолчанию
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
                    case "shot": Shot.Take(); break;
                    case "browser": App.ShowBrowser(); break;
                    case "life": App.ShowLife(true); break;
                    case "notes": App.ShowLife(false); break;
                    case "guide": App.ShowGuide(); break;
                    case "memory": App.ShowMemory(); break;
                    case "server": App.ShowServer(); break;
                    case "photo": App.ShowCamera(); break;
                    case "webcam": App.ShowWebcam(); break;
                    case "remind": App.ShowReminders(null); break;
                    case "templates": App.ShowTemplates(); break;
                    case "claude": App.OpenSession(Kit.Claude, null, null); break;
                    case "grok": App.OpenSession(Kit.Grok, null, null); break;
                    case "cursor": App.OpenSession(Kit.Cursor, null, null); break;
                    case "money": App.ShowMoney(); break;
                    case "act": App.ShowAct(); break;
                    case "tuner": App.ShowTuner(); break;
                    case "voice": App.ShowVoice(); break;
                    case "run": Open(i.Target); break;
                }
            }
            catch (Exception ex) { App.Notify("Не получилось: " + i.Name, ex.Message); }
        }
        public static void Start(string file, string args)
        {
            App.CloseRing(); // открывается чужая программа: NeoRing уходит с экрана
            // Без этого Windows откроет новое окно позади текущего.
            Native.Keys(0xE8);
            Native.AllowSetForegroundWindow(-1);
            var si = new ProcessStartInfo(file, args) { UseShellExecute = true };
            try { if (Path.IsPathRooted(file) && File.Exists(file)) si.WorkingDirectory = Path.GetDirectoryName(file); }
            catch (ArgumentException) { }
            using (Process.Start(si)) { }
        }
        // Программа, которая открывает сайты по умолчанию, или null.
        static string BrowserExe()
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
            return exe != null && File.Exists(exe) ? exe : null;
        }
        // urls == null: просто открыть браузер. Иначе открыть все адреса вместе, по возможности в новом окне.
        public static void OpenBrowser(List<string> urls)
        {
            string exe = BrowserExe();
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
        public bool Hub; // курсор в середине кольца
        public const double K = 1.25, Inner = 47 * K, Outer = 200 * K, Body = 130 * K;
        static readonly Color Cy = Hue.Rgb(0x22, 0xE6, 0xFF), Mg = Hue.Rgb(0xFF, 0x3D, 0xA8);
        static readonly Typeface Icons = new Typeface(new FontFamily("Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static readonly Typeface Txt = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Stopwatch Clock = Stopwatch.StartNew();

        public List<Item> Items = new List<Item>();
        public int Sel = -1;
        public string[] Say; // название и подсказка кнопки под курсором, если это не сектор
        public int Panel; // 1 снизу, -1 сверху, 0 нет
        public bool Still = !SystemParameters.ClientAreaAnimation;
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
                    d.DrawGeometry(B(Hue.Rgb(9, 13, 24), .86), null, g);
                    d.DrawGeometry(B(c, .07 + h * .25), null, g);
                    Glow(d, g, c, 1.2 + h * .8, .6 + h);
                    Point o = At(82 + h * 4, a);
                    var ic = F(Items[i].Glyph, Icons, 22 + h * 5, h > .5 ? Brushes.White : B(Cy, 1), 0);
                    d.PushTransform(new TranslateTransform(o.X, o.Y));
                    d.PushTransform(new RotateTransform((1 - p) * 40));
                    d.DrawText(ic, new Point(-ic.Width / 2, -ic.Height / 2));
                    d.Pop(); d.Pop();
                }
            d.DrawEllipse(B(Hue.Rgb(9, 13, 24), .45), null, new Point(), 48, 48);
            for (int j = 0; j < 3; j++) { double b = t * .8 + j * Math.PI * 2 / 3; Glow(d, Arc(126, b, b + .9), j == 1 ? Mg : Cy, 2, 1); }
            for (int j = 0; j < 72; j++) { double b = j * Math.PI / 36 - t * .1; d.DrawLine(P(Cy, j % 6 == 0 ? .7 : .25, 1), At(120, b), At(j % 6 == 0 ? 115.5 : 118, b)); }
            Glow(d, Arc(47, -t * 1.6, -t * 1.6 + 4), Mg, 1.8, 1);
            if (Sel >= 0 && Sel < n) { double a = Sel * step - Math.PI / 2; Glow(d, Arc(40, a - step / 2.4, a + step / 2.4), Cy, 3, 1); }
            d.Pop(); d.Pop(); d.Pop(); d.Pop();
        }

        // ---- ползунок громкости: занимает место нео-окна ----
        public bool Dial, Muted, Tried; public double Level; // Tried: громкость уже крутили, подсказка не нужна
        double level = -1; // level: то, что нарисовано, плавно догоняет Level
        public const double From = -101, To = 87; // края ползунка
        public Rect Board { get { return new Rect(-165, Panel > 0 ? Body + 22 : -Body - 86, 330, 64); } }
        void DrawDial(DrawingContext d, double x, double y)
        {
            level = level < 0 || Still ? Level : level + (Level - level) * .3; Color c = Muted ? Hue.Rgb(0xA9, 0xC4, 0xD6) : Cy; double at = From + (To - From) * level, m = y + (Tried && !Muted ? 32 : 26);
            var ic = F(Muted ? "\uE74F" : "\uE767", Icons, 24, Muted ? B(Mg, 1) : Brushes.White, 0); d.DrawText(ic, new Point(x + 32 - ic.Width / 2, y + 32 - ic.Height / 2));
            d.DrawLine(P(Cy, .22, 6), new Point(From, m), new Point(To, m));
            if (at > From + .5) { var fill = new LineGeometry(new Point(From, m), new Point(at, m)); fill.Freeze(); Glow(d, fill, c, 4, Muted ? .4 : 1.1); }
            d.DrawEllipse(B(Muted ? c : Mg, .18), null, new Point(at, m), 15, 15); d.DrawEllipse(B(Muted ? c : Mg, .4), null, new Point(at, m), 11, 11); d.DrawEllipse(Brushes.White, P(Muted ? c : Mg, 1, 2.5), new Point(at, m), 7, 7);
            var pc = F(Math.Round(Level * 100) + "%", Txt, 20, B(c, 1), 0); d.DrawText(pc, new Point(x + 316 - pc.Width, y + 32 - pc.Height / 2));
            if (Muted || !Tried) d.DrawText(F(Muted ? "Звук выключен" : "Крутите колёсико", Txt, 12, B(Hue.Rgb(0xA9, 0xC4, 0xD6), 1), 190), new Point(From, y + 42));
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
            d.DrawGeometry(B(Hue.Rgb(9, 13, 24), .92), null, g);
            Glow(d, g, Cy, 1.2, .8);
            if (q < .75) return;
            if (Dial && Say == null) { DrawDial(d, x, y); return; } level = -1;
            bool on = Sel >= 0 && Sel < Items.Count;
            string clock = DateTime.Now.ToString("HH:mm");
            var ct = F(clock, Txt, 22, B(Cy, 1), 0);
            if (Say == null) d.DrawText(ct, new Point(x + w - 18 - ct.Width, y + h / 2 - ct.Height / 2));
            if (Say == null) d.DrawLine(P(Cy, .35, 1), new Point(x + w - 32 - ct.Width, y + 14), new Point(x + w - 32 - ct.Width, y + h - 14));
            d.DrawRectangle(B(Mg, 1), null, new Rect(x + 16, y + 16, 3, h - 32));
            double room = Say != null ? w - 44 : w - ct.Width - 74; // длинной надписи отдаём и место часов
            d.DrawText(F(Say != null ? Say[0] : on && Items[Sel].Name.Length > 0 ? Items[Sel].Name : "NeoRing", Txt, 18, Brushes.White, room), new Point(x + 28, y + (Say != null && Say.Length > 2 ? 5 : 11)));
            if (Say != null && Say.Length > 2) { d.DrawText(F(Say[1], Txt, 12, B(Hue.Rgb(0xD8, 0xF6, 0xFF), 1), room), new Point(x + 28, y + 27)); d.DrawText(F(Say[2], Txt, 12, B(Hue.Rgb(0xA9, 0xC4, 0xD6), 1), room), new Point(x + 28, y + 43)); return; }
            d.DrawText(F(Say != null ? Say[1] : on ? Config.Hint(Items[Sel]) : Hub ? "Потяните, чтобы сдвинуть" : "Наведите или крутите", Txt, 12, B(Hue.Rgb(0xA9, 0xC4, 0xD6), 1), room), new Point(x + 28, y + 36));
        }
    }

    class Overlay : Window
    {
        const int W = 560, H = 580;
        readonly Ring ring = new Ring();
        readonly DispatcherTimer track = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) }; // не ниже рисования: иначе при анимации наведение опаздывает
        readonly Orbit orbit;
        IntPtr hwnd; Native.POINT center, start; double scale = 1;
        bool armed; // курсор уже сдвинули, значит выбор осознанный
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
            track.Tick += delegate { if (haul) { Native.POINT h; Native.GetCursorPos(out h); Haul(h); return; } if (drag) { Native.POINT c; Native.GetCursorPos(out c); Slide(c); } mates = NeoWindow.Boxes(); if (mates.Length > 0) pinned = true; orbit.Avoid(mates); UpdateSel(); }; // окно могло открыться и само, не от кольца
            orbit = new Orbit(this);
        }
        void Place() { Native.SetWindowPos(hwnd, new IntPtr(-1), center.X - (int)(W * scale / 2), center.Y - (int)(H * scale / 2), (int)(W * scale), (int)(H * scale), 0x10); }

        public void OpenAt(Native.POINT p)
        {
            if (IsOpen) return;
            Seen.Remember(); // какое окно было открыто: пригодится сектору «Что дальше?»
            IntPtr mon = Native.MonitorFromPoint(p, 2);
            var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi);
            Native.GetMonitorInfo(mon, ref mi);
            uint dx, dy;
            scale = Native.GetDpiForMonitor(mon, 0, out dx, out dy) == 0 ? dx / 96.0 : 1;
            // У края экрана сдвигаем внутрь только меню. Курсор остаётся на месте и ничего не выбирает, пока его не сдвинут.
            int m = (int)((Ring.Body + 8) * scale);
            center.X = Math.Max(mi.mon.L + m, Math.Min(mi.mon.R - m, p.X));
            center.Y = Math.Max(mi.mon.T + m, Math.Min(mi.mon.B - m, p.Y));
            armed = center.X == p.X && center.Y == p.Y; Native.GetCursorPos(out start);
            ring.Panel = center.Y + (Ring.Body + 95) * scale < mi.work.B ? 1 : -1;
            ring.Items = Config.Visible(Config.Items);
            ring.Sel = -1; ring.Say = null; spun = -1; notch = 0; dial = drag = haul = byHand = ring.Dial = false;
            ring.Open();
            IsOpen = true;
            Place(); Show(); Place();
            Native.RegisterHotKey(hwnd, 1, 0x4000, 0x1B);
            track.Start();
            int side = ring.Panel; Native.RECT work = mi.work;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { if (IsOpen) orbit.ShowAround(center, scale, work, side); }));
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (IsOpen && NeoWindow.Any) Beside(delegate { NeoWindow.Return(false); }, false); }));
        }
        // Заметки и настройки открываются сбоку, а кольцо остаётся на месте. Щелчки по этим окнам проходят мимо кольца.
        volatile bool pinned; volatile Native.RECT[] mates = new Native.RECT[0];
        static readonly uint Me = (uint)Process.GetCurrentProcess().Id;
        // Эти кнопки открывают окна NeoRing. «Что дальше?» здесь нет: она подсказывает по чужой программе, и кольцо бы ей мешало.
        static readonly HashSet<string> Sides = new HashSet<string> { "notes", "life", "server", "browser", "memory", "photo", "webcam", "remind", "templates", "claude", "grok", "cursor", "money", "act", "tuner", "voice" };
        public static bool IsSide(string type) { return Sides.Contains(type); }
        void Side(Native.RECT work) { int half = (int)(166 * scale); NeoWindow.Ring = new Native.RECT { L = center.X - half, T = work.T, R = center.X + half, B = work.B }; NeoWindow.Room = Math.Max(center.X - half - work.L, work.R - center.X - half) / scale; }
        // Окну не хватает места ни с одной стороны: кольцо отодвигается к ближнему краю.
        void Yield()
        {
            double need = NeoWindow.Wants(!byHand); if (!IsOpen || need <= NeoWindow.Room) return;
            var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(Native.MonitorFromPoint(center, 2), ref mi);
            int m = (int)((Ring.Body + 8) * scale), way = (int)Math.Ceiling((need + 166) * scale) + 1, was = center.X;
            center.X = center.X * 2 >= mi.work.L + mi.work.R ? Math.Max(was, Math.Min(mi.mon.R - m, mi.work.L + way)) : Math.Min(was, Math.Max(mi.mon.L + m, mi.work.R - way));
            if (center.X == was) return; Side(mi.work); Place(); orbit.ShowAround(center, scale, mi.work, ring.Panel); NeoWindow.Rearrange();
        }
        // Кольцо берут левой кнопкой за середину и несут куда удобно. Круги и кнопки вокруг на это время гаснут и собираются на новом месте.
        bool haul, moved, byHand; Native.POINT took, from; // byHand: место выбрал человек, ради удобной ширины окна кольцо с него не уходит
        void Haul(Native.POINT p)
        {
            if (!IsOpen) { haul = false; return; }
            if (!moved) { if (Math.Abs(p.X - took.X) + Math.Abs(p.Y - took.Y) <= 8 * scale) return; moved = byHand = armed = true; dial = ring.Dial = false; orbit.Leave(); }
            IntPtr mon = Native.MonitorFromPoint(p, 2); var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(mon, ref mi);
            uint dx, dy; if (Native.GetDpiForMonitor(mon, 0, out dx, out dy) == 0) scale = dx / 96.0; int m = (int)((Ring.Body + 8) * scale);
            center.X = Math.Max(mi.mon.L + m, Math.Min(mi.mon.R - m, from.X + p.X - took.X)); center.Y = Math.Max(mi.mon.T + m, Math.Min(mi.mon.B - m, from.Y + p.Y - took.Y));
            ring.Sel = spun = -1; ring.Say = null; ring.Panel = center.Y + (Ring.Body + 95) * scale < mi.work.B ? 1 : -1; Place(); ring.InvalidateVisual();
        }
        void Settle()
        {
            var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(Native.MonitorFromPoint(center, 2), ref mi);
            if (pinned) Side(mi.work); orbit.ShowAround(center, scale, mi.work, ring.Panel);
            if (pinned) { NeoWindow.Rearrange(); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Yield)); }
        }
        void Late() { if (NeoWindow.Waiting) Beside(delegate { NeoWindow.Return(true); }); }
        public void Beside(Action show, bool yield = true)
        {
            if (!IsOpen) { show(); return; }
            var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(Native.MonitorFromPoint(center, 2), ref mi); Side(mi.work);
            pinned = true;
            try { show(); } catch (Exception ex) { App.Notify("Не получилось открыть", ex.Message); }
            if (yield) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Yield));
        }
        public void Refresh() { if (!IsOpen) return; ring.Sel = spun = -1; ring.Items = Config.Visible(Config.Items); orbit.Redraw(); }
        // Вызывается и из потока мыши.
        public bool OverWindow(Native.POINT p)
        {
            if (!pinned) return false;
            foreach (Native.RECT r in mates) if (p.X >= r.L && p.X < r.R && p.Y >= r.T && p.Y < r.B) return true;
            IntPtr h = Native.WindowFromPoint(p); uint pid; // раскрытый список может выходить за край окна
            return h != IntPtr.Zero && h != hwnd && !orbit.Covers(p) && Native.GetWindowThreadProcessId(h, out pid) != 0 && (pid == Me || Web.Ours(pid));
        }
        public bool Passes(Native.POINT p) { return orbit.Covers(p) || OverWindow(p); }
        double UpdateSel()
        {
            Native.POINT p; Native.GetCursorPos(out p); return Aim(p);
        }
        double Aim(Native.POINT p)
        {
            if (!armed) armed = Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) > 16 * scale;
            ring.Say = armed ? orbit.Label(p) : null; ring.Hub = armed && !Passes(p) && Math.Sqrt(Local(p).X * Local(p).X + Local(p).Y * Local(p).Y) < Ring.Inner;
            double x = (p.X - center.X) / scale, y = (p.Y - center.Y) / scale, r = Math.Sqrt(x * x + y * y);
            int n = ring.Items.Count;
            ring.Sel = !armed || r < Ring.Inner || Passes(p) || r > Ring.Outer ? -1 : (((int)Math.Round((Math.Atan2(y, x) / (Math.PI * 2) + .25) * n)) % n + n) % n;
            if (spun >= 0 && (Passes(p) || Math.Abs(p.X - spunAt.X) + Math.Abs(p.Y - spunAt.Y) > 12 * scale)) spun = -1;
            if (spun >= 0) ring.Sel = spun;
            // Громкость настроили и увели мышь: ползунок с подписью уходит сам.
            if (dial) { if (drag || OnBoard(p) || ring.Sel >= 0 && ring.Items[ring.Sel].Type == "volume") used = DateTime.Now; else if ((DateTime.Now - used).TotalMilliseconds > 2000) dial = false; }
            Dial();
            return r;
        }
        // keepInCenter: колёсико отпустили, не сдвинув мышь, значит меню остаётся открытым.
        public void Commit(bool keepInCenter)
        {
            Native.POINT p; Native.GetCursorPos(out p); Commit(keepInCenter, p);
        }
        void Commit(bool keepInCenter, Native.POINT p)
        {
            if (!IsOpen) return;
            if (haul) { Haul(p); haul = false; if (moved) { Settle(); return; } } // не сдвинули: обычный щелчок в центре
            bool slid = drag; if (drag) { Slide(p); drag = false; } double r = Aim(p); if (slid) return;
            if (dial && OnBoard(p)) { if (Local(p).X < Ring.From - 14) Hush(); return; }
            if (armed && ring.Sel >= 0 && ring.Items[ring.Sel].Type == "volume" && !orbit.Covers(p)) { if (dial) Hush(); dial = true; used = DateTime.Now; Dial(); return; }
            if (!armed) { if (!keepInCenter) Dismiss(null); else Late(); return; }
            if (orbit.Release(p)) return;
            if (ring.Sel >= 0 && IsSide(ring.Items[ring.Sel].Type)) { Item it = ring.Items[ring.Sel]; Beside(delegate { Actions.Run(it); }); }
            else if (ring.Sel >= 0) Dismiss(ring.Items[ring.Sel]);
            else if (!keepInCenter || r > Ring.Outer) Dismiss(null); else Late();
        }
        public void Dismiss(Item run) { if (run == null) Leave(null); else Leave(delegate { Actions.Run(run); }); }
        public void NewSpace() { orbit.Create(); }
        public void EditSpace(string id) { orbit.Change(id); }
        public void Leave(Action after)
        {
            if (!IsOpen) return;
            if (NeoWindow.Busy1 == 0) NeoWindow.HideAll(); // вышли из NeoRing или выбрали другое: нужное окно действие откроет само
            dial = drag = haul = false; IsOpen = false; pinned = false; mates = new Native.RECT[0]; NeoWindow.Ring = null; NeoWindow.Room = double.PositiveInfinity; NeoWindow.Restore();
            track.Stop();
            Native.UnregisterHotKey(hwnd, 1);
            // Действие запускаем после исчезновения меню, чтобы оно не попало на скриншот.
            orbit.Leave();
            ring.Close(delegate { Hide(); if (after != null) after(); });
        }
        // Прокрутка перебирает кнопки по кругу: вниз — по часовой стрелке. Выбор держится, пока мышь не сдвинут.
        int spun = -1, notch; Native.POINT spunAt;
        // ---- громкость ----
        // Щелчок по «Громкости» оставляет ползунок на экране (dial), пока им пользуются. Повторный щелчок или значок динамика выключает и включает звук.
        bool dial, drag; DateTime heard, used; // used: когда громкость трогали в последний раз
        Point Local(Native.POINT p) { return new Point((p.X - center.X) / scale, (p.Y - center.Y) / scale); }
        bool OnBoard(Native.POINT p) { return ring.Dial && ring.Board.Contains(Local(p)); }
        void Hear() { double v; bool m; if (Volume.Read(out v, out m)) { ring.Level = v; ring.Muted = m; } heard = DateTime.Now; }
        void Dial()
        {
            bool on = dial || ring.Sel >= 0 && ring.Sel < ring.Items.Count && ring.Items[ring.Sel].Type == "volume"; if (on && (!ring.Dial || (DateTime.Now - heard).TotalMilliseconds > 300)) Hear(); ring.Dial = on; if (!on) ring.Tried = false;
        }
        void Hush() { used = DateTime.Now; if (Volume.Mute(!ring.Muted)) Hear(); else Native.Keys(0xAD); }
        void Louder(int delta) { used = DateTime.Now; ring.Tried = true; Hear(); if (Volume.Set(Math.Round(ring.Level * 100 + delta / 30.0) / 100)) Hear(); else Native.Keys((byte)(delta > 0 ? 0xAF : 0xAE)); }
        void Slide(Native.POINT p) { used = DateTime.Now; ring.Tried = true; double v = Math.Max(0, Math.Min(1, (Local(p).X - Ring.From) / (Ring.To - Ring.From))); if (Math.Abs(v - ring.Level) < .004 && !ring.Muted) return; if (Volume.Set(v)) Hear(); }
        // Левую кнопку нажали на ползунке: дальше он идёт за мышью.
        public void Grab(Native.POINT p)
        {
            if (!IsOpen) return; Point o = Local(p); if (Math.Sqrt(o.X * o.X + o.Y * o.Y) < Ring.Inner) { haul = true; moved = false; took = p; from = center; return; }
            if (!dial || !OnBoard(p)) return; double x = Local(p).X; if (x >= Ring.From - 14 && x <= Ring.To + 14) { drag = true; Slide(p); }
        }
        public void Wheel(int delta)
        {
            if (!IsOpen) return;
            Native.POINT p; Native.GetCursorPos(out p); if (orbit.Zoom(p, delta)) return; // над кругом колёсико меняет его размер
            if (dial || !Spin(delta, p)) Louder(delta);
        }
        // false: курсор стоит на «Громкости», там колёсико меняет звук.
        bool Spin(int delta, Native.POINT p)
        {
            Aim(p); int n = ring.Items.Count;
            if (Passes(p) || n == 0) return true;
            if (spun < 0 && ring.Sel >= 0 && ring.Items[ring.Sel].Type == "volume") return false;
            if (Math.Sign(delta) != Math.Sign(notch)) notch = 0;
            notch += delta; int steps = notch / 120; notch -= steps * 120; // у тачпада шаги мельче, чем у колёсика
            if (steps == 0) return true;
            int from = ring.Sel >= 0 ? ring.Sel : steps < 0 ? -1 : n;
            spun = ((from - steps) % n + n) % n; spunAt = p; armed = true; Aim(p); return true;
        }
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
        Mid mid; Native.POINT start; bool eatLeft, eatRight, right; // right: удерживают правую кнопку, а не колёсико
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
        // Кнопку, которой открывают кольцо, отпустили.
        bool Up(uint down, uint up)
        {
            Mid was = mid; mid = Mid.Idle; if (was == Mid.Idle) return false;
            if (was == Mid.Pending) { hold.Stop(); inject.Add(down); inject.Add(up); }
            else if (was == Mid.Passing) inject.Add(up);
            else { bool keep = was == Mid.Opening; Post(delegate { ui.Commit(keep); }); }
            return true;
        }
        // Вместе с Ctrl, Shift, Alt или левой кнопкой у правой свои дела в программах.
        static bool Held() { return new[] { 0x10, 0x11, 0x12, 0x01 }.Any(k => Native.GetAsyncKeyState(k) < 0); }
        bool Handle(int msg, Native.MSLL e)
        {
            bool open = ui.IsOpen;
            switch (msg)
            {
                case 0x0200: // движение: раннее перетаскивание колёсиком отдаём программе
                    if (mid == Mid.Pending && Math.Abs(e.pt.X - start.X) + Math.Abs(e.pt.Y - start.Y) > (right ? 10 : 24))
                    { hold.Stop(); mid = Mid.Passing; inject.Add(right ? 0x08u : 0x20u); }
                    return false;
                case 0x0207:
                    if (right && mid != Mid.Idle) return false;
                    if (open) { right = false; mid = Mid.Again; return true; }
                    if (!Config.Wheel && Config.Right || !Enabled || Gaming()) return false; // хотя бы один способ открыть кольцо остаётся всегда
                    start = e.pt; right = false; hold.Interval = Config.HoldMs;
                    if (Config.Instant) OpenMenu(); else { mid = Mid.Pending; hold.Start(); }
                    return true;
                case 0x0208: return !right && Up(0x20, 0x40);
                case 0x0201: if (open && !ui.Passes(e.pt)) { eatLeft = true; Native.POINT at = e.pt; Post(delegate { ui.Grab(at); }); return true; } return false;
                case 0x0202: if (eatLeft) { eatLeft = false; Post(delegate { ui.Commit(false); }); return true; } return false;
                case 0x0204:
                    if (open) { if (ui.Passes(e.pt)) return false; eatRight = true; return true; }
                    // Короткий щелчок и перетаскивание правой кнопкой возвращаем программе.
                    if (!Config.Right || !Enabled || mid != Mid.Idle || Held() || Gaming()) return false;
                    start = e.pt; right = true; mid = Mid.Pending; hold.Interval = Config.RightMs; hold.Start(); return true;
                case 0x0205: if (right && mid != Mid.Idle) return Up(0x08, 0x10); if (eatRight) { eatRight = false; Post(delegate { ui.Dismiss(null); }); return true; } return false;
                case 0x020A: if (open && !ui.OverWindow(e.pt)) { int dl = (short)(e.data >> 16); Post(delegate { ui.Wheel(dl); }); return true; } return false;
            }
            return false;
        }
    }

    class Settings : NeoWindow
    {
        public const string Theme = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<SolidColorBrush x:Key='plate' Color='#00000000'/>
<Style TargetType='TextBlock'><Setter Property='Foreground' Value='#D8F6FF'/></Style>
<Style TargetType='TextBox'><Setter Property='Background' Value='#1A7FC8E8'/><Setter Property='Foreground' Value='White'/><Setter Property='CaretBrush' Value='#22E6FF'/><Setter Property='SelectionBrush' Value='#FF3DA8'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Padding' Value='10,0'/><Setter Property='Height' Value='34'/><Setter Property='VerticalContentAlignment' Value='Center'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><Grid><Grid x:Name='b'><Border Margin='0' Opacity='0.22' CornerRadius='16' Background='{TemplateBinding Background}'/><Border Margin='2' Opacity='0.3' CornerRadius='14' Background='{TemplateBinding Background}'/><Border Margin='4' Opacity='0.45' CornerRadius='12' Background='{TemplateBinding Background}'/><Border Margin='6' Opacity='1' CornerRadius='10' Background='{TemplateBinding Background}'/></Grid><Rectangle x:Name='l' Height='2' Margin='14,0,14,3' VerticalAlignment='Bottom' Opacity='0' IsHitTestVisible='False'><Rectangle.Fill><LinearGradientBrush EndPoint='1,0'><GradientStop Color='#0022E6FF' Offset='0'/><GradientStop Color='#FF22E6FF' Offset='.5'/><GradientStop Color='#0022E6FF' Offset='1'/></LinearGradientBrush></Rectangle.Fill></Rectangle><ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Grid>
<ControlTemplate.Triggers><MultiTrigger><MultiTrigger.Conditions><Condition Property='IsKeyboardFocused' Value='True'/><Condition Property='IsReadOnly' Value='False'/></MultiTrigger.Conditions><Setter TargetName='l' Property='Opacity' Value='1'/></MultiTrigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Button'><Setter Property='Background' Value='#1022E6FF'/><Setter Property='Foreground' Value='#8FF1FF'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Height' Value='34'/><Setter Property='Padding' Value='16,0'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Grid Background='Transparent'><Grid x:Name='b'><Border Margin='0' Opacity='0.22' CornerRadius='16' Background='{TemplateBinding Background}'/><Border Margin='2' Opacity='0.3' CornerRadius='14' Background='{TemplateBinding Background}'/><Border Margin='4' Opacity='0.45' CornerRadius='12' Background='{TemplateBinding Background}'/><Border Margin='6' Opacity='1' CornerRadius='10' Background='{TemplateBinding Background}'/></Grid><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#A0FF3DA8' Offset='0'/><GradientStop Color='#00FF3DA8' Offset='1'/></RadialGradientBrush></Border.Background></Border><Border x:Name='k' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#9022E6FF' Offset='0'/><GradientStop Color='#0022E6FF' Offset='1'/></RadialGradientBrush></Border.Background></Border><ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Grid>
<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='k' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/><Setter Property='Foreground' Value='White'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='.6'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='CheckBox'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='Margin' Value='0,5'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' Background='Transparent'><Grid Width='36' Height='20' Margin='6,4,0,4'><Border x:Name='b' CornerRadius='10' Background='#4A7FC8E8'/><Ellipse x:Name='m' Width='14' Height='14' Margin='3,0' Fill='#D8F6FF' HorizontalAlignment='Left'/></Grid><ContentPresenter Margin='10,0,10,0' VerticalAlignment='Center'/></StackPanel>
<ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='#FFC22F80'/><Setter TargetName='m' Property='Fill' Value='White'/><Setter TargetName='m' Property='HorizontalAlignment' Value='Right'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='#FF2A86A0'/></Trigger><MultiTrigger><MultiTrigger.Conditions><Condition Property='IsKeyboardFocused' Value='True'/><Condition Property='IsChecked' Value='True'/></MultiTrigger.Conditions><Setter TargetName='b' Property='Background' Value='#FFFF3DA8'/></MultiTrigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Grid Background='Transparent'><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#B0FF3DA8' Offset='0'/><GradientStop Color='#00FF3DA8' Offset='1'/></RadialGradientBrush></Border.Background></Border><ContentPresenter Margin='14,7'/></Grid>
<ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/><Setter Property='Foreground' Value='White'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBox'><Setter Property='Foreground' Value='White'/><Setter Property='Height' Value='34'/><Setter Property='MaxDropDownHeight' Value='340'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
<ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Grid Background='Transparent'><Grid x:Name='b'><Border Margin='0' Opacity='0.22' CornerRadius='16' Background='#1022E6FF'/><Border Margin='2' Opacity='0.3' CornerRadius='14' Background='#1022E6FF'/><Border Margin='4' Opacity='0.45' CornerRadius='12' Background='#1022E6FF'/><Border Margin='6' Opacity='1' CornerRadius='10' Background='#1022E6FF'/></Grid><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#A0FF3DA8' Offset='0'/><GradientStop Color='#00FF3DA8' Offset='1'/></RadialGradientBrush></Border.Background></Border><Path Data='M0,0 L4,4 L8,0' Stroke='#22E6FF' StrokeThickness='1.8' StrokeStartLineCap='Round' StrokeEndLineCap='Round' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton><Rectangle x:Name='l' Height='2' Margin='14,0,14,3' VerticalAlignment='Bottom' Opacity='0' IsHitTestVisible='False'><Rectangle.Fill><LinearGradientBrush EndPoint='1,0'><GradientStop Color='#0022E6FF' Offset='0'/><GradientStop Color='#FF22E6FF' Offset='.5'/><GradientStop Color='#0022E6FF' Offset='1'/></LinearGradientBrush></Rectangle.Fill></Rectangle>
<ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='12,0,24,0' VerticalAlignment='Center'/>
<Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False'><Grid Margin='0,4,10,10'><Grid x:Name='p'><Border Margin='0' Opacity='0.22' CornerRadius='18' Background='#F2101B2C'/><Border Margin='2' Opacity='0.3' CornerRadius='16' Background='#F2101B2C'/><Border Margin='4' Opacity='0.45' CornerRadius='14' Background='#F2101B2C'/><Border Margin='6' Opacity='1' CornerRadius='12' Background='#F2101B2C'/></Grid><ScrollViewer Margin='8,10' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Grid></Popup></Grid>
<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='l' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ListBoxItem'><Setter Property='Foreground' Value='White'/><Setter Property='Margin' Value='0,0,0,2'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Grid Background='Transparent'><Border Margin='4' CornerRadius='12' Background='#8C24506A'/><Grid x:Name='b' Opacity='0'><Border Margin='0' Opacity='0.22' CornerRadius='16' Background='#FF7A2A5E'/><Border Margin='2' Opacity='0.3' CornerRadius='14' Background='#FF7A2A5E'/><Border Margin='4' Opacity='0.45' CornerRadius='12' Background='#FF7A2A5E'/><Border Margin='6' Opacity='1' CornerRadius='10' Background='#FF7A2A5E'/></Grid><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#6022E6FF' Offset='0'/><GradientStop Color='#0022E6FF' Offset='1'/></RadialGradientBrush></Border.Background></Border><ContentPresenter Margin='14,10,12,10'/></Grid>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Opacity' Value='1'/><Setter Property='Foreground' Value='White'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Slider'><Setter Property='Height' Value='32'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Grid Background='Transparent'><Border Height='6' CornerRadius='3' Background='#4A7FC8E8' VerticalAlignment='Center'/><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'><Border Height='6' CornerRadius='3' Background='#22E6FF' VerticalAlignment='Center'/></Grid></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Width='20' Height='20' Fill='#FF3DA8'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ToolTip'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='HasDropShadow' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'><Grid><Grid x:Name='b'><Border Margin='0' Opacity='0.22' CornerRadius='14' Background='#F2101B2C'/><Border Margin='2' Opacity='0.3' CornerRadius='12' Background='#F2101B2C'/><Border Margin='4' Opacity='0.45' CornerRadius='10' Background='#F2101B2C'/><Border Margin='6' Opacity='1' CornerRadius='8' Background='#F2101B2C'/></Grid><ContentPresenter Margin='14,10'><ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='TextWrapping' Value='Wrap'/><Setter Property='MaxWidth' Value='380'/></Style></ContentPresenter.Resources></ContentPresenter></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ContextMenu'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='HasDropShadow' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'><Grid Margin='0,4,10,10'><Grid x:Name='p'><Border Margin='0' Opacity='0.22' CornerRadius='18' Background='#F2101B2C'/><Border Margin='2' Opacity='0.3' CornerRadius='16' Background='#F2101B2C'/><Border Margin='4' Opacity='0.45' CornerRadius='14' Background='#F2101B2C'/><Border Margin='6' Opacity='1' CornerRadius='12' Background='#F2101B2C'/></Grid><ScrollViewer Margin='8,10' MaxHeight='420'><ItemsPresenter/></ScrollViewer></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='MenuItem'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'><Grid Background='Transparent'><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#B0FF3DA8' Offset='0'/><GradientStop Color='#00FF3DA8' Offset='1'/></RadialGradientBrush></Border.Background></Border><ContentPresenter ContentSource='Header' Margin='16,8'/></Grid>
<ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/><Setter Property='Foreground' Value='White'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Grid Background='Transparent'><Border Background='#607FC8E8' CornerRadius='2' Margin='3,4,1,4'/></Grid></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
        // Окна NeoRing: ни рамок, ни прямоугольников. Формы мягкие, края растворяются, наведение светится.
        public static ResourceDictionary Skin() { return (ResourceDictionary)Hue.Parse(Theme); }
        public const string Glyphs = "\uE774\uE8B7\uEC4F\uE893\uE722\uE77F\uE767\uE70B\uE72E\uE7FC\uE715\uE8BD\uE8EF\uE943\uE713\uE80F\uE734\uE714\uE896\uE7F4\uE7E8\uE8EA\uE719\uE91B\uE721\uE716\uE70F\uE787\uEB51\uE897\uE8F1\uE968\uE720";
        readonly TextBlock how = new TextBlock { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 12, 20, 0), LineHeight = 21 };
        void Explain() { how.Text = (byWheel.IsChecked == true ? "Зажмите колёсико мыши" : "Подержите правую кнопку мыши") + ", ведите к сектору и отпустите. Или отпустите на месте и щёлкните по нужному сектору."; }
        class Row { public ComboBox Glyph, Type; public TextBox Name, Target; public Button Browse; }
        readonly List<Row> rows = new List<Row>();
        readonly Ring preview = new Ring { Width = 350, Height = 350 };
        readonly CheckBox byWheel = new CheckBox { Content = "колёсиком", ToolTip = "Если выключить, колёсико работает в программах как обычно, а кольцо открывает правая кнопка", Margin = new Thickness(0, 4, 0, 0) };
        readonly CheckBox byRight = new CheckBox { Content = "правой кнопкой", ToolTip = "Подержите правую кнопку полсекунды, не двигая мышь. Короткий щелчок работает как обычно", Margin = new Thickness(0, 4, 0, 0) };
        readonly CheckBox instant = new CheckBox { Content = "Колёсиком сразу по щелчку, без удержания", ToolTip = "Обычный щелчок колёсиком в программах перестанет работать", Margin = new Thickness(0, 2, 0, 4) };
        readonly CheckBox auto = new CheckBox { Content = "Запускать вместе с Windows", Margin = new Thickness(0, 0, 0, 4) };
        readonly ComboBox lines = new ComboBox { Width = 132, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Линии к рабочим областям" }, colors = new ComboBox { Width = 132, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Цветовая гамма программы" };
        const string Swatch = @"<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><StackPanel Orientation='Horizontal'><Ellipse Width='13' Height='13' Fill='{Binding One}'/><Ellipse Width='13' Height='13' Margin='-4,0,8,0' Fill='{Binding Two}'/><TextBlock Text='{Binding Name}'/></StackPanel></DataTemplate>";
        readonly TextBlock msg = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        readonly TextBlock tip = Plate(new TextBlock { FontSize = 12, Text = "Щёлкните по строке, чтобы изменить её", VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left });
        readonly StackPanel left = new StackPanel { Width = 350, Margin = new Thickness(0, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
        Row edit; // строка, у которой сейчас показано поле «что открыть»
        bool filling;

        // Рядом с кольцом образец не нужен: изменения видно на самом кольце.
        protected override void Narrow(double max) { bool slim = max < 850; left.Visibility = slim ? Visibility.Collapsed : Visibility.Visible; Width = slim ? 464 : 838; }
        public Settings() : base("Настройки NeoRing", false)
        {
            SizeToContent = SizeToContent.Height; Width = 838;
            var grid = new Grid(); var one = new Grid { Height = 32, Width = 392, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) }; one.Children.Add(tip);
            foreach (double w in new double[] { 58, 154, 188 }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            for (int i = 0; i < Config.Count; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                var r = new Row { Glyph = new ComboBox { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16 }, Type = new ComboBox(), Name = new TextBox { MaxLength = 30 }, Target = new TextBox(), Browse = new Button { Content = "…", Padding = new Thickness(0), ToolTip = "Выбрать программу" } };
                foreach (char g in Glyphs) r.Glyph.Items.Add(g.ToString());
                foreach (var t in Config.Types) r.Type.Items.Add(t[1]);
                Put(grid, r.Glyph, i, 0); Put(grid, r.Name, i, 1); Put(grid, r.Type, i, 2); r.Target.Margin = new Thickness(0, 0, 40, 0); r.Browse.Width = 32; r.Browse.HorizontalAlignment = HorizontalAlignment.Right; one.Children.Add(r.Target); one.Children.Add(r.Browse);
                r.Glyph.Height = r.Name.Height = r.Type.Height = 25; r.Glyph.ToolTip = "Значок"; r.Name.ToolTip = "Название"; r.Type.ToolTip = "Что делает"; r.Target.ToolTip = "Программа, папка или сайт";
                Row row = r;
                r.Glyph.SelectionChanged += delegate { Refresh(row); };
                r.Type.SelectionChanged += delegate { Refresh(row); };
                foreach (UIElement el in new UIElement[] { r.Glyph, r.Name, r.Type, r.Target, r.Browse })
                { el.MouseEnter += delegate { Highlight(row); }; el.GotKeyboardFocus += delegate { edit = row; Highlight(row); }; }
                r.Browse.Click += delegate
                {
                    var d = new OpenFileDialog { Title = "Что открывать?", Filter = "Программы и ярлыки|*.exe;*.lnk;*.url;*.bat|Все файлы|*.*", DereferenceLinks = false };
                    if (d.ShowDialog(this) != true) return;
                    row.Target.Text = "\"" + d.FileName + "\"";
                    if (row.Name.Text.Length == 0) row.Name.Text = Path.GetFileNameWithoutExtension(d.FileName);
                };
                rows.Add(r);
            }
            var save = new Button { Content = "Сохранить", Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), Foreground = Brushes.White, Margin = new Thickness(10, 0, 0, 0), IsDefault = true };
            var reset = new Button { Content = "Исходные", ToolTip = "Вернуть исходные кнопки" };
            save.Click += delegate { Save(); };
            reset.Click += delegate { Fill(Config.Defaults()); Say("Подставлены. Сохраните.", false); };
            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) }; msg.FontSize = 12;
            DockPanel.SetDock(save, Dock.Right); DockPanel.SetDock(reset, Dock.Right);
            foot.Children.Add(save); foot.Children.Add(reset); foot.Children.Add(Plate(msg)); msg.HorizontalAlignment = HorizontalAlignment.Left;

            var right = new StackPanel { Width = 392 };
            right.Children.Add(grid); right.Children.Add(one);
            var ways = new StackPanel { Orientation = Orientation.Horizontal }; ways.Children.Add(Plate(new TextBlock { Text = "Открывать", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) })); ways.Children.Add(byWheel); byRight.Margin = new Thickness(12, 4, 0, 0); ways.Children.Add(byRight); right.Children.Add(ways); System.Windows.Automation.AutomationProperties.SetName(byWheel, "Открывать колёсиком мыши"); System.Windows.Automation.AutomationProperties.SetName(byRight, "Открывать удержанием правой кнопки"); right.Children.Add(instant); foreach (var t in Config.LineTypes) lines.Items.Add(t[1]);
            colors.ItemTemplate = (DataTemplate)Hue.Parse(Swatch); foreach (Scheme s in Hue.All) colors.Items.Add(s); System.Windows.Automation.AutomationProperties.SetName(colors, "Цветовая гамма"); System.Windows.Automation.AutomationProperties.SetName(lines, "Линии к рабочим областям");
            var pair = new DockPanel(); DockPanel.SetDock(lines, Dock.Right); DockPanel.SetDock(colors, Dock.Left); Func<string, Dock, TextBlock> word = (x, at) => { var b = Plate(new TextBlock { Text = x, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }); DockPanel.SetDock(b, at); return b; };
            pair.Children.Add(word("Цвета", Dock.Left)); pair.Children.Add(colors); pair.Children.Add(lines); pair.Children.Add(word("Линии", Dock.Right)); pair.Children.Add(new Border());
            var keep = new Button { Content = "Папка памяти ▾", Height = 28, Padding = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Где лежат снимки и промты общей памяти" };
            keep.Click += delegate { MemoryStore.Menu(this, keep, Say); }; var line = new DockPanel(); DockPanel.SetDock(keep, Dock.Right); line.Children.Add(keep); line.Children.Add(auto); right.Children.Add(line); right.Children.Add(pair); right.Children.Add(foot);
            left.Children.Add(preview);
            left.Children.Add(Plate(how));
            var root = new StackPanel { Orientation = Orientation.Horizontal };
            root.Children.Add(left); root.Children.Add(right);
            Body = root;

            instant.IsChecked = Config.Instant; byRight.IsChecked = Config.Right; auto.IsChecked = Config.AutoStart; lines.SelectedIndex = Array.FindIndex(Config.LineTypes, t => t[0] == Config.Lines); colors.SelectedItem = Hue.Find(Config.Colors);
            byWheel.IsChecked = Config.Wheel || !Config.Right; instant.IsEnabled = byWheel.IsChecked == true;
            // Выключить оба способа нельзя: иначе кольцо нечем открыть.
            byWheel.Click += delegate { Say("", false); instant.IsEnabled = byWheel.IsChecked == true; if (byWheel.IsChecked != true && byRight.IsChecked != true) { byRight.IsChecked = true; Say("Кольцо будет открывать правая кнопка.", false); } Explain(); };
            byRight.Click += delegate { Say("", false); if (byWheel.IsChecked != true && byRight.IsChecked != true) { byWheel.IsChecked = instant.IsEnabled = true; Say("Кольцо будет открывать колёсико.", false); } Explain(); };
            Explain();
            Fill(Config.Items);
            preview.Open();
            Closed += delegate { preview.Animate(false); };
        }
        static void Put(Grid g, FrameworkElement e, int r, int c) { Grid.SetRow(e, r); Grid.SetColumn(e, c); e.Margin = new Thickness(0, 0, 8, 0); g.Children.Add(e); }
        void Say(string s, bool bad) { msg.Text = s; msg.Foreground = new SolidColorBrush(bad ? Hue.Rgb(0xFF, 0x7A, 0xC2) : Hue.Rgb(0x22, 0xE6, 0xFF)); }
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
            if (r.Type.IsKeyboardFocusWithin) edit = r;
            preview.Items = Config.Visible(Read());
            Highlight(r);
        }
        void Highlight(Row r)
        {
            // Поле не зависит от наведения: иначе по пути к нему мышь переключала бы строки.
            bool run = edit != null && Config.Types[edit.Type.SelectedIndex][0] == "run";
            foreach (Row x in rows) x.Target.Visibility = x.Browse.Visibility = run && x == edit ? Visibility.Visible : Visibility.Collapsed;
            tip.Visibility = run ? Visibility.Collapsed : Visibility.Visible;
            var all = Read(); int i = rows.IndexOf(r);
            preview.Sel = all[i].Type == "none" ? -1 : all.Take(i).Count(x => x.Type != "none");
            preview.InvalidateVisual();
        }
        void Save()
        {
            var list = Read();
            if (Config.Visible(list).Count < 3) { Say("Оставьте хотя бы три сектора.", true); return; }
            int bad = list.FindIndex(x => x.Type == "run" && x.Target.Length == 0);
            if (bad >= 0) { edit = rows[bad]; Highlight(edit); Say("Укажите, что открывать.", true); rows[bad].Target.Focus(); return; }
            try
            {
                Config.Items = list; Config.Instant = instant.IsChecked == true; Config.Right = byRight.IsChecked == true; Config.Wheel = byWheel.IsChecked == true; App.Hint(); Config.Lines = Config.LineTypes[lines.SelectedIndex][0]; Config.Colors = ((Scheme)colors.SelectedItem).Id;
                Config.Save(); App.RefreshRing();
                if (Config.AutoStart != (auto.IsChecked == true)) Config.AutoStart = auto.IsChecked == true;
                Say("Сохранено.", false);
                // Окна уже нарисованы прежними цветами, поэтому новые появляются после перезапуска.
                if (Config.Colors != Hue.Now.Id && App.Running) { if (Confirm(this, "Чтобы перекрасить всё, NeoRing перезапустится. Открытые окна закроются, а работа ИИ, которая сейчас идёт, прервётся.", "Перекрасить")) App.Reload(); else Say("Цвета сменятся при следующем запуске.", false); }
            }
            catch (Exception ex) { Say("Не удалось сохранить: " + ex.Message, true); }
        }
    }

    static class App
    {
        static string Tip { get { return Config.Wheel || !Config.Right ? "NeoRing: зажмите колёсико мыши" : "NeoRing: подержите правую кнопку мыши"; } }
        public static void Hint() { if (tray != null) tray.Text = Tip; }
        static WF.NotifyIcon tray; static Settings settings; static Life life; static Guide guide; static MemoryWindow memory; static ServerWindow server; static VoiceWindow voice; static Application app; static Overlay overlay;

        public static bool RingOpen { get { return overlay != null && overlay.IsOpen; } }
        // Впереди сейчас появится чужое окно, например терминал: кольцо не должно его закрывать.
        public static void CloseRing() { if (!RingOpen) return; if (overlay.Dispatcher.CheckAccess()) overlay.Leave(null); else overlay.Dispatcher.BeginInvoke(new Action(CloseRing)); }
        // Сначала кольцо исчезает, потом действие: снимку экрана и чужим программам оно мешает.
        public static void Clear(Action a) { if (RingOpen) overlay.Leave(delegate { try { a(); } catch (Exception ex) { Notify("Не получилось", ex.Message); } }); else a(); }
        public static void Beside(Action a) { if (overlay != null) overlay.Beside(a); else a(); }
        public static void RefreshRing() { if (overlay != null) overlay.Refresh(); }

        public static void Notify(string title, string text)
        {
            if (app != null) app.Dispatcher.BeginInvoke(new Action(delegate { if (tray != null) tray.ShowBalloonTip(5000, title, string.IsNullOrEmpty(text) ? " " : text, WF.ToolTipIcon.None); }));
        }
        public static void ShowSettings()
        {
            if (settings == null) { settings = new Settings(); settings.Closed += delegate { settings = null; }; settings.Show(); }
            else settings.Arrange();
            settings.Wake();
        }
        public static void ShowBrowser() { BrowserWindow w = BrowserWindow.Waiting1; if (w == null) NewBrowser(); else w.Front(); } // каждое нажатие — новое окно, пустая строка бывает одна
        public static BrowserWindow NewBrowser(string url = null, BrowserWindow from = null) { var w = new BrowserWindow { opener = from }; w.Show(); w.Wake(); if (url != null) w.Go(url); return w; }
        static CameraWindow camera, webcam; static TemplatesWindow templates;
        public static void ShowWebcam() { if (webcam == null) { webcam = new CameraWindow(true); webcam.Closed += delegate { webcam = null; }; webcam.Show(); } webcam.Wake(); }
        public static void ShowCamera()
        {
            if (camera == null) { camera = new CameraWindow(); camera.Closed += delegate { camera = null; }; camera.Show(); }
            camera.Wake();
        }
        static GrokWindow grok; static TunerWindow tuner;
        public static void ShowSessions() { OpenSession(null, null, null); }
        // kit: чьи сессии, null: те, что смотрели последними; from: новая сессия из рабочей области; id: открыть эту сессию.
        public static void OpenSession(Kit kit, Space from, string id)
        {
            if (grok == null) { grok = new GrokWindow(); grok.Closed += delegate { grok = null; }; grok.Show(); }
            if (kit != null) grok.Use(kit); grok.Wake(); if (from != null) grok.Begin(from); else if (id != null) grok.Open(id);
        }
        // Claude или Grok закончил работу или ждёт разрешения. Если его окно и так перед глазами, не отвлекаем.
        public static void SessionDone(Kit kit, string id, string title, string text)
        {
            if (app != null) app.Dispatcher.BeginInvoke(new Action(delegate { if (grok == null || !grok.IsActive) Notify(kit.Name + ": " + title, text); }));
        }
        public static void ShowTuner()
        {
            if (tuner == null) { tuner = new TunerWindow(); tuner.Closed += delegate { tuner = null; }; tuner.Show(); }
            tuner.Wake();
        }
        static MoneyWindow money; static DoWindow act;
        public static void ShowMoney() { if (money == null) { money = new MoneyWindow(); money.Closed += delegate { money = null; }; money.Show(); } money.Wake(); }
        // Окно «Выполнить действия» для шаблона: не показывается, пока нечего спросить.
        public static DoWindow Acting(Doer j) { if (act != null && act.Working) throw new Exception("В «Выполнить действия» ещё идёт другая просьба"); if (act == null) { act = new DoWindow(); act.Closed += delegate { act = null; }; } act.Quiet = true; act.Take(j); return act; }
        public static void ShowAct() { if (act == null) { act = new DoWindow(); act.Closed += delegate { act = null; }; act.Show(); } act.Wake(); }
        static RemindWindow reminders;
        public static void ShowReminders(string text)
        {
            if (reminders == null) { reminders = new RemindWindow(); reminders.Closed += delegate { reminders = null; }; reminders.Show(); }
            reminders.Wake(); if (text != null) reminders.Suggest(text);
        }
        public static void ShowTemplates()
        {
            if (templates == null) { templates = new TemplatesWindow(); templates.Closed += delegate { templates = null; }; templates.Show(); }
            templates.Wake();
        }
        // Сессия сервера закончила работу или ждёт разрешения.
        public static void ServerDone(ServerJob j, string text)
        {
            text = System.Text.RegularExpressions.Regex.Replace(text ?? "", @"\s+", " ").Trim(); if (server == null || !server.IsActive) Notify("Сервер: " + j.Title, text.Length > 200 ? text.Substring(0, 200) + "…" : text);
        }
        // Открыть этот сервер, а если указан сервис, сразу показать его состояние.
        public static void OpenServer(string id, Service s) { ShowServer(); server.Choose(id, s); }
        public static void ShowServer()
        {
            if (server == null) { server = new ServerWindow(); server.Closed += delegate { server = null; }; server.Show(); }
            server.Wake();
        }
        public static void ShowMemory()
        {
            if (memory == null) { memory = new MemoryWindow(); memory.Closed += delegate { memory = null; }; memory.Show(); }
            memory.Wake();
        }
        public static void ShowVoice()
        {
            if (voice != null) { voice.Wake(); voice.Listen(); return; }
            var w = voice = new VoiceWindow(); w.Closed += delegate { if (voice == w) voice = null; };
            w.Show(); w.Wake();
        }
        public static void NewSpace() { if (overlay != null) overlay.NewSpace(); }
        static CodeWindow code;
        public static void ShowCode()
        {
            if (code == null) { code = new CodeWindow(); code.Closed += delegate { code = null; }; code.Show(); }
            code.Wake();
        }
        // Закрыться и запустить другую версию: пробную или прежнюю.
        static bool? swap; static bool again;
        public static bool Running { get { return tray != null; } }
        public static void Reload() { again = true; app.Shutdown(); }
        public static void Restart(bool back) { swap = back; app.Shutdown(); }
        // Чат рабочей области: у каждой своё окно.
        static readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>();
        public static void EditSpace(string id) { if (overlay != null) overlay.EditSpace(id); }
        public static void ShowRoom(Space s, string note = null)
        {
            Room w; if (!rooms.TryGetValue(s.Id, out w)) { w = rooms[s.Id] = new Room(s); w.Closed += delegate { rooms.Remove(s.Id); }; w.Show(); }
            w.Wake(); if (note != null) w.OpenNote(note);
        }
        // Область изменили (s) или удалили (null).
        public static void RoomChanged(string id, Space s) { Room w; if (rooms.TryGetValue(id, out w)) { if (s != null) w.Update(s); else w.Close(); } }
        public static void ShowGuide()
        {
            if (guide == null) { guide = new Guide(); guide.Closed += delegate { guide = null; }; guide.Show(); }
            guide.Wake();
        }
        public static void ShowLife(bool ai)
        {
            if (life == null) { life = new Life(ai); life.Closed += delegate { life = null; }; life.Show(); }
            else life.SetMode(ai);
            life.Wake();
        }
        // Промт или снимок из общей памяти сразу уходит выбранному ИИ.
        public static void AskAi(string q, byte[] jpg) { ShowLife(true); life.Give(q, jpg); }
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
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false); AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false); // длинные пути папок
            Web.Prepare(); bool first = !Config.Load();
            if (args.Length == 2 && args[0].StartsWith("--shot")) // снимок окна настроек в PNG, для проверки вёрстки
            {
                Window w = args[0] == "--shot" ? (Window)new Settings() : args[0] == "--shot-browser" ? (Window)new BrowserWindow() : args[0] == "--shot-guide" ? (Window)new Guide() : args[0] == "--shot-space" ? (Window)new SpaceEditor(new Space()) : new Life(args[0] == "--shot-life");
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
                overlay = new Overlay();
                var mouse = new MouseHook(overlay);
                tray = new WF.NotifyIcon { Text = Tip, Icon = System.Drawing.Icon.ExtractAssociatedIcon(Config.Exe), Visible = true };
                var menu = new WF.ContextMenuStrip { Renderer = new NeoMenu() };
                menu.Items.Add("Заметки", null, delegate { ShowLife(false); });
                menu.Items.Add("Создать рабочую область", null, delegate { overlay.NewSpace(); });
                menu.Items.Add("Улучшить жизнь", null, delegate { ShowLife(true); });
                menu.Items.Add("Изменить NeoRing", null, delegate { ShowCode(); });
                menu.Items.Add("Напоминания", null, delegate { ShowReminders(null); });
                menu.Items.Add("Сессии Claude Code, Grok и Cursor", null, delegate { ShowSessions(); });
                menu.Items.Add("Выполнить действия", null, delegate { ShowAct(); });
                menu.Items.Add("Сбережения", null, delegate { ShowMoney(); });
                menu.Items.Add("Гитарный тюнер", null, delegate { ShowTuner(); });
                menu.Items.Add("Шаблоны действий", null, delegate { ShowTemplates(); });
                menu.Items.Add("Сделать фото", null, delegate { ShowCamera(); });
                menu.Items.Add("ВебКамера", null, delegate { ShowWebcam(); });
                menu.Items.Add("Настройки", null, delegate { ShowSettings(); });
                var on = new WF.ToolStripMenuItem("Включено") { Checked = true, CheckOnClick = true };
                on.CheckedChanged += delegate { mouse.Enabled = on.Checked; };
                menu.Items.Add(on);
                menu.Items.Add("Выход", null, delegate { app.Shutdown(); });
                tray.ContextMenuStrip = menu;
                tray.DoubleClick += delegate { ShowSettings(); };
                var wait = ThreadPool.RegisterWaitForSingleObject(signal, delegate { app.Dispatcher.BeginInvoke(new Action(ShowSettings)); }, null, -1, false);
                if (first)
                {
                    try { Config.Save(); } catch (Exception ex) { Notify("Настройки не сохраняются", ex.Message); }
                    ShowSettings();
                }
                RemindCard.Watch(); GrokPipe.Serve();
                if (args.Contains("--settings")) app.Dispatcher.BeginInvoke(new Action(ShowSettings));
                if (args.Contains("--code")) app.Dispatcher.BeginInvoke(new Action(ShowCode));
                app.Run();
                mouse.Stop(); wait.Unregister(null);
                tray.Visible = false; tray.Dispose();
            }
            if (again) using (Process.Start(new ProcessStartInfo(Config.Exe, "--settings") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Config.Exe) })) { }
            if (swap.HasValue) Repo.Swap(swap.Value); // только теперь: новая версия должна увидеть, что прежняя закрылась
        }
    }
}
