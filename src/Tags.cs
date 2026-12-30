// Теги общей памяти: «Важное», «Нужно сделать» и любые свои. У записей о самочувствии отдельный набор. У записи может быть несколько тегов, у тега свой цвет.
// Лежат в Tags.json рядом с программой, ключ — имя файла в памяти. Телефон видит и меняет те же теги.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using D = System.Collections.Generic.Dictionary<string, object>;
using Path = System.IO.Path;

namespace NeoRing
{
    static class TagStore
    {
        public class Tag { public string Name, Color; }
        class Book { public List<Tag> All = new List<Tag>(), Feel; // Feel: свой набор записей о самочувствии
            public List<Tag> Set(bool feel) { return feel ? Feel : All; }
            public Dictionary<string, List<string>> Files = new Dictionary<string, List<string>>(); public string Voice = "Голосовая заметка"; }
        public const int Long = 30, Most = 100;
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Tags.json");
        static readonly string[] Paints = { "#FF5C7A", "#FFB03D", "#3DDC97", "#22C7E6", "#A78BFA", "#F472D0", "#C6E04A", "#7FA8FF" };
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; static readonly object Gate = new object(); static Book book;
        public static event Action Changed; // приходит и из потока связи с телефоном
        static Exception No(string s) { return new InvalidOperationException(s); }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase); }
        static Book Now
        {
            get
            {
                if (book != null) return book; if (!File.Exists(FilePath)) return book = new Book { All = { new Tag { Name = "Важное", Color = Paints[0] }, new Tag { Name = "Нужно сделать", Color = Paints[1] }, new Tag { Name = "Мелодия", Color = Paints[4] }, new Tag { Name = "Голосовая заметка", Color = Paints[3] } }, Feel = new List<Tag> { new Tag { Name = "Самочувствие", Color = Paints[2] }, new Tag { Name = "Событие", Color = Paints[7] }, new Tag { Name = "Трудности", Color = Paints[5] } } };
                Book b; try { b = Json.Deserialize<Book>(File.ReadAllText(FilePath, Encoding.UTF8)); } catch (Exception ex) { throw No("Теги не прочитались: " + ex.Message); } // не затираем файл, который не поняли
                b = b ?? new Book(); b.All = (b.All ?? new List<Tag>()).Where(x => x != null && !string.IsNullOrWhiteSpace(x.Name)).ToList(); b.Files = b.Files ?? new Dictionary<string, List<string>>(); if (b.Feel == null) Split(b); b.Feel.RemoveAll(x => x == null || string.IsNullOrWhiteSpace(x.Name)); foreach (Tag x in b.All.Concat(b.Feel)) if (Parse(x.Color) == null) x.Color = Paints[0]; return book = b;
            }
        }
        // Раньше набор был один на всё. К самочувствию уходят его теги и те, что уже стоят на его записях. В памяти остаётся всё, что она использует.
        static void Split(Book b)
        {
            var used = new HashSet<string>(); try { foreach (Feeling f in FeelStore.Load()) used.UnionWith(f.Tags); } catch (Exception) { } /* о том, что записи не читаются, скажет их окно */ string[] own = { FeelStore.Usual, "Событие", "Трудности" }, memory = { "Важное", "Нужно сделать", "Мелодия", "Голосовая заметка" };
            b.Feel = b.All.Where(x => own.Contains(x.Name) || used.Contains(x.Name)).Select(x => new Tag { Name = x.Name, Color = x.Color }).ToList();
            b.All.RemoveAll(x => b.Feel.Any(f => f.Name == x.Name) && !memory.Contains(x.Name) && x.Name != b.Voice && !b.Files.Values.Any(l => l != null && l.Contains(x.Name)));
            try { File.WriteAllText(FilePath + ".tmp", Json.Serialize(b), new UTF8Encoding(false)); File.Replace(FilePath + ".tmp", FilePath, null); } catch (IOException) { } catch (UnauthorizedAccessException) { } // запишется с первым изменением
        }
        // Меняет копию: если записать не вышло, в памяти остаётся то же, что на диске.
        static void Change(Action<Book> a)
        {
            lock (Gate)
            {
                Book b = Json.Deserialize<Book>(Json.Serialize(Now)); a(b); string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, Json.Serialize(b), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); book = b;
            }
            var c = Changed; if (c != null) c();
        }
        public static Color? Parse(string s) { int n; if (s == null || !Regex.IsMatch(s, "^#[0-9a-fA-F]{6}$") || !int.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) return null; return Color.FromRgb((byte)(n >> 16), (byte)(n >> 8), (byte)n); }
        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        public static List<Tag> All { get { return List(false); } }
        // feel: набор самочувствия, иначе набор памяти и мелодий.
        public static List<Tag> List(bool feel) { lock (Gate) return Now.Set(feel).Select(x => new Tag { Name = x.Name, Color = x.Color }).ToList(); }
        public static Color Paint(string name, bool feel = false) { Tag t = List(feel).FirstOrDefault(x => Same(x.Name, name)); return Parse(t == null ? Paints[0] : t.Color).Value; }
        public static List<string> Of(string file) { lock (Gate) return Now.All.Select(x => x.Name).Where(Raw(Now, Path.GetFileName(file)).Contains).ToList(); }
        // Голосовому, теги которого ещё не трогали, положен свой тег. Пустой список значит, что человек его снял.
        static List<string> Raw(Book b, string f) { List<string> l; if (b.Files.TryGetValue(f, out l)) return l; return b.Voice != null && MemoryStore.IsSound(f) ? new List<string> { b.Voice } : new List<string>(); }
        static string Clean(string s) { s = Regex.Replace(s ?? "", @"[\s\p{Cc}]+", " ").Trim(); if (s.Length == 0) throw No("Напишите название тега"); if (s.Length > Long) throw No("Название тега слишком длинное, не больше " + Long + " знаков"); return s; }
        public static string Add(string name, string color, bool feel = false)
        {
            string n = Clean(name); Tag had = List(feel).FirstOrDefault(x => Same(x.Name, n)); if (had != null) return had.Name;
            Change(b => { var all = b.Set(feel); if (all.Count >= Most) throw No("Тегов уже " + Most + ". Уберите лишние."); string c = Parse(color) != null ? color.ToUpperInvariant() : Paints.FirstOrDefault(p => !all.Any(x => x.Color == p)) ?? Paints[all.Count % Paints.Length]; all.Add(new Tag { Name = n, Color = c }); }); return n;
        }
        static Tag Get(Book b, string name, bool feel = false) { Tag t = b.Set(feel).FirstOrDefault(x => Same(x.Name, name)); if (t == null) throw No("Такого тега уже нет"); return t; }
        public static void Rename(string name, string to, bool feel = false)
        {
            to = Clean(to); string from = null; Change(b => { Tag t = Get(b, name, feel); if (b.Set(feel).Any(x => x != t && Same(x.Name, to))) throw No("Тег «" + to + "» уже есть"); string old = from = t.Name; t.Name = to; if (feel) return; if (b.Voice == old) b.Voice = to; foreach (List<string> l in b.Files.Values) { int i = l.IndexOf(old); if (i >= 0) l[i] = to; } }); if (feel) FeelStore.Retag(from, to);
        }
        public static void Recolor(string name, string color, bool feel = false) { if (Parse(color) == null) throw No("Не поняла цвет"); Change(b => Get(b, name, feel).Color = color.ToUpperInvariant()); }
        public static void Drop(string name, bool feel = false) { Change(b => { Tag t = Get(b, name, feel); name = t.Name; b.Set(feel).Remove(t); if (feel) return; if (b.Voice == t.Name) b.Voice = null; foreach (List<string> l in b.Files.Values) l.Remove(t.Name); }); if (feel) FeelStore.Retag(name, null); }
        public static int Used(string name, bool feel = false) { return feel ? FeelStore.Used(name) : MemoryStore.Load().Count(f => Of(f.Name).Contains(name)); }
        public static void Set(string file, IEnumerable<string> tags)
        {
            string f = Path.GetFileName(file ?? ""); if (f.Length == 0 || f.Length > 255) throw No("Не поняла, у какой записи теги"); var l = tags.ToList(); if (Of(f).SequenceEqual(All.Select(x => x.Name).Where(l.Contains))) return;
            Change(b => { var names = l.Select(x => Get(b, x).Name).Distinct().ToList(); b.Files[f] = names; });
        }
        // ---- телефон ----
        static string S(D q, string k) { object v; return q.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
        public static List<string> Names(D q, string k) { object o; q.TryGetValue(k, out o); var l = o as System.Collections.IEnumerable; return l == null || o is string ? new List<string>() : l.Cast<object>().Where(x => x is string).Select(x => (string)x).ToList(); }
        public static D Phone(string act, D q)
        {
            bool feel = S(q, "set") == "feel"; if (act == "add") Add(S(q, "name"), S(q, "color"), feel); else if (act == "rename") Rename(S(q, "name"), S(q, "to"), feel); else if (act == "drop") Drop(S(q, "name"), feel); else if (act == "color") Recolor(S(q, "name"), S(q, "color"), feel);
            else if (act == "set") { string f = S(q, "file"); if (!MemoryStore.Load().Any(x => x.Name == f)) throw No("Этой записи в памяти уже нет."); Set(f, Names(q, "tags")); }
            else if (act != "list") throw No("Эта версия NeoRing так не умеет.");
            lock (Gate) return new D { { "set", feel ? "feel" : "memory" }, { "all", Now.Set(feel).Select(x => x.Name).ToList() }, { "colors", Now.Set(feel).ToDictionary(x => x.Name, x => (object)x.Color) }, { "files", feel ? new D() : MemoryStore.Load().Select(f => f.Name).Distinct().Where(f => Now.Files.ContainsKey(f) || Of(f).Count > 0).ToDictionary(f => f, f => (object)Of(f)) } };
        }
    }

    // Ряд тегов: щелчок ставит и снимает, «+ тег» добавляет свой, правая кнопка меняет название и цвет.
    class TagBar : WrapPanel
    {
        readonly HashSet<string> on = new HashSet<string>(); readonly Action<string> say; readonly bool feel; readonly TextBox name = new TextBox { Width = 170, Height = 28, FontSize = 13, MaxLength = TagStore.Long, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(6, 2, 6, 2) }; bool typing;
        public event Action Picked1; // человек поменял набор
        public TagBar(Action<string> say, bool feel = false) { this.say = say; this.feel = feel; AutomationProperties.SetName(name, "Название нового тега"); name.KeyDown += Key1; name.LostKeyboardFocus += delegate { if (typing && name.Text.Trim().Length == 0) { typing = false; Fill(); } }; Loaded += delegate { TagStore.Changed += Later; Fill(); }; Unloaded += delegate { TagStore.Changed -= Later; }; Fill(); }
        void Later() { Dispatcher.BeginInvoke(new Action(Fill)); }
        public List<string> Chosen { get { return on.ToList(); } set { on.Clear(); foreach (string s in value) on.Add(s); Fill(); } }
        void Key1(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { e.Handled = true; typing = false; name.Clear(); Fill(); return; } if (e.Key != Key.Enter) return; e.Handled = true;
            try { string n = TagStore.Add(name.Text, null, feel); on.Add(n); typing = false; name.Clear(); Fill(); Tell(); } catch (Exception ex) { say(ex.Message); }
        }
        void Tell() { var c = Picked1; if (c != null) c(); }
        // Плашка тега: точка его цвета и название. Цвет не единственный признак.
        public static Border Chip(string text, Color c, bool full, bool tick = true)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            row.Children.Add(new TextBlock { Text = (full && tick ? "✓ " : "") + text, FontSize = 12, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            return new Border { CornerRadius = new CornerRadius(13), Height = 26, Padding = new Thickness(10, 0, 11, 0), Margin = new Thickness(0, 0, 6, 6), Background = new SolidColorBrush(Color.FromArgb((byte)(full ? 0x70 : 0x24), c.R, c.G, c.B)), BorderThickness = new Thickness(1.5), BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(full ? 0xFF : 0), c.R, c.G, c.B)), Child = row };
        }
        static readonly ControlTemplate Bare = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Grid Background='Transparent'><ContentPresenter/></Grid></ControlTemplate>");
        public static Button Press(UIElement what, string say) { var b = new Button { Template = Bare, Content = what, Cursor = Cursors.Hand }; AutomationProperties.SetName(b, say); return b; }
        void Fill()
        {
            List<TagStore.Tag> all; try { all = TagStore.List(feel); } catch (Exception ex) { say(ex.Message); return; }
            Children.Clear(); on.RemoveWhere(x => !all.Any(t => t.Name == x));
            foreach (TagStore.Tag x in all)
            {
                string n = x.Name; bool set = on.Contains(n); Button b = Press(Chip(n, TagStore.Parse(x.Color).Value, set), "Тег " + n + (set ? ", выбран" : "")); b.ToolTip = "Щелчок ставит и снимает тег. Правая кнопка: название и цвет";
                b.Click += delegate { if (!on.Remove(n)) on.Add(n); Fill(); Tell(); }; b.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Edit(n); }; Children.Add(b);
            }
            if (typing) { Children.Add(name); name.Focus(); }
            else { var plus = new Button { Content = "+ тег", Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 6, 6), ToolTip = "Добавить свой тег" }; plus.Click += delegate { typing = true; Fill(); say("Напишите название тега и нажмите Enter"); }; Children.Add(plus); }
        }
        void Edit(string n)
        {
            var w = new TagWindow(n, feel) { Owner = Window.GetWindow(this) }; bool had = on.Contains(n); if (w.ShowDialog() != true) return;
            if (had && w.Final != null) { on.Remove(n); on.Add(w.Final); } Fill(); Tell();
        }
    }

    // Поле, где есть все цвета: по ширине оттенок, сверху светлее, снизу темнее.
    class ColorField : FrameworkElement
    {
        public event Action<Color> Chosen; Point? at;
        public static Color Hsl(double h, double s, double l)
        {
            Func<double, byte> f = n => { double k = (n + h / 30) % 12, a = s * Math.Min(l, 1 - l); return (byte)Math.Round(255 * (l - a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)))); }; return Color.FromRgb(f(0), f(8), f(4));
        }
        protected override void OnRender(DrawingContext d)
        {
            var all = new Rect(0, 0, ActualWidth, ActualHeight); d.PushClip(new RectangleGeometry(all, 12, 12)); var hue = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) }; for (int i = 0; i <= 6; i++) hue.GradientStops.Add(new GradientStop(Hsl(i * 60 % 360, 1, .5), i / 6.0)); d.DrawRectangle(hue, null, all);
            var v = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; v.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 255, 255), 0)); v.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), .5)); v.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), .5)); v.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 1)); d.DrawRectangle(v, null, all); d.Pop();
            if (at.HasValue) { d.DrawEllipse(null, new Pen(Brushes.Black, 4), at.Value, 7, 7); d.DrawEllipse(null, new Pen(Brushes.White, 2), at.Value, 7, 7); }
        }
        public void Mark(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), q = mx - mn, h = q == 0 ? 0 : mx == r ? ((g - b) / q + 6) % 6 : mx == g ? (b - r) / q + 2 : (r - g) / q + 4;
            at = new Point(h / 6 * ActualWidth, (1 - (mx + mn) / 2) * ActualHeight); InvalidateVisual();
        }
        public void Pick(Point p) { p = new Point(Math.Max(0, Math.Min(ActualWidth, p.X)), Math.Max(0, Math.Min(ActualHeight, p.Y))); at = p; InvalidateVisual(); var c = Chosen; if (c != null) c(Hsl(p.X / ActualWidth * 360 % 360, 1, 1 - p.Y / ActualHeight)); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Pick(e.GetPosition(this)); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Pick(e.GetPosition(this)); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
    }

    // Название и цвет тега: любой цвет RGB мышью, ползунками или кодом.
    class TagWindow : NeoWindow
    {
        public string Final; // новое название, null: тег убрали
        readonly ColorField field = new ColorField { Height = 150, Cursor = Cursors.Cross }; readonly Slider[] rgb = new Slider[3]; readonly TextBox[] num = new TextBox[3]; readonly TextBox name = new TextBox { Height = 34, MaxLength = TagStore.Long }, hex = new TextBox { Width = 120, Height = 32, MaxLength = 7 };
        readonly ContentControl sample = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) }; readonly TextBlock status = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 10, 0, 0) }; Color now; bool filling;
        public TagWindow(string tag, bool feel) : base("Тег", false)
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; SizeToContent = SizeToContent.WidthAndHeight; AutomationProperties.SetName(name, "Название тега"); AutomationProperties.SetName(hex, "Код цвета"); AutomationProperties.SetName(field, "Палитра");
            var p = new StackPanel { Width = 380 }; name.Text = tag; p.Children.Add(name); field.Margin = new Thickness(0, 12, 0, 8); p.Children.Add(field); string[] names = { "Красный", "Зелёный", "Синий" };
            for (int i = 0; i < 3; i++)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 0) }; var cap = new TextBlock { Text = names[i], Width = 78, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center }; rgb[i] = new Slider { Maximum = 255, SmallChange = 1, LargeChange = 16 }; num[i] = new TextBox { Width = 76, Height = 30, MaxLength = 3, Margin = new Thickness(10, 0, 0, 0) }; AutomationProperties.SetName(rgb[i], names[i]); AutomationProperties.SetName(num[i], names[i] + ", число от 0 до 255");
                DockPanel.SetDock(cap, Dock.Left); DockPanel.SetDock(num[i], Dock.Right); row.Children.Add(cap); row.Children.Add(num[i]); row.Children.Add(rgb[i]); p.Children.Add(row); int k = i;
                rgb[i].ValueChanged += delegate { if (!filling) Show1(Color.FromRgb((byte)rgb[0].Value, (byte)rgb[1].Value, (byte)rgb[2].Value), true, null); };
                num[i].TextChanged += delegate { byte v; if (filling || !byte.TryParse(num[k].Text, out v)) return; var c = new[] { now.R, now.G, now.B }; c[k] = v; Show1(Color.FromRgb(c[0], c[1], c[2]), true, num[k]); };
            }
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) }; line.Children.Add(hex); line.Children.Add(sample); p.Children.Add(line); p.Children.Add(status);
            hex.TextChanged += delegate { if (filling) return; string t = hex.Text.Trim(); Color? c = TagStore.Parse(t.StartsWith("#") ? t : "#" + t); if (c != null) Show1(c.Value, true, hex); }; field.Chosen += c => Show1(c, false, null); name.TextChanged += delegate { Show1(now, false, null); };
            var ok = new Button { Content = "Сохранить", IsDefault = true, Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)) }; var no = new Button { Content = "Отмена", IsCancel = true, Margin = new Thickness(8, 0, 0, 0) }; var del = new Button { Content = "Убрать тег", Margin = new Thickness(8, 0, 0, 0) };
            ok.Click += delegate
            {
                byte v; string h = hex.Text.Trim(); if (num.Any(x => !byte.TryParse(x.Text, out v))) { status.Text = "Числа цвета бывают от 0 до 255"; return; } if (TagStore.Parse(h.StartsWith("#") ? h : "#" + h) == null) { status.Text = "Код цвета пишется так: #22E6FF"; return; }
                try { string to = System.Text.RegularExpressions.Regex.Replace(name.Text, @"\s+", " ").Trim(); if (to != tag) TagStore.Rename(tag, to, feel); tag = to; TagStore.Recolor(tag, TagStore.Hex(now), feel); Final = to; DialogResult = true; } catch (Exception ex) { status.Text = ex.Message; }
            };
            del.Click += delegate { try { int n = TagStore.Used(tag, feel); if (n > 0 && !Confirm(this, "Убрать тег «" + tag + "»? Он стоит у " + Saver.Form(n, "записи", "записей", "записей") + ". Сами записи останутся.", "Убрать")) return; TagStore.Drop(tag, feel); DialogResult = true; } catch (Exception ex) { status.Text = ex.Message; } };
            var bot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) }; bot.Children.Add(ok); bot.Children.Add(no); bot.Children.Add(del); p.Children.Add(bot); Body = p;
            Color was = TagStore.Paint(tag, feel); Show1(was, false, null); Loaded += delegate { field.Mark(now); };
        }
        void Show1(Color c, bool mark, TextBox typed)
        {
            now = c; filling = true; byte[] v = { c.R, c.G, c.B }; for (int i = 0; i < 3; i++) { rgb[i].Value = v[i]; if (num[i] != typed) num[i].Text = v[i].ToString(); } if (hex != typed) hex.Text = TagStore.Hex(c); filling = false;
            string n = name.Text.Trim(); sample.Content = TagBar.Chip(n.Length > 0 ? n : "Тег", c, true); if (mark && IsLoaded) field.Mark(c);
        }
    }
}
