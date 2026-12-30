// Гитарный тюнер: слушает микрофон, узнаёт ноту и показывает, куда крутить колок. Звук никуда не записывается и не отправляется.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    // Узнаёт высоту звука (метод YIN): ищет сдвиг, при котором волна повторяет сама себя.
    static class Pitch
    {
        public const int Rate = 44100, Window = 4096, Longest = Rate / 35, Need = Window + Longest + 1;
        // Частота в герцах или 0, если ноты не слышно.
        public static double Find(float[] x)
        {
            double sum = 0, mean = 0; for (int i = 0; i < Need; i++) mean += x[i]; mean /= Need;
            for (int i = 0; i < Window; i++) sum += (x[i] - mean) * (x[i] - mean);
            if (Math.Sqrt(sum / Window) < .0025) return 0; // тихо
            var d = new double[Longest + 1]; double run = 0; int best = -1, first = 0; d[0] = 1;
            for (int t = 1; t <= Longest; t++)
            {
                double s = 0; for (int i = 0; i < Window; i += 2) { double q = x[i] - x[i + t]; s += q * q; }
                run += s; d[t] = run > 0 ? s * t / run : 1;
                if (t < Rate / 1300 || t == Longest) continue;
                if (best < 1) { if (d[t] < .15) best = first = t; }
                else if (d[t] < d[best]) best = t;
                else if (d[t] > d[best] + .05 || t > first * 1.2) break; // первый ясный повтор пройден, дальше не считаем
            }
            if (best < 1) return 0; // шум или речь без ясной ноты
            double a = d[best - 1], b = d[best], c = d[best + 1], k = a - 2 * b + c;
            return Rate / (best + (k > 0 ? (a - c) / (2 * k) : 0));
        }
        public static double Midi(double hz) { return 69 + 12 * Math.Log(hz / 440, 2); }
        public static double Hz(int midi) { return 440 * Math.Pow(2, (midi - 69) / 12.0); }
        static readonly string[] Names = { "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B" }, Words = { "До", "До-диез", "Ре", "Ре-диез", "Ми", "Фа", "Фа-диез", "Соль", "Соль-диез", "Ля", "Ля-диез", "Си" };
        public static string Name(int midi) { return Names[midi % 12]; }
        public static string Word(int midi) { return Words[midi % 12]; }
    }

    // Микрофон, выбранный в Windows по умолчанию.
    class Mic : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct FMT { public short tag, channels; public int rate, bytes; public short align, bits, extra; }
        [StructLayout(LayoutKind.Sequential)] struct HDR { public IntPtr data; public int length, recorded; public IntPtr user; public int flags, loops; public IntPtr next, reserved; }
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int device, ref FMT f, IntPtr callback, IntPtr user, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
        const int Samples = 2048, Count = 4; static readonly int Size = Marshal.SizeOf(typeof(HDR));
        readonly IntPtr[] heads = new IntPtr[Count], blocks = new IntPtr[Count]; readonly AutoResetEvent ready = new AutoResetEvent(false);
        readonly Thread loop; IntPtr h; volatile bool stop;

        // heard вызывается не из потока окна.
        public Mic(Action<short[]> heard)
        {
            var f = new FMT { tag = 1, channels = 1, rate = Pitch.Rate, bytes = Pitch.Rate * 2, align = 2, bits = 16 };
            int r = waveInOpen(out h, -1, ref f, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000);
            if (r != 0) { ready.Dispose(); throw new InvalidOperationException(r == 2 || r == 6 ? "Микрофон не найден. Подключите его и нажмите «Слушать»." : r == 4 ? "Микрофон занят другой программой." : "Микрофон не включился. Проверьте: Параметры Windows → Конфиденциальность → Микрофон."); }
            for (int i = 0; i < Count; i++)
            {
                blocks[i] = Marshal.AllocHGlobal(Samples * 2); heads[i] = Marshal.AllocHGlobal(Size);
                Marshal.StructureToPtr(new HDR { data = blocks[i], length = Samples * 2 }, heads[i], false);
                waveInPrepareHeader(h, heads[i], Size); waveInAddBuffer(h, heads[i], Size);
            }
            waveInStart(h);
            loop = new Thread(delegate()
            {
                int n = 0;
                while (!stop)
                {
                    ready.WaitOne(300);
                    for (; !stop; n = (n + 1) % Count)
                    {
                        var hdr = (HDR)Marshal.PtrToStructure(heads[n], typeof(HDR)); if ((hdr.flags & 1) == 0) break;
                        var s = new short[hdr.recorded / 2]; Marshal.Copy(blocks[n], s, 0, s.Length);
                        waveInAddBuffer(h, heads[n], Size); if (s.Length > 0) heard(s);
                    }
                }
            }) { IsBackground = true };
            loop.Start();
        }
        public void Dispose()
        {
            if (stop) return;
            stop = true; ready.Set(); loop.Join(2000); waveInReset(h);
            for (int i = 0; i < Count; i++) { waveInUnprepareHeader(h, heads[i], Size); Marshal.FreeHGlobal(heads[i]); Marshal.FreeHGlobal(blocks[i]); }
            waveInClose(h); ready.Dispose();
        }
    }

    // Шкала со стрелкой: середина — струна настроена.
    class TunerDial : FrameworkElement
    {
        public double? Cents; public bool Good;
        static Color Cy { get { return Hue.Rgb(0x22, 0xE6, 0xFF); } }
        static Color Mg { get { return Hue.Rgb(0xFF, 0x3D, 0xA8); } }
        static Color Gr { get { return Hue.Rgb(0x3D, 0xFF, 0xA0); } }
        static Point At(Point o, double r, double cents) { double a = (cents * 1.2 - 90) * Math.PI / 180; return new Point(o.X + r * Math.Cos(a), o.Y + r * Math.Sin(a)); }
        protected override void OnRender(DrawingContext d)
        {
            double r = Math.Min(ActualHeight - 26, ActualWidth / 2 - 10); if (r < 40) return; var o = new Point(ActualWidth / 2, ActualHeight - 14);
            var back = new StreamGeometry(); using (var c = back.Open()) { c.BeginFigure(o, true, true); c.LineTo(At(o, r + 8, -50), true, false); c.ArcTo(At(o, r + 8, 50), new Size(r + 8, r + 8), 0, false, SweepDirection.Clockwise, true, false); }
            d.DrawGeometry(NeoWindow.Dark, null, back);
            for (int i = -50; i <= 50; i += 5)
            {
                bool mid = i == 0, big = i % 25 == 0; Color c = Math.Abs(i) <= 5 ? Gr : Math.Abs(i) <= 25 ? Cy : Mg;
                d.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(big ? 255 : 150), c.R, c.G, c.B)), mid ? 5 : big ? 3 : 1.5), At(o, r - (mid ? 24 : big ? 18 : 10), i), At(o, r, i));
            }
            if (Cents.HasValue)
            {
                Color c = Good ? Gr : Math.Abs(Cents.Value) <= 25 ? Cy : Mg; Point to = At(o, r - 30, Math.Max(-50, Math.Min(50, Cents.Value)));
                foreach (double[] g in new[] { new[] { 13, .12 }, new[] { 7, .28 }, new[] { 3, 1.0 } }) d.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(g[1] * 255), c.R, c.G, c.B)), g[0]) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, o, to);
            }
            d.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(Color.FromArgb(0x70, Cy.R, Cy.G, Cy.B)), 6), o, 6, 6);
        }
    }

    class TunerWindow : NeoWindow
    {
        // Название и ноты струн от самой толстой к самой тонкой (номера MIDI).
        static readonly KeyValuePair<string, int[]>[] Tunings = {
            Row("Гитара, обычный строй", 40, 45, 50, 55, 59, 64), Row("Гитара, Drop D", 38, 45, 50, 55, 59, 64), Row("Гитара, на полтона ниже", 39, 44, 49, 54, 58, 63), Row("Гитара, на тон ниже", 38, 43, 48, 53, 57, 62),
            Row("Бас, 4 струны", 28, 33, 38, 43), Row("Укулеле", 67, 60, 64, 69), Row("Любая нота") };
        static KeyValuePair<string, int[]> Row(string n, params int[] m) { return new KeyValuePair<string, int[]>(n, m); }

        readonly ComboBox kind = new ComboBox { Width = 250, ToolTip = "Инструмент и строй" };
        readonly Button listen = new Button { Content = "Выключить микрофон", Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(8, 0, 0, 0) };
        readonly StackPanel strings = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        readonly TunerDial dial = new TunerDial { Height = 190, Margin = new Thickness(0, 12, 0, 0) };
        readonly TextBlock note = Plate(new TextBlock { FontSize = 46, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) });
        readonly TextBlock say = Plate(new TextBlock { FontSize = 18, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) });
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        readonly object gate = new object(); readonly float[] ring = new float[Pitch.Need]; long got, used; bool sound; int silent;
        readonly Queue<double> last = new Queue<double>(); DateTime heardAt = DateTime.MinValue, openedAt; int locked = -1; Mic mic; bool off, working;
        int[] Notes { get { return Tunings[kind.SelectedIndex].Value; } }

        public TunerWindow() : base("Гитарный тюнер", true)
        {
            Width = 500; Height = 560; MinWidth = 440; MinHeight = 520;
            AutomationProperties.SetName(kind, "Инструмент и строй"); foreach (var t in Tunings) kind.Items.Add(t.Key); kind.SelectedIndex = 0;
            var top = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; top.Children.Add(kind); top.Children.Add(listen);
            var p = new StackPanel(); foreach (UIElement e in new UIElement[] { top, strings, dial, note, say }) p.Children.Add(e);
            Body = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p };
            kind.SelectionChanged += delegate { locked = -1; Strings(); }; listen.Click += delegate { off = mic != null; if (off) Quiet(); else Listen(); };
            tick.Tick += delegate { Look(); };
            // Пока окна не видно, микрофон выключен.
            StateChanged += delegate { if (WindowState == WindowState.Minimized) Quiet(); else if (!off) Listen(); }; IsVisibleChanged += delegate { if (!IsVisible) Quiet(); else if (!off && IsLoaded) Listen(); }; // спрятанное окно не слушает
            Loaded += delegate { if (ShowActivated) Listen(); }; Closed += delegate { off = true; Quiet(); };
            Strings();
        }
        public void Listen()
        {
            if (mic != null || !IsVisible || WindowState == WindowState.Minimized) return;
            got = used = 0; sound = false; silent = 0; last.Clear(); openedAt = DateTime.Now;
            try { mic = new Mic(Hear); tick.Start(); say.Text = "Дёрните одну струну"; } catch (InvalidOperationException ex) { say.Text = ex.Message; }
            listen.Content = mic != null ? "Выключить микрофон" : "Слушать";
        }
        void Quiet() { tick.Stop(); if (mic != null) { mic.Dispose(); mic = null; } dial.Cents = null; dial.InvalidateVisual(); note.Text = ""; say.Text = "Микрофон выключен"; listen.Content = "Слушать"; Light(-1, false); }
        void Hear(short[] s) { lock (gate) { foreach (short v in s) { ring[got++ % ring.Length] = v / 32768f; if (v > 2 || v < -2) sound = true; } } }
        void Strings()
        {
            strings.Children.Clear(); int[] n = Notes;
            for (int i = 0; i < n.Length; i++)
            {
                int k = i; string name = (n.Length - i) + "-я струна, " + Pitch.Word(n[i]);
                var b = new Button { Content = Pitch.Name(n[i]), Width = 52, Height = 46, FontSize = 18, Padding = new Thickness(0), Margin = new Thickness(4, 0, 4, 0), ToolTip = name + ". Нажмите, чтобы настраивать только её" }; AutomationProperties.SetName(b, name);
                b.Click += delegate { locked = locked == k ? -1 : k; last.Clear(); Light(locked, false); }; strings.Children.Add(b);
            }
        }
        void Light(int k, bool good)
        {
            for (int i = 0; i < strings.Children.Count; i++)
            {
                var b = (Button)strings.Children[i]; bool on = i == k || i == locked;
                if (on) { b.Foreground = Brushes.White; b.Background = new SolidColorBrush(good ? Hue.Rgb(0x12, 0x5C, 0x3C) : Hue.Rgb(0x5C, 0x1E, 0x46)); b.BorderBrush = new SolidColorBrush(good ? Hue.Rgb(0x3D, 0xFF, 0xA0) : Hue.Rgb(0xFF, 0x3D, 0xA8)); }
                else { b.ClearValue(ForegroundProperty); b.ClearValue(BackgroundProperty); b.ClearValue(BorderBrushProperty); }
            }
        }
        async void Look()
        {
            if (working || mic == null) return;
            var x = new float[ring.Length]; bool any;
            lock (gate) { if (got < ring.Length || got == used) return; used = got; any = sound; for (int i = 0; i < x.Length; i++) x[i] = ring[(got + i) % ring.Length]; }
            working = true; double hz = await System.Threading.Tasks.Task.Run(() => Pitch.Find(x)); working = false; if (mic != null) Show(hz, any);
        }
        void Show(double hz, bool any)
        {
            if (hz <= 0)
            {
                if (++silent > 12) { last.Clear(); dial.Cents = null; dial.InvalidateVisual(); note.Text = ""; Light(-1, false); }
                if (!any && (DateTime.Now - openedAt).TotalSeconds > 3) say.Text = "Микрофон молчит. Проверьте, что он включён и разрешён: Параметры Windows → Конфиденциальность → Микрофон.";
                else if (silent > 12) say.Text = "Дёрните одну струну";
                return;
            }
            silent = 0; double m = Pitch.Midi(hz);
            if (last.Count > 0 && Math.Abs(m - Mid()) > .8) last.Clear(); // другая струна
            last.Enqueue(m); if (last.Count > 5) last.Dequeue(); if (last.Count < 2) return; m = Mid();
            int[] n = Notes; int to, k = -1;
            if (n.Length == 0) to = (int)Math.Round(m); else { k = locked >= 0 ? locked : Enumerable.Range(0, n.Length).OrderBy(i => Math.Abs(n[i] - m)).First(); to = n[k]; }
            double off = (m - to) * 100; bool good = Math.Abs(off) <= 4;
            dial.Cents = off; dial.Good = good; dial.InvalidateVisual(); Light(k, good);
            note.Text = Pitch.Name(to); note.ToolTip = hz.ToString("0.0") + " Гц";
            string what = (k >= 0 ? (n.Length - k) + "-я струна, " : "") + Pitch.Word(to) + ": ";
            say.Text = what + (good ? "настроена" : k < 0 ? (off < 0 ? "чуть ниже, " : "чуть выше, ") + Math.Abs(off).ToString("0") + " центов" : (off < 0 ? "подтяните" : "ослабьте") + (Math.Abs(off) > 60 ? " сильно" : Math.Abs(off) < 15 ? " совсем чуть-чуть" : ""));
        }
        double Mid() { var a = last.OrderBy(v => v).ToArray(); return a.Length % 2 == 1 ? a[a.Length / 2] : (a[a.Length / 2 - 1] + a[a.Length / 2]) / 2; }
    }
}
