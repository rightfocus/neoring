// Загрузка процессора и памяти под кольцом. Замер идёт, только пока кольцо рисуется.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace NeoRing
{
    static class Load1
    {
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user); // kernel включает простой
        [StructLayout(LayoutKind.Sequential)] struct MEM { public int Size, Used; public long A, B, C, D, E, F, G; } [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEM m);
        // Сколько процентов оперативной памяти занято, как в диспетчере задач; -1: Windows не ответила.
        public static int Memory { get { var m = new MEM { Size = Marshal.SizeOf(typeof(MEM)) }; return GlobalMemoryStatusEx(ref m) ? m.Used : -1; } }
        // Сколько памяти занимает сам NeoRing вместе со своими помощниками: браузером внутри окон, консолью и ИИ, которых он запустил. В мегабайтах; -1: ещё не посчитано.
        [StructLayout(LayoutKind.Sequential)] struct PMC { public int Size, Faults; public IntPtr PeakSet, Set, A, B, C, D, Page, PeakPage, Private, Own; public ulong Shared; } [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")] static extern bool Counters(IntPtr p, ref PMC c, int size);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ENTRY { public int Size, Usage, Id; public IntPtr Heap; public int Module, Threads, Parent, Pri, Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe; }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(int flags, int id); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr s, ref ENTRY e); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr s, ref ENTRY e);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h); [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long born, out long end, out long k, out long u);
        static readonly HashSet<string> Helpers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "msedgewebview2.exe", "claude.exe", "grok.exe", "node.exe", "conhost.exe", "cmd.exe", "powershell.exe" };
        static volatile int own = -1; static int busy, ownAt;
        public static int Own { get { if ((own < 0 || Environment.TickCount - ownAt > 2000) && Interlocked.Exchange(ref busy, 1) == 0) ThreadPool.QueueUserWorkItem(delegate { try { own = (int)(Taken() >> 20); } catch (Exception) { } ownAt = Environment.TickCount; busy = 0; }); return own; } }
        public static string OwnText { get { int m = Own; return m < 0 ? "…" : m < 1000 ? m + " МБ" : (m / 1024.0).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + " ГБ"; } }
        static long One(int id, ref long since)
        {
            IntPtr h = OpenProcess(0x1000, false, id); if (h == IntPtr.Zero) return 0; try { long born, a, b, c; if (!GetProcessTimes(h, out born, out a, out b, out c) || born < since) return -1; since = born; var m = new PMC(); m.Size = Marshal.SizeOf(typeof(PMC)); if (Counters(h, ref m, m.Size)) return (long)m.Own; m.Size -= IntPtr.Size + 8; return Counters(h, ref m, m.Size) ? (long)m.Set : 0; } finally { CloseHandle(h); }
        }
        static long Taken()
        {
            var kids = new List<ENTRY>(); IntPtr s = CreateToolhelp32Snapshot(2, 0); if (s != new IntPtr(-1)) { var e = new ENTRY { Size = Marshal.SizeOf(typeof(ENTRY)) }; for (bool ok = Process32FirstW(s, ref e); ok; ok = Process32NextW(s, ref e)) if (Helpers.Contains(e.Exe)) kids.Add(e); CloseHandle(s); }
            int me = System.Diagnostics.Process.GetCurrentProcess().Id; long start = 0, sum = One(me, ref start); var line = new Queue<KeyValuePair<int, long>>(); line.Enqueue(new KeyValuePair<int, long>(me, start)); var met = new HashSet<int> { me };
            while (line.Count > 0) { var p = line.Dequeue(); foreach (ENTRY k in kids) { if (k.Parent != p.Key || met.Contains(k.Id)) continue; long born = p.Value, m = One(k.Id, ref born); if (m < 0) continue; met.Add(k.Id); sum += m; line.Enqueue(new KeyValuePair<int, long>(k.Id, born)); } } return sum; // родитель старше ребёнка: номера программ Windows использует повторно
        }
        static long idle, all; static DateTime at; static int now = -1;
        static bool Read(out long i, out long a) { long k, u; bool ok = GetSystemTimes(out i, out k, out u); a = k + u; return ok; }
        // Кольцо открылось: прежний замер устарел.
        public static void Begin() { now = -1; at = Read(out idle, out all) ? DateTime.UtcNow : DateTime.MinValue; }
        // Проценты всех ядер вместе за последнюю секунду; -1: ещё не посчитано.
        public static int Percent
        {
            get
            {
                DateTime t = DateTime.UtcNow; if (t >= at && (t - at).TotalMilliseconds < (now < 0 ? 400 : 950)) return now; long i, a; if (!Read(out i, out a)) return -1;
                if (at != DateTime.MinValue && a > all) now = (int)Math.Round(Math.Max(0, Math.Min(100, 100.0 - (i - idle) * 100.0 / (a - all)))); idle = i; all = a; at = t; return now;
            }
        }
    }
}
