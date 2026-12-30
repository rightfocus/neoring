// Консоль внутри NeoRing: вкладки с PowerShell и другими и свой список команд. Сам экран консоли живёт в Term.cs. Команды лежат в Commands.json рядом с программой.
// В чужое окно консоли команду печатает отдельный запуск NeoRing (--type): он на миг подключается к выбранной консоли, поэтому окно консоли не нужно выводить вперёд, а его закрытие не заденет саму программу.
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
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    class ShellCmd { public string Id = "", Name = "", Text = ""; }

    static class CmdStore
    {
        public const int Most = 8000, Many = 500; static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Commands.json"); static List<ShellCmd> all; static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        // Для начала: команды, которые только показывают и работают в любой консоли Windows.
        static List<ShellCmd> First { get { return new[] { new[] { "Мой адрес в сети", "ipconfig" }, new[] { "Проверить интернет", "ping 1.1.1.1" }, new[] { "Сведения о компьютере", "systeminfo" }, new[] { "Какие программы запущены", "tasklist" } }.Select(x => new ShellCmd { Id = Guid.NewGuid().ToString("N"), Name = x[0], Text = x[1] }).ToList(); } }
        public static List<ShellCmd> All
        {
            get
            {
                if (all != null) return all; if (!File.Exists(FilePath)) return all = First; List<ShellCmd> l;
                try { l = Json.Deserialize<List<ShellCmd>>(File.ReadAllText(FilePath, Encoding.UTF8)); } catch (Exception ex) { throw new Exception("Список команд не прочитался, файл Commands.json не тронут: " + ex.Message); }
                if (l == null || l.Any(c => c == null || string.IsNullOrEmpty(c.Id) || c.Text == null)) throw new Exception("Список команд повреждён, файл Commands.json не тронут"); foreach (ShellCmd c in l) c.Name = c.Name ?? ""; return all = l;
            }
        }
        static void Save(List<ShellCmd> l) { string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, Json.Serialize(l), new UTF8Encoding(false)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); all = l; }
        public static void Put(string id, string name, string text)
        {
            text = text.Trim(); name = name.Trim(); if (text.Length == 0) throw new Exception("Напишите команду"); if (text.Length > Most) throw new Exception("Команда слишком длинная"); var l = All.ToList(); int i = l.FindIndex(c => c.Id == id);
            if (l.Any(c => c.Id != id && c.Text == text && c.Name == name)) throw new Exception("Такая команда уже есть"); if (i < 0 && l.Count >= Many) throw new Exception("В списке уже " + Many + " команд"); var x = new ShellCmd { Id = i < 0 ? Guid.NewGuid().ToString("N") : id, Name = name, Text = text }; if (i < 0) l.Insert(0, x); else l[i] = x; Save(l);
        }
        public static void Remove(string id) { Save(All.Where(c => c.Id != id).ToList()); }
        public static List<ShellCmd> Find(string q) { string[] w = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); return All.Where(c => w.All(p => (c.Name + "\n" + c.Text).IndexOf(p, StringComparison.CurrentCultureIgnoreCase) >= 0)).ToList(); }
    }

    class ShellKind { public string Name, Exe, Args = ""; }
    class ShellRow { public int Pid; public DateTime At; public string Name; public override string ToString() { return Name; } }

    static class Shells
    {
        public const string Key = "--type";
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern bool FreeConsole();
        [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(IntPtr h, bool add);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool WriteConsoleInput(IntPtr h, KEY[] k, int n, out int done);
        [StructLayout(LayoutKind.Explicit, CharSet = CharSet.Unicode, Size = 20)] struct KEY { [FieldOffset(0)] public ushort Type; [FieldOffset(4)] public int Down; [FieldOffset(8)] public ushort Repeat; [FieldOffset(10)] public ushort Vk; [FieldOffset(12)] public ushort Scan; [FieldOffset(14)] public char Char; [FieldOffset(16)] public uint State; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PROC { public int Size, Usage, Pid; public IntPtr Heap; public int Module, Threads, Parent, Pri, Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe; }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref PROC p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref PROC p);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        delegate bool Each(IntPtr h, IntPtr x); [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

        static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "powershell.exe", "PowerShell" }, { "pwsh.exe", "PowerShell 7" }, { "cmd.exe", "Командная строка" }, { "bash.exe", "Bash" }, { "wsl.exe", "Linux (WSL)" } };
        // Какие консоли есть на этом компьютере.
        public static List<ShellKind> Kinds
        {
            get
            {
                string sys = Environment.SystemDirectory, pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); var l = new List<ShellKind> { new ShellKind { Name = "PowerShell", Exe = Path.Combine(sys, @"WindowsPowerShell\v1.0\powershell.exe"), Args = "-NoLogo" }, new ShellKind { Name = "PowerShell 7", Exe = Path.Combine(pf, @"PowerShell\7\pwsh.exe"), Args = "-NoLogo" }, new ShellKind { Name = "Командная строка", Exe = Path.Combine(sys, "cmd.exe") } };
                l.Add(new ShellKind { Name = "Git Bash", Exe = new[] { Path.Combine(pf, @"Git\bin\bash.exe"), Path.Combine(home, @"Programs\Git\bin\bash.exe") }.FirstOrDefault(File.Exists) ?? "", Args = "--login -i" });
                try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss")) if (k != null && k.SubKeyCount > 0) l.Add(new ShellKind { Name = "Linux (WSL)", Exe = Path.Combine(sys, "wsl.exe"), Args = "~" }); } catch (Exception) { } // нет доступа к списку Linux: просто не предлагаем
                return l.Where(k => File.Exists(k.Exe)).ToList();
            }
        }
        static DateTime Began(int pid) { try { using (Process p = Process.GetProcessById(pid)) return p.StartTime; } catch (Exception) { return DateTime.MinValue; } } // уже закрылась или запущена от администратора
        // Открытые консоли вне NeoRing: вкладки Windows Terminal и отдельные окна. Скрытые консоли других программ сюда не попадают.
        public static List<ShellRow> List()
        {
            var all = new Dictionary<int, PROC>(); IntPtr s = CreateToolhelp32Snapshot(2, 0); if (s == new IntPtr(-1)) return new List<ShellRow>(); try { var p = new PROC { Size = Marshal.SizeOf(typeof(PROC)) }; for (bool ok = Process32FirstW(s, ref p); ok; ok = Process32NextW(s, ref p)) all[p.Pid] = p; } finally { CloseHandle(s); }
            var own = new HashSet<int>(); EnumWindows(delegate(IntPtr h, IntPtr x) { if (!IsWindowVisible(h)) return true; var c = new StringBuilder(64); Native.GetClassName(h, c, 64); uint pid; if (c.ToString() == "ConsoleWindowClass" && Native.GetWindowThreadProcessId(h, out pid) != 0) own.Add((int)pid); return true; }, IntPtr.Zero);
            var l = new List<ShellRow>(); foreach (PROC p in all.Values)
            {
                if (!Names.ContainsKey(p.Exe)) continue; PROC up; bool tab = all.TryGetValue(p.Parent, out up) && up.Exe.Equals("WindowsTerminal.exe", StringComparison.OrdinalIgnoreCase);
                if (!tab && !own.Contains(p.Pid)) continue; DateTime at = Began(p.Pid); l.Add(new ShellRow { Pid = p.Pid, At = at, Name = Names[p.Exe] + (at == DateTime.MinValue ? " · от администратора" : " · " + at.ToString("HH:mm:ss")) });
            }
            return l.OrderByDescending(r => r.At).ToList();
        }
        // Одна строка без управляющих знаков: иначе вставка могла бы сама нажать что-нибудь лишнее.
        static IEnumerable<string> Lines(string s) { return s.Replace("\r\n", "\n").Split('\r', '\n').Select(x => new string(x.Select(c => c == '\t' ? ' ' : c).Where(c => !char.IsControl(c)).ToArray())).Where(x => x.Trim().Length > 0); }
        public static bool Single(string s) { return Lines(s).Count() < 2; }
        public static string Body(string text, bool enter) { var l = Lines(text).ToList(); if (l.Count == 0) throw new Exception("Напишите команду"); if (!enter && l.Count > 1) throw new Exception("В команде несколько строк, такую можно только отправить"); return string.Join("\r", l) + (enter ? "\r" : ""); }
        // Запущено ли что-нибудь внутри этой консоли. Служебный conhost не считается.
        public static bool Inside(int pid) { bool yes = false; IntPtr s = CreateToolhelp32Snapshot(2, 0); if (s == new IntPtr(-1)) return false; try { var p = new PROC { Size = Marshal.SizeOf(typeof(PROC)) }; for (bool ok = Process32FirstW(s, ref p); ok && !yes; ok = Process32NextW(s, ref p)) yes = p.Parent == pid && !p.Exe.Equals("conhost.exe", StringComparison.OrdinalIgnoreCase); } finally { CloseHandle(s); } return yes; }
        public static void Send(ShellRow r, string text, bool enter)
        {
            string body = Body(text, enter); if (r.At == DateTime.MinValue) throw new Exception("Эта консоль открыта от администратора, NeoRing в неё писать не может"); if (Began(r.Pid) != r.At) throw new Exception("Эта консоль уже закрыта, выберите другую");
            var si = new ProcessStartInfo(Config.Exe, Key + " " + r.Pid) { UseShellExecute = false, RedirectStandardInput = true };
            using (Process p = Process.Start(si))
            {
                byte[] b = Encoding.UTF8.GetBytes(body); p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.Close(); if (!p.WaitForExit(15000)) { try { p.Kill(); } catch (Exception) { } throw new Exception("Консоль не отвечает. Возможно, в ней выделен текст: нажмите в ней Esc"); }
                if (p.ExitCode == 5) throw new Exception("Windows не разрешила писать в эту консоль: возможно, она открыта от администратора"); if (p.ExitCode != 0) throw new Exception("Консоль не приняла команду, код " + p.ExitCode);
            }
        }
        // Работает в отдельном запуске: 0 получилось, иначе код ошибки Windows.
        public static int Type(string who)
        {
            int pid; if (!int.TryParse(who, out pid)) return 87; string text; using (var r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false))) text = r.ReadToEnd(); SetConsoleCtrlHandler(IntPtr.Zero, true); FreeConsole();
            int bad = 0; for (int i = 0; ; i++) { if (AttachConsole(pid)) break; bad = Marshal.GetLastWin32Error(); if (bad == 5 || i == 30) return bad == 0 ? 1 : bad; System.Threading.Thread.Sleep(100); } // только что открытая консоль готова не сразу
            IntPtr h = CreateFile("CONIN$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h == new IntPtr(-1)) { bad = Marshal.GetLastWin32Error(); FreeConsole(); return bad == 0 ? 1 : bad; }
            try
            {
                var l = new List<KEY>(); foreach (char c in text) foreach (int down in new[] { 1, 0 }) l.Add(new KEY { Type = 1, Down = down, Repeat = 1, Char = c, Vk = (ushort)(c == '\r' ? 13 : 0), Scan = (ushort)(c == '\r' ? 28 : 0) });
                for (int i = 0; i < l.Count;) { KEY[] part = l.Skip(i).Take(400).ToArray(); int n; if (!WriteConsoleInput(h, part, part.Length, out n) || n == 0) { bad = Marshal.GetLastWin32Error(); return bad == 0 ? 1 : bad; } i += n; }
                return 0;
            }
            finally { CloseHandle(h); FreeConsole(); }
        }
    }

    // Открытые консоли. Они живут, пока работает NeoRing: окно можно закрыть и открыть снова, а команды внутри продолжаются.
    class TermTab { public Pty Pty; public string Name; }
    static class Terms
    {
        public static readonly List<TermTab> All = new List<TermTab>(); public static TermTab Now;
        public static TermTab Open(ShellKind k, int w, int h)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name = k.Name; for (int i = 2; All.Any(t => t.Name == name); i++) name = k.Name + " " + i; var one = new TermTab { Name = name, Pty = new Pty(k.Exe, k.Args, home, w, h) }; All.Add(one); return Now = one;
        }
        public static void Drop(TermTab t) { int i = All.IndexOf(t); All.Remove(t); t.Pty.Close(); if (Now == t) Now = All.Count == 0 ? null : All[Math.Max(0, Math.Min(All.Count - 1, i))]; }
        public static bool Working { get { return All.Any(t => !t.Pty.Ended && Shells.Inside(t.Pty.Pid)); } } // в консоли что-то выполняется
        public static void End() { var l = All.Select(t => t.Pty.Close()).Where(t => t != null).ToList(); All.Clear(); foreach (var t in l) t.Join(1500); }
    }

    class ShellWindow : NeoWindow
    {
        class Here { public override string ToString() { return "Во вкладку, которая открыта"; } }
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static readonly FontFamily Mono = new FontFamily("Consolas"); static bool folded; // folded: список команд спрятан
        readonly StackPanel list = new StackPanel(); readonly ComboBox where = new ComboBox { Height = 34, Margin = new Thickness(0, 0, 0, 8), ToolTip = "Куда отправлять команды" }; readonly WrapPanel tabs = new WrapPanel(); readonly TermView view = new TermView(); readonly DockPanel side = new DockPanel { Width = 336, Margin = new Thickness(14, 0, 0, 0) };
        readonly TextBlock none = new TextBlock { Text = "Выберите консоль выше, она откроется здесь", Foreground = Dim, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        readonly TextBox line = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = Mono, FontSize = 14, Height = double.NaN, MinHeight = 38, MaxHeight = 120, MaxLength = CmdStore.Most, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, name = new TextBox { Height = 32, MaxLength = 80, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center }, find = new TextBox { Height = 34, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) }); readonly Button save = Small("Сохранить"), drop = Small("Отмена"), pin, fold; string id; bool closed, busy, looking; readonly DispatcherTimer look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }, ends = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        public ShellWindow() : base("Консоль", true)
        {
            Width = 1040; Height = 660; MinWidth = 440; MinHeight = 380; Growable(); pin = Tool("\uE718", "Оставлять поверх программ"); pin.Click += delegate { Hold(!Pinned); }; fold = Tool("\uE8FD", "Список команд"); fold.Click += delegate { folded = side.Visibility == Visibility.Visible; if (!folded && ActualWidth < 800) Width = 1040; Sides(); };
            var p = new DockPanel(); var open = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) }; foreach (ShellKind k in Shells.Kinds) { ShellKind x = k; var b = new Button { Content = "＋ " + x.Name, Height = 32, FontSize = 13, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 6), ToolTip = "Открыть новую: " + x.Name }; b.Click += delegate { Begin(x); }; open.Children.Add(b); }
            foreach (FrameworkElement e in new FrameworkElement[] { open, tabs }) { DockPanel.SetDock(e, Dock.Top); p.Children.Add(e); } DockPanel.SetDock(status, Dock.Bottom); p.Children.Add(status); DockPanel.SetDock(side, Dock.Right); p.Children.Add(side);
            var seat = new DockPanel(); DockPanel.SetDock(view.Bar, Dock.Right); seat.Children.Add(view.Bar); var g = new Grid(); g.Children.Add(view); g.Children.Add(none); seat.Children.Add(g); p.Children.Add(seat); Body = p; view.Ask = s => Confirm(this, s, "Вставить"); view.Say = s => status.Text = s;

            Action<FrameworkElement, double> add = delegate(FrameworkElement e, double gap) { e.Margin = new Thickness(0, 0, 0, gap); DockPanel.SetDock(e, Dock.Top); side.Children.Add(e); }; AutomationProperties.SetName(where, "Куда отправлять"); add(where, 8);
            add(Field(line, "Команда. Enter отправит"), 6); var row = new WrapPanel(); var go = new Button { Content = "Отправить", Height = 34, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Напечатать в консоли и нажать Enter" }; go.Click += delegate { Give(line.Text, true); }; var put = new Button { Content = "Вставить", Height = 34, Padding = new Thickness(14, 0, 14, 0), ToolTip = "Напечатать в консоли, Enter нажмёте сами" }; put.Click += delegate { Give(line.Text, false); }; row.Children.Add(go); row.Children.Add(put); add(row, 8);
            add(Field(name, "Название, если хотите сохранить"), 0); var keep = new WrapPanel(); keep.Children.Add(save); keep.Children.Add(drop); add(keep, 12); save.Click += delegate { Save(); }; drop.Click += delegate { Edit(null); };
            add(Field(find, "Найти в сохранённых"), 8); side.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            line.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return; e.Handled = true; if (!e.IsRepeat) Give(line.Text, true); }; find.TextChanged += delegate { Fill(); };
            look.Tick += delegate { if (IsVisible) Look(); }; ends.Tick += delegate { Ends(); }; Closed += delegate { closed = true; look.Stop(); ends.Stop(); view.Show(null); }; SizeChanged += delegate { Sides(); }; Loaded += delegate { if (Terms.Now != null) view.Focus(); }; look.Start(); ends.Start(); Edit(null); Fill(); Sides(); Ends(); Tabs(); Look();
        }
        static Button Small(string s) { return new Button { Content = s, Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 6, 6, 0) }; }
        static Grid Field(TextBox b, string hint) { var g = new Grid(); var h = new TextBlock { Text = hint, IsHitTestVisible = false, Foreground = Dim }; AutomationProperties.SetName(b, hint); g.Children.Add(b); g.Children.Add(h); Hint.Follow(h, b); return g; }
        protected override bool PinShown { get { return false; } }
        void Hold(bool on) { Pinned = on; pin.Content = on ? "\uE840" : "\uE718"; string s = on ? "Окно поверх программ. Нажмите, чтобы отпустить" : "Оставлять поверх программ"; pin.ToolTip = s; AutomationProperties.SetName(pin, s); }
        // В узком окне место отдаётся самой консоли.
        void Sides() { side.Visibility = !folded && Plain(ActualWidth == 0 ? Width : ActualWidth) >= 800 ? Visibility.Visible : Visibility.Collapsed; }
        void Begin(ShellKind k) { try { Terms.Open(k, view.Cols, view.Lines); status.Text = ""; Tabs(); view.Focus(); } catch (Exception ex) { status.Text = "Не открылось: " + ex.Message; } }
        void Tabs()
        {
            tabs.Children.Clear(); view.Show(Terms.Now == null ? null : Terms.Now.Pty); view.Visibility = Terms.Now == null ? Visibility.Hidden : Visibility.Visible; if (Terms.Now == null) view.Bar.Visibility = Visibility.Hidden; none.Visibility = Terms.Now == null ? Visibility.Visible : Visibility.Collapsed;
            foreach (TermTab x in Terms.All)
            {
                TermTab t = x; bool on = t == Terms.Now; var b = new Button { Content = t.Name, Height = 30, FontSize = 13, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 0, 6), Foreground = on ? Brushes.White : Dim, Background = on ? new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)) : Calm }; AutomationProperties.SetName(b, "Вкладка: " + t.Name); b.Click += delegate { Terms.Now = t; Tabs(); view.Focus(); };
                var off = new Button { Content = "✕", Width = 26, Height = 30, FontSize = 11, Padding = new Thickness(0), Margin = new Thickness(2, 0, 10, 6), ToolTip = "Закрыть консоль" }; AutomationProperties.SetName(off, "Закрыть: " + t.Name); off.Click += delegate { if (!t.Pty.Ended && Shells.Inside(t.Pty.Pid) && !Confirm(this, "В консоли «" + t.Name + "» ещё что-то выполняется. Закрыть и остановить?", "Закрыть")) return; Terms.Drop(t); Tabs(); if (Terms.Now != null) view.Focus(); }; tabs.Children.Add(b); tabs.Children.Add(off);
            }
        }
        // Консоль закончилась сама, например после exit: вкладка убирается.
        void Ends()
        {
            var l = Terms.All.Where(t => t.Pty.Ended).ToList(); if (l.Count == 0) return; bool own = view.IsKeyboardFocused; foreach (TermTab t in l) { if (t.Pty.Code != 0) status.Text = "Консоль «" + t.Name + "» закрылась, код " + t.Pty.Code; Terms.Drop(t); } if (closed) return; Tabs(); if (own && Terms.Now != null) view.Focus();
        }
        // Отдельные окна консолей, открытые вами вне NeoRing: команду можно отправить и в них.
        async void Look()
        {
            if (looking) return; looking = true; List<ShellRow> l; try { l = await Task.Run(() => Shells.List()); } catch (Exception) { return; } finally { looking = false; } if (closed || where.IsDropDownOpen) return;
            var now = where.SelectedItem as ShellRow; var old = where.Items.OfType<ShellRow>().ToList(); if (where.Items.Count > 0 && old.Select(r => r.Pid + r.Name).SequenceEqual(l.Select(r => r.Pid + r.Name))) return;
            // Если выбранную консоль закрыли, другую сама программа не выбирает: команда не должна уйти не туда.
            ShellRow to = now != null ? l.FirstOrDefault(r => r.Pid == now.Pid && r.At == now.At) : null; bool lost = now != null && to == null, first = where.Items.Count == 0 || where.SelectedItem is Here; if (lost) status.Text = "Та консоль закрыта, выберите, куда отправлять"; var here = new Here(); where.Items.Clear(); where.Items.Add(here); foreach (ShellRow r in l) where.Items.Add(r); where.SelectedItem = to != null ? (object)to : first || l.Count == 0 ? here : null; where.Visibility = l.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        async void Give(string text, bool enter)
        {
            if (busy) return; var r = where.SelectedItem as ShellRow; if (r == null && where.Items.Count > 0 && where.SelectedItem == null) { status.Text = "Выберите, куда отправить"; return; }
            if (r == null) { try { TermTab t = Terms.Now; if (t == null || t.Pty.Ended) throw new Exception("Сначала откройте консоль"); view.Type(Shells.Body(text, enter)); status.Text = enter ? "" : "Вставлено, Enter нажмите сами"; if (!enter) view.Focus(); } catch (Exception ex) { status.Text = ex.Message; } return; }
            busy = true; try { await Task.Run(() => Shells.Send(r, text, enter)); if (!closed) status.Text = (enter ? "Отправлено в " : "Вставлено, Enter нажмите сами: ") + r.Name; } catch (Exception ex) { if (!closed) status.Text = ex.Message; } finally { busy = false; }
        }
        void Save() { try { CmdStore.Put(id, name.Text, line.Text); Edit(null); find.Text = ""; Fill(); status.Text = "Сохранено"; } catch (Exception ex) { status.Text = ex.Message; } }
        void Edit(ShellCmd c) { id = c == null ? null : c.Id; name.Text = c == null ? "" : c.Name; if (c != null) { line.Text = c.Text; line.Focus(); line.CaretIndex = line.Text.Length; } save.Content = c == null ? "Сохранить" : "Сохранить изменения"; drop.Visibility = c == null ? Visibility.Collapsed : Visibility.Visible; }
        void Fill()
        {
            list.Children.Clear(); List<ShellCmd> l; try { l = CmdStore.Find(find.Text); } catch (Exception ex) { status.Text = ex.Message; return; }
            if (l.Count == 0) list.Children.Add(new TextBlock { Text = find.Text.Trim().Length > 0 ? "Ничего не нашлось" : "Здесь будут ваши команды", Foreground = Dim, FontSize = 13, Margin = new Thickness(4) });
            foreach (ShellCmd y in l)
            {
                ShellCmd c = y; string who = c.Name.Length > 0 ? c.Name : c.Text; var s = new StackPanel(); if (c.Name.Length > 0) s.Children.Add(new TextBlock { Text = c.Name, FontSize = 14, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
                s.Children.Add(new TextBlock { Text = c.Text, FontFamily = Mono, FontSize = 13, Foreground = c.Name.Length > 0 ? Dim : Brushes.White, TextWrapping = TextWrapping.Wrap, MaxHeight = 66, TextTrimming = TextTrimming.CharacterEllipsis }); var row = new WrapPanel(); s.Children.Add(row);
                Action<string, Action> add = delegate(string t, Action a) { var b = Small(t); AutomationProperties.SetName(b, t + ": " + who); b.Click += delegate { a(); }; row.Children.Add(b); };
                add("Отправить", delegate { Give(c.Text, true); }); if (Shells.Single(c.Text)) add("Вставить", delegate { Give(c.Text, false); }); add("Изменить", delegate { Edit(c); });
                add("Удалить", delegate { if (!Confirm(this, "Удалить команду «" + (who.Length > 60 ? who.Substring(0, 60) + "…" : who) + "»?", "Удалить")) return; try { CmdStore.Remove(c.Id); if (id == c.Id) Edit(null); Fill(); status.Text = "Удалено"; } catch (Exception ex) { status.Text = ex.Message; } });
                list.Children.Add(new Border { Child = s, Background = Calm, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 0, 4, 8) });
            }
        }
    }
}
