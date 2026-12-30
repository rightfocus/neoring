// Управление мышью и клавиатурой с телефона или планшета.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace NeoRingLink
{
    static class Input
    {
        [StructLayout(LayoutKind.Sequential)] struct MOUSE { public int dx, dy, data; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEY { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MOUSE m; [FieldOffset(0)] public KEY k; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
        public static string LogFile; // в режиме проверки события пишутся сюда и компьютером не управляют
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        static readonly object gate = new object();

        static void Send(string log, params INPUT[] i)
        {
            if (LogFile != null) { lock (gate) File.AppendAllText(LogFile, log + "\r\n"); return; }
            SendInput((uint)i.Length, i, Marshal.SizeOf(typeof(INPUT)));
        }
        static INPUT M(int dx, int dy, int data, uint f) { var i = new INPUT(); i.u.m = new MOUSE { dx = dx, dy = dy, data = data, flags = f }; return i; }
        static INPUT K(ushort vk, ushort scan, uint f) { var i = new INPUT { type = 1 }; i.u.k = new KEY { vk = vk, scan = scan, flags = f }; return i; }
        public static void Move(int dx, int dy) { if (dx != 0 || dy != 0) Send("move " + dx + " " + dy, M(dx, dy, 0, 1)); }
        public static void Button(int b, bool down) { if (b == 1 && down) NeoRing.DrawWindow.Phone1(); uint[] f = { 2, 4, 8, 0x10, 0x20, 0x40 }; Send("button " + b + " " + down, M(0, 0, 0, f[b * 2 + (down ? 0 : 1)])); }
        public static void Note(string s) { if (LogFile != null) lock (gate) File.AppendAllText(LogFile, s + "\r\n"); }
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        // Ставит настоящую мышь в точку экрана.
        public static void At(int x, int y)
        {
            int l = GetSystemMetrics(76), t = GetSystemMetrics(77), w = Math.Max(2, GetSystemMetrics(78)), h = Math.Max(2, GetSystemMetrics(79));
            Send("at " + x + " " + y, M((int)Math.Ceiling((x - l) * 65536.0 / w), (int)Math.Ceiling((y - t) * 65536.0 / h), 0, 0xC001));
        }
        public static void Wheel(int d, bool side) { Send((side ? "hwheel " : "wheel ") + d, M(0, 0, d, side ? 0x1000u : 0x800u)); }
        public static void Key(int vk, bool down)
        {
            // Стрелки, Win, Home и подобные клавиши «расширенные», иначе Windows примет их за цифровой блок.
            // Код самой клавиши нужен играм: многие смотрят только на него.
            bool ext = vk >= 0x21 && vk <= 0x2E || vk == 0x5B || vk >= 0xA6 && vk <= 0xB7;
            Send("key " + vk.ToString("X2") + " " + down, K((ushort)vk, (ushort)MapVirtualKey((uint)vk, 0), (ext ? 1u : 0) | (down ? 0 : 2u)));
        }
        public static void Type(string s)
        {
            foreach (char c in s)
                if (c == '\n') { Key(0x0D, true); Key(0x0D, false); }
                else Send("char " + c, K(0, c, 4), K(0, c, 6));
        }
        // Проверка, что Windows принимает структуру: сдвиг на ноль и несуществующая клавиша.
        public static bool SelfTest() { return SendInput(3, new[] { M(0, 0, 0, 1), K(0xE8, 0, 0), K(0xE8, 0, 2) }, Marshal.SizeOf(typeof(INPUT))) == 3; }
    }

    // Поток коротких сообщений. Ключи у каждого сеанса свои, порядковый номер входит в подпись, поэтому повторить чужую запись нельзя.
    // Кадр: длина(2) шифртекст подпись(16)
    class Channel : IDisposable
    {
        readonly Stream s; readonly HMACSHA256 inEnc, inMac, outEnc, outMac; ulong inN, outN;
        public Channel(Stream stream, byte[] key, byte[] a, byte[] b) { s = stream; inEnc = K(key, "c-enc", a, b); inMac = K(key, "c-mac", a, b); outEnc = K(key, "s-enc", a, b); outMac = K(key, "s-mac", a, b); }
        static HMACSHA256 K(byte[] key, string label, byte[] a, byte[] b) { using (var h = new HMACSHA256(key)) return new HMACSHA256(h.ComputeHash(Encoding.ASCII.GetBytes(label).Concat(a).Concat(b).ToArray())); }
        static byte[] Num(ulong n) { var b = new byte[8]; for (int i = 0; i < 8; i++) b[i] = (byte)(n >> (56 - 8 * i)); return b; }
        static void Mask(HMACSHA256 k, ulong n, byte[] d)
        {
            for (int o = 0; o < d.Length; o += 32)
            {
                byte[] p = k.ComputeHash(Num(n).Concat(new[] { (byte)(o / 32) }).ToArray());
                for (int i = 0; i < 32 && o + i < d.Length; i++) d[o + i] ^= p[i];
            }
        }
        byte[] Exact(int n) { var b = new byte[n]; for (int i = 0; i < n; ) { int k = s.Read(b, i, n - i); if (k <= 0) throw new EndOfStreamException(); i += k; } return b; }
        public byte[] Read()
        {
            byte[] h = Exact(2); int len = h[0] << 8 | h[1];
            if (len < 1 || len > 4096) throw new IOException("bad frame");
            byte[] d = Exact(len), m = Exact(16), good = inMac.ComputeHash(Num(inN).Concat(h).Concat(d).ToArray());
            int diff = 0; for (int i = 0; i < 16; i++) diff |= m[i] ^ good[i];
            if (diff != 0) throw new IOException("bad mac");
            Mask(inEnc, inN++, d);
            return d;
        }
        public void Write(byte[] p)
        {
            byte[] d = (byte[])p.Clone(), h = { (byte)(d.Length >> 8), (byte)d.Length };
            Mask(outEnc, outN, d);
            byte[] all = h.Concat(d).Concat(outMac.ComputeHash(Num(outN++).Concat(h).Concat(d).ToArray()).Take(16)).ToArray();
            s.Write(all, 0, all.Length);
        }
        public void Dispose() { inEnc.Dispose(); inMac.Dispose(); outEnc.Dispose(); outMac.Dispose(); }
    }

    // Курсор под джойстиком: место помним с долями точки и ставим его прямо туда, поэтому ускорение мыши Windows не меняет скорость.
    class Glide
    {
        double x, y; bool on; long seen; int stuck; readonly List<long> mine = new List<long>(); // mine: куда ставили в последние разы; stuck: сколько раз подряд курсор не послушался, значит, он упёрся
        static long Key(int a, int b) { return (long)a << 32 | (uint)b; }
        public int L, T, R, B; /* край экранов: дальше не копим, чтобы курсор сразу шёл обратно */ public void Rest() { on = false; mine.Clear(); }
        // px, py: где курсор сейчас. Если его увела обычная мышь или край экрана, продолжаем с нового места. Своё недавнее место значит, что Windows ещё не успела.
        public bool Step(int px, int py, double dx, double dy, out int nx, out int ny)
        {
            long k = Key(px, py); stuck = on && k == seen && mine.Count > 0 && k != mine[mine.Count - 1] ? stuck + 1 : 0; seen = k;
            if (!on || stuck > 5 || !mine.Contains(k)) { stuck = 0; x = px; y = py; on = true; mine.Clear(); mine.Add(k); }
            int ox = (int)Math.Round(x), oy = (int)Math.Round(y); x += dx; y += dy; if (R > L && B > T) { x = Math.Max(L, Math.Min(R - 1, x)); y = Math.Max(T, Math.Min(B - 1, y)); } nx = (int)Math.Round(x); ny = (int)Math.Round(y); if (nx == ox && ny == oy) return false;
            mine.Add(Key(nx, ny)); if (mine.Count > 8) mine.RemoveAt(0); return true;
        }
        // Экран меняется через равные промежутки, а поток просыпается чуть раньше или позже. Считаем целыми кадрами, чтобы шаги были одинаковыми.
        double frame, debt; // debt: набежавшая разница с настоящим временем, отдаём её понемногу
        public double Even(double dt)
        {
            if (dt < .003 || dt > .05) return dt; if (frame == 0) { frame = dt; return dt; }
            double n = Math.Round(dt / frame); if (n < 1 || Math.Abs(dt - n * frame) > .3 * frame) { frame += (dt - frame) * .1; return dt; }
            frame += (dt / n - frame) * .05; debt += dt - n * frame; double back = debt * .1; debt -= back; return n * frame + back;
        }
    }

    static class Remote
    {
        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct RC { public int l, t, r, b; }
        [StructLayout(LayoutKind.Sequential)] struct LOOK { public int size, flags; public IntPtr cursor; public PT at; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out PT p);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref LOOK i);
        [DllImport("user32.dll")] static extern bool GetClipCursor(out RC r);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        static readonly uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        // Игра прячет курсор или запирает его в окне и слушает только сдвиги мыши. Наше «Рисование» тоже прячет курсор, но это не игра.
        static bool Game()
        {
            var i = new LOOK(); i.size = Marshal.SizeOf(i); RC r; bool shut = GetClipCursor(out r) && (r.r - r.l < GetSystemMetrics(0) || r.b - r.t < GetSystemMetrics(1));
            if (!shut && (!GetCursorInfo(ref i) || i.flags != 0)) return false; uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); return pid != me;
        }
        // Ждёт следующего кадра экрана: один шаг курсора на кадр, без дрожи.
        static void Frame()
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); int bad = 1; try { bad = DwmFlush(); } catch (DllNotFoundException) { } if (bad != 0 || w.Elapsed.TotalMilliseconds < .5) Thread.Sleep(5);
        }
        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [StructLayout(LayoutKind.Sequential)] struct MEM { public int size; public uint load; public ulong a, b, c, d, e, f, g; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEM m);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        public static volatile bool Allowed = true;
        static TcpClient current;

        static int Short(byte[] d, int i) { return (short)(d[i] << 8 | d[i + 1]); }

        public static void Serve(TcpClient c, Channel ch)
        {
            // Управляет только одно устройство: новое подключение вытесняет старое.
            TcpClient old = Interlocked.Exchange(ref current, c);
            if (old != null) old.Close();
            c.NoDelay = true; c.ReceiveTimeout = 5000; // телефон шлёт сигнал каждую секунду
            var buttons = new HashSet<int>(); var keys = new HashSet<int>();
            object gate = new object(); double vx = 0, vy = 0; int stamp = 0; bool live = true, two = false, pad = false; // two: телефон ведёт второй курсор
            var tick = new Thread(delegate()
            {
                // Джойстик задаёт скорость, а курсор плавно ведёт сам компьютер: задержки сети не дают рывков.
                timeBeginPeriod(1); Second.Aware(); var glide = new Glide(); bool game = false, idle = true;
                double fx = 0, fy = 0; var w = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
                while (live)
                {
                    if (idle || game) Thread.Sleep(4); else Frame();
                    double now = w.Elapsed.TotalSeconds, dt = Math.Min(.05, now - last); last = now; if (!idle && !game) dt = glide.Even(dt); double sx, sy;
                    lock (gate)
                    {
                        if (Environment.TickCount - stamp > 400 || vx == 0 && vy == 0) { vx = vy = fx = fy = 0; idle = true; glide.Rest(); continue; }
                        sx = vx * dt; sy = vy * dt;
                    }
                    idle = false; game = !two && Input.LogFile == null && Game(); PT p;
                    if (!two && !game && Input.LogFile == null && GetCursorPos(out p)) { int nx, ny; glide.L = GetSystemMetrics(76); glide.T = GetSystemMetrics(77); glide.R = glide.L + GetSystemMetrics(78); glide.B = glide.T + GetSystemMetrics(79); if (glide.Step(p.x, p.y, sx, sy, out nx, out ny)) Input.At(nx, ny); continue; }
                    glide.Rest(); fx += sx; fy += sy;
                    int x = (int)fx, y = (int)fy; fx -= x; fy -= y;
                    if (two) Second.Move(x, y); else Input.Move(x, y);
                }
                timeEndPeriod(1);
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            var stats = new Thread(delegate()
            {
                long i0, k0, u0, i1, k1, u1; GetSystemTimes(out i0, out k0, out u0);
                try
                {
                    while (live)
                    {
                        Thread.Sleep(1000);
                        GetSystemTimes(out i1, out k1, out u1);
                        double total = (k1 - k0) + (u1 - u0); int cpu = total <= 0 ? 0 : (int)(100 * (1 - (i1 - i0) / total)); i0 = i1; k0 = k1; u0 = u1;
                        var m = new MEM(); m.size = Marshal.SizeOf(m); GlobalMemoryStatusEx(ref m);
                        var t = new StringBuilder(120); if (Input.LogFile != null) t.Append("Рабочий стол"); else GetWindowText(GetForegroundWindow(), t, 120);
                        lock (ch) ch.Write(new byte[] { 1, (byte)Math.Max(0, Math.Min(100, cpu)), (byte)m.load }.Concat(Encoding.UTF8.GetBytes(t.ToString())).ToArray());
                    }
                }
                catch (IOException) { } catch (ObjectDisposedException) { }
            }) { IsBackground = true };
            Action<byte[]> tennis = b => { lock (ch) ch.Write(b); }; tick.Start(); stats.Start();
            try
            {
                while (Allowed)
                {
                    byte[] d = ch.Read();
                    switch (d[0])
                    {
                        case 9: Desk.ShowRing(); break;
                        case 12: { bool eats = NeoRing.GamePad.Frame(d); if (eats != pad) { pad = eats; lock (ch) ch.Write(new byte[] { 4, (byte)(eats ? 1 : 0), 0 }); } break; } // плавный руль и джойстик. Ответ: читает ли их сейчас игра
                        case 14: NeoRing.TennisLink.Frame(d, tennis); break; // телефон вместо ракетки
                        case 11: { int got = 0; if (d[1] != 0) got = Second.Carry.Take(two); else Second.Carry.Drop(); lock (ch) ch.Write(new byte[] { 3, (byte)got, 0 }); break; } // взять окно под курсором или отпустить
                        case 10:
                            Second.Carry.Drop();
                            foreach (int b in buttons) if (two) Second.Button(b, false); else Input.Button(b, false); buttons.Clear();
                            two = d[1] != 0 && Second.Show(); if (!two) Second.Hide(); lock (ch) ch.Write(new byte[] { 2, (byte)(two ? 1 : 0), 0 }); break;
                        case 1: if (two) Second.Move(Short(d, 1), Short(d, 3)); else Input.Move(Short(d, 1), Short(d, 3)); break;
                        case 2: if (d[1] > 2) break; if (d[2] != 0) buttons.Add(d[1]); else buttons.Remove(d[1]); if (two) Second.Button(d[1], d[2] != 0); else Input.Button(d[1], d[2] != 0); break;
                        case 3: if (two) Second.Wheel(Short(d, 1), false); else Input.Wheel(Short(d, 1), false); break;
                        case 4: if (two) Second.Wheel(Short(d, 1), true); else Input.Wheel(Short(d, 1), true); break;
                        case 5: if (d[2] != 0) keys.Add(d[1]); else keys.Remove(d[1]); Input.Key(d[1], d[2] != 0); break;
                        case 6: Input.Type(Encoding.UTF8.GetString(d, 1, d.Length - 1)); break;
                        case 7: lock (gate) { vx = Short(d, 1); vy = Short(d, 3); stamp = Environment.TickCount; } break;
                    }
                }
            }
            finally
            {
                live = false; NeoRing.TennisLink.Gone(tennis); NeoRing.GamePad.Frame(new byte[] { 12, 0 }); tick.Join(500); Second.Carry.Drop();
                if (two) Second.Hide(); else foreach (int b in buttons) Input.Button(b, false); // связь пропала: ничего не оставляем зажатым
                foreach (int k in keys) Input.Key(k, false);
                c.Close(); stats.Join(1500);
                Interlocked.CompareExchange(ref current, null, c);
                ch.Dispose();
            }
        }
        public static void Stop() { TcpClient c = current; if (c != null) c.Close(); }
    }
}
