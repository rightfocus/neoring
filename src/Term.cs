// Настоящая консоль внутри окна NeoRing. Windows запускает оболочку без окна и отдаёт её экран потоком (ConPTY), а здесь он разбирается и рисуется.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace NeoRing
{
    struct Cell { public int Ch, Fg, Bg; public byte At; } // Ch 0: пусто, -1: правая половина широкого знака. Цвет -1: обычный. At: 1 жирный, 2 подчёркнут, 4 наоборот, 8 бледный
    class TermLine { public Cell[] C; public bool Wrap; public TermLine(int n, Cell e) { C = new Cell[n]; for (int i = 0; i < n; i++) C[i] = e; } } // Wrap: строка продолжается на следующей

    // Экран консоли. Поток может оборвать команду или букву на любом месте, поэтому разбор помнит, где остановился.
    class TermScreen
    {
        public const int Past = 5000; static readonly Cell Clean = new Cell { Fg = -1, Bg = -1 };
        public int W, H, X, Y, Pushed; public bool Shown = true, Alt, AppKeys, Bracket; public readonly List<TermLine> Old = new List<TermLine>(); public TermLine[] Rows; public Action<string> Answer = delegate { }; // Pushed: сколько строк ушло вверх за всё время
        TermLine[] main; int mainX, mainY, top, bottom, sx, sy; bool late, lines, wrap = true; Cell pen = Clean, spen = Clean; int state, high; readonly StringBuilder arg = new StringBuilder(); // late: строка заполнена, следующий знак начнёт новую
        public TermScreen(int w, int h) { W = w; H = h; Rows = Blank(w, h); bottom = h - 1; }
        static TermLine[] Blank(int w, int h) { return Enumerable.Range(0, h).Select(i => new TermLine(w, Clean)).ToArray(); }
        Cell Gap { get { return new Cell { Fg = -1, Bg = pen.Bg }; } }

        public void Resize(int w, int h)
        {
            if (w == W && h == H) return; Rows = Fit(Rows, w, h, ref Y, !Alt); if (main != null) main = Fit(main, w, h, ref mainY, true); W = w; H = h; top = 0; bottom = h - 1; X = Math.Min(X, w - 1); mainX = Math.Min(mainX, w - 1); late = false;
        }
        TermLine[] Fit(TermLine[] a, int w, int h, ref int y, bool keep)
        {
            var l = a.ToList(); while (l.Count > h) { if (y < l.Count - 1) l.RemoveAt(l.Count - 1); else { if (keep) Push(l[0]); l.RemoveAt(0); y--; } } while (l.Count < h) l.Add(new TermLine(w, Clean)); y = Math.Max(0, Math.Min(h - 1, y));
            foreach (TermLine t in l) if (t.C.Length != w) { int n = t.C.Length; Array.Resize(ref t.C, w); for (int i = n; i < w; i++) t.C[i] = Clean; } return l.ToArray();
        }
        void Push(TermLine t) { Old.Add(t); Pushed++; if (Old.Count > Past) Old.RemoveRange(0, Old.Count - Past); }
        void Up(int n) { n = Math.Min(n, bottom - top + 1); for (; n > 0; n--) { if (top == 0 && !Alt) Push(Rows[0]); for (int i = top; i < bottom; i++) Rows[i] = Rows[i + 1]; Rows[bottom] = new TermLine(W, Gap); } }
        void Down(int n) { n = Math.Min(n, bottom - top + 1); for (; n > 0; n--) { for (int i = bottom; i > top; i--) Rows[i] = Rows[i - 1]; Rows[top] = new TermLine(W, Gap); } }
        void Feed1() { if (Y == bottom) Up(1); else if (Y < H - 1) Y++; }
        void Wipe(int y, int a, int b) { Cell e = Gap; var c = Rows[y].C; for (int i = Math.Max(0, a); i < Math.Min(W, b); i++) c[i] = e; if (b >= W) Rows[y].Wrap = false; }

        // Широкие знаки занимают две клетки: иероглифы и эмодзи.
        public static bool Wide(int c) { return c >= 0x1100 && (c <= 0x115F || c >= 0x2E80 && c <= 0xA4CF && c != 0x303F || c >= 0xAC00 && c <= 0xD7A3 || c >= 0xF900 && c <= 0xFAFF || c >= 0xFE30 && c <= 0xFE6F || c >= 0xFF00 && c <= 0xFF60 || c >= 0xFFE0 && c <= 0xFFE6 || c >= 0x1F300 && c <= 0x1F64F || c >= 0x1F680 && c <= 0x1F6FF || c >= 0x1F900 && c <= 0x1F9FF || c >= 0x20000 && c <= 0x3FFFD); }
        static bool Mark(int c) { return c >= 0x300 && c <= 0x36F || c >= 0x200B && c <= 0x200F || c >= 0xFE00 && c <= 0xFE0F; } // ударения и невидимые знаки своей клетки не занимают
        void Write(int c)
        {
            if (Mark(c)) return; if (lines && c >= 0x60 && c <= 0x7E) c = "♦▒␉␌␍␊°±␤␋┘┐┌└┼⎺⎻─⎼⎽├┤┴┬│≤≥π≠£·"[c - 0x60]; int n = Wide(c) ? 2 : 1;
            if (late || X + n > W) { if (wrap) { Rows[Y].Wrap = true; X = 0; Feed1(); } else X = Math.Max(0, W - n); late = false; }
            Cell e = pen; e.Ch = c; Rows[Y].C[X] = e; if (n == 2 && X + 1 < W) { e.Ch = -1; Rows[Y].C[X + 1] = e; } X += n; if (X >= W) { X = W - 1; late = true; }
        }
        public void Feed(string s) { foreach (char c in s) Take(c); }
        // state: 0 текст, 1 после ESC, 2 команда CSI, 3 строка OSC и ей подобные, 4 ESC внутри строки, 5 выбор набора знаков
        void Take(char c)
        {
            if (state == 3) { if (c == 7) state = 0; else if (c == 27) state = 4; return; } if (state == 4) { state = 0; if (c != '\\') { state = 1; Take(c); } return; }
            if (c == 27) { state = 1; arg.Clear(); return; } if (c == 24 || c == 26) { state = 0; return; } if (c < 32) { Control(c); return; }
            if (state == 0)
            {
                if (char.IsHighSurrogate(c)) { high = c; return; } if (char.IsLowSurrogate(c)) { if (high != 0) Write(char.ConvertToUtf32((char)high, c)); high = 0; return; } high = 0; if (c != 127) Write(c); return;
            }
            if (state == 5) { if (arg.ToString() == "(") lines = c == '0'; state = 0; return; }
            if (state == 1)
            {
                state = 0; switch (c)
                {
                    case '[': state = 2; break; case ']': case 'P': case '_': case '^': case 'X': state = 3; break; case '(': case ')': case '*': case '+': case '#': case '%': arg.Append(c); state = 5; break;
                    case '7': Keep(); break; case '8': Back(); break; case 'D': late = false; Feed1(); break; case 'E': X = 0; late = false; Feed1(); break; case 'M': late = false; if (Y == top) Down(1); else if (Y > 0) Y--; break;
                    case 'c': Other(false); Rows = Blank(W, H); X = Y = top = 0; bottom = H - 1; pen = Clean; late = lines = AppKeys = Bracket = false; Shown = wrap = true; break;
                }
                return;
            }
            if (c >= 0x40 && c <= 0x7E) { state = 0; Order(c, arg.ToString()); } else if (arg.Length < 256) arg.Append(c);
        }
        void Control(char c)
        {
            if (c == '\r') { X = 0; late = false; } else if (c == '\n' || c == 11 || c == 12) { late = false; Feed1(); } else if (c == 8) { if (X > 0) X--; late = false; } else if (c == 9) { X = Math.Min(W - 1, (X / 8 + 1) * 8); late = false; } else if (c == 14) lines = true; else if (c == 15) lines = false;
        }
        void Keep() { sx = X; sy = Y; spen = pen; } void Back() { X = Math.Min(W - 1, sx); Y = Math.Min(H - 1, sy); pen = spen; late = false; }
        void Other(bool on)
        {
            if (on == Alt) return; Alt = on; if (on) { main = Rows; mainX = X; mainY = Y; Rows = Blank(W, H); } else { Rows = main; main = null; X = mainX; Y = mainY; } top = 0; bottom = H - 1; late = false;
        }
        void Order(char f, string a)
        {
            char lead = a.Length > 0 && "?<=>".IndexOf(a[0]) >= 0 ? a[0] : '\0'; string mid = new string(a.Where(ch => ch >= 0x20 && ch <= 0x2F).ToArray()); if (mid.Length > 0) return; int[] p = a.TrimStart('?', '<', '=', '>').Split(';', ':').Select(x => { int v; return int.TryParse(x, out v) ? Math.Min(v, 100000) : 0; }).ToArray(); int n = Math.Max(1, p[0]);
            if (lead == '?') { if (f == 'h' || f == 'l') foreach (int m in p) Mode(m, f == 'h'); return; } if (lead != '\0') return;
            if (f == 'm') { Paint(p); return; } if ("ABCDEFGHdfJKLMPX@`".IndexOf(f) >= 0) late = false;
            switch (f)
            {
                case 'A': Y = Math.Max(Y >= top ? top : 0, Y - n); break; case 'B': case 'e': Y = Math.Min(Y <= bottom ? bottom : H - 1, Y + n); break; case 'C': case 'a': X = Math.Min(W - 1, X + n); break; case 'D': X = Math.Max(0, X - n); break;
                case 'E': X = 0; Y = Math.Min(H - 1, Y + n); break; case 'F': X = 0; Y = Math.Max(0, Y - n); break; case 'G': case '`': X = Math.Min(W, n) - 1; break; case 'd': Y = Math.Min(H, n) - 1; break;
                case 'H': case 'f': Y = Math.Min(H, n) - 1; X = Math.Min(W, Math.Max(1, p.Length > 1 ? p[1] : 1)) - 1; break;
                case 'J': if (p[0] == 3) { Old.Clear(); break; } if (p[0] == 0) { Wipe(Y, X, W); for (int i = Y + 1; i < H; i++) Wipe(i, 0, W); } else { for (int i = 0; i < (p[0] == 1 ? Y : H); i++) Wipe(i, 0, W); if (p[0] == 1) Wipe(Y, 0, X + 1); } break;
                case 'K': Wipe(Y, p[0] == 0 ? X : 0, p[0] == 1 ? X + 1 : W); break; case 'X': Wipe(Y, X, X + n); break;
                case 'P': { var c = Rows[Y].C; n = Math.Min(n, W - X); Array.Copy(c, X + n, c, X, W - X - n); Wipe(Y, W - n, W); break; } case '@': { var c = Rows[Y].C; n = Math.Min(n, W - X); Array.Copy(c, X, c, X + n, W - X - n); Wipe(Y, X, X + n); break; }
                case 'L': case 'M': if (Y >= top && Y <= bottom) { int t = top; bool alt = Alt; top = Y; Alt = true; if (f == 'L') Down(n); else Up(n); top = t; Alt = alt; X = 0; } break; // удалённые строки в историю не идут
                case 'S': Up(n); break; case 'T': Down(n); break; case 'r': { int b = p.Length > 1 && p[1] > 0 ? Math.Min(H, p[1]) : H; if (n < b) { top = n - 1; bottom = b - 1; X = Y = 0; late = false; } break; }
                case 's': Keep(); break; case 'u': Back(); break; case 'n': if (p[0] == 6) Answer("\x1b[" + (Y + 1) + ";" + (X + 1) + "R"); else if (p[0] == 5) Answer("\x1b[0n"); break; case 'c': if (p[0] == 0) Answer("\x1b[?1;0c"); break;
            }
        }
        void Mode(int m, bool on) { if (m == 25) Shown = on; else if (m == 1) AppKeys = on; else if (m == 7) wrap = on; else if (m == 2004) Bracket = on; else if (m == 47 || m == 1047) Other(on); else if (m == 1049) { if (on) Keep(); Other(on); if (!on) Back(); } }
        static readonly int[] Ink = { 0x2A3344, 0xE74856, 0x3FD68A, 0xE5C04A, 0x4F8CFF, 0xD665C8, 0x35C9DE, 0xD5DEE6, 0x7A8899, 0xFF7B86, 0x6BF2AE, 0xFFE07A, 0x82B1FF, 0xFF8FEF, 0x7DEBFA, 0xFFFFFF };
        public static int Tint(int i) { if (i < 0 || i > 255) return -1; if (i < 16) return Ink[i]; if (i > 231) { int g = 8 + (i - 232) * 10; return g << 16 | g << 8 | g; } i -= 16; Func<int, int> v = x => x == 0 ? 0 : 55 + x * 40; return v(i / 36) << 16 | v(i / 6 % 6) << 8 | v(i % 6); }
        void Paint(int[] p)
        {
            for (int i = 0; i < p.Length; i++)
            {
                int c = p[i]; if (c == 0) pen = Clean; else if (c == 1) pen.At |= 1; else if (c == 2) pen.At |= 8; else if (c == 4) pen.At |= 2; else if (c == 7) pen.At |= 4; else if (c == 22) pen.At &= 0xF6; else if (c == 24) pen.At &= 0xFD; else if (c == 27) pen.At &= 0xFB;
                else if (c >= 30 && c <= 37) pen.Fg = Ink[c - 30]; else if (c >= 90 && c <= 97) pen.Fg = Ink[c - 82]; else if (c == 39) pen.Fg = -1; else if (c >= 40 && c <= 47) pen.Bg = Ink[c - 40]; else if (c >= 100 && c <= 107) pen.Bg = Ink[c - 92]; else if (c == 49) pen.Bg = -1;
                else if (c == 38 || c == 48)
                {
                    int v = -1; if (i + 2 < p.Length && p[i + 1] == 5) { v = Tint(p[i + 2]); i += 2; } else if (i + 4 < p.Length && p[i + 1] == 2) { v = (p[i + 2] & 255) << 16 | (p[i + 3] & 255) << 8 | p[i + 4] & 255; i += 4; } else break; if (c == 38) pen.Fg = v; else pen.Bg = v;
                }
            }
        }
        public TermLine Line(int i) { return i < Old.Count ? Old[i] : i - Old.Count < H ? Rows[i - Old.Count] : null; }
        // Текст между двумя клетками. Перенесённая строка собирается обратно в одну.
        public string Text(int l1, int c1, int l2, int c2)
        {
            var b = new StringBuilder(); for (int l = l1; l <= l2; l++)
            {
                TermLine t = Line(l); if (t == null) break; int from = l == l1 ? c1 : 0, to = l == l2 ? Math.Min(c2, t.C.Length - 1) : t.C.Length - 1; var s = new StringBuilder(); for (int i = from; i <= to; i++) { int c = t.C[i].Ch; if (c == 0) s.Append(' '); else if (c > 0xFFFF) s.Append(char.ConvertFromUtf32(c)); else if (c > 0) s.Append((char)c); }
                bool on = t.Wrap && l < l2; b.Append(on ? s.ToString() : s.ToString().TrimEnd(' ')); if (l < l2 && !on) b.Append("\r\n");
            }
            return b.ToString();
        }
    }

    // Оболочка без окна: её клавиатура и экран идут через две трубы.
    class Pty
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SI { public int Size; public IntPtr A, B, C; public int X, Y, W, H, CW, CH, Fill, Flags; public short Show, R; public IntPtr R2, In, Out, Err, List; }
        [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr Process, Thread; public int Pid, Tid; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CreatePipe(out SafeFileHandle r, out SafeFileHandle w, IntPtr sec, int size); [DllImport("kernel32.dll")] static extern int CreatePseudoConsole(int size, SafeFileHandle i, SafeFileHandle o, int flags, out IntPtr h);
        [DllImport("kernel32.dll")] static extern int ResizePseudoConsole(IntPtr h, int size); [DllImport("kernel32.dll")] static extern void ClosePseudoConsole(IntPtr h); [DllImport("kernel32.dll", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(IntPtr l, int n, int f, ref IntPtr size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool UpdateProcThreadAttribute(IntPtr l, int f, IntPtr a, IntPtr v, IntPtr size, IntPtr p, IntPtr r); [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr l);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcessW(string exe, StringBuilder line, IntPtr p, IntPtr t, bool inherit, int flags, IntPtr env, string dir, ref SI si, out PI pi);
        [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(IntPtr h, bool add); [DllImport("kernel32.dll")] static extern int WaitForSingleObject(IntPtr h, int ms); [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out int code); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        readonly object gate = new object(); IntPtr con; readonly FileStream to, from; readonly BlockingCollection<byte[]> keys = new BlockingCollection<byte[]>(); public readonly int Pid; public readonly DateTime Born = DateTime.UtcNow; public readonly TermScreen Screen;
        public volatile bool Dirty = true, Ended; public int Code; static int Pack(int w, int h) { return h << 16 | w & 0xFFFF; }
        public Pty(string exe, string args, string dir, int w, int h)
        {
            Screen = new TermScreen(w, h); Screen.Answer = Send; SafeFileHandle ir, iw, or, ow; if (!CreatePipe(out ir, out iw, IntPtr.Zero, 0) || !CreatePipe(out or, out ow, IntPtr.Zero, 0)) throw new System.ComponentModel.Win32Exception();
            try { if (CreatePseudoConsole(Pack(w, h), ir, ow, 0, out con) != 0) throw new InvalidOperationException("Windows не открыла консоль"); } catch (EntryPointNotFoundException) { throw new InvalidOperationException("Консоль внутри NeoRing работает на Windows 10 версии 1809 и новее"); } finally { ir.Dispose(); ow.Dispose(); }
            IntPtr size = IntPtr.Zero; InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size); IntPtr list = Marshal.AllocHGlobal(size); PI pi; bool made = false;
            try
            {
                if (!InitializeProcThreadAttributeList(list, 1, 0, ref size)) throw new System.ComponentModel.Win32Exception(); made = true; if (!UpdateProcThreadAttribute(list, 0, (IntPtr)0x20016, con, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception();
                SetConsoleCtrlHandler(IntPtr.Zero, false); // запрет Ctrl+C достаётся по наследству от того, кто запустил NeoRing: снимаем, иначе команду не остановить
                var si = new SI { Size = Marshal.SizeOf(typeof(SI)), Flags = 0x100, List = list }; if (!CreateProcessW(exe, new StringBuilder("\"" + exe + "\"" + (args.Length > 0 ? " " + args : "")), IntPtr.Zero, IntPtr.Zero, false, 0x80000, IntPtr.Zero, dir, ref si, out pi)) throw new System.ComponentModel.Win32Exception();
            }
            catch { ClosePseudoConsole(con); iw.Dispose(); or.Dispose(); throw; } finally { if (made) DeleteProcThreadAttributeList(list); Marshal.FreeHGlobal(list); }
            CloseHandle(pi.Thread); Pid = pi.Pid; to = new FileStream(iw, FileAccess.Write, 1); from = new FileStream(or, FileAccess.Read, 1);
            Go("Консоль: чтение", Read); Go("Консоль: клавиши", delegate { try { foreach (byte[] b in keys.GetConsumingEnumerable()) { to.Write(b, 0, b.Length); to.Flush(); } } catch (IOException) { } finally { to.Dispose(); } });
            IntPtr hp = pi.Process; Go("Консоль: конец", delegate { WaitForSingleObject(hp, -1); int c; GetExitCodeProcess(hp, out c); Code = c; CloseHandle(hp); Thread.Sleep(150); Ended = true; Dirty = true; Close(); });
        }
        static void Go(string name, ThreadStart a) { new Thread(a) { IsBackground = true, Name = name }.Start(); }
        void Read()
        {
            var d = new UTF8Encoding(false).GetDecoder(); var b = new byte[16384]; var c = new char[16385]; try { int n; while ((n = from.Read(b, 0, b.Length)) > 0) { int k = d.GetChars(b, 0, n, c, 0); lock (Screen) Screen.Feed(new string(c, 0, k)); Dirty = true; } } catch (IOException) { } finally { from.Dispose(); }
        }
        public void Send(string s) { if (s.Length > 0) try { keys.Add(Encoding.UTF8.GetBytes(s)); } catch (InvalidOperationException) { } } // уже закрыта
        public void Resize(int w, int h) { lock (gate) { if (con == IntPtr.Zero) return; lock (Screen) Screen.Resize(w, h); ResizePseudoConsole(con, Pack(w, h)); Dirty = true; } }
        // Закрывает и оболочку, и всё, что в ней запущено. Windows может задуматься, поэтому окно этого не ждёт.
        public Thread Close() { IntPtr h; lock (gate) { h = con; con = IntPtr.Zero; } if (h == IntPtr.Zero) return null; keys.CompleteAdding(); var t = new Thread(delegate() { ClosePseudoConsole(h); }) { IsBackground = true, Name = "Консоль: закрытие" }; t.Start(); return t; }
    }

    // Рисует экран консоли, принимает клавиши и мышь.
    class TermView : FrameworkElement
    {
        const double Font = 14; static readonly FontFamily Mono = new FontFamily("Consolas, Segoe UI Emoji, Segoe UI Symbol"); static readonly Typeface Usual = new Typeface(Mono, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Fat = new Typeface(Mono, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        static readonly Dictionary<int, Brush> brushes = new Dictionary<int, Brush>(); static Brush B(int c) { Brush b; if (!brushes.TryGetValue(c, out b)) { if (brushes.Count > 2000) brushes.Clear(); b = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); brushes[c] = b; } return b; }
        const int Plain = 0xDCEBF2, Dark = 0x0A101C; readonly double cw, ch; Pty pty; public Pty Now { get { return pty; } } public readonly ScrollBar Bar = new ScrollBar { Orientation = Orientation.Vertical, SmallChange = 1, Focusable = false }; int back, seen; bool filling;
        readonly DispatcherTimer beat = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) }, fit = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; bool picking; int al, ac, bl = -1, bc; public Func<string, bool> Ask = s => true; public Action<string> Say = delegate { };
        public TermView()
        {
            Focusable = true; FocusVisualStyle = null; ClipToBounds = true; Cursor = Cursors.IBeam; var t = Draw(new string('0', 100), Usual, Brushes.White); cw = t.WidthIncludingTrailingWhitespace / 100; ch = Math.Ceiling(t.Height); System.Windows.Automation.AutomationProperties.SetName(this, "Экран консоли"); KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
            beat.Tick += delegate { if (pty == null || !pty.Dirty) return; pty.Dirty = false; lock (pty.Screen) { int d = pty.Screen.Pushed - seen; seen = pty.Screen.Pushed; if (d > 0) { if (back > 0) back += d; if (pty.Screen.Old.Count >= TermScreen.Past) bl = -1; } } Shift(back); };
            IsVisibleChanged += delegate { if (IsVisible) beat.Start(); else beat.Stop(); }; SizeChanged += delegate { fit.Stop(); fit.Start(); }; fit.Tick += delegate { fit.Stop(); Size1(); }; Bar.ValueChanged += delegate { if (!filling) Shift((int)Math.Round(Bar.Maximum - Bar.Value)); };
            GotKeyboardFocus += delegate { InvalidateVisual(); }; LostKeyboardFocus += delegate { InvalidateVisual(); };
        }
        static FormattedText Draw(string s, Typeface f, Brush b) { return new FormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, f, Font, b, null, TextFormattingMode.Display, 1); }
        public int Cols { get { return ActualWidth < cw * 20 ? 100 : (int)Math.Min(500, (ActualWidth - 12) / cw); } } public int Lines { get { return ActualHeight < ch * 4 ? 30 : (int)Math.Min(200, (ActualHeight - 8) / ch); } }
        void Size1() { if (pty != null && IsVisible && ActualWidth >= cw * 20 && ActualHeight >= ch * 4 && (pty.Screen.W != Cols || pty.Screen.H != Lines)) { bl = -1; pty.Resize(Cols, Lines); } }
        public void Show(Pty p) { if (pty == p) return; pty = p; back = 0; bl = -1; seen = p == null ? 0 : p.Screen.Pushed; if (p != null) p.Dirty = true; Size1(); InvalidateVisual(); }
        void Shift(int to)
        {
            if (pty == null) return; int old; lock (pty.Screen) old = pty.Screen.Alt ? 0 : pty.Screen.Old.Count; back = Math.Max(0, Math.Min(old, to)); filling = true; Bar.Maximum = old; Bar.ViewportSize = pty.Screen.H; Bar.LargeChange = pty.Screen.H; Bar.Value = old - back; Bar.Visibility = old > 0 ? Visibility.Visible : Visibility.Hidden; filling = false; InvalidateVisual();
        }
        protected override void OnRender(DrawingContext d)
        {
            d.DrawRoundedRectangle(B(Dark), null, new Rect(0, 0, ActualWidth, ActualHeight), 10, 10); if (pty == null) return; TermScreen s = pty.Screen;
            lock (s)
            {
                int first = s.Old.Count - back; int l1 = al, c1 = ac, l2 = bl, c2 = bc; Order(ref l1, ref c1, ref l2, ref c2);
                for (int y = 0; y < s.H; y++)
                {
                    TermLine t = s.Line(first + y); if (t == null) break; double py = 4 + y * ch; int n = Math.Min(t.C.Length, s.W);
                    for (int x = 0; x < n;)
                    {
                        Cell c = t.C[x]; bool sel = bl >= 0 && In(first + y, x, l1, c1, l2, c2); int e = x + 1; while (e < n && Same(c, t.C[e]) && (bl >= 0 && In(first + y, e, l1, c1, l2, c2)) == sel) e++;
                        int fg = c.Fg < 0 ? Plain : c.Fg, bg = c.Bg; if ((c.At & 4) != 0) { int k = fg; fg = bg < 0 ? Dark : bg; bg = k; } if (sel) bg = 0x2C5F78; if (bg >= 0) d.DrawRectangle(B(bg), null, new Rect(6 + x * cw, py, (e - x) * cw + .5, ch));
                        if ((c.At & 8) != 0) d.PushOpacity(.6); Text(d, t.C, x, e, py, (c.At & 1) != 0 ? Fat : Usual, B(fg)); if ((c.At & 2) != 0) d.DrawRectangle(B(fg), null, new Rect(6 + x * cw, py + ch - 2, (e - x) * cw, 1)); if ((c.At & 8) != 0) d.Pop(); x = e;
                    }
                }
                int cy = s.Y + back; if (s.Shown && !pty.Ended && cy < s.H) { var r = new Rect(6 + s.X * cw, 4 + cy * ch, cw, ch); Color hue = Hue.Rgb(0x22, 0xE6, 0xFF); if (IsKeyboardFocused) { d.PushOpacity(.55); d.DrawRectangle(new SolidColorBrush(hue), null, r); d.Pop(); } else d.DrawRectangle(null, new Pen(new SolidColorBrush(hue), 1), new Rect(r.X + .5, r.Y + .5, r.Width - 1, r.Height - 1)); }
            }
        }
        static bool Same(Cell a, Cell b) { return a.Fg == b.Fg && a.Bg == b.Bg && a.At == b.At; }
        // Обычные буквы рисуются куском, а редкие знаки по одному: их ширина в шрифте бывает другой.
        void Text(DrawingContext d, Cell[] c, int a, int e, double y, Typeface f, Brush b)
        {
            var s = new StringBuilder(); int from = a; Action give = delegate { string t = s.ToString().TrimEnd(' '); if (t.Length > 0) d.DrawText(Draw(t, f, b), new Point(6 + from * cw, y)); s.Clear(); };
            for (int i = a; i < e; i++) { int x = c[i].Ch; if (x > 0 && x < 0x500 || x >= 0x2500 && x < 0x25A0 || x == 0) { if (s.Length == 0) from = i; s.Append(x == 0 ? ' ' : (char)x); } else { give(); if (x > 0) d.DrawText(Draw(char.ConvertFromUtf32(char.IsSurrogate((char)x) && x < 0x10000 ? 0xFFFD : x), f, b), new Point(6 + i * cw, y)); } } give();
        }

        // ---- клавиши ----
        public void Type(string s) { if (pty == null) return; if (back > 0) Shift(0); if (bl >= 0) { bl = -1; InvalidateVisual(); } pty.Send(s); }
        protected override void OnTextInput(TextCompositionEventArgs e) { base.OnTextInput(e); string s = new string(e.Text.Where(c => c >= 32 && c != 127).ToArray()); if (s.Length > 0) { Type(s); e.Handled = true; } }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (pty == null || e.Handled) return; Key k = e.Key == Key.System ? e.SystemKey : e.Key; ModifierKeys m = Keyboard.Modifiers; bool ctrl = (m & ModifierKeys.Control) != 0, shift = (m & ModifierKeys.Shift) != 0, alt = (m & ModifierKeys.Alt) != 0; if (alt && k == Key.F4) return;
            if (k == Key.Escape && m == ModifierKeys.None && !pty.Screen.Alt && !Shells.Inside(pty.Pid)) return; // в консоли ничего не запущено: Esc прячет окна NeoRing, как везде
            if (ctrl && !alt && k == Key.C && (bl >= 0 || shift)) { Copy(); e.Handled = true; return; } if (ctrl && !alt && k == Key.V || shift && k == Key.Insert) { Paste(); e.Handled = true; return; } if (shift && !ctrl && (k == Key.PageUp || k == Key.PageDown)) { Shift(back + (k == Key.PageUp ? 1 : -1) * (pty.Screen.H - 1)); e.Handled = true; return; }
            string s = Keyed(k, ctrl, shift, alt, pty.Screen.AppKeys); if (s != null) { Type(s); e.Handled = true; }
        }
        // Что оболочка ждёт от каждой клавиши. null: это обычная буква, она придёт текстом.
        public static string Keyed(Key k, bool ctrl, bool shift, bool alt, bool app)
        {
            string esc = "\x1b"; int mod = 1 + (shift ? 1 : 0) + (alt ? 2 : 0) + (ctrl ? 4 : 0); Func<char, string> arrow = c => mod > 1 ? esc + "[1;" + mod + c : esc + (app ? "O" : "[") + c; Func<int, string> num = n => esc + "[" + n + (mod > 1 ? ";" + mod : "") + "~";
            switch (k)
            {
                case Key.Enter: return alt ? esc + "\r" : ctrl ? "\n" : "\r"; case Key.Back: return (alt ? esc : "") + (ctrl ? "\b" : "\x7f"); case Key.Tab: return ctrl || alt ? null : shift ? esc + "[Z" : "\t"; case Key.Escape: return esc; case Key.Up: return arrow('A'); case Key.Down: return arrow('B'); case Key.Right: return arrow('C'); case Key.Left: return arrow('D'); case Key.Home: return arrow('H'); case Key.End: return arrow('F');
                case Key.Insert: return num(2); case Key.Delete: return num(3); case Key.PageUp: return num(5); case Key.PageDown: return num(6); case Key.F1: case Key.F2: case Key.F3: case Key.F4: return mod > 1 ? esc + "[1;" + mod + (char)('P' + (k - Key.F1)) : esc + "O" + (char)('P' + (k - Key.F1));
                case Key.F5: return num(15); case Key.F6: return num(17); case Key.F7: return num(18); case Key.F8: return num(19); case Key.F9: return num(20); case Key.F10: return num(21); case Key.F11: return num(23); case Key.F12: return num(24);
            }
            if (ctrl && !alt) { if (k >= Key.A && k <= Key.Z) return ((char)(k - Key.A + 1)).ToString(); if (k == Key.Space) return "\0"; if (k == Key.OemOpenBrackets) return esc; if (k == Key.OemPipe || k == Key.OemBackslash) return "\x1c"; if (k == Key.OemCloseBrackets) return "\x1d"; if (k == Key.OemMinus) return "\x1f"; } if (alt && !ctrl && k >= Key.A && k <= Key.Z) { char c = (char)('a' + (k - Key.A)); return esc + (shift ? char.ToUpperInvariant(c) : c); } return null;
        }
        public void Paste() { string s = null; try { if (Clipboard.ContainsText()) s = Clipboard.GetText(); } catch (COMException) { Say("Буфер обмена занят, попробуйте ещё раз"); } if (s != null) Put(s); }
        // Управляющие знаки из чужого текста не проходят: иначе вставка могла бы сама нажать что-нибудь лишнее.
        public void Put(string s)
        {
            if (pty == null) return; s = new string(s.Replace("\r\n", "\r").Replace('\n', '\r').Where(c => c == '\r' || c == '\t' || !char.IsControl(c)).ToArray()); if (s.Length == 0) return; bool safe = pty.Screen.Bracket; if (!safe) { s = s.TrimEnd('\r'); if (s.IndexOf('\r') >= 0 && !Ask("Здесь несколько строк. Консоль выполнит их сразу, одну за другой. Вставить?")) return; } Type(safe ? "\x1b[200~" + s + "\x1b[201~" : s);
        }
        void Copy() { if (bl < 0) return; int l1 = al, c1 = ac, l2 = bl, c2 = bc; Order(ref l1, ref c1, ref l2, ref c2); string s; lock (pty.Screen) s = pty.Screen.Text(l1, c1, l2, c2); if (s.Length == 0) return; try { Clipboard.SetDataObject(s, true); bl = -1; InvalidateVisual(); Say("Скопировано"); } catch (COMException) { Say("Буфер обмена занят, попробуйте ещё раз"); } }

        // ---- мышь: выделить, прокрутить, правой кнопкой скопировать или вставить ----
        static void Order(ref int l1, ref int c1, ref int l2, ref int c2) { if (l2 < l1 || l2 == l1 && c2 < c1) { int l = l1, c = c1; l1 = l2; c1 = c2; l2 = l; c2 = c; } }
        static bool In(int l, int c, int l1, int c1, int l2, int c2) { return (l > l1 || l == l1 && c >= c1) && (l < l2 || l == l2 && c <= c2); }
        void At(MouseEventArgs e, out int l, out int c) { Point p = e.GetPosition(this); int y = Math.Max(0, Math.Min(pty.Screen.H - 1, (int)Math.Floor((p.Y - 4) / ch))); c = Math.Max(0, Math.Min(pty.Screen.W - 1, (int)Math.Floor((p.X - 6) / cw))); lock (pty.Screen) l = pty.Screen.Old.Count - back + y; }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); e.Handled = true; if (pty == null) return; At(e, out al, out ac); bl = -1; if (e.ClickCount == 2) Word(); picking = CaptureMouse(); InvalidateVisual(); }
        void Word() { lock (pty.Screen) { TermLine t = pty.Screen.Line(al); if (t == null || ac >= t.C.Length || t.C[ac].Ch <= 32) return; int a = ac, b = ac; while (a > 0 && (t.C[a - 1].Ch > 32 || t.C[a - 1].Ch == -1)) a--; while (b < t.C.Length - 1 && (t.C[b + 1].Ch > 32 || t.C[b + 1].Ch == -1)) b++; ac = a; bl = al; bc = b; } }
        protected override void OnMouseMove(MouseEventArgs e) { if (!picking || pty == null) return; int l, c; At(e, out l, out c); if (bl < 0 && l == al && c == ac) return; bl = l; bc = c; InvalidateVisual(); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (picking) { picking = false; ReleaseMouseCapture(); e.Handled = true; } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { picking = false; }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { e.Handled = true; Focus(); if (pty == null) return; if (bl >= 0) Copy(); else Paste(); }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { e.Handled = true; if (pty == null) return; int n = Math.Max(1, Math.Abs(e.Delta) / 40); if (pty.Screen.Alt) { string s = Keyed(e.Delta > 0 ? Key.Up : Key.Down, false, false, false, pty.Screen.AppKeys); pty.Send(string.Concat(Enumerable.Repeat(s, n))); } else Shift(back + (e.Delta > 0 ? n : -n)); }
    }
}
