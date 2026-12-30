// Студия: инструментал и несколько дорожек вокала, запись через ASIO, живой звук с микрофона. Сам звук живёт в Sound.cs.
// Песня это обычная папка в «Музыке»: song.json, записи в wav и музыка, которую добавили. Записи можно открыть в FL Studio.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    class StudioSet
    {
        public string Driver = "", Song = "", Samples = ""; // Samples: папка с сэмплами для ударных
        public int Rate = 48000, Buffer = 256, In = 0, Out = 0, Quality = 60, Shift = 0; // In: номер входа, -1: первый и второй вместе. Shift: на сколько миллисекунд раньше ставить запись
        public int GuitarIn = -1; public bool Guitar, Bare, Whole = true; /* Whole: в маленьком окне всё уменьшается целиком, а не прячется */ public double Lane = 46; /* высота дорожки */ public double Page = 1; /* масштаб содержимого, окно прежнее */ public double Zoom = 1, Wide, High; /* масштаб окна и его размер при масштабе 100% */ public double Strings = 1, Mic = 1, Ear = 1, Master = 1, Flow = 1, Quiet = .5; public bool Monitor = true, Hush;
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Studio.json");
        public static StudioSet Load()
        {
            StudioSet s = null; try { if (File.Exists(FilePath)) s = new JavaScriptSerializer().Deserialize<StudioSet>(File.ReadAllText(FilePath, Encoding.UTF8)); } catch (Exception) { } // испорченные настройки заменят обычные
            s = s ?? new StudioSet(); if (!(s.Zoom >= .5 && s.Zoom <= 1.5)) s.Zoom = 1; if (!(s.Page >= .5 && s.Page <= 2.5)) s.Page = 1; if (!(s.Wide >= 400 && s.Wide < 9000 && s.High >= 200 && s.High < 9000)) s.Wide = s.High = 0; s.Samples = s.Samples ?? ""; Func<double, double, double> fit = (v, max) => double.IsNaN(v) ? 1 : Math.Max(0, Math.Min(max, v)); s.Mic = fit(s.Mic, 2); s.Strings = fit(s.Strings, 2); s.Ear = fit(s.Ear, 1.5); s.Master = fit(s.Master, 1.5); s.Flow = fit(s.Flow, 1.5); s.Quiet = double.IsNaN(s.Quiet) ? .5 : Math.Max(0, Math.Min(1, s.Quiet)); s.Quality = Math.Max(16, Math.Min(128, s.Quality)); s.Shift = Math.Max(-150, Math.Min(150, s.Shift)); if (!Rates.Contains(s.Rate)) s.Rate = 48000; return s;
        }
        public static readonly int[] Rates = { 44100, 48000, 88200, 96000 }, Buffers = { 64, 128, 256, 512, 1024, 2048 };
        public void Save() { SongStore.Write(FilePath, new JavaScriptSerializer().Serialize(this)); }
    }

    static class SongStore
    {
        public class ClipRow { public string File; public double At; } // At: секунды
        public class TrackRow { public string Id, Name; public bool Backing, Guitar, Drums, Draft, Mute, Solo; public double Volume = 1, Pan; public List<ClipRow> Clips = new List<ClipRow>(); public Beat Beat; public PlugRow Plugin; public List<PlugRow> Plugins; public List<RackRow> Own; public Dress Dress; } // Plugin читают прежние версии: это первый плагин из списка
        public class Song { public string Name = ""; public List<TrackRow> Tracks = new List<TrackRow>(); }
        public static string Base = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "NeoRing Студия"); const string Main = "song.json", Bin = "Удалённые";
        public static void Write(string f, string s) { string t = f + ".tmp"; File.WriteAllText(t, s, new UTF8Encoding(false)); if (File.Exists(f)) File.Replace(t, f, null); else File.Move(t, f); }
        public static string Clean(string s, string spare) { s = Regex.Replace(Regex.Replace(s ?? "", "[<>:\"/\\\\|?*\\p{C}]", " "), @"\s+", " ").Trim().TrimEnd('.'); if (s.Length > 60) s = s.Substring(0, 60).Trim(); return s.Length > 0 ? s : spare; }
        public static string Free(string dir, string name) { string b = Path.GetFileNameWithoutExtension(name), e = Path.GetExtension(name), p = Path.Combine(dir, name); for (int i = 2; File.Exists(p) || Directory.Exists(p); i++) p = Path.Combine(dir, b + " (" + i + ")" + e); return p; }
        public static string Make(string name) { Directory.CreateDirectory(Base); string d = Free(Base, Clean(name, "Песня") + ".x"); d = d.Substring(0, d.Length - 2); for (int i = 2; Directory.Exists(d); i++) d = Path.Combine(Base, Clean(name, "Песня") + " (" + i + ")"); Directory.CreateDirectory(d); return d; }
        public static List<KeyValuePair<string, string>> List() // папка и название, новые сверху
        {
            var l = new List<KeyValuePair<string, string>>(); if (!Directory.Exists(Base)) return l;
            foreach (var d in new DirectoryInfo(Base).GetDirectories().Where(d => File.Exists(Path.Combine(d.FullName, Main))).OrderByDescending(d => File.GetLastWriteTimeUtc(Path.Combine(d.FullName, Main)))) { string n = d.Name; try { n = Read(d.FullName).Name; } catch (Exception) { } l.Add(new KeyValuePair<string, string>(d.FullName, string.IsNullOrWhiteSpace(n) ? d.Name : n)); }
            return l;
        }
        public static bool Has(string dir) { return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, Main)); }
        public static Song Read(string dir) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Song>(File.ReadAllText(Path.Combine(dir, Main), Encoding.UTF8)) ?? new Song(); }
        public static void Save(string dir, string name, IEnumerable<Track> all, int rate)
        {
            var s = new Song { Name = name, Tracks = all.Select(t => new TrackRow { Id = t.Id, Name = t.Name, Backing = t.Backing, Guitar = t.Guitar, Drums = t.Drums, Draft = t.Draft, Mute = t.Mute, Solo = t.Solo, Volume = t.Volume, Pan = t.Pan, Beat = t.Beat, Plugin = t.Fx.All.Select(p => p.Row).FirstOrDefault(), Plugins = t.Fx.Any ? t.Fx.All.Select(p => p.Row).ToList() : null, Own = t.Own.Any ? t.Own.Rows : null, Dress = t.Dress != null && t.Dress.Any() ? t.Dress : null, Clips = t.Clips.Where(c => t.Beat == null).Select(c => new ClipRow { File = c.File, At = c.Start / (double)rate }).ToList() }).ToList() }; Write(Path.Combine(dir, Main), new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(s));
        }
        public static Clip Clip(string dir, string file, double at, int rate, int quality) { int had; float[][] d = Media.Read(Path.Combine(dir, file), out had).Select(x => Resample.To(x, had, rate, quality)).ToArray(); if (d[0].Length == 0) throw new InvalidOperationException("В файле нет звука."); return new Clip { File = file, Start = (long)Math.Round(at * rate), Data = d, Peaks = NeoRing.Clip.Measure(d) }; }
        // lost: чего не нашлось. Такая запись просто не появится, остальное откроется.
        public static List<Track> Open(string dir, int rate, int quality, out string name, List<string> lost)
        {
            Song s = Read(dir); name = s.Name ?? ""; var l = new List<Track>();
            foreach (TrackRow r in s.Tracks)
            {
                var t = new Track { Name = r.Name ?? "", Backing = r.Backing, Guitar = r.Guitar, Drums = r.Drums, Draft = r.Draft && r.Beat != null, Mute = r.Mute, Solo = r.Solo, Volume = r.Volume, Pan = r.Pan }; if (!string.IsNullOrEmpty(r.Id)) t.Id = r.Id; t.Fx.All = (r.Plugins ?? new List<PlugRow> { r.Plugin }).Where(p => p != null && !string.IsNullOrEmpty(p.File)).Take(Chain.Most).Select(p => new Plug(p)).ToArray(); t.Own = Rack.Of(r.Own); if (r.Dress != null) t.Dress = r.Dress.Fit();
                if (r.Beat != null) { t.Beat = r.Beat.Fix(); var box = new SampleBox(dir, rate, quality); foreach (BeatRow w in t.Beat.Rows) if (box.Get(w.Sample) == null) lost.Add(w.Sample.Length > 0 ? w.Sample : w.Name); Clip k = BeatSound.Clip(t.Beat, box); if (k != null) t.Clips.Add(k); l.Add(t); continue; }
                foreach (ClipRow c in r.Clips) try { if (c.File != Path.GetFileName(c.File)) throw new IOException(); t.Clips.Add(Clip(dir, c.File, c.At, rate, quality)); } catch (Exception) { lost.Add(c.File); }
                l.Add(t);
            }
            return l;
        }
        // Убранное не стирается, а лежит в «Удалённых» внутри песни.
        public static string Remove(string dir, string file) { string f = Path.Combine(dir, file); if (!File.Exists(f)) return null; string b = Path.Combine(dir, Bin), to; Directory.CreateDirectory(b); File.Move(f, to = Free(b, file)); string m = Path.ChangeExtension(f, ".mid"); if (file.EndsWith(".wav") && File.Exists(m)) File.Move(m, Free(b, Path.GetFileName(m))); return to; } // рядом с падами лежит MIDI
    }

    // Карта живёт в своём потоке: драйверы ASIO не любят, когда их зовут из разных.
    static class StudioCard
    {
        static Dispatcher life; static Asio now; static System.Runtime.GCLatencyMode was;
        public class Info { public string Error; public string[] Ins = new string[0], Outs = new string[0]; public int[] Rates = new int[0]; public int Min, Max, Best, Size, InLag, OutLag; }
        static Dispatcher Life { get { if (life == null) { var up = new ManualResetEvent(false); var t = new Thread(delegate() { life = Dispatcher.CurrentDispatcher; up.Set(); Dispatcher.Run(); }) { IsBackground = true, Name = "Звуковая карта" }; t.SetApartmentState(ApartmentState.STA); t.Start(); up.WaitOne(); } return life; } }
        static void Drop() { Asio a = now; now = null; if (a != null) { a.Dispose(); System.Runtime.GCSettings.LatencyMode = was; } }
        public static Task<Info> Open(Guid driver, IntPtr window, StudioSet s, Mixer mix, Action again)
        {
            return Life.InvokeAsync(delegate
            {
                var i = new Info(); Drop(); Asio a = null;
                try
                {
                    a = new Asio(driver, window); i.Ins = a.Ins; i.Outs = a.Outs; i.Min = a.Min; i.Max = a.Max; i.Best = a.Best; i.Rates = StudioSet.Rates.Where(a.Can).ToArray(); if (!i.Rates.Contains(s.Rate)) throw new InvalidOperationException("Этот драйвер не умеет " + s.Rate + " Гц. Выберите другую частоту.");
                    int c = Math.Min(Math.Max(0, s.In), Math.Max(0, i.Ins.Length - 1)), o = s.Out < i.Outs.Length ? Math.Max(0, s.Out) : 0; mix.StereoMic = s.In < 0 && i.Ins.Length > 1; var use = i.Ins.Length == 0 ? new List<int>() : mix.StereoMic ? new List<int> { 0, 1 } : new List<int> { c }; mix.GuitarAt = -1; if (s.Guitar && s.GuitarIn >= 0 && s.GuitarIn < i.Ins.Length) { if (!use.Contains(s.GuitarIn)) use.Add(s.GuitarIn); mix.GuitarAt = use.IndexOf(s.GuitarIn); } mix.Warm(); a.Again = again;
                    a.Start(s.Rate, s.Buffer, use.ToArray(), o + 1 < i.Outs.Length ? new[] { o, o + 1 } : new[] { o }, mix.Process); i.Size = a.Size; i.InLag = a.InLag; i.OutLag = a.OutLag;
                    was = System.Runtime.GCSettings.LatencyMode; System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; now = a; // уборка памяти не должна прерывать звук
                }
                catch (Exception ex) { i.Error = ex.Message; if (a != null) a.Dispose(); }
                return i;
            }).Task;
        }
        public static void Close(bool wait) { if (life == null) return; if (wait) try { life.Invoke(new Action(Drop), DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(2)); } catch (TimeoutException) { } else life.BeginInvoke(new Action(Drop)); }
        public static void Panel() { Life.BeginInvoke(new Action(delegate { if (now != null) now.Panel(); })); }
        public static string Fault { get { Asio a = now; return a == null ? null : a.Fault; } }
    }

    // Полоска громкости: от -60 дБ до предела.
    class Meter : FrameworkElement
    {
        double at; static Scheme made; static Brush back, calm, hot; // под гамму, в которой их сделали
        static void Tint() { if (made == Hue.Now && back != null) return; made = Hue.Now; back = Paint(0x30, 0x7F, 0xC8, 0xE8); calm = Paint(0xFF, 0x22, 0xE6, 0xFF); hot = Paint(0xFF, 0xFF, 0x3D, 0xA8); }
        static Brush Paint(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Hue.Argb(a, r, g, b)); x.Freeze(); return x; }
        public void Put(double peak) { double v = peak <= .001 ? 0 : Math.Min(1, 1 + 20 * Math.Log10(peak) / 60); v = Math.Max(v, at - .03); if (Math.Abs(v - at) < .002) return; at = v; InvalidateVisual(); }
        protected override void OnRender(DrawingContext d) { Tint(); double w = ActualWidth, h = ActualHeight, r = h / 2; d.DrawRoundedRectangle(back, null, new Rect(0, 0, w, h), r, r); if (at > .01) d.DrawRoundedRectangle(at > .95 ? hot : calm, null, new Rect(0, 0, Math.Max(h, w * at), h), r, r); }
    }

    // Что видно на дорожках: с какой секунды и сколько секунд.
    class Span { public double From, Long = 30; public bool All = true; public double X(double sec, double w) { return (sec - From) / Long * w; } public double Sec(double x, double w) { return From + x / Math.Max(1, w) * Long; } }

    class Ruler : FrameworkElement
    {
        readonly Span see; readonly Action<double> go; public Ruler(Span s, Action<double> go) { see = s; this.go = go; Height = 26; Cursor = Cursors.Hand; ToolTip = "Щёлкните, чтобы играть с этого места"; }
        public static string Time(double s, bool part) { s = Math.Max(0, s); int m = (int)(s / 60); return m + ":" + (s - m * 60).ToString(part ? "00.0" : "00", CultureInfo.InvariantCulture); }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); if (w < 40) return; double step = new[] { .1, .5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600 }.FirstOrDefault(x => x / see.Long * w >= 64); if (step == 0) step = 600;
            var ink = new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); var pen = new Pen(new SolidColorBrush(Hue.Argb(0x70, 0x7F, 0xC8, 0xE8)), 1);
            for (double t = Math.Ceiling(see.From / step) * step; t < see.From + see.Long; t += step) { double x = Math.Round(see.X(t, w)) + .5; d.DrawLine(pen, new Point(x, h - 7), new Point(x, h)); var f = new FormattedText(Time(t, step < 1), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Bahnschrift, Segoe UI"), 11, ink, 1); if (x + 4 + f.Width < w) d.DrawText(f, new Point(x + 4, h - 20)); }
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); go(see.Sec(e.GetPosition(this).X, ActualWidth)); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) go(see.Sec(e.GetPosition(this).X, ActualWidth)); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
    }

    // Одна дорожка: волны записей. Запись можно тащить мышью.
    class LaneView : FrameworkElement
    {
        readonly Track t; readonly Span see; readonly int rate; public Func<Session> Live; public Action<double> Go; public Action<Clip, long> Moved; public Action<MouseEventArgs, Action> Net; public Action<Clip> Menu, Pick, Only; public Func<Clip, bool> Lit; public Func<Clip, long> Off; public Func<Clip, long, long> Drag; Clip held; double from; long by; bool dragging; public Func<string> Air; public Func<double> Level; double now1; public bool Airy { get { return Air != null && Air() != null; } }
        public LaneView(Track t, Span see, int rate) { this.t = t; this.see = see; this.rate = rate; ClipToBounds = true; Cursor = Cursors.Hand; }
        Color Tone { get { return t.Backing ? Hue.Rgb(0x22, 0xE6, 0xFF) : Hue.Rgb(0xFF, 0x3D, 0xA8); } }
        void Wave(DrawingContext d, float[] peaks, double start, double count, byte strong)
        {
            double w = ActualWidth, h = ActualHeight, x0 = see.X(start / rate, w), x1 = see.X((start + count) / rate, w); if (x1 < 0 || x0 > w || x1 - x0 < 1) return; Color c = Tone; var box = new Rect(x0, 3, x1 - x0, h - 6);
            d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(strong / 6), c.R, c.G, c.B)), null, box, 8, 8); int a = (int)Math.Max(0, x0), b = (int)Math.Min(w, x1); double per = see.Long * rate / w / NeoRing.Clip.Cell, first = start / NeoRing.Clip.Cell; if (b - a < 2 || peaks.Length == 0) return;
            var g = new StreamGeometry(); double mid = h / 2, half = h / 2 - 7; var v = new double[b - a];
            for (int x = a; x < b; x++) { double p = (see.From * rate / NeoRing.Clip.Cell - first) + x * per; int i = (int)Math.Max(0, p), e = (int)Math.Min(peaks.Length, Math.Max(i + 1, p + per)); float m = 0; for (; i < e; i++) if (peaks[i] > m) m = peaks[i]; v[x - a] = Math.Max(.7, Math.Pow(Math.Min(1, m), .7) * half); }
            using (var o = g.Open()) { o.BeginFigure(new Point(a, mid - v[0]), true, true); for (int i = 1; i < v.Length; i++) o.LineTo(new Point(a + i, mid - v[i]), false, false); for (int i = v.Length - 1; i >= 0; i--) o.LineTo(new Point(a + i, mid + v[i]), false, false); } g.Freeze();
            d.DrawGeometry(new SolidColorBrush(Color.FromArgb(strong, c.R, c.G, c.B)), null, g);
        }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; d.DrawRoundedRectangle(new SolidColorBrush(Hue.Argb(0x14, 0x7F, 0xC8, 0xE8)), null, new Rect(0, 1, w, h - 2), 10, 10); Session s = Live == null ? null : Live(); bool on = s != null && s.On(t);
            foreach (Clip c in t.Clips) { long at = c.Start + Off(c); bool lit = Lit(c); Wave(d, c.Peaks, at, c.Length, (byte)(lit ? 0xFF : t.Mute || on ? 0x50 : 0xD0)); if (lit) Glow(d, at, c.Length); }
            if (on && s.At >= 0) { Taker k = s.VoiceTrack == t ? s.Voice : s.BackTrack == t ? s.Back : s.Strings; long lag = s.BackTrack == t ? s.BackLag : s.Lag; Wave(d, k.Peaks, s.At - lag, k.Frames, 0xFF); }
            if (s != null && s.DrumTrack == t) lock (s.Hits) { var ink = new SolidColorBrush(Tone); foreach (Hit q in s.Hits) { double x = see.X(q.At / (double)rate, w); if (x < 0 || x > w) continue; double y = 7 + (h - 20) * (q.Pad.Note * 7 % 12) / 11.0; d.DrawRectangle(ink, null, new Rect(x, y, 3, 3 + 5 * q.Force)); } } // удары видны сразу, каждый звук на своей высоте
            string air = Air == null ? null : Air(); double wide = air == null ? 0 : Aired(d, air, w, h);
            if (t.Clips.Count == 0 && !on && !(s != null && s.DrumTrack == t)) { var f = new FormattedText(t.Drums ? "Откройте «Студию» в телефоне и играйте на падах" : t.Beat != null ? "Партия пустая: нажмите ▦ и отметьте шаги" : t.Backing ? "Добавьте музыку из файла или запишите звук браузера" : t.Guitar ? "Здесь будет гитара: нажмите «Запись», потом «Играть»" : "Здесь будет ваш голос: нажмите «Запись», потом «Играть»", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Bahnschrift, Segoe UI"), 12, new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)), 1) { MaxTextWidth = Math.Max(20, w - 24 - wide), MaxLineCount = h < 44 ? 1 : 2, Trimming = TextTrimming.CharacterEllipsis }; d.DrawText(f, new Point(12, h / 2 - f.Height / 2)); }
        }
        // Метка справа: на эту дорожку сейчас приходит живой звук. Столбики двигаются вместе с ним.
        double Aired(DrawingContext d, string s, double w, double h)
        {
            double v = Level == null ? 0 : Level(); v = v <= .001 ? 0 : Math.Min(1, 1 + 20 * Math.Log10(v) / 60); now1 = Math.Max(v, now1 - .12); var ink = new SolidColorBrush(Tone); var f = new FormattedText("Живой звук: " + s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Bahnschrift, Segoe UI"), 12, Brushes.White, 1) { MaxTextWidth = Math.Max(30, Math.Min(220, w - 70)), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            double wide = f.Width + 42, x = w - wide - 8, y = h / 2 - 11; if (x < 4) return 0; d.DrawRoundedRectangle(new SolidColorBrush(Hue.Argb(0xE0, 0x0B, 0x1A, 0x26)), new Pen(ink, 1.2), new Rect(x, y, wide, 22), 11, 11);
            for (int i = 0; i < 4; i++) { double k = 3 + 11 * now1 * new[] { .55, 1, .75, .4 }[i]; d.DrawRoundedRectangle(ink, null, new Rect(x + 10 + i * 5, h / 2 - k / 2, 3, k), 1.5, 1.5); } d.DrawText(f, new Point(x + 33, h / 2 - f.Height / 2)); return wide + 12;
        }
        // Выбранная запись: неоновая рамка с мягким свечением.
        void Glow(DrawingContext d, double start, double count)
        {
            double w = ActualWidth, x0 = Math.Max(-20, see.X(start / rate, w)), x1 = Math.Min(w + 20, see.X((start + count) / rate, w)); if (x1 < 0 || x0 > w || x1 - x0 < 2) return; Color c = Tone; var box = new Rect(x0 + 1, 3, Math.Max(1, x1 - x0 - 2), ActualHeight - 6);
            d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x2C, c.R, c.G, c.B)), new Pen(new SolidColorBrush(Color.FromArgb(0x50, c.R, c.G, c.B)), 6), box, 8, 8); d.DrawRoundedRectangle(null, new Pen(Brushes.White, 1.6), box, 8, 8);
        }
        public Clip Hit(double x) { long s = (long)(see.Sec(x, ActualWidth) * rate); return t.Clips.LastOrDefault(c => s >= c.Start && s < c.End); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { from = e.GetPosition(this).X; held = Hit(from); dragging = false; by = 0; bool wide = held == null || (Keyboard.Modifiers & ModifierKeys.Shift) != 0; double x = from; if (Net != null && wide) { e.Handled = true; Clip c = held; held = null; Net(e, delegate { Pick(c); if (c == null) Go(see.Sec(x, ActualWidth)); }); return; } CaptureMouse(); Pick(held); } // мимо записи или с Shift тянется рамка выделения
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!IsMouseCaptured || held == null) return; double x = e.GetPosition(this).X; if (!dragging && Math.Abs(x - from) < 5) return; if (Live != null && Live() != null) return; dragging = true;
            by = Drag(held, (long)((x - from) / ActualWidth * see.Long * rate)); // левее начала песни не уходит
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!IsMouseCaptured) return; Clip c = held; long d = by; bool was = dragging; ReleaseMouseCapture(); if (was) Moved(c, c.Start + d); else if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) { Only(c); Go(see.Sec(e.GetPosition(this).X, ActualWidth)); } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { held = null; dragging = false; Drag(null, 0); }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { e.Handled = true; Clip c = Hit(e.GetPosition(this).X); Pick(c); if (c != null) Menu(c); }
    }

    partial class StudioWindow : NeoWindow, IStudio
    {
        protected override bool Movable { get { return false; } } protected override string PinTip { get { return "Закрепить: студия останется на экране и микрофон будет слышен, когда NeoRing закроется"; } }
        protected override bool Shrinks { get { return false; } } // у студии свой масштаб
        const double Side = 268, Least1 = 32, Most1 = 140; static readonly FontFamily Icons = new FontFamily("Segoe MDL2 Assets"); static readonly Brush Hot = new SolidColorBrush(Color.FromRgb(0xF0, 0x1C, 0x2E)); static Brush Red { get { return new SolidColorBrush(Hue.Rgb(0xC2, 0x2F, 0x80)); } } static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } }
        readonly StudioSet set = StudioSet.Load(); Mixer mix; List<Track> tracks = new List<Track>(); string dir; Track voice, back; Session rec; Thread pump; volatile bool pumping; Elastic flow; Tap tap; SoundSource source; StudioCard.Info card; bool on, opening, again, leaving, loading, filling, dirty, gone; long start; int loaded; readonly List<Clip> takes = new List<Clip>(); double[] beat = { 0, 0 };
        readonly Button home = Icon1("\uE892", "В начало"), play = Btn("▶ Играть"), take = Btn("● Запись"), undo = Btn("Убрать запись"), keep = Btn("Сохранить песню ▾"), songs = Btn("Песни ▾"), gear = Btn("Настройки"), fold = Btn("Скрыть дорожки"), addDrums = Btn("＋ Драм-партия"), addVoice = Btn("＋ Вокал"), addFile = Btn("＋ Музыка из файла"), addFlow = Btn("＋ Звук браузера или программы ▾"), flowOff = Btn("Выключить");
        readonly TextBlock clock = new TextBlock { FontSize = 20, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, MinWidth = 128, Margin = new Thickness(4, 0, 8, 8) }, status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left }), flowName = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis }, lag = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = Dim };
        readonly TextBox title = new TextBox { Width = 170, Height = 34, MaxLength = 60, Margin = new Thickness(0, 0, 8, 8), ToolTip = "Название песни" }; readonly CheckBox hear = new CheckBox { Content = "Слышать себя", ToolTip = "Живой звук с микрофона в наушниках", Margin = new Thickness(0, 0, 6, 0) }, quiet = new CheckBox { Content = "Шумоподавление", ToolTip = "Убирает из микрофона ровный шум: вентилятор, гул, шипение. Работает и в наушниках, и в записи. Помолчите секунду, чтобы программа узнала шум", Margin = new Thickness(0, 0, 6, 0) }, hearFlow = new CheckBox { Content = "Слышать в студии", ToolTip = "Включите, если звук браузера играет не в эти наушники. Иначе он будет слышен дважды", Margin = new Thickness(0, 0, 6, 0) };
        readonly Meter micMeter = new Meter { Width = 90, Height = 8 }, outMeter = new Meter { Width = 90, Height = 8 }, flowMeter = new Meter { Width = 90, Height = 8 }; readonly Border flowBar; readonly StackPanel setup; NeoWindow setupWindow; FrameworkElement Body1; Action<bool> lay; bool slim; readonly DrumView drums; double tall; readonly UIElement[] lanes, whole; bool grid, ready; Clip picked; Track strings; readonly CheckBox guitar = new CheckBox { Content = "Слышать гитару", ToolTip = "Второй вход звуковой карты: слышать гитару в наушниках и писать её на свою дорожку", Margin = new Thickness(0, 0, 6, 0) }; readonly Meter guitarMeter = new Meter { Width = 90, Height = 8 }, micTwin = new Meter { Width = 230, Height = 8 }, guitarTwin = new Meter { Width = 230, Height = 8 }; readonly ComboBox jack = Combo(170); readonly StackPanel rows = new StackPanel(); readonly Span see = new Span(); readonly Ruler ruler; readonly Canvas over = new Canvas { IsHitTestVisible = false, ClipToBounds = true }; readonly System.Windows.Shapes.Rectangle head = new System.Windows.Shapes.Rectangle { Width = 2, Fill = Brushes.White };
        readonly ComboBox driver = Combo(210), rate = Combo(110), buffer = Combo(100), input = Combo(170), output = Combo(170); readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) }, soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; readonly Dictionary<Track, Meter> meters = new Dictionary<Track, Meter>(); int turn; long turns; DateTime moved = DateTime.UtcNow;

        static Button Btn(string s) { return new Button { Content = s, Margin = new Thickness(0, 0, 8, 8), Focusable = false }; }
        static Button Icon1(string g, string tip) { var b = new Button { Content = g, FontFamily = Icons, Width = 38, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 8), ToolTip = tip, Focusable = false }; AutomationProperties.SetName(b, tip); return b; }
        static ComboBox Combo(double w) { return new ComboBox { Width = w, Height = 30, FontSize = 13 }; }
        static TextBlock Word(string s) { return new TextBlock { Text = s, FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }; }
        static StackPanel Group(params UIElement[] l) { var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 16, 3) }; foreach (UIElement e in l) p.Children.Add(e); return p; }
        // Ползунок с подписью и числом. Двойной щелчок по числу возвращает обычное значение.
        static FrameworkElement Dial(string name, double wide, double min, double max, double now, double usual, Func<double, string> show, Action<double> put)
        {
            var s = new Slider { Minimum = min, Maximum = max, Value = now, Width = wide, SmallChange = (max - min) / 100, LargeChange = (max - min) / 20, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center, Focusable = false }; var t = new TextBlock { Text = show(now), FontSize = 12, MinWidth = 42, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), Cursor = Cursors.Hand, ToolTip = "Двойной щелчок: вернуть обычное", Background = Brushes.Transparent };
            AutomationProperties.SetName(s, name); s.ValueChanged += delegate { t.Text = show(s.Value); put(s.Value); }; t.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (e.ClickCount == 2) s.Value = usual; }; return Group(Word(name), s, t);
        }
        // Поле входа: своя рамка, крупный значок с названием и его ручки.
        static UIElement Mark(string glyph)
        {
            var ink = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)); Geometry g = Pics.Get(glyph); return g == null ? (UIElement)new TextBlock { Text = glyph, FontFamily = Icons, FontSize = 22, Foreground = ink, Width = 26, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                : new System.Windows.Shapes.Path { Data = g, Stroke = ink, StrokeThickness = 1.6, Stretch = Stretch.Uniform, Width = 26, Height = 26, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
        }
        static Border Field(string glyph, string name, string tip, params UIElement[] l)
        {
            var head = new StackPanel { Orientation = Orientation.Horizontal, Height = 36, Margin = new Thickness(0, 0, 18, 0), ToolTip = tip, Background = Brushes.Transparent }; head.Children.Add(Mark(glyph)); head.Children.Add(new TextBlock { Text = name, FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            var w = new WrapPanel { VerticalAlignment = VerticalAlignment.Center }; w.Children.Add(head); foreach (UIElement e in l) w.Children.Add(e); return Card(w);
        }
        // ---- окно настроек ----
        static UIElement Part(string name, params UIElement[] l) { var p = new StackPanel(); p.Children.Add(new TextBlock { Text = name, FontSize = 13, Foreground = Dim, Margin = new Thickness(0, 4, 0, 4) }); foreach (UIElement e in l) p.Children.Add(e); return Card(p); }
        // Одна настройка: значок, название и зачем она, справа сам выбор.
        static UIElement Pick(string glyph, string name, string why, params UIElement[] l)
        {
            var d = new DockPanel { Margin = new Thickness(0, 7, 0, 7) }; var pic = (FrameworkElement)Mark(glyph); pic.VerticalAlignment = VerticalAlignment.Top; pic.Margin = new Thickness(0, 2, 14, 0); var right = new StackPanel { Width = 240, Margin = new Thickness(18, 2, 0, 0) }; foreach (UIElement e in l) right.Children.Add(e);
            var text = new StackPanel(); text.Children.Add(new TextBlock { Text = name, FontSize = 15, Foreground = Brushes.White }); text.Children.Add(new TextBlock { Text = why, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) }); DockPanel.SetDock(pic, Dock.Left); DockPanel.SetDock(right, Dock.Right); d.Children.Add(pic); d.Children.Add(right); d.Children.Add(text); return d;
        }
        void Setup()
        {
            if (setupWindow != null) { setupWindow.WindowState = WindowState.Normal; setupWindow.Activate(); return; }
            var box = new ScrollViewer { Content = setup, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 120) }; var w = new SetupWindow(box) { Owner = this, Width = 660, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner }; setupWindow = w;
            w.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; w.Close(); } }; w.Closed += delegate { box.Content = null; setupWindow = null; }; w.Show();
        }
        class SetupWindow : NeoWindow { public SetupWindow(UIElement e) : base("Настройки студии", false) { Body = e; } }
        static void Squeeze(DependencyObject o, double w) { foreach (object x in LogicalTreeHelper.GetChildren(o)) { if (x is Slider || x is Meter) ((FrameworkElement)x).Width = w; else if (x is Panel || x is Border) Squeeze((DependencyObject)x, w); } }
        // Ручки ближе друг к другу, чтобы поле помещалось в одну строку.
        static void Tight(Border b) { foreach (UIElement e in ((WrapPanel)b.Child).Children) { var p = (StackPanel)e; Thickness m = p.Margin; p.Margin = new Thickness(m.Left, m.Top, 8, m.Bottom); var t = p.Children[p.Children.Count - 1] as TextBlock; if (t != null && t.MinWidth > 0) t.MinWidth = 36; var c = p.Children[0] as CheckBox; if (c != null) c.Margin = new Thickness(0, 0, 4, 0); } }
        void NoSetup() { if (setupWindow != null) setupWindow.Close(); }
        static UIElement Named(FrameworkElement dial, string name) { AutomationProperties.SetName(((StackPanel)dial).Children[1], name); return dial; } // на экране «Громкость», а для чтения с экрана полное название
        static string Per(double v) { return Math.Round(v * 100) + "%"; }

        public StudioWindow() : base("Студия", true)
        {
            Closed += delegate { PadKit.Now = null; };
            SetZoom(set.Zoom); MinWidth = set.Whole ? Least1W : Big(720); MinHeight = set.Whole ? Least1H : Big(460); Width = Math.Min(Big(set.Wide > 0 ? set.Wide : 1000), SystemParameters.WorkArea.Width); Height = Math.Min(Big(set.High > 0 && !set.Bare ? set.High : 660), SystemParameters.WorkArea.Height); Growable(); AllowDrop = true; mix = new Mixer(set.Rate); loaded = set.Rate;
            foreach (Button b in new[] { play, take, keep }) b.Foreground = Brushes.White; play.MinWidth = 112; take.MinWidth = 112; play.ToolTip = "Пробел"; take.ToolTip = "Клавиша R. Нажмите, а потом «Играть»: запись начнётся с места, где стоит белая линия"; undo.ToolTip = "Последняя запись уйдёт в папку «Удалённые» этой песни"; AutomationProperties.SetName(title, "Название песни");
            var bar = new WrapPanel(); foreach (UIElement e in new UIElement[] { home, play, take, clock, undo, title, songs, keep, gear, fold }) bar.Children.Add(e);
            var sound = new Deck(); var loud = Named(Dial("Громкость", 90, 0, 2, set.Mic, 1, Per, v => { set.Mic = v; Levels(); Later(); }), "Микрофон"); var calm1 = (StackPanel)Dial("", 90, 0, 1, set.Quiet, .5, Per, v => { set.Quiet = v; Levels(); Later(); }); Named(calm1, "Сила шумоподавления"); calm1.ToolTip = "Сила шумоподавления. Больше: тише шум. Если голос стал глухим, убавьте"; calm1.IsEnabled = set.Hush; calm1.Opacity = set.Hush ? 1 : .5; quiet.IsChecked = set.Hush; quiet.Click += delegate { set.Hush = quiet.IsChecked == true; calm1.IsEnabled = set.Hush; calm1.Opacity = set.Hush ? 1 : .5; Levels(); Later(); }; var voc1 = Field("\uE720", "Микрофон", "Первый вход звуковой карты: ваш голос", Group(hear, micMeter), loud, Named(Dial("В наушниках", 90, 0, 1.5, set.Ear, 1, Per, v => { set.Ear = v; Levels(); Later(); }), "Себя в наушниках"), Group(quiet), calm1, Group(ownVoc, vstVoc)); var gtr1 = Field(Pics.Guitar, "Гитара", "Второй вход звуковой карты: гитара", Group(guitar, guitarMeter), Named(Dial("Громкость", 90, 0, 2, set.Strings, 1, Per, v => { set.Strings = v; Levels(); Later(); }), "Громкость гитары"), Group(ownGtr, vstGtr)); var all1 = (StackPanel)Dial("", 90, 0, 1.5, set.Master, 1, Per, v => { set.Master = v; Levels(); Later(); }); outMeter.Margin = new Thickness(10, 0, 0, 0); all1.Children.Add(outMeter); var sum1 = Field("\uE7F6", "Общее", "Общая громкость в наушниках", Named(all1, "Общая громкость"));
            // Микрофон одной строкой во всю ширину, под ним в линию гитара и общая громкость. Узкое окно: друг под другом.
            foreach (UIElement e in new[] { voc1, gtr1, sum1 }) sound.Children.Add(e); sound.Part = e => e == voc1 || e == flowBar ? 1 : e == gtr1 ? .555 : .445;
            ownVoc.Click += delegate { if (voice == null) Say("Сначала выберите дорожку для голоса: красная точка у её названия"); else Own(voice); }; ownGtr.Click += delegate { if (strings == null) Say("Сначала включите «Слышать гитару»: появится дорожка для неё"); else Own(strings); }; foreach (Button b in new[] { vstVoc, vstGtr, ownVoc, ownGtr }) { b.Height = 28; b.Margin = new Thickness(0); b.FontSize = 12; } ownVoc.Margin = ownGtr.Margin = new Thickness(0, 0, 8, 0); vstVoc.Click += delegate { if (voice == null) Say("Сначала выберите дорожку для голоса: красная точка у её названия"); else Vst(voice); }; vstGtr.Click += delegate { if (strings == null) Say("Сначала включите «Слышать гитару»: появится дорожка для неё"); else Vst(strings); };
            Tight(voc1); Tight(gtr1); calm1.Children[0].Visibility = Visibility.Collapsed; calm1.Margin = new Thickness(0, 3, 0, 3); ((TextBlock)calm1.Children[2]).MinWidth = 30; ((FrameworkElement)((WrapPanel)voc1.Child).Children[0]).Margin = new Thickness(0, 0, 8, 0); lay = slim => { sound.One = slim; }; lay(false);
            var strip = new WrapPanel(); flowOff.Margin = new Thickness(0); flowOff.Height = 28; strip.Children.Add(Group(flowName, flowMeter)); strip.Children.Add(Group(hearFlow)); strip.Children.Add(Dial("Поток в студии", 90, 0, 1.5, set.Flow, 1, Per, v => { set.Flow = v; Levels(); Later(); })); strip.Children.Add(Group(flowOff)); flowBar = Card(strip); flowBar.Visibility = Visibility.Collapsed; sound.Children.Add(flowBar);
            Island("bar", bar); Island("cards", sound); foreach (var x in new[] { new { K = "mic", B = voc1 }, new { K = "guitar", B = gtr1 }, new { K = "sum", B = sum1 } }) { var w1 = (WrapPanel)x.B.Child; Island(x.K, w1, false, w1.Children[0]); }
            var panel = Btn("Панель драйвера"); panel.Height = 28; panel.Margin = new Thickness(8, 0, 0, 0); panel.ToolTip = "Окно самого драйвера"; panel.Click += delegate { if (!on) Say("Сначала драйвер должен включиться"); else StudioCard.Panel(); };
            foreach (var x in new[] { new KeyValuePair<string, ComboBox>("Драйвер", driver), new KeyValuePair<string, ComboBox>("Частота", rate), new KeyValuePair<string, ComboBox>("Буфер", buffer), new KeyValuePair<string, ComboBox>("Микрофон в гнезде", input), new KeyValuePair<string, ComboBox>("Гитара в гнезде", jack), new KeyValuePair<string, ComboBox>("Наушники", output) }) { AutomationProperties.SetName(x.Value, x.Key); x.Value.Width = 230; }
            var fine = Named(Dial("", 150, 16, 128, set.Quality, 60, v => ((int)Math.Round(v)).ToString(), v => { set.Quality = (int)Math.Round(v); Later(); }), "Качество пересчёта"); var early = Named(Dial("", 150, -150, 150, set.Shift, 0, v => (int)Math.Round(v) + " мс", v => { set.Shift = (int)Math.Round(v); Later(); }), "Сдвиг записи");
            foreach (Meter m in new[] { micTwin, guitarTwin }) m.Margin = new Thickness(0, 8, 0, 0); panel.Margin = new Thickness(0, 8, 0, 0); panel.HorizontalAlignment = HorizontalAlignment.Left; lag.Margin = new Thickness(0, 8, 0, 0);
            var said = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) }); said.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Text") { Source = status });
            setup = new StackPanel(); setup.Children.Add(said);
            setup.Children.Add(Part("Что куда подключено", Pick("\uE7F4", "Звуковая карта", "Через неё студия слышит микрофон и играет в наушники. Для Focusrite выберите Focusrite USB ASIO.", driver, panel), Pick("\uE720", "Микрофон", "В какое гнездо карты он включён. Скажите что-нибудь: полоска должна двигаться.", input, micTwin), Pick(Pics.Guitar, "Гитара", "В какое гнездо она включена. Работает, когда в студии включено «Слышать гитару».", jack, guitarTwin), Pick("\uE7F6", "Наушники", "Из каких выходов карты вы слышите звук.", output)));
            setup.Children.Add(Part("Звук и задержка", Pick("\uE916", "Буфер", "Чем меньше число, тем быстрее вы слышите себя. Если звук трещит, поставьте больше. Обычно 256.", buffer, lag), Pick("\uE9D9", "Частота", "Обычно 48000 Гц, менять не нужно.", rate)));
            setup.Children.Add(Part("Тонкая настройка, обычно не нужна", Pick("\uE8AB", "Сдвиг записи", "Если голос в записи отстаёт от музыки, сдвиньте вправо, если спешит, влево. Обычно 0.", early), Pick("\uE9F5", "Качество пересчёта", "Для музыки с другой частотой. Больше: чище звук, но файл открывается дольше. Обычно 60.", fine)));

            ruler = new Ruler(see, Seek); var closer = Icon1("\uE8A3", "Крупнее (Alt и колёсико)"); var wider = Icon1("\uE71F", "Мельче"); var all = Btn("Вся песня"); foreach (Button b in new[] { closer, wider, all }) { b.Height = 26; b.Margin = new Thickness(0, 0, 6, 0); b.FontSize = 12; } closer.Width = wider.Width = 30; closer.Click += delegate { Zoom(.6, null); }; wider.Click += delegate { Zoom(1 / .6, null); }; all.Click += delegate { see.All = true; Fit(); };
            var zoom = new StackPanel { Orientation = Orientation.Horizontal, Width = Side }; foreach (Button b in new[] { closer, wider, all }) zoom.Children.Add(b); set.Lane = Math.Max(Least1, Math.Min(Most1, set.Lane)); high1 = new Slider { Minimum = Least1, Maximum = Most1, Value = set.Lane, Width = 56, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Высота дорожек. Ещё её можно менять, потянув за нижний край дорожки" }; AutomationProperties.SetName(high1, "Высота дорожек"); high1.ValueChanged += delegate { Heights(high1.Value); if (!pulling) Rows(); }; zoom.Children.Add(high1); var line = new DockPanel { Margin = new Thickness(0, 6, 10, 4) }; DockPanel.SetDock(zoom, Dock.Left); line.Children.Add(zoom); line.Children.Add(ruler);
            over.Margin = new Thickness(Side, 0, 10, 0); over.Children.Add(head); var both = new Grid(); both.Children.Add(rows); both.Children.Add(over); netArea.Children.Add(net); both.Children.Add(netArea); var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = both, Focusable = false, Background = Brushes.Transparent }; tracks1 = scroll; Nets(scroll); over.SizeChanged += delegate { head.Height = over.ActualHeight; Line(); };
            scroll.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e) { bool c = (Keyboard.Modifiers & ModifierKeys.Alt) != 0, h = (Keyboard.Modifiers & ModifierKeys.Shift) != 0; if (!c && !h) return; e.Handled = true; if (c) Zoom(e.Delta > 0 ? .8 : 1.25, see.Sec(e.GetPosition(over).X, over.ActualWidth)); else { see.All = false; see.From = Math.Max(0, see.From - e.Delta / 120.0 * see.Long / 8); Draw(); } };
            var add = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; foreach (Button b in new[] { addVoice, addDrums, addFile, addFlow }) add.Children.Add(b); Island("add", add); var sel1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) }; foreach (Button b in new[] { drop1, clear1, bring }) { b.Margin = new Thickness(0, 0, 8, 0); sel1.Children.Add(b); } var low1 = new DockPanel { MinHeight = 38, LastChildFill = true }; DockPanel.SetDock(sel1, Dock.Right); low1.Children.Add(sel1); low1.Children.Add(status); status.VerticalAlignment = VerticalAlignment.Center; /* кнопки выделения стоят рядом со строкой сообщений, чтобы дорожки не прыгали под мышью */ drop1.Click += delegate { Wipe(); }; clear1.Click += delegate { None(); Rows(); }; bring.Click += delegate { Bring(); }; var foot = new StackPanel(); foot.Children.Add(add); foot.Children.Add(low1); addDrums.ToolTip = "Драм-партия по шагам: свои сэмплы, встроенные звуки или бит от ИИ"; var level = sound; drums = new DrumView(this) { Visibility = Visibility.Collapsed }; whole = new UIElement[] { level, line, scroll, add, sel1, undo, title, songs, keep, gear, fold }; lanes = new UIElement[] { line, scroll, add, sel1, sum1 };
            var top = new StackPanel(); foreach (UIElement e in new UIElement[] { bar, level, line }) top.Children.Add(e); var p = new DockPanel(); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); p.Children.Add(top); p.Children.Add(foot); var mid = new Grid(); mid.Children.Add(scroll); mid.Children.Add(drums); p.Children.Add(mid); page1 = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }; page1.Resources[SystemColors.ControlBrushKey] = Brushes.Transparent; page1.SizeChanged += delegate { Paged(); }; Body = page1; Body1 = p; bool known = false; int size = -1; SizeChanged += delegate(object o, SizeChangedEventArgs e) { if (mini) return; Whole1(); double v = Paper(e.NewSize.Width); bool now = v < 860; if (now != slim || !known) { known = true; drums.Slim(now); slim = now; if (!set.Bare) MinHeight = Low; Dispatcher.BeginInvoke(new Action(Paged)); /* в узком окне ручки занимают больше строк, а дорожкам нужно место */ lay(now); } int s = v < 1230 ? 0 : 1; if (s != size) { size = s; Squeeze(sound, s == 0 ? 46 : 90); if (s == 0) Squeeze(voc1, 36); } if (e.PreviousSize.Width != e.NewSize.Width) Snug(); }; Shapes(); fold.MinWidth = 164; fold.ToolTip = "Оставить на экране только микрофон и гитару"; fold.Click += delegate { Bare(!set.Bare); Later(); }; flowBar.IsVisibleChanged += delegate { Snug(); }; Loaded += delegate { if (set.Bare) Bare(true); };

            hear.IsChecked = set.Monitor; hear.Click += delegate { set.Monitor = hear.IsChecked == true; mix.Howl = false; Levels(); Later(); }; hearFlow.Click += delegate { Levels(); }; guitar.IsChecked = set.Guitar; guitar.Click += delegate { Guitar(guitar.IsChecked == true); }; jack.SelectionChanged += delegate { if (filling || jack.SelectedIndex < 0) return; set.GuitarIn = jack.SelectedIndex; if (set.Guitar && set.In == set.GuitarIn) set.In = set.GuitarIn == 0 ? 1 : 0; Later(); if (set.Guitar) Power(); };
            home.Click += delegate { Seek(0); if (see.From > 0 && !see.All) { see.From = 0; Draw(); } }; play.MinWidth = 104; play.Click += delegate { Play(); }; take.Click += delegate { Arm(); }; undo.Click += delegate { Undo(); }; gear.ToolTip = "Звуковая карта, гнёзда микрофона и гитары, задержка"; gear.Click += delegate { Setup(); }; songs.Click += delegate { Songs(); }; keep.Click += delegate { Export(); }; title.TextChanged += delegate { if (!filling) Touch(); };
            addDrums.Click += delegate { Drums(); }; addVoice.Click += delegate { if (rec != null) return; voice = Fresh(false); Rows(); Touch(); }; addFile.Click += delegate { Pick(null); }; addFlow.Click += delegate { Sources(addFlow); }; flowOff.Click += delegate { Mute1(); Say("Звук программы выключен"); };
            driver.SelectionChanged += delegate { var d = driver.SelectedItem as AsioDriver; if (filling || d == null) return; set.Driver = d.Id.ToString(); set.In = set.Out = 0; set.GuitarIn = set.Guitar ? 1 : -1; Later(); Power(); };
            rate.SelectionChanged += delegate { if (filling || rate.SelectedItem == null) return; set.Rate = StudioSet.Rates.First(r => Hz(r) == (string)rate.SelectedItem); Later(); Power(); }; buffer.SelectionChanged += delegate { if (filling || buffer.SelectedItem == null) return; set.Buffer = int.Parse((string)buffer.SelectedItem); Later(); Power(); };
            input.SelectionChanged += delegate { if (filling || input.SelectedIndex < 0) return; set.In = input.SelectedIndex == input.Items.Count - 1 && input.Items.Count > 1 ? -1 : input.SelectedIndex; if (set.Guitar && set.In == set.GuitarIn) set.GuitarIn = set.In == 0 ? 1 : 0; if (set.Guitar && set.In < 0) { set.Guitar = false; guitar.IsChecked = false; Rows(); } Later(); Power(); }; // один вход двоим не отдаём
            output.SelectionChanged += delegate { if (filling || output.SelectedIndex < 0) return; set.Out = output.SelectedIndex * 2; Later(); Power(); };
            DragEventHandler can = delegate(object o, DragEventArgs e) { if (e.Data.GetDataPresent(typeof(Sample))) return; /* сэмпл принимает сама сетка */ e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }; PreviewDragEnter += can; PreviewDragOver += can; PreviewDrop += delegate(object o, DragEventArgs e) { if (e.Data.GetDataPresent(typeof(Sample))) return; var l = e.Data.GetData(DataFormats.FileDrop) as string[]; e.Handled = true; if (l != null) Import(l, null); };
            PreviewKeyDown += Keys; tick.Tick += delegate { Beat(); }; soon.Tick += delegate { Save(); }; IsVisibleChanged += delegate { if (IsVisible) Up(); else { NoSetup(); foreach (Plug q in plugs) q.Say("hide"); Down(false); } }; StateChanged += delegate { if (WindowState == WindowState.Minimized && !Live) Down(false); else Up(); }; Closed += delegate { gone = true; Down(true); Save(); Plugs(); };
            Drivers(); Blank(); Up();
            Loaded += delegate { if (ShowActivated) { Focusable = true; FocusVisualStyle = null; Focus(); } }; if (SongStore.Has(set.Song)) Open(set.Song); PadKit.Now = this;
        }
        static Border Card(UIElement e) { return new Border { Child = e, Background = Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 0, 8) }; }
        static string Hz(int r) { return r + " Гц"; }
        void Say(string s) { status.Text = s; }
        void Later() { dirty = true; soon.Stop(); soon.Start(); }
        void Touch() { Later(); } // песня изменилась
        public bool Taping { get { return rec != null; } }
        bool Live { get { return PadKit.Phoned || rec != null || mix.Playing || mix.Loop != null || tap != null; } }
        // Пока идёт запись, играет песня или берётся звук браузера, окно остаётся: иначе в браузер нельзя было бы перейти.
        protected override void Away() { if (Live && !leaving) return; base.Away(); }
        void Keys(object o, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { if (rec != null) { e.Handled = true; Finish(); return; } ready = false; Buttons(); leaving = true; Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { leaving = false; })); return; }
            if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is ComboBox || Keyboard.FocusedElement is ComboBoxItem || Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == Key.Space) { e.Handled = true; if (!e.IsRepeat) { if (grid && rec == null && !ready && !mix.Playing) drums.Play(); else Play(); } } else if (e.Key == Key.R) { e.Handled = true; if (!e.IsRepeat) Arm(); } else if (e.Key == Key.Delete && !grid && chosen.Count + marks.Count > 0) { e.Handled = true; if (!e.IsRepeat) Wipe(); } else if (e.Key == Key.Home) { e.Handled = true; Seek(0); }
        }

        // ---- карта ----
        List<AsioDriver> found = new List<AsioDriver>();
        void Drivers()
        {
            filling = true; try { found = Asio.All(); } catch (Exception) { found = new List<AsioDriver>(); } driver.Items.Clear(); foreach (AsioDriver d in found) driver.Items.Add(d);
            // Пока человек не выбрал сам: драйвер настоящей карты, потом драйвер FL Studio.
            AsioDriver my = found.FirstOrDefault(d => d.Id.ToString() == set.Driver) ?? found.FirstOrDefault(d => d.Name.IndexOf("USB ASIO", StringComparison.OrdinalIgnoreCase) >= 0) ?? found.FirstOrDefault(d => d.Name.IndexOf("FL Studio", StringComparison.OrdinalIgnoreCase) >= 0) ?? found.FirstOrDefault(); driver.SelectedItem = my; filling = false;
        }
        void Up() { if (gone || WindowState == WindowState.Minimized || !IsVisible) return; tick.Start(); if (!on && !opening) Power(); }
        void Down(bool wait) { Finish(); mix.Playing = false; mix.Loop = null; if (gone) drums.Stop(); Mute1(); tick.Stop(); again = false; on = false; StudioCard.Close(wait); Buttons(); }
        async void Power()
        {
            if (opening) { again = true; return; } Finish(); var d = driver.SelectedItem as AsioDriver; if (d == null) { Say("Драйвер ASIO не найден. Подойдёт драйвер звуковой карты, FL Studio ASIO или ASIO4ALL"); return; }
            opening = true;
            do
            {
                again = false; on = false; bool same = loaded == set.Rate; long at = mix.Pos * set.Rate / loaded; if (!same) { var m = new Mixer(set.Rate); Mixer old = mix; old.Playing = false; old.Loop = null; m.Seek(at); mix = m; mix.Set(new Track[0]); } SoundSource keepFlow = same ? null : source; if (!same) Mute1(); Levels(); d = (AsioDriver)driver.SelectedItem; Say("Включаю " + d.Name + "…");
                card = await StudioCard.Open(d.Id, new System.Windows.Interop.WindowInteropHelper(this).Handle, set, mix, delegate { Dispatcher.BeginInvoke(new Action(delegate { if (on) Power(); })); });
                if (gone || !IsVisible && !again) { opening = false; StudioCard.Close(false); return; }
                if (!same && !again) await Reload(); if (keepFlow != null && !again) Listen1(keepFlow);
            } while (again);
            opening = false; on = card.Error == null; turns = mix.Turns; moved = DateTime.UtcNow; Fill1(); Buttons();
            if (!on) Say(card.Error); else if (!loading) Say(set.Monitor && card.Ins.Length > 0 ? "Микрофон включён, вы его слышите. Лучше в наушниках, чтобы колонки не попали в запись" : "Готово к записи");
        }
        void Fill1()
        {
            filling = true; rate.Items.Clear(); foreach (int r in card.Rates.Length > 0 ? card.Rates : StudioSet.Rates) rate.Items.Add(Hz(r)); if (!rate.Items.Contains(Hz(set.Rate))) rate.Items.Add(Hz(set.Rate)); rate.SelectedItem = Hz(set.Rate);
            buffer.Items.Clear(); int now = card.Size > 0 ? card.Size : set.Buffer; foreach (int b in StudioSet.Buffers.Where(x => card.Max == 0 || x >= card.Min && x <= card.Max).Concat(new[] { now }).Distinct().OrderBy(x => x)) buffer.Items.Add(b.ToString()); buffer.SelectedItem = now.ToString();
            input.Items.Clear(); for (int i = 0; i < card.Ins.Length; i++) input.Items.Add((i + 1) + ": " + card.Ins[i]); if (card.Ins.Length > 1) input.Items.Add("1 и 2 вместе, стерео"); if (input.Items.Count > 0) input.SelectedIndex = set.In < 0 && card.Ins.Length > 1 ? input.Items.Count - 1 : Math.Min(Math.Max(0, set.In), card.Ins.Length - 1);
            jack.Items.Clear(); for (int i = 0; i < card.Ins.Length; i++) jack.Items.Add((i + 1) + ": " + card.Ins[i]); if (set.GuitarIn >= 0 && set.GuitarIn < jack.Items.Count) jack.SelectedIndex = set.GuitarIn;
            output.Items.Clear(); for (int i = 0; i < card.Outs.Length; i += 2) output.Items.Add(i + 1 < card.Outs.Length ? "Выходы " + (i + 1) + " и " + (i + 2) : "Выход " + (i + 1)); if (output.Items.Count > 0) output.SelectedIndex = Math.Min(set.Out / 2, output.Items.Count - 1);
            lag.Text = card.Error == null ? "Задержка до наушников " + Math.Round((card.InLag + card.OutLag) * 1000.0 / set.Rate) + " мс" : ""; filling = false;
        }
        void Levels() { mix.Mic = Mixer.Loud(set.Mic); mix.Ear = Mixer.Loud(set.Ear); mix.Flow = Mixer.Loud(set.Flow); mix.Master = Mixer.Loud(set.Master); mix.Monitor = set.Monitor; mix.Quiet = set.Hush ? (float)set.Quiet : -1; mix.Guitar = Mixer.Loud(set.Strings); mix.HearGuitar = set.Guitar; mix.HearStream = hearFlow.IsChecked == true; }

        // ---- песня ----
        Track Fresh(bool backing) { string b = backing ? "Инструментал" : "Вокал"; int n = 1; Func<int, string> name = i => backing && i == 1 ? b : b + " " + i; while (tracks.Any(x => x.Name == name(n))) n++; var t = new Track { Backing = backing, Name = name(n) }; tracks.Add(t); mix.Set(tracks); return t; }
        void Blank() { tracks = new List<Track>(); takes.Clear(); dir = null; filling = true; title.Text = ""; filling = false; back = Fresh(true); voice = Fresh(false); strings = null; Strum(); mix.Seek(0); start = 0; see.All = true; Rows(); }
        void Song1() { if (dir != null) return; string n = title.Text.Trim(); if (n.Length == 0) { n = "Песня " + DateTime.Now.ToString("yyyy-MM-dd HH-mm"); filling = true; title.Text = n; filling = false; } dir = SongStore.Make(n); set.Song = dir; Later(); }
        void Save()
        {
            soon.Stop(); if (!dirty) return; dirty = false; if (loading) { dirty = true; return; }
            try { if (dir != null) SongStore.Save(dir, title.Text.Trim(), tracks, loaded); set.Save(); } catch (Exception ex) { Say("Не сохранилось: " + ex.Message); }
        }
        async Task Reload()
        {
            if (dir == null || !tracks.Any(t => t.Clips.Count > 0)) { loaded = set.Rate; mix.Set(tracks); return; } dirty = true; Save(); await Read1(dir, "Пересчитываю песню под " + Hz(set.Rate) + "…", false);
        }
        async void Open(string d) { if (rec != null || loading) return; mix.Playing = false; dirty |= dir != null; Save(); await Read1(d, "Открываю песню…", true); }
        async Task Read1(string d, string say, bool first)
        {
            loading = true; Buttons(); Say(say); int r = set.Rate, q = set.Quality; string name = ""; var lost = new List<string>(); List<Track> l = null; string bad = null; try { l = await Task.Run(() => SongStore.Open(d, r, q, out name, lost)); } catch (Exception ex) { bad = ex.Message; }
            loading = false; if (gone) return; if (bad != null) { loaded = set.Rate; if (!first) Blank(); Say("Песня не открылась: " + bad); Buttons(); return; }
            dir = d; loaded = r; tracks = l; takes.Clear(); if (!tracks.Any(Music)) Fresh(true); if (!tracks.Any(Voc)) Fresh(false); strings = tracks.LastOrDefault(t => t.Guitar); Strum(); back = tracks.First(t => Music(t)); voice = tracks.LastOrDefault(Voc); filling = true; title.Text = name; filling = false; set.Song = d; if (first) { mix.Seek(0); start = 0; see.All = true; } mix.Set(tracks); Rows(); dirty = true; soon.Start(); Buttons();
            Say(lost.Count > 0 ? "Не нашла файлы: " + string.Join(", ", lost.Take(4)) : !on && !opening && card != null && card.Error != null ? card.Error : "Песня открыта");
        }
        ContextMenu DropDown(Button at) { var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; return m; }
        void Item1(ContextMenu m, string s, Action a, bool can = true) { var i = new MenuItem { Header = s.Replace("_", "__"), IsEnabled = can }; i.Click += delegate { try { a(); } catch (Exception ex) { Say("Не получилось: " + ex.Message); } }; m.Items.Add(i); }
        void Songs()
        {
            if (rec != null || loading) return; var m = DropDown(songs); Item1(m, "Новая песня", delegate { mix.Playing = false; dirty |= dir != null; Save(); set.Song = ""; Blank(); Later(); Say("Новая песня"); }); if (dir != null) Item1(m, "Открыть папку этой песни", delegate { Actions.Start(dir, ""); });
            try { foreach (var s in SongStore.List().Take(15)) { string d = s.Key; Item1(m, (d == dir ? "● " : "") + s.Value, delegate { Open(d); }, d != dir); } } catch (Exception ex) { Say("Список песен не прочитался: " + ex.Message); } m.IsOpen = true;
        }
        void Export() { if (rec != null || loading) return; if (mix.Length == 0) { Say("В песне пока ничего нет"); return; } var m = DropDown(keep); Item1(m, "В mp3", delegate { Export1(".mp3", false); }); Item1(m, "В wav, без потери качества", delegate { Export1(".wav", false); }); Item1(m, "В общую память, чтобы открыть на телефоне", delegate { Export1(".mp3", true); }); m.IsOpen = true; }
        async void Export1(string ext, bool memory)
        {
            Song1(); string n = SongStore.Clean(title.Text, "Песня"), to = SongStore.Free(dir, n + ext); Mixer m = mix; int r = loaded; keep.IsEnabled = false; Say("Свожу песню…");
            try
            {
                for (int i = 0; i < 100 && plugs.Any(p => p.Wanted && !p.Ready && p.Error == null); i++) await Task.Delay(100); // плагины ещё запускаются
                await Task.Run(delegate { string tmp = Path.Combine(Path.GetDirectoryName(to), Guid.NewGuid().ToString("N") + ext); try { var next = m.Song(); if (ext == ".mp3") Media.Mp3(tmp, r, next); else using (var w = new WavWriter(tmp, r, 2, 24)) { var b = new float[16384]; int k; while ((k = next(b)) > 0) w.Add(b, k); } if (memory) MemoryStore.AddSound(n, tmp); else File.Move(tmp, to); } finally { if (File.Exists(tmp)) File.Delete(tmp); } });
                Say(memory ? "Песня в общей памяти" : "Готово: " + Path.GetFileName(to) + ". Лежит в папке песни: «Песни», «Открыть папку»");
            }
            catch (Exception ex) { Say("Не сохранилось: " + ex.Message); }
            keep.IsEnabled = true;
        }

        // ---- музыка ----
        void Pick(Track t) { if (rec != null || loading) return; var d = new Microsoft.Win32.OpenFileDialog { Title = "Какую музыку добавить", Filter = "Музыка|*.mp3;*.wav;*.m4a;*.flac;*.wma;*.aac;*.mp4|Все файлы|*.*", Multiselect = t == null }; if (d.ShowDialog(this) == true) Import(d.FileNames, t); }
        async void Import(IEnumerable<string> files, Track into)
        {
            if (rec != null || loading) return; loading = true; Buttons(); string bad = "";
            foreach (string f in files.ToList())
            {
                string name = Path.GetFileName(f), copy = null; Say("Читаю " + name + "…"); int r = loaded, q = set.Quality;
                try
                {
                    Song1(); string at = SongStore.Free(dir, name); copy = at; Clip c = await Task.Run(() => { File.Copy(f, at); File.SetAttributes(at, FileAttributes.Normal); return SongStore.Clip(Path.GetDirectoryName(at), Path.GetFileName(at), 0, r, q); }); copy = null; if (gone) return;
                    Track t = into ?? tracks.FirstOrDefault(x => Music(x) && x.Clips.Count == 0) ?? Fresh(true); if (into != null && into.Clips.Count > 0) c = new Clip { File = c.File, Data = c.Data, Peaks = c.Peaks, Start = mix.Pos }; t.Clips.Add(c); mix.Set(tracks); Rows();
                }
                catch (Exception ex) { bad = name + ": " + ex.Message; if (copy != null) try { File.Delete(copy); } catch (IOException) { } }
            }
            loading = false; Touch(); Buttons(); Say(bad.Length > 0 ? "Не добавилось. " + bad : "Музыка добавлена. Нажмите «Запись», потом «Играть» и пойте");
        }
        void Sources(Button at)
        {
            if (rec != null) return; var m = DropDown(at); List<SoundSource> l; try { l = Tap.List(); } catch (Exception ex) { Say("Список программ не получен: " + ex.Message); return; }
            foreach (SoundSource s in l) { SoundSource x = s; Item1(m, s.Name, delegate { Listen1(x); }); } if (l.Count == 1) Item1(m, "Включите звук в браузере, и он появится здесь отдельно", delegate { }, false); if (tap != null) Item1(m, "Выключить", delegate { Mute1(); }); m.IsOpen = true;
        }
        void Listen1(SoundSource s)
        {
            Mute1(); var e = new Elastic(set.Rate); try { tap = new Tap(s.Pid, set.Rate, e); } catch (Exception ex) { Say("Звук не подключился: " + ex.Message); return; }
            flow = e; source = s; mix.Stream = e; flowName.Text = s.Name; flowBar.Visibility = Visibility.Visible; if (back == null || back.Clips.Count > 0) back = tracks.FirstOrDefault(t => Music(t) && t.Clips.Count == 0) ?? Fresh(true); Named1(back, s.Name); Rows();
            // Если Windows играет в эту же карту, музыка и так слышна в тех же наушниках.
            var d = driver.SelectedItem as AsioDriver; string card1 = d == null ? "" : d.Name.Split(' ')[0], play1 = ""; try { play1 = Tap.Speakers(); } catch (Exception) { } hearFlow.IsChecked = !(card1.Length > 3 && play1.IndexOf(card1, StringComparison.OrdinalIgnoreCase) >= 0); Levels(); Say("Звук «" + s.Name + "» подключён. Нажмите «Запись» и «Играть», потом включите музыку: она запишется на дорожку «" + back.Name + "»");
        }
        // Дорожка называется по источнику звука, пока человек не назвал её сам.
        readonly Dictionary<Track, string> auto1 = new Dictionary<Track, string>();
        void Named1(Track t, string source)
        {
            string was; if (t == null || t.Clips.Count > 0 || !Regex.IsMatch(t.Name ?? "", @"^(Инструментал( \d+)?)?$") && !(auto1.TryGetValue(t, out was) && was == t.Name)) return; string b = Regex.Replace(source ?? "", @"\s+", " ").Trim(); if (b.Length == 0) return; if (b.Length > 34) b = b.Substring(0, 34).Trim(); string n = b; for (int i = 2; tracks.Any(x => x != t && x.Name == n); i++) n = b + " " + i; if (t.Name != n) { t.Name = n; Touch(); } auto1[t] = n;
        }
        void Mute1() { mix.Stream = null; Tap t = tap; tap = null; source = null; flow = null; if (t != null) t.Dispose(); flowBar.Visibility = Visibility.Collapsed; if (t != null && !gone) Rows(); }

        // ---- играть и записывать ----
        public void Seek(double sec) { if (rec != null) return; long to = (long)(Math.Max(0, sec) * loaded); start = to; mix.Seek(to); Line(to); }
        void Play()
        {
            if (rec == null && mix.Loop != null) drums.Quiet();             if (rec != null) { Finish(); return; } if (loading) return; if (!on) { Power(); return; } if (ready && !mix.Playing) { Record(true, PadKit.Phoned); return; } if (mix.Playing) { mix.Playing = false; mix.Seek(start); Buttons(); return; }
            if (mix.Length == 0) { Say("Пока нечего играть: добавьте музыку или запишите голос"); return; } if (mix.Pos >= mix.Length) { start = 0; mix.Seek(0); } else start = mix.Pos; bool e = mix.Ended; mix.Playing = true; Buttons();
        }
        // Гитара: отдельный вход карты и своя дорожка.
        void Strum() { if (set.Guitar && strings == null) { strings = new Track { Name = "Гитара", Guitar = true }; for (int i = 2; tracks.Any(x => x.Name == strings.Name); i++) strings.Name = "Гитара " + i; tracks.Add(strings); mix.Set(tracks); } }
        void Guitar(bool yes)
        {
            if (rec != null || loading) { guitar.IsChecked = set.Guitar; return; } if (yes && card != null && card.Error == null && card.Ins.Length < 2) { guitar.IsChecked = false; Say("У этого драйвера только один вход, гитару подключить некуда"); return; }
            set.Guitar = yes; if (yes) { if (set.In < 0) set.In = 0; if (set.GuitarIn < 0 || set.GuitarIn == set.In) set.GuitarIn = set.In == 1 ? 0 : 1; strings = strings ?? tracks.LastOrDefault(t => t.Guitar); Strum(); } Rows(); Touch(); Power();
        }
        // Кнопка «Запись» только взводит: сама запись начинается вместе с «Играть». Если песня уже играет, то сразу.
        void Arm() { if (rec != null) { Finish(); return; } if (loading) return; if (mix.Playing) { Record(true, PadKit.Phoned); return; } ready = !ready; Buttons(); if (!on) Power(); Say(ready ? "Запись взведена. Нажмите «Играть», и она начнётся с белой линии" : "Запись отменена"); }
        // ---- телефон: драм-пады, пуск и стоп ----
        class PadSet { public string Mark = ""; public List<Pad> L = new List<Pad>(); } volatile PadSet pads = new PadSet(); volatile bool circle;
        Track Beat2 { get { return grid ? drums.Track : tracks.LastOrDefault(t => t.Beat != null && !t.Draft); } }
        // Пады повторяют звуки открытой партии. Сэмплы читаются в фоне.
        void Pads2()
        {
            circle = grid; Track t = Beat2; if (t != null && Tones.Tune(t.Beat)) t = tracks.LastOrDefault(x => x.Beat != null && !Tones.Tune(x.Beat)); /* на падах барабаны, а не ноты мелодии */ var l = PadKit.Of(t == null ? null : t.Beat); string m = dir + "|" + loaded + "|" + string.Join("|", l.Select(p => p.Name + "/" + p.Sample + "/" + p.Tone + "/" + p.L + "/" + p.R)); if (pads.Mark == m) return; pads = new PadSet { Mark = m, L = l };
            var box = new SampleBox(dir, loaded, set.Quality); Task.Run(delegate { foreach (Pad p in l) try { p.D = box.Get(p.Sample, p.Tone); } catch (Exception) { } });
        }
        // Удар приходит из потока связи. ago: сколько миллисекунд назад палец коснулся пада.
        public void Hit(int n, float force, double ago, bool write)
        {
            Mixer m = mix; StudioCard.Info c = card; var l = pads.L; if (!on || c == null || n < 0 || n >= l.Count) return; m.Box.Put(l[n], force); if (!write) return; long late = (long)(ago * loaded / 1000) + c.OutLag; // человек играл под то, что в этот миг слышал
            LoopSound q = m.Loop; if (circle && q != null) { double at = m.Around - late / (double)q.D[0].Length; Dispatcher.BeginInvoke(new Action(delegate { if (grid && drums.Track != null && !Tones.Tune(drums.Track.Beat)) drums.Live(n, PadKit.Digit(force), at - Math.Floor(at)); })); return; }
            Session s = m.Rec; if (s == null || !s.Pads || s.At < 0) return; lock (s.Hits) if (s.Hits.Count < 20000) s.Hits.Add(new Hit { At = Math.Max(s.At, m.Pos - late), Pad = l[n], Force = force });
        }
        public string Ready() { if (loading || opening) return ""; if (on) return null; if (card != null && card.Error != null && card.Error == status.Text) { string e = card.Error; Power(); return e; } Power(); return opening ? "" : status.Text; }
        // Открыта сетка: рисунок идёт по кругу и удары ложатся в шаги. С микрофоном или с дорожками: обычная запись песни.
        public string Start1(bool mic, bool pads, bool keys = false) { if (rec != null || mix.Playing || mix.Loop != null) return null; if (grid && !mic) { drums.Circle(); return null; } if (mic || pads || keys) { Record(mic, pads, keys); return rec == null ? status.Text : null; } Play(); return mix.Playing ? null : status.Text; }
        public void Stop1() { if (rec != null) Finish(); else if (mix.Loop != null) drums.Quiet(); else if (mix.Playing) Play(); }
        public Dictionary<string, object> Tell()
        {
            Pads2(); Session s = rec; int hits = 0; if (s != null) lock (s.Hits) hits = s.Hits.Count; bool round = mix.Loop != null;
            return new Dictionary<string, object> { { "open", true }, { "on", on }, { "playing", mix.Playing || round }, { "rec", s != null }, { "voice", s != null && s.Voice != null }, { "mic", card != null && card.Ins.Length > 0 }, { "grid", grid && s == null ? drums.Called1 : "" }, { "pos", mix.Pos / (double)loaded }, { "length", mix.Length / (double)loaded }, { "name", title.Text.Trim() }, { "say", status.Text }, { "undo", grid && s == null ? drums.Can : s == null && takes.Count > 0 }, { "hits", hits }, { "pads", pads.L.Select(p => new Dictionary<string, object> { { "name", p.Name }, { "kind", p.Kind } }).ToList() } };
        }
        public void Undo1() { if (grid) drums.Undo(); else Undo(); }
        void Record(bool mic = true, bool pads = false, bool keys = false)
        {
            if (rec != null) { Finish(); return; } if (loading) return; if (!on) { Power(); return; } if (grid && mix.Loop != null) drums.Quiet(); // сетка остаётся открытой
            Track v = mic && card.Ins.Length > 0 && voice != null && tracks.Contains(voice) ? voice : null, b = tap != null && back != null && tracks.Contains(back) ? back : null, q = set.Guitar && mix.GuitarAt >= 0 && strings != null && tracks.Contains(strings) ? strings : null; if (v == null && b == null && q == null && !pads && !keys) { Say("Отметьте кружком дорожку, на которую писать"); return; }
            if (mic && v == null && (pads || keys)) Say(card.Ins.Length == 0 ? "Микрофон не найден" : "Отметьте кружком дорожку для голоса"); var s = new Session { VoiceTrack = v, BackTrack = b, StringsTrack = q, Pads = pads, Keys = keys, Calm = mix.QuietLag }; s.Lag = card.InLag + card.OutLag + set.Shift * loaded / 1000; s.BackLag = hearFlow.IsChecked == true ? 0 : s.Lag;
            try { Song1(); if (v != null) s.Voice = new Taker(SongStore.Free(dir, SongStore.Clean(v.Name, "Вокал") + DateTime.Now.ToString(" HH-mm-ss") + ".wav"), loaded, mix.StereoMic ? 2 : 1); if (b != null) s.Back = new Taker(SongStore.Free(dir, SongStore.Clean(b.Name, "Инструментал") + DateTime.Now.ToString(" HH-mm-ss") + ".wav"), loaded, 2); if (q != null) s.Strings = new Taker(SongStore.Free(dir, SongStore.Clean(q.Name, "Гитара") + DateTime.Now.ToString(" HH-mm-ss") + ".wav"), loaded, 1); }
            catch (Exception ex) { if (s.Voice != null) s.Voice.Finish(); if (s.Back != null) s.Back.Finish(); Say("Запись не началась: " + ex.Message); return; }
            if (!mix.Playing) start = mix.Pos; rec = s; pumping = true; pump = new Thread(delegate() { while (pumping) { Thread.Sleep(60); if (s.Voice != null) s.Voice.Drain(); if (s.Back != null) s.Back.Drain(); if (s.Strings != null) s.Strings.Drain(); } }) { IsBackground = true, Name = "Запись" }; pump.Start();
            bool e = mix.Ended; ready = false; mix.Rec = s; mix.Playing = true; Buttons(); Say("Идёт запись на " + string.Join(" и ", new[] { v, q, b }.Where(x => x != null).Select(x => "«" + x.Name + "»").Concat(pads ? new[] { "дорожку драм-падов" } : new string[0]).Concat(keys ? new[] { "дорожку клавиш" } : new string[0])) + ". Остановить: та же кнопка, пробел или Esc");
        }
        void Finish()
        {
            Session s = rec; if (s == null) return; mix.Rec = null; mix.Playing = false; long was = Interlocked.Read(ref mix.Turns); for (int i = 0; i < 150 && Interlocked.Read(ref mix.Turns) < was + 2; i++) Thread.Sleep(2); // драйвер должен дописать начатое
            pumping = false; pump.Join(3000); rec = null; string bad = null; bool lost = false; int n = 0;
            foreach (var x in new[] { new { K = s.Voice, T = s.VoiceTrack, L = s.Lag + s.Calm }, new { K = s.Strings, T = s.StringsTrack, L = s.Lag }, new { K = s.Back, T = s.BackTrack, L = s.BackLag } })
            {
                if (x.K == null) continue; float[][] d = x.K.Finish(); lost |= x.K.Lost; bad = bad ?? x.K.Error; if (d == null || s.At < 0) { try { File.Delete(x.K.Path1); } catch (IOException) { } continue; }
                var c = new Clip { File = Path.GetFileName(x.K.Path1), Start = s.At - x.L, Data = d, Peaks = NeoRing.Clip.Measure(d) }; x.T.Clips.Add(c); takes.Add(c); n++;
            }
            if (s.Hits.Count > 0) try
                {
                    Pads1(s); Clip c = PadKit.Mix(s.Hits, s.DrumTrack, loaded); if (c == null) throw new InvalidOperationException("звуки падов не загрузились"); string f = SongStore.Free(dir, SongStore.Clean(s.DrumTrack.Name, PadKit.Track1) + DateTime.Now.ToString(" HH-mm-ss") + ".wav"); using (var w = new WavWriter(f, loaded, 2, 32)) { int k = c.Length; var x = new float[k * 2]; for (int i = 0; i < k; i++) { x[i * 2] = c.Data[0][i]; x[i * 2 + 1] = c.Data[1][i]; } w.Add(x, k * 2); }
                    c.File = Path.GetFileName(f); PadKit.Midi(Path.ChangeExtension(f, ".mid"), s.Hits, loaded); s.DrumTrack.Clips.Add(c); takes.Add(c); n++;
                }
                catch (Exception ex) { bad = bad ?? ex.Message; }
            if (s.Notes.Count > 0) try { n += Notes1(s); } catch (Exception ex) { bad = bad ?? ex.Message; }
            mix.Set(tracks); mix.Seek(start); Rows(); Touch(); Buttons(); Say(bad != null ? "Запись не вся сохранилась на диск: " + bad : lost ? "Записано, но компьютер не успевал и часть звука пропала. Увеличьте буфер в настройках" : n > 0 ? "Записано. Нажмите «Играть», чтобы послушать" : "Ничего не записалось"); if (gone || !IsVisible) Save();
        }
        void Pads1(Session s) { if (s.DrumTrack != null) return; Track t = tracks.FirstOrDefault(x => x.Drums); if (t == null) { t = new Track { Backing = true, Drums = true, Name = PadKit.Track1 }; tracks.Add(t); mix.Set(tracks); } s.DrumTrack = t; } // отдельная дорожка: здесь удары лежат как сыграны, а не по шагам
        void Remove1(Track t, IEnumerable<Clip> l) { foreach (Clip c in l.ToList()) { t.Clips.Remove(c); takes.Remove(c); SongStore.Remove(dir, c.File); } mix.Set(tracks); Rows(); Touch(); }
        void Undo() { if (rec != null || loading) return; Clip c = takes.LastOrDefault(); Track t = c == null ? null : tracks.FirstOrDefault(x => x.Clips.Contains(c)); if (t == null) { Say("После открытия песни записей ещё не было. Любую запись можно убрать правой кнопкой мыши"); return; } try { Remove1(t, new[] { c }); Say("Запись убрана в папку «Удалённые» этой песни"); } catch (Exception ex) { Say("Не убралось: " + ex.Message); } Buttons(); }

        // ---- дорожки на экране ----
        void Buttons()
        {
            // Запись не перестраивает окно: кнопка просто зажата и горит красным, остальное на вид прежнее, только не нажимается.
            bool r = rec != null, can = !loading; drop1.Content = marks.Count == 1 ? "Удалить сэмпл" : marks.Count > 1 ? "Удалить сэмплы: " + marks.Count : chosen.Count == 1 ? "Удалить дорожку" : "Удалить дорожки: " + chosen.Count; drop1.Visibility = clear1.Visibility = chosen.Count + marks.Count > 0 ? Visibility.Visible : Visibility.Collapsed; bring.Visibility = cut != null && cut.Rate == loaded && cut.Dir == dir ? Visibility.Visible : Visibility.Collapsed; foreach (Button b in new[] { drop1, clear1, bring }) { b.IsEnabled = can; b.IsHitTestVisible = !r; } play.Content = mix.Playing ? "■ Стоп" : "▶ Играть"; if (r || ready) take.Background = Hot; else take.ClearValue(BackgroundProperty); AutomationProperties.SetItemStatus(take, r ? "Идёт запись" : ready ? "Нажата, ждёт «Играть»" : ""); undo.IsEnabled = can && takes.Count > 0; title.IsReadOnly = r; title.Focusable = !r;
            foreach (UIElement e in new UIElement[] { guitar, play, take, setup, title, songs, keep, addVoice, addDrums, drums, addFile, addFlow, flowOff, rows }) e.IsEnabled = can; foreach (UIElement e in new UIElement[] { guitar, undo, setup, title, songs, keep, addVoice, addDrums, drums, addFile, addFlow, flowOff }) e.IsHitTestVisible = !r;
        }
        static Button Tiny(string s, string tip, bool lit) { var b = new Button { Content = s, Width = 28, Height = 26, Padding = new Thickness(0), FontSize = 12, Margin = new Thickness(0, 0, 4, 0), ToolTip = tip, Focusable = false, VerticalAlignment = VerticalAlignment.Center }; if (lit) { b.Background = Red; b.Foreground = Brushes.White; } AutomationProperties.SetName(b, tip); return b; }
        void Rows()
        {
            if (gone) return; rows.Children.Clear(); meters.Clear(); lamps.Clear(); chosen.RemoveWhere(x => x.Draft || !tracks.Contains(x)); marks.RemoveWhere(x => !tracks.Any(t => t.Clips.Contains(x))); if (picked != null && !marks.Contains(picked)) picked = marks.FirstOrDefault(); foreach (Track t in tracks) if (!t.Draft) rows.Children.Add(Row(t)); if (dress != null && !tracks.Contains(dress.T)) dress.Close(); Plugs(); VstName(vstVoc, voice, "голос"); VstName(vstGtr, strings, "гитару"); OwnName(ownVoc, voice, "голос"); OwnName(ownGtr, strings, "гитару"); if (rack != null) { if (!tracks.Contains(rack.T)) rack.Close(); else rack.Again(); } Fit(); Buttons(); if (!grid) return;
            Track same = tracks.FirstOrDefault(t => t.Beat != null && t.Id == drums.Track.Id); if (same == null) Back(); else if (same != drums.Track) drums.Show(same); // песню перечитали, а сетка открыта
        }
        // ---- плагины VST3 ----
        readonly Button vstVoc = Btn("VST"), vstGtr = Btn("VST"), ownVoc = Btn("Плагины"), ownGtr = Btn("Плагины");
        static bool Sung(Track t) { return t != null && !t.Backing && !t.Drums && t.Beat == null; } // голос или гитара
        static void VstName(Button b, Track t, string what)
        {
            bool ill = t != null && t.Fx.All.Any(p => p.Error != null); b.Content = ill ? "⚠ VST" : "VST"; b.ToolTip = t == null || !t.Fx.Any ? "Поставить плагины на " + what : Listed(t);
            if (t != null && !ill && t.Fx.All.Any(p => !p.Row.Off)) { b.Background = Red; b.Foreground = Brushes.White; } else { b.ClearValue(BackgroundProperty); b.ClearValue(ForegroundProperty); } AutomationProperties.SetName(b, "VST, " + what);
        }
        static string Listed(Track t) { return "Плагины по порядку: " + string.Join(" → ", t.Fx.All.Select(p => p.Row.Name + (p.Error != null ? " (не работает)" : p.Row.Off ? " (выключен)" : ""))); }
        ChainWindow chain;
        // Список плагинов дорожки сверху вниз, в том порядке, в каком через них идёт звук. Одно окно на студию.
        void Vst(Track t)
        {
            if (rec != null || loading) return; if (chain != null) { if (chain.T == t) { chain.Activate(); return; } chain.Close(); } Action changed = delegate { if (gone || !tracks.Contains(t)) return; Rows(); Touch(); };
            var w = chain = new ChainWindow(t, delegate { Plug1(t); }, p => { if (p.Error == null) p.Say("show"); }, p => { plugs.Remove(p); p.Stop(); Say("Запускаю плагин снова"); Rows(); }, changed) { Owner = this }; w.Closed += delegate { if (chain == w) chain = null; }; w.Show();
        }
        void Chained() { if (chain == null) return; if (!tracks.Contains(chain.T)) chain.Close(); else chain.Again(); }
        Button Vst1(Track t) { var b = Tiny("VST", t.Fx.Any ? Listed(t) : "Плагины этой дорожки", t.Fx.All.Any(p => p.Error == null && !p.Row.Off)); b.Width = 36; b.Click += delegate { Vst(t); }; return b; }
        readonly HashSet<Plug> plugs = new HashSet<Plug>();
        // Работают плагины только тех дорожек, что есть в открытой песне.
        void Plugs()
        {
            var need = gone ? new List<Plug>() : tracks.SelectMany(t => t.Fx.All).ToList(); foreach (Plug p in plugs.Where(p => !need.Contains(p)).ToList()) { plugs.Remove(p); p.Stop(); }
            foreach (Plug p in need) { if (plugs.Contains(p) && p.Rate == loaded) continue; plugs.Add(p); Plug me = p; string was = p.Row.State; p.Changed = q => Dispatcher.BeginInvoke(new Action(delegate { if (gone || !plugs.Contains(me)) return; if (me.Row.State != was) { was = me.Row.State; Touch(); } Chained(); if (me.Error != null) Say("Плагин «" + me.Row.Name + "»: " + me.Error); else if (me.Size == "нет") Say("У плагина «" + me.Row.Name + "» нет своего окна"); })); p.Broke = q => Dispatcher.BeginInvoke(new Action(delegate { if (gone || !plugs.Contains(me)) return; Rows(); Say("Плагин «" + me.Row.Name + "»: " + me.Error + ". Дорожка играет без него. Запустить снова: кнопка «VST»"); })); try { p.Start(loaded); } catch (Exception ex) { p.Error = ex.Message; } if (p.Error != null) Say("Плагин «" + p.Row.Name + "»: " + p.Error); } Chained();
        }
        void Plug1(Track t) { new PlugWindow(t.Name, x => { if (gone || !tracks.Contains(t)) return; if (t.Fx.All.Length >= Chain.Most) { Say("На одной дорожке может быть до " + Chain.Most + " плагинов"); return; } var one = new Plug(new PlugRow { File = x.File, Id = x.Id, Name = x.Name }); t.Fx.All = t.Fx.All.Concat(new[] { one }).ToArray(); Rows(); Touch(); if (one.Error == null) { Say("Плагин «" + x.Name + "» на дорожке «" + t.Name + "». Он слышен, когда песня играет"); one.Say("show"); } }) { Owner = this }.Show(); }
        DressWindow dress;
        // Своя обработка: эквалайзер, компрессор, эхо и остальное. Одно окно на студию, для той дорожки, где нажали.
        void Dress1(Track t)
        {
            if (dress != null) { if (dress.T == t) { dress.Activate(); return; } dress.Close(); } if (t.Dress == null) t.Dress = new Dress(); bool had = t.Dress.Any();
            var w = dress = new DressWindow(t, delegate { if (gone || !tracks.Contains(t)) return; mix.Set(tracks); Touch(); if (t.Dress.Any() != had) { had = !had; Rows(); } }, delegate { if (gone || !tracks.Contains(t)) return; Vst(t); }) { Owner = this }; w.Closed += delegate { if (dress == w) dress = null; }; w.Show();
        }
        // Встроенные плагины: дилей, реверб и другие. Одно окно на студию.
        RackWindow rack;
        void Own(Track t)
        {
            if (rec != null || loading) return; if (rack != null) { if (rack.T == t) { rack.Activate(); return; } rack.Close(); } string had = OwnLine(t);
            var w = rack = new RackWindow(t, () => loaded, delegate { if (gone || !tracks.Contains(t)) return; mix.Set(tracks); Touch(); string s = OwnLine(t); if (s != had) { had = s; Rows(); } }, delegate { if (gone || !tracks.Contains(t)) return; Vst(t); }) { Owner = this }; w.Closed += delegate { if (rack == w) rack = null; }; w.Show();
        }
        static string OwnLine(Track t) { return string.Join(" → ", t.Own.All.Select(s => s.Fx.Title + (s.Off ? " (выключен)" : ""))); }
        static void OwnName(Button b, Track t, string what) { b.ToolTip = t == null || !t.Own.Any ? "Поставить встроенные плагины на " + what + ": дилей, реверб, эквалайзер и другие" : "Плагины по порядку: " + OwnLine(t); if (t != null && t.Own.Works) { b.Background = Red; b.Foreground = Brushes.White; } else { b.ClearValue(BackgroundProperty); b.ClearValue(ForegroundProperty); } AutomationProperties.SetName(b, "Плагины, " + what); }
        Button Own1(Track t) { var b = Tiny("П", "Плагины по порядку: " + OwnLine(t), t.Own.Works); b.Width = 26; b.Click += delegate { Own(t); }; return b; }
        void PlugMenu(ContextMenu m, Track t)
        {
            Item1(m, t.Dress != null && t.Dress.Any() ? "● Обработка звука…" : "Обработка звука…", delegate { Dress1(t); });
            PlugItems(m, t);
        }
        void PlugItems(ContextMenu m, Track t)
        {
            Item1(m, t.Own.Any ? "● Плагины…" : "Плагины…", delegate { Own(t); });
            Item1(m, t.Fx.Any ? "● VST…" : "VST…", delegate { Vst(t); });
        }
        static bool Worn(Track t) { return t.Fx.Any || t.Dress != null && t.Dress.Any(); }
        Button Fx1(Track t) { if (t.Dress != null && t.Dress.Any()) { var c = Tiny("fx", "Обработка звука этой дорожки", t.Dress.On); c.Click += delegate { Dress1(t); }; return c; } return Vst1(t); }
        // ---- высота, выделение и удаление дорожек ----
        class Cut { public string Dir; public int Rate; public Track Voice, Strings, Back; public List<KeyValuePair<int, Track>> All = new List<KeyValuePair<int, Track>>(); public List<KeyValuePair<Track, Clip>> Clips = new List<KeyValuePair<Track, Clip>>(); public Dictionary<string, string> Files = new Dictionary<string, string>(); } // удалённое в последний раз; Files: имя записи и где она теперь лежит
        readonly HashSet<Track> chosen = new HashSet<Track>(); Cut cut; Slider high1; bool pulling; readonly Button drop1 = Btn("Удалить дорожку"), clear1 = Btn("Снять выделение"), bring = Btn("Вернуть удалённое");
        void Heights(double h) { set.Lane = Math.Round(Math.Max(Least1, Math.Min(Most1, h))); foreach (DockPanel p in rows.Children) p.Height = set.Lane; Later(); }
        // ---- выделенные сэмплы: двигаются и удаляются вместе. Дорожки и сэмплы сразу не выделяются, чтобы Delete был понятен ----
        readonly HashSet<Clip> marks = new HashSet<Clip>(); Clip hauled; long drift;
        void None() { chosen.Clear(); marks.Clear(); picked = null; }
        void Awake() { if (Keyboard.FocusedElement is TextBox && IsKeyboardFocusWithin) Focus(); } // иначе Delete достанется названию
        void Choose(Clip c)
        {
            Awake(); bool more = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0; if (c == null) { if (more || marks.Count + chosen.Count == 0) return; None(); }
            else { chosen.Clear(); if (more) { if (!marks.Remove(c)) { marks.Add(c); picked = c; } else if (picked == c) picked = marks.FirstOrDefault(); } else { if (marks.Contains(c) && picked == c) return; if (!marks.Contains(c)) marks.Clear(); marks.Add(c); picked = c; } }
            Lamps(); Draw(); Buttons();
        }
        void Only(Clip c) { if (c == null || marks.Count < 2 || !marks.Contains(c)) return; marks.Clear(); marks.Add(c); picked = c; Draw(); Buttons(); }
        IEnumerable<Clip> Band(Clip c) { return marks.Contains(c) ? marks.ToList() : new List<Clip> { c }; }
        long Haul(Clip c, long by) { if (c != null) foreach (Clip x in Band(c)) by = Math.Max(by, Math.Min(x.Start, 0) - x.Start); hauled = c; drift = c == null ? 0 : by; Draw(); return by; }
        long Off(Clip c) { return hauled != null && (c == hauled || marks.Contains(hauled) && marks.Contains(c)) ? drift : 0; }
        void Move1(Clip c, long to)
        {
            long by = to - c.Start; foreach (Clip x in Band(c))
            {
                Track t = tracks.FirstOrDefault(q => q.Clips.Contains(x)); if (t == null) continue; var n = new Clip { File = x.File, Data = x.Data, Peaks = x.Peaks, Start = x.Start + by }; t.Clips[t.Clips.IndexOf(x)] = n; if (picked == x) picked = n; if (marks.Remove(x)) marks.Add(n);
                if (t.Beat != null) t.Beat.At = (n.Start + BeatSound.Lead) / (double)loaded; int k = takes.IndexOf(x); if (k >= 0) takes[k] = n;
            }
            mix.Set(tracks); Touch(); Fit();
        }
        // Delete и кнопка: выделенные сэмплы или дорожки. Драм-партия на дорожке одна, поэтому уходит вместе с дорожкой.
        void Wipe()
        {
            if (marks.Count == 0) { Drop1(tracks.Where(chosen.Contains).ToList()); return; } Drop1(tracks.Where(t => t.Beat != null && t.Clips.Any(marks.Contains)).ToList(), marks.ToList());
        }
        // ---- выделение рамкой: по названиям обводят дорожки, правее обводят сэмплы. С Shift рамку можно начать и с сэмпла ----
        readonly Dictionary<Track, Action<bool>> lamps = new Dictionary<Track, Action<bool>>(); readonly Canvas netArea = new Canvas { IsHitTestVisible = false }; HashSet<Track> had1; HashSet<Clip> had2; Action tap1; Point net0; bool netOn; DispatcherTimer netRun;
        readonly Border net = new Border { Visibility = Visibility.Collapsed, BorderThickness = new Thickness(1.2), CornerRadius = new CornerRadius(3), BorderBrush = NeoWindow.Cyan, Background = new SolidColorBrush(Hue.Argb(0x22, 0x22, 0xE6, 0xFF)) };
        void Nets(ScrollViewer s)
        {
            s.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; Net(e, delegate { if (rec != null || loading || (Keyboard.Modifiers & ModifierKeys.Control) != 0) return; Choose(null); }); };
            s.MouseMove += delegate(object o, MouseEventArgs e) { if (had1 != null && s.IsMouseCaptured) NetTo(e.GetPosition(netArea)); }; s.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { if (had1 == null) return; e.Handled = true; NetEnd(true); }; s.LostMouseCapture += delegate { NetEnd(false); };
            netRun = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) }; netRun.Tick += delegate { if (!netOn) { netRun.Stop(); return; } double y = Mouse.GetPosition(s).Y, by = y < 14 ? y - 14 : y > s.ViewportHeight - 14 ? y - s.ViewportHeight + 14 : 0; if (by == 0 || s.ScrollableHeight <= 0) return; s.ScrollToVerticalOffset(s.VerticalOffset + Math.Max(-14, Math.Min(14, by / 2))); s.UpdateLayout(); NetTo(Mouse.GetPosition(netArea)); };
        }
        void Net(MouseEventArgs e, Action tap) { Net(e.GetPosition(netArea), tap); tracks1.CaptureMouse(); }
        void Net(Point p, Action tap) { NetEnd(false); Awake(); had2 = new HashSet<Clip>(marks); net0 = p; tap1 = tap; had1 = new HashSet<Track>(chosen); }
        void NetTo(Point p)
        {
            if (had1 == null || rec != null || loading) return; if (!netOn) { if (Math.Abs(p.X - net0.X) < 5 && Math.Abs(p.Y - net0.Y) < 5) return; netOn = true; net.Visibility = Visibility.Visible; netRun.Start(); }
            p = new Point(Math.Max(0, Math.Min(netArea.ActualWidth, p.X)), Math.Max(0, Math.Min(netArea.ActualHeight, p.Y))); var r = new Rect(net0, p); Canvas.SetLeft(net, r.X); Canvas.SetTop(net, r.Y); net.Width = r.Width; net.Height = r.Height;
            bool names = net0.X < Side, more = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0; None(); if (more && names) chosen.UnionWith(had1); if (more && !names) marks.UnionWith(had2); double y = 0, w = over.ActualWidth; int i = 0;
            foreach (Track t in tracks) { if (t.Draft || i >= rows.Children.Count) continue; double h = ((FrameworkElement)rows.Children[i++]).ActualHeight; if (r.Bottom >= y && r.Top <= y + h) { if (names) chosen.Add(t); else foreach (Clip c in t.Clips) if (Side + see.X(c.Start / (double)loaded, w) <= r.Right && Side + see.X(c.End / (double)loaded, w) >= r.Left) marks.Add(c); } y += h + 4; } picked = marks.FirstOrDefault(); Lamps(); if (!names) Draw();
        }
        void Lamps() { foreach (var x in lamps) x.Value(chosen.Contains(x.Key)); }
        // done: кнопку отпустили сами. Иначе мышь забрало другое окно, и выделение остаётся прежним.
        void NetEnd(bool done)
        {
            if (had1 == null) return; HashSet<Track> was = had1; Action tap = tap1; bool drew = netOn; had1 = null; tap1 = null; netOn = false; net.Visibility = Visibility.Collapsed; if (netRun != null) netRun.Stop(); if (tracks1.IsMouseCaptured) tracks1.ReleaseMouseCapture();
            if (!drew) { if (done) tap(); return; } if (!done) { None(); chosen.UnionWith(was); marks.UnionWith(had2); picked = marks.FirstOrDefault(); Draw(); } Lamps(); Buttons(); if (done && marks.Count > 0) Say((marks.Count == 1 ? "Выделен 1 сэмпл" : "Выделено сэмплов: " + marks.Count) + ". Двигайте их вместе или нажмите Delete"); else if (done && chosen.Count > 0) Say(chosen.Count == 1 ? "Выделена 1 дорожка" : "Выделено дорожек: " + chosen.Count);
        }
        // Слева у каждой дорожки: полоска выделения, ручки и нижний край, за который меняют высоту.
        DockPanel Whole(Track t, FrameworkElement left, LaneView v)
        {
            bool lit = chosen.Contains(t); var mark = new Border { Width = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 2, 6, 3), Background = lit ? NeoWindow.Cyan : Calm }; AutomationProperties.SetName(mark, "Выделить дорожку " + t.Name); DockPanel.SetDock(mark, Dock.Left);
            var d = new DockPanel(); d.Children.Add(mark); left.Width = double.NaN; d.Children.Add(left); var g = new Grid { Width = Side, Background = lit ? new SolidColorBrush(Hue.Argb(0x26, 0x22, 0xE6, 0xFF)) : Brushes.Transparent, ToolTip = "Щёлкните, чтобы выделить дорожку, или обведите несколько рамкой", Cursor = Cursors.Hand }; g.Children.Add(d);
            g.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; Net(e, delegate { if (rec != null || loading) return; marks.Clear(); picked = null; if (!chosen.Remove(t)) chosen.Add(t); Rows(); }); };
            var edge = new Border { Height = 5, VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent, Cursor = Cursors.SizeNS, ToolTip = "Потяните, чтобы изменить высоту дорожек" }; g.Children.Add(edge);
            var p = new DockPanel { Height = set.Lane, Margin = new Thickness(0, 0, 10, 4) }; DockPanel.SetDock(g, Dock.Left); p.Children.Add(g); if (t.Mute) v.Opacity = .4; p.Children.Add(v); lamps[t] = delegate(bool q) { mark.Background = q ? NeoWindow.Cyan : Calm; g.Background = q ? new SolidColorBrush(Hue.Argb(0x26, 0x22, 0xE6, 0xFF)) : Brushes.Transparent; };
            edge.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; pulling = edge.CaptureMouse(); }; edge.MouseMove += delegate(object o, MouseEventArgs e) { if (pulling && edge.IsMouseCaptured) high1.Value = e.GetPosition(rows).Y / (rows.Children.IndexOf(p) + 1) - 4; };
            edge.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; edge.ReleaseMouseCapture(); }; edge.LostMouseCapture += delegate { if (!pulling) return; pulling = false; Dispatcher.BeginInvoke(new Action(Rows)); }; return p;
        }
        void Drop1(List<Track> l, List<Clip> some = null)
        {
            if (rec != null || loading || l.Count == 0 && (some == null || some.Count == 0)) return; if (l.Any(t => t.Beat != null && !t.Beat.Empty) && !NeoWindow.Confirm(this, (l.Count == 1 ? "Удалить дорожку «" + l[0].Name + "»?" : "Удалить дорожки: " + l.Count + "?") + " Вернуть драм-партию можно, только пока открыта эта песня.", "Удалить")) return; if (rec != null || loading) return;
            var c = new Cut { Dir = dir, Rate = loaded, Voice = voice, Strings = strings, Back = back }; string bad = null; foreach (Track t in l) { int i = tracks.IndexOf(t); if (i >= 0) c.All.Add(new KeyValuePair<int, Track>(i, t)); } foreach (Track t in l) tracks.Remove(t); int gone1 = 0;
            if (some != null) foreach (Clip k in some) { Track t = tracks.FirstOrDefault(x => x.Clips.Contains(k)); if (t == null) continue; c.Clips.Add(new KeyValuePair<Track, Clip>(t, k)); t.Clips.Remove(k); gone1++; }
            foreach (Track t in l.Concat(c.Clips.Select(x => new Track { Clips = { x.Value } }))) foreach (Clip k in t.Clips) { takes.Remove(k); if (t.Beat != null || dir == null || k.File == null || c.Files.ContainsKey(k.File) || tracks.Any(x => x.Beat == null && x.Clips.Any(y => y.File == k.File))) continue; try { string to = SongStore.Remove(dir, k.File); if (to != null) c.Files[k.File] = to; } catch (Exception ex) { bad = ex.Message; } }
            if (l.Contains(voice)) voice = tracks.LastOrDefault(Voc); if (l.Contains(strings)) strings = tracks.LastOrDefault(x => x.Guitar); if (l.Contains(back)) back = tracks.FirstOrDefault(Music); if (picked != null && l.Any(t => t.Clips.Contains(picked))) picked = null; cut = c; mix.Set(tracks); Rows(); Touch();
            Say((gone1 == 1 ? "Сэмпл удалён" : gone1 > 1 ? "Удалено сэмплов: " + gone1 : "") + (gone1 > 0 && l.Count > 0 ? ", " : "") + (l.Count == 0 ? "" : l.Count == 1 ? (gone1 > 0 ? "дорожка с драм-партией тоже" : "Дорожка удалена") : (gone1 > 0 ? "дорожек: " : "Удалено дорожек: ") + l.Count) + (bad != null ? ", но файл записи остался в папке песни: " + bad : c.Files.Count > 0 ? ", записи лежат в папке «Удалённые» этой песни" : "") + ". Если случайно, нажмите «Вернуть удалённое»");
        }
        void Bring()
        {
            Cut c = cut; if (c == null || rec != null || loading || c.Rate != loaded || c.Dir != dir) return; string bad = null;
            foreach (var f in c.Files) try { string to = Path.Combine(dir, f.Key); if (!File.Exists(to)) File.Move(f.Value, to); string m = Path.ChangeExtension(f.Value, ".mid"); if (f.Key.EndsWith(".wav") && File.Exists(m) && !File.Exists(Path.ChangeExtension(to, ".mid"))) File.Move(m, Path.ChangeExtension(to, ".mid")); } catch (Exception ex) { bad = ex.Message; }
            if (bad != null) { Say("Не вернулось: " + bad); return; } cut = null; foreach (var x in c.All.OrderBy(x => x.Key)) tracks.Insert(Math.Min(x.Key, tracks.Count), x.Value); foreach (var x in c.Clips) { Track t = tracks.Contains(x.Key) ? x.Key : tracks.FirstOrDefault(q => q.Id == x.Key.Id); if (t != null && !t.Clips.Contains(x.Value)) t.Clips.Add(x.Value); } voice = c.Voice; strings = c.Strings; back = c.Back; mix.Set(tracks); Rows(); Touch(); Say(c.Clips.Count == 1 ? "Сэмпл вернулся" : c.Clips.Count > 1 ? "Сэмплы вернулись" : c.All.Count == 1 ? "Дорожка вернулась" : "Дорожки вернулись");
        }
        // Громкость и сторона в меню: на низкой дорожке для ползунков нет места.
        void Knobs(ContextMenu m, Track t)
        {
            foreach (bool v in new[] { true, false }) { bool loud = v; var s = new Slider { Minimum = loud ? 0 : -1, Maximum = loud ? 1.5 : 1, Value = loud ? t.Volume : t.Pan, Width = 110, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(s, loud ? "Громкость дорожки" : "Левее или правее"); s.ValueChanged += delegate { if (loud) t.Volume = s.Value; else t.Pan = s.Value; Touch(); }; s.PreviewMouseDoubleClick += delegate(object o, MouseButtonEventArgs e) { s.Value = loud ? 1 : 0; e.Handled = true; }; var p = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(new TextBlock { Text = loud ? "Громкость" : "Лево, право", Width = 90, VerticalAlignment = VerticalAlignment.Center }); p.Children.Add(s); m.Items.Add(new MenuItem { Header = p, StaysOpenOnClick = true }); }
        }
        // ---- ударные ----
        static bool Music(Track t) { return t.Backing && t.Beat == null && !t.Drums; } static bool Voc(Track t) { return !t.Backing && !t.Guitar; }
        void Drums()
        {
            if (rec != null || loading) return; try { Song1(); } catch (Exception ex) { Say("Песня не создалась: " + ex.Message); return; } Track had = tracks.FirstOrDefault(x => x.Draft); if (had != null) { Grid1(had); if (!had.Beat.Empty) Say("Продолжаем драм-партию, которую вы ещё не сохранили"); return; } string n = "Драм-партия"; for (int i = 2; tracks.Any(x => x.Name == n); i++) n = "Драм-партия " + i; var t = new Track { Name = n, Backing = true, Draft = true, Beat = NeoRing.Beat.Start() }; tracks.Add(t); mix.Set(tracks); Rows(); Touch(); Grid1(t); Say("Перетащите сэмплы из списка или нажмите «Бит с ИИ». Когда понравится, нажмите «Сохранить»");
        }
        void Grid1(Track t)
        {
            if (rec != null || loading) return; try { Song1(); } catch (Exception ex) { Say("Песня не создалась: " + ex.Message); return; } grid = true; mix.Playing = false; Buttons(); NoSetup(); foreach (UIElement e in whole) e.Visibility = Visibility.Collapsed; var rest = tracks.Where(x => x.Beat == null).ToList(); drums.Need = rest.Count == 0 ? 0 : rest.Max(x => x.End) / (double)loaded; drums.Show(t);
        }
        Mixer IStudio.Mix { get { return mix; } } string IStudio.Song { get { return dir; } } int IStudio.Rate { get { return loaded; } } StudioSet IStudio.Set { get { return set; } } void IStudio.Say(string s) { Say(s); } void IStudio.Later() { Touch(); } ContextMenu IStudio.Menu(Button at) { return DropDown(at); }
        bool IStudio.Ready() { if (rec != null || loading) return false; if (!on) { Power(); return false; } return true; }
        void IStudio.Changed(Track t, Clip c) { if (!tracks.Contains(t) || t.Beat == null) return; bool was = t.Clips.Any(marks.Contains); foreach (Clip x in t.Clips) marks.Remove(x); if (was && c != null) marks.Add(c); if (picked != null && !marks.Contains(picked)) picked = marks.FirstOrDefault(); t.Clips.Clear(); if (c != null) t.Clips.Add(c); mix.Set(tracks); Touch(); Fit(); }
        void IStudio.Back() { Track t = drums.Track; Back(); if (t != null && t.Draft && !t.Beat.Empty) Say("Драм-партия не сохранена, поэтому среди дорожек её нет. Вернуться к ней: «＋ Драм-партия»"); }
        void IStudio.Keep(Track t) { t.Draft = false; mix.Set(tracks); Touch(); Rows(); Say("Драм-партия сохранена, она появилась среди дорожек"); }
        void Back() { if (!grid) return; grid = false; drums.Hide(); foreach (UIElement e in whole) e.Visibility = Visibility.Visible; foreach (UIElement e in lanes) e.Visibility = set.Bare ? Visibility.Collapsed : Visibility.Visible; Rows(); Snug(); }
        // Без дорожек: остаются только поля микрофона и гитары, а окно становится ниже. Песня при этом играет и пишется как обычно.
        ScrollViewer tracks1;
        // ---- окно меньше, чем нужно: всё содержимое уменьшается целиком ----
        const double Wide1 = 1000, High1 = 640, Tiny1 = .4; bool shrinking; static double Net1(double v) { return v - 2 * NeoFrame.Pad; }
        void Whole1()
        {
            if (shrinking || mini) return; double z = set.Zoom; if (set.Whole) { z = Math.Min(z, Net1(ActualWidth) / Net1(Wide1)); if (!set.Bare) z = Math.Min(z, Net1(ActualHeight) / Net1(High1)); z = Math.Max(Tiny1, z); }
            if (Math.Abs(z - Zoomed) > .003) { shrinking = true; try { SetZoom(z); } finally { shrinking = false; } }
        }
        void Whole2(bool yes) { if (set.Whole == yes) return; set.Whole = yes; Whole1(); Least(); if (Width < MinWidth) Width = MinWidth; if (Height < MinHeight) Height = MinHeight; UpdateLayout(); Whole1(); Snug(); Keep1(); }
        static double Least1W { get { return 2 * NeoFrame.Pad + Net1(Wide1) * Tiny1; } } static double Least1H { get { return 2 * NeoFrame.Pad + Net1(High1) * Tiny1; } }
        double Low { get { return set.Whole ? Least1H : Math.Min(Big(slim ? 780 : 460), SystemParameters.WorkArea.Height); } }
        // ---- размер и форма окна ----
        bool mini; double miniW, miniH; Button strip1, shape1; Meter miniMeter; UIElement bar1; Popup sizes; Scheme ink1; Slider scale1; bool fixing; Size grip0;
        void Shapes()
        {
            PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (!mini && (e.Key == Key.D0 || e.Key == Key.NumPad0) && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Page2(1, null); } };
            strip1 = Tool("\uE70E", "Свернуть в полоску"); shape1 = Tool("\uE9A6", "Размер и форма окна"); strip1.Click += delegate { Mini(!mini); }; shape1.Click += delegate { Sizes(); };
            Corner(z => { Scale1(z); }, delegate { Keep1(); Arrange(); }); SourceInitialized += delegate { System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle).AddHook(Sized); };
        }
        // Край окна потянули и отпустили: размер запоминается. Если окно только перенесли, он прежний.
        IntPtr Sized(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) { if (m == 0x231) grip0 = new Size(ActualWidth, ActualHeight); else if (m == 0x232 && (Math.Abs(grip0.Width - ActualWidth) > 1 || Math.Abs(grip0.Height - ActualHeight) > 1)) Keep1(); return IntPtr.Zero; }
        void Keep1() { if (!set.Whole) set.Zoom = Zoomed; Func<double, double> real = v => 2 * NeoFrame.Pad + Net1(v) / set.Zoom; if (!mini) { set.Wide = real(Width); if (!set.Bare) set.High = real(Height); } Later(); }
        void Least() { MinWidth = !mini && set.Whole ? Least1W : Math.Min(Big(mini ? 430 : 720), SystemParameters.WorkArea.Width); MinHeight = mini ? Big(158) : set.Bare ? (set.Whole ? 120 : Big(200)) : Low; }
        // ---- Ctrl и колёсико: содержимое крупнее или мельче, как страница в браузере, а окно остаётся прежним ----
        internal const double Least2 = .5, Most2 = 2.5; ScrollViewer page1; const double Leaf = 900;
        // Ширина содержимого при масштабе страницы. Уже Leaf не бывает: тогда появляется прокрутка.
        double Paper(double window) { double v = Plain(window); return set.Page == 1 ? v : Math.Max(Math.Min(v, set.Whole ? Leaf : 720), 2 * NeoFrame.Pad + Net1(v) / set.Page); }
        void Paged()
        {
            if (page1 == null || page1.ActualWidth < 1) return; double z = set.Page, w = page1.ActualWidth, h = page1.ActualHeight; var now = Body1.LayoutTransform as ScaleTransform; if (now == null || now.ScaleX != z) Body1.LayoutTransform = z == 1 ? null : new ScaleTransform(z, z);
            double least = Net1(set.Whole ? Leaf : 720) - 60, tallest = slim ? 620 : 470; bool x = z > 1 && w / z < Math.Min(w, least), y = z > 1 && !set.Bare && h / z < Math.Min(h, tallest); Body1.Width = x ? Math.Min(w, least) : double.NaN; Body1.Height = y ? Math.Min(h, tallest) : double.NaN;
            page1.HorizontalScrollBarVisibility = x ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled; page1.VerticalScrollBarVisibility = y ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        }
        // at: место под мышью, оно остаётся под мышью.
        void Page2(double z, Point? at)
        {
            z = Math.Max(Least2, Math.Min(Most2, Math.Round(z, 2))); double was = set.Page; if (z == was) { Shown(z); Soon1(); return; } Point p = at ?? new Point(); double x = (page1.HorizontalOffset + p.X) / was, y = (page1.VerticalOffset + p.Y) / was; set.Page = z; bool now = Paper(ActualWidth) < 860; if (now != slim) { slim = now; drums.Slim(now); lay(now); }
            Paged(); UpdateLayout(); page1.ScrollToHorizontalOffset(x * z - p.X); page1.ScrollToVerticalOffset(y * z - p.Y); Shown(z); Soon1(); Snug(); Fit(); Later();
        }
        // Над дорожками саму песню растягивают Alt и колёсико, а Ctrl везде меняет масштаб.
        protected override bool Scalable { get { return false; } }
        protected override bool Wheeled(MouseWheelEventArgs e) { if (!mini) { Page2(Turned(set.Page, e.Delta), e.GetPosition(page1)); return true; } Scale1(Turned(set.Whole ? set.Zoom : Zoomed, e.Delta)); Shown(set.Whole ? set.Zoom : Zoomed); Keep1(); Soon1(); return true; }
        void Scale1(double z)
        {
            z = Math.Max(.5, Math.Min(1.5, Math.Round(z, 2))); double was = set.Whole ? set.Zoom : Zoomed; if (was == z) return; Unfull(); if (set.Whole && !mini) { Wider(z, was); return; } double w = Plain(Width), h = Plain(Height), t = tall > 0 ? Plain(tall) : 0, mw = Plain(miniW), mh = Plain(miniH);
            // Крупнее экрана не делаем: при таком масштабе часть окна не поместилась бы.
            if (z > was) { double p = 2 * NeoFrame.Pad; z = Math.Max(was, Math.Min(z, Math.Floor(100 * Math.Min((SystemParameters.WorkArea.Width - p) / (w - p), (SystemParameters.WorkArea.Height - p) / (h - p))) / 100)); }
            MinWidth = MinHeight = 0; SetZoom(z); if (t > 0) tall = Big(t); if (mini) { miniW = Big(mw); miniH = Big(mh); } Least(); Size1(Big(w), Big(h)); Snug(); if (scale1 != null) { fixing = true; scale1.Value = z; fixing = false; }
        }
        // Окно растёт вместе с масштабом, а мельче содержимое станет само, если окно потом уменьшить.
        void Wider(double z, double was)
        {
            double k = z / was; Rect a = SystemParameters.WorkArea; if (k > 1) k = Math.Max(1, Math.Min(k, Math.Min(Net1(a.Width) / Net1(Width), Net1(a.Height) / Net1(Height)))); set.Zoom = Math.Round(was * k, 2); k = set.Zoom / was; if (tall > 0) tall = 2 * NeoFrame.Pad + Net1(tall) * k; Least(); shrinking = true; try { SetZoom(Math.Max(Tiny1, Zoomed * k)); } finally { shrinking = false; }
            Size1(2 * NeoFrame.Pad + Net1(Width) * k, 2 * NeoFrame.Pad + Net1(Height) * k); UpdateLayout(); Whole1(); Snug(); if (scale1 != null) { fixing = true; scale1.Value = set.Zoom; fixing = false; }
        }
        void Shape(double w, double h)
        {
            if (mini) Mini(false); Unfull(); if (set.Bare) Bare(false); Rect a = SystemParameters.WorkArea; Func<double, double> big = v => 2 * NeoFrame.Pad + Net1(v) * set.Zoom; Size1(Math.Min(big(w), a.Width), Math.Min(big(h), a.Height)); UpdateLayout(); Keep1(); Arrange();
        }
        void Sizes()
        {
            if (sizes != null && ink1 != Hue.Now) { sizes.IsOpen = false; sizes = null; } // программу перекрасили
            if (sizes == null)
            {
                ink1 = Hue.Now;                 scale1 = new Slider { Minimum = .5, Maximum = 1.5, Value = Zoomed, Width = 190, SmallChange = .05, LargeChange = .1, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(scale1, "Масштаб окна"); var num = new TextBlock { Text = Per(Zoomed), Foreground = Brushes.White, MinWidth = 46, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                scale1.ValueChanged += delegate { num.Text = Per(scale1.Value); if (!fixing) { Scale1(scale1.Value); num.Text = Per(set.Whole ? set.Zoom : Zoomed); Keep1(); } };
                var usual = Btn("100%"); usual.Height = 28; usual.Margin = new Thickness(6, 0, 0, 0); usual.Click += delegate { scale1.Value = 1; };
                var one = new StackPanel { Orientation = Orientation.Horizontal }; one.Children.Add(scale1); one.Children.Add(num); one.Children.Add(usual); var two = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                Action<string, double, double, Action> add = (n, w, h, go) => { var pic = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1.6), BorderBrush = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; var g = new Grid { Height = 34 }; g.Children.Add(pic); var s = new StackPanel(); s.Children.Add(g); s.Children.Add(new TextBlock { Text = n, FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }); var b = new Button { Content = s, Height = 62, Width = 80, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 0), Focusable = false }; AutomationProperties.SetName(b, n); b.Click += delegate { sizes.IsOpen = false; go(); }; two.Children.Add(b); };
                add("Широкое", 38, 22, delegate { Shape(1240, 700); }); add("Обычное", 32, 24, delegate { Shape(1000, 660); }); add("Высокое", 20, 30, delegate { Shape(720, 980); }); add("Полоска", 38, 8, delegate { Mini(true); });
                var three = new StackPanel(); foreach (bool w0 in new[] { true, false }) { bool w = w0; var r1 = new RadioButton { Content = w ? "Уменьшать всё целиком" : "Переставлять и прятать лишнее", Foreground = Brushes.White, FontSize = 13, Margin = new Thickness(0, 4, 0, 0), GroupName = "StudioSmall", IsChecked = set.Whole == w, Focusable = false }; r1.Checked += delegate { Whole2(w); }; three.Children.Add(r1); }
                var all = new StackPanel(); all.Children.Add(new TextBlock { Text = "Масштаб", FontSize = 13, Foreground = Dim, Margin = new Thickness(0, 0, 0, 4) }); all.Children.Add(one); all.Children.Add(new TextBlock { Text = "Форма", FontSize = 13, Foreground = Dim, Margin = new Thickness(0, 10, 0, 0) }); all.Children.Add(two); all.Children.Add(new TextBlock { Text = "Если окно маленькое", FontSize = 13, Foreground = Dim, Margin = new Thickness(0, 10, 0, 0) }); all.Children.Add(three);
                sizes = new Popup { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom, PlacementTarget = shape1, Child = new Border { Child = all, Padding = new Thickness(16, 12, 10, 14), CornerRadius = NeoWindow.Round, Background = new SolidColorBrush(Hue.Rgb(0x0B, 0x1A, 0x26)) } }; ((Border)sizes.Child).Resources.MergedDictionaries.Add(Settings.Skin()); TextElement.SetFontFamily(all, FontFamily);
            }
            fixing = true; scale1.Value = set.Whole ? set.Zoom : Zoomed; fixing = false; sizes.IsOpen = !sizes.IsOpen;
        }
        // Полоска: только «Играть», «Запись», время и уровень микрофона. Звук, запись и песня продолжаются.
        void Mini(bool yes)
        {
            if (yes == mini) return; Unfull(); NoSetup();
            if (yes)
            {
                if (bar1 == null)
                {
                    var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (Button b in new[] { play, take }) { Button from = b; var x = Btn(""); x.MinWidth = 104; x.Foreground = Brushes.White; foreach (DependencyProperty d in from == take ? new[] { ContentControl.ContentProperty, Control.BackgroundProperty, UIElement.IsEnabledProperty } : new[] { ContentControl.ContentProperty, UIElement.IsEnabledProperty }) x.SetBinding(d, new System.Windows.Data.Binding(d.Name) { Source = from }); x.Click += delegate { if (from == play) Play(); else Arm(); }; p.Children.Add(x); }
                    var t = new TextBlock { FontSize = 18, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 8), MinWidth = 104 }; t.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Text") { Source = clock }); p.Children.Add(t); miniMeter = new Meter { Width = 56, Height = 8, Margin = new Thickness(0, 0, 0, 8), ToolTip = "Микрофон" }; p.Children.Add(miniMeter); bar1 = p;
                }
                miniW = Width; miniH = Height; mini = true; Body = bar1; Least(); Size1(Big(500), Big(158)); ResizeMode = ResizeMode.CanMinimize;
            }
            else { mini = false; ResizeMode = ResizeMode.CanResize; Body = page1; MinWidth = MinHeight = 0; Size1(miniW, miniH); Least(); Snug(); Fit(); }
            GrowShown(!yes); strip1.Content = yes ? "\uE70D" : "\uE70E"; strip1.ToolTip = yes ? "Развернуть окно" : "Свернуть в полоску"; AutomationProperties.SetName(strip1, (string)strip1.ToolTip); UpdateLayout(); Arrange();
        }
        void Bare(bool yes)
        {
            if (yes && tall == 0) tall = Height; set.Bare = yes; fold.Content = yes ? "Показать дорожки" : "Скрыть дорожки"; fold.ToolTip = yes ? "Вернуть дорожки на экран" : "Оставить на экране только микрофон и гитару"; foreach (UIElement e in lanes) e.Visibility = yes ? Visibility.Collapsed : Visibility.Visible; lay(slim);
            if (yes) Snug(); else { MinHeight = Low; if (tall > 0) Height = Math.Max(tall, Low); tall = 0; Fit(); }
        }
        void Snug()
        {
            if (!set.Bare || grid || mini || !IsLoaded) return; Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { if (!set.Bare || grid || gone || mini || WindowState != WindowState.Normal) return; MinHeight = Big(200); var p = (FrameworkElement)Body1; p.Measure(new Size(p.ActualWidth * set.Page, double.PositiveInfinity)); double h = ActualHeight + (p.DesiredSize.Height - p.ActualHeight * set.Page) * Zoomed; p.InvalidateMeasure(); if (Math.Abs(h - ActualHeight) > 1) Height = h; }));
        }
        // Динамик: слышно ли дорожку, когда песня играет.
        Button Quiet1(Track t) { var b = Tiny(t.Mute ? "\uE74F" : "\uE767", t.Mute ? "Дорожка выключена. Нажмите, чтобы снова её слышать" : "Не слышать эту дорожку при прослушивании", t.Mute); b.FontFamily = Icons; b.Click += delegate { t.Mute = !t.Mute; Touch(); Rows(); Say(t.Mute ? "Дорожка «" + t.Name + "» выключена: её не слышно, и в готовую песню она не попадёт" : "Дорожка «" + t.Name + "» снова слышна"); }; return b; }
        FrameworkElement Row(Track t)
        {
            if (t.Beat != null) return DrumRow(t); bool armed = t.Guitar ? set.Guitar && t == strings : t.Backing ? tap != null && t == back : t == voice; var arm = Tiny("●", t.Guitar ? "Писать гитару сюда" : t.Backing ? "Писать сюда звук браузера или программы" : "Писать голос сюда", armed); arm.FontSize = 15; if (armed) { arm.Background = Hot; arm.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = ((SolidColorBrush)Hot).Color, BlurRadius = 14, ShadowDepth = 0, Opacity = .95 }; } else arm.Foreground = Hot; arm.Click += delegate { if (rec != null) return; if (t.Guitar) { if (!set.Guitar) { strings = t; guitar.IsChecked = true; Guitar(true); return; } strings = strings == t ? null : t; } else if (t.Backing) { if (tap == null) { back = t; Sources(arm); return; } back = back == t ? null : t; if (back != null && source != null) Named1(back, source.Name); } else voice = voice == t ? null : t; Rows(); };
            if (t.Drums) arm.Visibility = Visibility.Hidden; // на неё пишет телефон
            var name = new TextBox { Text = t.Name, Height = 28, FontSize = 13, MaxLength = 40, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(0, 0, 4, 0) }; AutomationProperties.SetName(name, "Название дорожки"); name.ToolTip = t.Name; name.TextChanged += delegate { t.Name = name.Text; name.ToolTip = t.Name; Touch(); }; var more = Tiny("⋯", "Что сделать с дорожкой", false); more.Margin = new Thickness(0); more.Click += delegate { More(t, more); };
            return Row(t, arm, name, more);
        }
        FrameworkElement DrumRow(Track t)
        {
            var open = Tiny("▦", "Открыть сетку ударных", true); open.Click += delegate { Grid1(t); }; var name = new TextBox { Text = t.Name, Height = 28, FontSize = 13, MaxLength = 40, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(0, 0, 4, 0) }; AutomationProperties.SetName(name, "Название дорожки"); name.TextChanged += delegate { t.Name = name.Text; Touch(); }; var more = Tiny("⋯", "Что сделать с дорожкой", false); more.Margin = new Thickness(0);
            more.Click += delegate { if (rec != null) return; var m = DropDown(more); Item1(m, "Открыть драм-партию", delegate { Grid1(t); }); PlugMenu(m, t); Item1(m, t.Solo ? "● Слушать только её" : "Слушать только её", delegate { t.Solo = !t.Solo; Touch(); Rows(); }); Item1(m, "Поставить в начало песни", delegate { t.Beat.At = 0; foreach (Clip c in t.Clips) c.Start = -BeatSound.Lead; mix.Set(tracks); Rows(); Touch(); }); Item1(m, "Удалить дорожку", delegate { Drop1(new List<Track> { t }); }); m.IsOpen = true; };
            // Вся партия одной строкой. Её громкость лежит в самой сетке.
            open.ToolTip = "Открыть драм-партию"; var off = Quiet1(t);
            var left = new DockPanel { Width = Side - 10, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(open, Dock.Left); left.Children.Add(open); foreach (FrameworkElement e in new FrameworkElement[] { more, off }) { DockPanel.SetDock(e, Dock.Right); left.Children.Add(e); } if (Worn(t)) { var fx = Fx1(t); DockPanel.SetDock(fx, Dock.Right); left.Children.Add(fx); } left.Children.Add(name); return Whole(t, left, Lane1(t));
        }
        double air1, air2, air3; // громкость микрофона, гитары и потока для меток на дорожках
        string Air(Track t) { if (!on || t.Beat != null || t.Drums) return null; if (t.Guitar) return set.Guitar && t == strings ? "гитара" : null; if (t.Backing) return tap != null && t == back ? (source == null ? "программа" : source.Name) : null; return t == voice && card != null && card.Ins.Length > 0 ? "микрофон" : null; }
        LaneView Lane1(Track t)
        {
            LaneView v = new LaneView(t, see, loaded) { Live = () => rec, Go = Seek, Net = Net, Lit = marks.Contains, Off = Off, Drag = Haul, Pick = Choose, Only = Only, Moved = Move1, Air = () => Air(t), Level = () => t.Guitar ? air2 : t.Backing ? air3 : air1 }; v.Menu = c => { if (t.Beat == null) ClipMenu(t, c, v); else Grid1(t); }; return v;
        }
        FrameworkElement Row(Track t, Button arm, TextBox name, Button more)
        {
            var one = new DockPanel { Margin = new Thickness(0, 0, 10, 0) }; DockPanel.SetDock(arm, Dock.Left); DockPanel.SetDock(more, Dock.Right); one.Children.Add(arm); one.Children.Add(more); if (Sung(t) && (t.Fx.Any || !t.Own.Any)) { var vst = Vst1(t); DockPanel.SetDock(vst, Dock.Right); one.Children.Add(vst); } if (t.Own.Any) { var o1 = Own1(t); DockPanel.SetDock(o1, Dock.Right); one.Children.Add(o1); } if (Sung(t) ? t.Dress != null && t.Dress.Any() : Worn(t)) { var fx = Fx1(t); DockPanel.SetDock(fx, Dock.Right); one.Children.Add(fx); } one.Children.Add(name);
            LaneView v = Lane1(t); bool low = set.Lane < 66;
            var off = Quiet1(t); var solo = Tiny("S", "Слушать только эту дорожку", t.Solo); solo.Click += delegate { t.Solo = !t.Solo; Touch(); Rows(); };
            var loud = new Slider { Minimum = 0, Maximum = 1.5, Value = t.Volume, Width = 82, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Громкость " + Per(t.Volume) + ". Двойной щелчок: 100%" }; AutomationProperties.SetName(loud, "Громкость дорожки"); loud.ValueChanged += delegate { t.Volume = loud.Value; loud.ToolTip = "Громкость " + Per(t.Volume) + ". Двойной щелчок: 100%"; Touch(); }; loud.PreviewMouseDoubleClick += delegate(object o, MouseButtonEventArgs e) { loud.Value = 1; e.Handled = true; };
            var side = new Slider { Minimum = -1, Maximum = 1, Value = t.Pan, Width = 50, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Левее или правее. Двойной щелчок: посередине" }; AutomationProperties.SetName(side, "Левее или правее"); side.ValueChanged += delegate { t.Pan = side.Value; Touch(); }; side.PreviewMouseDoubleClick += delegate(object o, MouseButtonEventArgs e) { side.Value = 0; e.Handled = true; };
            var two = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) }; foreach (UIElement e in low ? new UIElement[0] : new UIElement[] { off, solo, loud, side }) two.Children.Add(e); if (low) { foreach (Button b in new[] { off, solo }) { DockPanel.SetDock(b, Dock.Right); one.Children.Insert(2, b); } } var m = new Meter { Height = 4, Margin = new Thickness(0, 2, 10, 0) }; meters[t] = m;
            var left = new StackPanel { Width = Side, VerticalAlignment = VerticalAlignment.Center }; left.Children.Add(one); if (!low) left.Children.Add(two); left.Children.Add(m); return Whole(t, left, v);
        }
        void More(Track t, Button at)
        {
            if (rec != null) return; var m = DropDown(at); if (set.Lane < 66) Knobs(m, t); PlugMenu(m, t); Item1(m, "Добавить звук из файла…", delegate { Pick(t); }); Item1(m, "Убрать все записи с дорожки", delegate { Remove1(t, t.Clips); Say("Записи убраны в папку «Удалённые» этой песни"); }, t.Clips.Count > 0);
            Item1(m, "Удалить дорожку", delegate { Drop1(new List<Track> { t }); }); m.IsOpen = true;
        }
        void ClipMenu(Track t, Clip c, LaneView v)
        {
            if (rec != null) return; var m = new ContextMenu { PlacementTarget = v }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; foreach (int ms in new[] { -50, -10, 10, 50 }) { int k = ms; Item1(m, "На " + Math.Abs(ms) + " мс " + (ms < 0 ? "раньше" : "позже"), delegate { v.Moved(c, c.Start + k * loaded / 1000); }); }
            Item1(m, marks.Count > 1 && marks.Contains(c) ? "Удалить выделенные сэмплы: " + marks.Count : "Удалить этот сэмпл", delegate { if (marks.Contains(c)) Wipe(); else Drop1(new List<Track>(), new List<Clip> { c }); }); m.IsOpen = true;
        }
        void Zoom(double by, double? around) { double c = around ?? (mix.Pos / (double)loaded); if (c < see.From || c > see.From + see.Long) c = see.From + see.Long / 2; double k = (c - see.From) / see.Long, max = Full; see.Long = Math.Max(1, Math.Min(max, see.Long * by)); see.All = see.Long >= max; see.From = see.All ? 0 : Math.Max(0, c - k * see.Long); Draw(); }
        double Full { get { double end = Math.Max(mix.Length, rec != null || mix.Playing ? mix.Pos : 0) / (double)loaded; return end <= 28 ? 30 : Math.Ceiling(end * 1.05 / 10) * 10; } }
        void Fit() { if (see.All) { see.From = 0; see.Long = Full; } Draw(); }
        void Draw() { ruler.InvalidateVisual(); foreach (DockPanel p in rows.Children) p.Children[1].InvalidateVisual(); Line(); }
        void Line(long at = -1) { if (at < 0) at = mix.Pos; double x = see.X(at / (double)loaded, over.ActualWidth); head.Visibility = x >= -1 && x <= over.ActualWidth ? Visibility.Visible : Visibility.Collapsed; Canvas.SetLeft(head, x - 1); clock.Text = Ruler.Time(at / (double)loaded, true) + " / " + Ruler.Time(mix.Length / (double)loaded, false); }
        void Beat()
        {
            air1 = mix.MicPeak; air2 = mix.GuitarPeak; air3 = mix.StreamPeak; foreach (Plug q in plugs) if (q.Slow) { q.Error = "не успевает за звуком"; q.Stop(); Plug me = q; Dispatcher.BeginInvoke(new Action(delegate { Rows(); Say("Плагин «" + me.Row.Name + "» не успевает за звуком. Увеличьте буфер в настройках и запустите его снова: кнопка «VST»"); })); break; }
            if (!on) { foreach (Meter m in new[] { micMeter, outMeter, flowMeter, guitarMeter, micTwin, guitarTwin }) m.Put(0); return; } guitarMeter.Put(mix.GuitarPeak); guitarTwin.Put(mix.GuitarPeak); mix.GuitarPeak = 0; micMeter.Put(mix.MicPeak); micTwin.Put(mix.MicPeak); if (miniMeter != null) miniMeter.Put(mix.MicPeak); mix.MicPeak = 0; outMeter.Put(mix.OutPeak); outSeen = Math.Max(outSeen, mix.OutPeak); mix.OutPeak = 0; flowMeter.Put(mix.StreamPeak); mix.StreamPeak = 0; foreach (var x in meters) { x.Value.Put(x.Key.Peak); x.Key.Seen = Math.Max(x.Key.Seen, x.Key.Peak); x.Key.Peak = 0; }
            long n = Interlocked.Read(ref mix.Turns); if (n != turns) { turns = n; moved = DateTime.UtcNow; } else if ((DateTime.UtcNow - moved).TotalSeconds > 2 && !opening) { Finish(); mix.Playing = false; on = false; StudioCard.Close(false); Buttons(); Say("Звуковая карта перестала отвечать. Проверьте кабель и нажмите «Играть»"); return; }
            if (mix.Ended) { mix.Seek(start); Buttons(); } if (mix.Howl && set.Monitor) { set.Monitor = false; hear.IsChecked = false; Levels(); Say("Микрофон слышал наушники или колонки и начал свистеть, поэтому я выключила «Слышать себя». Наденьте наушники и включите снова"); }
            Tap t = tap; if (t != null && t.Error != null) { string e = t.Error; if (rec != null) Finish(); Mute1(); Say(e); } string f = StudioCard.Fault; if (f != null) { Finish(); on = false; StudioCard.Close(false); Buttons(); Say("Звук остановился: " + f); return; }
            if (mix.Playing) { double at = mix.Pos / (double)loaded; if (see.All) { double w = Full; if (w != see.Long) { see.Long = w; Draw(); } } else if (at > see.From + see.Long || at < see.From) { see.From = Math.Max(0, at - see.Long * .05); Draw(); } } Line();
            Session s = rec; if (s != null && s.DrumTrack == null && s.Hits.Count > 0) { Pads1(s); Rows(); } if (++turn % 3 == 0) foreach (DockPanel p in rows.Children) { var v = p.Children[1] as LaneView; if (s != null || v != null && v.Airy) p.Children[1].InvalidateVisual(); } if (s != null && (s.Voice != null && s.Voice.Error != null || s.Back != null && s.Back.Error != null || s.Strings != null && s.Strings.Error != null)) Finish(); if (s != null && mix.Pos > (long)loaded * Media.Longest) Finish();
        }
    }
}
