// Звук пианино: инструмент (само пианино, встроенный синт или плагин VST), за ним плагины VST и встроенные плагины. Ноты приходят с окна, с клавиатуры и с MIDI-клавиатуры.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NeoRing
{
    // Что выбрано в пианино. Лежит рядом с программой и возвращается при следующем открытии.
    class KeysRow { public string Kind = "piano", Key = ""; public Dictionary<string, double> Knobs = new Dictionary<string, double>(); public PlugRow Tool; public List<PlugRow> Fx = new List<PlugRow>(); public List<RackRow> Own = new List<RackRow>(); }

    class KeysStage
    {
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "PianoSound.json"); const int Step = 2048;
        public readonly Track T = new Track { Name = "Пианино" }; public Plug Tool; public OwnKeys Own; public readonly int Rate; public Action<Plug> Told, Broke; // Told и Broke приходят не из потока окна
        readonly object gate = new object(); readonly Synth piano; short[] mono = new short[Step]; List<Tone> play; List<KeyNote> score; int next; long at, end; bool held, on; readonly HashSet<int> down = new HashSet<int>(), pedal = new HashSet<int>(); readonly HashSet<Plug> plugs = new HashSet<Plug>(); readonly Dictionary<string, Dictionary<string, double>> knobs = new Dictionary<string, Dictionary<string, double>>();
        public KeysStage(int rate) { Rate = rate; piano = new Synth(rate); }
        public string Kind { get { return Tool != null ? "vst" : Own != null ? "own" : "piano"; } } public string Title { get { return Tool != null ? PlugItem.Short(Tool.Row.Name) : Own != null ? Own.Title : "Пианино"; } }

        // ---- выбор и запись выбора ----
        public void Pick(string key, Dictionary<string, double> set = null)
        {
            OwnKeys o = string.IsNullOrEmpty(key) ? null : KeysShelf.Make(key); if (o != null) { if (set == null) knobs.TryGetValue(o.Key, out set); double v; if (set != null) foreach (Knob1 k in o.Knobs) if (set.TryGetValue(k.Key, out v)) k.Value = Math.Max(k.Min, Math.Min(k.Max, v)); o.Open(Rate); } Hush(); lock (gate) { Keep(); Own = o; Tool = null; } Plugs();
        }
        public void Pick(PlugRow row) { Hush(); lock (gate) { Keep(); Own = null; Tool = new Plug(row) { Tool = true }; } Plugs(); }
        void Keep() { if (Own != null) knobs[Own.Key] = Own.Knobs.ToDictionary(k => k.Key, k => k.Value); }
        public KeysRow Row { get { return new KeysRow { Kind = Kind, Key = Own == null ? "" : Own.Key, Knobs = Own == null ? new Dictionary<string, double>() : Own.Knobs.ToDictionary(k => k.Key, k => k.Value), Tool = Tool == null ? null : Tool.Row, Fx = T.Fx.All.Select(p => p.Row).ToList(), Own = T.Own.Rows }; } }
        public void Save() { try { SongStore.Write(FilePath, new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(Row)); } catch (Exception) { } } // не записалось: в другой раз
        public void Load()
        {
            KeysRow r = null; try { if (File.Exists(FilePath)) r = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<KeysRow>(File.ReadAllText(FilePath, Encoding.UTF8)); } catch (Exception) { } if (r == null) return;
            T.Fx.All = (r.Fx ?? new List<PlugRow>()).Where(x => x != null && x.File != null).Take(Chain.Most).Select(x => new Plug(x)).ToArray(); T.Own = Rack.Of(r.Own); if (r.Kind == "vst" && r.Tool != null && r.Tool.File != null) Tool = new Plug(r.Tool) { Tool = true }; else if (r.Kind == "own") Pick(r.Key, r.Knobs);
        }

        // ---- плагины живут, пока открыто окно ----
        public void Open() { on = true; Plugs(); } public void Shut() { Hush(); on = false; Plugs(); }
        public void Again(Plug p) { plugs.Remove(p); p.Stop(); Plugs(); }
        public void Plugs()
        {
            T.Own.Ready(Rate); var need = !on ? new List<Plug>() : T.Fx.All.Concat(Tool == null ? new Plug[0] : new[] { Tool }).ToList(); foreach (Plug p in plugs.Where(p => !need.Contains(p)).ToList()) { plugs.Remove(p); p.Stop(); }
            foreach (Plug p in need) { if (!plugs.Add(p)) continue; Plug me = p; p.Changed = q => { var t = Told; if (t != null) t(me); }; p.Broke = q => { var b = Broke; if (b != null) b(me); }; try { p.Start(Rate); } catch (Exception ex) { p.Error = ex.Message; } }
        }

        // ---- ноты ----
        void Send(int kind, int key, double v, int off)
        {
            if (Tool != null) { Tool.Note(new KeyNote { At = off, Kind = kind, Key = key, Value = (float)v }); return; }
            if (Own != null) { if (kind == 0) Own.Down(key, v); else if (kind == 1) Own.Up(key); else if (key == 129) Own.Bend((v - .5) * 4); return; } if (kind == 0) piano.Down(key, v); else if (kind == 1) piano.Up(key);
        }
        public void Down(int key, double vel = .8) { lock (gate) { if (down.Contains(key)) Send(1, key, 0, 0); pedal.Remove(key); down.Add(key); Send(0, key, vel, 0); } }
        public void Up(int key) { lock (gate) { if (!down.Remove(key)) return; if (held && Tool == null) pedal.Add(key); else Send(1, key, 0, 0); } }
        // Ручки MIDI-клавиатуры. Педаль для своих звуков держим сами.
        public void Wheel(int cc, double v) { lock (gate) { if (cc == 64) { held = v >= .5; if (!held) { foreach (int k in pedal) Send(1, k, 0, 0); pedal.Clear(); } } Send(2, cc, v, 0); } }
        public void Hush() { lock (gate) { play = null; score = null; foreach (int k in down.Concat(pedal).ToList()) Send(1, k, 0, 0); down.Clear(); pedal.Clear(); held = false; if (Own != null) Own.Hush(); piano.Stop(); } }

        // ---- запись с нот ----
        public bool Playing { get { lock (gate) return score != null; } }
        public double Clock { get { lock (gate) return score == null ? -1 : at * 1000.0 / Rate; } }
        public void Play(List<Tone> l) { Hush(); lock (gate) { play = l; var s = new List<KeyNote>(); foreach (Tone n in l) { int a = (int)((long)n.At * Rate / 1000), b = (int)((long)(n.At + Math.Max(60, n.Long)) * Rate / 1000); s.Add(new KeyNote { At = a, Key = n.Key, Kind = 0, Value = .8f }); s.Add(new KeyNote { At = b, Key = n.Key, Kind = 1 }); } score = s.OrderBy(x => x.At).ThenBy(x => -x.Kind).ToList(); next = 0; at = 0; end = score.Count == 0 ? 0 : score[score.Count - 1].At; } }

        // ---- звук ----
        void Source(float[] l, float[] r, int from, int n) { if (n <= 0) return; if (Own != null) { if (from == 0) { Own.Mix(l, r, n); return; } var a = new float[n]; var b = new float[n]; Own.Mix(a, b, n); for (int i = 0; i < n; i++) { l[from + i] += a[i]; r[from + i] += b[i]; } return; } if (mono.Length < n) mono = new short[n]; piano.Mix(mono, n); for (int i = 0; i < n; i++) { float v = mono[i] / 32768f; l[from + i] += v; r[from + i] += v; } }
        // patient: мелодию сохраняют, плагины ждём сколько нужно.
        public void Mix(float[] l, float[] r, int n, bool patient = false)
        {
            Array.Clear(l, 0, n); Array.Clear(r, 0, n); int wait = patient ? 5000 : Math.Max(4, n * 1000 / Rate); if (patient) Monitor.Enter(gate); else if (!Monitor.TryEnter(gate, 5)) return;
            try
            {
                int done = 0; if (score != null) { while (next < score.Count && score[next].At < at + n) { KeyNote x = score[next++]; int off = Math.Max(0, (int)(x.At - at)); if (Tool == null) { Source(l, r, done, off - done); done = off; } if (x.Kind == 0) down.Add(x.Key); else down.Remove(x.Key); Send(x.Kind, x.Key, x.Value, off); } at += n; if (next >= score.Count && at >= end) { score = null; play = null; } }
                if (Tool != null) { if (!Tool.Run(l, r, n, wait)) { Array.Clear(l, 0, n); Array.Clear(r, 0, n); } } else Source(l, r, done, n - done);
                foreach (Plug p in T.Fx.All) if (!p.Row.Off && p.Ready) p.Run(l, r, n, wait);
                foreach (Slot s in T.Own.All) { if (s.Slept) s.Fx.Zero(); s.Slept = s.Off; if (!s.Off && s.Fx.Rate != 0) s.Fx.Run(l, r, n); }
                for (int i = 0; i < n; i++) { l[i] = Safe(l[i]); r[i] = Safe(r[i]); }
            }
            finally { Monitor.Exit(gate); }
        }
        static float Safe(float v) { if (!(Math.Abs(v) < 16)) return 0; float a = Math.Abs(v); return a <= .8f ? v : Math.Sign(v) * (.8f + .2f * (float)Math.Tanh((a - .8) / .2)); } // громкое не хрипит
        // Мелодия этим звуком: стерео, 16 бит. Не из потока окна.
        public byte[] Render(List<Tone> l)
        {
            if (Tool != null && !Tool.Ready) throw new InvalidOperationException("Инструмент «" + Title + "» ещё не запустился" + (Tool.Error == null ? "" : ": " + Tool.Error)); Play(l); var m = new MemoryStream(); var a = new float[512]; var b = new float[512]; var raw = new byte[2048]; long most = (Tune.Length(l) + 6000L) * Rate / 1000; int calm = 0; bool all = false;
            // Окно в это время молчит: звук забирает только сохранение.
            Aside = true; try { for (long i = 0; i < most; i += 512) { Mix(a, b, 512, true); float peak = 0; for (int k = 0; k < 512; k++) { peak = Math.Max(peak, Math.Max(Math.Abs(a[k]), Math.Abs(b[k]))); short x = (short)(a[k] * 32767), y = (short)(b[k] * 32767); raw[k * 4] = (byte)x; raw[k * 4 + 1] = (byte)(x >> 8); raw[k * 4 + 2] = (byte)y; raw[k * 4 + 3] = (byte)(y >> 8); } m.Write(raw, 0, 2048); all = all || !Playing; calm = all && peak < .0008f ? calm + 1 : 0; if (calm > Rate / 1024) break; } } finally { Aside = false; } return m.ToArray();
        }
        public volatile bool Aside;
        float[] fl = new float[Step], fr = new float[Step];
        public void Fill(short[] to, int n) { if (Aside) { Array.Clear(to, 0, n * 2); return; } Mix(fl, fr, n); for (int i = 0; i < n; i++) { to[i * 2] = (short)(fl[i] * 32767); to[i * 2 + 1] = (short)(fr[i] * 32767); } }
    }

    // MIDI-клавиатуры, подключённые к компьютеру: слушаем все сразу.
    class MidiKeys : IDisposable
    {
        delegate void FIn(IntPtr h, int msg, IntPtr user, IntPtr a, IntPtr b);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct CAPS { public short mid, pid; public int version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; public int support; }
        [DllImport("winmm.dll")] static extern int midiInGetNumDevs(); [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int midiInGetDevCapsW(IntPtr id, out CAPS c, int size); [DllImport("winmm.dll")] static extern int midiInOpen(out IntPtr h, int id, FIn f, IntPtr user, int flags);
        [DllImport("winmm.dll")] static extern int midiInStart(IntPtr h); [DllImport("winmm.dll")] static extern int midiInStop(IntPtr h); [DllImport("winmm.dll")] static extern int midiInReset(IntPtr h); [DllImport("winmm.dll")] static extern int midiInClose(IntPtr h);
        readonly Dictionary<string, IntPtr> open = new Dictionary<string, IntPtr>(); readonly FIn heard; readonly Action<int> got; public string Busy = ""; volatile bool gone;
        public MidiKeys(Action<int> got) { this.got = got; heard = delegate(IntPtr h, int msg, IntPtr user, IntPtr a, IntPtr b) { if (msg == 0x3C3 && !gone) got((int)(a.ToInt64() & 0xFFFFFF)); }; Look(); }
        public List<string> Names { get { return open.Keys.Select(k => k.Substring(k.IndexOf('|') + 1)).ToList(); } }
        static List<string> All() { var l = new List<string>(); int n = midiInGetNumDevs(); for (int i = 0; i < n; i++) { CAPS c; if (midiInGetDevCapsW(new IntPtr(i), out c, Marshal.SizeOf(typeof(CAPS))) == 0) l.Add(i + "|" + c.name); } return l; }
        // Клавиатуру могли подключить или вынуть, пока окно открыто. true: что-то изменилось.
        public bool Look()
        {
            List<string> now = All(); if (now.Count == open.Count && now.All(open.ContainsKey)) return false; string was = string.Join("/", open.Keys) + Busy; foreach (IntPtr h in open.Values) Off(h); open.Clear(); Busy = ""; foreach (string x in now) { IntPtr h; int r = midiInOpen(out h, int.Parse(x.Substring(0, x.IndexOf('|')), CultureInfo.InvariantCulture), heard, IntPtr.Zero, 0x30000); if (r == 0) { midiInStart(h); open[x] = h; } else Busy = x.Substring(x.IndexOf('|') + 1); } return was != string.Join("/", open.Keys) + Busy;
        }
        static void Off(IntPtr h) { midiInStop(h); midiInReset(h); midiInClose(h); }
        public void Dispose() { gone = true; foreach (IntPtr h in open.Values) Off(h); open.Clear(); GC.KeepAlive(heard); }
    }
}
