// «Рисование»: бесконечное полотно, кисти, фигуры со стрелками и круги инструментов вокруг кисти.
// Всё делается обычной мышью, поэтому джойстик с пульта телефона рисует так же, как она.
// Левая кнопка рисует, прокрутка меняет размер, правая открывает круг инструментов, средняя круг цветов, Ctrl и прокрутка приближают полотно.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    // Полотно: у каждого предмета своя картинка, заново рисуется только то, что изменилось.
    class Board1 : FrameworkElement
    {
        class Slot { public Thing T; public double[] P; public bool White; public DrawingVisual V; }
        readonly VisualCollection own; readonly DrawingVisual paper = new DrawingVisual(), live = new DrawingVisual(); readonly ContainerVisual scene = new ContainerVisual(), top = new ContainerVisual(); readonly Dictionary<int, Slot> slots = new Dictionary<int, Slot>(); int[] shown = new int[0]; bool white; double z = 1, ox, oy; public int Drawn;
        public Board1() { own = new VisualCollection(this) { paper, scene, top }; top.Children.Add(live); IsHitTestVisible = false; ClipToBounds = true; }
        protected override int VisualChildrenCount { get { return own.Count; } } protected override Visual GetVisualChild(int i) { return own[i]; }
        public void Sync(List<Thing> l, bool w)
        {
            Dictionary<int, Thing> map = Look.Map(l); var ids = new int[l.Count]; for (int i = 0; i < l.Count; i++)
            {
                Thing t = l[i]; ids[i] = t.Id; double[] p = Look.Ends(t, map); Slot s; if (!slots.TryGetValue(t.Id, out s)) slots[t.Id] = s = new Slot { V = new DrawingVisual() };
                if (s.T == t && (s.P == p || s.P.SequenceEqual(p)) && (s.White == w || t.K != "erase")) { s.White = w; continue; } s.T = t; s.P = p; s.White = w; using (DrawingContext d = s.V.RenderOpen()) Look.Draw(d, t, p, w, dots); Drawn++;
            }
            if (!ids.SequenceEqual(shown)) { scene.Children.Clear(); foreach (int i in ids) scene.Children.Add(slots[i].V); shown = ids; if (slots.Count > ids.Length) { var keep = new HashSet<int>(ids); foreach (int k in slots.Keys.Where(k => !keep.Contains(k)).ToList()) slots.Remove(k); } }
            if (white != w) { white = w; Paper(); }
        }
        public void Live(Thing t, double[] p) { using (DrawingContext d = live.RenderOpen()) if (t != null) Look.Draw(d, t, p, white, dots); }
        public void View(double k, double x, double y) { z = k; ox = x; oy = y; var m = new MatrixTransform(k, 0, 0, k, x, y); m.Freeze(); scene.Transform = top.Transform = m; Paper(); }
        // Та же сетка для ластика, но в точках полотна: при сдвиге она едет вместе с ним, а при смене масштаба меняется сама.
        readonly GeometryDrawing dot1 = new GeometryDrawing(); readonly DrawingBrush dots = new DrawingBrush { TileMode = TileMode.Tile, Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewportUnits = BrushMappingMode.Absolute, ViewboxUnits = BrushMappingMode.Absolute }; double dotsAt; bool dotsWhite;
        static Color Dot(bool white) { return white ? Color.FromRgb(0xC4, 0xD0, 0xDC) : Color.FromRgb(0x2A, 0x3A, 0x52); }
        void Dots(double s, double q)
        {
            if (dotsAt == z && dotsWhite == white) return; dotsAt = z; dotsWhite = white; s /= z; q /= z; dot1.Brush = new SolidColorBrush(Dot(white)); dot1.Geometry = new EllipseGeometry(new Point(q, q), q, q); dots.Drawing = dot1; dots.Viewport = new Rect(-q, -q, s, s); dots.Viewbox = new Rect(0, 0, s, s);
        }
        void Paper()
        {
            var r = new Rect(RenderSize); using (DrawingContext d = paper.RenderOpen())
            {
                if (r.Width < 1 || r.Height < 1) return; d.DrawRectangle(new SolidColorBrush(white ? Look.White : Look.Dark), null, r); double s = 24 * z; while (s < 14) s *= 4; double q = s > 60 ? 1.4 : 1.1; Dots(s, q);
                var dot = new GeometryDrawing(new SolidColorBrush(Dot(white)), null, new EllipseGeometry(new Point(q, q), q, q)); d.DrawRectangle(new DrawingBrush(dot) { TileMode = TileMode.Tile, Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(ox % s - q, oy % s - q, s, s), ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, s, s) }, null, r);
            }
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); Paper(); }
    }

    partial class DrawWindow : NeoWindow
    {
        public const string Name1 = "Рисование"; // по этому заголовку пульт узнаёт окно: не менять
        // Порядок тот же, что в круге на телефоне.
        static readonly string[][] Kit1 = {
            new[]{"select","Выбор","M5,3.5L18.5,11L12.6,12.8L9.6,18.6Z"}, new[]{"pencil","Карандаш","M4,20L5.2,15.4L16,4.6L19.4,8L8.6,18.8Z M13.8,6.8L17.2,10.2"},
            new[]{"brush","Кисть","M19.5,3.5L10,13 M21,5L11.5,14.5 M9.8,12.8C6.5,12.2 6.8,16 3.5,19.5C7.5,20.8 12.2,19.5 11.7,14.7"}, new[]{"nib","Перо","M12,20.5L6.5,12.5L9.5,4H14.5L17.5,12.5Z M12,20.5V12.6 M12,10A1.3,1.3 0 0 1 12,12.6A1.3,1.3 0 0 1 12,10Z"},
            new[]{"neon","Неон","M12,2.5V5.5 M12,18.5V21.5 M2.5,12H5.5 M18.5,12H21.5 M5.3,5.3L7.4,7.4 M16.6,16.6L18.7,18.7 M5.3,18.7L7.4,16.6 M16.6,7.4L18.7,5.3 M12,8.2A3.8,3.8 0 0 1 12,15.8A3.8,3.8 0 0 1 12,8.2Z"}, new[]{"marker","Маркер","M9,3.5H15V9.5L17,12.5V16H7V12.5L9,9.5Z M9,16V20.5L15,18.3V16"},
            new[]{"spray","Распылитель","M6,10.5H14V21H6Z M8.2,10.5V6.5H11.8V10.5 M15.5,6.5H15.6 M18,4.5H18.1 M18,8.5H18.1 M20.8,2.8H20.9 M20.8,6.5H20.9 M20.8,10.2H20.9"}, new[]{"dash","Пунктир","M3.5,17.5L7,14.5 M10.2,12.6L13.8,10.4 M17,8.8L20.5,6"}, new[]{"erase","Ластик","M8.5,19.5L3.5,14.5L13.5,4.5L20.5,11.5L12.5,19.5Z M8.5,9.5L15.5,16.5 M8.5,19.5H20.5"},
            new[]{"line","Линия","M4.5,19.5L19.5,4.5"}, new[]{"arrow","Стрелка","M4.5,19.5L19,5 M10.5,4.8H19.2V13.5"}, new[]{"rect","Прямоугольник","M5,6H19A1.5,1.5 0 0 1 20.5,7.5V16.5A1.5,1.5 0 0 1 19,18H5A1.5,1.5 0 0 1 3.5,16.5V7.5A1.5,1.5 0 0 1 5,6Z"}, new[]{"oval","Круг","M12,4A8,8 0 0 1 12,20A8,8 0 0 1 12,4Z"}, new[]{"rhomb","Ромб","M12,3L21,12L12,21L3,12Z"}, new[]{"tri","Треугольник","M12,4L21,19.5H3Z"},
            new[]{"text","Текст","M5,7V4.5H19V7 M12,4.5V19.5 M9,19.5H15"}, new[]{"fill","Заливка","M9.5,3.5L18,12L10.5,19.5L3,12L11,4.8 M3.2,12H18 M20.3,14.8C21.5,16.6 22,17.6 22,18.4A1.7,1.7 0 0 1 18.6,18.4C18.6,17.6 19.1,16.6 20.3,14.8Z"} };
        public static readonly string[] Pens = Kit1.Select(k => k[0]).ToArray(); static readonly Geometry[] Icons = Kit1.Select(k => Geometry.Parse(k[2])).ToArray(); static readonly int N = Kit1.Length;
        static readonly string[] Swatches = { "#22E6FF", "#3D8BFF", "#9B6BFF", "#FF3DA8", "#FF5C4D", "#FF9A3D", "#FFD23D", "#5CFF7A", "#FFFFFF", "#8A97A8", "#101522" }, Shades = { "голубой", "синий", "фиолетовый", "розовый", "красный", "оранжевый", "жёлтый", "зелёный", "белый", "серый", "чёрный" };
        public const double Least = 1, Most = 200, Whole = 1440, Far = .05, Close1 = 8; // Whole: столько единиц прокрутки даёт полный оборот края джойстика

        // ---- рисунок ----
        class Past1 { public List<Thing> L; public bool White; public string Why; public int At; }
        Sketch doc = Sketch.Fresh(); List<Thing> things = new List<Thing>(); readonly List<Past1> back = new List<Past1>(), forth = new List<Past1>(); int rev, savedRev, keptRev = -1; System.Threading.Tasks.Task writing; string writeBad; static List<Thing> clip = new List<Thing>();
        readonly HashSet<int> sel = new HashSet<int>();
        double z = 1, ox, oy; // точка полотна p видна на экране в p*z+o

        readonly Grid host = new Grid { Background = Brushes.Transparent, ClipToBounds = true, Focusable = true, FocusVisualStyle = null, Cursor = Cursors.None }; readonly Board1 board = new Board1(); readonly Halo halo; readonly Canvas over1 = new Canvas(); readonly Border picked; readonly Button fillB, textB, turnB;
        readonly TextBlock status = Plate(new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Left }); readonly Button[] pens = new Button[Kit1.Length]; readonly List<Button> dots = new List<Button>(); readonly Button undo, redo, paperB; readonly TextBox name = new TextBox { Width = 170, Height = 30, MaxLength = 80, Margin = new Thickness(6, 2, 6, 4), ToolTip = "Название рисунка" };
        readonly Slider size = new Slider { Minimum = 0, Maximum = 1, Width = 100, TickFrequency = .02, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Толщина линии или размер букв. Над полотном её меняет колёсико" };
        readonly DispatcherTimer auto = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) }, look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) }, hush = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        string pen = "brush"; Color color = (Color)ColorConverter.ConvertFromString("#22E6FF"); bool white, filling; double wide = 6, font = 24;
        enum Wheel1 { None, Tools, Colors } Wheel1 wheel; double turn, seen, hue, hueSeen; int spunAt, sizedAt = int.MinValue / 2, zoomedAt = int.MinValue / 2; // turn: сколько инструментов провернули; seen: где круг сейчас нарисован
        enum Act { None, Draw, Shape, Pan, Move, Size, End, Frame, Turn, Dial, Puck, Ring } Act act; Point at, first, last, from; bool over, down, wait, begun, moved; readonly List<Point> path = new List<Point>(); readonly List<double> pts = new List<double>(); Thing draft; int? endA; List<Thing> before; Rect box0; int grip; bool live; int liveAt, stillAt, cameAt = Environment.TickCount;
        TextBox edit; int editId; bool editNew; static DrawWindow current;

        public DrawWindow() : base(Name1, true)
        {
            current = this; Width = 1080; Height = 780; MinWidth = 440; MinHeight = 440; Growable(); halo = new Halo(this); disc1 = new PuckView(this);
            var root = new Grid(); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var tools = new WrapPanel(); for (int i = 0; i < N; i++) { string k = Pens[i]; pens[i] = Round1(Icons[i], Kit1[i][1]); pens[i].Click += delegate { Pick(k); }; tools.Children.Add(pens[i]); }
            var colors = new WrapPanel(); for (int i = 0; i < Swatches.Length; i++)
            {
                var c = (Color)ColorConverter.ConvertFromString(Swatches[i]); var b = new Button { Width = 27, Height = 34, Padding = new Thickness(0), Focusable = false, Tag = c, ToolTip = "Цвет: " + Shades[i], Content = new System.Windows.Shapes.Ellipse { Width = 18, Height = 18, Fill = new SolidColorBrush(c), Stroke = new SolidColorBrush(Color.FromArgb(0x70, 0xD8, 0xF6, 0xFF)), StrokeThickness = 1 } };
                AutomationProperties.SetName(b, "Цвет: " + Shades[i]); b.Click += delegate { Paint(c); }; dots.Add(b); colors.Children.Add(b);
            }
            undo = Word("\uE7A7", "Отменить (Ctrl+Z)"); undo.Click += delegate { Back1(true); }; redo = Word("\uE7A6", "Вернуть отменённое (Ctrl+Y)"); redo.Click += delegate { Back1(false); }; paperB = Word("\uE793", ""); paperB.Click += delegate { Paper(!white); };
            puckB = Round1(Geometry.Parse("M12,8A4,4 0 0 1 12,16A4,4 0 0 1 12,8Z M12,2.8A9.2,9.2 0 0 1 21.2,12 M12,21.2A9.2,9.2 0 0 1 2.8,12 M18.6,9.6L21.2,12L23.2,9.2 M5.4,14.4L2.8,12L0.8,14.8"), "Шайба: летает по полотну, вокруг неё крутятся кольца с инструментами"); puckB.Click += delegate { ShowPuck(!puck); }; var fit = Word("\uE9A6", "Показать рисунок целиком"); fit.Click += delegate { Fit1(); }; var fresh = Word("\uE710", "Новый рисунок (Ctrl+N)"); fresh.Click += delegate { Fresh(); }; var list = new Button { Content = "Рисунки ▾", Height = 34, Focusable = false, Margin = new Thickness(0, 0, 6, 4), ToolTip = "Все сохранённые рисунки" }; list.Click += delegate { List1(list); };
            var keep = new Button { Content = "В память", Foreground = Brushes.White, Height = 34, Focusable = false, Margin = new Thickness(0, 0, 0, 4), ToolTip = "Положить картинку в «Память» (Ctrl+S). Сам рисунок сохраняется без этой кнопки" }; keep.Click += delegate { Keep(); };
            var acts = new WrapPanel(); foreach (UIElement e in new UIElement[] { size, undo, redo, puckB, fit, paperB, name, list, fresh, keep }) acts.Children.Add(e);
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) }; tools.Margin = colors.Margin = new Thickness(0, 0, 12, 0); bar.Children.Add(tools); bar.Children.Add(colors); bar.Children.Add(acts); root.Children.Add(bar);
            // Что сделать с выделенным.
            var row = new WrapPanel { Tag = Isles.Fixed }; textB = Mini("Текст", "Написать внутри (двойной щелчок)", delegate { Thing t = One; if (t != null) Edit(t); }); fillB = Mini("Заливка", "Закрасить фигуру выбранным цветом", delegate { Flood(things.Where(t => sel.Contains(t.Id) && t.IsFigure).ToList()); }); row.Children.Add(textB); row.Children.Add(fillB);
            turnB = Mini("Вращать", "Крутите колёсиком, краем джойстика или потяните кружок вокруг предмета", delegate { Spinner(!spinner); }); row.Children.Add(turnB); row.Children.Add(Mini("Копия", "Ctrl+D", delegate { Twin(); })); row.Children.Add(Mini("Наверх", "Положить поверх остальных", delegate { Layer(true); })); row.Children.Add(Mini("Вниз", "Положить под остальные", delegate { Layer(false); })); row.Children.Add(Mini("Удалить", "Delete", delegate { Delete(); }));
            picked = new Border { Child = row, CornerRadius = new CornerRadius(18), Padding = new Thickness(8, 4, 8, 4), Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x0C, 0x13, 0x22)), BorderBrush = new SolidColorBrush(Hue.Argb(0x60, 0x22, 0xE6, 0xFF)), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 6, 10), Cursor = Cursors.Arrow, Visibility = Visibility.Collapsed };
            host.Children.Add(board); host.Children.Add(disc1); host.Children.Add(halo); host.Children.Add(over1); host.Children.Add(picked); Grid.SetRow(host, 1); root.Children.Add(host); status.Margin = new Thickness(0, 6, 30, 0); Grid.SetRow(status, 2); root.Children.Add(status); AutomationProperties.SetName(host, "Полотно для рисования");

            Restore(); Body = root; Shown1(); PuckLook(); Say("Колёсико: толщина. Средняя кнопка: круг цветов, нажмите на нужный. Ctrl и колёсико: масштаб, пробел и мышь: сдвинуть полотно", false);
            size.ValueChanged += delegate { if (!filling) Sized(Least * Math.Pow(Most / Least, size.Value)); }; name.LostKeyboardFocus += delegate { Named(); }; name.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; host.Focus(); } };
            host.MouseMove += delegate(object s, MouseEventArgs e) { over = down || !Off(e); Move(e.GetPosition(host)); Arrow1(); }; host.MouseEnter += delegate { over = true; Live(); }; host.MouseLeave += delegate { if (!down) { over = false; Live(); } };
            host.MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (Off(e)) return; e.Handled = true; over = true; host.Focus(); Move(e.GetPosition(host)); if (e.ChangedButton == MouseButton.Right && wheel == Wheel1.None && OnPuck(at) > -2) PuckMenu().IsOpen = true; else if (e.ChangedButton == MouseButton.Left) { host.CaptureMouse(); Press(e.ClickCount); } else if (e.ChangedButton == MouseButton.Right) { if (FromPhone) Circle(Wheel1.Tools); else if (wheel != Wheel1.None) Circle(Wheel1.None); } else if (e.ChangedButton == MouseButton.Middle) Circle(Wheel1.Colors);
            };
            host.MouseUp += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton != MouseButton.Left || !down) return; e.Handled = true; Move(e.GetPosition(host)); Release(); host.ReleaseMouseCapture(); }; host.LostMouseCapture += delegate { Release(); };
            host.MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; if (!Off(e)) Turn(e.Delta); }; host.SizeChanged += delegate { Area(); if (puck) { if (pp.X < 0) pp = new Point(host.ActualWidth / 2, host.ActualHeight / 2); Fence(false); } Live(); }; LocationChanged += delegate { Area(); }; host.Loaded += delegate { if (z == 0) Fit1(); };
            PreviewKeyDown += Keys1; PreviewKeyUp += delegate(object s, KeyEventArgs e) { PuckUp(e); }; Deactivated += delegate { LetGo(); }; auto.Tick += delegate { auto.Stop(); Store(false); }; hush.Tick += delegate { hush.Stop(); status.Text = ""; }; look.Tick += delegate { Fade(); Area(); Point p; if (!down && Lead(out p) && p != at) Live(); };
            IsVisibleChanged += delegate { if (IsVisible) { look.Start(); Live(); } else { look.Stop(); LetGo(); Release(); sheetAt = null; Settle(); } };
            Closed += delegate { look.Stop(); auto.Stop(); hush.Stop(); CompositionTarget.Rendering -= Frame; sheetAt = null; Release(); Settle(); if (current == this) current = null; }; Dispatcher.ShutdownStarted += delegate { if (current == this) Settle(); };
        }
        static Button Round1(Geometry g, string tip)
        {
            var p = new System.Windows.Shapes.Path { Data = g, Width = 17, Height = 17, Stretch = Stretch.Uniform, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round }; var b = new Button { Content = p, Width = 33, Height = 34, Padding = new Thickness(0), Margin = new Thickness(0, 0, 1, 4), Focusable = false, ToolTip = tip };
            p.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = b }); AutomationProperties.SetName(b, tip); return b;
        }
        static Button Word(string glyph, string tip) { var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, Width = 34, Height = 34, Padding = new Thickness(0), Margin = new Thickness(0, 0, 1, 4), Focusable = false, ToolTip = tip }; AutomationProperties.SetName(b, tip); return b; }
        static Button Mini(string s, string tip, Action a) { var b = new Button { Content = s, Height = 28, Padding = new Thickness(11, 0, 11, 0), FontSize = 12.5, Focusable = false, ToolTip = tip }; b.Click += delegate { a(); }; return b; }
        // Мышь над панелькой или полем текста, а не над полотном.
        bool Off(MouseEventArgs e) { var o = e.OriginalSource as DependencyObject; while (o != null && o != host) { if (o == picked || o == edit && edit != null) return true; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o); } return false; }
        void Say(string s, bool brief = true) { status.Text = s; hush.Stop(); if (brief) hush.Start(); }
        int PenAt { get { return Math.Max(0, Array.IndexOf(Pens, pen)); } } bool IsLine1 { get { return pen == "line" || pen == "arrow"; } } bool IsShape1 { get { return IsLine1 || Array.IndexOf(Thing.Figures, pen) >= 0; } } bool IsFree1 { get { return Array.IndexOf(Thing.Free, pen) >= 0; } }
        Thing One { get { return sel.Count == 1 ? things.FirstOrDefault(t => sel.Contains(t.Id)) : null; } }

        // Всё, что видно по-новому: предметы, кнопки, панелька выделенного.
        void Shown1()
        {
            sel.RemoveWhere(i => !things.Any(t => t.Id == i)); Sheet();
            for (int i = 0; i < N; i++) if (Pens[i] == pen) { pens[i].Background = new SolidColorBrush(Hue.Rgb(0xC2, 0x2F, 0x80)); pens[i].Foreground = Brushes.White; } else { pens[i].ClearValue(BackgroundProperty); pens[i].ClearValue(ForegroundProperty); }
            foreach (Button b in dots) { var e = (System.Windows.Shapes.Ellipse)b.Content; bool on = (Color)b.Tag == color; e.Width = e.Height = on ? 24 : 18; e.StrokeThickness = on ? 2.5 : 1; } filling = true; size.Value = Math.Log(Now1 / Least) / Math.Log(Most / Least); filling = false;
            undo.IsEnabled = back.Count > 0; redo.IsEnabled = forth.Count > 0; string s = white ? "Сделать лист тёмным" : "Сделать лист белым"; paperB.ToolTip = s; AutomationProperties.SetName(paperB, s); if (!name.IsKeyboardFocused) name.Text = doc.Name; host.Cursor = pen == "select" ? Cursors.Arrow : Cursors.None;
            if (sel.Count == 0 || pen != "select") spinner = false; if (spinner) { turnB.Background = new SolidColorBrush(Hue.Rgb(0xC2, 0x2F, 0x80)); turnB.Foreground = Brushes.White; } else { turnB.ClearValue(BackgroundProperty); turnB.ClearValue(ForegroundProperty); }
            Thing one = One; picked.Visibility = sel.Count > 0 && edit == null && !down ? Visibility.Visible : Visibility.Collapsed; textB.Visibility = one != null && (one.IsFigure || one.IsText) ? Visibility.Visible : Visibility.Collapsed; fillB.Visibility = things.Any(t => sel.Contains(t.Id) && t.IsFigure) ? Visibility.Visible : Visibility.Collapsed; halo.InvalidateVisual();
        }
        double Now1 { get { Thing t = pen == "select" ? One : null; return Clamp(t != null ? t.W : pen == "text" ? font : wide, Least, Most); } }

        // ---- правки ----
        // Одинаковые правки подряд, например поворот колёсика, отменяются одним разом.
        void Remember(string why = null) { int now = Environment.TickCount; if (why != null && back.Count > 0 && back[back.Count - 1].Why == why && unchecked(now - back[back.Count - 1].At) < 900 && forth.Count == 0) { back[back.Count - 1].At = now; return; } back.Add(new Past1 { L = things, White = white, Why = why, At = now }); if (back.Count > 300) back.RemoveAt(0); forth.Clear(); }
        void Put(List<Thing> l, string why = null, List<Thing> old = null) { if (old != null) things = old; Remember(why); things = l; Changed1(); }
        void Changed1() { rev++; Shown1(); Later(); Live(); }
        void Later() { auto.Stop(); auto.Start(); }
        int Next { get { return things.Count == 0 ? 1 : things.Max(t => t.Id) + 1; } }
        List<Thing> Swap(Func<Thing, bool> who, Action<Thing> how) { return things.Select(t => who(t) ? t.With(how) : t).ToList(); }
        void Back1(bool u) { if (down) Release(); EndTail(); EndEdit(true); var a = u ? back : forth; var b = u ? forth : back; if (a.Count == 0) return; Past1 p = a[a.Count - 1]; a.RemoveAt(a.Count - 1); b.Add(new Past1 { L = things, White = white, At = Environment.TickCount - 5000 }); things = p.L; white = p.White; status.Text = ""; Changed1(); }
        // Удалили фигуру: конец стрелки остаётся там, где был.
        static List<Thing> Loose(List<Thing> l, HashSet<int> gone) { Dictionary<int, Thing> map = Look.Map(l); return l.Where(t => !gone.Contains(t.Id)).Select(t => t.IsLine && (t.A.HasValue && gone.Contains(t.A.Value) || t.B.HasValue && gone.Contains(t.B.Value)) ? t.With(x => { x.P = Look.Ends(t, map); if (x.A.HasValue && gone.Contains(x.A.Value)) x.A = null; if (x.B.HasValue && gone.Contains(x.B.Value)) x.B = null; }) : t).ToList(); }
        void Delete() { if (sel.Count == 0) return; var l = Loose(things, new HashSet<int>(sel)); sel.Clear(); Put(l); }
        void Copy1() { var l = things.Where(t => sel.Contains(t.Id)).ToList(); if (l.Count == 0) return; Dictionary<int, Thing> map = Look.Map(things); clip = l.Select(t => t.With(x => x.P = Look.Ends(t, map))).ToList(); }
        void Paste()
        {
            if (clip.Count == 0) return; int n = Next; var to = clip.ToDictionary(t => t.Id, t => n++); clip = clip.Select(t => t.With(x => x.P = x.P.Select(v => v + 24).ToArray())).ToList(); sel.Clear(); foreach (int i in to.Values) sel.Add(i);
            Put(things.Concat(clip.Select(t => t.With(x => { x.Id = to[t.Id]; x.A = t.A.HasValue && to.ContainsKey(t.A.Value) ? to[t.A.Value] : (int?)null; x.B = t.B.HasValue && to.ContainsKey(t.B.Value) ? to[t.B.Value] : (int?)null; }))).ToList());
        }
        void Twin() { var was = clip; Copy1(); Paste(); clip = was; }
        void Layer(bool up) { if (sel.Count == 0) return; var a = things.Where(t => sel.Contains(t.Id)); var b = things.Where(t => !sel.Contains(t.Id)); Put((up ? b.Concat(a) : a.Concat(b)).ToList()); }
        void Flood(List<Thing> l) { if (l.Count == 0) return; string f = Thing.Hex(color); bool off = l.All(t => t.F == f); Put(Swap(t => l.Contains(t), t => t.F = off ? null : f)); }
        void Shift1(double dx, double dy) { if (sel.Count == 0) return; Put(Moved(things, dx, dy), "keys"); }
        // Двигаем выделенное. Стрелка едет за своими фигурами сама, а если тянут только её, отцепляется.
        List<Thing> Moved(List<Thing> l, double dx, double dy)
        {
            Dictionary<int, Thing> map = Look.Map(l); return l.Select(t => !sel.Contains(t.Id) || !t.Known ? t : t.With(x => { double[] p = Look.Ends(t, map); if (x.A.HasValue && !sel.Contains(x.A.Value)) x.A = null; if (x.B.HasValue && !sel.Contains(x.B.Value)) x.B = null; x.P = p.Select((v, i) => v + (i % 2 == 0 ? dx : dy)).ToArray(); })).ToList();
        }

        // ---- вращение выделенного ----
        bool spinner; Point spinO; double spinSum, spinFrom; int spinAt = Environment.TickCount - 5000; List<Thing> spinBase, spinLast; string spinWho;
        void Spinner(bool on) { spinner = on && sel.Count > 0; spinLast = null; Shown1(); if (spinner) Say("Крутите колёсиком или потяните кружок. Shift: точнее колёсиком, шаг 15° мышью. Щелчок рядом или Esc: готово", false); else status.Text = ""; Live(); }
        // Вокруг чего крутить: один предмет вокруг своей середины, несколько вокруг общей.
        Point Middle(List<Thing> l) { Dictionary<int, Thing> map = Look.Map(l); Rect all = Rect.Empty; Thing one = null; int n = 0; foreach (Thing t in l) if (sel.Contains(t.Id) && t.Known) { one = t; n++; all.Union(Look.Bounds(t, Look.Ends(t, map))); } if (n == 0) return new Point(); return n == 1 && one.Turns ? Look.Pivot(one, one.P) : new Point(all.X + all.Width / 2, all.Y + all.Height / 2); }
        // Фигуры и надписи помнят поворот, а у линий и штрихов поворачиваются сами точки. Стрелка отцепляется от фигур, которые не крутят вместе с ней.
        List<Thing> Turned(List<Thing> l, Point o, double deg)
        {
            Dictionary<int, Thing> map = Look.Map(l); return l.Select(t => !sel.Contains(t.Id) || !t.Known ? t : t.With(x =>
            {
                double[] p = Look.Ends(t, map); if (x.A.HasValue && !sel.Contains(x.A.Value)) x.A = null; if (x.B.HasValue && !sel.Contains(x.B.Value)) x.B = null;
                if (t.Turns) { Point c = Look.Pivot(t, p), to = Look.Spin(c, o, deg); x.P = p.Select((v, i) => v + (i % 2 == 0 ? to.X - c.X : to.Y - c.Y)).ToArray(); x.R = Thing.Round(t.R + deg); return; }
                var q = new double[p.Length]; for (int i = 0; i + 1 < p.Length; i += 2) { Point a = Look.Spin(new Point(p[i], p[i + 1]), o, deg); q[i] = a.X; q[i + 1] = a.Y; } x.P = q;
            })).ToList();
        }
        // Поворот копится от одного и того же начала, поэтому от мелких шагов штрих не портится.
        void Rotate(double deg)
        {
            string who = string.Join(",", sel.OrderBy(i => i)); if (spinLast != things || spinWho != who) { spinBase = things; spinWho = who; spinO = Middle(things); spinSum = 0; } spinSum += deg; spinAt = Environment.TickCount; Put(Turned(spinBase, spinO, spinSum), "turn"); spinLast = things;
        }
        double Tilt(Point p) { Point c = Out(spinO); return Math.Atan2(p.X - c.X, c.Y - p.Y) * 180 / Math.PI; }

        // ---- просьбы ----
        void Pick(string p) { if (down) Release(); EndEdit(true); pen = p; if (p != "select") sel.Clear(); turn = Math.Round(turn); turn += Short(PenAt - Index(turn), N); if (wheel != Wheel1.Tools) seen = turn; Shown1(); Later(); Live(); }
        void Paint(Color c) { Tone(c); hue = hueSeen = Place(c); if (pen == "erase") pen = "brush"; Shown1(); }
        void Tone(Color c) { color = c; if (edit != null) edit.Foreground = new SolidColorBrush(c); if (sel.Count > 0) Put(Swap(t => sel.Contains(t.Id), t => t.C = c), "color"); else { Shown1(); Later(); Live(); } }
        void Sized(double v) { v = Clamp(v, Least, Most); sizedAt = Environment.TickCount; if (pen == "select" && sel.Count > 0) { Put(Swap(t => sel.Contains(t.Id), t => t.W = Math.Round(v, 1)), "size"); return; } if (pen == "text") font = Math.Max(8, v); else wide = v; Shown1(); Later(); Live(); }
        void Paper(bool w) { if (down) Release(); Remember("paper"); white = w; Changed1(); }
        void Named() { string s = name.Text.Trim(); if (s.Length == 0 || s == doc.Name) { name.Text = doc.Name; return; } doc.Name = s; rev++; Later(); }
        void Keep()
        {
            if (down) Release(); EndEdit(true); if (rev == keptRev) { Say("Эта картинка уже в памяти"); return; } try { MemoryStore.AddDrawing(Look.Png(things, white)); keptRev = rev; Say("Картинка сохранена в память"); } catch (Exception ex) { Say("Не сохранилось: " + ex.Message); }
        }
        void Keys1(object s, KeyEventArgs e)
        {
            if (edit != null && edit.IsKeyboardFocusWithin) { if (e.Key == Key.Escape || e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; EndEdit(true); host.Focus(); } return; } if (name.IsKeyboardFocused) return;
            if (e.Key == Key.Escape && (wheel != Wheel1.None || sel.Count > 0)) { e.Handled = true; if (wheel != Wheel1.None) Circle(Wheel1.None); else if (spinner) Spinner(false); else { sel.Clear(); Shown1(); } return; } ModifierKeys m = Keyboard.Modifiers; bool one = !e.IsRepeat;
            if (m == ModifierKeys.Control) { switch (e.Key) { case Key.Z: Back1(true); break; case Key.Y: Back1(false); break; case Key.S: if (one) Keep(); break; case Key.N: if (one) Fresh(); break; case Key.C: Copy1(); break; case Key.X: Copy1(); Delete(); break; case Key.V: Paste(); break; case Key.D: Twin(); break; case Key.A: pen = "select"; sel.Clear(); foreach (Thing t in things) if (t.Known && t.K != "erase") sel.Add(t.Id); Shown1(); break; default: return; } e.Handled = true; return; }
            double k = m == ModifierKeys.Shift ? 10 : 1; if (m != ModifierKeys.None && m != ModifierKeys.Shift) return; if (e.Key == Key.Space) { e.Handled = true; Live(); return; } if (PuckKey(e)) { e.Handled = true; return; } if (sel.Count == 0) return;
            if (e.Key == Key.Delete || e.Key == Key.Back) Delete(); else if (e.Key == Key.Left) Shift1(-k, 0); else if (e.Key == Key.Right) Shift1(k, 0); else if (e.Key == Key.Up) Shift1(0, -k); else if (e.Key == Key.Down) Shift1(0, k); else return; e.Handled = true;
        }

        // ---- рисунки на диске ----
        public static DrawWindow Of(string id) { return current != null && current.doc.Id == id ? current : null; }
        Sketch Snap() { Sketch k = doc.Copy(things); k.White = white; k.At = Reminder.Ms(DateTime.UtcNow); return k; }
        // Записать рисунок. Пустой новый рисунок файла не получает.
        void Store(bool now)
        {
            try
            {
                var notes = new D { { "id", doc.Id }, { "pen", pen }, { "color", Thing.Hex(color) }, { "size", Math.Round(wide, 2) }, { "font", Math.Round(font, 2) }, { "zoom", z }, { "x", ox }, { "y", oy }, { "white", white } }; PuckNotes(notes); SketchStore.Note(notes); if (writing != null && writing.IsCompleted) Wrote(); if (rev == savedRev || down && !now) { if (down && rev != savedRev) Later(); return; }
                if (writing != null) { if (!now) { Later(); return; } writing.Wait(); Wrote(); } if (things.Count == 0 && !SketchStore.Has(doc.Id)) { savedRev = rev; return; } Sketch k = Snap(); string id = doc.Id; savedRev = rev; if (now) { SketchStore.Save(id, k.Text()); return; }
                writing = System.Threading.Tasks.Task.Factory.StartNew(delegate { try { SketchStore.Save(id, k.Text()); } catch (Exception ex) { writeBad = ex.Message; } }); 
            }
            catch (Exception ex) { savedRev = -1; Say("Рисунок не записался: " + ex.Message, false); if (IsVisible) Later(); }
        }
        void Wrote() { writing = null; if (writeBad == null) return; string s = writeBad; writeBad = null; savedRev = -1; Say("Рисунок не записался: " + s, false); }
        // Всё своё уже на диске. false: рисуют прямо сейчас или запись не удалась.
        public bool Settle() { if (down) return false; pv = new Vector(); EndTail(); EndEdit(true); auto.Stop(); if (writing != null) { writing.Wait(); Wrote(); } Store(true); return savedRev == rev; }
        // Рисунок изменили на телефоне. Прежний вид остаётся в отмене.
        public void Renew(Sketch k) { Remember(); forth.Clear(); doc = k; things = k.Things; white = k.White; rev++; savedRev = rev; Shown1(); Live(); Say("Рисунок обновился с телефона"); }
        // Рисуют сразу здесь и на телефоне: чужие правки ложатся и на сам рисунок, и на прежние виды из отмены, чтобы Ctrl+Z не стирал нарисованное телефоном.
        int joinedAt; bool Hauls { get { return down && before != null && (act == Act.Move || act == Act.Size || act == Act.End || act == Act.Turn); } } // тянут выделенное: до отпускания настоящий рисунок лежит в before
        public bool Blank { get { return things.Count == 0; } }
        public void Quiet1() { if (writing != null) { writing.Wait(); Wrote(); } }
        // Вернёт рисунок, если его нужно записать.
        public Sketch Join(Lay a)
        {
            int now = Environment.TickCount; if (joinedAt == 0 || unchecked(now - joinedAt) > 15000) Say("Рисуете вместе с телефоном"); joinedAt = now;
            if (!a.Empty)
            {
                List<Thing> l = Hauls ? before : things; var here = new HashSet<int>(l.Select(t => t.Id)); List<Thing> to = a.On(l); bool any = to != l || a.White.HasValue && a.White != white || a.Name != null && a.Name != doc.Name;
                if (any)
                {
                    foreach (Past1 p in back.Concat(forth)) { p.L = a.On(p.L, here); if (a.White.HasValue) p.White = a.White.Value; } if (Hauls) { before = to; if (sel.Any(i => !to.Any(t => t.Id == i))) { act = Act.None; moved = false; things = to; } else things = a.On(things); } else things = to;
                    if (a.White.HasValue) white = a.White.Value; if (a.Name != null) doc.Name = a.Name; rev++; Shown1(); Live();
                }
            }
            if (rev == savedRev && SketchStore.Has(doc.Id)) return null; savedRev = -1; Later(); Sketch k = Snap(); if (Hauls) k.Things = before; return k;
        }
        public void Joined() { savedRev = rev; }
        // То, что на телефоне рисуют прямо сейчас: видно на полотне, но не сохраняется и не попадает в отмену, пока палец не отпустят.
        Lay ghost; int ghostAt;
        void Sheet() { List<Thing> l = edit == null ? things : things.Select(t => t.Id == editId ? t.With(x => x.T = "") : t).ToList(); board.Sync(ghost == null ? l : ghost.On(l), white); }
        public void Ghost(Lay g) { ghostAt = Environment.TickCount; ghost = g.Items.Count == 0 ? null : g; }
        // На телефоне рисуют другой рисунок, а окно открыто: пустое полотно переходит на него само, начатый здесь рисунок не трогаем, только подсказываем.
        string told; public static void Follow(string id) { foreach (DrawWindow w in Application.Current.Windows.OfType<DrawWindow>().Where(x => x.IsVisible).ToList()) { if (w.doc.Id == id || !SketchStore.Has(id)) continue; if (w.things.Count == 0 && !w.down && w.edit == null) w.Open(id); else if (w.told != id) { w.told = id; w.Say("На телефоне рисуют другой рисунок. Он первый в списке «Рисунки»"); } } }
        public void Ghosts() { Sheet(); }
        void Fade() { if (ghost != null && unchecked(Environment.TickCount - ghostAt) > 3000) { ghost = null; Sheet(); } } // связь пропала посреди штриха
        // То же для телефона: что рисуют или двигают здесь.
        public List<Thing> Draft { get { var l = new List<Thing>(); if (!down) return l; Dictionary<int, Thing> map = Look.Map(things); IEnumerable<Thing> a = (act == Act.Draw || act == Act.Shape) && draft != null && draft.P.Length > 0 ? new[] { draft } : Hauls && moved ? things.Where(t => sel.Contains(t.Id)) : new Thing[0]; foreach (Thing t in a) { double[] p = Look.Ends(t, map); l.Add(Rounded(p == t.P ? t : t.With(x => x.P = p))); } return l; } }
        public void Dropped() { Take(Sketch.Fresh()); Say("Этот рисунок удалили на телефоне"); }
        void Take(Sketch k) { EndEdit(true); doc = k; things = k.Things; white = k.White; back.Clear(); forth.Clear(); sel.Clear(); rev++; savedRev = rev; keptRev = -1; Shown1(); Fit1(); }
        public void Open(string id) { if (down) Release(); if (doc.Id == id) return; if (!Settle()) return; try { Sketch k = Sketch.Read(SketchStore.Text(id)); k.Id = id; Take(k); Later(); } catch (Exception ex) { Say("Рисунок не открылся: " + ex.Message); } }
        void Fresh() { if (down) Release(); if (things.Count == 0) { Say("Полотно и так чистое"); return; } if (!Settle()) return; bool w = white; Sketch k = Sketch.Fresh(); k.White = w; Take(k); Later(); Say("Новый рисунок. Прежний в списке «Рисунки»"); }
        void List1(Button b)
        {
            if (!Settle()) return; var m = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }; Action<string, Action, bool> add = (s, a, on) => { var i = new MenuItem { Header = new TextBlock { Text = s }, IsEnabled = on }; i.Click += delegate { a(); }; m.Items.Add(i); };
            var all = SketchStore.All(); foreach (SketchStore.Info x in all.Take(25)) { string id = x.Id; add((x.Id == doc.Id ? "● " : "") + (x.Name.Length > 0 ? x.Name : "Без названия") + "   ·   " + Space.Ago(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(x.At).ToLocalTime()), delegate { Open(id); }, true); }
            if (all.Count == 0) add("Сохранённых рисунков пока нет", delegate { }, false); if (all.Count > 0) m.Items.Add(new Separator()); add("Новый рисунок", Fresh, true); if (all.Count > 0) add("Все рисунки: выделить и удалить…", Many, true); add("Удалить этот рисунок…", Drop, SketchStore.Has(doc.Id)); m.IsOpen = true;
        }
        DrawList many;
        void Many() { if (many != null) { many.Activate(); return; } var w = many = new DrawList(Open, () => doc.Id, id => { if (doc.Id != id) return; if (down) Release(); Take(Sketch.Fresh()); Later(); }) { Owner = this }; w.Closed += delegate { if (many == w) many = null; }; w.Show(); }
        void Drop()
        {
            if (!Confirm(this, "Удалить рисунок «" + doc.Name + "»? Он переедет в папку «Удалённые» внутри «Рисунков».", "Удалить")) return; try { SketchStore.Remove(doc.Id); Take(Sketch.Fresh()); Later(); Say("Рисунок удалён"); } catch (Exception ex) { Say("Не удалился: " + ex.Message); }
        }
        void Restore()
        {
            D d = SketchStore.Notes(); if (d != null) try
                {
                    pen = d["pen"] as string; if (Array.IndexOf(Pens, pen) < 0) pen = "brush"; color = Thing.Hex(d["color"] as string, color); wide = Clamp(Convert.ToDouble(d["size"], CultureInfo.InvariantCulture), Least, Most); font = Clamp(Convert.ToDouble(d["font"], CultureInfo.InvariantCulture), 8, Most); white = Equals(d["white"], true); PuckRestore(d); string id = d["id"] as string;
                    if (SketchStore.Has(id)) { doc = Sketch.Read(SketchStore.Text(id)); doc.Id = id; things = doc.Things; white = doc.White; z = Clamp(Convert.ToDouble(d["zoom"], CultureInfo.InvariantCulture), Far, Close1); ox = Convert.ToDouble(d["x"], CultureInfo.InvariantCulture); oy = Convert.ToDouble(d["y"], CultureInfo.InvariantCulture); }
                }
                catch (Exception ex) { doc = Sketch.Fresh(); things = doc.Things; Say("Прошлый рисунок не открылся: " + ex.Message); }
            turn = seen = PenAt; hue = hueSeen = Place(color); View();
        }
        static double Clamp(double v, double a, double b) { return Math.Max(a, Math.Min(b, v)); }

        // ---- полотно ----
        void View() { board.View(z, ox, oy); halo.InvalidateVisual(); }
        Point On(Point p) { return new Point((p.X - ox) / z, (p.Y - oy) / z); } Point Out(Point p) { return new Point(p.X * z + ox, p.Y * z + oy); } Rect Out(Rect r) { return new Rect(r.X * z + ox, r.Y * z + oy, r.Width * z, r.Height * z); }
        void Zoom(double k, Point p) { EndEdit(true); double n = Clamp(z * k, Far, Close1); if (Math.Abs(n - 1) < .012 && Math.Abs(z - 1) > .02) n = 1; ox = p.X - (p.X - ox) * n / z; oy = p.Y - (p.Y - oy) * n / z; z = n; zoomedAt = Environment.TickCount; View(); Later(); Live(); }
        void Fit1()
        {
            Dictionary<int, Thing> map = Look.Map(things); Rect all = Rect.Empty; foreach (Thing t in things) if (t.Known && t.K != "erase") all.Union(Look.Bounds(t, Look.Ends(t, map))); double w = host.ActualWidth, h = host.ActualHeight; if (all.IsEmpty || w < 80 || h < 80) { z = 1; ox = oy = 0; }
            else { z = Clamp(Math.Min((w - 70) / Math.Max(1, all.Width), (h - 90) / Math.Max(1, all.Height)), Far, 1); ox = w / 2 - (all.X + all.Width / 2) * z; oy = h / 2 - (all.Y + all.Height / 2) * z; } zoomedAt = Environment.TickCount; View(); Later(); Live();
        }
        // Ctrl и колёсико над полотном приближают его, а над кнопками масштаб меняет всё окно, как у остальных.
        protected override bool Wheeled(MouseWheelEventArgs e) { Point p = e.GetPosition(host); if (p.X < 0 || p.Y < 0 || p.X > host.ActualWidth || p.Y > host.ActualHeight) return base.Wheeled(e); Zoom(Math.Pow(1.1, e.Delta / 120.0), p); return true; }

        // ---- мышь ----
        void Move(Point p) { if (p == at && !down) return; at = p; if (down) path.Add(p); Live(); } // само рисование в следующем кадре, чтобы частые движения не тормозили
        void Press(int clicks)
        {
            if (down) return; bool wrote = edit != null; EndEdit(true); if (wheel == Wheel1.None && Grab()) return; if (wrote && pen == "text") return; if (OnDial(at)) { selfAt = Environment.TickCount; down = begun = true; wait = moved = false; act = Act.Dial; from = first = at; path.Clear(); dialAt = Around(at, Hub); picked.Visibility = Visibility.Collapsed; Live(); return; } down = true; begun = moved = false; act = Act.None; from = first = at; path.Clear(); wait = wheel != Wheel1.None && !self; if (wheel != Wheel1.None) Circle(Wheel1.None); if (!wait) Start(at, clicks); picked.Visibility = Visibility.Collapsed; Live(); // нажатие, закрывшее круг, само следа не ставит
        }
        double Near { get { return 7 / z; } }
        void Start(Point p, int clicks)
        {
            EndTail(); begun = true; wait = false; Point q = On(p); first = last = p; before = things; stillAt = Environment.TickCount; if (Keyboard.IsKeyDown(Key.Space)) { act = Act.Pan; return; }
            if (pen == "select")
            {
                if (spinner && sel.Count > 0) { act = Act.Turn; spinO = Middle(things); spinFrom = Tilt(p); spinSum = 0; spinLast = null; return; }
                bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0; Thing one = One; if (one != null && !shift && (grip = Grip(one, p)) >= 0) { act = one.IsLine ? Act.End : Act.Size; box0 = Look.Own(one, one.P); return; }
                Thing t = Look.Under(things, q, Near); if (t == null) { act = shift ? Act.Frame : Act.Pan; return; } if (clicks == 2 && (t.IsText || t.IsFigure)) { down = false; host.ReleaseMouseCapture(); Edit(t); return; }
                if (shift) { if (!sel.Remove(t.Id)) sel.Add(t.Id); } else if (!sel.Contains(t.Id)) { sel.Clear(); sel.Add(t.Id); } act = Act.Move; Shown1(); return;
            }
            if (pen == "text") { Thing t = Look.Under(things, q, Near); down = false; host.ReleaseMouseCapture(); if (t != null && (t.IsText || t.IsFigure)) Edit(t); else Write1(q); return; }
            if (pen == "fill") { Thing t = Look.Under(things, q, Near); if (t == null) Say("Заливка красит фигуры и линии: нажмите на одну из них"); else if (t.IsFigure) Flood(new List<Thing> { t }); else Put(Swap(x => x == t, x => x.C = color)); return; }
            draft = new Thing { Id = Next, K = pen, C = color, W = Math.Round(wide, 1) }; pts.Clear(); pts.Add(q.X); pts.Add(q.Y); endA = null; if (IsShape1) { act = Act.Shape; if (IsLine1) { Thing f = Look.Figure(things, q); if (f != null) endA = f.Id; } } else { act = Act.Draw; board.Live(draft.With(x => x.P = pts.ToArray()), pts.ToArray()); }
        }
        void Release()
        {
            if (!down) return; if (act == Act.Puck || act == Act.Ring) { down = begun = false; path.Clear(); Drop1(); act = Act.None; Shown1(); Live(); return; } Step1(); down = false; wait = false; path.Clear(); Act a = act; act = Act.None; if (!begun) { Live(); return; } begun = false; board.Live(null, null);
            if (a == Act.Draw && draft != null) { Thing t = Rounded(draft); draft = null; Put(things.Concat(new[] { t }).ToList()); }
            else if (a == Act.Shape && draft != null) { Thing t = draft; draft = null; if (t.P.Length == 4 && Math.Abs(t.P[2] - t.P[0]) + Math.Abs(t.P[3] - t.P[1]) > 5 / z) Put(things.Concat(new[] { Rounded(t) }).ToList()); }
            else if (a == Act.Move || a == Act.Size || a == Act.End || a == Act.Turn && moved) { if (moved && things != before) { var now = things.Select(t => sel.Contains(t.Id) ? Rounded(t) : t).ToList(); Put(now, null, before); } }
            else if (a == Act.Dial) { if (!moved && wheel != Wheel1.None) PickAt(wheel == Wheel1.Tools, dialAt); }
            else if (a == Act.Turn) { Spinner(false); return; } // щелчок без движения: повернули, готово
            else if (a == Act.Pan) { if (!moved && pen == "select") sel.Clear(); Later(); }
            else if (a == Act.Frame) { Point p = On(first), q = On(at); var r = new Rect(p, q); Dictionary<int, Thing> map = Look.Map(things); foreach (Thing t in things) if (t.Known && t.K != "erase" && r.IntersectsWith(Look.Bounds(t, Look.Ends(t, map)))) sel.Add(t.Id); }
            Shown1(); Live();
        }
        static Thing Rounded(Thing t) { return t.With(x => { x.P = x.P.Select(v => Math.Round(v, 1)).ToArray(); if (x.K == "text") x.W = Math.Round(x.W, 1); }); }
        const double Rim = 24; // у самого края полотно подъезжает само
        bool Slide()
        {
            if (act == Act.None || act == Act.Pan || act == Act.Turn || act == Act.Dial || !moved) return false; Func<double, double, double> f = (v, all) => v < Rim ? Math.Min(1, (Rim - v) / Rim) * 11 : v > all - Rim ? -Math.Min(1, (v - all + Rim) / Rim) * 11 : 0; double dx = f(at.X, host.ActualWidth), dy = f(at.Y, host.ActualHeight); if (dx == 0 && dy == 0) return false; ox += dx; oy += dy; first.X += dx; first.Y += dy; View(); return true;
        }
        // Всё, что накопилось с прошлого кадра.
        void Step1()
        {
            if (!down) return; if (act == Act.Puck || act == Act.Ring) { if (Math.Abs(at.X - from.X) + Math.Abs(at.Y - from.Y) > 4) moved = true; path.Clear(); return; } if (wait) { int k = path.FindIndex(p => Math.Abs(p.X - first.X) + Math.Abs(p.Y - first.Y) > 3); if (k < 0) { path.Clear(); return; } Point s = pen == "fill" || pen == "text" ? path[k] : first; path.RemoveRange(0, k); Start(s, 1); if (!down) return; }
            if (!moved && (Math.Abs(at.X - from.X) + Math.Abs(at.Y - from.Y) > 3)) moved = true; bool slid = Slide(); if (slid && path.Count == 0) path.Add(at); int now = Environment.TickCount; bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (act == Act.Draw)
            {
                double gap = Math.Max(1.5 / z, draft.K == "spray" ? draft.W * .16 : draft.W * .04); bool any = false; foreach (Point p in path) { Point q = On(p); double dx = q.X - pts[pts.Count - 2], dy = q.Y - pts[pts.Count - 1]; if (dx * dx + dy * dy < gap * gap) continue; pts.Add(q.X); pts.Add(q.Y); any = true; }
                if (any) stillAt = now; else if (draft.K == "spray" && unchecked(now - stillAt) > 60 && pts.Count < 6000) { stillAt = now; pts.Add(pts[pts.Count - 2]); pts.Add(pts[pts.Count - 2]); any = true; } // распылитель сыплет, даже если кисть стоит
                if (any || draft.P.Length == 0) { double[] p = pts.ToArray(); draft = draft.With(x => x.P = p); board.Live(draft, p); }
                if (pts.Count > 6000) { double x0 = pts[pts.Count - 2], y0 = pts[pts.Count - 1]; Put(things.Concat(new[] { Rounded(draft) }).ToList()); pts.Clear(); pts.Add(x0); pts.Add(y0); draft = draft.With(x => { x.Id = Next; x.P = pts.ToArray(); }); board.Live(null, null); } // очень длинная линия продолжается следующим предметом
            }
            else if (act == Act.Shape && path.Count > 0)
            {
                Point a = new Point(pts[0], pts[1]), q = On(at); if (shift) q = Even(a, q, IsLine1); draft = draft.With(x => { x.P = new[] { a.X, a.Y, q.X, q.Y }; x.A = endA; x.B = null; if (IsLine1) { Thing f = Look.Figure(things, q); if (f != null && f.Id != endA) x.B = f.Id; else if (f != null) x.A = null; } });
                Dictionary<int, Thing> map = Look.Map(things); board.Live(draft, Look.Ends(draft, map));
            }
            else if (act == Act.Pan && path.Count > 0) { if (moved) { ox += at.X - last.X; oy += at.Y - last.Y; last = at; View(); } }
            else if (act == Act.Move && path.Count > 0 && moved) { things = Moved(before, (at.X - first.X) / z, (at.Y - first.Y) / z); Sheet(); }
            else if (act == Act.End && path.Count > 0 && moved)
            {
                Point q = On(at); int id = sel.First(); things = before.Select(t => t.Id != id ? t : t.With(x => { x.P = (double[])Look.Ends(t, Look.Map(before)).Clone(); x.P[2 * grip] = q.X; x.P[2 * grip + 1] = q.Y; Thing f = Look.Figure(before, q); int? to = f == null ? (int?)null : f.Id; if (grip == 0) x.A = to == x.B ? null : to; else x.B = to == x.A ? null : to; })).ToList(); Sheet();
            }
            else if (act == Act.Dial && path.Count > 0 && moved) { double a = Around(at, Hub); Dialled(Short(a - dialAt, 1)); dialAt = a; }
            else if (act == Act.Turn && path.Count > 0 && moved) { double g = Short(Tilt(at) - spinFrom, 360); if (shift) { Thing o = One; double r0 = o == null || !o.Turns ? 0 : before.First(t => t.Id == o.Id).R; g = Math.Round((r0 + g) / 15) * 15 - r0; } spinSum = g; spinAt = now; things = Turned(before, spinO, g); Sheet(); }
            else if (act == Act.Size && path.Count > 0 && moved) { Resize(On(at), shift); Sheet(); }
            path.Clear();
        }
        // С Shift квадрат, ровный круг и линия под 45 градусов.
        static Point Even(Point a, Point q, bool line)
        {
            double dx = q.X - a.X, dy = q.Y - a.Y; if (line) { double f = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * Math.PI / 4, d = Math.Sqrt(dx * dx + dy * dy); return new Point(a.X + d * Math.Cos(f), a.Y + d * Math.Sin(f)); } double s = Math.Max(Math.Abs(dx), Math.Abs(dy)); return new Point(a.X + (dx < 0 ? -s : s), a.Y + (dy < 0 ? -s : s));
        }
        static Point[] Corners(Rect r) { return new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft }; }
        Point[] Grips(Thing t) { Dictionary<int, Thing> map = Look.Map(things); double[] p = Look.Ends(t, map); return t.IsLine ? new[] { Out(new Point(p[0], p[1])), Out(new Point(p[2], p[3])) } : Corners(Frame1(t, p)).Select(c => Look.Spin(c, Out(Look.Pivot(t, p)), t.R)).ToArray(); }
        Rect Frame1(Thing t, double[] p) { Rect r = Out(t.Turns ? Look.Own(t, p) : Look.Bounds(t, p)); r.Inflate(6, 6); return r; }
        int Grip(Thing t, Point p) { if (!t.Known || t.P.Length < 4 && !t.IsText) return -1; Point[] g = Grips(t); int best = -1; double d = 13; for (int i = 0; i < g.Length; i++) { double l = (g[i] - p).Length; if (l < d) { d = l; best = i; } } return best; }
        void Resize(Point q, bool even)
        {
            Point f = Corners(box0)[(grip + 2) % 4], c = Corners(box0)[grip]; Point s0 = On(first); int id = sel.First(); Thing one = before.First(t => t.Id == id); Point mid = new Point(box0.X + box0.Width / 2, box0.Y + box0.Height / 2); q = Look.Spin(q, mid, -one.R); s0 = Look.Spin(s0, mid, -one.R); double w = c.X - f.X, h = c.Y - f.Y, nw = w + q.X - s0.X, nh = h + q.Y - s0.Y; Func<double, double, double> safe = (n, o) => o >= 0 ? Math.Max(4, n) : Math.Min(-4, n); nw = safe(nw, w); nh = safe(nh, h);
            double kx = Math.Abs(w) < .5 ? 1 : nw / w, ky = Math.Abs(h) < .5 ? 1 : nh / h; if (even || one.IsText) kx = ky = Math.Max(Math.Abs(w) < .5 ? 0 : kx, Math.Abs(h) < .5 ? 0 : ky); if (one.IsText) kx = ky = Clamp(one.W * kx, 6, 400) / one.W;
            things = before.Select(t => t != one ? t : t.With(x => { if (x.IsText) { x.W = one.W * kx; x.P = new[] { f.X + (one.P[0] - f.X) * kx, f.Y + (one.P[1] - f.Y) * ky }; } else x.P = one.P.Select((v, i) => i % 2 == 0 ? f.X + (v - f.X) * kx : f.Y + (v - f.Y) * ky).ToArray(); if (x.R != 0) { Point a = Look.Spin(f, mid, x.R), b = Look.Spin(f, Look.Pivot(x, x.P), x.R); x.P = x.P.Select((v, i) => v + (i % 2 == 0 ? a.X - b.X : a.Y - b.Y)).ToArray(); } })).ToList(); // у повёрнутого противоположный угол тоже остаётся на месте
        }

        // ---- текст ----
        void Write1(Point q) { var t = new Thing { Id = Next, K = "text", C = color, W = Math.Round(font, 1), P = new[] { Math.Round(q.X, 1), Math.Round(q.Y - font * .6, 1) } }; Edit(t, true); }
        void Edit(Thing t, bool fresh = false)
        {
            EndEdit(true); if (!t.Known) return; editId = t.Id; editNew = fresh; sel.Clear(); if (fresh) draft = t; double k = (t.IsText ? t.W : 16) * z; Color c = t.IsText ? t.C : Look.Letters(t); edit = new TextBox { Text = t.T, AcceptsReturn = true, FontFamily = Look.Face.FontFamily, FontSize = Clamp(k, 9, 600), Foreground = new SolidColorBrush(c), CaretBrush = new SolidColorBrush(c), Background = new SolidColorBrush(Color.FromArgb(0x28, 0x7F, 0xC8, 0xE8)), Padding = new Thickness(2, 0, 2, 0), Height = double.NaN, MinWidth = 40, MaxLength = 5000, TextWrapping = TextWrapping.NoWrap, VerticalContentAlignment = VerticalAlignment.Top, Cursor = Cursors.IBeam };
            over1.Children.Add(edit); TextBox mine = edit; if (t.IsText) { Point p = Out(new Point(t.P[0], t.P[1])); Canvas.SetLeft(edit, p.X - 4); Canvas.SetTop(edit, p.Y - 2); }
            else { Rect r = Out(Look.Box(t.P)); edit.TextAlignment = TextAlignment.Center; edit.MinWidth = Math.Max(60, r.Width * .7); SizeChangedEventHandler mid = delegate { Canvas.SetLeft(mine, r.X + r.Width / 2 - mine.ActualWidth / 2); Canvas.SetTop(mine, r.Y + r.Height / 2 - mine.ActualHeight / 2); }; edit.SizeChanged += mid; } if (t.R != 0) { edit.RenderTransformOrigin = new Point(.5, .5); edit.RenderTransform = new RotateTransform(t.R); }
            edit.LostKeyboardFocus += delegate { if (edit == mine && IsVisible) Dispatcher.BeginInvoke(new Action(delegate { if (edit == mine && !mine.IsKeyboardFocusWithin && IsActive) EndEdit(true); })); }; Shown1(); mine.Focus(); mine.CaretIndex = mine.Text.Length; Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (edit == mine) mine.Focus(); }));
        }
        void EndEdit(bool keep)
        {
            if (edit == null) return; string s = edit.Text.Replace("\r\n", "\n").TrimEnd(); TextBox b = edit; edit = null; over1.Children.Remove(b); int id = editId; if (!keep) { Shown1(); return; }
            if (editNew) { Thing t = draft; draft = null; if (s.Trim().Length > 0) Put(things.Concat(new[] { t.With(x => { x.T = s; x.C = color; }) }).ToList()); else Shown1(); return; }
            Thing old = things.FirstOrDefault(t => t.Id == id); if (old == null || old.T == s) { Shown1(); return; } if (s.Length == 0 && old.IsText) Put(things.Where(t => t.Id != id).ToList()); else Put(Swap(t => t.Id == id, t => t.T = s));
        }

        // ---- круги вокруг кисти ----
        static int Index(double t) { int n = (int)Math.Round(t) % N; return n < 0 ? n + N : n; }
        static double Short(double d, double all) { d = d % all; if (d > all / 2) d -= all; if (d < -all / 2) d += all; return d; }
        // Круг стоит там, где его открыли: по цвету или инструменту на нём можно щёлкнуть, а можно тянуть его по кругу. Нажатие в середине или рядом закрывает круг и сразу рисует.
        Point hub; double dialAt; double Reach { get { return wheel == Wheel1.Tools ? 122 : Clamp((pen == "select" || pen == "fill" || pen == "text" ? 4 : Math.Max(.6, wide / 2 * z)) + 46, 74, 118); } }
        // У края полотна круг остаётся виден целиком.
        Point Hub { get { double R = Reach, side = R + 26, up = R + 56, w = host.ActualWidth, h = host.ActualHeight; return new Point(w > 2 * side ? Clamp(hub.X, side, w - side) : w / 2, h > up + side ? Clamp(hub.Y, up, h - side) : (h + up - side) / 2); } }
        static double Around(Point p, Point c) { return Math.Atan2(p.X - c.X, c.Y - p.Y) / (2 * Math.PI); }
        bool OnDial(Point p) { return wheel != Wheel1.None && Math.Abs((p - Hub).Length - Reach) <= 22; }
        // Щёлкнули по кругу или кольцу на a оборота от верха: то, что там стоит, сразу выбрано и едет наверх.
        void PickAt(bool tools, double a)
        {
            spunAt = Environment.TickCount; if (tools) { turn = Math.Round(seen + a * N); Tool1(); } else { hue = hueSeen + a; hue -= Math.Floor(hue); if (pen == "erase") pen = "brush"; Tone(Tint(hue)); } Live();
        }
        void Dialled(double d) { spunAt = Environment.TickCount; if (wheel == Wheel1.Tools) { turn -= d * N; seen = turn; Tool1(); } else { hue -= d; hue -= Math.Floor(hue); hueSeen = hue; Tone(Tint(hue)); } }
        // Инструмент или цвет меняют с пульта: круг показывается сам, как на телефоне, и сам прячется. Рисовать и крутить толщину он не мешает.
        bool self; int selfAt; const int Peek = 1400;
        void Flash(Wheel1 k)
        {
            if (wheel != Wheel1.None && !self) return; if (down || puck && rings.Any(r => r.K == (k == Wheel1.Tools ? "tools" : "colors"))) { Hush1(); return; } selfAt = Environment.TickCount; if (wheel == k) { Live(); return; }
            EndEdit(true); Point p; if (wheel == Wheel1.None) { if (Lead(out p)) { at = p; over = true; } hub = over ? at : new Point(host.ActualWidth / 2, host.ActualHeight / 2); } self = true; wheel = k; if (k == Wheel1.Tools) turn = seen = PenAt; else hue = hueSeen = Place(color); Live();
        }
        void Hush1() { if (!self) return; self = false; wheel = Wheel1.None; Live(); }
        void Circle(Wheel1 w) { if (down && w != Wheel1.None) return; EndEdit(true); if (self) { self = false; if (w == wheel) { Live(); return; } } if (w != Wheel1.None && wheel == Wheel1.None) hub = over ? at : new Point(host.ActualWidth / 2, host.ActualHeight / 2); wheel = wheel == w ? Wheel1.None : w; if (wheel == Wheel1.Tools) turn = seen = PenAt; if (wheel == Wheel1.Colors) hue = hueSeen = Place(color); Live(); }
        // Прокрутка бывает мелкой, по 12 единиц: край джойстика шлёт её часто, поэтому копим дробно.
        void Turn(int delta)
        {
            if (delta == 0) return; if (spinner && sel.Count > 0 && wheel == Wheel1.None) { if (!down) Rotate((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? delta / 120.0 : Math.Abs(delta) >= 120 ? delta / 8.0 : delta / 4.0); return; } // край джойстика поворачивает ровно на столько же, щелчок колёсика на 15°
            if (PuckWheel(delta)) return; spunAt = Environment.TickCount;
            if (self) Hush1(); if (wheel == Wheel1.Tools) { turn -= delta / 120.0; Tool1(); } // по часовой стрелке наверх приходит сосед слева
            else if (wheel == Wheel1.Colors) { hue -= delta / Whole; hue -= Math.Floor(hue); Tone(Tint(hue)); }
            else if (pen == "select") { Zoom(Math.Pow(3, delta / Whole), at); return; }
            else { if (down) { if (act == Act.Draw || act == Act.Shape) { wide = Clamp(wide * Math.Pow(3, delta / Whole), Least, Most); draft = draft.With(x => x.W = Math.Round(wide, 1)); path.Add(at); sizedAt = spunAt; } } else Sized((pen == "text" ? font : wide) * Math.Pow(3, delta / Whole)); }
            Live();
        }
        void Tool1() { string p = Pens[Index(turn)]; if (p == pen) return; pen = p; if (p != "select") sel.Clear(); Shown1(); Later(); }
        const double Rainbow = .86; // остальная часть круга: от белого до чёрного
        public static Color Tint(double p)
        {
            p -= Math.Floor(p); if (p >= Rainbow) { double g = 1 - (p - Rainbow) / (1 - Rainbow); byte v = (byte)Math.Round(255 * Clamp(g * 1.12 - .06, 0, 1)); return Color.FromRgb(v, v, v); }
            double h = p / Rainbow * 6; int i = (int)h; double f = h - i, s = .86, a = 1 - s, q = 1 - s * f, t = 1 - s * (1 - f), r = i == 0 || i == 5 ? 1 : i == 1 ? q : i == 4 ? t : a, u = i == 1 || i == 2 ? 1 : i == 0 ? t : i == 3 ? q : a, b = i == 3 || i == 4 ? 1 : i == 2 ? t : i == 5 ? q : a; return Color.FromRgb((byte)Math.Round(255 * r), (byte)Math.Round(255 * u), (byte)Math.Round(255 * b));
        }
        static double Place(Color c) { double best = 0, d = double.MaxValue; for (int i = 0; i < 720; i++) { Color t = Tint(i / 720.0); double e = Math.Pow(t.R - c.R, 2) + Math.Pow(t.G - c.G, 2) + Math.Pow(t.B - c.B, 2); if (e < d) { d = e; best = i / 720.0; } } return best; }

        // ---- кадры ----
        bool Lead(out Point p) { int x, y; p = at; if (!NeoRingLink.Second.Leads(cameAt, out x, out y) || !host.IsVisible || PresentationSource.FromVisual(host) == null) return false; p = host.PointFromScreen(new Point(x, y)); return p.X >= 0 && p.Y >= 0 && p.X <= host.ActualWidth && p.Y <= host.ActualHeight; }
        void Live() { liveAt = Environment.TickCount; if (live || !IsVisible) return; live = true; CompositionTarget.Rendering += Frame; }
        void Frame(object s, EventArgs e)
        {
            int now = Environment.TickCount; Point p; if (!down && Lead(out p)) { over = true; if (p != at) { at = p; liveAt = now; } } // у телефона может быть свой курсор: тогда кисть стоит на нём
            if (self) { liveAt = now; if (down || OnDial(at)) selfAt = now; if (unchecked(now - selfAt) > Peek) Hush1(); }
            if (down) { Step1(); liveAt = now; } if (PuckFrame()) liveAt = now; if ((wheel == Wheel1.Tools || puck && !down && !rings.Any(r => r.V != 0)) && unchecked(now - spunAt) > 260 && turn != Math.Round(turn)) turn = Math.Round(turn);
            double d = turn - seen; seen = Math.Abs(d) < .003 ? turn : seen + d * .3; d = Short(hue - hueSeen, 1); hueSeen = Math.Abs(d) < .0005 ? hue : hueSeen + d * .4; if (seen != turn || hueSeen != hue) liveAt = now;
            halo.InvalidateVisual(); if (unchecked(now - liveAt) > 1300) { live = false; CompositionTarget.Rendering -= Frame; }
        }

        // Полотно на экране. Поток мыши спрашивает, чья здесь кнопка: над полотном средняя открывает круг цветов, а не кольцо. Правая у мыши обычная, круг инструментов она открывает только с телефона.
        class Spot1 { public int L, T, R, B; public IntPtr H; } static volatile Spot1 sheetAt;
        void Area()
        {
            if (!IsVisible || WindowState == WindowState.Minimized || Hidden || PresentationSource.FromVisual(host) == null || host.ActualWidth < 1) { sheetAt = null; return; }
            Point a = host.PointToScreen(new Point(0, 0)), b = host.PointToScreen(new Point(host.ActualWidth, host.ActualHeight)); sheetAt = new Spot1 { L = (int)a.X, T = (int)a.Y, R = (int)b.X, B = (int)b.Y, H = new WindowInteropHelper(this).Handle };
        }
        static int phoneAt = Environment.TickCount - 60000; public static void Phone1() { phoneAt = Environment.TickCount; } public static bool FromPhone { get { return unchecked(Environment.TickCount - phoneAt) < 600; } }
        public static bool Takes(Native.POINT p) { Spot1 s = sheetAt; return s != null && p.X >= s.L && p.X < s.R && p.Y >= s.T && p.Y < s.B && Native.WindowFromPoint(p) == s.H; }

        // Кисть, выделение и круги, поверх полотна.
        // Барабан: насколько инструмент близко к неподвижной линии наверху, от 0 до 1. Кто под ней, тот растёт и загорается.
        double Hot(int i) { return Math.Max(0, 1 - Math.Abs(Short(i - seen, N))); }
        static readonly Pen needle = Needle1(0xFF, 2.6), needleGlow = Needle1(0x48, 9);
        static Pen Needle1(byte a, double t) { var p = new Pen(new SolidColorBrush(Color.FromArgb(a, 0xFF, 0xD2, 0x3D)), t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }
        // Линия через барабан и два зубца по краям, half: половина его ширины.
        static void Needle(DrawingContext d, Point c, double R, double half, double k)
        {
            double a = c.Y - R - half - 3 * k, b = c.Y - R + half + 3 * k, s = 6 * k; foreach (Pen p in new[] { needleGlow, needle }) d.DrawLine(k == 1 ? p : new Pen(p.Brush, p.Thickness * k), new Point(c.X, a), new Point(c.X, b));
            foreach (double[] t in new[] { new[] { a, 1.0 }, new[] { b, -1.0 } }) { var g = new StreamGeometry(); using (StreamGeometryContext x = g.Open()) { x.BeginFigure(new Point(c.X - s, t[0] - 3 * k * t[1]), true, true); x.LineTo(new Point(c.X + s, t[0] - 3 * k * t[1]), true, false); x.LineTo(new Point(c.X, t[0] + 8 * k * t[1]), true, false); } g.Freeze(); d.DrawGeometry(needle.Brush, null, g); }
        }
        class Halo : FrameworkElement
        {
            readonly DrawWindow w; public Halo(DrawWindow o) { w = o; IsHitTestVisible = false; }
            static readonly Typeface face = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            static readonly Brush disc = Ice(Color.FromArgb(0xE6, 0x0C, 0x13, 0x22)), ink = Ice(Color.FromRgb(0xD8, 0xF6, 0xFF)); static readonly Pen shade = Line(Color.FromArgb(0xB0, 0, 0, 0), 3), light = Line(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF), 1.2), rim = Line(Color.FromArgb(0x60, 0x22, 0xE6, 0xFF), 1.2), pick = Line(Color.FromRgb(0xFF, 0x3D, 0xA8), 1.6), tie = Line(Color.FromArgb(0xC0, 0xFF, 0x3D, 0xA8), 3); static Brush[] tints;
            static Brush Ice(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
            static Pen Line(Color c, double t) { var p = new Pen(Ice(c), t); p.Freeze(); return p; }
            void Tag(DrawingContext d, string s, Point c) { var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 13, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip); d.DrawRoundedRectangle(disc, null, new Rect(c.X - t.Width / 2 - 9, c.Y - t.Height / 2 - 3, t.Width + 18, t.Height + 6), 10, 10); d.DrawText(t, new Point(c.X - t.Width / 2, c.Y - t.Height / 2)); }
            void Chosen(DrawingContext d)
            {
                if (w.sel.Count == 0) return; Dictionary<int, Thing> map = Look.Map(w.things); foreach (Thing t in w.things) if (w.sel.Contains(t.Id) && t.Known) { double[] p = Look.Ends(t, map); if (t.IsLine) d.DrawLine(pick, w.Out(new Point(p[0], p[1])), w.Out(new Point(p[2], p[3]))); else { if (t.R != 0) d.PushTransform(Look.Spun(t.R, w.Out(Look.Pivot(t, p)))); d.DrawRectangle(null, pick, w.Frame1(t, p)); if (t.R != 0) d.Pop(); } }
                Thing one = w.One; if (w.spinner) { Ring(d, map, one); return; } if (one != null && one.Known && (one.P.Length >= 4 || one.IsText)) foreach (Point g in w.Grips(one)) d.DrawEllipse(Brushes.White, pick, g, 5.5, 5.5);
            }
            // Круг вокруг того, что крутят: за кружок на нём тянут мышью.
            void Ring(DrawingContext d, Dictionary<int, Thing> map, Thing one)
            {
                bool drag = w.down && w.act == Act.Turn, fresh = unchecked(Environment.TickCount - w.spinAt) < 1000; Point c = drag || fresh && w.spinLast == w.things ? w.spinO : w.Middle(w.things); double far = 0; foreach (Thing t in w.things) if (w.sel.Contains(t.Id) && t.Known) { Rect r = Look.Bounds(t, Look.Ends(t, map)); foreach (Point q in Corners(r)) far = Math.Max(far, (q - c).Length); }
                Point o = w.Out(c); double all = Math.Max(20, Math.Min(ActualWidth, ActualHeight) / 2 - 16), R = Math.Min(all, far * w.z + 26), g = one != null && one.Turns ? one.R : w.spinLast == w.things || drag ? w.spinSum : 0, f = g * Math.PI / 180; d.DrawEllipse(null, shade, o, R, R); d.DrawEllipse(null, tie, o, R, R); var k = new Point(o.X + R * Math.Sin(f), o.Y - R * Math.Cos(f)); d.DrawEllipse(Brushes.White, tie, k, 9, 9);
                if (drag || fresh) Tag(d, Math.Round(g > 180 ? g - 360 : g, 1).ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")) + "°", o);
            }
            protected override void OnRender(DrawingContext d)
            {
                int tick = Environment.TickCount; Chosen(d); if (unchecked(tick - w.zoomedAt) < 1000) Tag(d, "Масштаб " + Math.Round(w.z * 100) + "%", new Point(ActualWidth / 2, 20)); if (w.down && w.act == Act.Frame) d.DrawRectangle(Ice(Color.FromArgb(0x22, 0xFF, 0x3D, 0xA8)), pick, new Rect(w.first, w.at));
                bool sizing = w.wheel == Wheel1.None && w.pen != "select" && unchecked(tick - w.sizedAt) < 1000; if (!w.over && w.wheel == Wheel1.None && !sizing) return; Point c = w.over ? w.at : new Point(ActualWidth / 2, ActualHeight / 2); double all = w.pen == "select" || w.pen == "fill" || w.pen == "text" ? 4 : Math.Max(.6, w.wide / 2 * w.z), r = all; bool mine = w.wheel == Wheel1.None && (w.down && w.act == Act.Puck || w.down && w.act == Act.Ring || !w.down && w.OnPuck(c) > -2); if (mine) return;
                if (w.IsLine1 && w.wheel == Wheel1.None) { Thing f = Look.Figure(w.things, w.On(w.at)); if (f != null) { d.PushTransform(new MatrixTransform(w.z, 0, 0, w.z, w.ox, w.oy)); d.DrawGeometry(null, new Pen(tie.Brush, 3 / w.z), Look.Outline(f, f.P)); d.Pop(); } } // стрелка прикрепится к этой фигуре
                if (w.pen == "text" && w.wheel == Wheel1.None) { double h = Math.Max(8, (sizing || !w.down ? w.font : 0) * w.z); foreach (Pen p in new[] { shade, light }) { d.DrawLine(p, new Point(c.X, c.Y - h * .6), new Point(c.X, c.Y + h * .5)); d.DrawLine(p, new Point(c.X - 4, c.Y - h * .6), new Point(c.X + 4, c.Y - h * .6)); d.DrawLine(p, new Point(c.X - 4, c.Y + h * .5), new Point(c.X + 4, c.Y + h * .5)); } }
                else if (w.pen != "select")
                {
                    if (sizing) d.DrawEllipse(Ice(w.pen == "erase" ? Color.FromArgb(0x30, 0x8A, 0x97, 0xA8) : Color.FromArgb(0x58, w.color.R, w.color.G, w.color.B)), null, c, all, all); d.DrawEllipse(null, shade, c, r + 1, r + 1); d.DrawEllipse(null, light, c, r + 1, r + 1);
                    if (r < 5) foreach (Pen p in new[] { shade, light }) { d.DrawLine(p, new Point(c.X - 11, c.Y), new Point(c.X - 6, c.Y)); d.DrawLine(p, new Point(c.X + 6, c.Y), new Point(c.X + 11, c.Y)); d.DrawLine(p, new Point(c.X, c.Y - 11), new Point(c.X, c.Y - 6)); d.DrawLine(p, new Point(c.X, c.Y + 6), new Point(c.X, c.Y + 11)); }
                }
                if (sizing) { double v = w.pen == "text" ? w.font : w.wide, y = c.Y + Math.Max(all, w.pen == "text" ? w.font * w.z / 2 : 0) + 20; if (y > ActualHeight - 14) y = c.Y - all - 20; if (y < 14) y = c.Y; Tag(d, "Размер " + (v < 10 ? v.ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) : Math.Round(v).ToString()), new Point(c.X, y)); }
                if (w.wheel == Wheel1.None) return;
                // Наверху стоит то, что выбрано.
                bool kit = w.wheel == Wheel1.Tools; double R = w.Reach; c = w.Hub; d.DrawEllipse(null, new Pen(disc, 40), c, R, R);
                if (kit)
                {
                    d.DrawEllipse(null, rim, c, R + 20, R + 20); d.DrawEllipse(null, rim, c, R - 20, R - 20); int now = Index(w.seen); for (int i = 0; i < N; i++) { double g = (i + .5 - w.seen) * Math.PI * 2 / N; d.DrawLine(rim, new Point(c.X + (R - 20) * Math.Sin(g), c.Y - (R - 20) * Math.Cos(g)), new Point(c.X + (R + 20) * Math.Sin(g), c.Y - (R + 20) * Math.Cos(g))); } Needle(d, c, R, 20, 1);
                    for (int i = 0; i < N; i++)
                    {
                        double f = (i - w.seen) * Math.PI * 2 / N; var p = new Point(c.X + R * Math.Sin(f), c.Y - R * Math.Cos(f)); bool on = i == now; double hot = w.Hot(i), k = .8 + .4 * hot; if (hot > 0) { Color m = Hue.Rgb(0xC2, 0x2F, 0x80); d.DrawEllipse(Ice(Color.FromArgb((byte)(255 * hot), m.R, m.G, m.B)), on ? light : null, p, 12 + 9 * hot, 12 + 9 * hot); }
                        d.PushTransform(new MatrixTransform(k, 0, 0, k, p.X - 12 * k, p.Y - 12 * k)); d.DrawGeometry(null, new Pen(on ? Brushes.White : ink, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Icons[i]); d.Pop();
                    }
                    Tag(d, Kit1[now][1], new Point(c.X, c.Y - R - 38));
                }
                else
                {
                    const int n = 120; if (tints == null) tints = Enumerable.Range(0, n).Select(i => Ice(Tint((i + .5) / n))).ToArray(); for (int i = 0; i < n; i++) { double a = ((double)i / n - w.hueSeen) * Math.PI * 2, b = ((i + 1.15) / n - w.hueSeen) * Math.PI * 2; d.DrawLine(new Pen(tints[i], 24), new Point(c.X + R * Math.Sin(a), c.Y - R * Math.Cos(a)), new Point(c.X + R * Math.Sin(b), c.Y - R * Math.Cos(b))); }
                    d.DrawEllipse(null, rim, c, R + 20, R + 20); d.DrawEllipse(null, rim, c, R - 20, R - 20); d.DrawEllipse(Ice(w.color), new Pen(Brushes.White, 3), new Point(c.X, c.Y - R), 19, 19);
                }
                if (w.over && w.pen != "select") { d.DrawEllipse(null, shade, w.at, 5, 5); d.DrawEllipse(null, light, w.at, 5, 5); } // курсор поверх круга
            }
        }
    }
}
