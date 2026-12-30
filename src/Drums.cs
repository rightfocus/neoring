// Сетка ударных внутри студии: строки-звуки, шаги, рисунки A, B, C, порядок в песне, полка сэмплов и биты от ИИ. Сами данные и звук в Beat.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    // Одна строка шагов. Левая кнопка ставит и убирает удар (можно вести мышью), правая меняет силу.
    class StepsView : FrameworkElement
    {
        string line; int now = -1; char brush; bool drag; public Action<string> Put; public Action Begin; public bool Off;
        public StepsView(string s) { line = s; Cursor = Cursors.Hand; Height = 34; ToolTip = "Левая кнопка: удар. Правая: громче или тише"; }
        public string Line { get { return line; } set { line = value; InvalidateVisual(); } }
        public int Now { set { if (now == value) return; now = value; InvalidateVisual(); } }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight, one = w / line.Length; d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            for (int i = 0; i < line.Length; i++)
            {
                int v = line[i] - '0'; bool odd = i / 4 % 2 == 1; double gap = one > 24 ? 2 : 1, extra = i % 4 == 0 && i > 0 ? 2 : 0; var box = new Rect(i * one + gap + extra, 2, Math.Max(2, one - gap * 2 - extra), h - 4); double r = Math.Min(7, box.Width / 3);
                Color c = v > 0 ? Hue.Argb((byte)((Off ? 40 : 90) + (Off ? 8 : 18) * v), 0xFF, 0x3D, 0xA8) : Hue.Argb((byte)(odd ? 0x20 : 0x38), 0x7F, 0xC8, 0xE8); d.DrawRoundedRectangle(new SolidColorBrush(c), null, box, r, r);
                if (v > 0 && v < 9) { double k = box.Height * (1 - v / 9.0); d.DrawRoundedRectangle(new SolidColorBrush(Hue.Argb(0x90, 0x08, 0x14, 0x20)), null, new Rect(box.X, box.Y, box.Width, k), Math.Min(r, k / 2), Math.Min(r, k / 2)); }
                if (i == now) d.DrawRoundedRectangle(new SolidColorBrush(Hue.Argb(0x60, 0x22, 0xE6, 0xFF)), null, box, r, r);
            }
        }
        int At(double x) { return Math.Max(0, Math.Min(line.Length - 1, (int)(x / Math.Max(1, ActualWidth) * line.Length))); }
        void Set(int i, char c) { if (line[i] == c) return; line = line.Substring(0, i) + c + line.Substring(i + 1); InvalidateVisual(); Put(line); }
        public void Click(int i, bool right) { Begin(); if (right) { int v = line[i] - '0'; Set(i, v == 0 ? '5' : v > 6 ? '6' : v > 3 ? '3' : '9'); } else { brush = line[i] == '0' ? '9' : '0'; Set(i, brush); } }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Click(At(e.GetPosition(this).X), false); drag = CaptureMouse(); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) { double x = e.GetPosition(this).X; if (x >= 0 && x < ActualWidth) Set(At(x), brush); } }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { drag = false; }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { Click(At(e.GetPosition(this).X), true); e.Handled = true; }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { e.Handled = true; }
    }

    // Что сетке нужно от студии.
    interface IStudio { Mixer Mix { get; } string Song { get; } int Rate { get; } StudioSet Set { get; } bool Ready(); void Say(string s); void Changed(Track t, Clip c); void Later(); void Back(); void Keep(Track t); ContextMenu Menu(Button at); }

    class DrumView : DockPanel
    {
        const double Side = 206; static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Red { get { return new SolidColorBrush(Hue.Rgb(0xC2, 0x2F, 0x80)); } } static Brush Wine { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } }
        readonly IStudio host; public Track Track { get; private set; } Beat beat; SampleBox box; int part, aim = -1, count, seen; readonly List<string> past = new List<string>(); List<Sample> all = new List<Sample>(); string scanned; bool filling, scanning, closed; Process running; bool thinking, stopped; DateTime since;
        readonly Button play = Btn("▶ Рисунок по кругу"), save = Btn("Сохранить"), undo = Btn("Вернуть как было"), shelf = Btn("Сэмплы"), robot = Btn("Бит с ИИ"), go = Btn("Сделать"), folder = Btn("Выбрать папку"), fl = Btn("Звуки FL Studio"), fit = Btn("По длине песни"); readonly ComboBox bars = new ComboBox { Width = 92, Height = 30, FontSize = 13 }, kind = new ComboBox { Height = 30, FontSize = 13, Margin = new Thickness(0, 0, 0, 6) }, who = new ComboBox { Width = 96, Height = 34, FontSize = 13, Margin = new Thickness(0, 0, 8, 0), ToolTip = "Кто сочиняет" };
        readonly Slider level = new Slider { Minimum = 0, Maximum = 1.5, Width = 70, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Громкость всей драм-партии в песне" }, tempo = new Slider { Minimum = 40, Maximum = 220, Width = 110, SmallChange = 1, LargeChange = 5, TickFrequency = 1, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center }, swing = new Slider { Minimum = 0, Maximum = 100, Width = 60, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Свинг: насколько запаздывает каждая вторая шестнадцатая" };
        readonly TextBox bpm = new TextBox { Width = 58, Height = 30, MaxLength = 5, FontSize = 14, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(6, 0, 0, 0) }, wish = new TextBox { Height = 34, MaxLength = 1500 }, find = new TextBox { Height = 30, FontSize = 13, MaxLength = 80, Margin = new Thickness(0, 0, 0, 6), ToolTip = "Поиск по названию" };
        readonly TextBlock hint = new TextBlock { FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) }; readonly WrapPanel parts = new WrapPanel(), order = new WrapPanel(); readonly StackPanel rows = new StackPanel(); readonly ListBox list = new ListBox { MinHeight = 60, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White }; readonly Border ai, library; readonly ScrollViewer work; readonly Shelf tree; ShelfRow held; Point heldAt; readonly TextBlock drop = new TextBlock { Text = "Отпустите здесь", FontSize = 15, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12), IsHitTestVisible = false, Visibility = Visibility.Collapsed }; readonly List<StepsView> steps = new List<StepsView>();
        readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }, light = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };

        static Button Btn(string s) { return new Button { Content = s, Margin = new Thickness(0, 0, 8, 6), Focusable = false, Height = 32 }; }
        static Button Tiny(string s, string tip, bool lit, double w) { var b = new Button { Content = s, Width = w, Height = 26, Padding = new Thickness(0), FontSize = 12, Margin = new Thickness(0, 0, 4, 0), ToolTip = tip, Focusable = false, VerticalAlignment = VerticalAlignment.Center }; if (lit) { b.Background = Red; b.Foreground = Brushes.White; } AutomationProperties.SetName(b, tip); return b; }
        static TextBlock Word(string s) { return new TextBlock { Text = s, FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }; }
        static StackPanel Group(params UIElement[] l) { var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 6) }; foreach (UIElement e in l) p.Children.Add(e); return p; }

        public DrumView(IStudio host)
        {
            this.host = host; var home = Btn("← К дорожкам"); home.Click += delegate { host.Back(); }; AutomationProperties.SetName(level, "Громкость драм-партии"); level.ValueChanged += delegate { if (filling) return; Track.Volume = level.Value; host.Later(); }; save.Foreground = Brushes.White; save.Background = Wine; save.ToolTip = "Поставить партию в песню отдельной дорожкой"; save.Click += delegate { if (thinking) return; if (beat.Empty) { host.Say("Партия пока пустая: отметьте несколько шагов"); return; } host.Keep(Track); Draw(); }; play.Foreground = go.Foreground = Brushes.White; play.MinWidth = 160; play.ToolTip = "Пробел. Меняйте сетку прямо во время игры"; go.Background = Wine; AutomationProperties.SetName(bpm, "Темп, ударов в минуту"); AutomationProperties.SetName(tempo, "Темп"); AutomationProperties.SetName(swing, "Свинг"); AutomationProperties.SetName(wish, "Какой бит сделать"); AutomationProperties.SetName(find, "Поиск сэмпла"); AutomationProperties.SetName(kind, "Вид звука"); AutomationProperties.SetName(who, "Кто сочиняет"); AutomationProperties.SetName(bars, "Длина рисунка"); AutomationProperties.SetName(list, "Сэмплы");
            bars.Items.Add("1 такт"); bars.Items.Add("2 такта"); who.Items.Add("Claude"); who.Items.Add("Grok"); who.SelectedIndex = Config.Ai == "grok" ? 1 : 0;
            var top = new WrapPanel(); foreach (UIElement e in new UIElement[] { home, save, play, Group(Word("Темп"), tempo, bpm), Group(Word("Свинг"), swing), Group(Word("Рисунок"), bars), Group(Word("Громкость"), level), undo, shelf, robot }) top.Children.Add(e);
            var ask = new DockPanel(); DockPanel.SetDock(who, Dock.Left); DockPanel.SetDock(go, Dock.Right); go.Margin = new Thickness(8, 0, 0, 0); go.Height = 34; go.MinWidth = 96; ask.Children.Add(who); ask.Children.Add(go); ask.Children.Add(wish); var ideas = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (string s in new[] { "Трэп, 140, скользящие хэты и 808", "Бум-бэп, 90, со свингом", "Дрилл, 142", "Хаус, 124", "Реггетон, 95", "Сделай хэты интереснее", "Добавь сбивку в конце" }) { string x = s; var b = Btn(s); b.Height = 26; b.FontSize = 12; b.Margin = new Thickness(0, 0, 6, 4); b.Click += delegate { wish.Text = x; wish.CaretIndex = x.Length; wish.Focus(); }; ideas.Children.Add(b); }
            var talk = new StackPanel(); talk.Children.Add(new TextBlock { Text = "Опишите бит или что поменять в нынешнем. ИИ увидит сетку и названия сэмплов из вашей папки, но не сам звук", FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) }); talk.Children.Add(ask); talk.Children.Add(ideas); ai = new Border { Child = talk, Background = NeoWindow.Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 8, 12, 6), Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };

            var up = new StackPanel(); up.Children.Add(top); up.Children.Add(ai); up.Children.Add(parts); DockPanel.SetDock(up, Dock.Top); Children.Add(up); fit.Height = 28; fit.FontSize = 12; fit.Margin = new Thickness(0, 0, 8, 4); fit.ToolTip = "Повторить порядок столько раз, сколько длится песня"; DockPanel.SetDock(order, Dock.Bottom); order.Margin = new Thickness(0, 6, 0, 0); Children.Add(order);
            foreach (string s in new[] { "Все звуки" }.Concat(Drum.Kinds.Select(k => k[1])).Concat(new[] { "Остальное", "● С меткой", "♪ Уже в песнях", "Ещё нигде не стоят" })) kind.Items.Add(s); kind.SelectedIndex = 0; var dirs = new WrapPanel(); folder.Height = fl.Height = 28; folder.FontSize = fl.FontSize = 12; dirs.Children.Add(folder); dirs.Children.Add(fl); fl.Visibility = SampleStore.Fl() == null ? Visibility.Collapsed : Visibility.Visible;
            var side = new DockPanel(); var seek = new DockPanel(); var word = Word("Найти"); word.Margin = new Thickness(2, 0, 8, 6); DockPanel.SetDock(word, Dock.Left); seek.Children.Add(word); seek.Children.Add(find); foreach (UIElement e in new UIElement[] { dirs, hint, kind, seek }) { DockPanel.SetDock(e, Dock.Top); side.Children.Add(e); } side.Children.Add(list); library = new Border { Child = side, Width = 330, Background = NeoWindow.Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 10, 8, 8), Margin = new Thickness(10, 0, 0, 0) }; DockPanel.SetDock(library, Dock.Right); Children.Add(library);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled); VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); tree = new Shelf(list);
            work = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = rows, Focusable = false, AllowDrop = true, Background = Brushes.Transparent }; var desk = new Grid(); desk.Children.Add(work); desk.Children.Add(drop); Children.Add(desk);
            DragEventHandler over = delegate(object o, DragEventArgs e) { bool can = e.Data.GetDataPresent(typeof(Sample)) && !thinking; e.Effects = can ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; if (can) Over(RowAt(e.GetPosition(rows).Y)); }; work.DragEnter += over; work.DragOver += over; work.DragLeave += delegate { Out(); };
            work.Drop += delegate(object o, DragEventArgs e) { e.Handled = true; Out(); var s = e.Data.GetData(typeof(Sample)) as Sample; if (s != null) Dropped(s, RowAt(e.GetPosition(rows).Y)); };

            play.Click += delegate { Play(); }; undo.Click += delegate { Undo(); }; shelf.Click += delegate { Side1(library.Visibility != Visibility.Visible); }; robot.Click += delegate { ai.Visibility = ai.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; if (ai.Visibility == Visibility.Visible) wish.Focus(); }; go.Click += delegate { if (thinking) StopAi(); else Ask(); }; wish.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter && !thinking) { e.Handled = true; Ask(); } };
            tempo.ValueChanged += delegate { if (!filling) Tempo(Math.Round(tempo.Value)); }; bpm.LostFocus += delegate { Typed(); }; bpm.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Typed(); } }; swing.ValueChanged += delegate { if (filling) return; Note(true); beat.Swing = swing.Value / 100; Heard(); };
            bars.SelectionChanged += delegate { if (filling) return; Note(false); int was = beat.Bars; beat.Bars = bars.SelectedIndex + 1; if (was == 1 && beat.Bars == 2) foreach (BeatPart p in beat.Parts) p.Rows = p.Rows.Select(r => r + r).ToList(); beat.Fix(); Draw(); Heard(); }; // второй такт сначала повторяет первый
            folder.Click += delegate { Choose(); }; fl.Click += delegate { Use(SampleStore.Fl()); }; find.TextChanged += delegate { Filter(); }; kind.SelectionChanged += delegate { Filter(); }; fit.Click += delegate { Fill(); };
            list.SelectionChanged += delegate { var r = list.SelectedItem as ShelfRow; if (r != null && r.Sample != null) Hear(r.Sample); };
            list.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                held = null; ShelfRow r = Shelf.At(list, e.OriginalSource); if (r == null) return; if (r.Dir != null) { e.Handled = true; tree.Toggle(r); return; } if (Shelf.OnMark(e.OriginalSource)) { e.Handled = true; var m = Drop1(); Labels(m.Items, r); m.IsOpen = true; return; }
                if (e.ClickCount == 2) { e.Handled = true; Put(r.Sample); return; } if (list.SelectedItem == r) Hear(r.Sample); held = r; heldAt = e.GetPosition(list);
            };
            list.PreviewMouseMove += delegate(object o, MouseEventArgs e) { if (held == null) return; if (e.LeftButton != MouseButtonState.Pressed) { held = null; return; } Vector v = e.GetPosition(list) - heldAt; if (Math.Abs(v.X) < 6 && Math.Abs(v.Y) < 6) return; Sample s = held.Sample; held = null; e.Handled = true; try { DragDrop.DoDragDrop(list, new DataObject(typeof(Sample), s), DragDropEffects.Copy); } finally { Out(); } };
            list.PreviewMouseLeftButtonUp += delegate { held = null; }; list.PreviewMouseRightButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; }; list.PreviewMouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; ShelfRow r = Shelf.At(list, e.OriginalSource); if (r != null && r.Sample != null) SampleMenu(r).IsOpen = true; };
            list.KeyDown += delegate(object o, KeyEventArgs e) { var r = list.SelectedItem as ShelfRow; if (e.Key != Key.Enter || r == null) return; e.Handled = true; if (r.Dir != null) tree.Toggle(r); else Put(r.Sample); };
            soon.Tick += delegate { soon.Stop(); Whole(); }; light.Tick += delegate { Beat1(); };
        }

        // ---- открыть и закрыть ----
        public void Show(Track t)
        {
            if (Track != null && t.Id != Track.Id) past.Clear(); Track = t; beat = t.Beat; box = new SampleBox(host.Song, host.Rate, host.Set.Quality); part = Math.Min(part, beat.Parts.Count - 1); aim = -1; closed = false; Visibility = Visibility.Visible; light.Start(); Draw(); if (host.Mix.Loop != null) Heard();
            if (scanned == null && !scanning) { string d = host.Set.Samples; if (d.Length > 0 && Directory.Exists(d)) Use(d); else Hint(); } else Known(0);
        }
        public void Hide() { closed = true; Quiet(); light.Stop(); if (soon.IsEnabled) { soon.Stop(); Whole(); } Visibility = Visibility.Collapsed; }
        public void Quiet() { host.Mix.Loop = null; Beat1(); }
        public void Stop() { StopAi(); Quiet(); light.Stop(); closed = true; }
        // Недописанное из ожидания сразу попадает в песню.
        public bool Waiting { get { return soon.IsEnabled; } }

        // ---- правки ----
        void Note(bool same) // same: ползунок ведут мышью, это одна правка
        {
            string s = beat.Pack(); if (past.Count > 0 && past[past.Count - 1] == s || same && soon.IsEnabled) return; past.Add(s); if (past.Count > 60) past.RemoveAt(0); undo.IsEnabled = true;
        }
        void Take(Beat b) { double at = beat.At; beat = b; beat.At = at; Track.Beat = b; part = Math.Min(part, b.Parts.Count - 1); aim = -1; Draw(); Heard(); }
        public void Undo() { if (past.Count == 0 || thinking) return; string s = past[past.Count - 1]; past.RemoveAt(past.Count - 1); Take(Beat.Unpack(s)); host.Say("Вернула как было"); }
        void Tempo(double v) { Note(true); beat.Bpm = Math.Max(40, Math.Min(220, v)); filling = true; bpm.Text = Show(beat.Bpm); tempo.Value = beat.Bpm; filling = false; Heard(); }
        static string Show(double v) { return v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture); }
        void Typed() { double v; if (double.TryParse(bpm.Text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v)) { if (v != beat.Bpm) Tempo(v); else bpm.Text = Show(beat.Bpm); } else bpm.Text = Show(beat.Bpm); }
        // Что-то изменилось: круг пересчитывается сразу, вся партия чуть позже.
        void Heard() { host.Later(); soon.Stop(); soon.Start(); if (host.Mix.Loop != null) Round(); }
        // ---- сетка с телефона ----
        public Beat Now { get { return Beat.Unpack(beat.Pack()); } } public int Part1 { get { return part; } }
        void Free1() { if (thinking) throw new InvalidOperationException("ИИ сейчас пишет эту партию."); }
        public void Put(Beat b, bool same = false, int p = -1) { Free1(); Note(same); if (p >= 0) part = p; Take(b.Fix()); }
        public void Go(int p) { Free1(); if (p < 0 || p >= beat.Parts.Count || p == part) return; part = p; Draw(); if (host.Mix.Loop != null) Round(); }
        public void Line(int p, int r, string s) { Free1(); if (p < 0 || p >= beat.Parts.Count || r < 0 || r >= beat.Rows.Count) return; s = Beat.Line(s, beat.Steps); if (beat.Parts[p].Rows[r] == s) return; Note(true); beat.Parts[p].Rows[r] = s; if (p == part && r < steps.Count) steps[r].Line = s; Heard(); }
        // ---- удары с телефона ----
        class Now1 { public int Row, Step, Part; public DateTime At; } readonly List<Now1> just = new List<Now1>(); DispatcherTimer again;
        public string Called1 { get { return Called(part); } } public bool Can { get { return past.Count > 0 && !thinking; } }
        public void Circle() { if (host.Mix.Loop == null && host.Ready()) { host.Mix.Playing = false; Round(); } } // пустой рисунок тоже идёт по кругу: в него и играют
        // at: где в круге был удар, от 0 до 1. Встаёт в ближайший шаг, свинг учтён.
        public void Live(int row, char v, double at)
        {
            if (thinking || closed || row < 0) return; if (beat.Rows.Count == 0 && row < Drum.Built.Length) { Note(false); beat.Rows = Drum.Built.Select(k => new BeatRow { Name = Drum.Name(k), Sample = "@" + k }).ToList(); beat.Fix(); Draw(); } if (row >= beat.Rows.Count) return; int n = beat.Steps, best = 0; double x = at * n, far = 99; for (int i = (int)x - 1; i <= (int)x + 2; i++) { double d = Math.Abs(i + ((i & 1) == 1 ? beat.Swing * .5 : 0) - x); if (d < far) { far = d; best = i; } } best = (best + n) % n;
            string s = beat.Parts[part].Rows[row]; bool had = s[best] != '0'; if (s[best] == v) return; Note(true); s = s.Substring(0, best) + v + s.Substring(best + 1); beat.Parts[part].Rows[row] = s; steps[row].Line = s; host.Later(); soon.Stop(); soon.Start();
            if (!had) just.Add(new Now1 { Row = row, Step = best, Part = part, At = DateTime.UtcNow }); if (again == null) { again = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; again.Tick += delegate { bool rest = just.Any(j => (DateTime.UtcNow - j.At).TotalMilliseconds < 200); if (!rest) again.Stop(); if (host.Mix.Loop != null) Round(); }; } again.Start();
        }
        // Только что сыгранный удар уже прозвучал с пада. В круг он войдёт чуть позже, иначе прозвучал бы дважды.
        void Later1(Beat b) { just.RemoveAll(j => (DateTime.UtcNow - j.At).TotalMilliseconds > 200); foreach (Now1 j in just) if (j.Part < b.Parts.Count && j.Row < b.Rows.Count && j.Step < b.Steps) { string s = b.Parts[j.Part].Rows[j.Row]; b.Parts[j.Part].Rows[j.Row] = s.Substring(0, j.Step) + '0' + s.Substring(j.Step + 1); } }
        async void Round()
        {
            int n = ++count; Beat b = Beat.Unpack(beat.Pack()); Later1(b); int p = part; SampleBox x = box; float[][] d; try { d = await Task.Run(() => BeatSound.Render(b, new[] { p }, x, true)); } catch (Exception ex) { host.Say("Не прозвучало: " + ex.Message); return; }
            if (n == count && !closed && x == box) host.Mix.Loop = new LoopSound { D = d };
        }
        async void Whole()
        {
            int n = ++seen; Track t = Track; Beat b = Beat.Unpack(beat.Pack()); SampleBox x = box; Clip c; try { c = await Task.Run(() => BeatSound.Clip(b, x)); } catch (Exception ex) { host.Say("Партия не посчиталась: " + ex.Message); return; } if (n == seen && x.Rate == host.Rate) host.Changed(t, c);
        }
        public void Play()
        {
            if (host.Mix.Loop != null) { count++; Quiet(); return; } if (!host.Ready()) return; if (beat.Parts[part].Rows.All(r => r.All(c => c == '0'))) { host.Say("В этом рисунке пока пусто: отметьте несколько шагов или попросите ИИ"); return; } host.Mix.Playing = false; Round();
        }
        void Beat1()
        {
            LoopSound r = host.Mix.Loop; bool on = r != null; string s = on ? "■ Стоп" : "▶ Рисунок по кругу"; if ((string)play.Content != s) play.Content = s; int k = on ? (int)(host.Mix.Around * beat.Steps) : -1; foreach (StepsView v in steps) v.Now = k; if (thinking) { string t = "Стоп, " + (int)(DateTime.UtcNow - since).TotalSeconds + " с"; if ((string)go.Content != t) go.Content = t; }
        }
        void Hit(int i) { BeatRow r = beat.Rows[i]; SampleBox x = box; if (!host.Ready()) return; Task.Run(() => x.Get(r.Sample, r.Tone)).ContinueWith(t => { if (t.Result == null) host.Say("Звук «" + r.Name + "» не нашёлся в папке песни"); else host.Mix.One = new OneSound { D = t.Result, Gain = (float)(r.Volume * r.Volume) }; }, TaskScheduler.FromCurrentSynchronizationContext()); }

        // ---- экран ----
        void Draw()
        {
            filling = true; level.Value = Track.Volume; tempo.Value = beat.Bpm; bpm.Text = Show(beat.Bpm); swing.Value = beat.Swing * 100; bars.SelectedIndex = beat.Bars - 1; undo.IsEnabled = past.Count > 0; filling = false; save.IsEnabled = Track.Draft; save.Content = Track.Draft ? "Сохранить" : "✓ Сохранено"; Parts1(); Order1(); rows.Children.Clear(); steps.Clear(); for (int i = 0; i < beat.Rows.Count; i++) rows.Children.Add(Row(i)); if (beat.Rows.Count == 0) rows.Children.Add(Nothing()); Aim1();
        }
        // Пустая партия: что с ней делать.
        UIElement Nothing()
        {
            var p = new StackPanel { Margin = new Thickness(8, 40, 16, 0), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 360 }; p.Children.Add(new TextBlock { Text = "Здесь пока пусто", FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }); p.Children.Add(new TextBlock { Text = "Перетащите сюда звук из списка «Сэмплы» или щёлкните по нему дважды: появится строка с шагами", FontSize = 13, Foreground = Dim, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 14) });
            var b = Btn("Взять встроенные звуки"); b.HorizontalAlignment = HorizontalAlignment.Center; b.ToolTip = "Бочка, малый, хлопок, хэты и бас 808"; b.Click += delegate { Note(false); beat.Rows = Beat.Kit(); beat.Fix(); Draw(); Heard(); }; p.Children.Add(b); return p;
        }
        string Called(int i) { string n = beat.Parts[i].Name; return n.Length > 0 ? Beat.Letter(i) + " · " + n : Beat.Letter(i); }
        void Parts1()
        {
            parts.Children.Clear(); parts.Children.Add(Word("Рисунки")); for (int i = 0; i < beat.Parts.Count; i++) { int k = i; var b = Btn(Called(i)); b.Height = 28; b.FontSize = 13; b.ToolTip = "Правая кнопка: копия, название, удалить"; if (i == part) { b.Background = Red; b.Foreground = Brushes.White; } b.Click += delegate { part = k; Draw(); if (host.Mix.Loop != null) Round(); }; b.PreviewMouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; PartMenu(k, b); }; parts.Children.Add(b); }
            if (beat.Parts.Count < Beat.MostParts) { var b = Btn("＋"); b.Height = 28; b.ToolTip = "Новый рисунок: копия этого, чтобы поменять пару ударов"; AutomationProperties.SetName(b, "Новый рисунок"); b.Click += delegate { Copy(part); }; parts.Children.Add(b); }
        }
        void Copy(int k) { if (beat.Parts.Count >= Beat.MostParts) return; Note(false); beat.Parts.Add(new BeatPart { Rows = beat.Parts[k].Rows.ToList() }); part = beat.Parts.Count - 1; Draw(); Heard(); host.Say("Рисунок " + Beat.Letter(part) + " готов. Чтобы он прозвучал в песне, добавьте его в порядок внизу"); }
        void Item(ContextMenu m, string s, Action a, bool can = true) { var i = new MenuItem { Header = s.Replace("_", "__"), IsEnabled = can }; i.Click += delegate { a(); }; m.Items.Add(i); }
        void PartMenu(int k, Button at)
        {
            var m = host.Menu(at); Item(m, "Копия", delegate { Copy(k); }, beat.Parts.Count < Beat.MostParts); foreach (string s in new[] { "Вступление", "Куплет", "Припев", "Бридж", "Сбивка", "Концовка" }) { string x = s; Item(m, "Назвать «" + s + "»", delegate { Note(false); beat.Parts[k].Name = x; Draw(); Heard(); }); }
            Item(m, "Очистить", delegate { Note(false); beat.Parts[k].Rows = beat.Parts[k].Rows.Select(r => new string('0', r.Length)).ToList(); Draw(); Heard(); }); Item(m, "Удалить", delegate { Note(false); beat.Parts.RemoveAt(k); beat.Order = beat.Order.Where(i => i != k).Select(i => i > k ? i - 1 : i).ToList(); beat.Fix(); part = Math.Min(part, beat.Parts.Count - 1); Draw(); Heard(); }, beat.Parts.Count > 1); m.IsOpen = true;
        }
        void Order1()
        {
            order.Children.Clear(); order.Children.Add(Word("Порядок в песне")); int i = 0; while (i < beat.Order.Count) // одинаковые подряд показаны вместе: A ×4
            {
                int from = i, p = beat.Order[i]; while (i < beat.Order.Count && beat.Order[i] == p) i++; int n = i - from; var b = Btn(Beat.Letter(p) + (n > 1 ? " ×" + n : "")); b.Height = 28; b.FontSize = 13; b.Margin = new Thickness(0, 0, 4, 4); b.ToolTip = "Левая кнопка: ещё раз. Правая: убрать один"; b.Click += delegate { Again(from, p); }; b.PreviewMouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; if (beat.Order.Count < 2) return; Note(false); beat.Order.RemoveAt(from); Order1(); Heard(); }; order.Children.Add(b);
            }
            var add = Btn("＋ " + Beat.Letter(part)); add.Height = 28; add.FontSize = 13; add.Margin = new Thickness(6, 0, 8, 4); add.ToolTip = "Добавить в конец открытый рисунок"; add.Click += delegate { Again(beat.Order.Count, part); }; order.Children.Add(add); if (fit.Parent != null) ((Panel)fit.Parent).Children.Remove(fit); order.Children.Add(fit); order.Children.Add(Word(Ruler.Time(beat.Order.Count * beat.Steps * 15.0 / beat.Bpm, false)));
        }
        void Again(int at, int p) { if (beat.Order.Count >= Beat.MostOrder) return; Note(false); beat.Order.Insert(at, p); Order1(); Heard(); }
        public double Need; // секунд в остальных дорожках
        void Fill()
        {
            double one = beat.Steps * 15.0 / beat.Bpm, need = Need - beat.At; int n = (int)Math.Ceiling(need / one - .02); if (need < 1) { host.Say("Сначала добавьте музыку или голос: по ним станет ясно, сколько длится песня"); return; } Note(false); var was = beat.Order.ToList(); beat.Order = Enumerable.Range(0, Math.Max(1, Math.Min(Beat.MostOrder, n))).Select(i => was[i % was.Count]).ToList(); Order1(); Heard();
        }
        FrameworkElement Row(int i)
        {
            BeatRow r = beat.Rows[i]; var name = new Button { Content = new TextBlock { Text = r.Name, TextTrimming = TextTrimming.CharacterEllipsis }, Height = 28, Width = 84, FontSize = 12, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(0, 0, 4, 0), Focusable = false, ToolTip = "Послушать: " + (r.Sample.StartsWith("@") ? "встроенный звук" : r.Sample) + (r.Tone != 0 ? ", тон " + r.Tone.ToString("+0;-0") : "") }; AutomationProperties.SetName(name, "Послушать " + r.Name); name.Click += delegate { Hit(i); };
            var off = Tiny("M", "Выключить этот звук", r.Mute, 24); off.Click += delegate { Note(false); r.Mute = !r.Mute; Draw(); Heard(); }; var loud = new Slider { Minimum = 0, Maximum = 1.5, Value = r.Volume, Width = 54, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), ToolTip = "Громкость" }; AutomationProperties.SetName(loud, "Громкость " + r.Name); loud.ValueChanged += delegate { Note(true); r.Volume = loud.Value; Heard(); };
            var more = Tiny("⋯", "Что сделать со звуком", aim == i, 24); more.Click += delegate { RowMenu(i, more); }; var left = new StackPanel { Orientation = Orientation.Horizontal, Width = Side }; foreach (UIElement e in new UIElement[] { name, off, loud, more }) left.Children.Add(e);
            var v = new StepsView(beat.Parts[part].Rows[i]) { Off = r.Mute }; AutomationProperties.SetName(v, "Шаги " + r.Name); v.Begin = delegate { Note(false); }; v.Put = delegate(string s) { beat.Parts[part].Rows[i] = s; Heard(); }; steps.Add(v); var p = new DockPanel { Margin = new Thickness(0, 0, 8, 3) }; DockPanel.SetDock(left, Dock.Left); p.Children.Add(left); p.Children.Add(v); return p;
        }
        void RowMenu(int i, Button at)
        {
            BeatRow r = beat.Rows[i]; var m = host.Menu(at); Item(m, "Заменить звук из папки", delegate { aim = i; Side1(true); Draw(); }); var built = new MenuItem { Header = "Встроенный звук" }; foreach (string k in Drum.Built) { string x = k; var it = new MenuItem { Header = Drum.Name(k) }; it.Click += delegate { Note(false); r.Sample = "@" + x; r.From = ""; r.Name = Drum.Name(x); r.Tone = 0; Draw(); Heard(); Hit(i); }; built.Items.Add(it); } m.Items.Add(built);
            Action<int> tone = d => { Note(false); r.Tone = d == 0 ? 0 : Math.Max(-24, Math.Min(24, r.Tone + d)); Draw(); Heard(); Hit(i); }; Item(m, "Выше на полтона", delegate { tone(1); }); Item(m, "Ниже на полтона", delegate { tone(-1); }); Item(m, "Выше на октаву", delegate { tone(12); }); Item(m, "Ниже на октаву", delegate { tone(-12); }); Item(m, "Обычная высота", delegate { tone(0); }, r.Tone != 0);
            Item(m, r.Pan == 0 ? "Сделать левее" : "Вернуть в середину", delegate { Note(false); r.Pan = r.Pan == 0 ? -.4 : 0; Heard(); }); if (r.Pan == 0) Item(m, "Сделать правее", delegate { Note(false); r.Pan = .4; Heard(); });
            Item(m, "Копия строки", delegate { Note(false); beat.Rows.Insert(i + 1, new BeatRow { Name = r.Name, Sample = r.Sample, From = r.From, Volume = r.Volume, Pan = r.Pan, Tone = r.Tone }); foreach (BeatPart p in beat.Parts) p.Rows.Insert(i + 1, new string('0', beat.Steps)); aim = -1; Draw(); Heard(); }, beat.Rows.Count < Beat.MostRows);
            Item(m, "Очистить в этом рисунке", delegate { Note(false); beat.Parts[part].Rows[i] = new string('0', beat.Steps); Draw(); Heard(); }); Item(m, "Убрать строку", delegate { Note(false); beat.Rows.RemoveAt(i); foreach (BeatPart p in beat.Parts) p.Rows.RemoveAt(i); aim = -1; Draw(); Heard(); }); m.IsOpen = true;
        }

        // ---- полка сэмплов ----
        void Side1(bool on) { library.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (!on) aim = -1; Aim1(); }
        // В узком окне полка мешает сетке, её можно открыть кнопкой.
        public void Slim(bool narrow) { Side1(!narrow); }
        void Aim1() { Hint(); }
        void Hint() { hint.Text = scanning ? "Ищу звуки в папке…" : aim >= 0 ? "Чем заменить «" + beat.Rows[aim].Name + "»: щёлкните, чтобы послушать, дважды, чтобы поставить" : scanned == null ? "Выберите папку со своими сэмплами. Пока играют встроенные звуки" : Path.GetFileName(scanned.TrimEnd('\\')) + ": звуков " + all.Count + (all.Count >= SampleStore.Most ? ", дальше не читала" : "") + ". Щелчок: послушать. Перетащите или щёлкните дважды: добавить. Правая кнопка: заменить, метка. Кружок слева тоже ставит метку"; }
        void Choose() { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Папка с сэмплами. Вложенные папки тоже подойдут", SelectedPath = host.Set.Samples }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) Use(d.SelectedPath); }
        async void Use(string d)
        {
            if (scanning || d == null) return; scanning = true; folder.IsEnabled = fl.IsEnabled = false; Hint(); List<Sample> l; try { l = await Task.Run(() => SampleStore.Scan(d, () => false)); } catch (Exception ex) { l = null; host.Say("Папка не прочиталась: " + ex.Message); }
            scanning = false; folder.IsEnabled = fl.IsEnabled = true; if (l != null) { all = l; scanned = d; if (host.Set.Samples != d) { host.Set.Samples = d; host.Later(); } if (l.Count == 0) host.Say("В этой папке не нашлось звуков, которые читает Windows: wav, mp3, flac, m4a"); } Filter(); Hint(); Known(0);
        }
        void Filter()
        {
            string[] w = find.Text.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); int k = kind.SelectedIndex; int more = k - Drum.Kinds.Length - 2; string id = k <= 0 || more >= 0 ? null : k <= Drum.Kinds.Length ? Drum.Kinds[k - 1][0] : ""; tree.Show(all.Where(s => (id == null || s.Kind == id) && (more < 0 || (more == 0 ? SampleBook.Of(s.File) != null : tree.Used.ContainsKey(s.File) == (more == 1))) && w.All(x => (s.Name + " " + s.Where).IndexOf(x, StringComparison.CurrentCultureIgnoreCase) >= 0)).ToList(), k > 0 || w.Length > 0);
        }
        // Где какой звук уже стоит. wait: песня сохраняется с задержкой.
        int asked; async void Known(int wait)
        {
            int n = ++asked; if (wait > 0) await Task.Delay(wait); List<Sample> l = all; if (n != asked || l.Count == 0) return; Dictionary<string, List<string>> u; try { u = await Task.Run(() => SampleBook.Uses(l)); } catch (Exception) { return; } if (n != asked || l != all) return; tree.Used = u; tree.Refresh();
        }
        // ---- перетаскивание и правая кнопка ----
        int RowAt(double y) { if (beat.Rows.Count > 0) for (int i = 0; i < rows.Children.Count; i++) { var e = (FrameworkElement)rows.Children[i]; double top = e.TranslatePoint(new Point(), rows).Y; if (y >= top && y < top + e.ActualHeight + 3) return i; } return -1; }
        void Over(int r) { work.Background = new SolidColorBrush(Hue.Argb(0x30, 0x22, 0xE6, 0xFF)); drop.Text = r < 0 ? "Отпустите: появится новая строка" : "Отпустите на «" + beat.Rows[r].Name + "»: выберете, что сделать"; drop.Visibility = Visibility.Visible; for (int i = 0; i < rows.Children.Count; i++) ((UIElement)rows.Children[i]).Opacity = r < 0 || r == i ? 1 : .55; }
        void Out() { work.Background = Brushes.Transparent; drop.Visibility = Visibility.Collapsed; foreach (UIElement e in rows.Children) e.Opacity = 1; }
        void Dropped(Sample s, int r) { if (r < 0) { Place(s, -1, -1); return; } Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { if (closed || r >= beat.Rows.Count) return; var m = Drop1(); Ways(m, s, r); m.IsOpen = true; })); }
        ContextMenu Drop1() { var m = host.Menu(shelf); m.PlacementTarget = this; m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; return m; }
        void Ways(ContextMenu m, Sample s, int r) { string n = "«" + beat.Rows[r].Name + "»"; Item(m, "Поставить вместо " + n, delegate { Place(s, r, -1); }); Item(m, "Звучать вместе с " + n, delegate { Place(s, -1, r); }, beat.Rows.Count < Beat.MostRows); Item(m, "Новой строкой", delegate { Place(s, -1, -1); }, beat.Rows.Count < Beat.MostRows); }
        ContextMenu SampleMenu(ShelfRow w)
        {
            Sample s = w.Sample; var m = Drop1(); bool room = beat.Rows.Count < Beat.MostRows; Item(m, "Послушать", delegate { Hear(s); }); Item(m, "Добавить новой строкой", delegate { Place(s, -1, -1); }, room);
            Func<string, Action<int>, bool, MenuItem> each = (h, a, can) => { var top = new MenuItem { Header = h, IsEnabled = can && beat.Rows.Count > 0 }; for (int i = 0; i < beat.Rows.Count; i++) { int k = i; var x = new MenuItem { Header = (i + 1) + ". " + beat.Rows[i].Name.Replace("_", "__") }; x.Click += delegate { a(k); }; top.Items.Add(x); } return top; };
            m.Items.Add(each("Поставить вместо", k => Place(s, k, -1), true)); var both = each("Звучать вместе с", k => Place(s, -1, k), room); both.ToolTip = "Новая строка с теми же ударами, что у выбранного звука"; m.Items.Add(both);
            var mark = new MenuItem { Header = "Метка" }; Labels(mark.Items, w); m.Items.Add(mark); Item(m, "Показать в папке", delegate { try { Process.Start("explorer.exe", "/select,\"" + s.File + "\""); } catch (Exception ex) { host.Say(ex.Message); } }); return m;
        }
        void Labels(ItemCollection to, ShelfRow w)
        {
            Action<string> set = n => { try { SampleBook.Set(w.Sample.File, n); } catch (Exception ex) { host.Say("Метка не сохранилась: " + ex.Message); } tree.Refresh(); };
            foreach (SampleMark k in SampleBook.Marks) { string n = k.Name; Brush ink; try { ink = new SolidColorBrush((Color)ColorConverter.ConvertFromString(k.Color)); } catch (FormatException) { ink = Brushes.White; } var i = new MenuItem { Header = (w.Mark == k ? "● " : "○ ") + n.Replace("_", "__"), Foreground = ink }; i.Click += delegate { set(n); }; to.Add(i); }
            var own = new MenuItem { Header = "Своя метка…" }; own.Click += delegate { new SampleMarkWindow(set) { Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner }.Show(); }; to.Add(own); if (w.Mark != null) { var no = new MenuItem { Header = "Убрать метку" }; no.Click += delegate { set(null); }; to.Add(no); }
        }
        int heard; async void Hear(Sample s)
        {
            if (!host.Ready()) return; int n = ++heard, r = host.Rate; try { float[][] d = await Task.Run(() => SampleBox.Load(s.File, r, 16)); if (n == heard && !closed) host.Mix.One = new OneSound { D = d, Gain = .8f }; } catch (Exception ex) { if (n == heard) host.Say(s.Name + ": " + ex.Message); }
        }
        void Put(Sample s) { Place(s, aim, -1); }
        // to: заменить звук этой строки. with: новая строка под этой с теми же ударами. Оба меньше нуля: новая пустая строка.
        async void Place(Sample s, int to, int with)
        {
            if (thinking) return; if (to < 0 && beat.Rows.Count >= Beat.MostRows) { host.Say("Больше " + Beat.MostRows + " звуков не поместится. Замените один из них через «⋯»"); return; } SampleBox x = box; string name; try { name = await Task.Run(() => x.Take(s.File)); } catch (Exception ex) { host.Say(s.Name + ": " + ex.Message); return; }
            if (x != box || closed) return; Note(false); string called = s.Kind.Length > 0 ? Drum.Name(s.Kind) : s.Name; if (to >= 0 && to < beat.Rows.Count) { beat.Rows[to].Sample = name; beat.Rows[to].From = s.File; beat.Rows[to].Name = called; beat.Rows[to].Tone = 0; aim = -1; } else if (with >= 0 && with < beat.Rows.Count) { beat.Rows.Insert(with + 1, new BeatRow { Name = called, Sample = name, From = s.File }); foreach (BeatPart p in beat.Parts) p.Rows.Insert(with + 1, p.Rows[with]); aim = -1; } else { beat.Rows.Add(new BeatRow { Name = called, Sample = name, From = s.File }); beat.Fix(); } Draw(); Heard(); Known(2500); host.Say(to >= 0 ? "Звук заменён: " + s.Name : with >= 0 ? "Звучит вместе: " + s.Name : "Добавлен звук: " + s.Name + ". Отметьте шаги справа от него");
        }

        // ---- бит от ИИ ----
        void StopAi() { if (!thinking) return; stopped = true; Process p = running; if (p != null) try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
        async void Ask()
        {
            string w = wish.Text.Trim(); if (w.Length == 0) { host.Say("Напишите, какой бит сделать, или выберите готовую подсказку"); wish.Focus(); return; } string by = who.SelectedIndex == 1 ? "grok" : "claude"; if (Ai.Exe(by) == null) { host.Say(Ai.NameOf(by) + " не установлен на этом компьютере. Выберите другого"); return; }
            thinking = true; stopped = false; since = DateTime.UtcNow; rows.IsEnabled = parts.IsEnabled = order.IsEnabled = bars.IsEnabled = tempo.IsEnabled = bpm.IsEnabled = swing.IsEnabled = undo.IsEnabled = who.IsEnabled = wish.IsEnabled = false; host.Say(Ai.NameOf(by) + " придумывает бит…"); Track t = Track; SampleBox x = box; Beat now = Beat.Unpack(beat.Pack()), got = null; string note = "", bad = null;
            try
            {
                List<Sample> all1 = all; int seed = Environment.TickCount; await Task.Run(delegate
                {
                    List<Sample> l = BeatAi.Choose(all1, seed); Ai.Result r = Ai.Ask(BeatAi.Ask(now, w, l), p => { running = p; if (stopped) p.Kill(); }, BeatAi.Rules, null, by); running = null; if (stopped) return; if (!r.Ok) { bad = r.NeedLogin ? "Нужно войти в аккаунт " + Ai.NameOf(by) + ": откройте чат с ним и нажмите «Подключить»" : r.Text; return; }
                    got = BeatAi.Read(r.Text, now, l, x.Take, out note);
                });
            }
            catch (Exception ex) { bad = ex.Message; }
            running = null; thinking = false; go.Content = "Сделать"; rows.IsEnabled = parts.IsEnabled = order.IsEnabled = bars.IsEnabled = tempo.IsEnabled = bpm.IsEnabled = swing.IsEnabled = who.IsEnabled = wish.IsEnabled = true; undo.IsEnabled = past.Count > 0;
            if (closed || Track != t || x != box) return; if (stopped) { host.Say("Остановлено, партия не изменилась"); return; } if (bad != null) { host.Say(bad); return; } Note(false); part = 0; Take(got); wish.Text = ""; ai.Visibility = Visibility.Collapsed; host.Say((note.Length > 0 ? note : "Бит готов") + (host.Mix.Loop == null ? ". Послушать: «Рисунок по кругу» или «Играть»".Substring(note.EndsWith(".") ? 1 : 0) : ""));
        }
    }
}
