// Редактор игры: слева наборы фигур, посередине карта с игроком, справа свойства выделенного. Карта лежит в assets/map.json игры.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NeoRing
{
    // Снимок для просьбы: на нём можно обвести место, о котором речь.
    class ShotMark : FrameworkElement
    {
        public readonly BitmapSource Pic; readonly List<List<Point>> lines = new List<List<Point>>(); List<Point> now; public event Action Drawn; static readonly Pen Ink = Made(Brushes.Gold, 5), Under = Made(Brushes.Black, 9); static Pen Made(Brush b, double w) { var p = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
        public ShotMark(BitmapSource s) { Pic = s; Cursor = Cursors.Pen; ToolTip = "Обведите мышью место, о котором речь"; AutomationProperties.SetName(this, "Снимок, можно обвести место"); }
        double K { get { return Math.Min(ActualWidth / Pic.PixelWidth, ActualHeight / Pic.PixelHeight); } } Point Off { get { return new Point((ActualWidth - Pic.PixelWidth * K) / 2, (ActualHeight - Pic.PixelHeight * K) / 2); } }
        Point At(MouseEventArgs e) { Point p = e.GetPosition(this), o = Off; double k = Math.Max(1e-6, K); return new Point(Math.Max(0, Math.Min(Pic.PixelWidth, (p.X - o.X) / k)), Math.Max(0, Math.Min(Pic.PixelHeight, (p.Y - o.Y) / k))); }
        void Draw(DrawingContext d, double k) { d.DrawImage(Pic, new Rect(0, 0, Pic.PixelWidth, Pic.PixelHeight)); foreach (var l in lines) { var g = new StreamGeometry(); using (var z = g.Open()) { z.BeginFigure(l[0], false, false); z.PolyLineTo(l.Count == 1 ? new List<Point> { new Point(l[0].X + .1, l[0].Y) } : l.Skip(1).ToList(), true, true); } g.Freeze(); d.DrawGeometry(null, Under, g); d.DrawGeometry(null, Ink, g); } }
        protected override void OnRender(DrawingContext d) { d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); if (ActualWidth < 2 || ActualHeight < 2) return; Point o = Off; d.PushTransform(new MatrixTransform(K, 0, 0, K, o.X, o.Y)); Draw(d, K); d.Pop(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { now = new List<Point> { At(e) }; lines.Add(now); CaptureMouse(); InvalidateVisual(); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (now != null) { now.Add(At(e)); InvalidateVisual(); } }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); } protected override void OnLostMouseCapture(MouseEventArgs e) { if (now == null) return; now = null; var a = Drawn; if (a != null) a(); }
        public bool Back() { if (lines.Count == 0) return false; lines.RemoveAt(lines.Count - 1); InvalidateVisual(); return true; }
        public BitmapSource Made() { var v = new DrawingVisual(); using (var d = v.RenderOpen()) Draw(d, 1); var b = new RenderTargetBitmap(Pic.PixelWidth, Pic.PixelHeight, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b; }
        public void Save(string f) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(Made())); using (var s = File.Create(f)) e.Save(s); }
        public static BitmapSource Read(byte[] b) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze(); return Plain(i); }
        // Точки 96 на дюйм, чтобы размер в пикселях и на экране совпадал, и не больше 1600 по длинной стороне.
        public static BitmapSource Plain(BitmapSource s) { double k = Math.Min(1, 1600.0 / Math.Max(s.PixelWidth, s.PixelHeight)); int w = Math.Max(1, (int)(s.PixelWidth * k)), h = Math.Max(1, (int)(s.PixelHeight * k)); var v = new DrawingVisual(); using (var d = v.RenderOpen()) d.DrawImage(s, new Rect(0, 0, w, h)); var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b; }
    }

    partial class EngineWindow : NeoWindow
    {
        static readonly Brush Dim = Still(Hue.Rgb(0x8F, 0xB4, 0xC8)), Pane = Neon.Pane, Card = Neon.Card, Lit = Neon.Lit; static Brush Still(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static readonly string[] Paints = { "#1C8FB0", "#1C6E8C", "#23F0E0", "#7CFF6B", "#2FB38A", "#1F8F5F", "#FFD34E", "#FF7A4E", "#C98A4B", "#7A5230", "#FF4FC3", "#FF4D5E", "#9A8CFF", "#6A7FA8", "#DDEBFF", "#2B3A4A" };
        UIElement[] mapKit = new UIElement[0]; DockPanel desk; public Game G { get; private set; } MapBook book; int at; readonly MapCanvas map = new MapCanvas(); readonly ComboBox games = new ComboBox { Width = 170, Height = 32, ToolTip = "Игра" }, levels = new ComboBox { Width = 150, Height = 32, ToolTip = "Уровень" };
        readonly Button undo = Btn("↶", "Отменить (Ctrl+Z)"), redo = Btn("↷", "Вернуть (Ctrl+Y)"), play = Btn("Играть", "Сохранить карту и запустить игру (F5)"), more = Btn("Уровень ▾", "Добавить, скопировать или убрать уровень"); readonly CheckBox snap = new CheckBox { Content = "По сетке", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0) }, on = new CheckBox { Content = "Играть карту", ToolTip = "Включено: «Играть» запускает эту карту. Выключено: готовую сцену, которую меняет ИИ", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0) };
        readonly StackPanel sets = new StackPanel(), side = new StackPanel(); readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left }); readonly TextBox ask = new TextBox { MinHeight = 74, MaxHeight = 260, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 20000, Padding = new Thickness(12, 9, 12, 9), VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AllowDrop = true }; readonly Button send = Btn("Передать", "Отправить в сессию этой игры (Ctrl+Enter)");
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }, watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; bool filling, dirty, shut, wait; DateTime stamp; string hero = ""; Border picked; string sideFor = "";
        static readonly string[][] Tones = { new[] { "side", "2D сбоку" }, new[] { "top", "2D сверху" }, new[] { "3d", "3D" } };

        static Button Btn(string s, string tip) { var b = new Button { Content = s, Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0), ToolTip = tip, Focusable = false }; AutomationProperties.SetName(b, tip); return b; }
        static TextBlock Word(string s, double top) { return new TextBlock { Text = s, FontSize = 13, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 4) }; }

        public EngineWindow(Game g) : base("Создание игр", true)
        {
            Width = 1240; Height = 780; MinWidth = 820; MinHeight = 520; AutomationProperties.SetName(games, "Игра"); AutomationProperties.SetName(levels, "Уровень"); AutomationProperties.SetName(ask, "Просьба ИИ об этой игре"); play.Foreground = Brushes.White; play.Background = Still(Hue.Rgb(0x5C, 0x1E, 0x46));
            var all = Btn("‹ Проекты", "Все ваши игры и новая игра"); all.Click += delegate { Home(); }; var etc = Btn("Ещё", "Звуки, меню, иконка, пульт и папка этой игры"); etc.Click += delegate { App.ShowGames(G); }; var fit = Btn("Вся карта", "Показать уровень целиком (Ctrl+0)"); fit.Click += delegate { map.Fit(); map.Focus(); };
            var top = new WrapPanel(); foreach (UIElement e in new UIElement[] { all, games, play, etc, levels, more, undo, redo, fit, snap, on }) { ((FrameworkElement)e).Margin = new Thickness(0, 0, 8, 8); top.Children.Add(e); }
            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) }; snapBtn.Click += delegate { Shoot(); }; CommandManager.AddPreviewExecutedHandler(ask, delegate(object o, ExecutedRoutedEventArgs e) { if (e.Command == ApplicationCommands.Paste && Paste1()) e.Handled = true; }); CommandManager.AddPreviewCanExecuteHandler(ask, delegate(object o, CanExecuteRoutedEventArgs e) { if (e.Command != ApplicationCommands.Paste) return; try { if (Clipboard.ContainsImage() || Clipboard.ContainsFileDropList()) { e.CanExecute = true; e.Handled = true; } } catch (System.Runtime.InteropServices.COMException) { } }); var acts = new StackPanel { Margin = new Thickness(8, 0, 0, 0), Width = 150 }; DockPanel.SetDock(acts, Dock.Right); foreach (Button b in new[] { send, snapBtn, addBtn }) { b.Margin = new Thickness(0, 0, 0, 6); b.HorizontalAlignment = HorizontalAlignment.Stretch; acts.Children.Add(b); } send.Background = play.Background; send.Foreground = Brushes.White; foot.Children.Add(acts); addBtn.Click += delegate { Pick1(); }; var hint = new TextBlock { Text = "Что изменить в игре? Можно подробно, с фото и файлами: перетащите их сюда или вставьте через Ctrl+V", Foreground = Dim, IsHitTestVisible = false, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 10, 14, 0) }; var line = new Grid(); line.Children.Add(ask); line.Children.Add(hint); ask.TextChanged += delegate { hint.Visibility = ask.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; }; foot.Children.Add(line);
            Func<UIElement, double, Border> pane = (e, w) => new Border { Width = w, Background = Pane, CornerRadius = new CornerRadius(16), Padding = new Thickness(12, 8, 6, 8), Child = new ScrollViewer { Content = e, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false } };
            var left = pane(sets, 224); var right = pane(side, 252); left.Margin = new Thickness(0, 0, 10, 0); right.Margin = new Thickness(10, 0, 0, 0); var mid = new Border { CornerRadius = new CornerRadius(16), Background = Pane, Child = stack, ClipToBounds = true }; stack.Children.Add(map); stack.Children.Add(real); stack.Children.Add(cover); mapKit = new UIElement[] { levels, more, undo, redo, fit, snap };
            var body = new DockPanel(); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(status, Dock.Bottom); DockPanel.SetDock(foot, Dock.Bottom); DockPanel.SetDock(pics, Dock.Bottom); DockPanel.SetDock(left, Dock.Left); DockPanel.SetDock(right, Dock.Right); foreach (UIElement e in new UIElement[] { top, status, foot, pics, left, right, mid }) body.Children.Add(e); body.Children.Remove(status); DockPanel.SetDock(status, Dock.Bottom); desk = body; var root = new Grid(); root.Children.Add(body); HomeSetup(root); SceneSetup(mid, left, right); var whole = new DockPanel(); whole.Children.Add(status); whole.Children.Add(root); Body = whole;
            undo.Click += delegate { map.Undo(); map.Focus(); }; redo.Click += delegate { map.Redo(); map.Focus(); }; snap.Click += delegate { map.Snap = snap.IsChecked == true; }; on.Click += delegate { book.On = on.IsChecked == true; Real(); Soon(); if (book.On) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(map.Fit)); }; play.Click += delegate { Play(); }; more.Click += delegate { More(); }; send.Click += delegate { Send(); }; ask.PreviewDragOver += Over; PreviewDrop += Dropped; AllowDrop = true; ask.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { e.Handled = true; Send(); } };
            games.SelectionChanged += delegate { var x = games.SelectedItem as ComboBoxItem; if (!filling && x != null) { string d = (string)x.Tag; Game n = Games.All().FirstOrDefault(q => q.Dir == d); if (n != null) Open(n); } }; levels.SelectionChanged += delegate { if (!filling && levels.SelectedIndex >= 0) { Keep(); Show1(levels.SelectedIndex); } };
            map.Changed += delegate { book.Maps[at] = map.Level; Soon(); Look(); Side(false); }; map.Picked += delegate { Side(false); }; map.BrushOff += delegate { Mark(null); };
            save.Tick += delegate { save.Stop(); Store(); }; watch.Tick += delegate { Watch(); }; watch.Start(); Closing += delegate { Keep(); }; Closed += delegate { shut = true; save.Stop(); watch.Stop(); };
            PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.F5 && !AtHome) { e.Handled = true; Play(); } }; Loaded += delegate { if (G != null) { map.Focus(); map.Fit(); } }; if (g != null) Open(g); else Home();
        }
        static string LastFile { get { return Path.Combine(Games.Root, ".last"); } } public static string Last { get { try { return File.Exists(LastFile) ? File.ReadAllText(LastFile).Trim() : ""; } catch (IOException) { return ""; } } }
        void Say(string s) { status.Text = s; status.Margin = new Thickness(0, 8, 0, 0); status.Visibility = s.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }

        public void Open(Game g)
        {
            Curtain(true); Desk(); if (G != null) Keep(); Clear1(); MapBook b; try { b = MapBook.Load(g); } catch (Exception ex) { Say(ex.Message); List(); return; } G = g; book = b; dirty = false; stamp = Stamp(); Say(""); try { SongStore.Write(LastFile, g.Dir); } catch (Exception) { } List(); on.IsChecked = b.On; send.Content = "Передать " + g.With.Name; Show1(0); Real(); if (!b.On) Say("Эта игра написана кодом и карту не использует. Чтобы собрать уровень самой, включите «Играть карту»");
        }
        void List() { filling = true; games.Items.Clear(); foreach (Game x in Games.All().Where(x => !x.Far)) { var i = new ComboBoxItem { Content = x.Name, Tag = x.Dir }; games.Items.Add(i); if (G != null && x.Dir == G.Dir) games.SelectedItem = i; } filling = false; }
        void Show1(int i)
        {
            at = Math.Max(0, Math.Min(book.Maps.Count - 1, i)); filling = true; levels.Items.Clear(); for (int k = 0; k < book.Maps.Count; k++) levels.Items.Add((k + 1) + ". " + book.Maps[k].Name); levels.SelectedIndex = at; filling = false; Mark(null); map.Open(book.Maps[at]); Shelf(); Look(); Side(true);
        }
        void Look() { undo.IsEnabled = map.CanUndo; redo.IsEnabled = map.CanRedo; if (levels.SelectedIndex >= 0 && (string)levels.SelectedItem != (at + 1) + ". " + map.Level.Name) { filling = true; levels.Items[at] = (at + 1) + ". " + map.Level.Name; levels.SelectedIndex = at; filling = false; } if (hero != map.Level.View) Shelf(); }

        // ---- запись ----
        DateTime Stamp() { try { return MapBook.Has(G) ? File.GetLastWriteTimeUtc(MapBook.PathOf(G)) : DateTime.MinValue; } catch (IOException) { return stamp; } }
        void Soon() { dirty = true; save.Stop(); save.Start(); }
        void Keep() { save.Stop(); if (dirty) Store(); }
        bool Store() { try { book.Maps[at] = map.Level; book.Save(G); dirty = false; stamp = Stamp(); return true; } catch (Exception ex) { Say("Карта не сохранилась: " + ex.Message); return false; } }
        // Карту мог поменять ИИ: тогда показываем новую.
        void Watch()
        {
            if (shut || G == null || dirty || wait) return; if (!Playing) play.Content = Games.Runs(G) ? "Закрыть игру" : "Играть"; DateTime t = Stamp(); if (t == stamp) return; stamp = t; if (t == DateTime.MinValue) return;
            try { var b = MapBook.Load(G); if (b.Text() == book.Text()) return; book = b; on.IsChecked = b.On; Show1(at); Real(); Say("Карту изменил ИИ, показываю новую"); } catch (Exception ex) { Say(ex.Message); }
        }

        // ---- наборы ----
        void Mark(Border b) { if (picked != null) picked.Background = Card; picked = b; if (b != null) b.Background = Lit; else if (map.Brush != null) map.Brush = null; }
        void Shelf()
        {
            hero = map.Level.View; sets.Children.Clear(); Mark(null); foreach (string g in MapSet.Groups)
            {
                var l = MapSet.Sets.Where(s => s.Group == g && s.For(hero)).ToList(); if (l.Count == 0) continue; sets.Children.Add(new TextBlock { Text = g, Foreground = Brushes.White, FontSize = 15, Margin = new Thickness(2, sets.Children.Count == 0 ? 2 : 10, 0, 6) }); var w = new WrapPanel(); sets.Children.Add(w); foreach (MapSet s in l) w.Children.Add(Tile(s));
            }
        }
        Border Tile(MapSet s)
        {
            var p = new StackPanel(); p.Children.Add(new Image { Source = Small(s.Items()), Width = 72, Height = 46, Stretch = Stretch.Uniform, Margin = new Thickness(0, 6, 0, 2) }); p.Children.Add(new TextBlock { Text = s.Name, Foreground = Brushes.White, FontSize = 11, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 6) });
            var b = new Border { Width = 92, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(12), Background = Card, Child = p, Cursor = Cursors.Hand, ToolTip = s.Name + ". Щелчок берёт набор, щелчок по карте ставит. Или перетащите сразу" }; AutomationProperties.SetName(b, "Набор: " + s.Name); Point from = new Point(); bool down = false;
            b.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { from = e.GetPosition(this); down = true; b.CaptureMouse(); e.Handled = true; };
            b.MouseMove += delegate(object o, MouseEventArgs e) { if (!down) return; Point q = e.GetPosition(this); if (map.Brush == null && (q - from).Length > 8) { Mark(b); map.Brush = s.Items(); } if (map.Brush != null) map.Hover(e.GetPosition(map)); };
            b.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e)
            {
                if (!down) return; down = false; b.ReleaseMouseCapture(); e.Handled = true; Point q = e.GetPosition(map); bool far = (e.GetPosition(this) - from).Length > 8;
                if (far) { var set = map.Brush; map.Brush = null; Mark(null); if (set != null && q.X >= 0 && q.Y >= 0 && q.X <= map.ActualWidth && q.Y <= map.ActualHeight) map.Put(set, q); } else if (picked == b) { map.Brush = null; Mark(null); } else { Mark(b); map.Brush = s.Items(); } map.Focus();
            };
            b.LostMouseCapture += delegate { down = false; }; return b;
        }
        internal static ImageSource Small(List<MapItem> l)
        {
            var g = new DrawingGroup(); double a = 1e9, b = 1e9, c = -1e9, d = -1e9; foreach (MapItem t in l) { Rect r = t.Bounds(); a = Math.Min(a, r.X); b = Math.Min(b, r.Y); c = Math.Max(c, r.Right); d = Math.Max(d, r.Bottom); } double k = Math.Max(Math.Max((c - a) / 72, (d - b) / 46), .02);
            foreach (MapItem t in l) { var q = t.Points(); var f = new StreamGeometry(); using (var z = f.Open()) { z.BeginFigure(new Point(q[0].X, -q[0].Y), true, true); z.PolyLineTo(q.Skip(1).Select(p => new Point(p.X, -p.Y)).ToList(), true, true); } f.Freeze(); Color u = Thing.Hex(t.C, Colors.White); if (t.Role == "water") u.A = 150; g.Children.Add(new GeometryDrawing(Still(u), new Pen(Still(Color.FromArgb(120, 255, 255, 255)), k), f)); if (t.Dx != 0 || t.Dy != 0) g.Children.Add(new GeometryDrawing(null, new Pen(Still(Colors.White), k * 1.5) { DashStyle = DashStyles.Dash }, new LineGeometry(new Point(t.X, -t.Y), new Point(t.X + t.Dx / 3, -t.Y - t.Dy / 3)))); }
            g.Freeze(); var i = new DrawingImage(g); i.Freeze(); return i;
        }

        // ---- свойства справа ----
        readonly List<Action> refresh = new List<Action>();
        void Side(bool force)
        {
            var l = map.Chosen(); bool he = map.Sel.Contains(MapCanvas.HeroId); string sign = map.Level.View + "|" + (l.Count == 0 ? he ? "hero" : "level" : l.Count == 1 ? "one" + (l[0].Role == "move" || l[0].Role == "foe") : "many"); if (force || sign != sideFor) { sideFor = sign; Build(l, he); } foreach (Action a in refresh) a();
        }
        static string Num(double v) { return Math.Round(v, 2).ToString("0.##", CultureInfo.GetCultureInfo("ru-RU")); }
        // Поле с числом: Enter или уход из поля применяют, колёсико меняет.
        FrameworkElement Field(string name, Func<double> get, Action<double, string> set, double step, double min, double max)
        {
            var t = new TextBox { Height = 30, Width = 74, HorizontalContentAlignment = HorizontalAlignment.Right }; AutomationProperties.SetName(t, name); Action show = delegate { if (!t.IsKeyboardFocused) t.Text = Num(get()); }; refresh.Add(show);
            Action<double, string> put = delegate(double v, string mark) { v = Math.Max(min, Math.Min(max, v)); if (Math.Abs(v - get()) > 1e-6) set(v, mark); }; Action take = delegate { double v; if (double.TryParse(t.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) && t.Text != Num(get())) put(v, ""); };
            t.LostKeyboardFocus += delegate { take(); t.Text = Num(get()); }; t.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; take(); t.Text = Num(get()); t.SelectAll(); } else if (e.Key == Key.Escape) { e.Handled = true; t.Text = Num(get()); map.Focus(); } };
            t.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e) { if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) return; e.Handled = true; put(Math.Round((get() + (e.Delta > 0 ? step : -step)) / step) * step, name); if (t.IsKeyboardFocused) t.Text = Num(get()); };
            var d = new DockPanel { Margin = new Thickness(0, 0, 0, 6) }; DockPanel.SetDock(t, Dock.Right); d.Children.Add(t); d.Children.Add(new TextBlock { Text = name, Foreground = Dim, FontSize = 13, VerticalAlignment = VerticalAlignment.Center }); return d;
        }
        FrameworkElement Choice(string name, string[][] all, Func<string> get, Action<string> set)
        {
            var c = new ComboBox { Height = 32, Margin = new Thickness(0, 0, 0, 8) }; foreach (string[] x in all) c.Items.Add(x[1]); AutomationProperties.SetName(c, name); c.ToolTip = name; bool own = false; refresh.Add(delegate { own = true; c.SelectedIndex = Array.FindIndex(all, x => x[0] == get()); own = false; }); c.SelectionChanged += delegate { if (!own && c.SelectedIndex >= 0) set(all[c.SelectedIndex][0]); }; return c;
        }
        FrameworkElement Paint(string name, Func<string> get, Action<string> set)
        {
            var p = new StackPanel(); p.Children.Add(Word(name, 4)); var w = new WrapPanel(); foreach (string h in Paints) { string q = h; var b = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Still(Thing.Hex(h, Colors.White)), Margin = new Thickness(0, 0, 5, 5), Cursor = Cursors.Hand, ToolTip = h }; AutomationProperties.SetName(b, name + " " + h); b.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; set(q); }; refresh.Add(delegate { b.Opacity = string.Equals(get(), q, StringComparison.OrdinalIgnoreCase) ? 1 : .72; b.RenderTransformOrigin = new Point(.5, .5); b.RenderTransform = new ScaleTransform(b.Opacity == 1 ? 1.18 : 1, b.Opacity == 1 ? 1.18 : 1); }); w.Children.Add(b); } p.Children.Add(w);
            var f = new ColorField { Height = 44, Margin = new Thickness(0, 2, 0, 8), ToolTip = "Любой цвет" }; f.Chosen += delegate(Color c) { set(Thing.Hex(c)); }; p.Children.Add(f); return p;
        }
        FrameworkElement Row(params Button[] all) { var w = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) }; foreach (Button b in all) { b.Height = 30; b.Padding = new Thickness(9, 0, 9, 0); b.Margin = new Thickness(0, 0, 6, 6); w.Children.Add(b); } return w; }
        Button Act(string s, string tip, Action a) { var b = Btn(s, tip); b.Click += delegate { a(); map.Focus(); }; return b; }
        MapItem First { get { return map.Chosen().FirstOrDefault() ?? new MapItem(); } }
        void Set(string mark, Action<MapItem> f) { map.Edit(x => x.With(f), mark); }
        void Build(List<MapItem> l, bool he)
        {
            refresh.Clear(); side.Children.Clear(); Action<UIElement> add = e => side.Children.Add(e); bool solid = map.Level.View == "3d"; add(new TextBlock { Text = l.Count == 0 ? he ? "Игрок" : "Уровень" : l.Count == 1 ? "Фигура" : "Выделено", Foreground = Brushes.White, FontSize = 16, Margin = new Thickness(0, 2, 0, 8) });
            if (l.Count == 0 && he)
            {
                add(Choice("Кто игрок", MapHero.Kinds, () => map.Level.Hero.Kind, v => map.EditHero(h => h.With(x => x.Kind = v), ""))); if (solid) add(Choice("Камера", GameStart.Views, () => map.Level.Hero.Cam, v => map.EditHero(h => h.With(x => x.Cam = v), "")));
                add(Field("Вправо, м", () => map.Level.Hero.X, (v, m) => map.EditHero(h => h.With(x => x.X = v), m), .5, -5000, 5000)); add(Field(map.Level.View == "side" ? "Вверх, м" : "Вглубь, м", () => map.Level.Hero.Y, (v, m) => map.EditHero(h => h.With(x => x.Y = v), m), .5, -5000, 5000)); add(Field("Поворот, °", () => map.Level.Hero.A, (v, m) => map.EditHero(h => h.With(x => x.A = MapItem.Turned(v)), m), 15, -360, 720)); return;
            }
            if (l.Count == 0)
            {
                var name = new TextBox { Height = 32, MaxLength = 60, Margin = new Thickness(0, 0, 0, 8) }; AutomationProperties.SetName(name, "Название уровня"); refresh.Add(delegate { if (!name.IsKeyboardFocused) name.Text = map.Level.Name; }); Action keep = delegate { string s = name.Text.Trim(); if (s.Length > 0 && s != map.Level.Name) map.EditLevel(x => x.Name = s, ""); }; name.LostKeyboardFocus += delegate { keep(); name.Text = map.Level.Name; }; name.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; keep(); map.Focus(); } }; add(name);
                add(Choice("Вид уровня", Tones, () => map.Level.View, v => map.EditLevel(x => x.View = v, ""))); add(Choice("Кто игрок", MapHero.Kinds, () => map.Level.Hero.Kind, v => map.EditHero(h => h.With(x => x.Kind = v), "")));
                add(Field("Ширина, м", () => map.Level.W, (v, m) => map.EditLevel(x => x.W = v, m), 5, 5, 1000)); add(Field(map.Level.View == "side" ? "Высота, м" : "Глубина, м", () => map.Level.H, (v, m) => map.EditLevel(x => x.H = v, m), 5, 5, 1000)); if (map.Level.View != "top") add(Field("Тяжесть", () => map.Level.Gravity, (v, m) => map.EditLevel(x => x.Gravity = v, m), 1, 0, 60));
                add(Paint("Небо", () => map.Level.Sky, v => map.EditLevel(x => x.Sky = v, "sky"))); add(Paint(map.Level.View == "side" ? "Горы вдали" : "Пол", () => map.Level.Ground, v => map.EditLevel(x => x.Ground = v, "ground")));
                add(Word("Щёлкните набор слева, потом место на карте. Колёсико меняет масштаб, пробел с мышью двигает карту, R поворачивает.", 8)); return;
            }
            if (l.Count > 1) add(Word("Фигур: " + l.Count + ". Их можно двигать и крутить вместе.", 0)); add(Choice("Что делает", MapItem.Roles, () => map.Chosen().Select(x => x.Role).Distinct().Count() == 1 ? First.Role : "", v => Set("", x => { x.Role = v; if (v == "move" && x.Dx == 0 && x.Dy == 0) x.Dx = 5; })));
            if (l.Count == 1)
            {
                add(Choice("Вид фигуры", MapItem.Shapes, () => First.S, v => Set("", x => { x.S = v; if (x.Round) x.W = x.H = Math.Max(x.W, x.H); }))); add(Field("Вправо, м", () => First.X, (v, m) => Set(m, x => x.X = v), .5, -5000, 5000)); add(Field(map.Level.View == "side" ? "Вверх, м" : "Вглубь, м", () => First.Y, (v, m) => Set(m, x => x.Y = v), .5, -5000, 5000));
                add(Field("Ширина, м", () => First.W, (v, m) => Set(m, x => { x.W = v; if (x.Round) x.H = v; }), .5, .1, 2000)); add(Field(map.Level.View == "side" ? "Высота, м" : "Глубина, м", () => First.H, (v, m) => Set(m, x => { x.H = v; if (x.Round) x.W = v; }), .5, .1, 2000)); add(Field("Поворот, °", () => First.A, (v, m) => Set(m, x => x.A = MapItem.Turned(v)), 15, -360, 720));
                if (First.Role == "move" || First.Role == "foe") { add(Word("Путь: сколько проехать и с какой скоростью", 4)); add(Field("Вправо", () => First.Dx, (v, m) => Set(m, x => x.Dx = v), .5, -500, 500)); add(Field(map.Level.View == "side" ? "Вверх" : "Вглубь", () => First.Dy, (v, m) => Set(m, x => x.Dy = v), .5, -500, 500)); add(Field("Скорость, м/с", () => First.Sp, (v, m) => Set(m, x => x.Sp = v), .5, .1, 50)); }
            }
            if (solid) { add(Field("Высота, м", () => First.T, (v, m) => Set(m, x => x.T = v), .5, .1, 500)); add(Field("Над полом, м", () => First.Z, (v, m) => Set(m, x => x.Z = v), .5, -100, 500)); }
            add(Row(Act("−90°", "Повернуть на 90° по часовой стрелке", () => map.Turn(-90)), Act("−15°", "Повернуть на 15° по часовой стрелке", () => map.Turn(-15)), Act("+15°", "Повернуть на 15° против часовой стрелки (R)", () => map.Turn(15)), Act("+90°", "Повернуть на 90° против часовой стрелки", () => map.Turn(90)), Act("Отразить", "Зеркально по горизонтали", () => map.Flip())));
            add(Paint("Цвет", () => First.C, v => Set("paint", x => x.C = v))); add(Row(Act("Копия", "Сделать копию (Ctrl+D)", () => map.Duplicate()), Act("Выше", "Рисовать поверх остальных", () => map.Raise(true)), Act("Ниже", "Рисовать под остальными", () => map.Raise(false)), Act("Удалить", "Удалить (Delete)", () => map.Delete())));
        }

        // ---- снимки к просьбе ----
        readonly Button snapBtn = Btn("Снимок ▾", "Приложить снимок карты или игры к просьбе"); readonly Grid stack = new Grid(); readonly Border cover = new Border { Visibility = Visibility.Collapsed, Background = Still(Hue.Rgb(0x06, 0x0B, 0x14)), Padding = new Thickness(12) }; readonly WrapPanel pics = new WrapPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed }; readonly List<ShotMark> shots = new List<ShotMark>(); const int MostShots = 6;
        void Shoot()
        {
            var m = new ContextMenu { PlacementTarget = snapBtn, Placement = PlacementMode.Top }; Action<string, bool, Action> add = (s, can, a) => { var i = new MenuItem { Header = s, IsEnabled = can }; i.Click += delegate { a(); }; m.Items.Add(i); }; bool runs = G != null && Games.Runs(G);
            bool plain = real.Visibility == Visibility.Visible; BitmapSource last = plain ? LookPic(G) as BitmapSource : null; if (!plain) add("Карта, как сейчас видно", true, () => Take1(OfMap())); else if (last != null) add("Игра, как видно на картинке", true, () => Take1(last)); add(runs ? "Запущенная игра" : "Запущенная игра (сначала нажмите «Играть»)", runs, OfGame); bool has = false; try { has = Clipboard.ContainsImage(); } catch (System.Runtime.InteropServices.COMException) { } add("Картинка из буфера обмена (Ctrl+V)", has, delegate { Paste1(); }); m.IsOpen = true;
        }
        internal BitmapSource OfMap() { double w = Math.Max(1, map.ActualWidth), h = Math.Max(1, map.ActualHeight); var v = new DrawingVisual(); using (var d = v.RenderOpen()) d.DrawRectangle(new VisualBrush(map) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h)); var b = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b; }
        async void OfGame()
        {
            Game g = G; byte[] b = null; try { b = await Task.Run(() => Seen.Shot(Games.Window(g))); } catch (Exception) { } if (shut || G != g) return; if (b == null) { Say("Окно игры не снялось: оно свёрнуто или ещё не открылось"); return; } Take1(ShotMark.Read(b));
        }
        bool Paste1() { try { if (Clipboard.ContainsFileDropList()) { Attach(Clipboard.GetFileDropList().Cast<string>()); return true; } if (!Clipboard.ContainsImage()) return false; BitmapSource s = Clipboard.GetImage(); if (s == null) return false; Take1(ShotMark.Plain(new FormatConvertedBitmap(s, PixelFormats.Bgr24, null, 0))); return true; } catch (System.Runtime.InteropServices.COMException) { return false; } }
        internal void Take1(BitmapSource s) { if (shots.Count >= MostShots) { Say("К одной просьбе можно приложить до " + MostShots + " снимков"); return; } var x = new ShotMark(s); x.Drawn += Thumbs; shots.Add(x); Thumbs(); Look1(x); ask.Focus(); Say("Обведите на снимке нужное место и напишите внизу, что изменить"); }
        // Снимок крупно, на месте карты.
        void Look1(ShotMark x)
        {
            var was = cover.Child as DockPanel; if (was != null) was.Children.Clear(); cover.Child = null; cover.Visibility = x == null ? Visibility.Collapsed : Visibility.Visible; if (x == null) return; var back = Btn("Убрать линию", "Убрать последнюю линию"); back.Click += delegate { if (x.Back()) Thumbs(); }; var drop = Btn("Убрать снимок", "Не прикладывать этот снимок"); drop.Click += delegate { Drop2(x); }; var ok = Btn("Готово", "Закрыть снимок, он останется в просьбе"); ok.Click += delegate { Look1(null); };
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; foreach (Button b in new[] { ok, back, drop }) row.Children.Add(b); var p = new DockPanel(); DockPanel.SetDock(row, Dock.Bottom); p.Children.Add(row); p.Children.Add(x); cover.Child = p;
        }
        void Drop2(ShotMark x) { shots.Remove(x); Look1(null); Thumbs(); if (shots.Count == 0) Say(""); }
        void Clear1() { shots.Clear(); files.Clear(); Look1(null); Thumbs(); }
        void Thumbs()
        {
            pics.Children.Clear(); pics.Visibility = shots.Count + files.Count == 0 ? Visibility.Collapsed : Visibility.Visible; foreach (ShotMark one in shots) { ShotMark x = one; var i = new Image { Source = x.Made(), Height = 54, MaxWidth = 120, Stretch = Stretch.Uniform }; var b = new Button { Content = i, Height = 62, Padding = new Thickness(4), Margin = new Thickness(0, 0, 4, 0), Focusable = false, ToolTip = "Открыть снимок" }; AutomationProperties.SetName(b, "Снимок " + (shots.IndexOf(x) + 1)); b.Click += delegate { Look1(x); }; var d = Btn("×", "Убрать снимок " + (shots.IndexOf(x) + 1)); d.Padding = new Thickness(8, 0, 8, 0); d.Click += delegate { Drop2(x); }; pics.Children.Add(b); pics.Children.Add(d); } FileChips();
        }
        // ---- фото и файлы к просьбе ----
        readonly Button addBtn = Btn("Фото и файлы…", "Приложить фото или любые файлы"); readonly List<string> files = new List<string>(); const int MostFiles = 12; const long MostSize = 200L << 20;
        static bool Photo(string f) { return new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" }.Contains(Path.GetExtension(f).ToLowerInvariant()); }
        void Pick1() { var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Фото и файлы к просьбе", Filter = "Все файлы|*.*|Картинки|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp" }; if (d.ShowDialog(this) == true) Attach(d.FileNames); }
        void Over(object o, DragEventArgs e) { if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return; e.Effects = DragDropEffects.Copy; e.Handled = true; }
        void Dropped(object o, DragEventArgs e) { if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return; e.Handled = true; var l = e.Data.GetData(DataFormats.FileDrop) as string[]; if (l != null) Attach(l); }
        internal void Attach(IEnumerable<string> l)
        {
            string bad = ""; foreach (string f in l) { if (files.Contains(f, StringComparer.OrdinalIgnoreCase)) continue; if (Directory.Exists(f)) { bad = "Папку приложить нельзя, выберите файлы из неё"; continue; } if (!File.Exists(f)) { bad = "Файла уже нет: " + Path.GetFileName(f); continue; } if (new FileInfo(f).Length > MostSize) { bad = "Файл больше 200 МБ: " + Path.GetFileName(f); continue; } if (files.Count >= MostFiles) { bad = "К одной просьбе можно приложить до " + MostFiles + " файлов"; break; } files.Add(f); } Thumbs(); Say(bad); ask.Focus();
        }
        void FileChips()
        {
            foreach (string one in files.ToList())
            {
                string f = one, n = Path.GetFileName(f); UIElement look = null; if (Photo(f)) try { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelHeight = 108; i.UriSource = new Uri(f); i.EndInit(); i.Freeze(); look = new Image { Source = i, Height = 54, MaxWidth = 120, Stretch = Stretch.Uniform }; } catch (Exception) { } // не открылось как картинка: покажем название
                var b = new Button { Content = look ?? new TextBlock { Text = n, FontSize = 13, MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 8, 0) }, Height = 62, Padding = new Thickness(4), Margin = new Thickness(0, 0, 4, 6), Focusable = false, ToolTip = n }; AutomationProperties.SetName(b, "Файл " + n); b.Click += delegate { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + f + "\""); } catch (Exception ex) { Say(ex.Message); } };
                var d = Btn("×", "Убрать файл " + n); d.Padding = new Thickness(8, 0, 8, 0); d.Click += delegate { files.Remove(f); Thumbs(); }; pics.Children.Add(b); pics.Children.Add(d);
            }
        }
        // Копии в папке игры: ИИ видит именно то, что приложили, даже если исходный файл потом изменится.
        static List<string> Copies(Game g, List<string> from) { var l = new List<string>(); if (from.Count == 0) return l; string d = Path.Combine(g.Dir, "shots", "files-" + DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss")); Directory.CreateDirectory(d); foreach (string f in from) { string to = SongStore.Free(d, Path.GetFileName(f)); File.Copy(f, to); l.Add(to); } return l; }

        // Снимки ложатся в папку игры, там их видит её сессия. Старше 30 дней убираем.
        List<string> Files()
        {
            var l = new List<string>(); if (shots.Count == 0) return l; string d = Path.Combine(G.Dir, "shots"); Directory.CreateDirectory(d); foreach (string f in Directory.GetFiles(d, "shot-*.png")) try { if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-30)) File.Delete(f); } catch (IOException) { } string t = DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss"); for (int i = 0; i < shots.Count; i++) { string f = Path.Combine(d, "shot-" + t + "-" + (i + 1) + ".png"); shots[i].Save(f); l.Add(f); } return l;
        }

        // ---- уровни, запуск, ИИ ----
        void More()
        {
            var m = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Bottom }; Action<string, Action> add = (s, a) => { var i = new MenuItem { Header = s }; i.Click += delegate { a(); }; m.Items.Add(i); };
            foreach (string[] v in Tones) { string k = v[0]; add("Новый уровень: " + v[1], delegate { Keep(); book.Maps.Insert(at + 1, MapLevel.Fresh(k, "Уровень " + (book.Maps.Count + 1))); Show1(at + 1); Soon(); }); } add("Копия этого уровня", delegate { Keep(); MapLevel c = map.Level.Copy(); c.Name = (c.Name.Length > 50 ? c.Name.Substring(0, 50) : c.Name) + " копия"; book.Maps.Insert(at + 1, c); Show1(at + 1); Soon(); });
            if (at > 0) add("Раньше в игре", delegate { Shift1(-1); }); if (at < book.Maps.Count - 1) add("Позже в игре", delegate { Shift1(1); }); if (book.Maps.Count > 1) add("Убрать уровень…", delegate { if (!Confirm(this, "Убрать уровень «" + map.Level.Name + "»? Вернуть его будет нельзя.", "Убрать")) return; Drop1(); }); m.IsOpen = true;
        }
        void Shift1(int by) { Keep(); MapLevel x = book.Maps[at]; book.Maps.RemoveAt(at); book.Maps.Insert(at + by, x); Show1(at + by); Soon(); }
        internal void Drop1() { book.Maps.RemoveAt(at); int n = Math.Max(0, at - 1); at = n; Show1(n); Soon(); }
        async void Play()
        {
            if (wait || G == null) return; if (Playing) { Curtain(true); return; } if (Games.Runs(G)) { Games.Stop(G); return; } save.Stop(); if (!Store()) return; Game g = G; wait = true; play.IsEnabled = false; Say("Собираю игру…"); string bad = "";
            try { await Task.Run(delegate { MapCode.Lay(g); Games.Play(g, delegate { }); }); bad = Games.Bad(g); } catch (Exception ex) { bad = ex.Message; } wait = false; play.IsEnabled = true; if (shut) { Games.Stop(g); return; } if (bad.Length == 0 && book.On && !MapCode.Wired(g)) bad = "ИИ изменил запуск игры, карта к нему не подключилась. Попросите его вернуть в Main.java строку new GameMenu(() -> GameMap.game(MyGame::new))"; Say(bad.Length > 0 ? "Игра не собралась: " + (bad.Length > 500 ? bad.Substring(0, 500) + "…" : bad) : "Открываю игру…"); if (Games.Runs(g) && G == g && !AtHome) Stage(g);
        }
        async void Send()
        {
            string s = ask.Text.Trim(); if (wait || G == null || s.Length == 0 && shots.Count == 0 && files.Count == 0) return; if (s.Length == 0) { Say("Напишите, что с этим сделать"); ask.Focus(); return; } Keep(); Game g = G; send.IsEnabled = false; Say("Передаю " + g.With.Name + "…"); string bad = ""; string about = "Открыт редактор карты, уровень " + (at + 1) + " «" + map.Level.Name + "». Карта лежит в assets/map.json, её устройство описано в core/GameMap.java. Если просьба про карту, меняй map.json, уже стоящее без причины не трогай.\n"; var sel = map.Chosen(); if (sel.Count > 0) about += "Выделены фигуры с номерами i: " + string.Join(", ", sel.Take(40).Select(x => x.Id)) + ".\n"; if (map.Sel.Contains(MapCanvas.HeroId)) about += "Выделен игрок.\n"; List<string> made; List<string> extra; Game to = G; var from = files.ToList(); try { made = Files(); extra = await Task.Run(() => Copies(to, from)); } catch (Exception ex) { Say("Файлы не приложились: " + ex.Message); send.IsEnabled = true; return; } if (made.Count > 0) about += "К просьбе приложены снимки, открой и посмотри их. Жёлтым обведено место, о котором речь:\n" + string.Join("\n", made) + "\n"; if (extra.Count > 0) about += "Приложены фото и файлы, посмотри их. Нужные игре скопируй в assets под простым именем латиницей:\n" + string.Join("\n", extra) + "\n"; about += "\n";
            try { await Task.Run(delegate { MapCode.Lay(g); if (!MapBook.Has(g)) book.Save(g); Games.Ask(g, about + s); }); } catch (Exception ex) { bad = ex.Message; } if (shut) return; send.IsEnabled = true; if (bad.Length == 0 && G == g) { ask.Clear(); Clear1(); } stamp = Stamp(); Say(bad.Length > 0 ? bad : g.With.Name + " работает над игрой. Если изменится карта, она обновится здесь сама");
        }
    }
}
