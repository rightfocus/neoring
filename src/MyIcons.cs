// Свои значки для кнопок кольца. Рисуются только ровными линиями, кругами, прямоугольниками, треугольниками и дугами по сетке: от руки нельзя.
// Их же умеет составить ИИ. Хранятся в Icons.json рядом с программой.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    // Фигура на поле 24 на 24. line: x1 y1 x2 y2; circle: cx cy r; rect: x y ширина высота; tri: x y ширина высота (высота меньше нуля: вершиной вниз); arc: x1 y1 x2 y2 радиус сторона(0 или 1).
    class Mark
    {
        public string K = ""; public double[] V = new double[0]; static readonly Dictionary<string, int> Need = new Dictionary<string, int> { { "line", 4 }, { "circle", 3 }, { "rect", 4 }, { "tri", 4 }, { "arc", 6 } };
        static double Snap(double v) { return Math.Round(v * 2) / 2; } static double In(double v) { return Math.Max(1, Math.Min(23, Snap(v))); }
        // null: такой фигуры нет или она вырождена.
        public Mark Tidy()
        {
            int n; if (V == null || !Need.TryGetValue(K ?? "", out n) || V.Length < n || V.Any(x => double.IsNaN(x) || double.IsInfinity(x) || Math.Abs(x) > 1000)) return null; double[] v = V.Take(n).ToArray();
            if (K == "circle") { v[0] = In(v[0]); v[1] = In(v[1]); v[2] = Math.Min(Snap(v[2]), new[] { v[0] - 1, 23 - v[0], v[1] - 1, 23 - v[1] }.Min()); return v[2] < .5 ? null : new Mark { K = K, V = v }; }
            if (K == "rect" || K == "tri") { bool down = v[3] < 0; double x1 = In(Math.Min(v[0], v[0] + v[2])), x2 = In(Math.Max(v[0], v[0] + v[2])), y1 = In(down && K == "tri" ? v[1] : Math.Min(v[1], v[1] + v[3])), y2 = In(down && K == "tri" ? v[1] - v[3] : Math.Max(v[1], v[1] + v[3])); return x2 - x1 < 1 || y2 - y1 < 1 ? null : new Mark { K = K, V = new[] { x1, y1, x2 - x1, down && K == "tri" ? y1 - y2 : y2 - y1 } }; }
            for (int i = 0; i < 4; i++) v[i] = In(v[i]); double far = Math.Sqrt((v[0] - v[2]) * (v[0] - v[2]) + (v[1] - v[3]) * (v[1] - v[3])); if (far < 1) return null; if (K == "arc") { v[4] = Math.Max(far / 2, Math.Min(40, v[4])); v[5] = v[5] > .5 ? 1 : 0; } return new Mark { K = K, V = v };
        }
        public Mark Mirror()
        {
            double[] v = (double[])V.Clone(); if (K == "circle") v[0] = 24 - v[0]; else if (K == "rect" || K == "tri") v[0] = 24 - v[0] - v[2]; else { v[0] = 24 - v[0]; v[2] = 24 - v[2]; if (K == "arc") v[5] = 1 - v[5]; } return new Mark { K = K, V = v };
        }
        public string Key { get { return K + string.Join(",", K == "line" && (V[0] > V[2] || V[0] == V[2] && V[1] > V[3]) ? new[] { V[2], V[3], V[0], V[1] } : V); } }
        // k, dx, dy: увеличить и сдвинуть, чтобы значок занял всё поле.
        public string Draw(double k = 1, double dx = 0, double dy = 0)
        {
            Func<double, string> s = v => Math.Round(v, 3).ToString(CultureInfo.InvariantCulture); Func<double, double, string> p = (x, y) => s(x * k + dx) + "," + s(y * k + dy); double[] a = V;
            switch (K)
            {
                case "line": return "M" + p(a[0], a[1]) + "L" + p(a[2], a[3]);
                case "circle": { string r = s(a[2] * k) + "," + s(a[2] * k); return "M" + p(a[0] - a[2], a[1]) + "A" + r + " 0 1 1 " + p(a[0] + a[2], a[1]) + "A" + r + " 0 1 1 " + p(a[0] - a[2], a[1]) + "Z"; }
                case "rect": { double q = Math.Min(1.5, Math.Min(a[2], a[3]) / 3), x = a[0], y = a[1], z = x + a[2], w = y + a[3]; string r = "A" + s(q * k) + "," + s(q * k) + " 0 0 1 "; return "M" + p(x + q, y) + "L" + p(z - q, y) + r + p(z, y + q) + "L" + p(z, w - q) + r + p(z - q, w) + "L" + p(x + q, w) + r + p(x, w - q) + "L" + p(x, y + q) + r + p(x + q, y) + "Z"; }
                case "tri": { double x = a[0], z = x + a[2], h = Math.Abs(a[3]), top = a[1], low = top + h; return a[3] > 0 ? "M" + p((x + z) / 2, top) + "L" + p(z, low) + "L" + p(x, low) + "Z" : "M" + p((x + z) / 2, low) + "L" + p(z, top) + "L" + p(x, top) + "Z"; }
                default: return "M" + p(a[0], a[1]) + "A" + s(a[4] * k) + "," + s(a[4] * k) + " 0 0 " + (a[5] > .5 ? "1 " : "0 ") + p(a[2], a[3]);
            }
        }
    }

    class MyIcon { public string Code = "", Name = ""; public List<Mark> Marks = new List<Mark>(); }

    static class MyIcons
    {
        public const int Most = 24, Shelf = 200; const int First = 0xEE00; public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Icons.json"); static List<MyIcon> all; static readonly Dictionary<string, Geometry> drawn = new Dictionary<string, Geometry>();
        public static event Action Changed; public static event Action<int, string> Placed; // номер кнопки кольца и значок
        public static List<MyIcon> All { get { if (all == null) try { all = !File.Exists(FilePath) ? new List<MyIcon>() : (new JavaScriptSerializer().Deserialize<List<MyIcon>>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new List<MyIcon>()).Where(i => i != null && i.Code != null && i.Code.Length == 1 && i.Code[0] >= First && i.Code[0] < First + Shelf).ToList(); } catch (Exception) { all = new List<MyIcon>(); broken = true; } return all; } }
        static bool broken; // файл не прочитался: перед записью сохраним его копию
        public static List<Mark> Tidy(IEnumerable<Mark> l) { return (l ?? new Mark[0]).Where(m => m != null).Select(m => m.Tidy()).Where(m => m != null).GroupBy(m => m.Key).Select(g => g.First()).Take(Most).ToList(); }
        public static Geometry Shape(List<Mark> l, bool fit)
        {
            if (l.Count == 0) return Geometry.Empty; Geometry g = Geometry.Parse(string.Join(" ", l.Select(m => m.Draw()))); if (fit) { Rect b = g.Bounds; double k = Math.Min(2.5, 20 / Math.Max(1, Math.Max(b.Width, b.Height))); g = Geometry.Parse(string.Join(" ", l.Select(m => m.Draw(k, 12 - (b.X + b.Width / 2) * k, 12 - (b.Y + b.Height / 2) * k)))); } g.Freeze(); return g;
        }
        public static Geometry Get(string code)
        {
            if (code == null || code.Length != 1 || code[0] < First || code[0] >= First + Shelf) return null; Geometry g; if (drawn.TryGetValue(code, out g)) return g; MyIcon i = All.FirstOrDefault(x => x.Code == code); if (i == null) return null; try { g = Shape(Tidy(i.Marks), true); } catch (FormatException) { g = null; } return drawn[code] = g;
        }
        static void Write(List<MyIcon> l) { if (broken && File.Exists(FilePath)) { File.Copy(FilePath, FilePath + ".bad", true); broken = false; } SongStore.Write(FilePath, new JavaScriptSerializer().Serialize(l)); all = l; drawn.Clear(); var c = Changed; if (c != null) c(); }
        // code null: новый значок. Возвращает его код.
        public static string Save(string code, string name, List<Mark> marks)
        {
            var l = Tidy(marks); if (l.Count == 0) throw new InvalidOperationException("Значок пока пустой."); var a = All.ToList(); int at = a.FindIndex(x => x.Code == code); if (at < 0) { int n = Enumerable.Range(First, Shelf).FirstOrDefault(c => a.All(x => x.Code[0] != c)); if (n == 0) throw new InvalidOperationException("Своих значков уже " + Shelf + ". Удалите ненужные."); code = ((char)n).ToString(); }
            name = Regex.Replace(name ?? "", @"\s+", " ").Trim(); if (name.Length > 40) name = name.Substring(0, 40); var i = new MyIcon { Code = code, Name = name.Length > 0 ? name : "Мой значок", Marks = l }; if (at < 0) a.Insert(0, i); else a[at] = i; Write(a); App.RefreshRing(); return code;
        }
        public static void Remove(string code) { Item used = Config.Items.FirstOrDefault(i => i.Glyph == code); if (used != null) throw new InvalidOperationException("Этот значок стоит на кнопке «" + used.Name + "». Сначала поставьте на неё другой."); Write(All.Where(x => x.Code != code).ToList()); }
        public static void Place(int button, string code) { string was = Config.Items[button].Glyph; Config.Items[button].Glyph = code; try { Config.Save(); } catch (Exception) { Config.Items[button].Glyph = was; throw; } App.RefreshRing(); var p = Placed; if (p != null) p(button, code); }

        // ---- значок от ИИ ----
        public const string Rules = "Ты рисуешь минималистичные контурные иконки одной линией. Отвечай ТОЛЬКО одним объектом JSON по описанной схеме, без пояснений и без Markdown.";
        public static string Ask(string wish, List<Mark> now)
        {
            return "Нарисуй иконку: " + wish.Trim() + "\n\nПоле 24 на 24, x вправо, y вниз, координаты от 1 до 23 с шагом 0.5. Все фигуры только контуром, без заливки, толщина линии около 1.5. Иконка видна в размере 24 пикселя, поэтому рисуй узнаваемый силуэт, лучше 3-12 фигур, не больше " + Most + ", без мелочей ближе 1.5 друг к другу. Концы соседних линий должны точно совпадать. Займи почти всё поле и держи середину в точке 12,12.\n"
                + "Фигуры: {\"k\":\"line\",\"v\":[x1,y1,x2,y2]}, {\"k\":\"circle\",\"v\":[cx,cy,r]}, {\"k\":\"rect\",\"v\":[x,y,ширина,высота]} со скруглёнными углами, {\"k\":\"tri\",\"v\":[x,y,ширина,высота]} равнобедренный треугольник вершиной вверх, а с отрицательной высотой вершиной вниз, {\"k\":\"arc\",\"v\":[x1,y1,x2,y2,радиус,сторона]} дуга не больше полукруга, сторона 1: по часовой стрелке от первой точки ко второй, 0: против.\n"
                + "Ответ: {\"name\":\"короткое имя по-русски\",\"shapes\":[...]}" + (now.Count == 0 ? "" : "\n\nСейчас нарисовано (если просят поправить, меняй это): " + new JavaScriptSerializer().Serialize(now.Select(m => new { k = m.K, v = m.V })));
        }
        public static List<Mark> Read(string text, out string name)
        {
            int a = text.IndexOf('{'), z = text.LastIndexOf('}'); D d = null; if (a >= 0 && z > a) try { d = new JavaScriptSerializer().DeserializeObject(text.Substring(a, z - a + 1)) as D; } catch (ArgumentException) { } if (d == null) throw new InvalidOperationException("ИИ ответил не значком. Попробуйте описать иначе.");
            object o; name = d.TryGetValue("name", out o) ? o as string ?? "" : ""; var l = new List<Mark>(); object[] s = d.TryGetValue("shapes", out o) ? o as object[] : null; foreach (D m in (s ?? new object[0]).OfType<D>()) { object k, v; if (!m.TryGetValue("k", out k) || !m.TryGetValue("v", out v) || !(v is object[])) continue; try { l.Add(new Mark { K = k as string ?? "", V = ((object[])v).Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray() }); } catch (Exception) { } }
            l = Tidy(l); if (l.Count == 0) throw new InvalidOperationException("ИИ прислал пустой значок. Попробуйте описать иначе."); return l;
        }
    }

    // Поле для рисования: фигура тянется от точки к точке сетки, правая кнопка убирает фигуру под курсором.
    class IconPad : FrameworkElement
    {
        public List<Mark> Marks = new List<Mark>(); public string Tool = "line"; public bool Twin; public Action Changed; public Action<string> Say; Point? from; Point now; const int Cells = 24;
        public IconPad() { Width = Height = 336; Cursor = Cursors.Cross; ClipToBounds = true; }
        double Z { get { return ActualWidth / Cells; } }
        Point Cell(Point p) { return new Point(Math.Max(1, Math.Min(23, Math.Round(p.X / Z))), Math.Max(1, Math.Min(23, Math.Round(p.Y / Z)))); }
        public static Mark Make(string tool, Point a, Point b)
        {
            double w = b.X - a.X, h = b.Y - a.Y, far = Math.Sqrt(w * w + h * h); if (tool == "circle") return new Mark { K = tool, V = new[] { a.X, a.Y, Math.Round(far * 2) / 2 } }.Tidy(); if (tool == "rect") return new Mark { K = tool, V = new[] { Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(w), Math.Abs(h) } }.Tidy();
            if (tool == "tri") return new Mark { K = tool, V = new[] { Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(w), h < 0 ? -Math.Abs(h) : Math.Abs(h) } }.Tidy(); if (tool == "arc") return new Mark { K = tool, V = new[] { a.X, a.Y, b.X, b.Y, far / 2, 1 } }.Tidy(); return new Mark { K = "line", V = new[] { a.X, a.Y, b.X, b.Y } }.Tidy();
        }
        public void Add(Point a, Point b) { Mark m = Make(Tool, a, b); if (m == null) return; var l = new List<Mark> { m }; if (Twin) l.Add(m.Mirror()); if (MyIcons.Tidy(Marks.Concat(l)).Count <= Marks.Count) { Say(Marks.Count >= MyIcons.Most ? "Больше " + MyIcons.Most + " фигур не нужно: в кольце значок маленький" : "Такая фигура уже есть"); return; } Marks = MyIcons.Tidy(Marks.Concat(l)); Changed(); InvalidateVisual(); }
        public void Drop(Point p) { var near = Marks.Select(m => new { m, g = Geometry.Parse(m.Draw()) }).LastOrDefault(x => x.g.StrokeContains(new Pen(Brushes.White, 1.6), p)); if (near == null) return; Marks = Marks.Where(m => m != near.m).ToList(); Changed(); InvalidateVisual(); }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, z = Z; d.DrawRoundedRectangle(NeoWindow.Calm, null, new Rect(0, 0, w, w), 18, 18); var dot = new SolidColorBrush(Hue.Argb(0x50, 0x7F, 0xC8, 0xE8)); for (int x = 1; x < Cells; x++) for (int y = 1; y < Cells; y++) { double r = x == 12 || y == 12 ? 1.6 : .9; d.DrawEllipse(dot, null, new Point(x * z, y * z), r, r); }
            d.PushTransform(new ScaleTransform(z, z)); Action<IEnumerable<Mark>, Color, double> ink = (l, c, t) => { foreach (Mark m in l) d.DrawGeometry(null, new Pen(new SolidColorBrush(c), t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse(m.Draw())); };
            ink(Marks, Hue.Argb(0x40, 0x22, 0xE6, 0xFF), 2.6); ink(Marks, Hue.Rgb(0x22, 0xE6, 0xFF), 1.2); if (from != null) { Mark m = Make(Tool, from.Value, now); if (m != null) ink(Twin ? new[] { m, m.Mirror() } : new[] { m }, Hue.Rgb(0xFF, 0x3D, 0xA8), 1.2); } d.Pop();
            Point at = from != null || IsMouseOver ? now : new Point(-9, -9); d.DrawEllipse(new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)), null, new Point(at.X * z, at.Y * z), 4, 4);
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { now = Cell(e.GetPosition(this)); from = now; CaptureMouse(); InvalidateVisual(); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { Point p = Cell(e.GetPosition(this)); if (p == now) return; now = p; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { InvalidateVisual(); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { Point? a = from; from = null; ReleaseMouseCapture(); if (a != null) Add(a.Value, Cell(e.GetPosition(this))); InvalidateVisual(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { from = null; InvalidateVisual(); }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { Point p = e.GetPosition(this); Drop(new Point(p.X / Z, p.Y / Z)); e.Handled = true; }
    }

    class IconWindow : NeoWindow
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Red { get { return new SolidColorBrush(Hue.Rgb(0xC2, 0x2F, 0x80)); } } static Brush Wine { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } } readonly IconPad pad = new IconPad(); readonly List<List<Mark>> past = new List<List<Mark>>(); List<Mark> was = new List<Mark>(); string code; Process running; bool thinking, stopped, gone;
        readonly TextBox name = new TextBox { Height = 34, MaxLength = 40 }, wish = new TextBox { Height = 34, MaxLength = 400 }; readonly ComboBox who = new ComboBox { Width = 96, Height = 34, Margin = new Thickness(0, 0, 8, 0) }, button = new ComboBox { Height = 34 }; readonly Button go = Btn("Нарисовать"), save = Btn("Сохранить"), put = Btn("Поставить"), undo = Btn("Отменить"), clear = Btn("Очистить"), fresh = new Button { Content = "Новый значок", Focusable = false, HorizontalAlignment = HorizontalAlignment.Left }; readonly CheckBox twin = new CheckBox { Content = "Зеркально", ToolTip = "Всё, что нарисовано слева, сразу повторяется справа", Margin = new Thickness(0, 0, 8, 8) };
        readonly System.Windows.Shapes.Path small = Pic(26), big = Pic(56); readonly WrapPanel mine = new WrapPanel(), tools = new WrapPanel(); readonly TextBlock say = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left });
        static Button Btn(string s) { return new Button { Content = s, Margin = new Thickness(0, 0, 8, 8), Focusable = false }; } static TextBlock Word(string s) { return new TextBlock { Text = s, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) }; }
        static System.Windows.Shapes.Path Pic(double size) { return new System.Windows.Shapes.Path { Width = 24, Height = 24, Stroke = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, LayoutTransform = new ScaleTransform(size / 24, size / 24), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center }; }
        readonly Game toy; // значок рисуют игре, а не кнопке кольца
        public IconWindow(Game game = null) : base(game == null ? "Свои значки" : "Иконка игры", true)
        {
            toy = game;
            Width = 820; Height = 640; MinWidth = 480; MinHeight = 420; Growable(); foreach (Button b in new[] { go, save, put }) { b.Background = Wine; b.Foreground = Brushes.White; } who.Items.Add("Claude"); who.Items.Add("Grok"); who.SelectedIndex = Config.Ai == "grok" ? 1 : 0; AutomationProperties.SetName(who, "Кто рисует"); AutomationProperties.SetName(wish, "Что нарисовать"); AutomationProperties.SetName(name, "Название значка"); AutomationProperties.SetName(button, "Кнопка кольца");
            foreach (var t in new[] { new[] { "line", "Линия" }, new[] { "circle", "Круг" }, new[] { "rect", "Прямоугольник" }, new[] { "tri", "Треугольник" }, new[] { "arc", "Дуга" } }) { string k = t[0]; var b = Btn(t[1]); b.Tag = k; b.Height = 30; b.FontSize = 13; b.Click += delegate { pad.Tool = k; Tools(); }; tools.Children.Add(b); } Tools();
            var left = new StackPanel { Width = 344, Margin = new Thickness(0, 0, 18, 8) }; left.Children.Add(tools); left.Children.Add(pad); pad.HorizontalAlignment = HorizontalAlignment.Left; var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; foreach (UIElement e in new UIElement[] { undo, clear, twin }) row.Children.Add(e); left.Children.Add(row); left.Children.Add(Word("Тяните мышью от точки к точке, круг рисуется от середины. Правая кнопка убирает фигуру"));
            var ask = new DockPanel { Margin = new Thickness(0, 0, 0, 16) }; DockPanel.SetDock(who, Dock.Left); DockPanel.SetDock(go, Dock.Right); go.Margin = new Thickness(8, 0, 0, 0); go.Height = 34; ask.Children.Add(who); ask.Children.Add(go); ask.Children.Add(wish);
            var see = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10), Height = 60 }; see.Children.Add(big); see.Children.Add(small); see.Children.Add(new TextBlock { Text = toy == null ? "Так он выглядит в кольце" : "Рисунок иконки", FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center });
            var keep = new DockPanel { Margin = new Thickness(0, 0, 0, 16) }; DockPanel.SetDock(save, Dock.Right); save.Margin = new Thickness(8, 0, 0, 0); keep.Children.Add(save); keep.Children.Add(name); var set = new DockPanel { Margin = new Thickness(0, 0, 0, 16) }; DockPanel.SetDock(put, Dock.Right); put.Margin = new Thickness(8, 0, 0, 0); set.Children.Add(put); set.Children.Add(button);
            var right = new StackPanel { Width = 372 }; foreach (UIElement e in new UIElement[] { Word("Опишите, что нарисовать, или рисуйте фигурами слева"), ask, see, Word("Название"), keep, Word(toy == null ? "На какую кнопку кольца поставить" : (toy.Voice ? "Для голоса «" : "Для игры «") + toy.Name + "»"), set, Word("Мои значки. Щелчок: открыть, правая кнопка: удалить"), mine, fresh }) right.Children.Add(e);
            var all = new WrapPanel(); all.Children.Add(left); all.Children.Add(right); var p = new DockPanel(); DockPanel.SetDock(say, Dock.Bottom); p.Children.Add(say); p.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = all, Focusable = false }); Body = p;
            pad.Say = Say; pad.Changed = delegate { Past(); See(); }; twin.Click += delegate { pad.Twin = twin.IsChecked == true; }; undo.Click += delegate { if (past.Count == 0) return; was = past[past.Count - 1]; past.RemoveAt(past.Count - 1); pad.Marks = was; pad.InvalidateVisual(); See(); }; clear.Click += delegate { if (pad.Marks.Count == 0) return; pad.Marks = new List<Mark>(); Past(); pad.InvalidateVisual(); See(); };
            fresh.Click += delegate { Load(null, "", new List<Mark>()); Say("Новый значок"); }; save.Click += delegate { Save(); }; put.Click += delegate { Put(); }; go.Click += delegate { if (thinking) Stop(); else Ask(); }; wish.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter && !thinking) { e.Handled = true; Ask(); } };
            Action again = delegate { Dispatcher.BeginInvoke(new Action(Mine)); }; MyIcons.Changed += again; Closed += delegate { gone = true; MyIcons.Changed -= again; Stop(); }; IsVisibleChanged += delegate { if (IsVisible) Buttons(); }; Buttons(); Mine(); See(); if (toy != null) { button.Visibility = Visibility.Collapsed; put.Content = toy.Voice ? "Поставить голосу" : "Поставить игре"; put.Margin = new Thickness(0); set.HorizontalAlignment = HorizontalAlignment.Left; var l = GameMenus.Marks(toy); if (l.Count > 0) Load(null, toy.Name, l); }
        }
        void Say(string s) { say.Text = s; }
        void Tools() { foreach (Button b in tools.Children) { bool on = (string)b.Tag == pad.Tool; if (on) { b.Background = Red; b.Foreground = Brushes.White; } else { b.ClearValue(BackgroundProperty); b.ClearValue(ForegroundProperty); } } }
        void Past() { past.Add(was); if (past.Count > 100) past.RemoveAt(0); was = pad.Marks; }
        void See() { Geometry g = MyIcons.Shape(pad.Marks, true); small.Data = big.Data = g; save.IsEnabled = put.IsEnabled = pad.Marks.Count > 0 && !thinking; undo.IsEnabled = past.Count > 0 && !thinking; }
        void Buttons() { int k = button.SelectedIndex; button.Items.Clear(); for (int i = 0; i < Config.Items.Count; i++) if (Config.Items[i].Type != "none") button.Items.Add(new ComboBoxItem { Content = Config.Items[i].Name.Length > 0 ? Config.Items[i].Name : "Кнопка " + (i + 1), Tag = i }); button.SelectedIndex = k >= 0 && k < button.Items.Count ? k : 0; }
        void Load(string c, string n, List<Mark> l) { code = c; name.Text = n; pad.Marks = MyIcons.Tidy(l); past.Clear(); was = pad.Marks; pad.InvalidateVisual(); See(); Mine(); }
        void Mine()
        {
            if (gone) return; mine.Children.Clear(); foreach (MyIcon x in MyIcons.All) { MyIcon i = x; var p = Pic(24); p.Margin = new Thickness(0); p.Data = MyIcons.Get(i.Code); var b = new Button { Content = p, Width = 46, Height = 46, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 8), ToolTip = i.Name, Focusable = false }; if (i.Code == code) b.Background = Wine; AutomationProperties.SetName(b, i.Name); b.Click += delegate { if (!thinking) { Load(i.Code, i.Name, i.Marks); Say("Открыт значок «" + i.Name + "»"); } };
                b.PreviewMouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; var m = new ContextMenu { PlacementTarget = b }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; var d = new MenuItem { Header = "Удалить «" + i.Name.Replace("_", "__") + "»" }; d.Click += delegate { try { MyIcons.Remove(i.Code); if (code == i.Code) code = null; Say("Значок удалён"); } catch (Exception ex) { Say(ex.Message); } }; m.Items.Add(d); m.IsOpen = true; }; mine.Children.Add(b); }
            if (mine.Children.Count == 0) mine.Children.Add(Word("Пока нет ни одного"));
        }
        bool Save() { try { code = MyIcons.Save(code, name.Text, pad.Marks); if (name.Text.Trim().Length == 0) name.Text = "Мой значок"; Mine(); Say("Значок сохранён"); return true; } catch (Exception ex) { Say("Не сохранилось: " + ex.Message); return false; } }
        void Put() { if (toy != null) { try { GameMenus.Icon(toy, pad.Marks); App.GamesAgain(); Say((toy.Voice ? "Готово: иконка у голоса «" : "Готово: иконка у игры «") + toy.Name + "»"); } catch (Exception ex) { Say("Не получилось: " + ex.Message); } return; } var i = button.SelectedItem as ComboBoxItem; if (i == null || !Save()) return; try { MyIcons.Place((int)i.Tag, code); Say("Готово: значок стоит на кнопке «" + i.Content + "»"); } catch (Exception ex) { Say("Не получилось: " + ex.Message); } }
        void Stop() { if (!thinking) return; stopped = true; Process p = running; if (p != null) try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
        async void Ask()
        {
            string w = wish.Text.Trim(); if (w.Length == 0) { Say("Напишите, что нарисовать, например «ракета» или «котик»"); wish.Focus(); return; } string by = who.SelectedIndex == 1 ? "grok" : "claude"; if (Ai.Exe(by) == null) { Say(Ai.NameOf(by) + " не установлен на этом компьютере. Выберите другого"); return; }
            thinking = true; stopped = false; go.Content = "Стоп"; pad.IsEnabled = wish.IsEnabled = who.IsEnabled = clear.IsEnabled = fresh.IsEnabled = false; See(); Say(Ai.NameOf(by) + " рисует…"); List<Mark> now = pad.Marks, got = null; string called = "", bad = null;
            try { await Task.Run(delegate { Ai.Result r = Ai.Ask(MyIcons.Ask(w, now), p => { running = p; if (stopped) p.Kill(); }, MyIcons.Rules, null, by); running = null; if (stopped) return; if (!r.Ok) bad = r.NeedLogin ? "Нужно войти в аккаунт " + Ai.NameOf(by) + ": откройте чат с ним и нажмите «Подключить»" : r.Text; else got = MyIcons.Read(r.Text, out called); }); } catch (Exception ex) { bad = ex.Message; }
            running = null; thinking = false; if (gone) return; go.Content = "Нарисовать"; pad.IsEnabled = wish.IsEnabled = who.IsEnabled = clear.IsEnabled = fresh.IsEnabled = true; if (got != null && !stopped) { pad.Marks = got; Past(); pad.InvalidateVisual(); if (name.Text.Trim().Length == 0) name.Text = called; Say("Готово. Можно поправить фигурами и сохранить"); } else Say(stopped ? "Остановлено" : bad); See();
        }
    }
}
