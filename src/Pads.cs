// Драм-пады с телефона: звуки ударных, живые удары в наушниках «Студии» и дорожка «Драм-пады» с файлом MIDI рядом.
// Удар приходит с моментом касания по часам компьютера, поэтому задержка сети не сбивает ритм записи.
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    class Pad { public string Name, Kind; public int Note; public float L, R; public string Sample; public int Tone; public volatile float[][] D; public bool Hat { get { return Kind == "hat" || Kind == "open"; } } } // D: звук, пока не загрузился, пусто
    class Hit { public long At; public Pad Pad; public float Force; } // At: место в песне

    static class PadKit
    {
        public const string Track1 = "Драм-пады";
        public static volatile StudioWindow Now; // лежит здесь, а не в самом окне: иначе поток связи первым создал бы кисти окна, и окно осталось бы пустым
        // Номера как в General MIDI: такой файл сразу понимает FL Studio.
        static readonly Dictionary<string, int> notes = new Dictionary<string, int> { { "808", 35 }, { "kick", 36 }, { "rim", 37 }, { "snare", 38 }, { "clap", 39 }, { "hat", 42 }, { "tom", 45 }, { "open", 46 }, { "crash", 49 }, { "fx", 55 }, { "perc", 63 }, { "shaker", 70 } };
        // Пады это звуки партии. Пока партии в песне нет, на них встроенные звуки.
        public static List<Pad> Of(Beat b)
        {
            var l = new List<Pad>(); var used = new HashSet<int>(); var rows = b != null && b.Rows.Count > 0 ? b.Rows : Drum.Built.Select(k => new BeatRow { Name = Drum.Name(k), Sample = "@" + k }).ToList();
            foreach (BeatRow r in rows)
            {
                string k = r.Sample.StartsWith("@") ? r.Sample.Substring(1) : Drum.Kind(Path.GetFileNameWithoutExtension(r.Sample), ""); double g = r.Volume * r.Volume; int note; if (!notes.TryGetValue(k, out note)) note = 60; while (!used.Add(note)) note = note < 60 ? 60 : note + 1;
                l.Add(new Pad { Name = r.Name.Length > 0 ? r.Name : Drum.Name(k), Kind = k, Note = note, L = (float)(g * Math.Min(1, 1 - r.Pan)), R = (float)(g * Math.Min(1, 1 + r.Pan)), Sample = r.Sample, Tone = r.Tone });
            }
            return l;
        }
        public static float Loud(float force) { return .18f + .82f * force * force; }
        public static char Digit(float force) { return (char)('0' + Math.Max(1, Math.Min(9, (int)Math.Round(9 * Math.Pow(Loud(force), 1 / 1.4))))); } // та же громкость цифрой шага

        // Всё, что наиграли за один раз, одним звуком. under: что уже было на дорожке в этом месте, новые удары ложатся поверх, а не вместо.
        public static Clip Mix(List<Hit> hits, Track under, int rate)
        {
            var l = hits.Where(h => h.Pad.D != null).OrderBy(h => h.At).ToList(); if (l.Count == 0) return null; long from = l[0].At - Mixer.Fade, to = l.Max(h => h.At + h.Pad.D[0].Length); var x = new[] { new float[to - from], new float[to - from] }; int fade = rate / 300;
            foreach (Piece p in Lane.Of(under).P) for (int ch = 0; ch < 2; ch++) { float[] a = p.C.Data[Math.Min(ch, p.C.Data.Length - 1)]; for (long s = Math.Max(from, p.From), e = Math.Min(to, p.To); s < e; s++) x[ch][s - from] += a[(int)(s - p.C.Start)]; }
            for (int i = 0; i < l.Count; i++)
            {
                Hit h = l[i]; int o = (int)(h.At - from), full = h.Pad.D[0].Length, n = full; Hit cut = l.Skip(i + 1).FirstOrDefault(q => q.At > h.At && (q.Pad == h.Pad || q.Pad.Hat && h.Pad.Hat)); if (cut != null) n = (int)Math.Min(n, cut.At - h.At + fade); // как в сетке: новый удар того же звука обрывает прошлый
                for (int ch = 0; ch < 2; ch++) { float[] d = h.Pad.D[Math.Min(ch, h.Pad.D.Length - 1)]; float g = Loud(h.Force) * (ch == 0 ? h.Pad.L : h.Pad.R); for (int k = 0; k < n; k++) x[ch][o + k] += d[k] * g * (n < full && n - k < fade ? (n - k) / (float)fade : 1); }
            }
            return new Clip { Start = from, Data = x, Peaks = Clip.Measure(x) };
        }
        // Обычный файл MIDI от начала песни: 120 ударов в минуту, 960 делений в секунде.
        public static void Midi(string file, List<Hit> l, int rate)
        {
            var e = new List<KeyValuePair<long, byte[]>>(); foreach (Hit h in l) { long t = Math.Max(0, h.At * 960 / rate); e.Add(new KeyValuePair<long, byte[]>(t, new byte[] { 0x99, (byte)h.Pad.Note, (byte)Math.Max(1, Math.Min(127, (int)Math.Round(h.Force * 127))) })); e.Add(new KeyValuePair<long, byte[]>(t + 96, new byte[] { 0x89, (byte)h.Pad.Note, 0 })); }
            var b = new List<byte> { 0, 0xFF, 0x51, 3, 0x07, 0xA1, 0x20 }; long was = 0;
            foreach (var x in e.OrderBy(x => x.Key).ThenBy(x => x.Value[0])) { long d = x.Key - was; was = x.Key; var v = new Stack<byte>(); v.Push((byte)(d & 127)); while ((d >>= 7) > 0) v.Push((byte)(d & 127 | 128)); b.AddRange(v); b.AddRange(x.Value); }
            b.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 }); int n = b.Count; var head = new byte[] { 0x4D, 0x54, 0x68, 0x64, 0, 0, 0, 6, 0, 0, 0, 1, 0x01, 0xE0, 0x4D, 0x54, 0x72, 0x6B, (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n }; File.WriteAllBytes(file, head.Concat(b).ToArray());
        }

        // ---- телефон ----
        static readonly Stopwatch life = Stopwatch.StartNew(); public static double Clock { get { return life.Elapsed.TotalMilliseconds; } }
        static double seen = -1e9; public static bool Phoned { get { return Clock - seen < 4000; } } // на телефоне открыты пады
        static string S(D q, string k) { object v; return q.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
        static T Ui<T>(Func<T> f) { return System.Windows.Application.Current.Dispatcher.Invoke(f, System.Windows.Threading.DispatcherPriority.Normal, System.Threading.CancellationToken.None, TimeSpan.FromSeconds(10)); }
        public static D Phone(string act, D q)
        {
            seen = Clock; StudioWindow w = Now;
            if (act == "hits")
            {
                if (w == null) throw new InvalidOperationException("Студия на компьютере закрыта."); object v; var l = q.TryGetValue("l", out v) ? v as IEnumerable : null; double now = Clock; int k = 0; bool write = S(q, "rec") == "1";
                if (l != null) foreach (object o in l) { var a = ((IEnumerable)o).Cast<object>().Select(x => Convert.ToDouble(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); if (a.Length == 3 && ++k <= 64) w.Hit((int)a[0], (float)Math.Max(.05, Math.Min(1, a[1])), Math.Max(0, Math.Min(1500, now - a[2])), write); }
                return new D { { "clock", Clock } };
            }
            if (act == "keys") { if (w == null) throw new InvalidOperationException("Студия на компьютере закрыта."); w.Keyed(q, Clock); return new D { { "clock", Clock } }; }
            if (w != null) w.Held1(q, Clock);
            if (act == "open") { Ui(() => { App.ShowStudio(); return 0; }); w = Now; }
            else if (act == "start" && w != null)
            {
                bool mic = S(q, "mic") == "1", pads = S(q, "pads") == "1"; string bad = Ui(() => w.Ready()); for (int i = 0; bad == "" && i < 50; i++) { System.Threading.Thread.Sleep(100); bad = Ui(() => w.Ready()); } // карта ещё включается
                if (bad != null) throw new InvalidOperationException(bad.Length == 0 ? "Звук на компьютере ещё включается. Нажмите ещё раз." : bad); bad = Ui(() => w.Start1(mic, pads, S(q, "keys") == "1")); if (bad != null) throw new InvalidOperationException(bad);
            }
            else if (act == "stop" && w != null) Ui(() => { w.Stop1(); return 0; });
            else if (act == "home" && w != null) Ui(() => { w.Seek(0); return 0; });
            else if (act == "undo" && w != null) Ui(() => { w.Undo1(); return 0; });
            else if (w != null && StudioOrders.All.Contains(act)) Ui(() => { w.Order(act, q); return 0; });
            else if (act != "state" && w != null) throw new InvalidOperationException("Эта версия NeoRing так не умеет.");
            D r = w == null ? new D { { "open", false } } : Ui(() => { D x = w.Tell(); w.More(x, q); return x; }); r["clock"] = Clock; return r;
        }
    }

    // Живые удары. Put зовёт поток связи, Add зовёт драйвер звука: без ожиданий и без новой памяти на каждый кусок.
    class DrumBox
    {
        class Voice { public Pad P; public int At, Stop; public float L, R; }
        readonly ConcurrentQueue<Voice> fresh = new ConcurrentQueue<Voice>(); readonly Voice[] now = new Voice[32];
        public void Put(Pad p, float force) { float g = PadKit.Loud(force); if (p.D != null && fresh.Count < 64) fresh.Enqueue(new Voice { P = p, L = p.L * g, R = p.R * g, Stop = -1 }); }
        public void Add(float[] l, float[] r, int n)
        {
            Voice v; while (fresh.TryDequeue(out v))
            {
                for (int i = 0; i < now.Length; i++) { Voice o = now[i]; if (o != null && o.Stop < 0 && (o.P == v.P || o.P.Hat && v.P.Hat)) o.Stop = 160; }
                int k = 0; for (int i = 0; i < now.Length; i++) { if (now[i] == null) { k = i; break; } if (now[i].At > now[k].At) k = i; } now[k] = v; // мест нет: уступает самый старый звук
            }
            for (int i = 0; i < now.Length; i++)
            {
                v = now[i]; if (v == null) continue; float[][] d = v.P.D; float[] x = d[0], y = d.Length > 1 ? d[1] : x; int m = Math.Min(n, x.Length - v.At);
                for (int k = 0; k < m; k++, v.At++) { float e = 1; if (v.Stop >= 0) { if (v.Stop == 0) { v.At = x.Length; break; } e = v.Stop-- / 160f; } l[k] += x[v.At] * v.L * e; r[k] += y[v.At] * v.R * e; }
                if (v.At >= x.Length) now[i] = null;
            }
        }
    }
}
