// Звук студии: драйвер ASIO, чтение mp3, захват звука других программ, дорожки, запись и сведение.
// Окон здесь нет, только звук. Всё, что вызывает драйвер (Mixer.Process), работает без выделения памяти и без ожиданий: иначе звук затрещит.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NeoRing
{
    // Методы COM по номеру в таблице: у ASIO нет обычного описания, а у звука Windows оно огромное.
    static class Com
    {
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid c, IntPtr outer, int ctx, ref Guid i, out IntPtr p);
        public delegate int F0(IntPtr t);
        public delegate int FP(IntPtr t, IntPtr a);
        public delegate int FO(IntPtr t, out IntPtr a);
        public delegate int FN(IntPtr t, out int a);
        public delegate int FI(IntPtr t, int a);
        public delegate int FL(IntPtr t, long a);
        public delegate int FD(IntPtr t, double a);
        public delegate int FR(IntPtr t, out double a);
        public delegate int FNN(IntPtr t, out int a, out int b);
        public delegate int FNNNN(IntPtr t, out int a, out int b, out int c, out int d);
        public delegate int FII(IntPtr t, int a, int b);
        public delegate int FNO(IntPtr t, out int a, out IntPtr b);
        public delegate int FIO(IntPtr t, int a, out IntPtr b);
        public delegate int FIP(IntPtr t, int a, IntPtr b);
        public delegate int FIIO(IntPtr t, int a, int b, out IntPtr c);
        public delegate int FGN(IntPtr t, ref Guid g, out int a);
        public delegate int FGI(IntPtr t, ref Guid g, int a);
        public delegate int FGL(IntPtr t, ref Guid g, long a);
        public delegate int FGG(IntPtr t, ref Guid g, ref Guid a);
        public delegate int FGO(IntPtr t, ref Guid g, out IntPtr a);
        public delegate int FPN(IntPtr t, IntPtr a, out int n);
        public delegate int FIPP(IntPtr t, int a, IntPtr b, IntPtr c);
        public delegate int FCreate(IntPtr t, IntPtr info, int count, int size, IntPtr calls);
        public delegate int FActivate(IntPtr t, ref Guid g, int ctx, IntPtr p, out IntPtr o);
        public delegate int FInit(IntPtr t, int share, int flags, long duration, long period, IntPtr format, IntPtr session);
        public delegate int FRead(IntPtr t, int stream, int flags, out int actual, out int state, out long time, out IntPtr sample);
        public delegate int FLock(IntPtr t, out IntPtr data, out int max, out int now);
        public delegate int FCapture(IntPtr t, out IntPtr data, out int frames, out int flags, IntPtr a, IntPtr b);
        public delegate int FKey(IntPtr t, ref PropKey k, IntPtr v);
        [StructLayout(LayoutKind.Sequential)] public struct PropKey { public Guid Id; public int N; }

        public static T Get<T>(IntPtr p, int slot) where T : class { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p), slot * IntPtr.Size), typeof(T)); }
        public static int Make(Guid c, Guid i, out IntPtr p) { return CoCreateInstance(ref c, IntPtr.Zero, 1, ref i, out p); }
        public static void Drop(ref IntPtr p) { IntPtr q = p; p = IntPtr.Zero; if (q != IntPtr.Zero) Marshal.Release(q); }
        public static void Check(int hr, string what) { if (hr < 0) throw new InvalidOperationException(what + " (" + hr.ToString("X8") + ")"); }
    }

    // ---- драйвер ASIO ----
    class AsioDriver { public string Name; public Guid Id; public override string ToString() { return Name; } }

    // Все вызовы, кроме Switch, идут из одного и того же потока STA: так требуют драйверы.
    class Asio : IDisposable
    {
        public static Func<Guid, IntPtr> Make = delegate(Guid id) { IntPtr p; int hr = Com.Make(id, id, out p); if (hr < 0) throw new InvalidOperationException("Драйвер не загрузился (" + hr.ToString("X8") + ")."); return p; };
        public static List<AsioDriver> All()
        {
            var l = new List<AsioDriver>();
            using (var root = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Environment.Is64BitProcess ? Microsoft.Win32.RegistryView.Registry64 : Microsoft.Win32.RegistryView.Registry32)) using (var k = root.OpenSubKey(@"SOFTWARE\ASIO"))
                if (k != null) foreach (string n in k.GetSubKeyNames()) using (var d = k.OpenSubKey(n))
                {
                    Guid g; if (d == null || !Guid.TryParse(d.GetValue("CLSID") as string, out g)) continue;
                    using (var c = root.OpenSubKey(@"SOFTWARE\Classes\CLSID\" + g.ToString("B") + @"\InprocServer32")) if (c == null) continue; // драйвер удалили, а запись осталась
                    l.Add(new AsioDriver { Name = d.GetValue("Description") as string ?? n, Id = g });
                }
            return l;
        }

        [StructLayout(LayoutKind.Sequential)] struct Calls { public IntPtr Switch, Changed, Message, SwitchTime; }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void OnSwitch(int half, int direct);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void OnRate(double rate);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int OnMessage(int what, int value, IntPtr data, IntPtr opt);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr OnSwitchTime(IntPtr time, int half, int direct);
        static readonly List<object> alive = new List<object>(); // драйвер может позвать нас и чуть позже остановки
        IntPtr me, info, calls; bool made, running, tells; volatile bool live; Com.F0 ready; int inside;
        int[] kinds; IntPtr[][] halves; float[][] ins, outs; int[] ints; short[] shorts; byte[] bytes; Action<float[][], float[][], int> work;
        public readonly string[] Ins, Outs; public readonly int Min, Max, Best, Step; public int Size, InLag, OutLag; public double Rate;
        // Драйвер просит включить его заново: сменили буфер в его панели или переподключили карту. Вызывается не из потока окна.
        public Action Again; public volatile string Fault;

        public Asio(Guid id, IntPtr window)
        {
            me = Make(id);
            try
            {
                if (Com.Get<Com.FP>(me, 3)(me, window) == 0) { string e = Text(6); throw new InvalidOperationException("Драйвер не включился" + (e.Length > 0 ? ": " + e : ". Проверьте, подключена ли звуковая карта.")); }
                int a, b; Need(Com.Get<Com.FNN>(me, 9)(me, out a, out b), "Драйвер не назвал свои входы"); if (b < 1) throw new InvalidOperationException("У этого драйвера нет выхода звука."); Ins = Enumerable.Range(0, a).Select(i => Name(i, true)).ToArray(); Outs = Enumerable.Range(0, b).Select(i => Name(i, false)).ToArray();
                Need(Com.Get<Com.FNNNN>(me, 11)(me, out Min, out Max, out Best, out Step), "Драйвер не назвал длину буфера");
            }
            catch (Exception) { Com.Drop(ref me); throw; }
        }
        string Text(int slot) { IntPtr s = Marshal.AllocHGlobal(512); try { for (int i = 0; i < 512; i += 4) Marshal.WriteInt32(s, i, 0); Com.Get<Com.FP>(me, slot)(me, s); return (Marshal.PtrToStringAnsi(s) ?? "").Trim(); } finally { Marshal.FreeHGlobal(s); } }
        void Need(int r, string what) { if (r != 0 && r != 0x3f4847a0) { string e = Text(6); throw new InvalidOperationException(what + (e.Length > 0 ? ": " + e : " (" + r + ")")); } }
        int Kind(int n, bool input, out string name)
        {
            IntPtr b = Marshal.AllocHGlobal(64); try { for (int i = 0; i < 64; i += 4) Marshal.WriteInt32(b, i, 0); Marshal.WriteInt32(b, 0, n); Marshal.WriteInt32(b, 4, input ? 1 : 0); Need(Com.Get<Com.FP>(me, 18)(me, b), "Драйвер не описал канал"); name = (Marshal.PtrToStringAnsi(b + 20) ?? "").Trim(); return Marshal.ReadInt32(b, 16); }
            finally { Marshal.FreeHGlobal(b); }
        }
        string Name(int n, bool input) { string s; Kind(n, input, out s); return s.Length > 0 ? s : (input ? "Вход " : "Выход ") + (n + 1); }
        public bool Can(int rate) { int r = Com.Get<Com.FD>(me, 12)(me, rate); return r == 0 || r == 0x3f4847a0; }
        // Ближайшая длина буфера, которую драйвер разрешает.
        public int Fit(int want)
        {
            int n = Math.Max(Min, Math.Min(Max, want)); if (Min == Max) return Min;
            if (Step > 0) return Math.Min(Max, Min + (n - Min + Step / 2) / Step * Step);
            var l = new List<int> { Min, Max, Best }; for (int p = 16; p <= Max; p *= 2) if (p >= Min) l.Add(p); return l.OrderBy(x => Math.Abs(x - n)).First();
        }
        public void Panel() { Com.Get<Com.F0>(me, 21)(me); }

        // input и output: номера каналов. work получает звук входов и заполняет выходы.
        public void Start(int rate, int size, int[] input, int[] output, Action<float[][], float[][], int> work)
        {
            double now; if (Com.Get<Com.FR>(me, 13)(me, out now) != 0 || Math.Abs(now - rate) > .5) { if (!Can(rate)) throw new InvalidOperationException("Драйвер не умеет частоту " + rate + " Гц."); Need(Com.Get<Com.FD>(me, 14)(me, rate), "Частота не поменялась"); }
            Rate = rate; Size = Fit(size); this.work = work; int n = input.Length + output.Length; if (Size > Mixer.Most) throw new InvalidOperationException("У драйвера слишком длинный буфер. Уменьшите его в панели драйвера.");
            info = Marshal.AllocHGlobal(24 * n); for (int i = 0; i < n; i++) { bool w = i < input.Length; Marshal.WriteInt32(info, i * 24, w ? 1 : 0); Marshal.WriteInt32(info, i * 24 + 4, w ? input[i] : output[i - input.Length]); Marshal.WriteInt64(info, i * 24 + 8, 0); Marshal.WriteInt64(info, i * 24 + 16, 0); }
            OnSwitch a = Switch; OnRate b = delegate { Ask(); }; OnMessage c = Message; OnSwitchTime d = delegate(IntPtr t, int half, int direct) { Switch(half, direct); return IntPtr.Zero; }; lock (alive) alive.Add(new object[] { a, b, c, d });
            calls = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Calls))); Marshal.StructureToPtr(new Calls { Switch = Marshal.GetFunctionPointerForDelegate(a), Changed = Marshal.GetFunctionPointerForDelegate(b), Message = Marshal.GetFunctionPointerForDelegate(c), SwitchTime = Marshal.GetFunctionPointerForDelegate(d) }, calls, false);
            Need(Com.Get<Com.FCreate>(me, 19)(me, info, n, Size, calls), "Драйвер не дал звук с такими настройками"); made = true;
            kinds = new int[n]; halves = new IntPtr[n][]; string s; ints = new int[Size]; shorts = new short[Size]; bytes = new byte[Size * 4];
            for (int i = 0; i < n; i++)
            {
                bool w = i < input.Length; kinds[i] = Kind(w ? input[i] : output[i - input.Length], w, out s); if (Bytes(kinds[i]) == 0) throw new InvalidOperationException("Драйвер отдаёт звук в незнакомом виде (" + kinds[i] + ").");
                halves[i] = new[] { Marshal.ReadIntPtr(info, i * 24 + 8), Marshal.ReadIntPtr(info, i * 24 + 16) }; if (!w) foreach (IntPtr p in halves[i]) Marshal.Copy(bytes, 0, p, Size * Bytes(kinds[i])); // до первого звука должна быть тишина
            }
            ins = input.Select(x => new float[Size]).ToArray(); outs = output.Select(x => new float[Size]).ToArray(); Com.Get<Com.FNN>(me, 10)(me, out InLag, out OutLag);
            ready = Com.Get<Com.F0>(me, 23); tells = ready(me) == 0; live = true; Need(Com.Get<Com.F0>(me, 7)(me), "Звук не пошёл"); running = true;
        }
        void Ask() { var a = Again; if (a != null && live) a(); }
        int Message(int what, int value, IntPtr data, IntPtr opt)
        {
            switch (what) { case 1: return value == 1 || value == 2 || value == 3 || value == 5 || value == 6 ? 1 : 0; case 2: return 2; case 3: Ask(); return 1; case 5: case 6: return 1; default: return 0; }
        }
        static int Bytes(int kind) { return kind == 16 ? 2 : kind == 17 ? 3 : kind == 18 || kind == 19 || kind >= 24 && kind <= 27 ? 4 : 0; }
        static float Unit(int kind) { return kind == 24 ? 32768f : kind == 25 ? 131072f : kind == 26 ? 524288f : kind == 27 ? 8388608f : 2147483648f; }
        void Switch(int half, int direct)
        {
            if (!live) return; Interlocked.Increment(ref inside);
            try
            {
                if (live)
                {
                    for (int i = 0; i < ins.Length; i++) Take(halves[i][half], kinds[i], ins[i]); work(ins, outs, Size);
                    for (int i = 0; i < outs.Length; i++) Give(halves[ins.Length + i][half], kinds[ins.Length + i], outs[i]); if (tells) ready(me);
                }
            }
            catch (Exception ex) { Fault = ex.Message; } // исключение не должно уйти в драйвер
            finally { Interlocked.Decrement(ref inside); }
        }
        void Take(IntPtr p, int kind, float[] to)
        {
            int n = Size; if (kind == 19) { Marshal.Copy(p, to, 0, n); return; }
            if (kind == 16) { Marshal.Copy(p, shorts, 0, n); for (int i = 0; i < n; i++) to[i] = shorts[i] / 32768f; return; }
            if (kind == 17) { Marshal.Copy(p, bytes, 0, n * 3); for (int i = 0, k = 0; i < n; i++, k += 3) to[i] = (bytes[k] | bytes[k + 1] << 8 | (sbyte)bytes[k + 2] << 16) / 8388608f; return; }
            float u = 1 / Unit(kind); Marshal.Copy(p, ints, 0, n); for (int i = 0; i < n; i++) to[i] = ints[i] * u;
        }
        void Give(IntPtr p, int kind, float[] from)
        {
            int n = Size; if (kind == 19) { Marshal.Copy(from, 0, p, n); return; }
            if (kind == 16) { for (int i = 0; i < n; i++) shorts[i] = (short)(from[i] * 32767f); Marshal.Copy(shorts, 0, p, n); return; }
            if (kind == 17) { for (int i = 0, k = 0; i < n; i++, k += 3) { int v = (int)(from[i] * 8388607f); bytes[k] = (byte)v; bytes[k + 1] = (byte)(v >> 8); bytes[k + 2] = (byte)(v >> 16); } Marshal.Copy(bytes, 0, p, n * 3); return; }
            double u = Unit(kind) - 1; for (int i = 0; i < n; i++) ints[i] = (int)(from[i] * u); Marshal.Copy(ints, 0, p, n);
        }
        public void Dispose()
        {
            if (me == IntPtr.Zero) return; live = false; for (int i = 0; i < 100 && Thread.VolatileRead(ref inside) > 0; i++) Thread.Sleep(2);
            if (running) Com.Get<Com.F0>(me, 8)(me); if (made) Com.Get<Com.F0>(me, 20)(me); running = made = false; Com.Drop(ref me);
            if (info != IntPtr.Zero) Marshal.FreeHGlobal(info); if (calls != IntPtr.Zero) Marshal.FreeHGlobal(calls); info = calls = IntPtr.Zero;
        }
    }

    // ---- пересчёт частоты ----
    static class Resample
    {
        static double Bessel(double x) { double s = 1, t = 1; for (int k = 1; k < 40; k++) { t *= x / (2 * k) * (x / (2 * k)); s += t; if (t < s * 1e-14) break; } return s; }
        static long Gcd(long a, long b) { while (b != 0) { long t = a % b; a = b; b = t; } return a; }
        // points: сколько соседних точек участвует в каждой новой. Больше точек, чище верх.
        public static float[] To(float[] x, int from, int to, int points)
        {
            if (from == to || x.Length == 0) return x; points = Math.Max(8, Math.Min(256, points)) & ~1; double down = Math.Min(1, (double)to / from), cut = down * (1 - Math.Min(.4, 5.0 / points));
            int half = (int)Math.Ceiling(points / 2 / down), n = half * 2; long g = Gcd(from, to), up = to / g, step = from / g; int phases = (int)Math.Min(4096, up); var table = new float[phases * n]; double b0 = Bessel(8);
            for (int p = 0; p < phases; p++)
            {
                double f = (double)p / phases, sum = 0; var row = new double[n];
                for (int k = 0; k < n; k++) { double d = k - half + 1 - f, q = d / half, w = Math.Abs(q) >= 1 ? 0 : Bessel(8 * Math.Sqrt(1 - q * q)) / b0, a = Math.PI * d * cut; row[k] = w * (Math.Abs(a) < 1e-9 ? 1 : Math.Sin(a) / a); sum += row[k]; }
                for (int k = 0; k < n; k++) table[p * n + k] = (float)(row[k] / sum);
            }
            long count = (x.Length * up + step - 1) / step; var y = new float[count]; const int Part = 32768;
            Parallel.For(0, (int)((count + Part - 1) / Part), c =>
            {
                long end = Math.Min(count, (c + 1L) * Part);
                for (long i = (long)c * Part; i < end; i++)
                {
                    long num = i * step, at = num / up; int t = (int)(num % up * phases / up) * n, s = (int)at - half + 1; float v = 0;
                    if (s >= 0 && s + n <= x.Length) for (int k = 0; k < n; k++) v += x[s + k] * table[t + k]; else for (int k = 0; k < n; k++) { int j = s + k; if (j >= 0 && j < x.Length) v += x[j] * table[t + k]; }
                    y[i] = v;
                }
            });
            return y;
        }
    }

    // ---- файлы ----
    class WavWriter : IDisposable
    {
        readonly FileStream s; readonly BinaryWriter w; readonly int channels, bits; long data; byte[] raw = new byte[0]; DateTime told = DateTime.UtcNow;
        public WavWriter(string file, int rate, int channels, int bits) // 32: с плавающей точкой, 24: обычный
        {
            this.channels = channels; this.bits = bits; s = new FileStream(file, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 1 << 16); w = new BinaryWriter(s); int one = bits / 8 * channels;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)(bits == 32 ? 3 : 1)); w.Write((short)channels); w.Write(rate); w.Write(rate * one); w.Write((short)one); w.Write((short)bits); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(0);
        }
        // x: каналы вперемежку, count: сколько чисел.
        public void Add(float[] x, int count)
        {
            int n = count * (bits / 8); if (data + n > 4000000000L) throw new IOException("Запись стала слишком длинной."); if (raw.Length < n) raw = new byte[n];
            if (bits == 32) Buffer.BlockCopy(x, 0, raw, 0, n); else for (int i = 0, k = 0; i < count; i++, k += 3) { int v = (int)Math.Round(Math.Max(-1, Math.Min(1, x[i])) * 8388607.0); raw[k] = (byte)v; raw[k + 1] = (byte)(v >> 8); raw[k + 2] = (byte)(v >> 16); }
            s.Write(raw, 0, n); data += n; if ((DateTime.UtcNow - told).TotalSeconds > 2) { told = DateTime.UtcNow; Sizes(); } // если компьютер выключится, записанное останется целым
        }
        void Sizes() { w.Flush(); long at = s.Position; s.Position = 4; w.Write((uint)(36 + data)); s.Position = 40; w.Write((uint)data); w.Flush(); s.Flush(); s.Position = at; }
        public void Dispose() { if ((data & 1) == 1) { s.WriteByte(0); } Sizes(); s.Dispose(); }
    }

    static class Media
    {
        public const int Longest = 30 * 60; // секунд в одном файле
        [DllImport("mfplat.dll")] internal static extern int MFCreateAttributes(out IntPtr a, int n);
        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] internal static extern int MFCreateMediaType(out IntPtr t);
        [DllImport("mfplat.dll")] internal static extern int MFCreateSample(out IntPtr s);
        [DllImport("mfplat.dll")] internal static extern int MFCreateMemoryBuffer(int size, out IntPtr b);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IntPtr attr, out IntPtr r);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] internal static extern int MFCreateSinkWriterFromURL(string url, IntPtr stream, IntPtr attr, out IntPtr w);
        [DllImport("mf.dll")] static extern int MFTranscodeGetAudioOutputAvailableTypes(ref Guid kind, int flags, IntPtr attr, out IntPtr list);
        internal static Guid Sub(int n) { return new Guid(n, 0, 0x10, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71); }
        internal static readonly Guid Audio = new Guid("73647561-0000-0010-8000-00AA00389B71"), Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Minor = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Hertz = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"),
            Bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), Block = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d"), PerSecond = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        const int First = -3; // первый поток со звуком
        static int Num(IntPtr type, Guid key) { int v; return Com.Get<Com.FGN>(type, 7)(type, ref key, out v) == 0 ? v : 0; }
        internal static void Put(IntPtr type, Guid key, long v) { Com.Check(Com.Get<Com.FGL>(type, 22)(type, ref key, v), "Не получилось описать видео"); }
        internal static void Put(IntPtr type, Guid key, int v) { Com.Check(Com.Get<Com.FGI>(type, 21)(type, ref key, v), "Не получилось описать звук"); }
        internal static void Put(IntPtr type, Guid key, Guid v) { Com.Check(Com.Get<Com.FGG>(type, 24)(type, ref key, ref v), "Не получилось описать звук"); }
        internal static IntPtr Type(int kind) { IntPtr t; Com.Check(MFCreateMediaType(out t), "Windows не читает звук"); Put(t, Major, Audio); Put(t, Minor, Sub(kind)); return t; }
        internal static void Begin() { Com.Check(MFStartup(0x20070, 0), "В этой Windows нет компонента для музыки"); }

        // Любой звуковой файл, который понимает Windows: mp3, m4a, wav, flac, wma. Каналы отдельно, один или два.
        public static float[][] Read(string file, out int rate)
        {
            if (Path.GetExtension(file).ToLowerInvariant() == ".wav") { var x = Wav(file, out rate); if (x != null) return x; }
            Begin(); IntPtr r = IntPtr.Zero, t = IntPtr.Zero;
            try
            {
                if (MFCreateSourceReaderFromURL(file, IntPtr.Zero, out r) < 0) throw new InvalidOperationException("Этот файл не похож на музыку или его вид незнаком Windows."); Com.Get<Com.FII>(r, 4)(r, -2, 0); Com.Get<Com.FII>(r, 4)(r, First, 1);
                bool real = true; t = Type(3); int hr = Com.Get<Com.FIPP>(r, 7)(r, First, IntPtr.Zero, t); if (hr < 0) { Com.Drop(ref t); real = false; t = Type(1); hr = Com.Get<Com.FIPP>(r, 7)(r, First, IntPtr.Zero, t); } if (hr < 0) throw new InvalidOperationException("Windows не смогла прочитать звук из этого файла."); Com.Drop(ref t);
                Com.Check(Com.Get<Com.FIO>(r, 6)(r, First, out t), "Не получилось прочитать звук"); int ch = Num(t, Channels), bits = Num(t, Bits); rate = Num(t, Hertz); if (ch < 1 || rate < 1000 || bits != 16 && bits != 24 && bits != 32) throw new InvalidOperationException("Звук в этом файле записан необычно, прочитать не получилось.");
                var parts = new List<byte[]>(); long total = 0; var read = Com.Get<Com.FRead>(r, 9);
                while (true)
                {
                    int a, state; long time; IntPtr s, b; hr = read(r, First, 0, out a, out state, out time, out s); if (hr < 0) { if (total == 0) Com.Check(hr, "Файл не прочитался"); break; }
                    if (s != IntPtr.Zero) try
                    {
                        Com.Check(Com.Get<Com.FO>(s, 41)(s, out b), "Файл не прочитался"); try { IntPtr p; int max, now; Com.Check(Com.Get<Com.FLock>(b, 3)(b, out p, out max, out now), "Файл не прочитался"); var x = new byte[now]; Marshal.Copy(p, x, 0, now); Com.Get<Com.F0>(b, 4)(b); parts.Add(x); total += now; } finally { Marshal.Release(b); }
                    }
                    finally { Marshal.Release(s); }
                    if ((state & 2) != 0) break; if (total / (ch * bits / 8) > (long)rate * Longest) throw new InvalidOperationException("Файл длиннее получаса. Возьмите покороче.");
                }
                return Split(parts, total, ch, bits, real && bits == 32);
            }
            finally { Com.Drop(ref t); Com.Drop(ref r); }
        }
        static float[][] Split(List<byte[]> parts, long total, int ch, int bits, bool real)
        {
            int one = bits / 8, keep = Math.Min(2, ch); int n = (int)(total / (one * ch)); var to = Enumerable.Range(0, keep).Select(i => new float[n]).ToArray(); long at = 0; int unit = one * ch;
            foreach (byte[] p in parts)
            {
                int f = 0; if (at % unit != 0) f = (int)(unit - at % unit); // куски всегда целые, это на всякий случай
                for (; f + unit <= p.Length; f += unit) { int k = (int)((at + f) / unit); if (k >= n) break; for (int c = 0; c < keep; c++) { int i = f + c * one; to[c][k] = real ? BitConverter.ToSingle(p, i) : one == 2 ? BitConverter.ToInt16(p, i) / 32768f : one == 3 ? (p[i] | p[i + 1] << 8 | (sbyte)p[i + 2] << 16) / 8388608f : BitConverter.ToInt32(p, i) / 2147483648f; } }
                at += p.Length;
            }
            return to;
        }
        // null: это не простой wav, пусть читает Windows.
        static float[][] Wav(string file, out int rate)
        {
            rate = 0; int ch = 0, bits = 0, kind = 0;
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new BinaryReader(s))
            {
                if (s.Length < 44 || Encoding.ASCII.GetString(r.ReadBytes(4)) != "RIFF") return null; s.Position = 12;
                while (s.Position + 8 <= s.Length)
                {
                    string id = Encoding.ASCII.GetString(r.ReadBytes(4)); long n = r.ReadUInt32(), at = s.Position;
                    if (id == "fmt ") { if (n < 16 || n > 4096) return null; kind = r.ReadUInt16(); ch = r.ReadInt16(); rate = r.ReadInt32(); r.ReadInt32(); r.ReadInt16(); bits = r.ReadInt16(); if (kind == 0xFFFE && n >= 40) { s.Position = at + 24; kind = r.ReadUInt16(); } }
                    else if (id == "data")
                    {
                        if (ch < 1 || ch > 32 || rate < 1000 || !(kind == 1 && (bits == 16 || bits == 24 || bits == 32) || kind == 3 && bits == 32)) return null; n = Math.Min(n, s.Length - at); int unit = ch * bits / 8; if (n / unit > (long)rate * Longest) throw new InvalidOperationException("Файл длиннее получаса. Возьмите покороче.");
                        var l = new List<byte[]>(); long left = n / unit * unit, all = left; while (left > 0) { byte[] b = r.ReadBytes((int)Math.Min(left, unit * 65536L)); if (b.Length == 0) break; l.Add(b); left -= b.Length; }
                        return Split(l, all - left, ch, bits, kind == 3);
                    }
                    s.Position = Math.Min(s.Length, at + n + (n & 1));
                }
            }
            return null;
        }
        // next заполняет кусок (каналы вперемежку) и говорит, сколько в нём чисел; 0: конец.
        public static void Mp3(string file, int rate, Func<float[], int> next)
        {
            Begin(); IntPtr w = IntPtr.Zero, list = IntPtr.Zero, best = IntPtr.Zero, t = IntPtr.Zero; Guid mp3 = Sub(0x55); int stream;
            try
            {
                Com.Check(MFTranscodeGetAudioOutputAvailableTypes(ref mp3, 0x3F, IntPtr.Zero, out list), "В этой Windows нет записи в mp3. Сохраните в wav"); int n; Com.Get<Com.FN>(list, 3)(list, out n); int top = 0;
                for (int i = 0; i < n; i++) { IntPtr x; if (Com.Get<Com.FIO>(list, 4)(list, i, out x) < 0) continue; int v = Num(x, PerSecond); if (Num(x, Hertz) == rate && Num(x, Channels) == 2 && v > top) { top = v; Com.Drop(ref best); best = x; } else Marshal.Release(x); }
                if (best == IntPtr.Zero) throw new InvalidOperationException("Mp3 не бывает с частотой " + rate + " Гц. Сохраните в wav или выберите 48000.");
                Com.Check(MFCreateSinkWriterFromURL(file, IntPtr.Zero, IntPtr.Zero, out w), "Файл не создался"); Com.Check(Com.Get<Com.FPN>(w, 3)(w, best, out stream), "Mp3 не записывается");
                t = Type(1); Put(t, Channels, 2); Put(t, Hertz, rate); Put(t, Bits, 16); Put(t, Block, 4); Put(t, PerSecond, rate * 4); Com.Check(Com.Get<Com.FIPP>(w, 4)(w, stream, t, IntPtr.Zero), "Mp3 не записывается"); Com.Check(Com.Get<Com.F0>(w, 5)(w), "Mp3 не записывается");
                var f = new float[16384]; var pcm = new short[f.Length]; long at = 0; int got; var write = Com.Get<Com.FIP>(w, 6);
                while ((got = next(f)) > 0)
                {
                    for (int i = 0; i < got; i++) pcm[i] = (short)Math.Round(Math.Max(-1, Math.Min(1, f[i])) * 32767.0); IntPtr s, b, p; int max, now; Com.Check(MFCreateMemoryBuffer(got * 2, out b), "Не хватило памяти");
                    try
                    {
                        Com.Check(Com.Get<Com.FLock>(b, 3)(b, out p, out max, out now), "Mp3 не записывается"); Marshal.Copy(pcm, 0, p, got); Com.Get<Com.F0>(b, 4)(b); Com.Get<Com.FI>(b, 6)(b, got * 2); Com.Check(MFCreateSample(out s), "Mp3 не записывается");
                        try { Com.Get<Com.FP>(s, 42)(s, b); long a = at * 10000000 / rate; at += got / 2; Com.Get<Com.FL>(s, 36)(s, a); Com.Get<Com.FL>(s, 38)(s, at * 10000000 / rate - a); Com.Check(write(w, stream, s), "Mp3 не записывается"); } finally { Marshal.Release(s); }
                    }
                    finally { Marshal.Release(b); }
                }
                Com.Check(Com.Get<Com.F0>(w, 11)(w), "Mp3 не дописался");
            }
            finally { Com.Drop(ref t); Com.Drop(ref best); Com.Drop(ref list); Com.Drop(ref w); }
        }
    }

    // ---- звук других программ ----
    // Запас между чужим звуком и драйвером: их часы идут чуть по-разному, поэтому читаем самую малость быстрее или медленнее.
    class Elastic
    {
        const int Size = 1 << 16, Mask = Size - 1; readonly float[] l = new float[Size], r = new float[Size]; long w; double at, mean; bool full; readonly int goal;
        public Elastic(int rate) { goal = rate / 25; }
        public void Write(float[] x, int frames) { long k = Volatile.Read(ref w); for (int i = 0; i < frames; i++, k++) { l[k & Mask] = x[i * 2]; r[k & Mask] = x[i * 2 + 1]; } Volatile.Write(ref w, k); }
        static float Curve(float a, float b, float c, float d, float t) { float p = (c - a) * .5f, q = (d - b) * .5f, s = b - c; return (((2 * s + p + q) * t - 3 * s - 2 * p - q) * t + p) * t + b; }
        public void Read(float[] a, float[] b, int n)
        {
            long k = Volatile.Read(ref w); double have = k - at; int want = Math.Max(goal, n * 2 + 480);
            if (!full) { if (have < want) { Array.Clear(a, 0, n); Array.Clear(b, 0, n); return; } at = k - want; mean = want; have = want; full = true; }
            if (have > want * 4) { at = k - want; have = want; mean = want; } mean += (have - mean) * .004; double step = 1 + Math.Max(-.001, Math.Min(.001, (mean - want) / want * .004)); if (have < n * step + 3) { full = false; Array.Clear(a, 0, n); Array.Clear(b, 0, n); return; }
            for (int i = 0; i < n; i++, at += step) { long j = (long)at; float t = (float)(at - j); int x = (int)((j - 1) & Mask), y = (int)(j & Mask), z = (int)((j + 1) & Mask), q = (int)((j + 2) & Mask); a[i] = Curve(l[x], l[y], l[z], l[q], t); b[i] = Curve(r[x], r[y], r[z], r[q], t); }
        }
    }

    // Откуда брать звук. Id: "all" весь компьютер, "own" страницы внутри NeoRing, иначе имя программы, например chrome.
    class SoundSource { public string Id, Name; public int Pid; }

    // Копия звука, который Windows и так играет. Сам звук остаётся как был.
    class Tap : IDisposable
    {
        [DllImport("mmdevapi.dll", CharSet = CharSet.Unicode)] static extern int ActivateAudioInterfaceAsync(string path, ref Guid id, IntPtr p, IDone done, out IntPtr op);
        [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDone { [PreserveSig] int ActivateCompleted(IntPtr op); }
        [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAgile { }
        class Done : IDone, IAgile { public readonly ManualResetEvent Set = new ManualResetEvent(false); public int ActivateCompleted(IntPtr op) { Set.Set(); return 0; } }
        static readonly Guid Client = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), Capture = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), Enumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), IEnumerator = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), Sessions = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), Session2 = new Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d");
        readonly Thread loop; volatile bool stop; readonly AutoResetEvent ready = new AutoResetEvent(false); readonly ManualResetEvent begun = new ManualResetEvent(false); public volatile string Error;

        public const int Speakers1 = -1, Mic = -2; // вместо pid: всё, что звучит в колонках, вместе с NeoRing, и микрофон
        // pid 0: весь звук, кроме самой NeoRing. Иначе только эта программа и всё, что она запустила.
        public Tap(int pid, int rate, Elastic to)
        {
            loop = new Thread(delegate() { try { Run(pid, rate, to); } catch (Exception ex) { Error = ex.Message; } finally { begun.Set(); } }) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Звук компьютера" };
            loop.SetApartmentState(ApartmentState.MTA); loop.Start(); begun.WaitOne(5000); if (Error != null) throw new InvalidOperationException(Error);
        }
        static IntPtr Process1(int pid)
        {
            IntPtr set = Marshal.AllocHGlobal(12), v = Marshal.AllocHGlobal(24), op = IntPtr.Zero, c; var done = new Done();
            try
            {
                Marshal.WriteInt32(set, 0, 1); Marshal.WriteInt32(set, 4, pid != 0 ? pid : Process.GetCurrentProcess().Id); Marshal.WriteInt32(set, 8, pid != 0 ? 0 : 1); for (int i = 0; i < 24; i += 4) Marshal.WriteInt32(v, i, 0); Marshal.WriteInt16(v, 0, 65); Marshal.WriteInt32(v, 8, 12); Marshal.WriteIntPtr(v, 16, set);
                Guid g = Client; Com.Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref g, v, done, out op), "Windows не отдала звук программы"); if (!done.Set.WaitOne(4000)) throw new InvalidOperationException("Windows не ответила на просьбу о звуке."); int hr; Com.Check(Com.Get<Com.FNO>(op, 3)(op, out hr, out c), "Windows не отдала звук программы"); Com.Check(hr, "Windows не отдала звук программы"); return c;
            }
            finally { Com.Drop(ref op); Marshal.FreeHGlobal(v); Marshal.FreeHGlobal(set); }
        }
        // Прежние Windows не умеют отделять программы: берём всё, что играет в основных колонках.
        static IntPtr Everything(bool mic = false) { IntPtr e, d, c; Com.Check(Com.Make(Enumerator, IEnumerator, out e), "Нет звука Windows"); try { Com.Check(Com.Get<Com.FIIO>(e, 4)(e, mic ? 1 : 0, 1, out d), mic ? "Микрофон не найден" : "Колонки не найдены"); try { Guid g = Client; Com.Check(Com.Get<Com.FActivate>(d, 3)(d, ref g, 23, IntPtr.Zero, out c), mic ? "Микрофон не включился" : "Колонки не отдали звук"); return c; } finally { Marshal.Release(d); } } finally { Marshal.Release(e); } }
        void Run(int pid, int rate, Elastic to)
        {
            IntPtr c = IntPtr.Zero, p = IntPtr.Zero, f = Marshal.AllocHGlobal(18);
            try
            {
                if (pid < 0) c = Everything(pid == Mic); else try { c = Process1(pid); } catch (Exception) { if (pid != 0) throw; c = Everything(); }
                Marshal.WriteInt16(f, 0, 3); Marshal.WriteInt16(f, 2, 2); Marshal.WriteInt32(f, 4, rate); Marshal.WriteInt32(f, 8, rate * 8); Marshal.WriteInt16(f, 12, 8); Marshal.WriteInt16(f, 14, 32); Marshal.WriteInt16(f, 16, 0);
                Com.Check(Com.Get<Com.FInit>(c, 3)(c, 0, unchecked((int)(pid == Mic ? 0x88040000 : 0x88060000)), 400000, 0, f, IntPtr.Zero), pid == Mic ? "Микрофон не включился. Проверьте в параметрах Windows доступ приложений к микрофону" : "Windows не дала копию звука"); Com.Check(Com.Get<Com.FP>(c, 13)(c, ready.SafeWaitHandle.DangerousGetHandle()), "Windows не дала копию звука");
                Guid g = Capture; Com.Check(Com.Get<Com.FGO>(c, 14)(c, ref g, out p), "Windows не дала копию звука"); var next = Com.Get<Com.FN>(p, 5); var get = Com.Get<Com.FCapture>(p, 3); var free = Com.Get<Com.FI>(p, 4); var x = new float[rate * 2]; Com.Check(Com.Get<Com.F0>(c, 10)(c), "Копия звука не включилась"); begun.Set();
                while (!stop)
                {
                    ready.WaitOne(20); int n;
                    while (!stop)
                    {
                        int hr = next(p, out n); if (hr < 0) throw new InvalidOperationException("Звук компьютера пропал: сменились колонки. Выберите источник ещё раз."); if (n == 0) break;
                        IntPtr d; int frames, flags; if (get(p, out d, out frames, out flags, IntPtr.Zero, IntPtr.Zero) < 0) break; int k = Math.Min(frames * 2, x.Length); if ((flags & 2) != 0) Array.Clear(x, 0, k); else Marshal.Copy(d, x, 0, k); free(p, frames); to.Write(x, k / 2);
                    }
                }
                Com.Get<Com.F0>(c, 11)(c);
            }
            finally { Com.Drop(ref p); Com.Drop(ref c); Marshal.FreeHGlobal(f); }
        }
        public void Dispose() { stop = true; ready.Set(); loop.Join(2000); }

        // ---- кто сейчас умеет звучать ----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PE { public int size, usage, pid; public IntPtr heap; public int module, threads, parent, pri, flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe; }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(int f, int pid); [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref PE e); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref PE e);
        static Dictionary<int, PE> Tree() { var d = new Dictionary<int, PE>(); IntPtr h = CreateToolhelp32Snapshot(2, 0); if (h == new IntPtr(-1)) return d; var e = new PE { size = Marshal.SizeOf(typeof(PE)) }; try { for (bool ok = Process32FirstW(h, ref e); ok; ok = Process32NextW(h, ref e)) d[e.pid] = e; } finally { CloseHandle(h); } return d; }
        static List<int> Speaking()
        {
            var l = new List<int>(); IntPtr e, all; if (Com.Make(Enumerator, IEnumerator, out e) < 0) return l;
            try
            {
                if (Com.Get<Com.FIIO>(e, 3)(e, 0, 1, out all) < 0) return l; int n; Com.Get<Com.FN>(all, 3)(all, out n);
                for (int i = 0; i < n; i++)
                {
                    IntPtr d, m = IntPtr.Zero, q = IntPtr.Zero; if (Com.Get<Com.FIO>(all, 4)(all, i, out d) < 0) continue;
                    try
                    {
                        Guid g = Sessions; if (Com.Get<Com.FActivate>(d, 3)(d, ref g, 23, IntPtr.Zero, out m) < 0 || Com.Get<Com.FO>(m, 5)(m, out q) < 0) continue; int k; Com.Get<Com.FN>(q, 3)(q, out k);
                        for (int j = 0; j < k; j++) { IntPtr s, s2; if (Com.Get<Com.FIO>(q, 4)(q, j, out s) < 0) continue; try { Guid g2 = Session2; if (Marshal.QueryInterface(s, ref g2, out s2) < 0) continue; try { int pid; if (Com.Get<Com.FN>(s2, 14)(s2, out pid) >= 0 && pid != 0) l.Add(pid); } finally { Marshal.Release(s2); } } finally { Marshal.Release(s); } }
                    }
                    finally { Com.Drop(ref q); Com.Drop(ref m); Marshal.Release(d); }
                }
                Marshal.Release(all);
            }
            finally { Marshal.Release(e); }
            return l;
        }
        // Браузер играет звук из помощника, поэтому поднимаемся к главному процессу с тем же именем.
        public static List<SoundSource> List()
        {
            var l = new List<SoundSource> { new SoundSource { Id = "all", Name = "Весь звук компьютера" } }; int me = Process.GetCurrentProcess().Id; var tree = Tree();
            foreach (int pid in Speaking().Distinct())
            {
                PE e, up; if (pid == me || !tree.TryGetValue(pid, out e)) continue; int root = pid; for (int i = 0; i < 20 && tree.TryGetValue(e.parent, out up) && string.Equals(up.exe, e.exe, StringComparison.OrdinalIgnoreCase); i++) { root = up.pid; e = up; }
                string exe = Path.GetFileNameWithoutExtension(e.exe); bool own = exe.ToLowerInvariant() == "msedgewebview2" && e.parent == me; string id = own ? "own" : exe.ToLowerInvariant(), name = own ? "Браузер внутри NeoRing" : exe; if (l.Any(x => x.Id == id)) continue;
                if (!own) try { using (var p = Process.GetProcessById(root)) { string d = p.MainModule.FileVersionInfo.FileDescription; if (!string.IsNullOrWhiteSpace(d)) name = d.Trim(); } } catch (Exception) { } // чужая программа с правами администратора: останется имя файла
                l.Add(new SoundSource { Id = id, Name = name, Pid = root });
            }
            return l;
        }
        // Название колонок, которые Windows считает основными.
        public static string Speakers()
        {
            IntPtr e, d, s, v = Marshal.AllocHGlobal(24); try
            {
                if (Com.Make(Enumerator, IEnumerator, out e) < 0) return ""; try { if (Com.Get<Com.FIIO>(e, 4)(e, 0, 1, out d) < 0) return ""; try { if (Com.Get<Com.FIO>(d, 4)(d, 0, out s) < 0) return ""; try { for (int i = 0; i < 24; i += 4) Marshal.WriteInt32(v, i, 0); var k = new Com.PropKey { Id = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), N = 14 }; if (Com.Get<Com.FKey>(s, 5)(s, ref k, v) < 0 || Marshal.ReadInt16(v) != 31) return ""; IntPtr t = Marshal.ReadIntPtr(v, 8); string r = Marshal.PtrToStringUni(t); Marshal.FreeCoTaskMem(t); return r ?? ""; } finally { Marshal.Release(s); } } finally { Marshal.Release(d); } } finally { Marshal.Release(e); }
            }
            finally { Marshal.FreeHGlobal(v); }
        }
    }

    // ---- дорожки ----
    // Кусок звука на дорожке. Start может быть меньше нуля: запись сдвинута на задержку карты.
    class Clip
    {
        public const int Cell = 512; public string File; public long Start; public float[][] Data; public float[] Peaks;
        public int Length { get { return Data[0].Length; } } public long End { get { return Start + Length; } }
        public static float[] Measure(float[][] d) { int n = d[0].Length; var p = new float[(n + Cell - 1) / Cell]; for (int i = 0; i < p.Length; i++) { float m = 0; int e = Math.Min(n, (i + 1) * Cell); foreach (float[] x in d) for (int k = i * Cell; k < e; k++) { float a = Math.Abs(x[k]); if (a > m) m = a; } p[i] = m; } return p; }
    }
    class Track
    {
        public string Id = Guid.NewGuid().ToString("N"), Name; public Beat Beat; public bool Backing, Guitar, Drums, Draft; public readonly List<Clip> Clips = new List<Clip>(); public readonly Chain Fx = new Chain(); public Rack Own = new Rack(); public volatile Dress Dress; internal volatile Rig Live;
        double volume = 1, pan; public volatile bool Mute, Solo; volatile float left = 1, right = 1; public volatile float Peak; public float Seen; /* громче всего с тех пор, как смотрел телефон */ internal float NowL = 1, NowR = 1;
        public double Volume { get { return volume; } set { volume = Math.Max(0, Math.Min(1.5, value)); Set(); } } // 1: как записано
        public double Pan { get { return pan; } set { pan = Math.Max(-1, Math.Min(1, value)); Set(); } }
        void Set() { double g = volume * volume; left = (float)(g * Math.Min(1, 1 - pan)); right = (float)(g * Math.Min(1, 1 + pan)); }
        internal float L { get { return left; } } internal float R { get { return right; } }
        public long End { get { return Clips.Count == 0 ? 0 : Clips.Max(c => c.End); } }
        public long Last(int rate) { Dress d = Dress; long e = End; return e <= 0 ? e : e + (long)(((d == null ? 0 : d.Tail()) + Own.Tail) * rate); } // вместе с хвостом эха и зала
    }
    class LoopSound { public float[][] D; } // звучит по кругу
    class OneSound { public float[][] D; public float Gain = 1; internal int At; } // звучит один раз: послушать сэмпл
    class Piece { public Clip C; public long From, To; }
    class Lane
    {
        public Track T; public Piece[] P;
        // Новая запись ложится поверх старой: где они пересеклись, слышно новую.
        public static Lane Of(Track t)
        {
            var l = new List<Piece>(); foreach (Clip c in t.Clips) { var next = new List<Piece>(); foreach (Piece p in l) { if (p.To <= c.Start || p.From >= c.End) { next.Add(p); continue; } if (p.From < c.Start) next.Add(new Piece { C = p.C, From = p.From, To = c.Start }); if (p.To > c.End) next.Add(new Piece { C = p.C, From = c.End, To = p.To }); } next.Add(new Piece { C = c, From = c.Start, To = c.End }); l = next; }
            return new Lane { T = t, P = l.Where(p => p.To > p.From).OrderBy(p => p.From).ToArray() };
        }
    }

    // Записывает одну дорожку: драйвер складывает звук в запас, отдельный поток переносит его в файл.
    class Taker
    {
        readonly float[] ring; readonly int ch, size; long w, r; public volatile bool Lost; public volatile string Error; readonly WavWriter file; readonly List<float[]> mem = new List<float[]>(); readonly List<float> peaks = new List<float>(); float top; int cell; public readonly string Path1; long total;
        public Taker(string path, int rate, int channels) { ch = channels; size = rate * 6 * ch; ring = new float[size]; Path1 = path; file = new WavWriter(path, rate, ch, 32); }
        public void Push(float[] a, float[] b, int n)
        {
            long k = w; if (k + n * ch - Volatile.Read(ref r) > size) { Lost = true; return; } int i = (int)(k % size);
            for (int j = 0; j < n; j++) { ring[i++] = a[j]; if (ch == 2) ring[i++] = b[j]; if (i == size) i = 0; } Volatile.Write(ref w, k + n * ch);
        }
        public void Drain()
        {
            long to = Volatile.Read(ref w); int n = (int)(to - r); if (n == 0) return; var x = new float[n]; int i = (int)(r % size), first = Math.Min(n, size - i); Array.Copy(ring, i, x, 0, first); Array.Copy(ring, 0, x, first, n - first); Volatile.Write(ref r, to); mem.Add(x); total += n;
            lock (peaks) for (int k = 0; k < n; k += ch) { float m = Math.Abs(x[k]); if (ch == 2) m = Math.Max(m, Math.Abs(x[k + 1])); if (m > top) top = m; if (++cell == Clip.Cell) { peaks.Add(top); top = 0; cell = 0; } }
            if (Error == null) try { file.Add(x, n); } catch (Exception ex) { Error = ex.Message; }
        }
        public float[] Peaks { get { lock (peaks) return peaks.ToArray(); } } public long Frames { get { return Volatile.Read(ref w) / ch; } }
        // null: ничего не записалось.
        public float[][] Finish()
        {
            Drain(); try { file.Dispose(); } catch (Exception ex) { if (Error == null) Error = ex.Message; } if (total == 0) return null; var d = Enumerable.Range(0, ch).Select(i => new float[total / ch]).ToArray(); int k = 0;
            foreach (float[] x in mem) for (int i = 0; i < x.Length; i += ch, k++) for (int c = 0; c < ch; c++) d[c][k] = x[i + c]; return d;
        }
    }
    class Session { public Taker Voice, Back, Strings; public long At = -1; public Track VoiceTrack, BackTrack, StringsTrack; public long Lag, BackLag, Calm; public volatile bool Pads, Keys; public readonly List<ToneHit> Notes = new List<ToneHit>(); /* клавиши с телефона, под замком */ public Track DrumTrack; public readonly List<Hit> Hits = new List<Hit>(); /* Hits: удары по падам, под замком. Calm: задержка шумоподавления */ public bool On(Track t) { return t == VoiceTrack || t == BackTrack || t == StringsTrack; } }

    // Всё, что звучит. Process вызывает драйвер; остальное меняет окно.
    class Mixer
    {
        public const int Most = 8192, Fade = 240; readonly float[] ml = new float[Most], mr = new float[Most], gl = new float[Most], sl = new float[Most], sr = new float[Most], l = new float[Most], r = new float[Most];
        public readonly DrumBox Box = new DrumBox(); public readonly ToneBox Tones; public volatile Lane[] Plan = new Lane[0]; public volatile Session Rec; public volatile Elastic Stream; public volatile bool Playing, Monitor, HearStream, StereoMic, Howl; volatile bool ended; long pos, jump = -1, length; public long Turns;
        public volatile float Mic = 1, Ear = 1, Flow = 1, Master = 1; public volatile float MicPeak, StreamPeak, OutPeak, GuitarPeak; public volatile int GuitarAt = -1; public volatile float Guitar = 1; public volatile bool HearGuitar; float nowGuitar = 1, nowStrings, nowMic = 1, nowEar, nowFlow, nowMaster = 1, hold; double loud; readonly int rate;
        public volatile LoopSound Loop; public volatile OneSound One; LoopSound nowLoop; long ringAt; public double Around { get { LoopSound q = Loop; return q == null ? 0 : Math.Min(.9999, Interlocked.Read(ref ringAt) / (double)q.D[0].Length); } } // какую часть круга прошли
        // Круг можно заменить на ходу: место сохраняется, а старый и новый звук плавно сменяют друг друга.
        void Extra(int n)
        {
            LoopSound q = Loop, was = nowLoop; nowLoop = q; if (q != null || was != null)
            {
                long at = ringAt, to = was == null || q == null ? 0 : (long)(at * (double)q.D[0].Length / was.D[0].Length); if (was == q) to = at;
                if (was != null && was != q) { float[] x = was.D[0], y = was.D[1]; int m = x.Length; for (int k = 0; k < n; k++) { int i = (int)((at + k) % m); float e = 1 - k / (float)n; l[k] += x[i] * e; r[k] += y[i] * e; } }
                if (q != null) { float[] x = q.D[0], y = q.D[1]; int m = x.Length; bool soft = was != null && was != q; for (int k = 0; k < n; k++) { int i = (int)((to + k) % m); float e = soft ? k / (float)n : 1; l[k] += x[i] * e; r[k] += y[i] * e; } Interlocked.Exchange(ref ringAt, (to + n) % m); } else Interlocked.Exchange(ref ringAt, 0);
            }
            OneSound s = One; if (s != null) { float[] x = s.D[0], y = s.D.Length > 1 ? s.D[1] : x; int m = Math.Min(n, x.Length - s.At); for (int k = 0; k < m; k++) { l[k] += x[s.At + k] * s.Gain; r[k] += y[s.At + k] * s.Gain; } s.At += Math.Max(0, m); if (s.At >= x.Length) Interlocked.CompareExchange(ref One, null, s); }
        }
        readonly Hush hush; public volatile float Quiet = -1; public int QuietLag { get { return Quiet >= 0 ? Hush.Lag : 0; } } // Quiet: сила шумоподавления от 0 до 1, меньше нуля: выключено
        public Mixer(int rate) { this.rate = rate; hush = new Hush(rate); Tones = new ToneBox(rate); }
        public long Pos { get { long j = Interlocked.Read(ref jump); return j >= 0 ? j : Interlocked.Read(ref pos); } } public bool Ended { get { bool e = ended; ended = false; return e; } }
        public void Seek(long to) { Interlocked.Exchange(ref jump, Math.Max(0, to)); if (Turns == 0) Interlocked.Exchange(ref pos, Math.Max(0, to)); }
        public long Length { get { return Interlocked.Read(ref length); } }
        public void Set(IEnumerable<Track> all) { all = all.Where(q => !q.Draft).ToList(); /* несохранённая драм-партия в песне не звучит */ foreach (Track t in all) t.Own.Ready(rate); foreach (Track t in all) if (t.Dress != null && t.Dress.Any()) { if (t.Live == null || t.Live.Rate != rate) t.Live = new Rig(rate) { Ease = true }; } else t.Live = null; var p = all.Select(Lane.Of).ToArray(); foreach (Lane q in p) { Rig g = q.T.Live; int n = q.T.Clips.Count; if (g != null && g.Known != n) { if (g.Known > 0 || n > 0) { g = new Rig(rate); g.Learn(q); g.Known = n; q.T.Live = g; } } } Interlocked.Exchange(ref length, p.Length == 0 ? 0 : p.Max(x => x.T.Last(rate))); Plan = p; }
        public static float Loud(double v) { return (float)(v * v); }

        // Одна дорожка без громкости: такой звук получает плагин.
        internal static void Raw(Lane q, long at, float[] a, float[] b, int n)
        {
            Array.Clear(a, 0, n); Array.Clear(b, 0, n); for (int j = 0; j < q.P.Length; j++)
            {
                Piece p = q.P[j]; if (p.To <= at) continue; if (p.From >= at + n) break; long from = Math.Max(p.From, at), to = Math.Min(p.To, at + n); float[] x = p.C.Data[0], y = p.C.Data.Length > 1 ? p.C.Data[1] : x;
                for (long s = from; s < to; s++) { int k = (int)(s - at), c = (int)(s - p.C.Start); float e = 1; if (s - p.From < Fade) e = (s - p.From) / (float)Fade; if (p.To - s < Fade) e = Math.Min(e, (p.To - s) / (float)Fade); a[k] += x[c] * e; b[k] += y[c] * e; }
            }
        }
        // Складывает дорожки в a и b, начиная с места at. exact: для сохранения песни, без плавного изменения громкости.
        static void Render(Lane[] plan, long at, float[] a, float[] b, int n, Session rec, bool exact, Rig[] own = null, Rack[] racks = null)
        {
            bool solo = false; for (int i = 0; i < plan.Length; i++) if (plan[i].T.Solo) solo = true;
            for (int i = 0; i < plan.Length; i++)
            {
                Lane q = plan[i]; Track t = q.T; bool off = t.Mute || solo && !t.Solo || rec != null && rec.On(t); float gl = off ? 0 : t.L, gr = off ? 0 : t.R, fl = exact ? gl : t.NowL, fr = exact ? gr : t.NowR, dl = (gl - fl) / n, dr = (gr - fr) / n, peak = 0;
                if (!exact) { t.NowL = gl; t.NowR = gr; } if (fl == 0 && fr == 0 && gl == 0 && gr == 0) { if (!exact) t.Peak = 0; continue; }
                Dress wear = t.Dress; Rig rig = wear == null || !wear.Works() ? null : own != null ? own[i] : t.Live; Rack rack = racks != null ? racks[i] : t.Own; if (rack.Take(q, t.Fx, rig, wear, at, n, exact))
                {
                    try { float[] x = rack.L, y = rack.R; for (int k = 0; k < n; k++) { float u = x[k] * (fl + dl * k), v = y[k] * (fr + dr * k); a[k] += u; b[k] += v; if (u < 0) u = -u; if (v < 0) v = -v; if (u > peak) peak = u; if (v > peak) peak = v; } } finally { rack.Leave(); } if (!exact && peak > t.Peak) t.Peak = peak; continue;
                }
                if (rig != null)
                {
                    rig.Take(q, t.Fx, at, n, exact, wear); float[] x = rig.L, y = rig.R; for (int k = 0; k < n; k++) { float u = x[k] * (fl + dl * k), v = y[k] * (fr + dr * k); a[k] += u; b[k] += v; if (u < 0) u = -u; if (v < 0) v = -v; if (u > peak) peak = u; if (v > peak) peak = v; } if (!exact && peak > t.Peak) t.Peak = peak; continue;
                }
                Chain fx = t.Fx; if (fx.Take(q, at, n, exact)) { try { float[] x = fx.L, y = fx.R; for (int k = 0; k < n; k++) { float u = x[k] * (fl + dl * k), v = y[k] * (fr + dr * k); a[k] += u; b[k] += v; if (u < 0) u = -u; if (v < 0) v = -v; if (u > peak) peak = u; if (v > peak) peak = v; } } finally { fx.Leave(); } if (!exact && peak > t.Peak) t.Peak = peak; continue; }
                for (int j = 0; j < q.P.Length; j++)
                {
                    Piece p = q.P[j]; if (p.To <= at) continue; if (p.From >= at + n) break; long from = Math.Max(p.From, at), to = Math.Min(p.To, at + n); float[] x = p.C.Data[0], y = p.C.Data.Length > 1 ? p.C.Data[1] : x;
                    for (long s = from; s < to; s++)
                    {
                        int k = (int)(s - at); int c = (int)(s - p.C.Start); float e = 1; if (s - p.From < Fade) e = (s - p.From) / (float)Fade; if (p.To - s < Fade) e = Math.Min(e, (p.To - s) / (float)Fade);
                        float u = x[c] * e * (fl + dl * k), v = y[c] * e * (fr + dr * k); a[k] += u; b[k] += v; if (u < 0) u = -u; if (v < 0) v = -v; if (u > peak) peak = u; if (v > peak) peak = v;
                    }
                }
                if (!exact && peak > t.Peak) t.Peak = peak;
            }
        }
        static void Limit(ref float hold, float back, ref float a, ref float b) { float m = Math.Max(Math.Abs(a), Math.Abs(b)); hold = Math.Max(m, hold * back); if (hold > .97f) { float g = .97f / hold; a *= g; b *= g; } }
        public void Process(float[][] ins, float[][] outs, int n)
        {
            long j = Interlocked.Exchange(ref jump, -1); if (j >= 0) Interlocked.Exchange(ref pos, j); long at = pos; bool play = Playing; Session rec = Rec; Elastic flow = Stream; float back = (float)Math.Exp(-1 / (.15 * rate)), peak = 0; double sum = 0;
            float g = nowMic, dg = (Mic - g) / n; float[] i0 = ins.Length > 0 ? ins[0] : null, i1 = StereoMic && ins.Length > 1 ? ins[1] : i0; nowMic = Mic;
            if (i0 == null) { Array.Clear(ml, 0, n); Array.Clear(mr, 0, n); } else for (int k = 0; k < n; k++) { float u = g + dg * k, a = ml[k] = i0[k] * u, b = mr[k] = i1[k] * u; if (a < 0) a = -a; if (b < 0) b = -b; if (b > a) a = b; if (a > peak) peak = a; sum += a * a; }
            if (i0 != null) hush.Run(ml, mr, n, i1 != i0, Quiet); if (peak > MicPeak) MicPeak = peak; peak = 0;
            float[] i2 = GuitarAt >= 0 && GuitarAt < ins.Length ? ins[GuitarAt] : null; if (i2 == null) Array.Clear(gl, 0, n); else { g = nowGuitar; dg = (Guitar - g) / n; for (int k = 0; k < n; k++) { float a = gl[k] = i2[k] * (g + dg * k); if (a < 0) a = -a; if (a > peak) peak = a; } } nowGuitar = Guitar; if (peak > GuitarPeak) GuitarPeak = peak; peak = 0;
            if (flow != null) { flow.Read(sl, sr, n); g = nowFlow; for (int k = 0; k < n; k++) { float a = Math.Abs(sl[k]), b = Math.Abs(sr[k]); if (b > a) a = b; if (a > peak) peak = a; } } if (peak > StreamPeak) StreamPeak = peak;
            if (rec != null && play) { if (rec.At < 0) Interlocked.Exchange(ref rec.At, at); if (rec.Voice != null) rec.Voice.Push(ml, mr, n); if (rec.Strings != null) rec.Strings.Push(gl, gl, n); if (rec.Back != null) { if (flow == null) { Array.Clear(sl, 0, n); Array.Clear(sr, 0, n); } rec.Back.Push(sl, sr, n); } }
            Array.Clear(l, 0, n); Array.Clear(r, 0, n); if (play) Render(Plan, at, l, r, n, rec, false); Extra(n); Box.Add(l, r, n); Tones.Add(l, r, n);
            // Микрофон слышит колонки и начинает свистеть: громко и без передышки дольше секунды. Тогда перестаём его играть.
            float ear = Monitor && !Howl ? Ear : 0; if (ear > 0 && sum / n * ear * ear > .2) { loud += n; if (loud > rate * 1.2) { Howl = true; loud = 0; } } else loud = 0;
            if (ear > 0 || nowEar > 0) { g = nowEar; dg = (ear - g) / n; for (int k = 0; k < n; k++) { float u = g + dg * k; l[k] += ml[k] * u; r[k] += mr[k] * u; } } nowEar = ear;
            float s2 = i2 != null && HearGuitar ? Ear : 0; if (s2 > 0 || nowStrings > 0) { g = nowStrings; dg = (s2 - g) / n; for (int k = 0; k < n; k++) { float u = gl[k] * (g + dg * k); l[k] += u; r[k] += u; } } nowStrings = s2;
            float f = flow != null && HearStream ? Flow : 0; if (flow != null && (f > 0 || nowFlow > 0)) { g = nowFlow; dg = (f - g) / n; for (int k = 0; k < n; k++) { float u = g + dg * k; l[k] += sl[k] * u; r[k] += sr[k] * u; } } nowFlow = f;
            peak = 0; g = nowMaster; dg = (Master - g) / n; nowMaster = Master; float h = hold; for (int k = 0; k < n; k++) { float u = g + dg * k, a = l[k] * u, b = r[k] * u; Limit(ref h, back, ref a, ref b); l[k] = a; r[k] = b; a = Math.Max(Math.Abs(a), Math.Abs(b)); if (a > peak) peak = a; } hold = h < 1e-6f ? 0 : h; if (peak > OutPeak) OutPeak = peak;
            if (outs.Length == 1) for (int k = 0; k < n; k++) outs[0][k] = (l[k] + r[k]) * .5f; else if (outs.Length > 1) { Array.Copy(l, outs[0], n); Array.Copy(r, outs[1], n); }
            if (play) { Interlocked.Add(ref pos, n); if (rec == null && pos >= Length) { Playing = false; ended = true; } } Interlocked.Increment(ref Turns);
        }
        // Готовая песня кусками, каналы вперемежку. Микрофон и чужой звук сюда не попадают, только дорожки.
        public Func<float[], int> Song()
        {
            Lane[] plan = Plan; long at = 0, end = Length; float h = 0, back = (float)Math.Exp(-1 / (.15 * rate)); var a = new float[Most]; var b = new float[Most]; Rig[] own = plan.Select(q => q.T.Dress != null && q.T.Dress.Works() ? new Rig(rate) : null).ToArray(); for (int i = 0; i < own.Length; i++) if (own[i] != null) own[i].Learn(plan[i]); Rack[] racks = plan.Select(q => q.T.Own.Copy(rate)).ToArray();
            return delegate(float[] x) { int n = (int)Math.Min(Math.Min(Most, x.Length / 2), end - at); if (n <= 0) return 0; Array.Clear(a, 0, n); Array.Clear(b, 0, n); Render(plan, at, a, b, n, null, true, own, racks); for (int k = 0; k < n; k++) { float u = a[k], v = b[k]; Limit(ref h, back, ref u, ref v); x[k * 2] = u; x[k * 2 + 1] = v; } at += n; return n * 2; };
        }
        public void Warm() { var i = new[] { new float[256], new float[256] }; var o = new[] { new float[256], new float[256] }; long p = Pos; bool play = Playing; Playing = false; Process(i, o, 256); Playing = play; Interlocked.Exchange(ref pos, p); Turns = 0; } // первый вызов долгий, пусть он будет до звука
    }
}
