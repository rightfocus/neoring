// NeoRing: плагины VST3. Плагин живёт в отдельном процессе (тот же NeoRing.exe с ключом --vst):
// если он упадёт или зависнет, студия и запись продолжат работать. Звук ходит через общую память.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Forms = System.Windows.Forms;

namespace NeoRing
{
    // ---- то, что плагин вызывает у нас ----
    [ComImport, Guid("C3BF6EA2-3099-4752-9B6B-F9901EE33E9B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstStream { [PreserveSig] int Read(IntPtr to, int n, IntPtr did); [PreserveSig] int Write(IntPtr from, int n, IntPtr did); [PreserveSig] int Seek(long to, int mode, IntPtr at); [PreserveSig] int Tell(IntPtr at); }
    [ComImport, Guid("58E595CC-DB2D-4969-8B6A-AF8C36A664E5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstHost { [PreserveSig] int GetName(IntPtr name); [PreserveSig] int CreateInstance(IntPtr cid, IntPtr iid, IntPtr to); }
    [ComImport, Guid("93A0BEA3-0BD0-45DB-8E89-0B0CC1E46AC6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstHandler { [PreserveSig] int Begin(uint id); [PreserveSig] int Perform(uint id, double v); [PreserveSig] int End(uint id); [PreserveSig] int Restart(int flags); }
    [ComImport, Guid("F040B4B3-A360-45EC-ABCD-C045B4D5A2CC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstHandler2 { [PreserveSig] int Dirty(byte on); [PreserveSig] int Open(IntPtr name); [PreserveSig] int GroupStart(); [PreserveSig] int GroupEnd(); }
    [ComImport, Guid("367FAF01-AFA9-4693-8D4D-A2A0ED0882A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstFrame { [PreserveSig] int Resize(IntPtr view, IntPtr rect); }
    [ComImport, Guid("936F033B-C6C0-47DB-BB08-82F813C1E613"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstMessage { [PreserveSig] IntPtr GetId(); [PreserveSig] void SetId(IntPtr id); [PreserveSig] IntPtr GetAttributes(); }
    [ComImport, Guid("1E5F0AEB-CC7F-4533-A254-401138AD5EE4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstAttributes
    {
        [PreserveSig] int SetInt(IntPtr id, long v); [PreserveSig] int GetInt(IntPtr id, IntPtr v); [PreserveSig] int SetFloat(IntPtr id, double v); [PreserveSig] int GetFloat(IntPtr id, IntPtr v);
        [PreserveSig] int SetString(IntPtr id, IntPtr s); [PreserveSig] int GetString(IntPtr id, IntPtr s, uint bytes); [PreserveSig] int SetBinary(IntPtr id, IntPtr data, uint bytes); [PreserveSig] int GetBinary(IntPtr id, IntPtr data, IntPtr bytes);
    }
    [ComImport, Guid("A4779663-0BB6-4A56-B443-84A8466FEB9D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstChanges { [PreserveSig] int Count(); [PreserveSig] IntPtr Data(int i); [PreserveSig] IntPtr Add(IntPtr id, IntPtr index); }
    [ComImport, Guid("01263A18-ED07-4F6F-98C9-D3564686F9BA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstQueue { [PreserveSig] uint Id(); [PreserveSig] int Count(); [PreserveSig] int Point(int i, IntPtr offset, IntPtr value); [PreserveSig] int Add(int offset, double value, IntPtr index); }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class VstStream : IVstStream
    {
        readonly MemoryStream m; public VstStream(byte[] d) { m = new MemoryStream(); if (d != null) { m.Write(d, 0, d.Length); m.Position = 0; } } public byte[] All { get { return m.ToArray(); } }
        public int Read(IntPtr to, int n, IntPtr did) { if (n < 0) return 1; var b = new byte[(int)Math.Min(n, m.Length - m.Position)]; int k = m.Read(b, 0, b.Length); if (k > 0) Marshal.Copy(b, 0, to, k); if (did != IntPtr.Zero) Marshal.WriteInt32(did, k); return 0; }
        public int Write(IntPtr from, int n, IntPtr did) { if (n < 0) return 1; var b = new byte[n]; if (n > 0) Marshal.Copy(from, b, 0, n); m.Write(b, 0, n); if (did != IntPtr.Zero) Marshal.WriteInt32(did, n); return 0; }
        public int Seek(long to, int mode, IntPtr at) { long p = mode == 0 ? to : mode == 1 ? m.Position + to : m.Length + to; if (p < 0) return 1; m.Position = Math.Min(p, m.Length); if (at != IntPtr.Zero) Marshal.WriteInt64(at, m.Position); return 0; }
        public int Tell(IntPtr at) { if (at != IntPtr.Zero) Marshal.WriteInt64(at, m.Position); return 0; }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class VstAttributes : IVstAttributes
    {
        readonly Dictionary<string, object> d = new Dictionary<string, object>(); readonly Dictionary<string, IntPtr> mem = new Dictionary<string, IntPtr>();
        static string Key(IntPtr id) { return Marshal.PtrToStringAnsi(id) ?? ""; } T Of<T>(IntPtr id, out bool ok) { object x; ok = d.TryGetValue(Key(id), out x) && x is T; return ok ? (T)x : default(T); }
        public int SetInt(IntPtr id, long v) { d[Key(id)] = v; return 0; } public int GetInt(IntPtr id, IntPtr v) { bool ok; long x = Of<long>(id, out ok); if (!ok) return 1; Marshal.WriteInt64(v, x); return 0; }
        public int SetFloat(IntPtr id, double v) { d[Key(id)] = v; return 0; } public int GetFloat(IntPtr id, IntPtr v) { bool ok; double x = Of<double>(id, out ok); if (!ok) return 1; Marshal.WriteInt64(v, BitConverter.DoubleToInt64Bits(x)); return 0; }
        public int SetString(IntPtr id, IntPtr s) { d[Key(id)] = Marshal.PtrToStringUni(s) ?? ""; return 0; }
        public int GetString(IntPtr id, IntPtr s, uint bytes) { bool ok; string x = Of<string>(id, out ok); if (!ok || bytes < 2) return 1; int n = Math.Min(x.Length, (int)(bytes / 2) - 1); Marshal.Copy(x.ToCharArray(), 0, s, n); Marshal.WriteInt16(s, n * 2, 0); return 0; }
        public int SetBinary(IntPtr id, IntPtr data, uint bytes) { var b = new byte[bytes]; if (bytes > 0) Marshal.Copy(data, b, 0, b.Length); string k = Key(id); d[k] = b; IntPtr p; if (mem.TryGetValue(k, out p)) { Marshal.FreeHGlobal(p); mem.Remove(k); } return 0; }
        public int GetBinary(IntPtr id, IntPtr data, IntPtr bytes) { bool ok; byte[] b = Of<byte[]>(id, out ok); if (!ok) return 1; string k = Key(id); IntPtr p; if (!mem.TryGetValue(k, out p)) { mem[k] = p = Marshal.AllocHGlobal(Math.Max(1, b.Length)); Marshal.Copy(b, 0, p, b.Length); } Marshal.WriteIntPtr(data, p); Marshal.WriteInt32(bytes, b.Length); return 0; }
        ~VstAttributes() { foreach (IntPtr p in mem.Values) Marshal.FreeHGlobal(p); }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class VstMessage : IVstMessage
    {
        IntPtr id; readonly VstAttributes a = new VstAttributes(); IntPtr mine;
        public IntPtr GetId() { return id; } public void SetId(IntPtr s) { if (id != IntPtr.Zero) Marshal.FreeHGlobal(id); id = Marshal.StringToHGlobalAnsi(Marshal.PtrToStringAnsi(s) ?? ""); }
        public IntPtr GetAttributes() { if (mine == IntPtr.Zero) mine = Marshal.GetComInterfaceForObject(a, typeof(IVstAttributes)); return mine; } // ссылку плагин не освобождает
        ~VstMessage() { if (id != IntPtr.Zero) Marshal.FreeHGlobal(id); if (mine != IntPtr.Zero) Marshal.Release(mine); }
    }

    // Крутилки, которые тронули в окне плагина: звуковой поток отдаёт их вместе с очередным куском звука.
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class VstQueue : IVstQueue
    {
        public uint Key; public double Value; public int N; public IntPtr Me;
        public VstQueue() { Me = Marshal.GetComInterfaceForObject(this, typeof(IVstQueue)); }
        public uint Id() { return Key; } public int Count() { return N; }
        public int Point(int i, IntPtr offset, IntPtr value) { if (i < 0 || i >= N) return 1; Marshal.WriteInt32(offset, 0); Marshal.WriteInt64(value, BitConverter.DoubleToInt64Bits(Value)); return 0; }
        public int Add(int offset, double value, IntPtr index) { Value = value; N = 1; if (index != IntPtr.Zero) Marshal.WriteInt32(index, 0); return 0; }
    }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class VstChanges : IVstChanges
    {
        readonly List<VstQueue> all = new List<VstQueue>(); int n; public IntPtr Me; public VstChanges() { Me = Marshal.GetComInterfaceForObject(this, typeof(IVstChanges)); }
        public void Clear() { n = 0; }
        public VstQueue Of(uint id, out int i) { for (i = 0; i < n; i++) if (all[i].Key == id) return all[i]; if (n == all.Count) all.Add(new VstQueue()); VstQueue q = all[n]; q.Key = id; q.N = 0; i = n++; return q; }
        public int Count() { return n; } public IntPtr Data(int i) { return i < 0 || i >= n ? IntPtr.Zero : all[i].Me; }
        public IntPtr Add(IntPtr id, IntPtr index) { int i; VstQueue q = Of((uint)Marshal.ReadInt32(id), out i); if (index != IntPtr.Zero) Marshal.WriteInt32(index, i); return q.Me; }
    }

    // Ноты для плагина-инструмента: лежат вместе с куском звука, в который они попали.
    [ComImport, Guid("3A2C4214-3463-49FE-B2C4-F397B9695A44"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVstEvents { [PreserveSig] int Count(); [PreserveSig] int Get(int i, IntPtr e); [PreserveSig] int Add(IntPtr e); }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class VstEvents : IVstEvents
    {
        public readonly KeyNote[] All = new KeyNote[VstMap.Notes]; public int N; public IntPtr Me; public VstEvents() { Me = Marshal.GetComInterfaceForObject(this, typeof(IVstEvents)); }
        public int Count() { return N; } public int Add(IntPtr e) { return 0; }
        public int Get(int i, IntPtr e)
        {
            if (i < 0 || i >= N) return 1; for (int k = 0; k < 48; k += 4) Marshal.WriteInt32(e, k, 0); KeyNote x = All[i]; Marshal.WriteInt32(e, 4, x.At); Marshal.WriteInt16(e, 16, 1); Marshal.WriteInt16(e, 18, (short)x.Kind); Marshal.WriteInt16(e, 26, (short)x.Key); int v = BitConverter.ToInt32(BitConverter.GetBytes(x.Value), 0);
            if (x.Kind == 0) { Marshal.WriteInt32(e, 32, v); Marshal.WriteInt32(e, 40, -1); } else { Marshal.WriteInt32(e, 28, v); Marshal.WriteInt32(e, 32, -1); } return 0;
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class VstHost : IVstHost, IVstHandler, IVstHandler2, IVstFrame
    {
        public readonly ConcurrentQueue<KeyValuePair<uint, double>> Turned = new ConcurrentQueue<KeyValuePair<uint, double>>(); public Action Changed; public Action<int> Again; public Func<IntPtr, IntPtr, int> Size;
        public int GetName(IntPtr name) { const string s = "NeoRing"; Marshal.Copy(s.ToCharArray(), 0, name, s.Length); Marshal.WriteInt16(name, s.Length * 2, 0); return 0; }
        public int CreateInstance(IntPtr cid, IntPtr iid, IntPtr to)
        {
            var g = (Guid)Marshal.PtrToStructure(cid, typeof(Guid)); Marshal.WriteIntPtr(to, IntPtr.Zero); object o = g == typeof(IVstMessage).GUID ? new VstMessage() : g == typeof(IVstAttributes).GUID ? (object)new VstAttributes() : null; if (o == null) return unchecked((int)0x80004002);
            Marshal.WriteIntPtr(to, Marshal.GetComInterfaceForObject(o, o is VstMessage ? typeof(IVstMessage) : typeof(IVstAttributes))); return 0;
        }
        public int Begin(uint id) { return 0; } public int End(uint id) { Note(); return 0; } public int Perform(uint id, double v) { Turned.Enqueue(new KeyValuePair<uint, double>(id, v)); Note(); return 0; }
        public int Restart(int flags) { var a = Again; if (a != null) a(flags); return 0; } public int Dirty(byte on) { if (on != 0) Note(); return 0; } public int Open(IntPtr name) { return 1; } public int GroupStart() { return 0; } public int GroupEnd() { return 0; }
        public int Resize(IntPtr view, IntPtr rect) { var s = Size; return s == null ? 1 : s(view, rect); } void Note() { var c = Changed; if (c != null) c(); }
    }

    // ---- то, что мы вызываем у плагина ----
    static class V3
    {
        public delegate int FCreate(IntPtr t, ref Guid cid, ref Guid iid, out IntPtr p); public delegate int FB(IntPtr t, byte on); public delegate int FBus(IntPtr t, int media, int dir, int i, byte on); public delegate int FInfo(IntPtr t, int media, int dir, int i, IntPtr info);
        public delegate int FArr(IntPtr t, long[] ins, int a, long[] outs, int b); public delegate IntPtr FView(IntPtr t, [MarshalAs(UnmanagedType.LPStr)] string name); public delegate int FType(IntPtr t, [MarshalAs(UnmanagedType.LPStr)] string type); public delegate int FAttach(IntPtr t, IntPtr window, [MarshalAs(UnmanagedType.LPStr)] string type);
        public delegate int FSet(IntPtr t, uint id, double v); public delegate int FSay(IntPtr t, uint id, double v, IntPtr text); public delegate int FCc(IntPtr t, int bus, short channel, short cc, IntPtr id); public delegate int FRead(IntPtr t, uint id, [MarshalAs(UnmanagedType.LPWStr)] string text, IntPtr v); public delegate double FGet(IntPtr t, uint id);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string f, IntPtr a, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr m, string n);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate byte FDll(); [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr FFactory();
        public static readonly Guid Component = new Guid("E831FF31-F2D5-4301-928E-BBEE25697802"), Processor = new Guid("42043F99-B7DA-453C-A569-E79D9AAEC33D"), Controller = new Guid("DCD7BBE3-7742-448D-A874-AACC979C759E"), Point = new Guid("70A4156F-6E6E-4026-9891-48BFAA60D8D1"), Midi = new Guid("DF0FF9F7-49B7-4669-B63A-B7327ADBF5E5"), Factory2 = new Guid("0007B650-F24B-4C0B-A464-EDB9F00B2ABB"), Factory3 = new Guid("4555A2AB-C123-4E57-9B12-291036878931");
        public static IntPtr Ask(IntPtr p, Guid g) { IntPtr r; return p != IntPtr.Zero && Marshal.QueryInterface(p, ref g, out r) == 0 ? r : IntPtr.Zero; }
        // Плагин может быть одним файлом или папкой, внутри которой лежит файл для Windows.
        public static string Real(string path) { return Directory.Exists(path) ? Path.Combine(path, "Contents", "x86_64-win", Path.GetFileName(path)) : path; }
        public static IntPtr Load(string path)
        {
            string f = Real(path); IntPtr m = LoadLibraryEx(f, IntPtr.Zero, 8); if (m == IntPtr.Zero) throw new InvalidOperationException("Файл плагина не загрузился (" + Marshal.GetLastWin32Error() + ")");
            IntPtr i = GetProcAddress(m, "InitDll"); if (i != IntPtr.Zero) ((FDll)Marshal.GetDelegateForFunctionPointer(i, typeof(FDll)))(); IntPtr g = GetProcAddress(m, "GetPluginFactory"); if (g == IntPtr.Zero) throw new InvalidOperationException("Это не плагин VST3");
            IntPtr r = ((FFactory)Marshal.GetDelegateForFunctionPointer(g, typeof(FFactory)))(); if (r == IntPtr.Zero) throw new InvalidOperationException("Плагин не ответил"); return r;
        }
        static string Str(IntPtr p, int max) { var b = new byte[max]; Marshal.Copy(p, b, 0, max); int n = Array.IndexOf(b, (byte)0); return Encoding.UTF8.GetString(b, 0, n < 0 ? max : n).Trim(); }
        // Что лежит в файле: номер, имя, автор и вид каждого плагина.
        public static List<string[]> Inside(IntPtr f)
        {
            var l = new List<string[]>(); IntPtr f2 = Ask(f, Factory2), b = Marshal.AllocHGlobal(512); int n = Com.Get<Com.F0>(f, 4)(f);
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 512; k += 4) Marshal.WriteInt32(b, k, 0); if ((f2 != IntPtr.Zero ? Com.Get<Com.FIP>(f2, 7)(f2, i, b) : Com.Get<Com.FIP>(f, 5)(f, i, b)) != 0 || Str(b + 20, 32) != "Audio Module Class") continue;
                l.Add(new[] { ((Guid)Marshal.PtrToStructure(b, typeof(Guid))).ToString("N"), Str(b + 52, 64), f2 != IntPtr.Zero ? Str(b + 248, 64) : "", f2 != IntPtr.Zero ? Str(b + 120, 128) : "" });
            }
            Marshal.FreeHGlobal(b); return l;
        }
    }

    // Нота или движение на клавиатуре. Kind: 0 нажали, 1 отпустили, 2 ручка MIDI с номером Key (64 педаль, 1 модуляция, 129 колесо высоты, 0,5 посередине). At: отсчёт внутри куска звука.
    struct KeyNote { public int At, Kind, Key; public float Value; }
    // Общая память: первые 64 байта служебные, дальше вход и выход, по два канала, за ними ноты.
    static class VstMap { public const int Block = 2048, N = 0, Flags = 4, Pos = 8, Lag = 16, Count = 20, Sound = 64, Note = Sound + Block * 4 * 4, Notes = 256, Size = Note + Notes * 16; }

    // ---- процесс плагина ----
    class VstRoom
    {
        readonly VstHost host = new VstHost(); IntPtr hostMe, factory, comp, proc, ctrl, view, data, ctx; bool single; int[] inCh, outCh; IntPtr[][] inBuf, outBuf; IntPtr ins, outs; readonly VstChanges changes = new VstChanges(), told = new VstChanges(); readonly VstEvents notes = new VstEvents(); IntPtr midi; readonly Dictionary<int, long> wheels = new Dictionary<int, long>(); bool tool;
        Com.FP process; IntPtr map; EventWaitHandle go, done; volatile bool quit; readonly object busy = new object(); Forms.Form form; Forms.Panel area; Forms.Timer soon; string name; double rate; bool sizing; readonly float[] l = new float[VstMap.Block], r = new float[VstMap.Block];
        static readonly object said = new object(); static TextWriter to;
        static void Tell(string s) { lock (said) { to.WriteLine("NR:" + s); to.Flush(); } }
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristics(string s, ref int i); [DllImport("kernel32.dll")] static extern int SetErrorMode(int m); [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int a, ref int v, int n); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int k, int f);

        public static int Main1(string[] a)
        {
            to = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)); SetErrorMode(0x8003);
            try
            {
                if (a[1] == "scan") { foreach (string[] x in V3.Inside(V3.Load(a[2]))) Tell("plug " + string.Join("\t", x.Select(s => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')))); Tell("end"); Quit(0); }
                Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException); var v = new VstRoom { tool = a.Length > 7 && a[7] == "tool" }; v.Open(a[2], new Guid(a[3]), double.Parse(a[4], CultureInfo.InvariantCulture), a[5], a[6]); Forms.Application.Run(); Quit(0);
            }
            catch (Exception ex) { Tell("error " + ex.Message.Replace('\n', ' ').Replace('\r', ' ')); Quit(1); }
            return 0;
        }
        // Чужие библиотеки могут зависнуть при обычном выходе, поэтому процесс завершается сразу.
        static void Quit(int code) { System.Diagnostics.Process.GetCurrentProcess().Kill(); }

        static byte[] Part(string s, int i) { string[] p = s.Split('|'); return i < p.Length && p[i].Length > 0 ? Convert.FromBase64String(p[i]) : null; }
        static IntPtr Ptr(object o, Type t) { return Marshal.GetComInterfaceForObject(o, t); }
        void Open(string path, Guid id, double rate, string mapName, string title)
        {
            this.rate = rate; name = title; string line = Console.In.ReadLine() ?? ""; string state = line.StartsWith("state ") ? line.Substring(6) : ""; hostMe = Ptr(host, typeof(IVstHost)); factory = V3.Load(path);
            IntPtr f3 = V3.Ask(factory, V3.Factory3); if (f3 != IntPtr.Zero) Com.Get<Com.FP>(f3, 9)(f3, hostMe); Guid g = V3.Component; if (Com.Get<V3.FCreate>(factory, 6)(factory, ref id, ref g, out comp) != 0 || comp == IntPtr.Zero) throw new InvalidOperationException("Плагин не создался. Возможно, у него нет лицензии на этом компьютере");
            if (Com.Get<Com.FP>(comp, 3)(comp, hostMe) != 0) throw new InvalidOperationException("Плагин не запустился. Возможно, у него нет лицензии на этом компьютере"); proc = V3.Ask(comp, V3.Processor); if (proc == IntPtr.Zero) throw new InvalidOperationException("Плагин не умеет обрабатывать звук");
            ctrl = V3.Ask(comp, V3.Controller); single = ctrl != IntPtr.Zero;
            if (!single) { IntPtr c = Marshal.AllocHGlobal(16); if (Com.Get<Com.FP>(comp, 5)(comp, c) == 0) { var cg = (Guid)Marshal.PtrToStructure(c, typeof(Guid)); g = V3.Controller; if (Com.Get<V3.FCreate>(factory, 6)(factory, ref cg, ref g, out ctrl) != 0) ctrl = IntPtr.Zero; else if (ctrl != IntPtr.Zero && Com.Get<Com.FP>(ctrl, 3)(ctrl, hostMe) != 0) ctrl = IntPtr.Zero; } }
            if (ctrl != IntPtr.Zero) { Com.Get<Com.FP>(ctrl, 16)(ctrl, Ptr(host, typeof(IVstHandler))); if (!single) { IntPtr p = V3.Ask(comp, V3.Point), q = V3.Ask(ctrl, V3.Point); if (p != IntPtr.Zero && q != IntPtr.Zero) { Com.Get<Com.FP>(p, 3)(p, q); Com.Get<Com.FP>(q, 3)(q, p); } } }
            Put(state); Wire();
            // Память и сигналы создала студия.
            var mm = MemoryMappedFile.OpenExisting(mapName); var va = mm.CreateViewAccessor(); map = va.SafeMemoryMappedViewHandle.DangerousGetHandle(); GC.KeepAlive(mm); keep = new object[] { mm, va }; go = EventWaitHandle.OpenExisting(mapName + "g"); done = EventWaitHandle.OpenExisting(mapName + "d"); Lag();
            soon = new Forms.Timer { Interval = 400 }; soon.Tick += delegate { soon.Stop(); Tell("state " + State()); }; var ui = new Forms.Control(); ui.CreateControl(); IntPtr h = ui.Handle; Action<Action> post = a => { try { ui.BeginInvoke(a); } catch (InvalidOperationException) { } };
            host.Changed = () => post(delegate { soon.Stop(); soon.Start(); }); host.Again = f => post(delegate { if ((f & (1 | 2 | 8 | 32)) != 0) lock (busy) { Off(); if ((f & 2) != 0) Wire(); else On(); Lag(); } soon.Stop(); soon.Start(); }); host.Size = Resize;
            new Thread(Sound) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
            new Thread(delegate() { string s; while ((s = Console.In.ReadLine()) != null) { string c = s; if (c == "quit") break; post(delegate { if (c == "show") Show(); else if (c == "hide") Hide(); else if (c == "save") Tell("state " + State()); else if (c == "knobs") Knobs(); else if (c.StartsWith("turn ")) Turn(c.Substring(5)); else if (c.StartsWith("state ")) lock (busy) Put(c.Substring(6)); }); } Quit(0); }) { IsBackground = true }.Start();
            midi = V3.Ask(ctrl, V3.Midi); Tell("ready " + (tool ? 0 : inCh[0]) + " " + outCh[0] + " " + Marshal.ReadInt32(map, VstMap.Lag) + (tool ? " tool" : ""));
        }
        object[] keep;
        void Lag() { Marshal.WriteInt32(map, VstMap.Lag, Math.Max(0, Com.Get<Com.F0>(proc, 6)(proc))); }
        void On() { Com.Get<V3.FB>(comp, 11)(comp, 1); Com.Get<V3.FB>(proc, 8)(proc, 1); } void Off() { Com.Get<V3.FB>(proc, 8)(proc, 0); Com.Get<V3.FB>(comp, 11)(comp, 0); }
        int[] Buses(int dir) { var info = Marshal.AllocHGlobal(280); int n = Com.Get<Com.FII>(comp, 7)(comp, 0, dir); var r = new int[n]; for (int i = 0; i < n; i++) if (Com.Get<V3.FInfo>(comp, 8)(comp, 0, dir, i, info) == 0) r[i] = Math.Max(0, Marshal.ReadInt32(info, 8)); Marshal.FreeHGlobal(info); return r; }
        // Просим стерео. Если плагин умеет только моно, берём что есть. Дополнительные входы остаются выключены и получают тишину.
        void Wire()
        {
            inCh = Buses(0); outCh = Buses(1); if (tool && Com.Get<Com.FII>(comp, 7)(comp, 1, 0) == 0) throw new InvalidOperationException("Это эффект, а не инструмент: он не принимает ноты"); if (!tool && inCh.Length == 0 || outCh.Length == 0) throw new InvalidOperationException("Это инструмент, а не эффект: у него нет входа звука");
            Func<int[], long[]> arr = c => c.Select((x, i) => i == 0 && !(tool && c == inCh) ? 3L : x == 1 ? 1L << 19 : x == 2 ? 3L : 0L).ToArray(); Com.Get<V3.FArr>(proc, 3)(proc, arr(inCh), inCh.Length, arr(outCh), outCh.Length); inCh = Buses(0); outCh = Buses(1); if (!tool && inCh[0] == 0 || outCh[0] == 0) throw new InvalidOperationException("Плагин не принимает обычный стереозвук");
            for (int d = 0; d < 2; d++) for (int i = 0; i < (d == 0 ? inCh : outCh).Length; i++) Com.Get<V3.FBus>(comp, 10)(comp, 0, d, i, (byte)(i == 0 && !(tool && d == 0) ? 1 : 0)); if (tool) Com.Get<V3.FBus>(comp, 10)(comp, 1, 0, 0, 1);
            IntPtr s = Marshal.AllocHGlobal(24); Marshal.WriteInt32(s, 0, 0); Marshal.WriteInt32(s, 4, 0); Marshal.WriteInt32(s, 8, VstMap.Block); Marshal.WriteInt64(s, 16, BitConverter.DoubleToInt64Bits(rate)); if (Com.Get<Com.FP>(proc, 7)(proc, s) != 0) throw new InvalidOperationException("Плагин не принял частоту " + rate + " Гц"); Marshal.FreeHGlobal(s);
            ins = Bufs(inCh, out inBuf); outs = Bufs(outCh, out outBuf); process = Com.Get<Com.FP>(proc, 9);
            if (data == IntPtr.Zero) { data = Marshal.AllocHGlobal(80); ctx = Marshal.AllocHGlobal(112); for (int i = 0; i < 112; i += 4) Marshal.WriteInt32(ctx, i, 0); }
            for (int i = 0; i < 80; i += 4) Marshal.WriteInt32(data, i, 0); Marshal.WriteInt32(data, 12, inCh.Length); Marshal.WriteInt32(data, 16, outCh.Length); Marshal.WriteIntPtr(data, 24, ins); Marshal.WriteIntPtr(data, 32, outs); Marshal.WriteIntPtr(data, 40, changes.Me); Marshal.WriteIntPtr(data, 48, told.Me); Marshal.WriteIntPtr(data, 56, notes.Me); Marshal.WriteIntPtr(data, 72, ctx);
            Marshal.WriteInt64(ctx, 8, BitConverter.DoubleToInt64Bits(rate)); Marshal.WriteInt64(ctx, 72, BitConverter.DoubleToInt64Bits(120)); Marshal.WriteInt32(ctx, 80, 4); Marshal.WriteInt32(ctx, 84, 4); On();
        }
        static readonly float[] Still = new float[VstMap.Block];
        static IntPtr Bufs(int[] ch, out IntPtr[][] b) { b = ch.Select(n => Enumerable.Range(0, n).Select(i => { IntPtr p = Marshal.AllocHGlobal(VstMap.Block * 4 + 64); p = new IntPtr((p.ToInt64() + 63) / 64 * 64); Marshal.Copy(Still, 0, p, Still.Length); return p; }).ToArray()).ToArray(); IntPtr r = Marshal.AllocHGlobal(24 * ch.Length); for (int i = 0; i < ch.Length; i++) { IntPtr l = Marshal.AllocHGlobal(8 * Math.Max(1, ch[i])); for (int k = 0; k < ch[i]; k++) Marshal.WriteIntPtr(l, k * 8, b[i][k]); Marshal.WriteInt32(r, i * 24, ch[i]); Marshal.WriteInt32(r, i * 24 + 4, 0); Marshal.WriteInt64(r, i * 24 + 8, 0); Marshal.WriteIntPtr(r, i * 24 + 16, l); } return r; }

        void Sound()
        {
            int task = 0; try { AvSetMmThreadCharacteristics("Pro Audio", ref task); } catch (Exception) { }
            while (!quit)
            {
                bool asked = go.WaitOne(60); if (!asked && host.Turned.IsEmpty) continue; int n = asked ? Math.Max(1, Math.Min(VstMap.Block, Marshal.ReadInt32(map, VstMap.N))) : 256;
                lock (busy)
                {
                    if (asked) { IntPtr a = map + VstMap.Sound; Marshal.Copy(a, l, 0, n); Marshal.Copy(a + VstMap.Block * 4, r, 0, n); } else { Array.Clear(l, 0, n); Array.Clear(r, 0, n); }
                    if (asked && (Marshal.ReadInt32(map, VstMap.Flags) & 1) != 0) { Com.Get<V3.FB>(proc, 8)(proc, 0); Com.Get<V3.FB>(proc, 8)(proc, 1); } // место в песне сменилось: прежние хвосты не нужны
                    IntPtr[] i0 = tool ? null : inBuf[0], o0 = outBuf[0]; if (tool) { } else if (i0.Length == 1) { for (int k = 0; k < n; k++) l[k] = (l[k] + r[k]) * .5f; Marshal.Copy(l, 0, i0[0], n); } else { Marshal.Copy(l, 0, i0[0], n); Marshal.Copy(r, 0, i0[1], n); }
                    changes.Clear(); told.Clear(); KeyValuePair<uint, double> x; int at; while (host.Turned.TryDequeue(out x)) { VstQueue q = changes.Of(x.Key, out at); q.Value = x.Value; q.N = 1; } notes.N = 0; if (asked && tool) Notes();
                    long pos = asked ? Marshal.ReadInt64(map, VstMap.Pos) : 0; Marshal.WriteInt32(data, 8, n); Marshal.WriteInt32(ctx, 0, (asked ? 2 : 0) | 1 << 10 | 1 << 13 | 1 << 17 | 1 << 9); Marshal.WriteInt64(ctx, 16, pos); Marshal.WriteInt64(ctx, 32, pos); Marshal.WriteInt64(ctx, 40, BitConverter.DoubleToInt64Bits(pos / rate * 2));
                    for (int b = 0; b < outCh.Length; b++) Marshal.WriteInt64(outs, b * 24 + 8, 0); process(proc, data);
                    if (asked) { Marshal.Copy(o0[0], l, 0, n); if (o0.Length > 1) Marshal.Copy(o0[1], r, 0, n); IntPtr a = map + VstMap.Sound + VstMap.Block * 8; Marshal.Copy(l, 0, a, n); Marshal.Copy(o0.Length > 1 ? r : l, 0, a + VstMap.Block * 4, n); }
                }
                if (asked) done.Set();
            }
        }

        void Notes()
        {
            int k = Math.Max(0, Math.Min(VstMap.Notes, Marshal.ReadInt32(map, VstMap.Count))); for (int i = 0; i < k; i++)
            {
                IntPtr a = map + VstMap.Note + i * 16; var e = new KeyNote { At = Marshal.ReadInt32(a), Kind = Marshal.ReadInt32(a, 4), Key = Marshal.ReadInt32(a, 8), Value = BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(a, 12)), 0) }; if (e.Kind != 2) { notes.All[notes.N++] = e; continue; }
                long id; if (!wheels.TryGetValue(e.Key, out id)) { id = -1; if (midi != IntPtr.Zero) { IntPtr r1 = Marshal.AllocHGlobal(8); if (Com.Get<V3.FCc>(midi, 3)(midi, 0, 0, (short)e.Key, r1) == 0) id = (uint)Marshal.ReadInt32(r1); Marshal.FreeHGlobal(r1); } wheels[e.Key] = id; } if (id < 0) continue; int at; VstQueue q = changes.Of((uint)id, out at); q.Value = e.Value; q.N = 1;
            }
        }

        // ---- настройки плагина ----
        string State()
        {
            Func<IntPtr, int, string> get = (o, slot) => { var s = new VstStream(null); IntPtr p = Ptr(s, typeof(IVstStream)); int r = Com.Get<Com.FP>(o, slot)(o, p); Marshal.Release(p); return r == 0 ? Convert.ToBase64String(s.All) : ""; };
            return get(comp, 13) + "|" + (ctrl == IntPtr.Zero ? "" : get(ctrl, 7));
        }
        // Ручки плагина: номер, имя, единица, где стоит, что показывает, сколько у неё ступеней и что она показывает на пяти местах от начала до конца.
        const int MostKnobs = 400;
        static string Wide(IntPtr p) { string s = Marshal.PtrToStringUni(p, 128); int n = s.IndexOf('\0'); return (n < 0 ? s : s.Substring(0, n)).Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim(); }
        string Shows(uint id, double v) { IntPtr b = Marshal.AllocHGlobal(260); try { Marshal.WriteInt32(b, 0); return Com.Get<V3.FSay>(ctrl, 10)(ctrl, id, v, b) == 0 ? Wide(b).Replace('|', '/') : ""; } finally { Marshal.FreeHGlobal(b); } }
        static string Num(double v) { return v.ToString("0.######", CultureInfo.InvariantCulture); }
        void Knobs()
        {
            if (ctrl != IntPtr.Zero)
            {
                IntPtr b = Marshal.AllocHGlobal(800); int n = Com.Get<Com.F0>(ctrl, 8)(ctrl), told1 = 0; for (int i = 0; i < n && told1 < MostKnobs; i++)
                {
                    for (int k = 0; k < 800; k += 4) Marshal.WriteInt32(b, k, 0); if (Com.Get<Com.FIP>(ctrl, 9)(ctrl, i, b) != 0) continue; int flags = Marshal.ReadInt32(b, 788); if ((flags & 1) == 0 || (flags & (2 | 16)) != 0) continue; uint id = (uint)Marshal.ReadInt32(b, 0); string title = Wide(b + 4); if (title.Length == 0) continue;
                    double v = Com.Get<V3.FGet>(ctrl, 14)(ctrl, id); told1++; Tell("knob " + string.Join("\t", new[] { id.ToString(CultureInfo.InvariantCulture), title, Wide(b + 516), Num(v), Shows(id, v), Marshal.ReadInt32(b, 772).ToString(CultureInfo.InvariantCulture), string.Join("|", new[] { 0, .25, .5, .75, 1 }.Select(x => Shows(id, x))) }));
                }
                Marshal.FreeHGlobal(b);
            }
            Tell("knobsend");
        }
        // «номер=0.5» двигает ручку, «номер~-12» ставит то, что плагин понимает словами. Меняем и окно плагина, и звук.
        void Turn(string s)
        {
            foreach (string one in s.Split('\t'))
            {
                int at = one.IndexOfAny(new[] { '=', '~' }); uint id; double v; if (ctrl == IntPtr.Zero || at <= 0 || !uint.TryParse(one.Substring(0, at), out id)) continue; string to1 = one.Substring(at + 1);
                if (one[at] == '~') { IntPtr r1 = Marshal.AllocHGlobal(8); try { Marshal.WriteInt64(r1, BitConverter.DoubleToInt64Bits(-1)); if (Com.Get<V3.FRead>(ctrl, 11)(ctrl, id, to1, r1) != 0) continue; v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(r1)); } finally { Marshal.FreeHGlobal(r1); } } else if (!double.TryParse(to1, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (!(v >= 0 && v <= 1)) continue; Com.Get<V3.FSet>(ctrl, 15)(ctrl, id, v); host.Turned.Enqueue(new KeyValuePair<uint, double>(id, v));
            }
            soon.Stop(); soon.Start(); Tell("turned");
        }
        void Put(string state)
        {
            Action<IntPtr, int, byte[]> set = (o, slot, d) => { if (o == IntPtr.Zero || d == null || d.Length == 0) return; IntPtr p = Ptr(new VstStream(d), typeof(IVstStream)); Com.Get<Com.FP>(o, slot)(o, p); Marshal.Release(p); };
            byte[] a = Part(state, 0), b = Part(state, 1); if (a == null) { var s = new VstStream(null); IntPtr p = Ptr(s, typeof(IVstStream)); if (Com.Get<Com.FP>(comp, 13)(comp, p) == 0) a = s.All; Marshal.Release(p); } else set(comp, 12, a); set(ctrl, 5, a); set(ctrl, 6, b);
        }

        // ---- окно плагина ----
        class Host1 : Forms.Form { public Action Put1; public static readonly bool Aside = Environment.GetEnvironmentVariable("NEORING_VST_ASIDE") == "1"; /* для проверок: окно позади всех и без фокуса */ protected override bool ShowWithoutActivation { get { return Aside; } } protected override void OnFormClosing(Forms.FormClosingEventArgs e) { if (e.CloseReason == Forms.CloseReason.UserClosing) { e.Cancel = true; Hide(); if (Put1 != null) Put1(); Tell("hidden"); } base.OnFormClosing(e); } }
        void Show()
        {
            if (form != null) { form.Show(); if (form.WindowState == Forms.FormWindowState.Minimized) form.WindowState = Forms.FormWindowState.Normal; form.Activate(); Tell("shown " + form.ClientSize.Width + " " + form.ClientSize.Height); return; }
            view = ctrl == IntPtr.Zero ? IntPtr.Zero : Com.Get<V3.FView>(ctrl, 17)(ctrl, "editor"); if (view == IntPtr.Zero || Com.Get<V3.FType>(view, 3)(view, "HWND") != 0) { Tell("nowindow"); return; }
            form = new Host1 { Text = name, FormBorderStyle = Forms.FormBorderStyle.FixedSingle, MaximizeBox = false, MinimizeBox = false, StartPosition = Forms.FormStartPosition.CenterScreen, TopMost = true, BackColor = System.Drawing.Color.FromArgb(0x10, 0x1A, 0x20), AutoScaleMode = Forms.AutoScaleMode.None, ShowIcon = false, ShowInTaskbar = false };
            ((Host1)form).Put1 = delegate { Tell("state " + State()); }; /* пресеты некоторые плагины меняют молча */ if (Host1.Aside) { form.StartPosition = Forms.FormStartPosition.Manual; form.Location = new System.Drawing.Point(20, 20); form.TopMost = false; } area = new Forms.Panel { Dock = Forms.DockStyle.Fill }; form.Controls.Add(area); int dark = 1; try { DwmSetWindowAttribute(form.Handle, 20, ref dark, 4); } catch (Exception) { }
            Com.Get<Com.FP>(view, 12)(view, Ptr(host, typeof(IVstFrame))); Fit(); if (Com.Get<V3.FAttach>(view, 4)(view, area.Handle, "HWND") != 0) { form.Dispose(); form = null; view = IntPtr.Zero; Tell("nowindow"); return; }
            Fit(); if (Com.Get<Com.F0>(view, 13)(view) == 0) { form.FormBorderStyle = Forms.FormBorderStyle.Sizable; area.SizeChanged += delegate { if (!sizing) Send(area.ClientSize.Width, area.ClientSize.Height); }; } form.Show(); if (Host1.Aside) SetWindowPos(form.Handle, new IntPtr(1), 0, 0, 0, 0, 0x13); else form.Activate(); Tell("shown " + form.ClientSize.Width + " " + form.ClientSize.Height);
        }
        void Hide() { if (form == null || !form.Visible) return; form.Hide(); Tell("state " + State()); Tell("hidden"); }
        static IntPtr Rect4(int w, int h) { IntPtr r = Marshal.AllocHGlobal(16); Marshal.WriteInt32(r, 0, 0); Marshal.WriteInt32(r, 4, 0); Marshal.WriteInt32(r, 8, w); Marshal.WriteInt32(r, 12, h); return r; }
        void Send(int w, int h) { IntPtr r = Rect4(w, h); Com.Get<Com.FP>(view, 10)(view, r); Marshal.FreeHGlobal(r); }
        void Fit() { IntPtr r = Rect4(0, 0); if (Com.Get<Com.FP>(view, 9)(view, r) == 0) Set(Marshal.ReadInt32(r, 8) - Marshal.ReadInt32(r, 0), Marshal.ReadInt32(r, 12) - Marshal.ReadInt32(r, 4)); Marshal.FreeHGlobal(r); }
        void Set(int w, int h) { if (w < 20 || h < 20 || form == null) return; sizing = true; form.ClientSize = new System.Drawing.Size(w, h); sizing = false; }
        int Resize(IntPtr v, IntPtr r) { int w = Marshal.ReadInt32(r, 8) - Marshal.ReadInt32(r, 0), h = Marshal.ReadInt32(r, 12) - Marshal.ReadInt32(r, 4); Set(w, h); Send(w, h); return 0; }
    }

    // ---- сторона студии ----
    // Что известно о плагине: из этого он собирается заново, когда открывают песню.
    class PlugRow { public string File, Id, Name, State; public bool Off; }
    class PlugKnob { public uint Id; public string Name, Unit, Shows; public double Value; public int Steps; public string[] Marks; }
    class PlugInfo { public string File { get; set; } public string Id { get; set; } public string Name { get; set; } public string Maker { get; set; } public string Kind { get; set; } public bool Tool { get; set; } } // Tool: инструмент, играет ноты

    class Plug
    {
        public readonly PlugRow Row; public Action<Plug> Changed, Broke; public volatile bool Ready, Wanted; public volatile string Error; public int Rate; public bool Shown; public string Size = ""; public bool Tool; // Tool: ждём инструмент, а не эффект
        public readonly float[] L = new float[Mixer.Most], R = new float[Mixer.Most]; readonly object gate = new object(); System.Diagnostics.Process p; MemoryMappedFile mm; MemoryMappedViewAccessor va; IntPtr map; EventWaitHandle go, done; bool late; int missed; long next = -1;
        static readonly HashSet<uint> kids = new HashSet<uint>(); public static bool Ours(uint pid) { lock (kids) return kids.Contains(pid); } // окно плагина: человек всё ещё в NeoRing
        public Plug(PlugRow r) { Row = r; }
        public int Lag { get { return Ready ? Marshal.ReadInt32(map, VstMap.Lag) : 0; } }

        public void Start(int rate)
        {
            Stop(); Rate = rate; Error = null; Wanted = true; if (!PlugList.Known(Row.File) || !System.Text.RegularExpressions.Regex.IsMatch(Row.Id ?? "", "^[0-9A-Za-z-]+$")) { Error = "Плагина нет на этом компьютере"; return; } string n = "Local\\NeoRingVst" + Guid.NewGuid().ToString("N"); mm = MemoryMappedFile.CreateNew(n, VstMap.Size); va = mm.CreateViewAccessor(); map = va.SafeMemoryMappedViewHandle.DangerousGetHandle(); go = new EventWaitHandle(false, EventResetMode.AutoReset, n + "g"); done = new EventWaitHandle(false, EventResetMode.AutoReset, n + "d"); late = false; missed = 0; next = -1;
            var i = Exe("run \"" + Row.File + "\" " + Row.Id + " " + rate + " " + n + " \"" + (Row.Name ?? "").Replace("\"", "") + "\"" + (Tool ? " tool" : "")); var q = System.Diagnostics.Process.Start(i); p = q; lock (kids) kids.Add((uint)q.Id); q.StandardInput.WriteLine("state " + (Row.State ?? "").Replace("\r", "").Replace("\n", "")); q.StandardInput.Flush();
            new Thread(delegate() { try { string s; while ((s = q.StandardOutput.ReadLine()) != null) if (s.StartsWith("NR:")) Heard(q, s.Substring(3)); } catch (Exception) { } if (p == q) { Ready = false; if (Error == null) Error = "Плагин неожиданно закрылся"; var b = Broke; if (b != null) b(this); } }) { IsBackground = true }.Start();
        }
        internal static System.Diagnostics.ProcessStartInfo Exe(string args) { return new System.Diagnostics.ProcessStartInfo(typeof(Plug).Assembly.Location, "--vst " + args) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = new UTF8Encoding(false), CreateNoWindow = true }; }
        List<PlugKnob> knobs; List<PlugKnob> read; readonly ManualResetEvent told = new ManualResetEvent(false), turned = new ManualResetEvent(false); static double Dbl(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        // Не для потока окна: ждёт ответа плагина.
        public List<PlugKnob> Knobs(int ms = 15000) { DateTime end = DateTime.Now.AddMilliseconds(ms); while (!Ready) { if (Error != null) throw new InvalidOperationException(Error); if (DateTime.Now > end) throw new InvalidOperationException("Плагин ещё не запустился"); Thread.Sleep(50); } told.Reset(); read = new List<PlugKnob>(); Say("knobs"); if (!told.WaitOne(ms)) throw new InvalidOperationException("Плагин не показал свои ручки"); return knobs; }
        public void Turn(IEnumerable<KeyValuePair<uint, double>> l) { turned.Reset(); Say("turn " + string.Join("\t", l.Select(x => x.Key.ToString(CultureInfo.InvariantCulture) + "=" + x.Value.ToString("0.######", CultureInfo.InvariantCulture)))); if (!turned.WaitOne(8000)) throw new InvalidOperationException("Плагин не ответил на поворот ручек"); }
        void Heard(System.Diagnostics.Process q, string s)
        {
            if (p != q) return; if (s.StartsWith("knob ")) { string[] x = s.Substring(5).Split('\t'); uint id; if (x.Length > 6 && read != null && uint.TryParse(x[0], out id)) read.Add(new PlugKnob { Id = id, Name = x[1], Unit = x[2], Value = Dbl(x[3]), Shows = x[4], Steps = (int)Dbl(x[5]), Marks = x[6].Split('|') }); return; } if (s == "knobsend") { knobs = read; read = null; told.Set(); return; } if (s == "turned") { turned.Set(); return; } if (s.StartsWith("ready ")) { Ready = true; } else if (s.StartsWith("error ")) Error = s.Substring(6); else if (s.StartsWith("state ")) { Row.State = s.Substring(6); } else if (s.StartsWith("shown ")) { Shown = true; Size = s.Substring(6); } else if (s == "hidden") Shown = false; else if (s == "nowindow") Size = "нет"; var c = Changed; if (c != null) c(this);
        }
        public void Say(string s) { try { var q = p; if (q != null) { q.StandardInput.WriteLine(s); q.StandardInput.Flush(); } } catch (Exception) { } } // процесс уже закрылся
        public void Stop()
        {
            Wanted = false; var q = p; p = null; Ready = false; Shown = false; if (q == null) return; try { q.StandardInput.WriteLine("quit"); q.StandardInput.Close(); } catch (Exception) { }
            lock (gate) { va.Dispose(); mm.Dispose(); go.Dispose(); done.Dispose(); map = IntPtr.Zero; } ThreadPool.QueueUserWorkItem(delegate { uint id = (uint)q.Id; try { if (!q.WaitForExit(1500)) q.Kill(); } catch (Exception) { } lock (kids) kids.Remove(id); q.Dispose(); }); // это наш собственный процесс
        }

        // Берёт звук с места at (дорожку или то, что вышло из плагина перед ним), пропускает через плагин и кладёт в L и R. patient: песню сохраняют, спешить некуда.
        // Плагин отдаёт звук с опозданием, поэтому дорожка читается вперёд на это опоздание. false: плагин не успел, играем как есть.
        public bool Take(Plug[] line, int me, Lane q, long at, int n, bool patient, long until)
        {
            if (!Ready) return false; if (patient) Monitor.Enter(gate); else if (!Monitor.TryEnter(gate)) return false; bool ok = false;
            try
            {
                if (!Ready || map == IntPtr.Zero) return false; int lag = Math.Max(0, Math.Min(Rate, Marshal.ReadInt32(map, VstMap.Lag))); Func<int> rest = () => patient ? 5000 : Math.Max(3, (int)((until - System.Diagnostics.Stopwatch.GetTimestamp()) * 1000 / System.Diagnostics.Stopwatch.Frequency)); bool jump = next != at; next = -1;
                if (late) { if (!done.WaitOne(patient ? 5000 : 0)) { Miss(); return false; } late = false; jump = true; }
                if (jump) { long from = at; int left = lag; bool first = true; while (left > 0) { int k = Math.Min(left, VstMap.Block); Chain.Fill(line, me - 1, q, from, L, R, k, patient, until); if (!Pass(from, k, first, rest())) return false; first = false; from += k; left -= k; } jump = first; }
                Chain.Fill(line, me - 1, q, at + lag, L, R, n, patient, until); for (int k = 0; k < n; k += VstMap.Block) if (!Pass(at + lag + k, Math.Min(VstMap.Block, n - k), jump && k == 0, rest(), k)) return false;
                next = at + n; missed = 0; ok = true; return true;
            }
            finally { if (!ok) Monitor.Exit(gate); }
        }
        // Игра вживую: звук идёт подряд, без заглядывания вперёд. Инструмент получает ноты. false: плагин не успел, ноты дождутся следующего куска.
        readonly List<KeyNote> notes = new List<KeyNote>(); long live;
        public void Note(KeyNote n) { lock (notes) if (notes.Count < VstMap.Notes * 4) notes.Add(n); }
        public bool Run(float[] l, float[] r, int n, int wait)
        {
            if (!Ready || !Monitor.TryEnter(gate)) return false; try
            {
                if (!Ready || map == IntPtr.Zero) return false; if (late) { if (!done.WaitOne(wait)) { Miss(); return false; } late = false; } Array.Copy(l, L, n); Array.Copy(r, R, n);
                for (int k = 0; k < n; k += VstMap.Block)
                {
                    int m = Math.Min(VstMap.Block, n - k), c = 0; lock (notes) { int left = 0; foreach (KeyNote x in notes) { if (x.At >= k + m || c >= VstMap.Notes) { notes[left++] = x; continue; } IntPtr a = map + VstMap.Note + c++ * 16; Marshal.WriteInt32(a, Math.Max(0, x.At - k)); Marshal.WriteInt32(a, 4, x.Kind); Marshal.WriteInt32(a, 8, x.Key); Marshal.WriteInt32(a, 12, BitConverter.ToInt32(BitConverter.GetBytes(x.Value), 0)); } notes.RemoveRange(left, notes.Count - left); for (int i = 0; i < left && k + m >= n; i++) { KeyNote y = notes[i]; y.At = 0; notes[i] = y; } }
                    Marshal.WriteInt32(map, VstMap.Count, c); if (!Pass(live, m, false, wait, k)) return false; live += m;
                }
                missed = 0; Array.Copy(L, l, n); Array.Copy(R, r, n); return true;
            }
            finally { Monitor.Exit(gate); }
        }
        public void Leave() { Monitor.Exit(gate); }
        bool Pass(long pos, int n, bool fresh, int wait, int off = 0)
        {
            IntPtr a = map + VstMap.Sound; Marshal.Copy(L, off, a, n); Marshal.Copy(R, off, a + VstMap.Block * 4, n); Marshal.WriteInt32(map, VstMap.N, n); Marshal.WriteInt32(map, VstMap.Flags, fresh ? 1 : 0); Marshal.WriteInt64(map, VstMap.Pos, pos); go.Set();
            if (!done.WaitOne(wait)) { late = true; Miss(); return false; } a += VstMap.Block * 8; Marshal.Copy(a, L, off, n); Marshal.Copy(a + VstMap.Block * 4, R, off, n); for (int i = off; i < off + n; i++) { if (!(Math.Abs(L[i]) < 16)) L[i] = 0; if (!(Math.Abs(R[i]) < 16)) R[i] = 0; } return true;
        }
        void Miss() { missed++; } public bool Slow { get { return missed > 40; } }
    }

    // Список плагинов на компьютере. Каждый файл открывается в своём процессе: сломанный не помешает остальным.
    static class PlugList
    {
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Plugins.json"); public static Func<string[]> Places = PlugPlaces.All; public static int Old; // сколько 32-битных пропущено
        // Песню могли прислать: открываем плагины только из обычных папок для плагинов.
        public static bool Known(string f) { try { string x = Path.GetFullPath(f); return x.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase) && Places().Any(d => x.StartsWith(Path.GetFullPath(d).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) && File.Exists(V3.Real(x)); } catch (Exception) { return false; } }
        public class Box { public string File, Stamp; public int V; /* 2: вместе с инструментами */ public List<PlugInfo> All = new List<PlugInfo>(); public string Error; }
        static IEnumerable<string> Files(string dir, int deep) { if (!Directory.Exists(dir)) yield break; string[] l; try { l = Directory.GetFileSystemEntries(dir); } catch (Exception) { yield break; } foreach (string f in l) if (f.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase)) { if (File.Exists(V3.Real(f))) yield return f; } else if (deep > 0 && Directory.Exists(f)) foreach (string x in Files(f, deep - 1)) yield return x; }
        // Долго только в первый раз и для новых файлов.
        public static List<PlugInfo> Find(List<string> bad, bool tools = false)
        {
            var js = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }; var had = new List<Box>(); try { if (File.Exists(FilePath)) had = js.Deserialize<List<Box>>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? had; } catch (Exception) { }
            var every = Places().SelectMany(d => Files(d, 4)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); var fit = every.Where(f => PlugPlaces.Fits(V3.Real(f))).ToList(); Old = every.Count - fit.Count; /* одна и та же оболочка бывает в двух папках */ var now = fit.GroupBy(f => Path.GetFileName(f).ToLowerInvariant() + "|" + new FileInfo(V3.Real(f)).Length).Select(g => g.First()).Select(f => new { F = f, S = File.GetLastWriteTimeUtc(V3.Real(f)).Ticks + ":" + new FileInfo(V3.Real(f)).Length }).ToList(); var res = new Box[now.Count];
            System.Threading.Tasks.Parallel.For(0, now.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, i => { res[i] = had.FirstOrDefault(b => b.File == now[i].F && b.Stamp == now[i].S && b.Error == null && b.V == 2) ?? Scan(now[i].F, now[i].S); });
            try { SongStore.Write(FilePath, js.Serialize(res)); } catch (Exception) { } bad.AddRange(res.Where(b => b.Error != null).Select(b => Path.GetFileNameWithoutExtension(b.File))); return res.SelectMany(b => b.All).Where(x => x.Tool == tools).GroupBy(x => x.Id + "|" + x.Name).Select(g => g.First()).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        static Box Scan(string f, string stamp)
        {
            var b = new Box { File = f, Stamp = stamp, V = 2 }; bool end = false; try
            {
                var p = System.Diagnostics.Process.Start(Plug.Exe("scan \"" + f + "\"")); p.StandardInput.Close(); var all = p.StandardOutput.ReadToEndAsync(); if (!all.Wait(60000)) { try { p.Kill(); } catch (Exception) { } b.Error = "не ответил"; return b; }
                foreach (string s in all.Result.Split('\n').Select(x => x.Trim('\r'))) { if (s == "NR:end") end = true; if (s.StartsWith("NR:error ")) b.Error = s.Substring(9); if (!s.StartsWith("NR:plug ")) continue; string[] x4 = s.Substring(8).Split('\t'); if (x4.Length > 3) b.All.Add(new PlugInfo { File = f, Id = x4[0], Name = x4[1], Maker = x4[2], Kind = x4[3].Replace("Fx|", "").Replace("|", ", "), Tool = x4[3].IndexOf("Instrument", StringComparison.OrdinalIgnoreCase) >= 0 }); } p.Dispose();
            }
            catch (Exception ex) { b.Error = ex.Message; }
            if (!end && b.Error == null) b.Error = "закрылся"; return b;
        }
    }
}
