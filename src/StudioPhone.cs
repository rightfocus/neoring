// Большой пульт «Студии» с телефона: живые клавиши, мелодия в сетке, микшер и обработка дорожек.
// Клавиши приходят в поток связи и сразу попадают в звук, окно студии для этого не нужно.
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    // Инструменты считаются на месте, файлов и плагинов для них не нужно.
    static class Tones
    {
        public static readonly string[][] Kinds = { new[] { "piano", "Пианино" }, new[] { "epiano", "Электропианино" }, new[] { "organ", "Орган" }, new[] { "bass", "Бас" }, new[] { "lead", "Синтезатор" }, new[] { "pluck", "Щипок" }, new[] { "bell", "Колокольчики" }, new[] { "pad", "Мягкий фон" } };
        static readonly string[] Notes = { "До", "До♯", "Ре", "Ре♯", "Ми", "Фа", "Фа♯", "Соль", "Соль♯", "Ля", "Ля♯", "Си" };
        public static int Number(string k) { return Array.FindIndex(Kinds, x => x[0] == k); }
        public static bool Has(string k) { return Number(k) >= 0; }
        public static string Note(int key) { return Notes[(key % 12 + 12) % 12] + " " + (key / 12 - 1); }
        // Мелодия: партия, где все строки сыграны одним из этих инструментов.
        public static bool Tune(Beat b) { return b != null && b.Rows.Count > 0 && b.Rows.All(r => r.Sample.StartsWith("@") && Has(r.Sample.Substring(1))); }
        // Одна нота для сетки. tone: на сколько полутонов выше или ниже до первой октавы.
        public static float[][] One(string kind, int rate, int tone = 0)
        {
            var v = new ToneVoice(); v.Start(Number(kind), 1, 60 + tone, .85, rate); var l = new List<float>(); var a = new float[512]; var b = new float[512]; int hold = (int)(.45 * rate);
            while (v.On && l.Count < rate * 4) { if (l.Count >= hold && v.Held && Number(kind) > 1 && Number(kind) != 5 && Number(kind) != 6) v.Held = false; Array.Clear(a, 0, 512); Array.Clear(b, 0, 512); v.Add(a, b, 0, 512); l.AddRange(a); }
            float top = Math.Max(.0001f, l.Max(x => Math.Abs(x))); int n = l.Count, fade = Math.Min(n, rate / 200); var d = new float[n]; for (int i = 0; i < n; i++) d[i] = l[i] * .8f / top * Math.Min(1, (n - i) / (float)fade); return new[] { d };
        }
    }

    // Одна звучащая нота. Все поля живут в потоке звука, новой памяти по ходу не нужно.
    class ToneVoice
    {
        const int Size = 8192; static readonly float[] Sin = Enumerable.Range(0, Size + 1).Select(i => (float)Math.Sin(2 * Math.PI * i / Size)).ToArray();
        static readonly double[] Rise = { .003, .003, .008, .004, .006, .002, .002, .22 }, Fall = { 0, 1.5, 0, .5, .6, .3, 1.9, 0 }, Rest = { 1, 0, 1, .55, .75, 0, 0, 1 }, Drop = { .11, .14, .05, .07, .11, .1, .5, .6 }, Loud = { .5, .5, .3, .62, .34, .6, .34, .3 };
        static readonly double[] Bars = { .5, 1, 1.5, 2, 3, 4 }, BarLoud = { .5, .8, .35, .5, .25, .2 };
        public int Id, Kind; public bool On, Held; public double Want, Born, Bent; double key, vel, env, low1, low2, step, near; long age; int rate; readonly double[] at = new double[8], loud = new double[8], fade = new double[8];
        static double Wave(double p) { p -= Math.Floor(p); double x = p * Size; int i = (int)x; return Sin[i] + (Sin[i + 1] - Sin[i]) * (x - i); }
        // Пила без лишнего звона на верхах.
        static double Saw(double p, double d) { double y = 2 * p - 1; if (p < d) { double t = p / d; y -= t + t - t * t - 1; } else if (p > 1 - d) { double t = (p - 1) / d; y -= t * t + t + t + 1; } return y; }
        double Turn(int i, double by) { double p = at[i]; at[i] += by; if (at[i] >= 1) at[i] -= Math.Floor(at[i]); return p; }
        public void Start(int kind, int id, double k, double force, int r)
        {
            Kind = Math.Max(0, kind); Id = id; key = Want = k; vel = .15 + .85 * force * force; rate = r; On = Held = true; age = 0; env = 1; low1 = low2 = 0; step = Hz(); near = 1 - Math.Exp(-1 / (.014 * r)); for (int i = 0; i < 8; i++) { at[i] = Kind == 4 || Kind == 7 ? i * .37 % 1 : 0; double sec = 2.4 * Math.Pow(2, (60 - k) / 19.0) / (1 + .6 * i); loud[i] = Math.Pow(i + 1, -1.3 + .45 * force) * (i == 6 ? .4 : 1); fade[i] = Math.Exp(-1 / (Math.Max(.08, sec) * r / 2.2)); }
        }
        double Hz() { return 440 * Math.Pow(2, (key - 69) / 12) / rate; }
        public void Add(float[] l, float[] r, int from, int n)
        {
            double up = 1 / (Rise[Kind] * rate), down = Fall[Kind] > 0 ? Math.Exp(-1 / (Fall[Kind] * rate)) : 1, off = Math.Exp(-5 / (Drop[Kind] * rate)), sum = 0, body = Rest[Kind], g = Loud[Kind] * vel;
            for (int i = from; i < from + n; i++, age++)
            {
                if (key != Want && (age & 15) == 0) { key += (Want - key) * Math.Min(1, near * 16); if (Math.Abs(Want - key) < .001) key = Want; step = Hz(); }
                double t = age / (double)rate, x = 0, y, s = step, cut; bool same = true; y = 0;
                switch (Kind)
                {
                    case 0: sum = 0; for (int h = 0; h < 8; h++) { double f = s * (h + 1) * (1 + .00018 * (h + 1) * (h + 1)); if (f > .45) break; x += Wave(Turn(h, f)) * loud[h]; loud[h] *= fade[h]; sum += loud[h]; } break;
                    case 1: { double m = Wave(Turn(1, s)) * (.3 + 1.1 * vel) * Math.Exp(-t * 3.2), c = s * 14 < .4 ? Wave(Turn(2, s * 14)) * .22 * Math.Exp(-t * 16) * vel : 0; x = Wave(Turn(0, s) + m * .16) + c; break; }
                    case 2: for (int h = 0; h < 6; h++) if (s * Bars[h] < .45) x += Wave(Turn(h, s * Bars[h])) * BarLoud[h]; break;
                    case 3: x = Saw(Turn(0, s), s) * .6 + Wave(Turn(1, s)) * .7; cut = 180 + 2600 * vel * Math.Exp(-t * 7); x = Soft(x, cut); break;
                    case 4: x = Saw(Turn(0, s * 1.003), s) + Saw(Turn(1, s * .997), s); cut = 1400 + 4600 * vel; x = Soft(x * .7, cut); break;
                    case 5: x = Saw(Turn(0, s), s) + Saw(Turn(1, s * 1.002), s) * .5; cut = 350 + 7500 * vel * Math.Exp(-t * 11); x = Soft(x, cut); break;
                    case 6: x = Wave(Turn(0, s) + Wave(Turn(1, s * 3.5)) * .32 * Math.Exp(-t * 2.6) * (.5 + vel)); break;
                    default: { double p = Saw(Turn(0, s * 1.004), s), q = Saw(Turn(1, s * .996), s), m = Saw(Turn(2, s), s); double k = 1 - Math.Exp(-2 * Math.PI * 1300 / rate); low1 += (m + p - low1) * k; low2 += (m + q - low2) * k; x = low1 * .7; y = low2 * .7; same = false; break; }
                }
                if (same) y = x; env = body + (env - body) * down; if (!Held) { rel *= off; } double e = (t < Rise[Kind] ? age * up : 1) * (Fall[Kind] > 0 ? env : 1) * rel * g; l[i] += (float)(x * e); r[i] += (float)(y * e);
            }
            if (rel < .0006 || Kind == 0 && sum < .0008 || Fall[Kind] > 0 && body == 0 && env < .0008) On = false;
        }
        double rel = 1; public void Fresh() { rel = 1; }
        double Soft(double x, double hz) { double k = 1 - Math.Exp(-2 * Math.PI * Math.Min(hz, rate * .4) / rate); low1 += (x - low1) * k; low2 += (low1 - low2) * k; return low2; }
    }

    class ToneHit { public long At; public int E, Id, Kind; public double Key, Force, Born, Sent; } // E: 1 нажали, 0 отпустили, 2 скольжение

    // Живые клавиши. Put зовёт поток связи, Add зовёт драйвер звука.
    class ToneBox
    {
        const int Most = 32; readonly ConcurrentQueue<ToneHit> fresh = new ConcurrentQueue<ToneHit>(); readonly ToneVoice[] all = Enumerable.Range(0, Most).Select(i => new ToneVoice()).ToArray(); readonly int[] gone = new int[256]; int put; readonly int rate; readonly bool alone;
        class Hand { public int[] Ids; public double At; } volatile Hand hand; // какие клавиши телефон держит на самом деле
        public ToneBox(int rate, bool alone = false) { this.rate = rate; this.alone = alone; }
        public void Put(ToneHit h) { if (h.E != 1 || fresh.Count < 512) fresh.Enqueue(h); }
        public void Holds(int[] ids, double at) { hand = new Hand { Ids = ids, At = at }; }
        public bool Any { get { return fresh.Count > 0 || all.Any(v => v.On); } }
        void Take(ToneHit h)
        {
            if (h.E == 1)
            {
                for (int i = 0; i < gone.Length; i++) if (gone[i] == h.Id) return; // «отпустили» обогнало «нажали»
                int k = -1; for (int i = 0; i < Most; i++) { ToneVoice v = all[i]; if (!v.On) { k = i; break; } if (k < 0 || !v.Held && all[k].Held || v.Held == all[k].Held && v.Born < all[k].Born) k = i; }
                all[k].Fresh(); all[k].Start(h.Kind, h.Id, h.Key, h.Force, rate); all[k].Born = h.Born; all[k].Bent = h.Sent; return;
            }
            bool had = false; for (int i = 0; i < Most; i++) { ToneVoice v = all[i]; if (!v.On || v.Id != h.Id) continue; had = true; if (h.E == 0) v.Held = false; else if (h.Sent >= v.Bent) { v.Want = h.Key; v.Bent = h.Sent; } } if (h.E == 0 && !had) { gone[put] = h.Id; put = (put + 1) % gone.Length; }
        }
        public void Add(float[] l, float[] r, int n)
        {
            ToneHit h; while (fresh.TryDequeue(out h)) Take(h); if (!alone) { Hand q = hand; bool here = q == null ? PadKit.Phoned : PadKit.Clock - q.At < 2500; for (int i = 0; i < Most; i++) { ToneVoice v = all[i]; if (v.On && v.Held && (!here || q != null && v.Born < q.At - 400 && Array.IndexOf(q.Ids, v.Id) < 0)) v.Held = false; } } // связь пропала: нота не должна гудеть вечно
            for (int i = 0; i < Most; i++) if (all[i].On) all[i].Add(l, r, 0, n);
        }
        // Всё сыгранное одним звуком: тем же, что человек слышал.
        public static float[][] Render(List<ToneHit> l, long from, int rate)
        {
            var b = new ToneBox(rate, true); var x = new List<float>(); var y = new List<float>(); var p = new float[1024]; var q = new float[1024]; int k = 0; long at = from, end = l[l.Count - 1].At + rate * 5;
            while (at < end && (k < l.Count || b.Any)) { while (k < l.Count && l[k].At <= at) b.Take(l[k++]); if (k >= l.Count) foreach (ToneVoice v in b.all) if (v.On && at > l[l.Count - 1].At + rate / 20) v.Held = false; int n = (int)Math.Min(1024, (k < l.Count ? l[k].At : end) - at); Array.Clear(p, 0, n); Array.Clear(q, 0, n); b.Add(p, q, n); for (int i = 0; i < n; i++) { x.Add(p[i]); y.Add(q[i]); } at += n; }
            return new[] { x.ToArray(), y.ToArray() };
        }
        // Файл MIDI рядом с записью: 120 ударов в минуту, как у падов.
        public static void Midi(string file, List<ToneHit> l, int rate)
        {
            var e = new List<KeyValuePair<long, byte[]>>(); var on = new Dictionary<int, int>(); foreach (ToneHit h in l) { long t = Math.Max(0, h.At * 960 / rate); int key = Math.Max(0, Math.Min(127, (int)Math.Round(h.Key))), had; if (h.E == 1) { on[h.Id] = key; e.Add(new KeyValuePair<long, byte[]>(t, new byte[] { 0x90, (byte)key, (byte)Math.Max(1, Math.Min(127, (int)Math.Round(h.Force * 127))) })); } else if (on.TryGetValue(h.Id, out had) && (h.E == 0 || had != key)) { e.Add(new KeyValuePair<long, byte[]>(t, new byte[] { 0x80, (byte)had, 0 })); on.Remove(h.Id); if (h.E == 2) { on[h.Id] = key; e.Add(new KeyValuePair<long, byte[]>(t, new byte[] { 0x90, (byte)key, 90 })); } } }
            long last = e.Count == 0 ? 0 : e.Max(x => x.Key); foreach (int key in on.Values) e.Add(new KeyValuePair<long, byte[]>(last + 240, new byte[] { 0x80, (byte)key, 0 })); var b = new List<byte> { 0, 0xFF, 0x51, 3, 0x07, 0xA1, 0x20 }; long was = 0;
            foreach (var x in e.OrderBy(x => x.Key).ThenBy(x => x.Value[0])) { long d = x.Key - was; was = x.Key; var v = new Stack<byte>(); v.Push((byte)(d & 127)); while ((d >>= 7) > 0) v.Push((byte)(d & 127 | 128)); b.AddRange(v); b.AddRange(x.Value); }
            b.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 }); int n = b.Count; File.WriteAllBytes(file, new byte[] { 0x4D, 0x54, 0x68, 0x64, 0, 0, 0, 6, 0, 0, 0, 1, 0x01, 0xE0, 0x4D, 0x54, 0x72, 0x6B, (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n }.Concat(b).ToArray());
        }
    }

    // Лежит отдельно от окна: поток связи не должен первым создать его кисти.
    static class StudioOrders { public static readonly HashSet<string> All = new HashSet<string> { "turn", "grid", "line", "net", "tune", "part", "wipe" }; }

    partial class StudioWindow
    {
        static string S(D q, string k) { object v; return q.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
        static double N(object v, double spare = 0) { double x; return v != null && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x) && !double.IsNaN(x) && !double.IsInfinity(x) ? x : spare; }
        static double N(D q, string k, double spare = 0) { object v; return q.TryGetValue(k, out v) ? N(v, spare) : spare; }
        static List<object> L(D q, string k) { object v; var l = q.TryGetValue(k, out v) ? v as IEnumerable : null; return l == null || v is string ? new List<object>() : l.Cast<object>().ToList(); }

        // ---- клавиши: зовёт поток связи ----
        // l: [[что, номер касания, нота, сила, когда], ...]. held: какие касания сейчас держат.
        public void Keyed(D q, double now)
        {
            Mixer m = mix; StudioCard.Info c = card; if (!on || c == null) return; int kind = Math.Max(0, Tones.Number(S(q, "tone"))), k = 0; bool write = S(q, "rec") == "1";
            foreach (object o in L(q, "l"))
            {
                var a = o as IEnumerable; if (a == null || ++k > 128) continue; double[] x = a.Cast<object>().Select(v => N(v)).ToArray(); if (x.Length != 5) continue; double ago = Math.Max(0, Math.Min(1500, now - x[4]));
                var h = new ToneHit { E = (int)x[0], Id = (int)x[1], Kind = kind, Key = Math.Max(12, Math.Min(120, x[2])), Force = Math.Max(.05, Math.Min(1, x[3])), Born = now, Sent = x[4] }; m.Tones.Put(h); if (!write) continue; long late = (long)(ago * loaded / 1000) + c.OutLag;
                LoopSound loop = m.Loop; if (circle && loop != null) { if (h.E == 1) { double at = m.Around - late / (double)loop.D[0].Length; int key = (int)Math.Round(h.Key); char v = PadKit.Digit((float)h.Force); Dispatcher.BeginInvoke(new Action(delegate { if (grid) Step1(key, v, at - Math.Floor(at)); })); } continue; }
                Session s = m.Rec; if (s == null || !s.Keys || s.At < 0) continue; h.At = Math.Max(s.At, m.Pos - late); lock (s.Notes) if (s.Notes.Count < 60000) s.Notes.Add(h);
            }
        }
        public void Held1(D q, double now) { if (q.ContainsKey("held")) mix.Tones.Holds(L(q, "held").Select(v => (int)N(v)).ToArray(), now); }
        // Нота, сыгранная под круг, встаёт в сетку мелодии. Такой строки ещё нет: добавляем.
        void Step1(int key, char v, double at)
        {
            Beat b = drums.Now; if (!Tones.Tune(b)) return; int row = b.Rows.FindIndex(r => r.Tone == key - 60); if (row < 0)
            {
                if (b.Rows.Count >= NeoRing.Beat.MostRows) { int empty = Enumerable.Range(0, b.Rows.Count).FirstOrDefault(i => b.Parts.All(p => p.Rows[i].All(c => c == '0'))); if (b.Parts.Any(p => p.Rows[empty].Any(c => c != '0')) ) { Say("В мелодии уже 16 разных нот, «" + Tones.Note(key) + "» не поместилась"); return; } b.Rows.RemoveAt(empty); foreach (BeatPart p in b.Parts) p.Rows.RemoveAt(empty); }
                if (Math.Abs(key - 60) > 24) { Say("Эта нота слишком далеко для сетки"); return; } row = b.Rows.FindIndex(r => r.Tone < key - 60); if (row < 0) row = b.Rows.Count; b.Rows.Insert(row, new BeatRow { Name = Tones.Note(key), Sample = b.Rows[0].Sample, Tone = key - 60, Volume = b.Rows[0].Volume }); foreach (BeatPart p in b.Parts) p.Rows.Insert(row, new string('0', b.Steps)); drums.Put(b, true);
            }
            drums.Live(row, v, at);
        }
        // Записанное с клавиш: по дорожке на инструмент. Поверх старой записи ложится вместе с ней, а не вместо.
        int Notes1(Session s)
        {
            int made = 0; List<ToneHit> all; lock (s.Notes) all = s.Notes.OrderBy(h => h.At).ToList();
            foreach (var g in all.GroupBy(h => h.Kind))
            {
                var l = g.ToList(); if (!l.Any(h => h.E == 1)) continue; string name = Tones.Kinds[g.Key][1]; Track t = tracks.FirstOrDefault(x => x.Backing && x.Beat == null && !x.Drums && x.Name == name); if (t == null) { t = new Track { Backing = true, Name = name }; tracks.Add(t); }
                long from = l[0].At - Mixer.Fade; float[][] d = ToneBox.Render(l, l[0].At, loaded).Select(x => { var y = new float[x.Length + Mixer.Fade]; Array.Copy(x, 0, y, Mixer.Fade, x.Length); return y; }).ToArray(); long to = from + d[0].Length;
                foreach (Piece p in Lane.Of(t).P) for (int ch = 0; ch < 2; ch++) { float[] a = p.C.Data[Math.Min(ch, p.C.Data.Length - 1)]; for (long i = Math.Max(from, p.From), e = Math.Min(to, p.To); i < e; i++) d[ch][i - from] += a[(int)(i - p.C.Start)]; }
                var c = new Clip { Start = from, Data = d, Peaks = NeoRing.Clip.Measure(d) }; string f = SongStore.Free(dir, SongStore.Clean(name, "Клавиши") + DateTime.Now.ToString(" HH-mm-ss") + ".wav"); int n = d[0].Length; var o = new float[n * 2]; for (int i = 0; i < n; i++) { o[i * 2] = d[0][i]; o[i * 2 + 1] = d[1][i]; } using (var w = new WavWriter(f, loaded, 2, 32)) w.Add(o, n * 2);
                c.File = Path.GetFileName(f); ToneBox.Midi(Path.ChangeExtension(f, ".mid"), l, loaded); t.Clips.Add(c); takes.Add(c); made++;
            }
            return made;
        }

        // ---- микшер, обработка и сетка: зовёт поток окна ----
        DispatcherTimer late1; float outSeen;
        void Rows2() { if (late1 == null) { late1 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }; late1.Tick += delegate { if (rec != null || System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed) return; late1.Stop(); if (!gone) Rows(); }; } late1.Stop(); late1.Start(); } // окно догоняет телефон, когда ползунок отпустили
        public void Order(string act, D q)
        {
            if (loading) throw new InvalidOperationException("Студия ещё открывает песню. Подождите немного.");
            if (act == "turn") { foreach (object o in L(q, "l")) { var a = o as IEnumerable; var x = a == null ? new List<object>() : a.Cast<object>().ToList(); if (x.Count == 3) Turn1(Convert.ToString(x[0]), Convert.ToString(x[1]), N(x[2])); } return; }
            if (rec != null) throw new InvalidOperationException("Идёт запись. Сначала остановите её.");
            if (act == "grid") { string id = S(q, "id"); if (id.Length == 0) { Back(); return; } Track t = tracks.FirstOrDefault(x => x.Id == id && x.Beat != null); if (t == null) throw new InvalidOperationException("Этой дорожки в песне уже нет."); if (!grid || drums.Track != t) { mix.Loop = null; Grid1(t); } return; }
            if (act == "tune") { Tune1(q); return; }
            if (!grid || drums.Track == null || S(q, "id") != drums.Track.Id) throw new InvalidOperationException("На компьютере открыто другое. Выберите мелодию заново."); Beat b = drums.Now;
            if (act == "line") { drums.Line((int)N(q, "part"), (int)N(q, "row", -1), S(q, "line")); return; }
            if (act == "part") { int p = (int)N(q, "part", -1); if (p >= 0) { drums.Go(p); return; } if (b.Parts.Count >= NeoRing.Beat.MostParts) throw new InvalidOperationException("Рисунков может быть до " + NeoRing.Beat.MostParts + "."); b.Parts.Add(new BeatPart { Rows = b.Parts[drums.Part1].Rows.ToList() }); b.Order.Add(b.Parts.Count - 1); drums.Put(b, false, b.Parts.Count - 1); return; }
            if (act == "wipe") { BeatPart w = b.Parts[drums.Part1]; w.Rows = w.Rows.Select(r => new string('0', r.Length)).ToList(); drums.Put(b); return; }
            // net {bpm, swing, bars, inst, keys}: чего нет в просьбе, то не меняется.
            if (q.ContainsKey("bpm")) b.Bpm = N(q, "bpm", b.Bpm); if (q.ContainsKey("swing")) b.Swing = N(q, "swing", b.Swing); if (q.ContainsKey("bars")) { int was = b.Bars; b.Bars = (int)N(q, "bars", 1) == 2 ? 2 : 1; if (was == 1 && b.Bars == 2) foreach (BeatPart p in b.Parts) p.Rows = p.Rows.Select(r => r + r).ToList(); }
            if (Tones.Tune(b)) { string inst = S(q, "inst"); if (Tones.Has(inst)) foreach (BeatRow r in b.Rows) r.Sample = "@" + inst; var keys = Notes2(q); if (keys.Count > 0) Lay(b, keys); } drums.Put(b, true);
        }
        static List<int> Notes2(D q) { return L(q, "keys").Select(v => (int)N(v)).Where(k => k >= 36 && k <= 84).Distinct().OrderByDescending(k => k).Take(NeoRing.Beat.MostRows).ToList(); }
        // Новый лад: строки остаются на местах, меняются только ноты, поэтому мелодия сохраняет рисунок.
        static void Lay(Beat b, List<int> keys)
        {
            string was = b.Rows.Count > 0 ? b.Rows[0].Sample : "@piano"; double loud = b.Rows.Count > 0 ? b.Rows[0].Volume : 1; int cut = b.Rows.Count - keys.Count; if (cut > 0) { var used = Enumerable.Range(0, b.Rows.Count).Where(i => b.Parts.Any(p => p.Rows[i].Any(c => c != '0'))).ToList(); for (int i = b.Rows.Count - 1; i >= 0 && cut > 0; i--) if (!used.Contains(i)) { b.Rows.RemoveAt(i); foreach (BeatPart p in b.Parts) p.Rows.RemoveAt(i); cut--; } if (cut > 0) throw new InvalidOperationException("В этом ладу меньше нот, чем занято в мелодии."); }
            while (b.Rows.Count < keys.Count) { b.Rows.Add(new BeatRow { Sample = was, Volume = loud }); foreach (BeatPart p in b.Parts) p.Rows.Add(new string('0', b.Steps)); } for (int i = 0; i < keys.Count; i++) { b.Rows[i].Tone = keys[i] - 60; b.Rows[i].Name = Tones.Note(keys[i]); }
        }
        void Tune1(D q)
        {
            var keys = Notes2(q); if (keys.Count == 0) throw new InvalidOperationException("Для мелодии нужны ноты."); string inst = S(q, "inst"); if (!Tones.Has(inst)) inst = "piano"; Track near = tracks.LastOrDefault(x => x.Beat != null);
            var b = NeoRing.Beat.Start(); b.Bpm = q.ContainsKey("bpm") ? N(q, "bpm", 90) : near != null ? near.Beat.Bpm : 90; b.Bars = (int)N(q, "bars", 1) == 2 ? 2 : 1; b.Rows.Add(new BeatRow { Sample = "@" + inst, Volume = .8 }); b.Fix(); Lay(b, keys); b.Fix();
            string n = "Мелодия"; for (int i = 2; tracks.Any(x => x.Name == n); i++) n = "Мелодия " + i; var t = new Track { Name = n, Backing = true, Beat = b }; tracks.Add(t); mix.Set(tracks); Rows(); Touch(); Grid1(t);
        }
        void Turn1(string id, string k, double v)
        {
            if (id.Length == 0) { if (k == "vol") { set.Master = Math.Max(0, Math.Min(1.5, v)); Levels(); Later(); } return; } Track t = tracks.FirstOrDefault(x => x.Id == id); if (t == null) return;
            switch (k) { case "vol": t.Volume = v; break; case "pan": t.Pan = v; break; case "mute": t.Mute = v > 0; break; case "solo": t.Solo = v > 0; break; default: Dress2(t, k, v); break; } Touch(); Rows2();
        }
        void Dress2(Track t, string k, double v)
        {
            Dress d = t.Dress ?? new Dress(); bool had = d.Any(); switch (k) { case "on": d.On = v > 0; break; case "clean": d.Clean = v; break; case "low": d.Low = v; break; case "bass": d.Bass = v; break; case "mid": d.Mid = v; break; case "air": d.Air = v; break; case "ess": d.Ess = v; break; case "press": d.Press = v; break; case "warm": d.Warm = v; break; case "echo": d.Echo = v; break; case "time": d.Time = v; break; case "hall": d.Hall = v; break; case "reset": d.Take(new Dress()); break; default: return; }
            d.Fit(); if (dress != null && dress.T == t) dress.Close(); /* его ползунки уже не те */ if (t.Dress == null) t.Dress = d; if (d.Any() != had || t.Live == null || k == "echo" || k == "hall" || k == "time") mix.Set(tracks);
        }
        // Что показать на открытом разделе пульта.
        public void More(D r, D q)
        {
            string view = S(q, "view"); r["more"] = 1; r["tones"] = Tones.Kinds.Select(k => new D { { "key", k[0] }, { "name", k[1] } }).ToList(); r["keyed"] = rec != null && rec.Keys; r["tune"] = grid && drums.Track != null && Tones.Tune(drums.Track.Beat);
            r["beats"] = tracks.Where(t => t.Beat != null).Select(t => new D { { "id", t.Id }, { "name", t.Name }, { "tune", Tones.Tune(t.Beat) } }).ToList();
            if (view == "desk")
            {
                r["master"] = set.Master; r["out"] = Math.Round(outSeen, 3); outSeen = 0;
                r["tracks"] = tracks.Where(t => !t.Draft).Select(t => { Dress d = t.Dress ?? new Dress(); float p = t.Seen; t.Seen = 0; return new D { { "id", t.Id }, { "name", t.Name }, { "kind", t.Beat != null ? Tones.Tune(t.Beat) ? "tune" : "beat" : t.Drums ? "drums" : t.Guitar ? "guitar" : t.Backing ? "music" : "voice" }, { "vol", t.Volume }, { "pan", t.Pan }, { "mute", t.Mute }, { "solo", t.Solo }, { "peak", Math.Round(p, 3) }, { "plug", t.Fx.Any }, { "dress", new D { { "on", d.On }, { "clean", d.Clean }, { "low", d.Low }, { "bass", d.Bass }, { "mid", d.Mid }, { "air", d.Air }, { "ess", d.Ess }, { "press", d.Press }, { "warm", d.Warm }, { "echo", d.Echo }, { "time", d.Time }, { "hall", d.Hall } } } }; }).ToList();
            }
            if (view == "grid" && grid && drums.Track != null)
            {
                Beat b = drums.Now; int p = drums.Part1; bool tune = Tones.Tune(b); r["net"] = new D { { "id", drums.Track.Id }, { "name", drums.Track.Name }, { "tune", tune }, { "inst", tune ? b.Rows[0].Sample.Substring(1) : "" }, { "bpm", b.Bpm }, { "swing", b.Swing }, { "bars", b.Bars }, { "part", p }, { "parts", b.Parts.Count }, { "loop", mix.Loop != null }, { "at", mix.Around }, { "rows", b.Rows.Select((w, i) => new D { { "name", w.Name }, { "key", tune ? w.Tone + 60 : -1 }, { "line", b.Parts[p].Rows[i] } }).ToList() } };
            }
        }
    }
}
