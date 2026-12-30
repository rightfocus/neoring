// Пианино: мелодия с клавиатуры компьютера, мышью или с телефона. Сохраняется в общую память обычным файлом WAV.
// Ноты лежат внутри того же файла, в своём куске «neoN», поэтому мелодию можно открыть и дополнить. Микрофон не нужен.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    class Tone { public int Key, At, Long; } // номер MIDI, начало и длительность в мс

    // Звук струны: основной тон и обертоны, высокие гаснут быстрее.
    class Synth
    {
        class Voice { public int Key; public double Age, Off = -1; public double[] X, Y, C, S; } // каждый обертон: точка, которая вращается и понемногу приближается к центру
        readonly int rate; readonly List<Voice> on = new List<Voice>(); readonly object gate = new object(); List<Tone> play; int next; double clock; // clock: сколько мс сыграно
        public Synth(int rate) { this.rate = rate; }
        public bool Playing { get { lock (gate) return play != null; } }
        public double Clock { get { lock (gate) return play == null ? -1 : clock; } }
        public void Play(List<Tone> l) { lock (gate) { Hush(); play = l.OrderBy(n => n.At).ToList(); next = 0; clock = 0; } }
        public void Stop() { lock (gate) { play = null; Hush(); } }
        void Hush() { foreach (Voice v in on) if (v.Off < 0) v.Off = v.Age; }
        public void Down(int key, double vel = .8) { lock (gate) Hit(key, -1, vel / .8); }
        public void Up(int key) { lock (gate) foreach (Voice v in on) if (v.Key == key && v.Off < 0) v.Off = v.Age; }
        void Hit(int key, double sec, double vel = 1)
        {
            foreach (Voice o in on) if (o.Key == key && (o.Off < 0 || o.Off > o.Age)) o.Off = o.Age; if (on.Count > 23) on.RemoveAt(0);
            double f = Pitch.Hz(key), life = 1.9 * Math.Pow(2, (60 - key) / 20.0); int n = 0; while (n < 8 && f * (n + 1) * 1.02 < rate * .45) n++;
            var v = new Voice { Key = key, X = new double[n], Y = new double[n], C = new double[n], S = new double[n], Off = sec };
            for (int i = 0; i < n; i++) { int h = i + 1; double w = 2 * Math.PI * f * h * Math.Sqrt(1 + .00035 * h * h) / rate, k = Math.Exp(-(1 + .55 * i) / life / rate); v.Y[i] = .26 * vel * Math.Pow(h, -1.35) * (h == 7 ? .4 : 1); v.C[i] = Math.Cos(w) * k; v.S[i] = Math.Sin(w) * k; } on.Add(v);
        }
        public void Mix(short[] to, int count)
        {
            lock (gate)
            {
                if (play != null) { double end = clock + count * 1000.0 / rate; while (next < play.Count && play[next].At < end) { Tone n = play[next++]; Hit(n.Key, Math.Max(.06, n.Long / 1000.0)); } clock = end; if (next >= play.Count && !on.Any(v => v.Off < 0 || v.Age < v.Off)) play = null; }
                for (int i = 0; i < count; i++)
                {
                    double s = 0;
                    foreach (Voice v in on)
                    {
                        double t = v.Age, e = t < .004 ? t / .004 : 1, q = 0; if (v.Off >= 0 && t > v.Off) e *= Math.Exp(-(t - v.Off) * 14); for (int k = 0; k < v.X.Length; k++) { double x = v.X[k], y = v.Y[k]; q += x; v.X[k] = x * v.C[k] + y * v.S[k]; v.Y[k] = y * v.C[k] - x * v.S[k]; } s += q * e; v.Age = t + 1.0 / rate;
                    }
                    to[i] = (short)(Math.Tanh(s * 1.1) * 30000);
                }
                on.RemoveAll(v => v.Off >= 0 && v.Age - v.Off > .5 || v.Age > 14);
            }
        }
        public bool Quiet { get { lock (gate) return play == null && on.Count == 0; } }
    }

    // Динамики, выбранные в Windows по умолчанию.
    class Speaker : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct FMT { public short tag, channels; public int rate, bytes; public short align, bits, extra; }
        [StructLayout(LayoutKind.Sequential)] struct HDR { public IntPtr data; public int length, recorded; public IntPtr user; public int flags, loops; public IntPtr next, reserved; }
        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int device, ref FMT f, IntPtr callback, IntPtr user, int flags);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);
        public const int Rate = 44100; const int Samples = 512, Count = 4; static readonly int Size = Marshal.SizeOf(typeof(HDR)); // около 46 мс запаса
        readonly IntPtr[] heads = new IntPtr[Count], blocks = new IntPtr[Count]; readonly AutoResetEvent ready = new AutoResetEvent(false); readonly Thread loop; readonly IntPtr h; volatile bool stop;
        public Speaker(Action<short[], int> fill) // fill кладёт столько пар «левый, правый»
        {
            var f = new FMT { tag = 1, channels = 2, rate = Rate, bytes = Rate * 4, align = 4, bits = 16 }; int r = waveOutOpen(out h, -1, ref f, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000);
            if (r != 0) { ready.Dispose(); throw new InvalidOperationException(r == 2 || r == 6 ? "Динамики не найдены: мелодию можно записать, но не слышно." : "Звук не включился: динамики заняты другой программой."); }
            for (int i = 0; i < Count; i++) { blocks[i] = Marshal.AllocHGlobal(Samples * 4); heads[i] = Marshal.AllocHGlobal(Size); Marshal.StructureToPtr(new HDR { data = blocks[i], length = Samples * 4 }, heads[i], false); waveOutPrepareHeader(h, heads[i], Size); }
            loop = new Thread(delegate()
            {
                var s = new short[Samples * 2]; int n = 0; bool first = true;
                while (!stop)
                {
                    for (int i = 0; i < Count && !stop; i++, n = (n + 1) % Count)
                    {
                        var hdr = (HDR)Marshal.PtrToStructure(heads[n], typeof(HDR)); if (!first && (hdr.flags & 1) == 0) break;
                        fill(s, Samples); Marshal.Copy(s, 0, blocks[n], Samples * 2); if (waveOutWrite(h, heads[n], Size) != 0) { stop = true; break; } // динамики отключили
                    }
                    first = false; ready.WaitOne(200);
                }
            }) { IsBackground = true, Priority = ThreadPriority.Highest }; loop.Start();
        }
        public bool Dead { get { return stop; } }
        bool gone;
        public void Dispose()
        {
            if (gone) return; gone = true; stop = true; ready.Set(); loop.Join(2000); waveOutReset(h); for (int i = 0; i < Count; i++) { waveOutUnprepareHeader(h, heads[i], Size); Marshal.FreeHGlobal(heads[i]); Marshal.FreeHGlobal(blocks[i]); } waveOutClose(h); ready.Dispose();
        }
    }

    // Мелодия и её файл.
    static class Tune
    {
        public const int Most = 4000, Longest = 300000, Low = 21, High = 108; const int Rate = 22050; const string Mark = "neoN";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public static int Length(List<Tone> l) { return l.Count == 0 ? 0 : l.Max(n => n.At + n.Long); }
        // Тишина в начале не нужна, порядок по времени.
        public static List<Tone> Trim(List<Tone> l) { if (l.Count == 0) return l; int a = l.Min(n => n.At); return l.OrderBy(n => n.At).ThenBy(n => n.Key).Select(n => new Tone { Key = n.Key, At = n.At - a, Long = n.Long }).ToList(); }
        // ready: готовый стереозвук другого инструмента с частотой динамиков, иначе звучит пианино.
        public static byte[] Wav(List<Tone> l, string key = "", byte[] ready = null)
        {
            var sound = new MemoryStream(); int rate = ready == null ? Rate : Speaker.Rate, ch = ready == null ? 1 : 2; if (ready != null) sound.Write(ready, 0, ready.Length); else { var s = new Synth(Rate); s.Play(l); var b = new short[64]; var raw = new byte[128]; long limit = (Length(l) + 1500L) * Rate / 1000;
            for (long i = 0; i < limit && !s.Quiet; i += 64) { s.Mix(b, 64); Buffer.BlockCopy(b, 0, raw, 0, 128); sound.Write(raw, 0, 128); } }
            byte[] notes = Encoding.UTF8.GetBytes(Json.Serialize(new D { { "v", 1 }, { "key", key }, { "notes", l.Select(n => new[] { n.Key, n.At, n.Long }).ToList() } })); int pad = notes.Length & 1;
            var m = new MemoryStream(); var w = new BinaryWriter(m); Action<string> tag = x => w.Write(Encoding.ASCII.GetBytes(x)); int data = (int)sound.Length;
            tag("RIFF"); w.Write(4 + 24 + 8 + data + 8 + notes.Length + pad); tag("WAVE"); tag("fmt "); w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(rate); w.Write(rate * 2 * ch); w.Write((short)(2 * ch)); w.Write((short)16);
            tag("data"); w.Write(data); w.Write(sound.ToArray()); tag(Mark); w.Write(notes.Length); w.Write(notes); if (pad == 1) w.Write((byte)0); return m.ToArray();
        }
        // null: это обычный звук, а не мелодия NeoRing.
        public static List<Tone> Read(string f) { if (!f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) return null; try { D d = Inside(f); return d == null ? null : Parse(d["notes"]); } catch (Exception) { return null; } }
        static D Inside(string f)
        {
            if (Path.GetExtension(f).ToLowerInvariant() != ".wav") return null;
            try
            {
                using (var s = File.OpenRead(f)) using (var r = new BinaryReader(s))
                {
                    if (s.Length < 12 || Encoding.ASCII.GetString(r.ReadBytes(4)) != "RIFF") return null; s.Position = 12;
                    while (s.Position + 8 <= s.Length) { string id = Encoding.ASCII.GetString(r.ReadBytes(4)); long n = r.ReadUInt32(); if (id == Mark && n < 1 << 20) return Json.Deserialize<D>(Encoding.UTF8.GetString(r.ReadBytes((int)n))); s.Position = Math.Min(s.Length, s.Position + n + (n & 1)); }
                }
            }
            catch (Exception) { } return null; // чужой или испорченный файл остаётся обычным звуком
        }
        public static List<Tone> Parse(object o)
        {
            var l = new List<Tone>(); var all = o as System.Collections.IEnumerable; if (all == null || o is string) throw new InvalidOperationException("В мелодии нет нот.");
            foreach (object x in all)
            {
                var a = x as System.Collections.IEnumerable; int[] v = a == null || x is string ? new int[0] : a.Cast<object>().Select(i => { int n; return int.TryParse(Convert.ToString(i, System.Globalization.CultureInfo.InvariantCulture), out n) ? n : -1; }).ToArray();
                if (v.Length != 3 || v[0] < Low || v[0] > High || v[1] < 0 || v[2] < 0 || v[1] > Longest || v[2] > Longest) throw new InvalidOperationException("Не поняла ноты этой мелодии."); if (l.Count >= Most) throw new InvalidOperationException("Мелодия слишком длинная: больше " + Most + " нот."); l.Add(new Tone { Key = v[0], At = v[1], Long = v[2] });
            }
            return l;
        }
        public static string Save(string name, List<Tone> l, List<string> tags, string key = "", string about = "", Func<List<Tone>, byte[]> sound = null)
        {
            if (l.Count == 0) throw new InvalidOperationException("В мелодии нет нот."); if (Length(l) > Longest) throw new InvalidOperationException("Мелодия длиннее пяти минут.");
            string n = Regex.Replace(Regex.Replace(name ?? "", "[<>:\"/\\\\|?*\\p{C}]", " "), @"\s+", " ").Trim().TrimEnd('.'); if (n.Length > 60) n = n.Substring(0, 60).Trim(); string f = MemoryStore.AddTune(n.Length > 0 ? n : "Мелодия", Wav(Trim(l), key, sound == null ? null : sound(Trim(l))));
            TagStore.Set(f, tags); /* и пустой список: иначе мелодия получила бы тег голосовой заметки */ if (!string.IsNullOrWhiteSpace(about)) MemoStore.Set(f, about); return f;
        }
        public static string Title(string f) { return Regex.Replace(Path.GetFileNameWithoutExtension(f), @"^\d{4}-\d\d-\d\d \d\d-\d\d-\d\d ", ""); }
        public static string Time(int ms) { return ms / 60000 + ":" + (ms / 1000 % 60).ToString("00"); }
        static readonly object Saving = new object();
        // Если ответ до телефона не дошёл, он пришлёт ту же мелодию ещё раз с тем же ключом. Второй файл не нужен.
        static string Known(string key) { return MemoryStore.Load().Where(f => f.Extension.ToLowerInvariant() == ".wav").Where(f => { D d = Inside(f.FullName); object k; return d != null && d.TryGetValue("key", out k) && k as string == key; }).Select(f => f.Name).FirstOrDefault(); }
        public static D Phone(string act, D q)
        {
            object o; if (act == "save") lock (Saving) { string key = q.TryGetValue("key", out o) && o is string && Regex.IsMatch((string)o, "^[0-9a-f]{32}$") ? (string)o : "", had = key.Length == 0 ? null : Known(key); if (had != null) return new D { { "id", had } }; q.TryGetValue("notes", out o); var l = Parse(o); object n, a; q.TryGetValue("name", out n); q.TryGetValue("about", out a); var have = TagStore.All.Select(t => t.Name).ToList(); return new D { { "id", Path.GetFileName(Save(n as string, l, TagStore.Names(q, "tags").Where(t => have.Contains(t)).ToList(), key, a as string ?? "")) } }; }
            if (act != "list") throw new InvalidOperationException("Эта версия NeoRing так не умеет.");
            return new D { { "items", MemoryStore.Load().Select(f => new { F = f, N = Read(f.FullName) }).Where(x => x.N != null).Take(60).Select(x => new D { { "id", x.F.Name }, { "name", Title(x.F.Name) }, { "time", Reminder.Ms(x.F.LastWriteTimeUtc) }, { "ms", Length(x.N) }, { "notes", x.N.Select(n => new[] { n.Key, n.At, n.Long }).ToList() }, { "tags", TagStore.Of(x.F.Name) }, { "about", MemoStore.Of(x.F.Name) } }).ToList() } };
        }
    }

    // Клавиатура пианино: 29 клавиш, на каждой подписана кнопка компьютера.
    class PianoKeys : FrameworkElement
    {
        public const int Count = 29; public int First = 48; // нижняя клавиша, всегда «до»
        public readonly HashSet<int> Lit = new HashSet<int>(); public Action<int> Down, Up; int held = -1;
        static readonly string[] Caps = { "Z Я", "S Ы", "X Ч", "D В", "C С", "V М", "G П", "B И", "H Р", "N Т", "J О", "M Ь", "Q Й", "2", "W Ц", "3", "E У", "R К", "5", "T Е", "6", "Y Н", "7", "U Г", "I Ш", "9", "O Щ", "0", "P З" };
        public static readonly Key[] Board = { Key.Z, Key.S, Key.X, Key.D, Key.C, Key.V, Key.G, Key.B, Key.H, Key.N, Key.J, Key.M, Key.Q, Key.D2, Key.W, Key.D3, Key.E, Key.R, Key.D5, Key.T, Key.D6, Key.Y, Key.D7, Key.U, Key.I, Key.D9, Key.O, Key.D0, Key.P };
        public static bool Black(int k) { int n = k % 12; return n == 1 || n == 3 || n == 6 || n == 8 || n == 10; }
        static readonly int Whites = Enumerable.Range(0, Count).Count(i => !Black(i));
        public Rect Box(int i) { double w = ActualWidth / Whites; int before = Enumerable.Range(0, i).Count(k => !Black(k)); return Black(i) ? new Rect(before * w - w * .31, 0, w * .62, ActualHeight * .62) : new Rect(before * w + 1, 0, w - 2, ActualHeight); }
        public int Hit(Point p) { for (int pass = 0; pass < 2; pass++) for (int i = 0; i < Count; i++) if (Black(i) == (pass == 0) && Box(i).Contains(p)) return First + i; return -1; }
        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); Color cy = Hue.Rgb(0x22, 0xE6, 0xFF), mg = Hue.Rgb(0xFF, 0x3D, 0xA8);
            for (int pass = 0; pass < 2; pass++) for (int i = 0; i < Count; i++)
            {
                bool black = Black(i); if (black != (pass == 1)) continue; Rect r = Box(i); bool lit = Lit.Contains(First + i); Color edge = black ? mg : cy;
                if (black) d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(9, 13, 24)), null, r, 6, 6);
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(lit ? 0xB0 : black ? 0x30 : 0x1C), edge.R, edge.G, edge.B)), new Pen(new SolidColorBrush(Color.FromArgb((byte)(lit ? 0xFF : 0xA0), edge.R, edge.G, edge.B)), lit ? 2 : 1.2), r, 6, 6);
                string[] cap = Caps[i].Split(' '); double y = r.Bottom - (cap.Length == 2 ? 40 : 24); foreach (string s in cap) { var t = new FormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Bahnschrift, Segoe UI"), black ? 12 : 14, s == cap[0] ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x8F, 0xB4, 0xC8)), 1); d.DrawText(t, new Point(r.X + r.Width / 2 - t.Width / 2, y)); y += 17; }
                if (!black && (First + i) % 12 == 0 && r.Width > 26) { var t = new FormattedText("до", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Bahnschrift, Segoe UI"), 11, new SolidColorBrush(Color.FromRgb(0x8F, 0xB4, 0xC8)), 1); d.DrawText(t, new Point(r.X + r.Width / 2 - t.Width / 2, r.Bottom - 58)); }
            }
        }
        void To(int k) { if (k == held) return; if (held >= 0 && Up != null) Up(held); held = k; if (k >= 0 && Down != null) Down(k); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); To(Hit(e.GetPosition(this))); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) To(Hit(e.GetPosition(this))); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { To(-1); }
    }

    class PianoWindow : NeoWindow
    {
        static List<Tone> take = new List<Tone>(); static bool saved = true; // черновик живёт, пока открыта программа
        readonly KeysStage stage = new KeysStage(Speaker.Rate); Speaker sound; MidiKeys midi; readonly PianoKeys keys = new PianoKeys { Height = 190, Margin = new Thickness(0, 12, 0, 0) }; readonly TextBox name = new TextBox { Height = 36, MaxLength = 60 }, about = new TextBox { Height = 76, MaxLength = 1000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly Button rec = Btn("● Записать"), hear = Btn("▶ Послушать"), wipe = Btn("Стереть"), keep = Btn("Сохранить в память"), low = Btn("‹ Ниже"), high = Btn("Выше ›"); readonly TextBlock status = Plate(new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left });
        readonly System.Diagnostics.Stopwatch time = new System.Diagnostics.Stopwatch(); readonly Dictionary<int, int> held = new Dictionary<int, int>(); readonly Dictionary<Key, int> pressed = new Dictionary<Key, int>(); readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) }; bool recording, saving; string deaf = "";
        static Button Btn(string s) { return new Button { Content = s, Margin = new Thickness(0, 0, 8, 8), Focusable = false }; }
        public PianoWindow() : base("Пианино", true)
        {
            Width = 900; Height = 680; MinWidth = 560; MinHeight = 470; AutomationProperties.SetName(name, "Название мелодии"); AutomationProperties.SetName(keys, "Клавиши пианино"); AutomationProperties.SetName(about, "Описание мелодии");
            rec.Foreground = keep.Foreground = Brushes.White; rec.Background = keep.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); rec.MinWidth = 120; hear.MinWidth = 130; rec.ToolTip = "Пробел"; low.ToolTip = "На октаву ниже, стрелка влево"; high.ToolTip = "На октаву выше, стрелка вправо";
            var row = new WrapPanel(); foreach (Button b in new[] { rec, hear, wipe, low, high }) row.Children.Add(b);
            Func<string, double, TextBlock> cap = (s, top) => new TextBlock { Text = s, FontSize = 13, Foreground = new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)), Margin = new Thickness(0, top, 0, 6) }; keep.Margin = new Thickness(0, 12, 0, 8); keep.HorizontalAlignment = HorizontalAlignment.Left;
            var p = new StackPanel(); foreach (UIElement e in new UIElement[] { Sounds(), row, status, turns, keys, cap("Название", 14), name, cap("Описание", 10), about, keep }) p.Children.Add(e); Body = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p, Focusable = false };
            keys.Down = Down; keys.Up = Up; rec.Click += delegate { Record(); }; hear.Click += delegate { Hear(); }; low.Click += delegate { Shift(-12); }; high.Click += delegate { Shift(12); }; keep.Click += delegate { Keep(); };
            wipe.Click += delegate { if (!saved && take.Count > 0 && !Confirm(this, "Стереть мелодию? Она ещё не сохранена.", "Стереть")) return; Halt(); take = new List<Tone>(); saved = true; Say("Мелодия стёрта"); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (Keyboard.FocusedElement is TextBox || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return; Key k = e.Key;
                if (k == Key.Space) { e.Handled = true; if (!e.IsRepeat) Record(); return; } if (k == Key.Left || k == Key.Right) { e.Handled = true; Shift(k == Key.Left ? -12 : 12); return; }
                int i = Array.IndexOf(PianoKeys.Board, k); if (i < 0) return; e.Handled = true; if (e.IsRepeat || pressed.ContainsKey(k)) return; pressed[k] = keys.First + i; Down(keys.First + i);
            };
            PreviewKeyUp += delegate(object s, KeyEventArgs e) { int n; if (!pressed.TryGetValue(e.Key, out n)) return; pressed.Remove(e.Key); Up(n); };
            stage.Load(); stage.Told = z => Dispatcher.BeginInvoke(new Action(delegate { if (!gone) Told(z); })); stage.Broke = stage.Told; Closed += delegate { gone = true; save.Stop(); stage.Save(); }; save.Tick += delegate { save.Stop(); stage.Save(); }; Named(); Turns(); MouseDown += delegate { Board1(); }; Deactivated += delegate { Release(); }; tick.Tick += delegate { Beat(); };
            IsVisibleChanged += delegate { if (IsVisible) Open(); else Shut(); }; StateChanged += delegate { if (WindowState == WindowState.Minimized) Shut(); else Open(); }; Closed += delegate { Shut(); }; Loaded += delegate { if (ShowActivated) Board1(); }; Say(null);
        }
        void Board1() { Focusable = true; FocusVisualStyle = null; Focus(); Keyboard.Focus(this); }
        void Open() { stage.Open(); if (midi == null) midi = new MidiKeys(m => Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(delegate { if (!gone && midi != null) Midi(m); }))); if (sound != null && !sound.Dead) return; if (sound != null) { sound.Dispose(); sound = null; } try { sound = new Speaker(stage.Fill); deaf = ""; } catch (InvalidOperationException ex) { deaf = ex.Message; } tick.Start(); Say(null); }
        void Shut() { Halt(); tick.Stop(); if (midi != null) { midi.Dispose(); midi = null; } if (sound != null) { sound.Dispose(); sound = null; } stage.Shut(); }
        void Halt() { Release(); if (recording) Finish(); stage.Hush(); keys.Lit.Clear(); keys.InvalidateVisual(); hear.Content = "▶ Послушать"; }
        void Release() { pressed.Clear(); foreach (int k in held.Keys.ToList()) Up(k); }
        void Shift(int by) { int f = keys.First + by; if (f < 24 || f + PianoKeys.Count - 1 > Tune.High) return; Release(); keys.First = f; keys.InvalidateVisual(); Say("Клавиши сдвинуты на октаву " + (by < 0 ? "ниже" : "выше")); }
        void Down(int k) { Down(k, .8); }
        void Down(int k, double vel)
        {
            if (saving) return; if (stage.Playing) Hear(); if (sound != null && sound.Dead) Open(); stage.Down(k, vel); keys.Lit.Add(k); keys.InvalidateVisual();
            if (recording && take.Count == 0 && held.Count == 0) time.Restart(); held[k] = recording ? (int)time.ElapsedMilliseconds : -1;
        }
        void Up(int k)
        {
            int at; if (!held.TryGetValue(k, out at)) return; held.Remove(k); stage.Up(k); keys.Lit.Remove(k); keys.InvalidateVisual(); if (!recording || at < 0) return;
            take.Add(new Tone { Key = k, At = at, Long = Math.Max(30, (int)time.ElapsedMilliseconds - at) }); saved = false; if (take.Count >= Tune.Most) { Finish(); Say("Мелодия стала очень длинной, запись остановлена"); }
        }
        void Record()
        {
            if (recording) { Release(); Finish(); return; } if (!saved && take.Count > 0 && !Confirm(this, "Начать новую запись? Прежняя мелодия ещё не сохранена и сотрётся.", "Начать новую")) return;
            Halt(); take = new List<Tone>(); saved = true; time.Reset(); recording = true; rec.Content = "■ Стоп"; Board1(); Say("Играйте: запись начнётся с первой ноты");
        }
        void Finish() { recording = false; time.Stop(); rec.Content = "● Записать"; take = Tune.Trim(take); Say(null); }
        void Hear() { if (saving) return; if (stage.Playing) { stage.Hush(); keys.Lit.Clear(); keys.InvalidateVisual(); hear.Content = "▶ Послушать"; return; } if (recording) { Release(); Finish(); } if (take.Count == 0) { Say("Сначала запишите мелодию"); return; } stage.Play(take); hear.Content = "■ Остановить"; }
        void Beat()
        {
            if (saving) return; if (midi != null && ++looks % 50 == 0 && midi.Look()) Say(null);
            if (recording) { if (time.ElapsedMilliseconds > Tune.Longest) { Release(); Finish(); Say("Пять минут закончились, запись остановлена"); } else if (time.IsRunning) status.Text = "Запись " + Tune.Time((int)time.ElapsedMilliseconds); return; }
            double at = stage.Clock; if (at < 0) { if ((string)hear.Content != "▶ Послушать") { hear.Content = "▶ Послушать"; keys.Lit.Clear(); keys.InvalidateVisual(); } return; }
            var now = take.Where(n => n.At <= at && n.At + n.Long > at).Select(n => n.Key).ToList(); if (!keys.Lit.SetEquals(now)) { keys.Lit.Clear(); foreach (int k in now) keys.Lit.Add(k); keys.InvalidateVisual(); }
        }
        void Say(string s) { status.Text = s ?? (deaf.Length > 0 ? deaf : take.Count > 0 ? "Мелодия " + Tune.Time(Tune.Length(take)) + ", " + Saver.Form(take.Count, "нота", "ноты", "нот") + (saved ? "" : ". Ещё не сохранена") : "Играйте на клавиатуре или мышью. Пробел включает запись" + (midi == null ? "" : midi.Names.Count > 0 ? ". MIDI-клавиатура: " + string.Join(", ", midi.Names) : midi.Busy.Length > 0 ? ". MIDI-клавиатуру «" + midi.Busy + "» держит другая программа" : "")); }
        async void Keep()
        {
            if (saving) return; if (recording) { Release(); Finish(); } if (take.Count == 0) { Say("Сначала запишите мелодию"); return; } var l = take; string n = name.Text, t = about.Text; saving = true; keep.IsEnabled = false; Halt(); Say("Сохраняю…"); bool other = stage.Kind != "piano" || stage.T.Fx.Any || stage.T.Own.Works;
            try { await Task.Run(() => Tune.Save(n, l, new List<string>(), "", t, other ? x => stage.Render(x) : (Func<List<Tone>, byte[]>)null)); if (take == l) saved = true; name.Clear(); about.Clear(); Say("Мелодия в общей памяти"); } catch (Exception ex) { Say("Не сохранилось: " + ex.Message); }
            saving = false; if (gone) return; keep.IsEnabled = true; Board1();
        }

        // ---- звук: инструмент и плагины ----
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; readonly WrapPanel turns = new WrapPanel(); Button voice, face, own, vst; bool gone; int looks; ChainWindow chain; RackWindow rack;
        void Later() { save.Stop(); save.Start(); }
        UIElement Sounds()
        {
            var w = new WrapPanel(); voice = Btn("Пианино ▾"); voice.ToolTip = "Чем звучат клавиши"; face = Btn("Окно инструмента"); own = Btn("Плагины"); own.ToolTip = "Встроенные плагины: дилей, реверб, дисторшн и другие"; vst = Btn("VST"); vst.ToolTip = "Плагины VST друг за другом. Они срабатывают раньше встроенных"; foreach (Button b in new[] { voice, face, own, vst }) w.Children.Add(b);
            voice.Click += delegate { Choose(); }; face.Click += delegate { Plug p = stage.Tool; if (p == null) return; if (p.Error != null) { stage.Again(p); Say("Запускаю «" + stage.Title + "» снова"); } else p.Say("show"); }; own.Click += delegate { Racks(); }; vst.Click += delegate { Chains(); }; return w;
        }
        void Choose()
        {
            var m = new ContextMenu { PlacementTarget = voice, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }; Action<ItemsControl, string, string, Action> add = (to, s, tip, a) => { var i = new MenuItem { Header = s, ToolTip = tip }; i.Click += delegate { a(); }; to.Items.Add(i); };
            add(m, "Пианино", "Обычное пианино", delegate { Pick(""); }); foreach (string g in KeysShelf.All.Select(x => x[2]).Distinct()) { var sub = new MenuItem { Header = g }; foreach (string[] x in KeysShelf.All.Where(x => x[2] == g)) { string k = x[0]; add(sub, x[1], x[3], delegate { Pick(k); }); } m.Items.Add(sub); }
            add(m, "Инструмент VST…", "Синтезаторы, басы и пианино, которые стоят на компьютере", delegate { new PlugWindow("Пианино", x => { if (gone) return; Halt(); stage.Pick(new PlugRow { File = x.File, Id = x.Id, Name = x.Name }); Named(); Turns(); Later(); Say(stage.Tool.Error ?? "Запускаю «" + stage.Title + "»… Если он спросит папку с сэмплами (samples folder), укажите, где они лежат"); }, true) { Owner = this }.Show(); }); m.IsOpen = true;
        }
        void Pick(string key) { Halt(); stage.Pick(key); Named(); Turns(); Later(); Say(null); Board1(); }
        void Named()
        {
            Plug p = stage.Tool; voice.Content = stage.Title + " ▾"; AutomationProperties.SetName(voice, "Инструмент: " + stage.Title); face.Visibility = p == null ? Visibility.Collapsed : Visibility.Visible; face.Content = p != null && p.Error != null ? "Запустить снова" : "Окно инструмента"; Action<Button, bool> lit = (b, yes) => { if (yes) { b.Background = rec.Background; b.Foreground = Brushes.White; } else { b.ClearValue(BackgroundProperty); b.ClearValue(ForegroundProperty); } };
            lit(own, stage.T.Own.Works); lit(vst, stage.T.Fx.All.Any(x => !x.Row.Off)); vst.Content = stage.T.Fx.All.Any(x => x.Error != null) ? "⚠ VST" : "VST"; if (chain != null) chain.Again();
        }
        // Ручки встроенного инструмента.
        void Turns()
        {
            turns.Children.Clear(); turns.Margin = new Thickness(0, stage.Own == null ? 0 : 10, 0, 0); if (stage.Own == null) return; foreach (Knob1 one in stage.Own.Knobs)
            {
                Knob1 k = one; var t = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)) }; var s = new Slider { Minimum = k.Min, Maximum = k.Max, Value = k.Value, Width = 128, Focusable = false, IsMoveToPointEnabled = true, SmallChange = (k.Max - k.Min) / 50, LargeChange = (k.Max - k.Min) / 20 }; AutomationProperties.SetName(s, k.Name);
                Action show = delegate { t.Text = k.Name + " " + Math.Round(k.Value, k.Max - k.Min > 20 ? 0 : 2).ToString(System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + (string.IsNullOrEmpty(k.Unit) ? "" : " " + k.Unit); }; show(); s.ValueChanged += delegate { k.Value = s.Value; show(); Later(); }; s.MouseDoubleClick += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; s.Value = k.Start; }; s.ToolTip = "Двойной щелчок возвращает как было"; var p = new StackPanel { Margin = new Thickness(0, 0, 14, 6) }; p.Children.Add(t); p.Children.Add(s); turns.Children.Add(p);
            }
        }
        void Told(Plug p) { Named(); Later(); if (p != stage.Tool) { if (p.Error != null) Say("Плагин «" + p.Row.Name + "»: " + p.Error); return; } if (p.Error != null) Say("«" + stage.Title + "»: " + p.Error); else if (p.Size == "нет") Say("У «" + stage.Title + "» нет своего окна"); else if (p.Ready && status.Text.StartsWith("Запускаю")) Say(null); }
        void Chains()
        {
            if (chain != null) { chain.Activate(); return; } Action changed = delegate { if (gone) return; stage.Plugs(); Named(); Later(); };
            var w = chain = new ChainWindow(stage.T, delegate { new PlugWindow("Пианино", x => { if (gone) return; if (stage.T.Fx.All.Length >= Chain.Most) { Say("В списке может быть до " + Chain.Most + " плагинов"); return; } var one = new Plug(new PlugRow { File = x.File, Id = x.Id, Name = x.Name }); stage.T.Fx.All = stage.T.Fx.All.Concat(new[] { one }).ToArray(); changed(); if (one.Error == null) one.Say("show"); }) { Owner = this }.Show(); }, p => { if (p.Error == null) p.Say("show"); }, p => { stage.Again(p); Named(); }, changed) { Owner = this }; w.Closed += delegate { if (chain == w) chain = null; }; w.Show();
        }
        void Racks() { if (rack != null) { rack.Activate(); return; } var w = rack = new RackWindow(stage.T, () => Speaker.Rate, delegate { if (gone) return; Named(); Later(); }, Chains) { Owner = this }; w.Closed += delegate { if (rack == w) rack = null; }; w.Show(); }
        // Что пришло с MIDI-клавиатуры: вид, номер клавиши или ручки, значение.
        internal void Midi(int m) { int kind = m & 0xF0, a = m >> 8 & 0x7F, v = m >> 16 & 0x7F; if (kind == 0x90 && v > 0) Down(a, v / 127.0); else if (kind == 0x80 || kind == 0x90) Up(a); else if (kind == 0xB0) { if (a >= 120) Release(); else stage.Wheel(a, v / 127.0); } else if (kind == 0xE0) stage.Wheel(129, (a | v << 7) / 16383.0); else if (kind == 0xD0) stage.Wheel(128, a / 127.0); }
        // Мелодия из памяти: послушать, сыграть заново и сохранить новой записью.
        public void Load(List<Tone> l, string title, string text) { if (!saved && take.Count > 0 && !Confirm(this, "Открыть мелодию из памяти? Та, что в пианино, ещё не сохранена и сотрётся.", "Открыть")) return; Halt(); take = l; saved = true; name.Text = title == "Мелодия" ? "" : title; about.Text = text; Say(null); }
    }
}
