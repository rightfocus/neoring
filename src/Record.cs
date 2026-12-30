// Запись экрана: весь экран, выделенная область или только звук. Файл собирает сама Windows, наружу ничего не уходит.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GD = System.Drawing;

namespace NeoRing
{
    // Одна запись. Картинка и звук идут из одного потока по общим часам, поэтому не расходятся.
    class Film
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, int[] head, int use, out IntPtr bits, IntPtr s, int o);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int op); [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int fw, int fh, int op); [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int m);
        [StructLayout(LayoutKind.Sequential)] struct CURSOR { public int Size, Flags; public IntPtr H; public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct ICON { public int Icon, X, Y; public IntPtr Mask, Color; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSOR c); [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICON i);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr h, int w, int hh, int step, IntPtr brush, int flags);
        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms); [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint s);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void Copy(IntPtr to, IntPtr from, IntPtr n);

        public const int Rate = 48000, Fps = 30; const int Part = 480, Late = 1920; // Late: на столько звук отстаёт в запасе между часами
        public readonly string File; public readonly GD.Rectangle Area; // пустая область: только звук
        public volatile string Error, Note; // Error: запись оборвалась. Note: записано, но не всё
        public float Peak; readonly Stopwatch clock = new Stopwatch(); readonly bool sound, mic; readonly Thread loop; volatile bool stop, paused; readonly ManualResetEvent begun = new ManualResetEvent(false);
        public TimeSpan Time { get { return clock.Elapsed; } } public bool Paused { get { return paused; } } public bool Alive { get { return loop.IsAlive; } } bool Seen1 { get { return !Area.IsEmpty; } }

        // Ничего не вышло: ошибка сразу, файла не остаётся.
        public Film(string file, GD.Rectangle area, bool sound, bool mic)
        {
            File = file; Area = area; this.sound = sound; this.mic = mic; loop = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Запись экрана" }; loop.SetApartmentState(ApartmentState.MTA); loop.Start();
            begun.WaitOne(); if (Error != null) { loop.Join(); throw new InvalidOperationException(Error); }
        }
        public void Pause(bool on) { paused = on; if (on) clock.Stop(); else clock.Start(); }
        public void Stop() { stop = true; } public bool Wait(int ms) { return loop.Join(ms); }

        // Размер кадра чётный и не больше 4K: крупнее обычные видео не бывают.
        public static GD.Size Frame(GD.Size s) { double k = Math.Min(1, Math.Min(3840.0 / Math.Max(s.Width, s.Height), 2160.0 / Math.Min(s.Width, s.Height))); return new GD.Size((int)(s.Width * k) & ~1, (int)(s.Height * k) & ~1); }

        void Run()
        {
            Reel reel = null; Lens lens = null; Ear own = null, voice = null; bool wrote = false; timeBeginPeriod(1); SetThreadExecutionState(0x80000001 | (Seen1 ? 2u : 0));
            try
            {
                try
                {
                    var lost = new List<string>(); if (sound) try { own = new Ear(Tap.Speakers1); } catch (Exception ex) { if (!Seen1 && !mic) throw; lost.Add("звука компьютера: " + ex.Message); }
                    if (mic) try { voice = new Ear(Tap.Mic); } catch (Exception ex) { if (!Seen1 && own == null) throw; lost.Add("микрофона: " + ex.Message); } if (lost.Count > 0) Note = "Без " + string.Join(", без ", lost);
                    var size = Seen1 ? Frame(Area.Size) : GD.Size.Empty; bool loud = own != null || voice != null;
                    // Видеокарта сжимает быстрее, но берётся не за всякий размер: тогда это делает процессор.
                    try { reel = new Reel(File, size, loud, Seen1); } catch (InvalidOperationException) { if (!Seen1) throw; Wipe(); reel = new Reel(File, size, loud, false); } if (Seen1) lens = new Lens(Area, size);
                }
                catch (Exception ex) { Error = ex.Message; return; }
                clock.Start(); begun.Set(); long said = -Late, frame = 0; DateTime looked = DateTime.UtcNow; float[] a = new float[Part], b = new float[Part]; var mix = new float[Rate * 2];
                do
                {
                    long now = clock.ElapsedTicks * 10000000 / Stopwatch.Frequency; bool idle = paused;
                    if (lens != null && !idle) { lens.Take(); reel.Picture(lens.Bits, now); wrote = true; }
                    if (own != null || voice != null)
                    {
                        long due = now * Rate / 10000000 - Late; int n = 0; float top = 0;
                        while (due - said >= Part && n + Part * 2 <= mix.Length)
                        {
                            Array.Clear(mix, n, Part * 2); if (own != null) own.Add(a, b, mix, n); if (voice != null) voice.Add(a, b, mix, n);
                            for (int i = n; i < n + Part * 2; i++) { float v = mix[i]; if (v > 1) mix[i] = v = 1; else if (v < -1) mix[i] = v = -1; if (v > top) top = v; } said += Part; if (said > 0) n += Part * 2;
                        }
                        if (n > 0) { reel.Sound(mix, n, (said - n / 2) * 10000000 / Rate); wrote = true; } Peak = Math.Max(top, Peak * .85f);
                    }
                    if ((DateTime.UtcNow - looked).TotalSeconds > 5) { looked = DateTime.UtcNow; if (new DriveInfo(Path.GetPathRoot(File)).AvailableFreeSpace < 500L << 20) { Note = "Запись остановлена: на диске почти не осталось места"; stop = true; } }
                    if (lens == null || idle) { Thread.Sleep(20); continue; }
                    double at = clock.Elapsed.TotalSeconds; frame = Math.Max(frame + 1, (long)(at * Fps)); int rest = (int)(frame * 1000.0 / Fps - at * 1000); if (rest > 0) Thread.Sleep(rest);
                }
                while (!stop || !wrote && !paused);
            }
            catch (Exception ex) { Error = ex.Message; }
            finally
            {
                clock.Stop(); if (own != null) own.Dispose(); if (voice != null) voice.Dispose(); if (lens != null) lens.Dispose();
                if (reel != null) { try { if (wrote) reel.End(); } catch (Exception ex) { if (Error == null) Error = ex.Message; } reel.Dispose(); } if (!wrote) { Wipe(); if (Error == null) Error = "Запись получилась пустой."; }
                SetThreadExecutionState(0x80000000); timeEndPeriod(1); begun.Set();
            }
        }
        void Wipe() { try { System.IO.File.Delete(File); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

        // Один источник звука. Сменили наушники или колонки: подключается к новым сам.
        class Ear : IDisposable
        {
            readonly int kind; Elastic store = new Elastic(Rate); Tap tap; DateTime tried = DateTime.UtcNow;
            public Ear(int kind) { this.kind = kind; tap = new Tap(kind, Rate, store); }
            public void Add(float[] a, float[] b, float[] to, int at)
            {
                if ((tap == null || tap.Error != null) && (DateTime.UtcNow - tried).TotalSeconds > 2) { tried = DateTime.UtcNow; if (tap != null) tap.Dispose(); tap = null; var s = new Elastic(Rate); try { tap = new Tap(kind, Rate, s); store = s; } catch (InvalidOperationException) { } }
                store.Read(a, b, a.Length); for (int i = 0; i < a.Length; i++) { to[at + i * 2] += a[i]; to[at + i * 2 + 1] += b[i]; }
            }
            public void Dispose() { if (tap != null) tap.Dispose(); }
        }

        // Кадр экрана вместе с курсором.
        class Lens : IDisposable
        {
            readonly GD.Rectangle area; readonly GD.Size size; readonly IntPtr dc, bmp, was; public readonly IntPtr Bits; readonly double k;
            public Lens(GD.Rectangle area, GD.Size size)
            {
                this.area = area; this.size = size; k = (double)size.Width / area.Width; IntPtr screen = GetDC(IntPtr.Zero); try { dc = CreateCompatibleDC(screen); bmp = CreateDIBSection(dc, new[] { 40, size.Width, -size.Height, 1 | 32 << 16, 0, 0, 0, 0, 0, 0 }, 0, out Bits, IntPtr.Zero, 0); } finally { ReleaseDC(IntPtr.Zero, screen); }
                if (bmp == IntPtr.Zero) { DeleteDC(dc); throw new InvalidOperationException("Не хватило памяти для записи экрана"); } was = SelectObject(dc, bmp); SetStretchBltMode(dc, 4);
            }
            public void Take()
            {
                IntPtr s = GetDC(IntPtr.Zero); try { if (k > .99) BitBlt(dc, 0, 0, size.Width, size.Height, s, area.X, area.Y, 0xCC0020); else StretchBlt(dc, 0, 0, size.Width, size.Height, s, area.X, area.Y, area.Width, area.Height, 0xCC0020); } finally { ReleaseDC(IntPtr.Zero, s); }
                var c = new CURSOR { Size = Marshal.SizeOf(typeof(CURSOR)) }; ICON i; if (GetCursorInfo(ref c) && (c.Flags & 1) != 0 && GetIconInfo(c.H, out i)) { DrawIconEx(dc, (int)((c.X - area.X) * k) - i.X, (int)((c.Y - area.Y) * k) - i.Y, c.H, 0, 0, 0, IntPtr.Zero, 3); if (i.Mask != IntPtr.Zero) DeleteObject(i.Mask); if (i.Color != IntPtr.Zero) DeleteObject(i.Color); }
                GdiFlush();
            }
            public void Dispose() { SelectObject(dc, was); DeleteObject(bmp); DeleteDC(dc); }
        }

        // Файл mp4 (или m4a, если картинки нет): H.264 и AAC, их понимают все программы и телефоны.
        class Reel : IDisposable
        {
            static readonly Guid Picture1 = new Guid("73646976-0000-0010-8000-00AA00389B71"), Speed = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), Whole = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), Size1 = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), Rate1 = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
                Square = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Profile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036"), Stride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"), Matrix = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327"), Range = new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11"), Card = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");
            const string Bad = "Видео не записывается"; IntPtr w; readonly int video = -1, audio = -1, bytes; readonly Com.FIP write; byte[] pcm = new byte[0];
            static long Pair(int a, int b) { return (long)a << 32 | (uint)b; }
            static IntPtr Kind(int sub, GD.Size s) { IntPtr t; Com.Check(Media.MFCreateMediaType(out t), Bad); Media.Put(t, Media.Major, Picture1); Media.Put(t, Media.Minor, Media.Sub(sub)); Media.Put(t, Size1, Pair(s.Width, s.Height)); Media.Put(t, Rate1, Pair(Fps, 1)); Media.Put(t, Square, Pair(1, 1)); Media.Put(t, Whole, 2); return t; }
            static IntPtr Tone(int sub) { IntPtr t = Media.Type(sub); Media.Put(t, Media.Channels, 2); Media.Put(t, Media.Hertz, Rate); Media.Put(t, Media.Bits, 16); return t; }
            int Stream(IntPtr to, IntPtr from) { try { int n; Com.Check(Com.Get<Com.FPN>(w, 3)(w, to, out n), Bad); Com.Check(Com.Get<Com.FIPP>(w, 4)(w, n, from, IntPtr.Zero), Bad); return n; } finally { Marshal.Release(to); Marshal.Release(from); } }
            public Reel(string file, GD.Size size, bool loud, bool card)
            {
                Media.Begin(); IntPtr set; Com.Check(Media.MFCreateAttributes(out set, 1), Bad);
                try
                {
                    if (card) Media.Put(set, Card, 1); Com.Check(Media.MFCreateSinkWriterFromURL(file, IntPtr.Zero, set, out w), "Файл не создался");
                    if (!size.IsEmpty)
                    {
                        bytes = size.Width * size.Height * 4; IntPtr to = Kind(0x34363248, size), from = Kind(22, size); double need = size.Width * (double)size.Height * Fps * .13;
                        Media.Put(to, Speed, (int)Math.Max(1500000, Math.Min(40000000, need))); Media.Put(to, Profile, 77); Media.Put(to, Matrix, 1); Media.Put(to, Range, 2); Media.Put(from, Stride, size.Width * 4); video = Stream(to, from);
                    }
                    if (loud) { IntPtr to = Tone(0x1610), from = Tone(1); Media.Put(to, Media.PerSecond, 24000); Media.Put(from, Media.Block, 4); Media.Put(from, Media.PerSecond, Rate * 4); audio = Stream(to, from); }
                    Com.Check(Com.Get<Com.F0>(w, 5)(w), Bad); write = Com.Get<Com.FIP>(w, 6);
                }
                catch { Com.Drop(ref w); throw; } finally { Marshal.Release(set); }
            }
            void Put(int stream, int n, long at, long time, Action<IntPtr> fill)
            {
                IntPtr b, s, p; int max, now; Com.Check(Media.MFCreateMemoryBuffer(n, out b), "Не хватило памяти");
                try
                {
                    Com.Check(Com.Get<Com.FLock>(b, 3)(b, out p, out max, out now), Bad); try { fill(p); } finally { Com.Get<Com.F0>(b, 4)(b); } Com.Get<Com.FI>(b, 6)(b, n); Com.Check(Media.MFCreateSample(out s), Bad);
                    try { Com.Get<Com.FP>(s, 42)(s, b); Com.Get<Com.FL>(s, 36)(s, at); Com.Get<Com.FL>(s, 38)(s, time); Com.Check(write(w, stream, s), Bad); } finally { Marshal.Release(s); }
                }
                finally { Marshal.Release(b); }
            }
            public void Picture(IntPtr bits, long at) { Put(video, bytes, at, 10000000 / Fps, delegate(IntPtr p) { Copy(p, bits, (IntPtr)bytes); }); }
            public void Sound(float[] x, int n, long at)
            {
                if (pcm.Length < n * 2) pcm = new byte[n * 2]; for (int i = 0; i < n; i++) { int v = (int)Math.Round(x[i] * 32767.0); pcm[i * 2] = (byte)v; pcm[i * 2 + 1] = (byte)(v >> 8); } Put(audio, n * 2, at, n / 2 * 10000000L / Rate, delegate(IntPtr p) { Marshal.Copy(pcm, 0, p, n * 2); });
            }
            public void End() { Com.Check(Com.Get<Com.F0>(w, 11)(w), "Запись не дописалась"); }
            public void Dispose() { Com.Drop(ref w); }
        }
    }

    // Идущая запись: пульт на экране и рамка вокруг области. Обе в саму запись не попадают.
    static class Rec
    {
        static Film film; static RecBar bar; static RecFrame edge; static DispatcherTimer watch; public static event Action Changed;
        public static bool Sound = true, Mic; public static string Last, Said = ""; // Last: последний записанный файл
        public static bool On { get { return film != null; } } public static Film Now { get { return film; } }
        public static string Dir = CameraWindow.Films;
        static void Tell() { var c = Changed; if (c != null) c(); }
        static string Place(bool seen) { Directory.CreateDirectory(Dir); string b = Path.Combine(Dir, (seen ? "Запись экрана " : "Запись звука ") + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")), e = seen ? ".mp4" : ".m4a", f = b + e; for (int i = 2; File.Exists(f); i++) f = b + " (" + i + ")" + e; return f; }
        public static void Start(GD.Rectangle area)
        {
            if (On) return; Last = null; Said = ""; film = new Film(Place(!area.IsEmpty), area, Sound, Mic);
            if (!area.IsEmpty && !System.Windows.Forms.Screen.AllScreens.Any(s => s.Bounds == area)) { edge = new RecFrame(area); edge.Show(); } bar = new RecBar(area); bar.Show();
            watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; watch.Tick += delegate { if (film == null) return; if (!film.Alive) Done(); else if (bar != null) bar.Tick(film); }; watch.Start(); Tell();
        }
        public static void Stop() { if (film == null) return; film.Stop(); if (bar != null) bar.Ending(); }
        static void Done()
        {
            var f = film; film = null; watch.Stop(); if (bar != null) bar.Close(); if (edge != null) edge.Close(); bar = null; edge = null; bool have = File.Exists(f.File) && new FileInfo(f.File).Length > 0; if (have) Last = f.File;
            Said = f.Error != null ? "Запись оборвалась: " + f.Error : "Готово: " + f.Time.ToString(f.Time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss") + ", " + Weight(have ? new FileInfo(f.File).Length : 0) + (f.Note != null ? ". " + f.Note : ""); Tell(); App.ShowRecord();
        }
        static string Weight(long n) { return n < 1 << 20 ? Math.Max(1, n >> 10) + " КБ" : (n / 1048576.0).ToString(n < 100 << 20 ? "0.0" : "0") + " МБ"; }
        // Программа закрывается: дописать файл, иначе он не откроется.
        public static void End() { if (film == null) return; film.Stop(); film.Wait(15000); }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i); [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);
        public static IntPtr Quiet(Window w, bool through) { IntPtr h = new WindowInteropHelper(w).Handle; SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000080 | (through ? 0x20 : 0)); Seen.Hide(h); return h; }
        public static void Move(Window w, int x, int y, int cx, int cy, bool size) { for (int i = 0; i < 2; i++) SetWindowPos(new WindowInteropHelper(w).Handle, new IntPtr(-1), x, y, cx, cy, size ? 0x10 : 0x11); } // дважды: на другом экране Windows меняет размер по-своему
    }

    class RecFrame : Window
    {
        public RecFrame(GD.Rectangle a)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false; Title = "Рамка записи"; Content = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x4E)), BorderThickness = new Thickness(2) };
            SourceInitialized += delegate { Rec.Quiet(this, true); Rec.Move(this, a.X - 4, a.Y - 4, a.Width + 8, a.Height + 8, true); }; Loaded += delegate { Rec.Move(this, a.X - 4, a.Y - 4, a.Width + 8, a.Height + 8, true); };
        }
    }

    class RecBar : Window
    {
        readonly TextBlock time = new TextBlock { Text = "0:00", FontSize = 18, Foreground = Brushes.White, MinWidth = 52, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) }; readonly System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x4E)), VerticalAlignment = VerticalAlignment.Center };
        readonly Border level = new Border { Background = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), CornerRadius = new CornerRadius(2), Width = 0, HorizontalAlignment = HorizontalAlignment.Left }; readonly Button pause = Round("\uE769", "Пауза"), stop = Round("\uE71A", "Остановить запись");
        static Button Round(string g, string tip) { var b = new Button { Content = g, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Width = 36, Height = 32, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), ToolTip = tip, Focusable = false }; System.Windows.Automation.AutomationProperties.SetName(b, tip); return b; }
        public RecBar(GD.Rectangle a)
        {
            Resources.MergedDictionaries.Add(Settings.Skin()); WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; FontFamily = new FontFamily("Bahnschrift, Segoe UI"); Title = "Идёт запись"; UseLayoutRounding = true;
            var p = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(dot); p.Children.Add(time); p.Children.Add(new Border { Width = 46, Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), Child = level, ToolTip = "Громкость записи", VerticalAlignment = VerticalAlignment.Center }); p.Children.Add(pause); p.Children.Add(stop);
            Content = new Border { Child = p, Background = new SolidColorBrush(Hue.Rgb(0x0C, 0x14, 0x22)), CornerRadius = new CornerRadius(22), Padding = new Thickness(16, 6, 8, 6), Cursor = Cursors.SizeAll }; stop.Cursor = pause.Cursor = Cursors.Hand;
            MouseLeftButtonDown += delegate { try { DragMove(); } catch (InvalidOperationException) { } }; stop.Click += delegate { Rec.Stop(); };
            pause.Click += delegate { var f = Rec.Now; if (f == null) return; f.Pause(!f.Paused); pause.Content = f.Paused ? "\uE768" : "\uE769"; pause.ToolTip = f.Paused ? "Продолжить" : "Пауза"; System.Windows.Automation.AutomationProperties.SetName(pause, (string)pause.ToolTip); Tick(f); };
            SourceInitialized += delegate { Rec.Quiet(this, false); }; Loaded += delegate { Seat(a); };
        }
        // Под областью, над ней или, если места нет, внизу экрана.
        void Seat(GD.Rectangle a)
        {
            var s = a.IsEmpty ? System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position) : System.Windows.Forms.Screen.FromRectangle(a); var r = s.WorkingArea; Rec.Move(this, r.X + r.Width / 2, r.Y + r.Height / 2, 0, 0, false); UpdateLayout();
            double k = VisualTreeHelper.GetDpi(this).DpiScaleX; int w = (int)(ActualWidth * k), h = (int)(ActualHeight * k), gap = (int)(14 * k), x = r.X + (r.Width - w) / 2, y = r.Bottom - h - gap;
            if (!a.IsEmpty && a != s.Bounds) { x = Math.Max(r.X + gap, Math.Min(r.Right - w - gap, a.X + (a.Width - w) / 2)); if (a.Bottom + gap + h <= r.Bottom) y = a.Bottom + gap; else if (a.Y - gap - h >= r.Y) y = a.Y - gap - h; } Rec.Move(this, x, y, 0, 0, false);
        }
        public void Tick(Film f) { var t = f.Time; time.Text = t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss"); dot.Opacity = f.Paused ? .3 : 1; double db = 20 * Math.Log10(Math.Max(1e-4, f.Paused ? 0 : f.Peak)); level.Width = 46 * Math.Max(0, Math.Min(1, (db + 54) / 54)); }
        public void Ending() { pause.IsEnabled = stop.IsEnabled = false; time.Text = "Сохраняю"; }
    }

    // Выделение области мышкой поверх всех экранов.
    class RecPick : Window
    {
        readonly GD.Rectangle all = System.Windows.Forms.SystemInformation.VirtualScreen; readonly Action<GD.Rectangle> done; bool drag, over; GD.Point from, to; string hint = "Выделите мышкой, что записывать. Esc: отмена";
        public RecPick(Action<GD.Rectangle> done)
        {
            this.done = done; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; Cursor = Cursors.Cross; Title = "Выделите область"; Width = 200; Height = 200;
            SourceInitialized += delegate { Rec.Move(this, all.X, all.Y, all.Width, all.Height, true); }; Loaded += delegate { Rec.Move(this, all.X, all.Y, all.Width, all.Height, true); Activate(); Focus(); };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Give(GD.Rectangle.Empty); } }; MouseRightButtonUp += delegate { Give(GD.Rectangle.Empty); };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { from = to = At(e); drag = CaptureMouse(); }; MouseMove += delegate(object s, MouseEventArgs e) { if (drag) { to = At(e); InvalidateVisual(); } };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (!drag) return; drag = false; to = At(e); ReleaseMouseCapture(); var r = Fit(from, to, all); if (r.IsEmpty) { hint = "Слишком маленькая область. Выделите побольше, Esc: отмена"; InvalidateVisual(); } else Give(r); }; LostMouseCapture += delegate { if (drag) { drag = false; InvalidateVisual(); } };
        }
        GD.Point At(MouseEventArgs e) { Point p = PointToScreen(e.GetPosition(this)); return new GD.Point((int)Math.Round(p.X), (int)Math.Round(p.Y)); }
        // Меньше 64 точек видео не бывает.
        public static GD.Rectangle Fit(GD.Point a, GD.Point b, GD.Rectangle all) { var r = GD.Rectangle.Intersect(GD.Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)), all); r.Width &= ~1; r.Height &= ~1; return r.Width < 64 || r.Height < 64 ? GD.Rectangle.Empty : r; }
        void Give(GD.Rectangle r) { if (over) return; over = true; Close(); done(r); }
        protected override void OnRender(DrawingContext d)
        {
            var whole = new Rect(0, 0, ActualWidth, ActualHeight); Geometry g = new RectangleGeometry(whole); double k = VisualTreeHelper.GetDpi(this).PixelsPerDip; Func<string, double, FormattedText> text = (s, z) => new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Bahnschrift, Segoe UI"), z, Brushes.White, k);
            Rect r = Rect.Empty; if (drag) { r = new Rect(PointFromScreen(new Point(from.X, from.Y)), PointFromScreen(new Point(to.X, to.Y))); g = new CombinedGeometry(GeometryCombineMode.Exclude, g, new RectangleGeometry(r)); d.DrawRectangle(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), null, whole); } d.DrawGeometry(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), null, g);
            if (drag) { d.DrawRectangle(null, new Pen(new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), 2), r); d.DrawText(text(Math.Abs(to.X - from.X) + " × " + Math.Abs(to.Y - from.Y), 14), new Point(r.X + 4, r.Y > 24 ? r.Y - 22 : r.Bottom + 4)); return; }
            foreach (var s in System.Windows.Forms.Screen.AllScreens) { Point m = PointFromScreen(new Point(s.Bounds.X + s.Bounds.Width / 2.0, s.Bounds.Y + s.Bounds.Height / 2.0)); var t = text(hint, 22); d.DrawText(t, new Point(m.X - t.Width / 2, m.Y - t.Height / 2)); }
        }
    }

    class RecordWindow : NeoWindow
    {
        class Row { public System.Windows.Forms.Screen S; public string Name; public override string ToString() { return Name; } }
        readonly CheckBox sound = new CheckBox { Content = "Звук компьютера", IsChecked = Rec.Sound, Margin = new Thickness(0, 0, 18, 6) }, mic = new CheckBox { Content = "Микрофон", IsChecked = Rec.Mic, Margin = new Thickness(0, 0, 0, 6) }; readonly ComboBox screens = new ComboBox { Height = 34, Margin = new Thickness(0, 0, 0, 12), ToolTip = "Какой экран записывать целиком" };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) }); readonly StackPanel ready = new StackPanel(), live = new StackPanel(); readonly WrapPanel after = new WrapPanel(); readonly Button keep = Plain1("В память"); bool closed;
        static Button Plain1(string s) { return new Button { Content = s, Height = 34, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 6) }; }
        static Button Big1(string glyph, string s, string tip)
        {
            var p = new StackPanel(); p.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 28, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) }); p.Children.Add(new TextBlock { Text = s, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center });
            var b = new Button { Content = p, Height = 96, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(4), Foreground = Brushes.White, ToolTip = tip }; System.Windows.Automation.AutomationProperties.SetName(b, s); return b;
        }
        public RecordWindow() : base("Запись экрана", false)
        {
            Width = 520; SizeToContent = SizeToContent.Height; var p = new StackPanel(); var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -8, 14) };
            Button whole = Big1("\uE7F4", "Весь экран", "Записать экран целиком"), part = Big1("\uE7A8", "Область", "Выделить мышкой, что записывать"), only = Big1("\uE767", "Только звук", "Записать звук без картинки"); foreach (Button b in new[] { whole, part, only }) g.Children.Add(b); ready.Children.Add(g);
            int n = 0; var here = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position); foreach (var s in System.Windows.Forms.Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y)) { var r = new Row { S = s, Name = "Экран " + ++n + (s.Primary ? ", основной" : "") }; screens.Items.Add(r); if (s.DeviceName == here.DeviceName) screens.SelectedItem = r; }
            screens.Visibility = n > 1 ? Visibility.Visible : Visibility.Collapsed; System.Windows.Automation.AutomationProperties.SetName(screens, "Какой экран"); ready.Children.Add(screens); var set = new WrapPanel(); set.Children.Add(sound); set.Children.Add(mic); ready.Children.Add(set);
            sound.Click += delegate { Rec.Sound = sound.IsChecked == true; }; mic.Click += delegate { Rec.Mic = mic.IsChecked == true; };
            var stop = new Button { Content = "Остановить запись", Height = 44, FontSize = 16, Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), Padding = new Thickness(20, 0, 20, 0), HorizontalAlignment = HorizontalAlignment.Left }; stop.Click += delegate { Rec.Stop(); }; live.Children.Add(stop);
            Button open = Plain1("Открыть"), folder = Plain1("Показать в папке"); after.Children.Add(open); after.Children.Add(folder); after.Children.Add(keep); foreach (UIElement e in new UIElement[] { ready, live, status, after }) p.Children.Add(e); Body = p;
            whole.Click += delegate { Go(((Row)screens.SelectedItem).S.Bounds); }; only.Click += delegate { if (!Rec.Sound && !Rec.Mic) { Say("Отметьте, что записывать: звук компьютера или микрофон"); return; } Go(GD.Rectangle.Empty); };
            part.Click += delegate { Leave(delegate { new RecPick(delegate(GD.Rectangle r) { if (r.IsEmpty) App.ShowRecord(); else Begin(r); }).Show(); }); };
            open.Click += delegate { Try(delegate { Actions.Start(Rec.Last, ""); }); }; folder.Click += delegate { Try(delegate { Actions.Start("explorer.exe", "/select,\"" + Rec.Last + "\""); }); }; keep.Click += delegate { Try(delegate { MemoryStore.AddSound(Path.GetFileNameWithoutExtension(Rec.Last), Rec.Last); keep.IsEnabled = false; Say("Запись в общей памяти"); }); };
            Rec.Changed += Show1; Closed += delegate { closed = true; Rec.Changed -= Show1; }; Show1();
        }
        void Try(Action a) { try { if (!File.Exists(Rec.Last)) throw new IOException("файл уже переместили или удалили"); a(); } catch (Exception ex) { Say("Не получилось: " + ex.Message); } }
        void Say(string s) { status.Text = s; status.Visibility = s.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
        void Show1()
        {
            if (closed) return; bool on = Rec.On, have = !on && Rec.Last != null; ready.Visibility = on ? Visibility.Collapsed : Visibility.Visible; live.Visibility = on ? Visibility.Visible : Visibility.Collapsed; after.Visibility = have ? Visibility.Visible : Visibility.Collapsed; keep.Visibility = have && MemoryStore.IsSound(Rec.Last) ? Visibility.Visible : Visibility.Collapsed; keep.IsEnabled = true;
            Say(on ? "Идёт запись. Пульт с паузой и остановкой есть на экране, в запись он не попадает" : Rec.Said);
        }
        void Go(GD.Rectangle r) { Leave(delegate { Begin(r); }); }
        // Кольцо и это окно исчезают до начала записи.
        void Leave(Action then) { Close(); App.Clear(delegate { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; t.Tick += delegate { t.Stop(); then(); }; t.Start(); }); }
        static void Begin(GD.Rectangle r) { try { Rec.Start(r); } catch (Exception ex) { Rec.Said = "Запись не началась: " + ex.Message; App.ShowRecord(); } }
    }
}
