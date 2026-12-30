// Второй курсор: им управляет телефон, а мышь компьютера остаётся на месте и работает как обычно.
// В Windows указатель один, поэтому второй рисуем сами. Короткое нажатие по возможности передаём окну напрямую, и мышь остаётся на месте.
// Где это не действует (1С, перетаскивание, правая кнопка, ввод текста, игры), на время нажатия настоящая мышь переходит под второй курсор и сразу возвращается.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using W = System.Windows;
using WC = System.Windows.Controls;

namespace NeoRingLink
{
    static class Second
    {
        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct RC { public int l, t, r, b; }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int w, h; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte op, flags, alpha, format; }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(PT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out PT p);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref PT p);
        [DllImport("user32.dll")] static extern uint GetDoubleClickTime();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int Look1(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] static extern uint Whose(IntPtr h, out uint pid);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
        [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr h);
        [DllImport("user32.dll")] static extern bool PhysicalToLogicalPointForPerMonitorDPI(IntPtr h, ref PT p);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RC r);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int t, uint f);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr pos, ref SZ size, IntPtr src, ref PT at, int key, ref BLEND b, int f);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr d);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr d, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr d);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

        static readonly object gate = new object(); static Arrow arrow; static bool shown;
        static double x, y; // остриё курсора, в точках экрана
        static readonly bool[] held = new bool[3]; // какие кнопки сейчас нажаты

        public static void Aware() { try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { } }
        static PT Spot() { lock (gate) return new PT { x = (int)Math.Round(x), y = (int)Math.Round(y) }; }

        // Появляется рядом с обычным курсором, на том же экране.
        public static bool Show()
        {
            Aware(); if (Input.LogFile != null) { Input.Note("second on"); return true; }
            PT p; if (!GetCursorPos(out p)) p = new PT { x = 200, y = 200 }; Rectangle s = Screen.FromPoint(new Point(p.x, p.y)).Bounds;
            lock (gate)
            {
                shown = true; x = Math.Min(s.Right - 40, p.x + 48); y = Math.Min(s.Bottom - 40, p.y + 24);
                if (arrow == null)
                {
                    var ready = new ManualResetEvent(false);
                    var t = new Thread(delegate() { Aware(); var a = new Arrow(); IntPtr h = a.Handle; arrow = a; ready.Set(); Application.Run(); }) { IsBackground = true, Name = "second-cursor" };
                    t.SetApartmentState(ApartmentState.STA); t.Start(); if (!ready.WaitOne(3000)) { shown = false; return false; }
                }
                arrow.BeginInvoke((Action)delegate { arrow.Appear(); }); arrow.Go((int)x, (int)y);
            }
            Hover.Start();
            return true;
        }
        public static void Hide()
        {
            if (Input.LogFile != null) { Input.Note("second off"); return; }
            pend = false; for (int b = 0; b < 3; b++) if (held[b]) Button(b, false);
            Back(0);
            lock (gate) { if (!shown) return; shown = false; arrow.BeginInvoke((Action)delegate { arrow.Hide(); }); }
            Hover.Wake();
        }
        public static void Move(int dx, int dy)
        {
            if (dx == 0 && dy == 0) return; if (Input.LogFile != null) { Input.Note("second move " + dx + " " + dy); return; }
            Aware(); PT p;
            lock (gate)
            {
                if (!shown) return; double nx = x + dx, ny = y + dy; var at = new Point((int)Math.Round(nx), (int)Math.Round(ny));
                if (!Screen.AllScreens.Any(s => s.Bounds.Contains(at))) { Rectangle r = Screen.FromPoint(new Point((int)x, (int)y)).Bounds; nx = Math.Max(r.Left, Math.Min(r.Right - 1, nx)); ny = Math.Max(r.Top, Math.Min(r.Bottom - 1, ny)); }
                x = nx; y = ny; arrow.Go((int)Math.Round(x), (int)Math.Round(y)); p = Spot(); PT z; real = GetCursorPos(out z) ? z : new PT(); movedAt = Environment.TickCount;
            }
            Hover.Wake(); if (pend && (Math.Abs(p.x - pendAt.x) > 5 || Math.Abs(p.y - pendAt.y) > 5)) Firm(press); // потянули: это уже перетаскивание
            if (away) lock (hand) if (away && held.Any(g => g)) { Input.At(p.x, p.y); lock (gate) real = p; } // нажатая кнопка ведёт за собой настоящую мышь
        }
        static PT real; static int movedAt; // где стояла обычная мышь, когда двигали второй курсор
        // Ведёт ли сейчас второй курсор: его двигали после since, а обычную мышь с тех пор не трогали.
        public static bool Leads(int since, out int px, out int py)
        {
            px = py = 0; lock (gate) { if (!shown || unchecked(movedAt - since) <= 0) return false; PT r; if (!GetCursorPos(out r)) r = new PT(); if (r.x != real.x || r.y != real.y) return false; px = (int)Math.Round(x); py = (int)Math.Round(y); return true; }
        }
        public static void Wheel(int d, bool side)
        {
            if (Input.LogFile != null) { Input.Note("second " + (side ? "hwheel " : "wheel ") + d); return; }
            Aware(); PT p = Spot(); IntPtr h = WindowFromPoint(p); if (h == IntPtr.Zero) return;
            if (!held.Any(g => g) && !Deaf(h, GetAncestor(h, 2))) { PostMessage(h, side ? 0x20Eu : 0x20Au, new IntPtr(d << 16), Pack(p)); return; }
            lock (hand) { if (!Borrow(p)) return; Input.Wheel(d, side); if (!held.Any(g => g)) Later(300); }
        }
        static IntPtr Pack(PT p) { return new IntPtr((p.y << 16) | (p.x & 0xFFFF)); }
        static string Class(IntPtr h) { var s = new StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); }
        // Эти окна не слушают переданной им прокрутки: программы на WPF, новые окна Windows и 1С. Им крутим настоящей мышью.
        static readonly string[] deaf = { "HwndWrapper[", "ApplicationFrame", "Windows.UI.", "WinUI", "Microsoft.UI.", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Xaml", "TopLevelWindowForOverflowXamlIsland", "#32768", "V8" };
        static bool Deaf(IntPtr h, IntPtr root) { string a = Class(h), b = Class(root); return deaf.Any(d => a.StartsWith(d) || b.StartsWith(d)); }

        static readonly object hand = new object(); static volatile bool away; static PT home; static int trip, downAt; // away: настоящая мышь сейчас под вторым курсором; home: куда её вернуть
        // Берёт настоящую мышь. Если на ней в эту минуту держат кнопку, ждёт, чтобы не сорвать чужое движение.
        static bool Borrow(PT p)
        {
            trip++;
            if (!away)
            {
                for (int i = 0; i < 75 && (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0); i++) Thread.Sleep(20);
                if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) return false; if (!GetCursorPos(out home) && Input.LogFile == null) return false; away = true;
            }
            Input.At(p.x, p.y); lock (gate) real = p; return true;
        }
        // Возвращаем не сразу: меню и перетаскивание сначала смотрят, где стоит мышь.
        static void Later(int ms) { int mine = trip; ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(ms); Back(mine); }); }
        static void Back(int mine)
        {
            Aware(); lock (hand) { if (!away || mine != 0 && mine != trip || held.Any(g => g)) return; away = false; Input.At(home.x, home.y); lock (gate) real = home; }
        }
        public static void Button(int b, bool down)
        {
            if (Input.LogFile != null) { Input.Note("second button " + b + " " + down); return; }
            Aware(); PT p = Spot();
            lock (hand)
            {
                if (down) { if (b == 0 && !held.Any(g => g)) { pend = true; pendAt = p; int id = ++press; ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(350); Firm(id); }); Beat(); return; } if (pend) Firm(press); if (held[b] || !Borrow(p)) return; held[b] = true; downAt = Environment.TickCount; Input.Button(b, true); }
                else
                {
                    if (b == 0 && pend) { pend = false; Beat(); Tap(pendAt); return; }
                    if (!held[b]) return; int gone = unchecked(Environment.TickCount - downAt); if (gone >= 0 && gone < 25) Thread.Sleep(25 - gone); // мгновенное нажатие часть программ не замечает
                    Input.At(p.x, p.y); Input.Button(b, false); held[b] = false; if (!held.Any(g => g)) Later(140);
                }
            }
            Beat();
        }
        // Левую кнопку нажали, но что это, ещё неизвестно: щелчок передадим окну тихо, а если потянут или задержат, нажмёт настоящая мышь.
        static volatile bool pend; static PT pendAt, lastAt; static volatile int press; static IntPtr lastTop; static int lastTick; static bool lastOnce;
        static void Firm(int id)
        {
            Aware(); lock (hand) { if (!pend || id != press) return; pend = false; if (!Borrow(pendAt)) { Beat(); return; } held[0] = true; downAt = Environment.TickCount; Input.Button(0, true); PT p = Spot(); if (p.x != pendAt.x || p.y != pendAt.y) { Input.At(p.x, p.y); lock (gate) real = p; } } Beat();
        }
        static void Tap(PT p)
        {
            IntPtr h = WindowFromPoint(p); int now = Environment.TickCount; bool twice = lastOnce && lastTop == h && unchecked(now - lastTick) < GetDoubleClickTime() && Math.Abs(p.x - lastAt.x) < 6 && Math.Abs(p.y - lastAt.y) < 6; lastOnce = !twice; lastTop = h; lastTick = now; lastAt = p;
            ThreadPool.QueueUserWorkItem(delegate { Aware(); bool done; try { done = Quiet(h, p, twice); } catch (Exception) { done = false; } if (!done) Real(p); });
        }
        // Щелчок настоящей мышью с возвратом.
        static void Real(PT p) { Aware(); lock (hand) { if (!Borrow(p)) return; Input.Button(0, true); Thread.Sleep(25); Input.Button(0, false); if (!held.Any(g => g)) Later(140); } }
        public static string How = ""; // каким способом нажали в последний раз, для проверки
        // Нажать, не трогая мышь. false: это окно верит только ей.
        static bool Quiet(IntPtr h, PT p, bool twice)
        {
            How = "real"; IntPtr root = GetAncestor(h, 2); uint pid, up = 0; Whose(h, out pid); if (root != IntPtr.Zero) Whose(root, out up); uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var app = W.Application.Current; if (app != null)
            {
                bool ring = false; app.Dispatcher.Invoke((Action)delegate { ring = NeoRing.App.Touch(p.x, p.y); }, TimeSpan.FromMilliseconds(1500)); if (ring) { How = "ring"; return true; } if (h == IntPtr.Zero) return false;
                if (pid == me || up == me)
                {
                    bool page = false; app.Dispatcher.Invoke((Action)delegate { var w = NeoRing.PageWindow.Of(root); if (w == null) return; page = true; w.Tap(p.x, p.y, twice ? 2 : 1, delegate { How = "real"; ThreadPool.QueueUserWorkItem(delegate { Real(p); }); }); }, TimeSpan.FromMilliseconds(1500)); if (page) { How = "page"; return true; }
                    if (Press(p)) { How = "press"; return true; } return false;
                }
            }
            if (h == IntPtr.Zero || Class(h).StartsWith("V8") || Class(root).StartsWith("V8")) return false; // 1С верит только настоящей мыши
            int hit = Hit(h, p); for (int i = 0; hit == -1 && i < 8; i++) { IntPtr u = GetAncestor(h, 1); if (u == IntPtr.Zero) break; h = u; hit = Hit(h, p); }
            if (hit == 8 || hit == 9 || hit == 20) { PostMessage(root, 0x112, new IntPtr(hit == 20 ? 0xF060 : hit == 8 ? 0xF020 : IsZoomed(root) ? 0xF120 : 0xF030), IntPtr.Zero); How = "frame"; return true; } if (hit != 1) return false;
            if (Deaf(h, root)) { if (Class(root).StartsWith("Shell_") || Front(root)) { if (!Press(p)) return false; } else return false; How = "press"; return true; }
            int kind = Kind(p); string c = Class(h), r = Class(root); bool web = c.StartsWith("Chrome_") || r.StartsWith("Chrome_") || c.StartsWith("Mozilla"); if (kind == 2 || kind == 0 && !web || !Front(root)) return false;
            IntPtr l = Local(h, p); PostMessage(h, 0x200, IntPtr.Zero, l); PostMessage(h, twice && (GetClassLongPtr(h, -26).ToInt64() & 8) != 0 ? 0x203u : 0x201u, new IntPtr(1), l); Thread.Sleep(15); PostMessage(h, 0x202, IntPtr.Zero, l); How = "post"; return true;
        }
        // Обычный щелчок выводит окно вперёд, и дальше печатают уже в нём. Делаем так же. Меню, подсказки и панель задач не трогаем. false: не вышло, пусть щёлкнет настоящая мышь.
        static bool Front(IntPtr root)
        {
            if (GetForegroundWindow() == root || (Look1(root, -16) & 0xC40000) == 0 || (Look1(root, -20) & 0x08000000) != 0) return true; IntPtr last = GetLastActivePopup(root); if (last == IntPtr.Zero || !IsWindow(last)) last = root;
            if (Input.LogFile != null) { Input.Note("front"); return true; } for (int i = 0; i < 4; i++) { Input.Key(0xE8, true); Input.Key(0xE8, false); SetForegroundWindow(last); for (int k = 0; k < 4; k++) { if (GetForegroundWindow() == last) return true; Thread.Sleep(15); } } return false;
        }
        // Что под курсором: 1 то, на что нажимают, 2 ввод текста, 0 непонятно.
        static int Kind(PT p)
        {
            AutomationElement e = AutomationElement.FromPoint(new W.Point(p.x, p.y));
            for (int i = 0; i < 4 && e != null; i++)
            {
                ControlType t = e.Current.ControlType; if (t == ControlType.Edit) return 2; if (t == ControlType.Window || t == ControlType.Pane || t == ControlType.Document || t == ControlType.List || t == ControlType.Tree) return 0;
                if (t == ControlType.Button || t == ControlType.MenuItem || t == ControlType.CheckBox || t == ControlType.RadioButton || t == ControlType.TabItem || t == ControlType.Hyperlink || t == ControlType.SplitButton || t == ControlType.ListItem || t == ControlType.TreeItem || t == ControlType.DataItem || t == ControlType.HeaderItem) return 1; e = TreeWalker.ControlViewWalker.GetParent(e);
            }
            return 0;
        }
        // Место внутри окна. Окно может считать в своём масштабе, поэтому переводим в его единицы.
        static IntPtr Local(IntPtr h, PT p)
        {
            IntPtr was = IntPtr.Zero;
            try { PhysicalToLogicalPointForPerMonitorDPI(h, ref p); was = SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(h)); } catch (EntryPointNotFoundException) { }
            ScreenToClient(h, ref p); if (was != IntPtr.Zero) SetThreadDpiAwarenessContext(was); return Pack(p);
        }
        static int Hit(IntPtr h, PT p) { IntPtr r; try { PhysicalToLogicalPointForPerMonitorDPI(h, ref p); } catch (EntryPointNotFoundException) { } return SendMessageTimeout(h, 0x84, IntPtr.Zero, Pack(p), 2, 250, out r) == IntPtr.Zero ? 1 : (int)r.ToInt64(); }

        // Кнопку, пункт меню или галочку просим сработать саму: мышь и активное окно не трогаем.
        static bool Press(PT p)
        {
            AutomationElement e; try { e = AutomationElement.FromPoint(new System.Windows.Point(p.x, p.y)); } catch (Exception) { return false; }
            for (int i = 0; i < 4 && e != null; i++)
            {
                try
                {
                    ControlType t = e.Current.ControlType; object q; if (t == ControlType.Edit || t == ControlType.Document || t == ControlType.Window || t == ControlType.List || t == ControlType.Pane) return false;
                    if (t == ControlType.Button || t == ControlType.MenuItem || t == ControlType.CheckBox || t == ControlType.RadioButton || t == ControlType.TabItem || t == ControlType.Hyperlink || t == ControlType.SplitButton)
                    {
                        if (!e.Current.IsEnabled) return true;
                        if (e.TryGetCurrentPattern(InvokePattern.Pattern, out q)) { ((InvokePattern)q).Invoke(); return true; }
                        if (e.TryGetCurrentPattern(TogglePattern.Pattern, out q)) { ((TogglePattern)q).Toggle(); return true; }
                        if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out q)) { ((SelectionItemPattern)q).Select(); return true; }
                        if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out q)) { var x = (ExpandCollapsePattern)q; if (x.Current.ExpandCollapseState == ExpandCollapseState.Collapsed) x.Expand(); else x.Collapse(); return true; }
                        return false;
                    }
                    e = TreeWalker.ControlViewWalker.GetParent(e);
                }
                catch (ElementNotAvailableException) { return true; }
            }
            return false;
        }

        static void Beat() { bool on = pend || held.Any(g => g) || Carry.On; lock (gate) if (shown && arrow != null) arrow.BeginInvoke((Action)delegate { arrow.Lit(on); }); }

        // Окно под курсором едет следом за ним, где бы его ни взяли: телефон просит об этом долгим нажатием правой кнопки. Мышь при этом свободна, ничего не нажато.
        // Ответ: 1 взяли, 2 под курсором нет окна, 3 окно не даёт себя двигать.
        public static class Carry
        {
            [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr Look(IntPtr h, int i);
            [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int c);
            [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
            static volatile int turn; public static volatile bool On;
            static PT Where(bool two) { PT p; if (two) return Spot(); GetCursorPos(out p); return p; }
            public static int Take(bool two)
            {
                Drop(); if (Input.LogFile != null) { On = true; Input.Note("carry on"); return 1; }
                Aware(); PT p = Where(two); IntPtr h = GetAncestor(WindowFromPoint(p), 2); RC r; if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return 2;
                string c = Class(h); if (c == "Progman" || c == "WorkerW" || c.StartsWith("Shell_") || c == "#32768" || c.StartsWith("TopLevelWindowForOverflow")) return 2;
                long style = Look(h, -16).ToInt64(); uint pid; GetWindowThreadProcessId(h, out pid); if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id && (style & 0x40000) == 0) return 3; // Кольцо и панели NeoRing держат своё место сами
                Rectangle s = Screen.FromPoint(new Point(p.x, p.y)).Bounds; bool full = IsZoomed(h); if (!full && (style & 0xC00000) != 0xC00000 && r.l <= s.Left && r.t <= s.Top && r.r >= s.Right && r.b >= s.Bottom) return 3; // игра или видео во весь экран
                if (full)
                {
                    double kx = (p.x - r.l) / (double)Math.Max(1, r.r - r.l); int ky = p.y - r.t; ShowWindowAsync(h, 9); for (int i = 0; i < 40 && IsZoomed(h); i++) Thread.Sleep(10); if (IsZoomed(h)) return 3;
                    Thread.Sleep(30); if (!GetWindowRect(h, out r)) return 3; int w = r.r - r.l, t = r.b - r.t; r.l = p.x - (int)(w * kx); r.t = p.y - Math.Min(ky, Math.Max(10, t - 20));
                }
                if (!SetWindowPos(h, IntPtr.Zero, r.l, r.t, 0, 0, 0x4011)) return 3; // например, программа запущена от имени администратора
                int mine = ++turn; On = true; int dx = r.l - p.x, dy = r.t - p.y; Beat();
                new Thread(delegate()
                {
                    Aware(); PT was = p;
                    while (On && turn == mine && IsWindow(h)) { PT q = Where(two); if (q.x != was.x || q.y != was.y) { was = q; SetWindowPos(h, IntPtr.Zero, q.x + dx, q.y + dy, 0, 0, 0x4015); } Thread.Sleep(8); }
                }) { IsBackground = true, Name = "carry" }.Start();
                return 1;
            }
            public static void Drop() { if (Input.LogFile != null) { if (On) Input.Note("carry off"); On = false; return; } if (!On) return; On = false; turn++; Beat(); }
        }

        // Наведение. Windows сообщает о нём только для настоящей мыши: на чужое сообщение окно тут же отвечает «мышь ушла».
        // Поэтому своим окнам и страницам говорим напрямую, а в других программах сами подсвечиваем то, что под курсором.
        static class Hover
        {
            static readonly AutoResetEvent bump = new AutoResetEvent(false); static bool on; static readonly uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
            static volatile bool asking, telling; static Rectangle lit; static PT seen; static int seenAt; static bool inside;
            public static void Wake() { bump.Set(); }
            public static void Start() { lock (gate) { if (on) return; on = true; } new Thread(Loop) { IsBackground = true, Name = "second-hover" }.Start(); }
            static void Loop()
            {
                Aware();
                while (true)
                {
                    bump.WaitOne(shown ? 250 : -1); try { Look(); } catch (Exception) { } Thread.Sleep(15);
                }
            }
            static void Look()
            {
                if (!shown) { Out(); Mark(Rectangle.Empty, 0); return; }
                if (away || Carry.On) return; PT p = Spot(); IntPtr h = WindowFromPoint(p); uint pid = 0; if (h != IntPtr.Zero) GetWindowThreadProcessId(h, out pid);
                uint up = 0; IntPtr top = GetAncestor(h, 2); if (top != IntPtr.Zero) GetWindowThreadProcessId(top, out up); bool mine = pid == me || up == me; if (!mine) Out();
                if (mine)
                {
                    if (!lit.IsEmpty) Mark(Rectangle.Empty, 0); var app = W.Application.Current; if (app == null || telling) { if (telling) bump.Set(); return; }
                    telling = inside = true; IntPtr own = pid == me ? h : top;
                    app.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Input, (Action)delegate { try { Near.At(own, top, p.x, p.y, s => { if (inside) Shape(s); }); } catch (Exception) { } finally { telling = false; } }); return;
                }
                if (!lit.IsEmpty && !lit.Contains(p.x, p.y)) Mark(Rectangle.Empty, 0);
                bool still = seen.x == p.x && seen.y == p.y; if (h == IntPtr.Zero) { if (!still) Mark(Rectangle.Empty, 0); seen = p; return; } if (asking) return; if (still && unchecked(Environment.TickCount - seenAt) < 900) return; // то же место перепроверяем редко
                seen = p; seenAt = Environment.TickCount; asking = true;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Rectangle r = Rectangle.Empty; int shape = 0; try { Aware(); r = Ask(p, ref shape); } catch (Exception) { }
                    asking = false; PT now = Spot(); if (inside || !shown) return; if (r.IsEmpty || r.Contains(now.x, now.y)) Mark(r, shape); Wake();
                });
            }
            static void Out() { if (!inside) return; inside = false; var app = W.Application.Current; if (app != null) app.Dispatcher.BeginInvoke((Action)delegate { try { Near.Leave(); } catch (Exception) { } }); Shape(0); }
            static void Mark(Rectangle r, int shape) { bool same = r == lit; lit = r; lock (gate) if (arrow != null) arrow.BeginInvoke((Action)delegate { if (!same) arrow.Mark(r); arrow.Shape(shown ? shape : 0); }); }
            static void Shape(int s) { lock (gate) if (arrow != null) arrow.BeginInvoke((Action)delegate { arrow.Shape(s); }); }
            // Что под курсором в чужой программе: рамка нужна тому, на что можно нажать. shape: 1 рука, 2 ввод текста.
            static Rectangle Ask(PT p, ref int shape)
            {
                AutomationElement e = AutomationElement.FromPoint(new W.Point(p.x, p.y));
                for (int i = 0; i < 4 && e != null; i++)
                {
                    ControlType t = e.Current.ControlType; if (t == ControlType.Edit) { shape = 2; return Rectangle.Empty; } if (t == ControlType.Window || t == ControlType.Pane || t == ControlType.Document || t == ControlType.List || t == ControlType.Tree) return Rectangle.Empty;
                    if (t == ControlType.Button || t == ControlType.MenuItem || t == ControlType.CheckBox || t == ControlType.RadioButton || t == ControlType.TabItem || t == ControlType.Hyperlink || t == ControlType.SplitButton || t == ControlType.ListItem || t == ControlType.TreeItem || t == ControlType.DataItem || t == ControlType.ComboBox || t == ControlType.HeaderItem)
                    {
                        if (!e.Current.IsEnabled) return Rectangle.Empty; W.Rect r = e.Current.BoundingRectangle; if (r.IsEmpty || r.Width < 4 || r.Height < 4 || r.Width > 1400 || r.Height > 500) return Rectangle.Empty;
                        if (t == ControlType.Hyperlink) shape = 1; return new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                    }
                    e = TreeWalker.ControlViewWalker.GetParent(e);
                }
                return Rectangle.Empty;
            }
        }
        // Наведение в окнах NeoRing: кнопки загораются, подсказки всплывают, страница браузера узнаёт о курсоре. Всё в потоке окон.
        static class Near
        {
            static W.DependencyObject over; static WC.ToolTip tip; static W.FrameworkElement tipFor; static readonly W.Threading.DispatcherTimer wait = Later(); static W.Point tipAt; static NeoRing.PageWindow page;
            static W.Threading.DispatcherTimer Later() { var t = new W.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; t.Tick += delegate { t.Stop(); Tell(); }; return t; }
            static readonly object chain; static readonly System.Reflection.MethodInfo turn;
            static Near()
            {
                const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var f = typeof(W.UIElement).GetField("MouseOverProperty", any); if (f == null) return; chain = f.GetValue(null); if (chain != null) turn = chain.GetType().GetMethods(any).FirstOrDefault(m => m.Name == "OnOriginValueChanged" && m.GetParameters().Length == 3);
            }
            static void Turn(W.DependencyObject was, W.DependencyObject now) { if (turn != null) turn.Invoke(chain, new object[] { was, now, null }); }
            static bool Glows(W.DependencyObject d) { var u = d as W.UIElement; if (u != null) return u.IsMouseOver; var c = d as W.ContentElement; return c != null && c.IsMouseOver; }
            static void Set(W.DependencyObject e)
            {
                if (e == over) { if (e != null && !Glows(e)) Turn(null, e); return; }
                var was = over; over = e; Turn(was, e); var m = W.Input.Mouse.DirectlyOver as W.DependencyObject; if (m != null && !Glows(m)) Turn(null, m); // под обычной мышью всё остаётся как было
            }
            static W.DependencyObject Up(W.DependencyObject d) { var c = d as W.FrameworkContentElement; if (c != null) return c.Parent; return W.Media.VisualTreeHelper.GetParent(d) ?? W.LogicalTreeHelper.GetParent(d); }
            public static void At(IntPtr h, IntPtr top, int x, int y, Action<int> shape)
            {
                NeoRing.PageWindow b = NeoRing.PageWindow.Of(top); if (page != null && page != b) page.Hover(-1, -1, null); page = b;
                if (b != null) { Clear(); b.Hover(x, y, shape); return; }
                var src = W.Interop.HwndSource.FromHwnd(h) ?? W.Interop.HwndSource.FromHwnd(top); var root = src == null ? null : src.RootVisual as W.UIElement; if (root == null) { Clear(); shape(0); return; }
                W.Point at = root.PointFromScreen(new W.Point(x, y)); var e = root.InputHitTest(at) as W.DependencyObject; Set(e);
                int s = 0; bool found = false; W.FrameworkElement owner = null;
                for (var d = e; d != null; d = Up(d))
                {
                    var f = d as W.FrameworkElement; if (f == null) continue; if (!found && f is WC.Primitives.TextBoxBase) { s = 2; found = true; } if (!found && f.Cursor != null) { s = f.Cursor == W.Input.Cursors.Hand ? 1 : f.Cursor == W.Input.Cursors.IBeam ? 2 : 0; found = true; }
                    if (owner == null && f.ToolTip != null && WC.ToolTipService.GetIsEnabled(f)) owner = f;
                }
                shape(s); if (owner == tipFor && (tip == null || owner != null)) { if (tip == null && owner != null) tipAt = at; return; }
                Shut(); tipFor = owner; tipAt = at; if (owner != null) wait.Start();
            }
            static void Tell()
            {
                if (tipFor == null || !tipFor.IsVisible) return; var src = W.PresentationSource.FromVisual(tipFor); if (src == null) return;
                var t = tipFor.ToolTip as WC.ToolTip; if (t == null) { t = new WC.ToolTip { Content = tipFor.ToolTip }; var look = tipFor.TryFindResource(typeof(WC.ToolTip)) as W.Style; if (look != null) t.Style = look; }
                t.PlacementTarget = src.RootVisual as W.UIElement; t.Placement = WC.Primitives.PlacementMode.RelativePoint; t.HorizontalOffset = tipAt.X + 14; t.VerticalOffset = tipAt.Y + 26; tip = t; t.IsOpen = true;
            }
            static void Shut() { wait.Stop(); tipFor = null; if (tip != null) { tip.IsOpen = false; tip = null; } }
            static void Clear() { Shut(); Set(null); }
            public static void Leave() { Clear(); if (page != null) { page.Hover(-1, -1, null); page = null; } }
        }

        // Рамка вокруг того, на что наведён курсор в чужой программе. Нажатия проходят и сквозь неё.
        class Halo : Form
        {
            public Halo() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Подсветка второго курсора NeoRing"; }
            protected override CreateParams CreateParams { get { CreateParams c = base.CreateParams; c.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000 | 8; return c; } }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override void WndProc(ref Message m) { if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; } base.WndProc(ref m); }
            public void Around(Rectangle r)
            {
                if (r.IsEmpty) { Hide(); return; } const int pad = 7; System.Windows.Media.Color a = NeoRing.Hue.Rgb(0x22, 0xE6, 0xFF); Color one = Color.FromArgb(a.R, a.G, a.B);
                using (var bmp = new Bitmap(r.Width + pad * 2, r.Height + pad * 2, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp)) using (var path = new GraphicsPath())
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias; int d = Math.Max(2, Math.Min(14, Math.Min(r.Width, r.Height) - 1)); var q = new Rectangle(pad - 1, pad - 1, r.Width + 1, r.Height + 1);
                        path.AddArc(q.X, q.Y, d, d, 180, 90); path.AddArc(q.Right - d, q.Y, d, d, 270, 90); path.AddArc(q.Right - d, q.Bottom - d, d, d, 0, 90); path.AddArc(q.X, q.Bottom - d, d, d, 90, 90); path.CloseFigure();
                        using (var b = new SolidBrush(Color.FromArgb(28, one))) g.FillPath(b, path); for (int i = 3; i > 0; i--) using (var w = new Pen(Color.FromArgb(34, one), i * 3)) g.DrawPath(w, path); using (var w = new Pen(Color.FromArgb(230, one), 1.5f)) g.DrawPath(w, path);
                    }
                    SetWindowPos(Handle, new IntPtr(-1), r.X - pad, r.Y - pad, 0, 0, 0x4011); Lay(Handle, bmp); if (!Visible) Show();
                }
            }
        }
        static void Lay(IntPtr h, Bitmap bmp)
        {
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), hb = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, hb);
            var z = new SZ { w = bmp.Width, h = bmp.Height }; var o = new PT(); var f = new BLEND { alpha = 255, format = 1 }; UpdateLayeredWindow(h, IntPtr.Zero, IntPtr.Zero, ref z, dc, ref o, 0, ref f, 2); SelectObject(dc, old); DeleteObject(hb); DeleteDC(dc);
        }

        // Сама стрелка: окно, сквозь которое проходят все нажатия.
        class Arrow : Form
        {
            int shape, ox, oy; Halo halo; // shape: 0 стрелка, 1 рука, 2 ввод текста; ox, oy: где у рисунка остриё
            public void Shape(int s) { if (shape == s) return; shape = s; Draw(); PT p = Spot(); Go(p.x, p.y); }
            public void Mark(Rectangle r) { if (halo == null) { if (r.IsEmpty) return; halo = new Halo(); } halo.Around(r); PT p = Spot(); Go(p.x, p.y); }
            readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 700 }; uint dpi; bool lit; int tone;
            public Arrow() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Второй курсор NeoRing"; tick.Tick += delegate { Fit(); }; }
            protected override CreateParams CreateParams { get { CreateParams c = base.CreateParams; c.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000 | 8; return c; } } // слой, прозрачно для мыши, без активации, поверх всех
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override void WndProc(ref Message m) { if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; } base.WndProc(ref m); }
            public void Go(int px, int py) { SetWindowPos(Handle, new IntPtr(-1), px - ox, py - oy, 0, 0, 0x4011); }
            public void Appear() { dpi = 0; Fit(); if (!Visible) Show(); tick.Start(); PT p = Spot(); Go(p.x, p.y); }
            public new void Hide() { tick.Stop(); base.Hide(); }
            public void Lit(bool on) { if (lit == on) return; lit = on; Draw(); }
            void Fit() { uint now = GetDpiForWindow(Handle); int c = Tone(); if (now != dpi || c != tone) { dpi = now; tone = c; Draw(); } PT p = Spot(); Go(p.x, p.y); }
            static int Tone() { System.Windows.Media.Color c = NeoRing.Hue.Rgb(0x22, 0xE6, 0xFF); return Color.FromArgb(c.R, c.G, c.B).ToArgb(); }
            void Draw()
            {
                float k = Math.Max(96, dpi) / 96f; int n = (int)(44 * k); System.Windows.Media.Color a = NeoRing.Hue.Rgb(0x22, 0xE6, 0xFF), b = NeoRing.Hue.Rgb(0xFF, 0x3D, 0xA8); Color one = Color.FromArgb(a.R, a.G, a.B), two = Color.FromArgb(b.R, b.G, b.B);
                using (var bmp = new Bitmap(n, n, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp)) using (var path = new GraphicsPath())
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias; g.ScaleTransform(k, k); ox = shape == 0 ? 0 : (int)(9 * k); oy = shape == 2 ? (int)(15 * k) : shape == 1 ? (int)(3 * k) : 0;
                        if (shape != 0) { Shapes(g, shape, lit ? two : one); goto done; }
                        path.AddPolygon(new[] { new PointF(1, 1), new PointF(1, 25), new PointF(7.2f, 19.4f), new PointF(11.4f, 28.6f), new PointF(15.8f, 26.6f), new PointF(11.8f, 17.8f), new PointF(20, 17.4f) });
                        for (int i = 4; i > 0; i--) using (var q = new Pen(Color.FromArgb(26, one), i * 2.6f) { LineJoin = LineJoin.Round }) g.DrawPath(q, path);
                        using (var q = new SolidBrush(lit ? two : one)) g.FillPath(q, path); using (var q = new Pen(Color.FromArgb(235, 9, 13, 24), 1.4f) { LineJoin = LineJoin.Round }) g.DrawPath(q, path);
                        done: ;
                    }
                    Lay(Handle, bmp);
                }
            }
            static void Shapes(Graphics g, int shape, Color c)
            {
                // Рука: палец, три согнутых пальца, большой и ладонь. Ввод: черта с засечками.
                float[][] l = shape == 1 ? new[] { new[] { 9f, 5, 9, 20, 5 }, new[] { 14f, 14, 14, 20, 5 }, new[] { 18.5f, 15, 18.5f, 21, 5 }, new[] { 23f, 17, 23, 23, 5 }, new[] { 4.5f, 19, 9, 25, 5 }, new[] { 12f, 24, 20, 24, 9.5f } } : new[] { new[] { 9f, 4, 9, 26, 2.4f }, new[] { 5f, 4, 13, 4, 2.4f }, new[] { 5f, 26, 13, 26, 2.4f } };
                for (int pass = 0; pass < 3; pass++) foreach (float[] a in l) using (var p = new Pen(pass == 0 ? Color.FromArgb(40, c) : pass == 1 ? Color.FromArgb(9, 13, 24) : c, a[4] + (pass == 0 ? 6 : pass == 1 ? 2.8f : 0)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, a[0], a[1], a[2], a[3]);
                if (shape == 1) using (var p = new Pen(Color.FromArgb(200, 9, 13, 24), 1.2f)) { g.DrawLine(p, 11.5f, 15, 11.5f, 21); g.DrawLine(p, 16.2f, 16, 16.2f, 21); g.DrawLine(p, 20.8f, 17, 20.8f, 22); }
            }
        }
    }
}
