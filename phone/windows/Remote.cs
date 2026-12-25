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
        public static void Button(int b, bool down) { uint[] f = { 2, 4, 8, 0x10, 0x20, 0x40 }; Send("button " + b + " " + down, M(0, 0, 0, f[b * 2 + (down ? 0 : 1)])); }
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

    static class Remote
    {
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
            object gate = new object(); double vx = 0, vy = 0; int stamp = 0; bool live = true;
            var tick = new Thread(delegate()
            {
                // Джойстик задаёт скорость, а курсор плавно ведёт сам компьютер: задержки сети не дают рывков.
                timeBeginPeriod(1);
                double fx = 0, fy = 0; var w = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
                while (live)
                {
                    Thread.Sleep(7);
                    double now = w.Elapsed.TotalSeconds, dt = Math.Min(.05, now - last); last = now;
                    lock (gate)
                    {
                        if (Environment.TickCount - stamp > 400 || vx == 0 && vy == 0) { vx = vy = fx = fy = 0; continue; }
                        fx += vx * dt; fy += vy * dt;
                    }
                    int x = (int)fx, y = (int)fy; fx -= x; fy -= y;
                    Input.Move(x, y);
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
                        ch.Write(new byte[] { 1, (byte)Math.Max(0, Math.Min(100, cpu)), (byte)m.load }.Concat(Encoding.UTF8.GetBytes(t.ToString())).ToArray());
                    }
                }
                catch (IOException) { } catch (ObjectDisposedException) { }
            }) { IsBackground = true };
            tick.Start(); stats.Start();
            try
            {
                while (Allowed)
                {
                    byte[] d = ch.Read();
                    switch (d[0])
                    {
                        case 9: Desk.ShowRing(); break;
                        case 1: Input.Move(Short(d, 1), Short(d, 3)); break;
                        case 2: if (d[1] > 2) break; if (d[2] != 0) buttons.Add(d[1]); else buttons.Remove(d[1]); Input.Button(d[1], d[2] != 0); break;
                        case 3: Input.Wheel(Short(d, 1), false); break;
                        case 4: Input.Wheel(Short(d, 1), true); break;
                        case 5: if (d[2] != 0) keys.Add(d[1]); else keys.Remove(d[1]); Input.Key(d[1], d[2] != 0); break;
                        case 6: Input.Type(Encoding.UTF8.GetString(d, 1, d.Length - 1)); break;
                        case 7: lock (gate) { vx = Short(d, 1); vy = Short(d, 3); stamp = Environment.TickCount; } break;
                    }
                }
            }
            finally
            {
                live = false; tick.Join(500);
                foreach (int b in buttons) Input.Button(b, false); // связь пропала: ничего не оставляем зажатым
                foreach (int k in keys) Input.Key(k, false);
                c.Close(); stats.Join(1500);
                Interlocked.CompareExchange(ref current, null, c);
                ch.Dispose();
            }
        }
        public static void Stop() { TcpClient c = current; if (c != null) c.Close(); }
    }
}
