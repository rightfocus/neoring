// Рабочие области вокруг центра экрана. Рабочая область — набор сайтов, программ и папок, открываемых вместе.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace NeoRing
{
    class Space
    {
        public string Glyph = "\uE734", Name = "";
        public bool CanOpen { get { return Links.Count > 0; } } // показывать ли на круге значок «открыть всё»
        // Круги серверов и их сервисов рисуются так же, но живут в Servers.json. Kind: пусто — область, server, service.
        public string Kind { get; set; } public string Fold { get; set; } public bool Off { get; set; } // Fold: значок «скрыть или показать подчинённые»
        public string Parent; public Service Job; public Space() { Kind = Fold = ""; }
        public int X, Y; public bool Placed; // место круга: смещение от центра экрана
        public List<string> Links = new List<string>();
        public string Id = Guid.NewGuid().ToString("N"); // по нему область находит свои чаты, даже если её переименовали

        // Возвращает адрес сайта или null, если строка — программа, папка или файл.
        public static string Url(string s)
        {
            s = s.Trim();
            if (!s.Contains("://"))
            {
                if (!Regex.IsMatch(s, @"^[\w-]+(\.[\w-]+)+([/?#:].*)?$") || Regex.IsMatch(s, @"^[^/?#]+\.(exe|lnk|bat|cmd|msc|url|txt|docx?|xlsx?|pdf)$", RegexOptions.IgnoreCase)) return null;
                s = "https://" + s;
            }
            Uri u;
            return Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") ? u.AbsoluteUri : null;
        }
        // Можно ли строку открыть: сайт, программа, папка, файл. Остальное — обычный текст.
        public static bool Opens(string s)
        {
            s = Environment.ExpandEnvironmentVariables(s.Trim()); if (s.Length == 0) return false;
            if (Url(s) != null || s[0] == '"' || Regex.IsMatch(s, @"^([A-Za-z]:\\|\\\\|[A-Za-z][A-Za-z0-9+.\-]+:\S+$)")) return true;
            if (Regex.IsMatch(s, @"^\S+\.(exe|lnk|bat|cmd|msc|url)(\s|$)", RegexOptions.IgnoreCase)) return true;
            if (s.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || s.Contains(" ") || s.Contains("*") || s.Contains("?")) return false;
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) try { if (File.Exists(Path.Combine(d.Trim().Trim('"'), s + ".exe"))) return true; } catch (ArgumentException) { }
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + s + ".exe")) return k != null;
        }
        public static string Ago(DateTime t) { int d = (DateTime.Now.Date - t.Date).Days; return d <= 0 ? "сегодня в " + t.ToString("HH:mm") : d == 1 ? "вчера в " + t.ToString("HH:mm") : t.ToString("d MMMM", new System.Globalization.CultureInfo("ru-RU")); }
        // Коротко о том, что внутри. Файлы читаются в фоне, чтобы кольцо не замирало.
        static readonly Dictionary<string, KeyValuePair<DateTime, string[]>> facts = new Dictionary<string, KeyValuePair<DateTime, string[]>>();
        public string[] Facts()
        {
            KeyValuePair<DateTime, string[]> had; lock (facts)
            {
                bool any = facts.TryGetValue(Id, out had); if (any && (DateTime.UtcNow - had.Key).TotalSeconds < 5) return new[] { Name, had.Value[0], had.Value[1] };
                if (!any) had = new KeyValuePair<DateTime, string[]>(DateTime.UtcNow, new[] { "Смотрю, что внутри…", "" }); facts[Id] = new KeyValuePair<DateTime, string[]>(DateTime.UtcNow, had.Value);
            }
            System.Threading.Tasks.Task.Run(delegate { string[] f; try { f = Count(); } catch (Exception ex) { f = new[] { "Не прочиталось: " + ex.Message, "" }; } lock (facts) facts[Id] = new KeyValuePair<DateTime, string[]>(DateTime.UtcNow, f); });
            return new[] { Name, had.Value[0], had.Value[1] };
        }
        string[] Count()
        {
            var store = new ChatStore(Id); int bad; var notes = store.Texts().Where(n => n.Text.Trim().Length > 0).ToList(); var chats = store.Load(out bad).Where(c => !c.Empty).ToList(); string dir = Areas.Folder(this);
            var grok = dir == null ? new List<GrokSession>() : Kit.All.SelectMany(q => q.Shown()).Where(g => string.Equals((g.Folder ?? "").TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)).ToList(); var known = Areas.Sees(Id);
            var l = new List<string>(); Action<string, int> add = (s, n) => { if (n > 0) l.Add(s + ": " + n); }; add("Заметки", notes.Count); add("чаты", chats.Count); add("сессии", grok.Count); add("ссылки", Links.Count); add("связи", known.Count);
            string one = l.Count == 0 ? "Здесь пока пусто" : string.Join(", ", l); one = char.ToUpper(one[0]) + one.Substring(1);
            // Что трогали последним.
            string name = null; DateTime at = DateTime.MinValue; if (notes.Count > 0) { name = notes[0].Title; at = File.GetLastWriteTime(notes[0].File); } if (chats.Count > 0) { DateTime t = File.GetLastWriteTime(Path.Combine(chats[0].Dir, "chat.json")); if (t > at) { name = chats[0].Name; at = t; } } GrokSession busy = grok.FirstOrDefault(g => g.State == "busy" || g.State == "ask");
            string two = busy != null ? (busy.State == "ask" ? busy.By + " ждёт ответа: " : busy.By + " работает: ") + busy.Title : name != null ? Ago(at) + ": " + name : Links.Count > 0 ? string.Join(", ", Links) : "Щёлкните, чтобы войти"; return new[] { one, busy == null && name == null ? two : char.ToUpper(two[0]) + two.Substring(1) };
        }
        // Обычный текст среди ссылок переезжает в тексты области. Сначала сохраняем его там, потом убираем здесь.
        public bool MoveText()
        {
            var text = Links.Where(x => !Opens(x)).ToList(); if (text.Count == 0) return false;
            new ChatStore(Id).SaveText(new Note { Text = string.Join("\r\n", text) }); Links = Links.Where(x => Opens(x)).ToList(); return true;
        }
        public void Open()
        {
            if (Links.Count == 0) { App.ShowRoom(this); return; } // открывать нечего: сразу чат
            var urls = Links.Select(Url).Where(u => u != null).ToList();
            if (urls.Count > 0) Actions.OpenBrowser(urls);
            var bad = new List<string>();
            foreach (string l in Links.Where(x => Url(x) == null))
                try { Actions.Open(l); } catch (Exception) { bad.Add(l); }
            if (bad.Count > 0) App.Notify("Не открылось: " + Name, string.Join("\n", bad));
        }
    }

    static class SpaceStore
    {
        public const int Max = 12;
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Workspaces.txt");
        public static DateTime Stamp { get { return File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue; } }
        public static List<Space> Load()
        {
            var l = new List<Space>();
            if (!File.Exists(FilePath)) return l;
            foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                var m = Regex.Match(line, @"^\[([0-9A-F]{4})\|(.*?)(?:\|(-?\d{1,5});(-?\d{1,5}))?(?:\|([0-9a-f]{32}))?\]$");
                if (m.Success) l.Add(new Space { Id = m.Groups[5].Success ? m.Groups[5].Value : null, Glyph = ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber)).ToString(), Name = m.Groups[2].Value, Placed = m.Groups[3].Success, X = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0, Y = m.Groups[3].Success ? int.Parse(m.Groups[4].Value) : 0 });
                else if (l.Count > 0 && line.Trim().Length > 0) l[l.Count - 1].Links.Add(line.Trim());
            }
            return l.Take(Max).ToList();
        }
        public static void Save(List<Space> l)
        {
            var sb = new StringBuilder();
            // Области без имени — черновики, они не сохраняются.
            foreach (Space s in l.Where(x => x.Name.Length > 0)) { sb.AppendFormat("[{0:X4}|{1}{2}|{3}]\r\n", (int)s.Glyph[0], s.Name.Replace('|', '/'), s.Placed ? "|" + s.X + ";" + s.Y : "", s.Id); foreach (string x in s.Links) sb.Append(x).Append("\r\n"); }
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }
    }

    // Рабочие области появляются вместе с кольцом и парят вокруг него. Окно прозрачное: щелчки мимо кругов попадают в программы под ним.
    class Orbit : Window
    {
        const string Look = @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
<Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
<Grid Width='128' Height='128' Background='Transparent'><Grid x:Name='c' Width='92' Height='92' VerticalAlignment='Top' RenderTransformOrigin='.5,.5'>
<Ellipse x:Name='g3' Stroke='#22E6FF' StrokeThickness='12' Opacity='.12' Margin='-4'/><Ellipse x:Name='g2' Stroke='#22E6FF' StrokeThickness='6' Opacity='.25' Margin='-1'/>
<Ellipse x:Name='f' Fill='#DB090D18' Stroke='#22E6FF' StrokeThickness='1.8' Margin='2'/><Ellipse x:Name='d' Stroke='#FF3DA8' StrokeThickness='2' StrokeDashArray='14 9' Margin='10' Opacity='.8'/>
<TextBlock x:Name='i' Text='{TemplateBinding Tag}' FontFamily='Segoe MDL2 Assets' FontSize='30' Foreground='#22E6FF' HorizontalAlignment='Center' VerticalAlignment='Center'/><Path x:Name='r' Visibility='Collapsed' Data='M2,0 H40 A2,2 0 0 1 42,2 V12 A2,2 0 0 1 40,14 H2 A2,2 0 0 1 0,12 V2 A2,2 0 0 1 2,0 Z M2,18 H40 A2,2 0 0 1 42,20 V30 A2,2 0 0 1 40,32 H2 A2,2 0 0 1 0,30 V20 A2,2 0 0 1 2,18 Z M7,7 H10 M14,7 H17 M26,7 H36 M7,25 H10 M14,25 H17 M26,25 H36' Stroke='#3DFFB0' StrokeThickness='2.4' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>
<Grid x:Name='h' Width='36' Height='36' HorizontalAlignment='Left' VerticalAlignment='Top' Margin='10,0,0,0' ToolTip='Скрыть или показать подчинённые'><Ellipse x:Name='hf' Fill='#F00D1626' Stroke='White' StrokeThickness='1.6' Margin='2'/><TextBlock Text='{Binding Fold}' FontSize='15' FontWeight='Bold' Foreground='White' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>
<Grid x:Name='t' Width='36' Height='36' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,0,10,0' ToolTip='Открыть сразу все сайты и программы'><Ellipse x:Name='tf' Fill='#F05C1E46' Stroke='#FF3DA8' StrokeThickness='1.6' Margin='1'/><TextBlock Text='&#xE768;' FontFamily='Segoe MDL2 Assets' FontSize='14' Foreground='White' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>
<Border x:Name='n' VerticalAlignment='Bottom' HorizontalAlignment='Center' Background='#60090D18' CornerRadius='13' Padding='2'><Border Background='#C0090D18' CornerRadius='11' Padding='9,2'><TextBlock Text='{TemplateBinding Content}' Foreground='White' FontSize='14' TextTrimming='CharacterEllipsis'/></Border></Border></Grid>
<ControlTemplate.Triggers><DataTrigger Binding='{Binding Fold}' Value=''><Setter TargetName='h' Property='Visibility' Value='Collapsed'/></DataTrigger><Trigger SourceName='h' Property='IsMouseOver' Value='True'><Setter TargetName='hf' Property='Fill' Value='#FFFF3DA8'/></Trigger>
<DataTrigger Binding='{Binding Kind}' Value='server'><Setter TargetName='i' Property='Visibility' Value='Collapsed'/><Setter TargetName='r' Property='Visibility' Value='Visible'/><Setter TargetName='g3' Property='Stroke' Value='#3DFFB0'/><Setter TargetName='g2' Property='Stroke' Value='#3DFFB0'/><Setter TargetName='f' Property='Stroke' Value='#3DFFB0'/><Setter TargetName='d' Property='Stroke' Value='#3DFFB0'/><Setter TargetName='d' Property='StrokeDashArray' Value='3 5'/></DataTrigger>
<DataTrigger Binding='{Binding Kind}' Value='service'><Setter TargetName='i' Property='Foreground' Value='#3DFFB0'/><Setter TargetName='i' Property='FontSize' Value='36'/><Setter TargetName='g3' Property='Stroke' Value='#3DFFB0'/><Setter TargetName='g2' Property='Stroke' Value='#3DFFB0'/><Setter TargetName='f' Property='Stroke' Value='#3DFFB0'/><Setter TargetName='d' Property='Visibility' Value='Collapsed'/></DataTrigger>
<DataTrigger Binding='{Binding Off}' Value='True'><Setter TargetName='i' Property='Foreground' Value='#FF7A8A'/><Setter TargetName='f' Property='Stroke' Value='#FF7A8A'/><Setter TargetName='g2' Property='Stroke' Value='#FF7A8A'/><Setter TargetName='g3' Property='Stroke' Value='#FF7A8A'/></DataTrigger><DataTrigger Binding='{Binding CanOpen}' Value='False'><Setter TargetName='t' Property='Visibility' Value='Collapsed'/></DataTrigger><Trigger SourceName='t' Property='IsMouseOver' Value='True'><Setter TargetName='tf' Property='Fill' Value='#FFFF3DA8'/></Trigger><MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/></MultiTrigger.Conditions><Setter TargetName='f' Property='Fill' Value='#E65C1E46'/><Setter TargetName='f' Property='Stroke' Value='#FF3DA8'/><Setter TargetName='g2' Property='Stroke' Value='#FF3DA8'/><Setter TargetName='g3' Property='Stroke' Value='#FF3DA8'/><Setter TargetName='i' Property='Foreground' Value='White'/><Setter TargetName='c' Property='RenderTransform'><Setter.Value><ScaleTransform ScaleX='1.08' ScaleY='1.08'/></Setter.Value></Setter></MultiTrigger>
<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='f' Property='Stroke' Value='#FF3DA8'/></Trigger><Trigger Property='Uid' Value='small'><Setter TargetName='n' Property='Visibility' Value='Collapsed'/><Setter TargetName='h' Property='Visibility' Value='Collapsed'/><Setter TargetName='t' Property='Visibility' Value='Collapsed'/><Setter TargetName='d' Property='Visibility' Value='Collapsed'/><Setter TargetName='f' Property='StrokeThickness' Value='6'/><Setter TargetName='i' Property='FontSize' Value='50'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>";
        const double Half = 64, Heart = 46; // половина размера круга с подписью; высота центра круга
        // Во сколько раз круг больше обычного. Все расстояния вокруг него растут вместе с ним.
        static double K(FrameworkElement b) { var t = b.LayoutTransform as ScaleTransform; return t == null ? 1 : t.ScaleX; }
        // На маленьком круге подпись и значки не разглядеть: остаётся один знак, имя видно в табличке, действия — в меню.
        static bool Mini(FrameworkElement b) { return K(b) < .5; }
        static void Grow(Button b, double k) { b.LayoutTransform = new ScaleTransform(k, k); b.Uid = k < .5 ? "small" : ""; }
        static Point Mark(FrameworkElement b) { double k = K(b); return new Point(Canvas.GetLeft(b) + Half * k, Canvas.GetTop(b) + Heart * k); }
        struct Spot { public Point At; public double K; }

        // Линии от кольца к кругам: канатик или пунктирные лучи, выбирается в настройках.
        class Rays : FrameworkElement
        {
            public Canvas Field; public Point Mid;
            static Pen P(byte a, uint rgb, double w) { return new Pen(new SolidColorBrush(Hue.Argb(a, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; }
            void Rope(DrawingContext d, Point a, Point b)
            {
                double sag = 14 + (b - a).Length * .16; // провисает тем сильнее, чем длиннее
                var g = new StreamGeometry();
                using (var c = g.Open()) { c.BeginFigure(a, false, false); c.BezierTo(a + (b - a) * .3 + new Vector(0, sag), a + (b - a) * .7 + new Vector(0, sag), b, true, false); }
                d.DrawGeometry(null, P(0x2A, 0x22E6FF, 13), g); d.DrawGeometry(null, P(0xFF, 0x0B2A3A, 6), g); d.DrawGeometry(null, P(0xFF, 0x22E6FF, 4), g);
                var twist = P(0xFF, 0xFF3DA8, 4); twist.DashCap = PenLineCap.Flat; twist.DashStyle = new DashStyle(new double[] { 1.2, 1.8 }, 0); d.DrawGeometry(null, twist, g);
                foreach (Point e in new[] { a, b }) d.DrawEllipse(P(0xFF, 0x0B1220, 1).Brush, P(0xFF, 0x22E6FF, 2), e, 5, 5);
            }
            // Соединения областей: стрелка показывает, куда идёт информация.
            public Button Over; // круг, на который сейчас бросят другой
            void Ties(DrawingContext d)
            {
                var l = Field.Children.Cast<Button>().Where(b => b.Visibility == Visibility.Visible && b.DataContext is Space).ToList();
                foreach (Button to in l) foreach (string id in Areas.Get(((Space)to.DataContext).Id).From)
                {
                    Button from = l.FirstOrDefault(b => ((Space)b.DataContext).Id == id); if (from == null) continue;
                    Point a = Mark(from), b2 = Mark(to); Vector v = b2 - a; double len = v.Length; if (len < 46 * (K(from) + K(to)) + 12) continue; v.Normalize(); a += v * (46 * K(from) + 2); b2 -= v * (46 * K(to) + 4);
                    d.DrawLine(P(0x38, 0xFF3DA8, 9), a, b2); d.DrawLine(P(0xFF, 0xFF3DA8, 2.5), a, b2); var n = new Vector(-v.Y, v.X); Point m = a + (b2 - a) * .55;
                    var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(m + v * 9, true, true); c.LineTo(m - v * 7 + n * 8, true, false); c.LineTo(m - v * 7 - n * 8, true, false); } d.DrawGeometry(Brushes.White, P(0xFF, 0xFF3DA8, 2), g);
                }
                foreach (Button b in l.Where(x => ((Space)x.DataContext).Kind == "service"))
                {
                    Button top = l.FirstOrDefault(x => ((Space)x.DataContext).Id == ((Space)b.DataContext).Parent); if (top == null) continue;
                    Point a = Mark(top), c = Mark(b); Vector v = c - a; double len = v.Length; if (len < 46 * (K(top) + K(b)) + 2) continue; v.Normalize(); a += v * (46 * K(top) + 1); c -= v * (46 * K(b) + 1); d.DrawLine(P(0x40, 0x3DFFB0, 7), a, c); d.DrawLine(P(0xFF, 0x3DFFB0, 2), a, c);
                }
                if (Over != null) { Point o = Mark(Over); double r = 46 * K(Over) + 9; d.DrawEllipse(null, P(0x50, 0xFF3DA8, 12), o, r, r); d.DrawEllipse(null, P(0xFF, 0xFFFFFF, 3), o, r, r); }
            }
            protected override void OnRender(DrawingContext d)
            {
                Ties(d); if (Config.Lines == "none") return;
                bool rope = Config.Lines == "rope"; var seen = Field.Children.Cast<Button>().Where(b => b.Visibility == Visibility.Visible).Select(b => (Space)b.DataContext).ToList();
                var under = new HashSet<string>(seen.SelectMany(s => Areas.Get(s.Id).From).Concat(seen.Where(s => s.Kind == "service").Select(s => s.Id)));
                var pen = new Pen(new SolidColorBrush(Hue.Argb(0x90, 0x22, 0xE6, 0xFF)), 1.2) { DashStyle = new DashStyle(new double[] { 5, 4 }, 0) };
                foreach (FrameworkElement b in Field.Children)
                {
                    if (b.Visibility != Visibility.Visible || under.Contains(((Space)b.DataContext).Id)) continue; // подчинённые висят на своём круге
                    double k = K(b); Vector v = Mark(b) - Mid; double len = v.Length;
                    if (len < 186 + 46 * k) continue;
                    v.Normalize(); if (rope) Rope(d, Mid + v * 140, Mid + v * (len - 46 * k - 1)); else d.DrawLine(pen, Mid + v * 174, Mid + v * (len - 46 * k - 8));
                }
            }
        }

        readonly Overlay owner;
        readonly Canvas field = new Canvas(), tools = new Canvas(), list = new Canvas(); // list: меню по правому щелчку на области
        const string Plus = @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
<Grid Background='#01000000'><Ellipse x:Name='g' Stroke='#FF3DA8' StrokeThickness='8' Opacity='.25'/><Ellipse x:Name='f' Margin='4' Fill='#F05C1E46' Stroke='#FF3DA8' StrokeThickness='2'/>
<Path x:Name='p' Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='f' Property='Fill' Value='#FFB02A78'/><Setter TargetName='g' Property='Opacity' Value='.55'/></Trigger></ControlTemplate.Triggers></ControlTemplate>";
        const double Big = 68; // большой плюс внизу меню
        readonly Button create = new Button { Template = (ControlTemplate)Hue.Parse(Plus), Width = Big, Height = Big, ToolTip = "Создать рабочую область" };
        static double Edge { get { return 196 + Ring.More; } } // ближе к центру кольца кнопки не подходят
        const double Small = 48; // кнопка настроек рядом с плюсом
        readonly Button gear = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#22E6FF").Replace("#F05C1E46", "#F00D1626").Replace("#FFB02A78", "#FF14506A")
            .Replace("<Path x:Name='p' Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "<TextBlock Text='&#xE713;' FontFamily='Segoe MDL2 Assets' FontSize='20' Foreground='White'")), Width = Small, Height = Small, ToolTip = "Настройки" };
        readonly Button code = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#22E6FF").Replace("#F05C1E46", "#F00D1626").Replace("#FFB02A78", "#FF14506A")
            .Replace("<Path x:Name='p' Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "<TextBlock Text='&#xE943;' FontFamily='Segoe MDL2 Assets' FontSize='20' Foreground='White'")), Width = Small, Height = Small, ToolTip = "Изменить NeoRing" };
        readonly Button plans = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#22E6FF").Replace("#F05C1E46", "#F00D1626").Replace("#FFB02A78", "#FF14506A")
            .Replace("<Path x:Name='p' Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "<TextBlock Text='&#xE81E;' FontFamily='Segoe MDL2 Assets' FontSize='20' Foreground='White'")), Width = Small, Height = Small, ToolTip = "Шаблоны действий: программы, папки и файлы одним нажатием" };
        readonly Button bell = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#22E6FF").Replace("#F05C1E46", "#F00D1626").Replace("#FFB02A78", "#FF14506A")
            .Replace("<Path x:Name='p' Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "<TextBlock Text='&#xEA8F;' FontFamily='Segoe MDL2 Assets' FontSize='20' Foreground='White'")), Width = Small, Height = Small, ToolTip = "Напоминания" };
        readonly Button act = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#FFB03D").Replace("#F05C1E46", "#F0332312").Replace("#FFB02A78", "#FF8A5A14")
            .Replace("<Path x:Name='p' Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "<TextBlock Text='&#xE945;' FontFamily='Segoe MDL2 Assets' FontSize='20' Foreground='White'")), Width = Small, Height = Small, ToolTip = "Выполнить действия" };
        // Сбережения: сумма видна сразу, щелчок открывает доходы и расходы.
        const string Purse = @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Grid Background='Transparent'><Border CornerRadius='27' Background='#40103A30'/><Border Margin='3' CornerRadius='24' Background='#70103A30'/><Border x:Name='f' Margin='6' CornerRadius='21' Background='#E60C2620'/><StackPanel Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Center'><TextBlock Text='&#xE8C7;' FontFamily='Segoe MDL2 Assets' FontSize='18' Foreground='#3DFFB0' VerticalAlignment='Center' Margin='0,0,10,0'/><TextBlock Text='{TemplateBinding Content}' FontSize='20' Foreground='White' VerticalAlignment='Center'/></StackPanel></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='f' Property='Background' Value='#FF14604A'/></Trigger></ControlTemplate.Triggers></ControlTemplate>";
        readonly Button tidy = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#22E6FF").Replace("#F05C1E46", "#F00D1626").Replace("#FFB02A78", "#FF14506A")
            .Replace("Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "Data='M0,0 H8 V12 H0 Z M12,0 H20 V6 H12 Z M12,10 H20 V20 H12 Z M0,16 H8 V20 H0 Z' StrokeLineJoin='Round' Stroke='White' StrokeThickness='2'")), Width = Small, Height = Small, ToolTip = "Оптимизировать окна" };
        readonly Button purse = new Button { Template = (ControlTemplate)Hue.Parse(Purse), Width = 236, Height = 54, ToolTip = "Сбережения, доходы и расходы" };
        // «Информация про вашу жизнь»: карточка в свободном углу экрана, прямо под ней уведомления с телефона. Щелчок открывает подробности, за нижний уголок карточку тянут, чтобы поменять размер.
        readonly Button glance = new Button { Template = (ControlTemplate)Hue.Parse(Saver.Look), Width = 304, Height = 120 }, news = new Button { Template = (ControlTemplate)Hue.Parse(Saver.Look), Width = 304, Height = 190 };
        const double Gap = 2; bool sizing; DateTime drawn; static double Fit(double v, double min, double max) { return double.IsNaN(v) ? min : Math.Max(min, Math.Min(max, v)); }
        // Чего карточки не должны закрывать: круги, кнопки, окна и само кольцо.
        List<Rect> Taken() { return field.Children.Cast<FrameworkElement>().Select(e => new Rect(HomeX(e), HomeY(e), Half * 2 * K(e), Half * 2 * K(e))).Concat(Hard()).ToList(); }
        List<Rect> Hard() { var all = tools.Children.Cast<Button>().Where(b => b != glance && b != news).Select(Place).Concat((RingLock.On ? Rooms() : walls).Select(Bare)).ToList(); all.Add(new Rect(mid.X - 210 - Ring.More, mid.Y - 260 - Ring.More, 420 + Ring.More * 2, 520 + Ring.More * 2)); return all; }
        // Окна рядом с кольцом. С замком круги их не обходят, а карточки всё равно умещаются рядом: спрятаться под окном им нельзя.
        Rect[] Rooms() { return mates.Select(m => new Rect((m.L - area.L) / scale, (m.T - area.T) / scale, (m.R - m.L) / scale, (m.B - m.T) / scale)).ToArray(); }
        // Окно без прозрачных краёв: карточка уступает только тому, что видно.
        Rect Bare(Rect w) { double p = NeoFrame.Pad * VisualTreeHelper.GetDpi(this).DpiScaleX / scale; return w.Width > 2 * p && w.Height > 2 * p ? new Rect(w.X + p, w.Y + p, w.Width - 2 * p, w.Height - 2 * p) : w; }
        static FrameworkElement Card(int size, double w, int extra) { try { return Saver.Card(size, w - 40, extra); } catch (Exception) { return null; } } // карточка не должна мешать кольцу открыться
        static double Tall(FrameworkElement card, double w) { card.Measure(new Size(w - 40, double.PositiveInfinity)); return Math.Ceiling(card.DesiredSize.Height) + 32; }
        // Самая подробная карточка, которая помещается в такую высоту. tall 0: сколько займёт.
        static FrameworkElement Best(double w, double tall, ref int size, out double h)
        {
            for (; ; size++)
            {
                FrameworkElement card = Card(size, w, 0); h = 0; if (card == null) return null; h = Tall(card, w); if (tall <= 0) return card; if (h > tall && size < Saver.Sizes - 1) continue; if (h > tall) return card;
                int extra = size == 0 ? (int)((tall - h) / 30) : 0; if (extra > 0) { FrameworkElement more = Card(0, w, extra); if (more != null && Tall(more, w) <= tall) card = more; } h = tall; return card;
            }
        }
        // Свёрнутая карточка: одна строка с названием.
        const double Strip = 54; static FrameworkElement Bar(string s, double w) { return new Grid { Width = w - 40, Children = { Saver.Head(s) } }; }
        static FrameworkElement Upper(double w, double tall, ref int size, out double h) { if (!Saver.Set.Fold) return Best(w, tall, ref size, out h); h = Strip; return Card(Saver.Sizes - 1, w, 0) == null ? null : Bar(Saver.Title, w); }
        static FrameworkElement Under(double w, double h) { return Saver.Set.FoldLow ? Bar(Alerts.Name + (Alerts.All.Count > 0 ? ": " + Alerts.All.Count : ""), w) : Alerts.Panel(w - 40, h - 32); }
        // Место, которое человек выбрал сам, или ближайшее свободное к нему.
        static bool Moved { get { return Saver.Set.X >= 0 && Saver.Set.Y >= 0; } }
        bool Nearby(List<Rect> all, double x, double y, double w, double h, out Rect at)
        {
            double right = Across - w - 4, low = Depth - h - 4; at = Rect.Empty; if (right < 4 || low < 4) return false; at = new Rect(Fit(x, 4, right), Fit(y, 4, low), w, h); Rect first = at; if (!all.Any(q => q.IntersectsWith(first))) return true;
            double best = double.MaxValue; at = Rect.Empty; for (double b = 4; b <= low; b += 12) for (double a = 4; a <= right; a += 12) { double d = (a - first.X) * (a - first.X) + (b - first.Y) * (b - first.Y); if (d >= best) continue; var r = new Rect(a, b, w, h); if (all.Any(q => q.IntersectsWith(r))) continue; best = d; at = r; } return !at.IsEmpty;
        }
        bool Letters { get { return Saver.Set.Alerts && (PhoneLog.Last != null || Alerts.All.Count > 0); } }
        // Место, которое человек сам отвёл карточкам: круги отходят от него, как от окон. squeeze: во сколько раз пришлось ужать, чтобы всем хватило места.
        Rect room = Rect.Empty; double squeeze = 1; Rect stay = Rect.Empty; // stay: где карточки стоят сейчас. Чужое окно рядом их оттуда не сгоняет
        static bool Mine { get { var s = Saver.Set; return Moved || s.Wide != 304 || s.High != 0 || s.Low != 190; } } // размер или место выбраны человеком
        void Reserve(double part)
        {
            room = Rect.Empty; squeeze = 1; var s = Saver.Set; if (!Mine && !RingLock.On && !stay.IsEmpty && walls.Length > 0 && part >= 1 && !Hard().Any(q => q.IntersectsWith(stay))) { room = stay; room.Inflate(4, 4); } if (!Mine || RingLock.On) return; /* с замком круги стоят на своём, а карточка подстраивается */ var all = Hard(); double w = Fit(s.Wide, 240, 560), far = mid.X > Across / 2 ? 10 : Across - w - 10, near = Across - w - far;
            for (; part > .4; part -= .1)
            {
                int n = 0; double h; FrameworkElement card = Upper(w, s.High > 0 ? Fit(s.High * part, 110, 900) : 0, ref n, out h); if (card == null) h = 0; double low = !Letters ? 0 : s.FoldLow ? Strip : Fit(s.Low * part, 96, 700), sum = h + low + (h > 0 && low > 0 ? Gap : 0); if (sum == 0) return; if (sum > Depth - 16) continue;
                if (Moved) { Rect q; if (!Nearby(all, s.X * (Across - w), s.Y * Depth, w, sum, out q)) continue; q.Inflate(4, 4); room = q; squeeze = part; return; }
                foreach (double x in new[] { far, near }) { var r = new Rect(x, 10, w, sum); if (all.Any(q => q.IntersectsWith(r))) continue; r.Inflate(4, 4); room = r; squeeze = part; return; }
            }
        }
        void Glance()
        {
            if (sizing) return; Tokens.Refresh(); tools.Children.Remove(glance); tools.Children.Remove(news); var s = Saver.Set; double w = Fit(s.Wide, 240, 560), tall = s.High > 0 ? Fit(s.High * squeeze, 110, 900) : 0, low = s.FoldLow ? Strip : Fit(s.Low * squeeze, 96, 700); var all = Taken();
            // Не помещается: понемногу короче становятся обе, а совсем без места остаётся одна карточка.
            var ways = new List<double[]>(); if (Letters) foreach (double[] z in new[] { new[] { low, 2.0 }, new[] { 150.0, 4 }, new[] { 118.0, 6 }, new[] { 96.0, 8 } }) if (z[0] <= low) ways.Add(z); ways.Add(new[] { 0.0, Saver.Sizes - 1 });
            // С замком карточка сначала пробует уместиться на своём месте и только потом отходит.
            foreach (bool own in RingLock.On && Moved ? new[] { true, false } : new[] { false }) foreach (double[] z in ways) for (int n = 0; n <= z[1]; n++)
                {
                    double h; FrameworkElement card = Upper(w, n == 0 ? tall : 0, ref n, out h); if (card == null && z[0] == 0) { if (own) break; return; } if (Stand(all, card, w, h, z[0], own)) return; if (card == null) break;
                }
            // Совсем тесно: хотя бы названия, чтобы карточки не пропадали.
            if (Card(Saver.Sizes - 1, w, 0) == null) return; if (Letters && Stand(all, Bar(Saver.Title, w), w, Strip, Strip, false)) return; Stand(all, Bar(Saver.Title, w), w, Strip, 0, false);
        }
        bool Stand(List<Rect> all, FrameworkElement card, double w, double h, double low, bool own)
        {
            double sum = h + low + (h > 0 && low > 0 ? Gap : 0), far = mid.X > Across / 2 ? 10 : Across - w - 10, near = Across - w - far; if (Moved) { Rect q; if (!Nearby(all, Saver.Set.X * (Across - w), Saver.Set.Y * Depth, w, sum, out q) || own && Math.Abs(q.X - Saver.Set.X * (Across - w)) + Math.Abs(q.Y - Saver.Set.Y * Depth) > 8) return false; Show2(card, q.X, q.Y, w, h, sum, low); return true; }
            if (!Mine && walls.Length > 0 && !stay.IsEmpty) { var r = new Rect(stay.X, stay.Y, w, sum); if (r.Bottom <= Depth - 6 && !all.Any(q => q.IntersectsWith(r))) { Show2(card, r.X, r.Y, w, h, sum, low); return true; } }
            foreach (double x in new[] { far, near }) for (double y = 10; y + sum <= Depth - 6; y += 30)
            {
                var r = new Rect(x, y, w, sum); if (all.Any(q => q.IntersectsWith(r))) continue;
                stay = r; Show2(card, x, y, w, h, sum, low); return true;
            }
            return false;
        }
        void Show2(FrameworkElement card, double x, double y, double w, double h, double sum, double low) { if (card != null) { glance.Content = card; Seat(glance, x, y, w, h); } if (low > 0) { news.Content = Under(w, low); Seat(news, x, y + sum - low, w, low); } }
        void Seat(Button b, double x, double y, double w, double h) { b.Width = w; b.Height = h; Canvas.SetLeft(b, x); Canvas.SetTop(b, y); var g = Grip(b); bool left = g != null && sizing ? g.HorizontalAlignment == HorizontalAlignment.Left : x > Across / 2; if (g != null) { g.HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right; g.Cursor = left ? Cursors.SizeNESW : Cursors.SizeNWSE; g.RenderTransform = new ScaleTransform(left ? -1 : 1, 1); bool shut = b == glance ? Saver.Set.Fold : Saver.Set.FoldLow; g.Visibility = shut ? Visibility.Collapsed : Visibility.Visible; var f = Folder(b); f.Tag = shut ? "1" : null; f.ToolTip = shut ? "Развернуть" : "Свернуть"; System.Windows.Automation.AutomationProperties.SetName(f, (shut ? "Развернуть: " : "Свернуть: ") + (b == glance ? Saver.Title : Alerts.Name)); } if (b.Parent == null) tools.Children.Add(b); }
        static System.Windows.Controls.Primitives.Thumb Grip(Button b) { b.ApplyTemplate(); return b.Template.FindName("grip", b) as System.Windows.Controls.Primitives.Thumb; }
        static Button Folder(Button b) { b.ApplyTemplate(); return (Button)b.Template.FindName("fold", b); }
        // Карточки тянут за любое место, обе сразу. Отпустили на занятом: встанут на ближайшее свободное. Не сдвинули: это щелчок.
        Button hand; Point from; Vector away; bool carried;
        void Carry(Button b)
        {
            b.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { carried = false; hand = null; var g = Grip(b); if (g.IsMouseOver || Folder(b).IsMouseOver) return; hand = b; from = e.GetPosition(tools); };
            b.PreviewMouseMove += delegate(object o, MouseEventArgs e) { if (hand == b && e.LeftButton == MouseButtonState.Pressed) Haul(e.GetPosition(tools)); };
            b.PreviewMouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { bool was = hand == b && carried; hand = null; if (!was) return; e.Handled = true; b.ReleaseMouseCapture(); Land(); };
            b.LostMouseCapture += delegate { if (hand == b && carried) { hand = null; Land(); } };
        }
        void Haul(Point p)
        {
            Button top = glance.Parent != null ? glance : news; if (!carried) { if ((p - from).Length < 6) return; carried = sizing = true; foreach (Button b in new[] { glance, news }) { b.BeginAnimation(Canvas.LeftProperty, null); b.BeginAnimation(Canvas.TopProperty, null); b.Opacity = .85; } away = new Point(Canvas.GetLeft(top), Canvas.GetTop(top)) - from; }
            double tall = glance.Parent != null && news.Parent != null ? glance.Height + Gap + news.Height : top.Height, x = Fit(p.X + away.X, 4, Math.Max(4, Across - top.Width - 4)), y = Fit(p.Y + away.Y, 4, Math.Max(4, Depth - tall - 4));
            Canvas.SetLeft(top, x); Canvas.SetTop(top, y); if (top == glance && news.Parent != null) { Canvas.SetLeft(news, x); Canvas.SetTop(news, y + glance.Height + Gap); } Heat();
        }
        void Land()
        {
            carried = sizing = false; glance.Opacity = news.Opacity = 1; Button top = glance.Parent != null ? glance : news; if (top.Parent == null) return; double tall = glance.Parent != null && news.Parent != null ? glance.Height + Gap + news.Height : top.Height; Rect at; if (Nearby(Hard(), Canvas.GetLeft(top), Canvas.GetTop(top), top.Width, tall, out at)) { var s = Saver.Set; if (s.High == 0 && !s.Fold && glance.Parent != null) s.High = glance.Height; if (!Moved && !s.FoldLow && news.Parent != null) s.Low = news.Height; Pin(at.X, at.Y, top.Width); } Remember(); // размер остаётся таким, каким карточку отпустили
           
        }
        void Pin(double x, double y, double w) { var s = Saver.Set; s.X = Across - w > 1 ? Fit(x / (Across - w), 0, 1) : 0; s.Y = Fit(y / Depth, 0, 1); }
        void Grips()
        {
            // Уголок слева нарисован зеркально, и движение мыши он тоже отдаёт зеркально: наружу всегда плюс.
            foreach (Button b in new[] { glance, news })
            {
                Button me = b; var g = Grip(b); if (g == null) continue; Carry(b);
                Folder(b).Click += delegate(object o, RoutedEventArgs e) { e.Handled = true; var s = Saver.Set; if (me == glance) s.Fold = !s.Fold; else s.FoldLow = !s.FoldLow; Remember(); };
                g.DragStarted += delegate { sizing = true; }; g.DragDelta += delegate(object o, System.Windows.Controls.Primitives.DragDeltaEventArgs e) { Pull(me, e.HorizontalChange, e.VerticalChange, false); };
                g.DragCompleted += delegate { if (sizing) Pulled(me); };
                g.MouseDoubleClick += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; sizing = false; var s = Saver.Set; s.Wide = 304; if (Moved) { s.High = 0; s.Low = 190; } s.X = s.Y = -1; if (me == glance) s.High = 0; else s.Low = 190; Remember(); };
            }
        }
        void Pulled(Button me) { Pull(me, 0, 0, true); sizing = false; var s = Saver.Set; if (glance.Parent != null) { s.Wide = glance.Width; if (me == glance) s.High = glance.Height; } else s.Wide = news.Width; if (me == news) s.Low = news.Height; Button top = glance.Parent != null ? glance : news; if (Moved) Pin(Canvas.GetLeft(top), Canvas.GetTop(top), top.Width); Remember(); }
        // Ctrl и колёсико над карточкой: она становится больше или меньше.
        bool Wider(Point o, int delta)
        {
            Button b = new[] { glance, news }.FirstOrDefault(x => x.Parent != null && new Rect(Canvas.GetLeft(x), Canvas.GetTop(x), x.Width, x.Height).Contains(o)); if (b == null || sizing) return b != null;
            var g = Grip(b); if (g != null && g.Visibility == Visibility.Visible) { double k = Math.Pow(1.1, delta / 120.0) - 1; sizing = true; Pull(b, b.Width * k, b.Height * k, false); Pulled(b); } return true;
        }
        void Remember() { try { Saver.Save(); } catch (Exception ex) { App.Notify("Карточка не сохранилась", ex.Message); } if (open) { stay = Rect.Empty; tools.Children.Remove(glance); tools.Children.Remove(news); Lay(); Fill(false); } }
        // Тянут за уголок: размер меняется, пока карточка не упрётся в кнопку, окно, кольцо или край экрана. Круги потом отойдут сами. end: перерисовать начисто.
        void Pull(Button b, double dx, double dy, bool end)
        {
            var all = Hard(); bool card = glance.Parent != null, low = news.Parent != null; foreach (var d in new[] { new Vector(dx, 0), new Vector(0, dy) })
            {
                if (d.X == 0 && d.Y == 0) continue; double w = Fit(b.Width + d.X, 240, 560), h = Fit(b.Height + d.Y, b == glance ? 110 : 96, b == glance ? 900 : 700), h1 = b == glance ? h : card ? glance.Height : 0, h2 = b == news ? h : low ? news.Height : 0, x = Canvas.GetLeft(b), y = Canvas.GetTop(card ? glance : news); if (Grip(b).HorizontalAlignment == HorizontalAlignment.Left) x += b.Width - w;
                var r = new Rect(x, y, w, h1 + h2 + (card && low ? Gap : 0)); if (r.Left < 4 || r.Right > Across - 4 || r.Bottom > Depth - 4 || all.Any(q => q.IntersectsWith(r))) continue; if (card) Seat(glance, x, y, w, h1); if (low) Seat(news, x, r.Bottom - h2, w, h2);
            }
            if (!end && (DateTime.UtcNow - drawn).TotalMilliseconds < 70) return; drawn = DateTime.UtcNow; if (card) { int n = 0; double h; FrameworkElement c = Upper(glance.Width, glance.Height, ref n, out h); if (c != null) glance.Content = c; } if (low) news.Content = Under(news.Width, news.Height); Heat();
        }
        void Count()
        {
            string s = "Сбережения"; try { if (Config.Money && BankPurse.Shown() != null) s = BankPurse.Shown().Sum(false); else if (Config.Money) { var l = MoneyStore.Load(); if (l.Any(x => x.Live && x.Kind != "cur")) s = MoneyStore.Say(MoneyStore.Total(l), MoneyStore.Sign(l)); } } catch (Exception) { } // причину покажет само окно
            purse.Content = s; purse.Width = Math.Max(150, Math.Min(330, 76 + s.Length * 12.5));
        }
        readonly Button build = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#A97BFF").Replace("#F05C1E46", "#F0241640").Replace("#FFB02A78", "#FF5A34A8")
            .Replace("Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "Data='M0,0 H24 V19 H0 Z M0,5 H24 M5,9 L9,12 L5,15 M12,15 H18' Stroke='White' StrokeThickness='2'")), Width = Small, Height = Small, ToolTip = "Сессии Claude Code, Grok Build и Cursor" };
        readonly Button coins = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#22E6FF").Replace("#F05C1E46", "#F00D1626").Replace("#FFB02A78", "#FF14506A")
            .Replace("Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "Data='M12,1A11,11 0 1 0 12.01,1 M9,7H13.5A2.5,2.5 0 0 1 13.5,12H9Z M9,12H14A2.6,2.6 0 0 1 14,17.2H9Z M10.4,5V7M13,5V7M10.4,17.2V19.2M13,17.2V19.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Stroke='White' StrokeThickness='1.6'")), Width = Small, Height = Small, ToolTip = "Криптовалюты" };
        readonly Button lens = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#22E6FF").Replace("#F05C1E46", "#F00D1626").Replace("#FFB02A78", "#FF14506A")
            .Replace("Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "Data='M9,1 A8,8 0 1 0 9.01,1 M9,6 A3,3 0 1 0 9.01,6 M9,17 V23 M4,23 H14' Stroke='White' StrokeThickness='2'")), Width = Small, Height = Small, ToolTip = "ВебКамера" };
        readonly Button toys = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#A97BFF").Replace("#F05C1E46", "#F0241640").Replace("#FFB02A78", "#FF5A34A8")
            .Replace("Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "Data='M7,6 H17 A6,6 0 0 1 23,12 L22,18 A2.6,2.6 0 0 1 17.6,18.6 L15.5,16 H8.5 L6.4,18.6 A2.6,2.6 0 0 1 2,18 L1,12 A6,6 0 0 1 7,6 Z M7.5,9 V13 M5.5,11 H9.5 M15.5,12.4 H15.6 M18,9.8 H18.1' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Stroke='White' StrokeThickness='1.8'")), Width = Small, Height = Small, ToolTip = "Создание игр" };
        readonly Button tone = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#35E7FF").Replace("#F05C1E46", "#F0123040").Replace("#FFB02A78", "#FF1E7F9C")
            .Replace("Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "Data='M9,2 H15 V13 A3,3 0 0 1 9,13 Z M5,11 V13 A7,7 0 0 0 19,13 V11 M12,20 V25 M8,25 H16 M22,5 V9 M26,3 V11 M2,5 V9' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Stroke='White' StrokeThickness='1.8'")), Width = Small, Height = Small, ToolTip = "Генерация звуков" };
        readonly Rays rays;
        readonly Grid root = new Grid();
        Style look; Scheme lookIn; // вид кругов: после смены гаммы собирается заново
        Style Looks { get { if (lookIn != Hue.Now) { look = (Style)Hue.Parse(Look); lookIn = Hue.Now; } return look; } }
        List<Space> spaces = new List<Space>(); DateTime seen;
        // Всё вокруг кольца меняется вместе с ним: zoom это его размер, а Across и Depth размеры экрана в тех же единицах.
        double zoom = 1; double Across { get { return ActualWidth / zoom; } } double Depth { get { return ActualHeight / zoom; } }
        Point mid; int panel = 1; double scale = 1; Native.RECT area;
        Button drag; Point grab, home; bool moved, open;
        // Места кругов на экране: здесь перехватчик мыши отдаёт щелчки кругам, а не кольцу.
        volatile Native.RECT[] hot = new Native.RECT[0];

        public Orbit(Overlay o)
        {
            owner = o;
            Title = "Рабочие области"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -4000; Width = 1280; Height = 680;
            FontFamily = new FontFamily("Bahnschrift, Segoe UI"); FontSize = 14;
            Resources.MergedDictionaries.Add((ResourceDictionary)Hue.Parse(Settings.Theme));
            rays = new Rays { Field = field, IsHitTestVisible = false };
            Machines.Changed += delegate { if (open && drag == null && !(press != null && turned)) Fill(false); };
            zoomed.Tick += delegate { if (press == null && drag == null) KeepZoom(); }; settle.Tick += delegate { Reflow(); };
            root.Children.Add(rays); root.Children.Add(field); root.Children.Add(cells); root.Children.Add(tools); root.Children.Add(list); Content = root; PreviewMouseDown += delegate { if (!menu.IsMouseOver) Shut(); };
            System.Windows.Automation.AutomationProperties.SetName(create, "Создать рабочую область");
            tools.Children.Add(create); create.Click += delegate { Create(); };
            System.Windows.Automation.AutomationProperties.SetName(gear, "Настройки");
            tools.Children.Add(gear); gear.Click += delegate { if (owner != null) owner.Beside(App.ShowSettings); else App.ShowSettings(); };
            System.Windows.Automation.AutomationProperties.SetName(code, "Изменить NeoRing");
            tools.Children.Add(code); code.Click += delegate { if (owner != null) owner.Beside(App.ShowCode); else App.ShowCode(); };
            System.Windows.Automation.AutomationProperties.SetName(plans, "Шаблоны действий");
            tools.Children.Add(plans); plans.Click += delegate { if (owner != null) owner.Beside(App.ShowTemplates); else App.ShowTemplates(); };
            System.Windows.Automation.AutomationProperties.SetName(bell, "Напоминания");
            tools.Children.Add(bell); bell.Click += delegate { Action show = delegate { App.ShowReminders(null); }; if (owner != null) owner.Beside(show); else show(); };
            System.Windows.Automation.AutomationProperties.SetName(build, "Сессии Claude Code, Grok Build и Cursor");
            tools.Children.Add(build); build.Click += delegate { if (owner != null) owner.Beside(App.ShowSessions); else App.ShowSessions(); };
            System.Windows.Automation.AutomationProperties.SetName(coins, "Криптовалюты");
            tools.Children.Add(coins); coins.Click += delegate { if (owner != null) owner.Beside(App.ShowCrypto); else App.ShowCrypto(); };
            System.Windows.Automation.AutomationProperties.SetName(lens, "ВебКамера");
            tools.Children.Add(lens); lens.Click += delegate { if (owner != null) owner.Beside(App.ShowWebcam); else App.ShowWebcam(); };
            System.Windows.Automation.AutomationProperties.SetName(toys, "Создание игр");
            System.Windows.Automation.AutomationProperties.SetName(tone, "Генерация звуков"); tools.Children.Add(tone); tone.Click += delegate { if (owner != null) owner.Beside(App.ShowSpeech); else App.ShowSpeech(); };
            tools.Children.Add(toys); toys.Click += delegate { if (owner != null) owner.Beside(() => App.ShowEngine()); else App.ShowEngine(); };
            System.Windows.Automation.AutomationProperties.SetName(act, "Выполнить действия");
            tools.Children.Add(act); act.Click += delegate { if (owner != null) owner.Beside(App.ShowAct); else App.ShowAct(); };
            System.Windows.Automation.AutomationProperties.SetName(purse, "Сбережения"); Count();
            System.Windows.Automation.AutomationProperties.SetName(glance, Saver.Title); glance.Click += delegate { if (owner != null) owner.Beside(App.ShowSaver); else App.ShowSaver(); };
            System.Windows.Automation.AutomationProperties.SetName(news, Alerts.Name); news.Click += delegate { if (owner != null) owner.Beside(App.ShowAlerts); else App.ShowAlerts(); }; Grips();
            Action look1 = delegate { Dispatcher.BeginInvoke(new Action(delegate { if (open && drag == null && press == null && !sizing) { Glance(); Veil(); } })); }; PhoneLog.Changed += look1; Alerts.Changed += look1; Tokens.Changed += look1;
            System.Windows.Automation.AutomationProperties.SetName(tidy, "Оптимизировать окна");
            tools.Children.Add(tidy); tidy.Click += delegate { if (owner != null) owner.Beside(App.ShowTidy); else App.ShowTidy(); };
            tools.Children.Add(purse); purse.Click += delegate { if (owner != null) owner.Beside(App.ShowMoney); else App.ShowMoney(); };
            foreach (var b in Own) Ferry(b.Key, b.Value); Muster(); Dock1.Changed += delegate { Muster(); Reflow(); };
            try { Read(); } catch (Exception ex) { App.Notify("Рабочие области не прочитались", ex.Message); }
            new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle(); // подготовить заранее, чтобы кольцо открывалось без задержки
        }

        void Read()
        {
            DateTime at = SpaceStore.Stamp; var l = SpaceStore.Load(); var old = l.Where(s => s.Id == null).ToList(); // области из прежних версий
            foreach (Space s in old) s.Id = Guid.NewGuid().ToString("N"); bool moved = false; foreach (Space s in l) moved |= s.MoveText();
            spaces = l; seen = at; if (old.Count > 0 || moved) Write(l);
        }
        void Write(List<Space> l) { SpaceStore.Save(l); seen = SpaceStore.Stamp; }
        // Список мог поменять телефон. Берём его свежим, а места кругов оставляем как на экране.
        void Fresh()
        {
            DateTime now = SpaceStore.Stamp; if (now == seen || now == DateTime.MinValue) return;
            var mine = spaces; Read();
            foreach (Space s in spaces) { Space m = mine.FirstOrDefault(x => x.Id == s.Id); if (m != null && m.Placed) { s.X = m.X; s.Y = m.Y; s.Placed = true; } App.RoomChanged(s.Id, s); }
        }
        // center и work заданы в пикселях экрана; below: подсказка под кольцом или над ним.
        public void ShowAround(Native.POINT center, double k, Native.RECT work, int below)
        {
            try { Fresh(); } catch (Exception ex) { App.Notify("Рабочие области не прочитались", ex.Message); }
            bool was = open; Shut(); open = true; aloft = false; stay = Rect.Empty; scale = k; area = work; panel = below; mates = new Native.RECT[0];
            mid = new Point((center.X - work.L) / k, (center.Y - work.T) / k); if (zoom != Config.Size) { zoom = Config.Size; root.LayoutTransform = new ScaleTransform(zoom, zoom); }
            root.BeginAnimation(OpacityProperty, null);
            Cover(); Show(); Cover(); UpdateLayout();
            settle.Stop(); Held(); Lay(); Fill(!(RingLock.On && was));
        }
        // ---- замок: иконки остаются на своих местах ----
        IEnumerable<Button> Keys1() { return Docked().Values.Concat(new[] { purse }); } // кнопки возле кольца: замок их не держит, они всегда стоят под ним
        bool aloft; public void Lift() { aloft = true; foreach (Button b in Keys1()) b.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(150))); } // кольцо тянут: кнопки прячутся и встанут под ним на новом месте
        static Point Core(Button b) { return new Point(HomeX(b) + Half * K(b), HomeY(b) + Heart * K(b)); } // где круг будет стоять, даже если ещё летит
        LockSpot At1(Point c) { return new LockSpot { X = Math.Round(c.X / Across, 5), Y = Math.Round(c.Y / Depth, 5) }; }
        // Кольцо открыли в другом месте: круги отсчитываем от него так, чтобы на экране они остались там же.
        void Held()
        {
            if (!RingLock.On) return; var at = RingLock.Now.At; LockSpot q; foreach (Space s in spaces) if (at.TryGetValue(s.Id, out q)) { s.X = (int)Math.Round(q.X * Across - mid.X); s.Y = (int)Math.Round(q.Y * Depth - mid.Y); s.Placed = true; }
            foreach (Machine m in Machines.All) if (at.TryGetValue(m.Id, out q)) { m.X = (int)Math.Round(q.X * Across - mid.X); m.Y = (int)Math.Round(q.Y * Depth - mid.Y); m.Placed = true; }
        }
        // Круг перенесли, пока замок закрыт: запоминаем новое место.
        void Stick(string id, int x, int y) { if (!RingLock.On) return; RingLock.Now.At[id] = At1(new Point(mid.X + x, mid.Y + y)); try { RingLock.Save(); } catch (Exception ex) { App.Notify("Место не запомнилось", ex.Message); } }
        public void Relock(Before b) { RingLock.Set(b.Lock); foreach (var m in (b.Kin ?? new List<Kin0>()).GroupBy(x => x.Id)) Machines.Arrange(m.Key, m.ToDictionary(x => new Service { Type = x.Type, Name = x.Name }, x => new Vector(x.X, x.Y))); Held(); Reflow(); } // снова те же места, что были под замком
        public void Lock(bool on)
        {
            if (!open) return; var l = RingLock.Now; if (l.On == on) return;
            try
            {
                if (on)
                {
                    l.At.Clear(); l.Was.Clear(); l.Loose = Machines.All.SelectMany(m => m.Services.Where(x => !x.Placed).Select(x => m.Id + "/" + x.Type + "/" + x.Name)).ToList();
                    foreach (Space s in spaces.Concat(Machines.All.Select(m => m.Node()))) { l.Was[s.Id] = new LockWas { X = s.X, Y = s.Y, Placed = s.Placed }; Button b = field.Children.Cast<Button>().FirstOrDefault(x => ((Space)x.DataContext).Id == s.Id); if (b != null) l.At[s.Id] = At1(Core(b)); else if (s.Placed) l.At[s.Id] = At1(new Point(mid.X + s.X, mid.Y + s.Y)); }
                    foreach (Button b in field.Children.Cast<Button>().Where(x => ((Space)x.DataContext).Kind == "server").ToList()) Machines.Arrange(((Space)b.DataContext).Id, Kin(b).ToDictionary(x => ((Space)x.DataContext).Job, x => Core(x) - Core(b)));
                    Button top = glance.Parent != null ? glance : news; l.Card = !Moved && top.Parent != null; if (l.Card) { Pin(HomeX(top), HomeY(top), top.Width); Saver.Save(); } l.On = true; RingLock.Save();
                }
                else
                {
                    l.On = false; RingLock.Save(); if (l.Card) { Saver.Set.X = Saver.Set.Y = -1; Saver.Save(); }
                    foreach (Machine m in Machines.All) foreach (Service x in m.Services) if (l.Loose.Contains(m.Id + "/" + x.Type + "/" + x.Name)) x.Placed = false;
                    foreach (var w in l.Was) { Space s = spaces.FirstOrDefault(x => x.Id == w.Key); if (s != null) { s.X = w.Value.X; s.Y = w.Value.Y; s.Placed = w.Value.Placed; } else if (Machines.Get(w.Key) != null) { if (w.Value.Placed) Machines.Move(w.Key, w.Value.X, w.Value.Y); else Machines.Unplace(w.Key); } } Save();
                }
            }
            catch (Exception ex) { App.Notify("Замок не сработал", ex.Message); }
            Held(); Reflow();
        }
        // ---- окна рядом с кольцом ----
        // Круги и кнопки обходят окна NeoRing: переходят на свободное место, а когда окно закрыли или отодвинули, возвращаются.
        Rect[] walls = new Rect[0]; readonly DispatcherTimer settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        void Reflow()
        {
            settle.Stop(); if (!open) return; if (aloft || ferried || NeoWindow.Afoot != null || drag != null || press != null || zoomId != null || !plate.IsEmpty) { settle.Start(); return; }
            var was = new Dictionary<string, Point>(); foreach (Button b in field.Children) was[((Space)b.DataContext).Id] = Mark(b); var old = tools.Children.Cast<Button>().ToDictionary(b => b, b => new Point(Canvas.GetLeft(b), Canvas.GetTop(b)));
            foreach (Button b in tools.Children) { b.BeginAnimation(Canvas.LeftProperty, null); b.BeginAnimation(Canvas.TopProperty, null); } Lay(); Fill(false); if (!SystemParameters.ClientAreaAnimation) return;
            foreach (Button b in tools.Children) { Point o; if (old.TryGetValue(b, out o)) Slip(b, o); } // карточка «Про телефон» могла появиться только что
            foreach (Button b in field.Children) { Point p; double k = K(b); if (was.TryGetValue(((Space)b.DataContext).Id, out p)) Slip(b, new Point(p.X - Half * k, p.Y - Heart * k)); }
        }
        static void Slip(Button b, Point from)
        {
            double x = HomeX(b), y = HomeY(b); if (double.IsNaN(from.X) || double.IsNaN(from.Y)) return; if (Math.Abs(from.X - x) + Math.Abs(from.Y - y) < 2) return; var time = TimeSpan.FromMilliseconds(260); var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            b.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(from.X, x, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop }); b.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(from.Y, y, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }
        bool Blocked(Rect r) { return walls.Any(w => w.IntersectsWith(r)); }
        static void Put(Button b, double x, double y) { Canvas.SetLeft(b, x - b.Width / 2); Canvas.SetTop(b, y - b.Height / 2); }
        // Весь ряд сдвигается вбок, а если между окнами тесно, половина кнопок встаёт над кольцом. true: ряды стоят как обычно, по ячейкам.
        bool Dodge(double cy, double reach)
        {
            double l = 0, r = Across; foreach (Rect w in walls) if (w.Top < cy + 34 && w.Bottom > cy - 34) { if (w.Left + w.Width / 2 < mid.X) l = Math.Max(l, w.Right); else r = Math.Min(r, w.Left); }
            double x = Math.Max(l + reach, Math.Min(r - reach, mid.X)); Button[] near = { plans, code, gear, bell }, far = { act, build, coins, lens };
            if (r - l >= reach * 2) { Canvas.SetLeft(create, x - Big / 2); return true; } if (r - l < 312) return true;
            x = Math.Max(l + 156, Math.Min(r - 156, mid.X)); double y = Canvas.GetTop(create) + Big / 2; Put(create, x, y); Put(tidy, x - 132, y + 62); Put(toys, x - 72, y + 62); Put(tone, x + 72, y + 62); for (int i = 0; i < 4; i++) { Put(near[i], x + new[] { -132, -72, 72, 132 }[i], y); Put(far[i], x + new[] { -90, -30, 30, 90 }[i], Canvas.GetTop(purse) - 28); } return false;
        }
        // ---- ряды кнопок под кольцом ----
        // Кнопку зажимают и переносят в другую ячейку. Ниже последнего ряда открывается новый, занятая ячейка меняет кнопки местами.
        readonly Canvas cells = new Canvas { IsHitTestVisible = false }; bool rows; Point first; Button ferry; bool ferried; Point ferryAt; Rect ferryFrom; // rows: кнопки стоят по ячейкам; first: середина первого ряда
Dictionary<string, Button> own; // own: обычные кнопки поля
        readonly Dictionary<string, Button> guests = new Dictionary<string, Button>(); // кнопки, перенесённые из кольца
        Dictionary<string, Button> Own { get { return own ?? (own = new Dictionary<string, Button> { { "create", create }, { "gear", gear }, { "code", code }, { "plans", plans }, { "bell", bell }, { "build", build }, { "coins", coins }, { "lens", lens }, { "act", act }, { "tidy", tidy }, { "toys", toys }, { "tone", tone } }); } }
        // Все кнопки, которые сейчас стоят под кольцом.
        Dictionary<string, Button> Docked() { return Dock1.Now.Where(x => Own.ContainsKey(x.Key) || guests.ContainsKey(x.Key)).ToDictionary(x => x.Key, x => Own.ContainsKey(x.Key) ? Own[x.Key] : guests[x.Key]); }
        // Кнопки, ушедшие в кольцо, убираются отсюда, а пришедшие из него появляются.
        void Muster()
        {
            var now1 = Dock1.Now; foreach (var x in Own) { bool on = now1.ContainsKey(x.Key), was = tools.Children.Contains(x.Value); if (on && !was) tools.Children.Add(x.Value); else if (!on && was) tools.Children.Remove(x.Value); }
            foreach (string id in guests.Keys.Where(k => !now1.ContainsKey(k)).ToList()) { tools.Children.Remove(guests[id]); guests.Remove(id); }
            foreach (var x in now1) if (x.Value.Type != null && !guests.ContainsKey(x.Key)) { var b = Guest1(x.Value.Item); guests[x.Key] = b; tools.Children.Add(b); Ferry(x.Key, b); }
        }
        static UIElement Face1(string glyph)
        {
            Geometry g = Pics.Get(glyph); if (g == null) return new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 20, Foreground = Brushes.White };
            return new System.Windows.Shapes.Path { Data = g, Width = 21, Height = 21, Stretch = Stretch.Uniform, Stroke = Brushes.White, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        }
        Button Guest1(Item it)
        {
            var b = new Button { Template = (ControlTemplate)Hue.Parse(Plus.Replace("#FF3DA8", "#22E6FF").Replace("#F05C1E46", "#F00D1626").Replace("#FFB02A78", "#FF14506A").Replace("<Path x:Name='p' Data='M0,14 H28 M14,0 V28' Stroke='White' StrokeThickness='4'", "<ContentPresenter")), Width = Small, Height = Small, ToolTip = it.Name, Content = Face1(it.Glyph), Tag = it };
            System.Windows.Automation.AutomationProperties.SetName(b, it.Name); b.Click += delegate { if (owner != null) owner.Do(it); else Actions.Run(it); }; return b;
        }
        // ---- кнопку несут из кольца ----
        Nook spare; public bool Aimed { get { return spare != null; } } // ячейка, над которой её сейчас держат
        public bool Offer(Native.POINT p, Item it)
        {
            if (!open || drag != null) { spare = null; return false; } Point c = new Point((p.X - area.L) / scale, (p.Y - area.T) / scale); Nook to = null; cells.Children.Clear();
            if (rows)
            {
                double low = first.Y - 40; if (c.Y < low) { spare = null; return false; }
                var q = new Nook { Row = (int)Math.Round((c.Y - first.Y) / Dock1.Pitch), Col = Enumerable.Range(-Dock1.Side, Dock1.Side * 2 + 1).OrderBy(k => Math.Abs(first.X + Dock1.X(k) - c.X)).First() };
                if (q.Row >= 0 && q.Row <= Dock1.Rows() && Room1(q) && (Spot1(q) - c).Length <= 46 && !Dock1.Now.Any(x => x.Key == "create" && x.Value.Same(q))) to = q; Grid1(to, null, c.Y);
            }
            else { var near = Docked().Where(x => (Heart1(x.Value) - c).Length < 40).Select(x => x.Key).FirstOrDefault(); if (near != null) { Nook n = Dock1.Now[near]; to = new Nook { Col = n.Col, Row = n.Row }; Ring1(Heart1(Docked()[near]), true, 62); } }
            spare = to; if (to != null) { var face = new Border { Width = Small, Height = Small, CornerRadius = new CornerRadius(Small / 2), Background = new SolidColorBrush(Hue.Argb(0xE0, 0x0D, 0x16, 0x26)), Child = Face1(it.Glyph) }; ((FrameworkElement)face.Child).HorizontalAlignment = HorizontalAlignment.Center; ((FrameworkElement)face.Child).VerticalAlignment = VerticalAlignment.Center; Canvas.SetLeft(face, c.X - Small / 2); Canvas.SetTop(face, c.Y - Small / 2); cells.Children.Add(face); }
            return rows || to != null; // мимо ячейки под кольцом: кнопка просто вернётся в кольцо
        }
        // Отпустили: куда поставить кнопку. null: она остаётся в кольце.
        public Nook Landed() { Nook n = spare; spare = null; cells.Children.Clear(); return n; }
        static Point Heart1(Button b) { return new Point(HomeX(b) + b.Width / 2, HomeY(b) + b.Height / 2); }
        Point Spot1(Nook c) { return new Point(first.X + Dock1.X(c.Col), first.Y + c.Row * Dock1.Pitch); }
        void Seats()
        {
            var all = Docked(); if (rows) { first = Heart1(create); foreach (var b in all) { Point p = Spot1(Dock1.Now[b.Key]); Put(b.Value, p.X, p.Y); } return; } Point mid1 = Heart1(create);
            // Рядам под кольцом не хватило места, кнопки стоят по-другому: порядок тот же, что выбран в рядах.
            var free = Dock1.Usual.ToDictionary(x => x.Key, x => Heart1(Own[x.Key])); var left = new List<string>();
            foreach (var x in Dock1.Now) { string at = Dock1.Usual.Where(u => u.Value.Same(x.Value)).Select(u => u.Key).FirstOrDefault(); if (at == null || !free.ContainsKey(at)) { left.Add(x.Key); continue; } Point p = free[at]; free.Remove(at); Put(all[x.Key], p.X, p.Y); }
            foreach (string id in left) if (free.Count > 0) { var p = free.OrderBy(x => (x.Value - mid1).Length).First(); free.Remove(p.Key); Put(all[id], p.Value.X, p.Value.Y); } else Put(all[id], mid1.X, mid1.Y); // мест больше нет: Apart найдёт ближайшее свободное
        }
        void Ferry(string id, Button b)
        {
            b.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { ferry = b; ferried = false; ferryAt = e.GetPosition(tools); ferryFrom = Place(b); };
            b.PreviewMouseMove += delegate(object o, MouseEventArgs e) { if (ferry == b && e.LeftButton == MouseButtonState.Pressed) Tow(id, b, e.GetPosition(tools)); };
            b.PreviewMouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { bool was = ferry == b && ferried; if (!was) { ferry = null; return; } e.Handled = true; Moor(id, b, true); };
            b.LostMouseCapture += delegate { if (ferry == b && ferried) Moor(id, b, false); };
        }
        void Tow(string id, Button b, Point m)
        {
            if (!ferried) { if ((m - ferryAt).Length < 6) return; ferried = true; b.BeginAnimation(Canvas.LeftProperty, null); b.BeginAnimation(Canvas.TopProperty, null); Panel.SetZIndex(b, 5); }
            Canvas.SetLeft(b, Fit(ferryFrom.X + m.X - ferryAt.X, 0, Across - b.Width)); Canvas.SetTop(b, Fit(ferryFrom.Y + m.Y - ferryAt.Y, 0, Depth - b.Height));
            // Донесли до кольца: там расступаются кнопки, а сама она на это время не видна.
            Item it = Dock1.ForRing(id); aboard = it != null && owner != null && owner.Visit(it, new Native.POINT { X = area.L + (int)(m.X * scale), Y = area.T + (int)(m.Y * scale) }); b.Opacity = aboard ? .01 : 1; if (aboard) cells.Children.Clear(); else Cells(id, b);
        }
        // Куда встанет кнопка, если отпустить её сейчас. null: вернётся на своё место.
        Nook Aim1(string id, Button b)
        {
            Point c = Heart1(b); if (!rows) return Docked().Where(x => x.Value != b && (Heart1(x.Value) - c).Length < 34).Select(x => Dock1.Now[x.Key]).FirstOrDefault();
            var q = new Nook { Row = (int)Math.Round((c.Y - first.Y) / Dock1.Pitch), Col = Enumerable.Range(-Dock1.Side, Dock1.Side * 2 + 1).OrderBy(k => Math.Abs(first.X + Dock1.X(k) - c.X)).First() };
            return q.Row < 0 || q.Row > Dock1.Rows(id) || !Room1(q) || (Spot1(q) - c).Length > 46 ? null : q;
        }
        bool Room1(Nook c) { Point p = Spot1(c); var r = new Rect(p.X - Small / 2, p.Y - Small / 2, Small, Small); return r.Left >= 2 && r.Right <= Across - 2 && r.Bottom <= Depth - 2 && !Rooms().Any(w => w.IntersectsWith(r)); }
        void Cells(string id, Button b)
        {
            cells.Children.Clear(); Nook to = Aim1(id, b);
            if (!rows) { if (to != null) Ring1(Heart1(Docked()[Dock1.Now.First(x => x.Value.Same(to)).Key]), true, 62); return; } Grid1(to, id, Heart1(b).Y);
        }
        void Ring1(Point p, bool on, double d)
        {
            var e = new System.Windows.Shapes.Ellipse { Width = d, Height = d, Stroke = new SolidColorBrush(on ? Hue.Rgb(0xFF, 0x3D, 0xA8) : Hue.Argb(0x90, 0x22, 0xE6, 0xFF)), StrokeThickness = on ? 3 : 1.4, Fill = new SolidColorBrush(Hue.Argb(on ? (byte)0x50 : (byte)0x30, 0x0D, 0x16, 0x26)) }; if (!on) e.StrokeDashArray = new DoubleCollection { 4, 3 }; Canvas.SetLeft(e, p.X - d / 2); Canvas.SetTop(e, p.Y - d / 2); cells.Children.Add(e);
        }
        void Grid1(Nook to, string id, double y0)
        {
            int last = Dock1.Rows(id); if (y0 < first.Y + (last - 1) * Dock1.Pitch + 14) last--; int wide = Math.Max(4, Dock1.Now.Values.Max(c => Math.Abs(c.Col))); // новый ряд появляется, когда кнопку потянули вниз
            for (int y = 0; y <= last; y++) for (int x = -wide; x <= wide; x++) { var c = new Nook { Col = x, Row = y }; bool on = to != null && to.Same(c), busy = Dock1.Now.Any(k => k.Key != id && k.Value.Same(c)); if (Room1(c) && (on || !busy)) Ring1(Spot1(c), on, busy ? 62 : 44); }
            if (to != null && Math.Abs(to.Col) > wide) Ring1(Spot1(to), true, 44);
        }
        bool aboard; // кнопку держат над кольцом
        void Moor(string id, Button b, bool put)
        {
            bool up = aboard && put; aboard = false; b.Opacity = 1; Nook to = put && !up ? Aim1(id, b) : null; ferry = null; ferried = false; cells.Children.Clear(); Panel.SetZIndex(b, 0); if (b.IsMouseCaptured) b.ReleaseMouseCapture();
            if (up) { if (owner.Settle1()) try { Dock1.Take(id); } catch (Exception ex) { App.Notify("Кнопка осталась и под кольцом", ex.Message); } } else if (owner != null) owner.Unvisit();
            if (put && !up && owner != null && owner.Full) App.Notify("В кольце больше нет места", "Сначала перенесите одну кнопку из кольца вниз.");
            if (to != null) try { Dock1.Put(id, to); } catch (Exception ex) { App.Notify("Место кнопки не запомнилось", ex.Message); }
            Reflow();
        }
        // Кому всё равно мешает окно, край экрана или соседняя кнопка, тот уходит на ближайшее свободное место.
        void Apart()
        {
            var set = new List<Rect>(); var tip = new Rect(mid.X - 168, mid.Y + panel * (216 + Ring.More) - 34, 336, 68); var screen = new Rect(0, 0, Across, Depth);
            Func<Rect, bool> ok = q => screen.Contains(q) && !Blocked(q) && !tip.IntersectsWith(q) && !set.Any(z => z.IntersectsWith(q)) && (new Point(Math.Max(q.Left, Math.Min(q.Right, mid.X)), Math.Max(q.Top, Math.Min(q.Bottom, mid.Y))) - mid).Length > 174;
            foreach (Button b in tools.Children.Cast<Button>().OrderBy(z => z == create ? 0 : z == tidy || z == toys || z == tone || guests.ContainsValue(z) ? 4 : z == purse ? (walls.Length > 0 ? 1 : 3) : 2))
            {
                var q = new Rect(Canvas.GetLeft(b), Canvas.GetTop(b), b.Width, b.Height); bool found = ok(q);
                for (double d = 12; !found && d < 1400; d += 12) for (int k = 0; !found && k < 24; k++) { var z = new Rect(q.X + Math.Sin(k * Math.PI / 12) * d, q.Y + Math.Cos(k * Math.PI / 12) * d, q.Width, q.Height); if (ok(z)) { found = true; q = z; } }
                if (!found) continue; set.Add(q); Canvas.SetLeft(b, q.X); Canvas.SetTop(b, q.Y);
            }
        }
        // Чем теснее рядом с окнами, тем меньше круги: лучше маленький круг, чем спрятанный.
        double Cap(List<Space> l)
        {
            if (walls.Length == 0 && room.IsEmpty) return Areas.Max;
            foreach (double cap in new[] { Areas.Max, 1, .8, .66, .5 }) { var taken = new List<Spot>(); bool all = true; foreach (Space s in l) { double k = Math.Min(cap, Areas.Get(s.Id).Size); Point c = s.Placed ? Free(new Point(mid.X + s.X, mid.Y + s.Y), k, taken) : Next(k, taken); if (!Fits(c, k, taken)) { all = false; break; } taken.Add(new Spot { At = c, K = k }); } if (all) return cap; }
            return .4;
        }
        void Lay()
        {
            walls = Rooms(); foreach (Button b in Keys1()) { b.BeginAnimation(OpacityProperty, null); b.Opacity = 1; }
            // Кнопка всегда в самом низу меню. Если под кольцом нет места, она стоит у нижнего края экрана сбоку от него.
            double deep = 290 + Ring.More, wide = 230 + Ring.More; bool under = panel > 0 && mid.Y + deep + Big / 2 + 6 <= Depth; double cx = mid.X + (under ? 0 : mid.X < Across / 2 ? wide : -wide), cy = under ? mid.Y + deep : Depth;
            double reach = 46 + Math.Max(240, Dock1.Now.Values.Max(c => Math.Abs(c.Col)) * 60); if (under) cx = Math.Max(reach - 2, Math.Min(Across - reach + 2, cx)); // весь ряд кнопок остаётся на экране
            Canvas.SetLeft(create, Math.Max(6, Math.Min(Across - Big - 6, cx - Big / 2)));
            Canvas.SetTop(create, Math.Min(Depth - Big - 6, cy - Big / 2));
            Canvas.SetLeft(gear, Canvas.GetLeft(create) + (Big - Small) / 2 + (cx < mid.X ? -72 : 72)); Canvas.SetTop(gear, Canvas.GetTop(create) + (Big - Small) / 2);
            Canvas.SetLeft(code, 2 * Canvas.GetLeft(create) + Big - Small - Canvas.GetLeft(gear)); Canvas.SetTop(code, Canvas.GetTop(gear)); // по другую сторону плюса
            Canvas.SetLeft(plans, Canvas.GetLeft(code) + (cx < mid.X ? 60 : -60)); Canvas.SetTop(plans, Canvas.GetTop(gear));
            Canvas.SetLeft(bell, Canvas.GetLeft(gear) + (cx < mid.X ? -60 : 60)); Canvas.SetTop(bell, Canvas.GetTop(gear));
            // Под кольцом ряд симметричный, а сбоку от кольца новые кнопки уходят от него в сторону.
            double way = cx < mid.X ? -60 : 60; Canvas.SetLeft(build, under ? Canvas.GetLeft(plans) - way : Canvas.GetLeft(bell) + way); Canvas.SetTop(build, Canvas.GetTop(gear));
            Canvas.SetLeft(coins, Canvas.GetLeft(bell) + (under ? way : way * 2)); Canvas.SetTop(coins, Canvas.GetTop(gear));
            Canvas.SetLeft(act, under ? Canvas.GetLeft(plans) - way * 2 : Canvas.GetLeft(bell) + way * 3); Canvas.SetTop(act, Canvas.GetTop(gear));
            Canvas.SetLeft(lens, Canvas.GetLeft(bell) + way * 2); Canvas.SetTop(lens, Canvas.GetTop(gear));
            // Сбоку от кольца кнопки собраны в два ряда и не заходят на него: внизу плюс и три кнопки, остальные над ними.
            if (!under)
            {
                double s = cx < mid.X ? -1 : 1, top = Canvas.GetTop(create) - 62; Func<double, bool> busy = q => { double a = mid.X + q * Edge, b = mid.X + q * (Edge + Big / 2 + 270); var place = new Rect(new Point(a, top), new Point(b, Depth - 4)); return place.Left < 0 || place.Right > Across || Blocked(place); };
                if (busy(s) && !busy(-s)) s = -s; double x = mid.X + s * (Edge + Big / 2), y = Canvas.GetTop(create) + Big / 2; Canvas.SetLeft(create, x - Big / 2); var low = new[] { gear, code, plans }; var high = new[] { bell, build, coins, lens, act };
                for (int i = 0; i < low.Length; i++) { Canvas.SetLeft(low[i], x + s * (66 + 60 * i) - Small / 2); Canvas.SetTop(low[i], y - Small / 2); }
                for (int i = 0; i < high.Length; i++) { Canvas.SetLeft(high[i], x + s * (6 + 60 * i) - Small / 2); Canvas.SetTop(high[i], y - 66 - Small / 2); }
            }
            // Сумма стоит напротив подсказки с часами, а если там край экрана, то сбоку от кольца.
            Count(); double py = mid.Y - panel * (226 + Ring.More), px = mid.X; if (py < purse.Height / 2 + 6 || py > Depth - purse.Height / 2 - 6) { py = mid.Y; px += (mid.X < Across / 2 ? 1 : -1) * (200 + Ring.More + purse.Width / 2); }
            Canvas.SetLeft(purse, Math.Max(6, Math.Min(Across - purse.Width - 6, px - purse.Width / 2))); Canvas.SetTop(purse, py - purse.Height / 2);
            // «Оптимизировать окна» начинает второй ряд: прямо под «Выполнить действия».
            Canvas.SetLeft(tidy, Canvas.GetLeft(act)); Canvas.SetTop(tidy, Canvas.GetTop(act) + (under ? 62 : 66)); Canvas.SetLeft(toys, Canvas.GetLeft(tidy) + 60); Canvas.SetTop(toys, Canvas.GetTop(tidy)); Canvas.SetLeft(tone, Canvas.GetLeft(tidy) + 120); Canvas.SetTop(tone, Canvas.GetTop(tidy));
            rows = under && (walls.Length == 0 || Dodge(Canvas.GetTop(create) + Big / 2, reach)); Seats(); Apart(); if (RingLock.On) walls = new Rect[0]; // замок держит круги: окна их не сдвигают, кто под окном, тот спрятан, пока оно там
        }
        void Cover() { Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, new IntPtr(-1), area.L, area.T, area.R - area.L, area.B - area.T, 0x10); }
        public void Leave()
        {
            if (!open) return;
            Shut(); open = false; NeoWindow.Cards = new Rect[0]; hot = new Native.RECT[0]; drag = null; press = null; if (sizing) { sizing = false; Mouse.Capture(null); } hand = null; carried = false; if (ferry != null) { Button f = ferry; ferry = null; ferried = false; cells.Children.Clear(); Panel.SetZIndex(f, 0); f.ReleaseMouseCapture(); } glance.Opacity = news.Opacity = 1; rays.Over = null; KeepZoom();
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)); fade.Completed += delegate { if (!open) { field.Children.Clear(); Hide(); } };
            root.BeginAnimation(OpacityProperty, fade);
        }

        // Вызывается из потока мыши.
        public bool Covers(Native.POINT p)
        {
            foreach (Native.RECT r in hot) if (p.X >= r.L && p.X < r.R && p.Y >= r.T && p.Y < r.B) return true;
            return false;
        }
        // Место, где круг будет стоять. Пока он летит из центра, Canvas.GetLeft показывает середину пути, и по ней нельзя решать, что под курсором и что закрыто окном.
        static double HomeX(FrameworkElement e) { return (double)e.GetAnimationBaseValue(Canvas.LeftProperty); }
        static double HomeY(FrameworkElement e) { return (double)e.GetAnimationBaseValue(Canvas.TopProperty); }
        static Rect Place(Button b) { return new Rect(HomeX(b), HomeY(b), b.Width, b.Height); }
        Button Tool(Native.POINT p)
        {
            var at = new Point((p.X - area.L) / scale, (p.Y - area.T) / scale);
            return open && !plate.Contains(at) ? tools.Children.Cast<Button>().FirstOrDefault(b => b.Visibility == Visibility.Visible && Place(b).Contains(at)) : null;
        }
        // Сведения о круге под курсором: область, сервер или сервис.
        string hover; DateTime since;
        string[] About(Native.POINT p)
        {
            Button b = drag != null ? null : Under(new Point((p.X - area.L) / scale, (p.Y - area.T) / scale)); if (!open || b == null) { hover = null; return null; }
            var s = (Space)b.DataContext; if (hover != s.Id) { hover = s.Id; since = DateTime.UtcNow; }
            if (s.Kind == "service") { Machine o = Machines.Get(s.Parent); return new[] { s.Name, Machines.Say(s.Job) + (s.Job.On ? ", работает" : ", не работает"), o == null ? "" : "Сервер «" + o.Name + "» · " + Machines.When(o) }; }
            if (s.Kind == "server") { Machine m = Machines.Get(s.Id); if (m == null) return null; return Machines.Info(m, (DateTime.UtcNow - since).TotalMilliseconds > 400); } // мимолётное наведение сервер не беспокоит
            return s.Facts();
        }
        // Что написать в табличке кольца, когда курсор на нижней кнопке.
        public string[] Label(Native.POINT p)
        {
            if (ferried) return new[] { "Перенесите кнопку в ячейку", rows && !Room1(new Nook { Row = Dock1.Rows() }) ? "Для нового ряда поднимите кольцо выше" : rows ? "Или поднимите в кольцо. Ниже: новый ряд" : "Отпустите на другой: поменяются местами" }; Button b = Tool(p);
            Item own1 = b == null ? null : b.Tag as Item; if (own1 != null) return new[] { own1.Name, Config.Hint(own1) }; return b == null ? About(p) : b == create ? new[] { "Создать рабочую область", "Заметки, чаты, сессии, сайты" } : b == toys ? new[] { "Создание игр", "Игры на LibGDX: просьба словами и запуск" } : b == tone ? new[] { "Генерация звуков", "Голоса персонажей и эффекты" } : b == tidy ? new[] { "Оптимизировать окна", "ИИ предложит места и размеры" } : b == act ? new[] { "Выполнить действия", "Просьба словами в открытых программах" } : b == glance ? new[] { Saver.Title, "Щёлкните: подробнее. Тяните: место, за уголок: размер" } : b == news ? new[] { Alerts.Name, "Щёлкните: все. Тяните: место, за уголок: размер" } : b == purse ? new[] { "Сбережения", "Доходы и расходы" } : b == build ? new[] { "Сессии", "Claude Code, Grok Build и Cursor" } : b == lens ? new[] { "ВебКамера", "Камера телефона на этом экране" } : b == coins ? new[] { "Криптовалюты", "Курсы монет, только посмотреть" } : b == bell ? new[] { "Напоминания", "О чём и когда напомнить" }: b == plans ? new[] { "Шаблоны действий", "Программы, папки и файлы одним нажатием" } : b == code ? new[] { "Изменить NeoRing", "Попросить Claude поменять программу" } : new[] { "Настройки", "Кнопки кольца, цвета, линии, запуск" };
        }
        // Круги и кнопки, на которые встало окно NeoRing, на это время прячутся.
        Native.RECT[] mates = new Native.RECT[0];
        DateTime lost;
        public void Avoid(Native.RECT[] boxes)
        {
            // Кнопку мыши давно отпустили, а круг всё ещё «несут»: отпускание потерялось, иначе кольцо перестало бы откликаться.
            if (drag == null || Native.GetAsyncKeyState(1) < 0 || Native.GetAsyncKeyState(2) < 0) lost = DateTime.MaxValue; else if (lost == DateTime.MaxValue) lost = DateTime.Now; else if ((DateTime.Now - lost).TotalMilliseconds > 400) { drag.ReleaseMouseCapture(); drag = null; lost = DateTime.MaxValue; Fill(false); }
            if (drag != null || ferried || boxes.SequenceEqual(mates)) return; mates = boxes; Veil(); rays.InvalidateVisual(); settle.Stop(); settle.Start();
        }
        public void Redraw() { Count(); Glance(); Veil(); rays.InvalidateVisual(); }
        void Veil()
        {
            foreach (FrameworkElement e in field.Children.Cast<FrameworkElement>().Concat(tools.Children.Cast<FrameworkElement>()))
            {
                bool tool = e.Parent == tools; var r = new Rect(HomeX(e), HomeY(e), tool ? e.Width : Half * 2 * K(e), tool ? e.Height : Half * 2 * K(e));
                bool card = e == glance || e == news, under = mates.Any(m => { var q = new Rect((m.L - area.L) / scale, (m.T - area.T) / scale, (m.R - m.L) / scale, (m.B - m.T) / scale); return r.IntersectsWith(card ? Bare(q) : q); });
                if (card && !carried) { bool pass = under && NeoWindow.Afoot != null; e.Opacity = pass ? .35 : 1; if (pass) under = false; } // окно ещё несут: карточка бледнеет, но не пропадает
                e.Visibility = under || e == create && spaces.Count >= SpaceStore.Max ? Visibility.Hidden : Visibility.Visible;
            }
            Heat();
        }
        void Heat()
        {
            if (!open) return;
            var l = new List<Native.RECT>();
            foreach (FrameworkElement e in field.Children)
            {
                if (e.Visibility != Visibility.Visible) continue;
                double x = HomeX(e), y = HomeY(e), w = Half * 2 * K(e), h = w;
                l.Add(new Native.RECT { L = area.L + (int)(x * scale), T = area.T + (int)(y * scale), R = area.L + (int)((x + w) * scale), B = area.T + (int)((y + h) * scale) });
            }
            foreach (Button b in tools.Children) if (b.Visibility == Visibility.Visible) { Rect r = Place(b); l.Add(new Native.RECT { L = area.L + (int)(r.Left * scale), T = area.T + (int)(r.Top * scale), R = area.L + (int)(r.Right * scale), B = area.T + (int)(r.Bottom * scale) }); }
            NeoWindow.Cards = new[] { glance, news }.Where(b => b.Parent != null && b.Visibility == Visibility.Visible).Select(b => { Rect r = Place(b); return new Rect(area.L + r.X * scale, area.T + r.Y * scale, r.Width * scale, r.Height * scale); }).ToArray();
            if (!plate.IsEmpty) l.Add(new Native.RECT { L = area.L + (int)(plate.Left * scale), T = area.T + (int)(plate.Top * scale), R = area.L + (int)(plate.Right * scale), B = area.T + (int)(plate.Bottom * scale) });
            hot = l.ToArray();
        }
        // Розовый значок «открыть всё» в правом верхнем углу круга.
        static bool OnPlay(Point p) { return (p - new Point(100, 18)).Length <= 18; }
        Point? aim; // куда указывает колёсико, пока выполняется выбор
        // Колёсико отпустили над кругом: это тоже выбор.
        public bool Release(Native.POINT p)
        {
            if (zoomId != null) { KeepZoom(); return true; } // крутили размер, а не выбирали
            var at = new Point((p.X - area.L) / scale, (p.Y - area.T) / scale);
            if (!plate.IsEmpty)
            {
                // Нажали мимо меню: закрывается только оно.
                Button i = plate.Contains(at) ? ((StackPanel)menu.Child).Children.Cast<Button>().FirstOrDefault(x => x.IsEnabled && new Rect(x.TranslatePoint(new Point(), list), x.RenderSize).Contains(at)) : null;
                if (i != null) i.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); else if (!plate.Contains(at)) Shut(); return true;
            }
            if (!Covers(p)) return false;
            Button tool = Tool(p); if (tool != null) { tool.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); return true; }
            Button hit = Under(at); if (hit != null) { Button b = hit; aim = new Point((at.X - HomeX(b)) / K(b), (at.Y - HomeY(b)) / K(b)); try { b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); } finally { aim = null; } }
            return true;
        }
        static bool OnFold(Point p) { return (p - new Point(28, 18)).Length <= 18; }
        Button Under(Point at) { return plate.Contains(at) ? null : field.Children.Cast<Button>().FirstOrDefault(b => b.Visibility == Visibility.Visible && new Rect(HomeX(b), HomeY(b), Half * 2 * K(b), Half * 2 * K(b)).Contains(at)); }
        // Колёсико над кругом меняет его размер. Записываем, когда крутить перестали.
        readonly DispatcherTimer zoomed = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; string zoomId; double zoomTo;
        // Правую кнопку держат на круге: колёсико меняет именно его, даже если круг уменьшился и мышь уже не над ним.
        string press; DateTime pressed; bool turned;
        void Press(Button b, Action click)
        {
            b.MouseRightButtonDown += delegate { press = ((Space)b.DataContext).Id; pressed = DateTime.UtcNow; turned = false; b.CaptureMouse(); };
            b.MouseRightButtonUp += delegate
            {
                bool mine = press == ((Space)b.DataContext).Id, tap = mine && !turned && (DateTime.UtcNow - pressed).TotalMilliseconds < 500; press = null; b.ReleaseMouseCapture();
                if (tap) click(); else if (mine && turned) KeepZoom(); // удаляет только короткий щелчок
            };
            b.LostMouseCapture += delegate { press = null; };
        }
        public bool Zoom(Native.POINT p, int delta)
        {
            if (!open) return false; if (drag != null) { Swell(drag, delta); return true; } if (press == null && NeoWindow.Ctrl && Wider(new Point((p.X - area.L) / scale, (p.Y - area.T) / scale), delta)) return true; Button b = press != null ? field.Children.Cast<Button>().FirstOrDefault(x => ((Space)x.DataContext).Id == press) : null; if (b != null) turned = true; else b = Under(new Point((p.X - area.L) / scale, (p.Y - area.T) / scale)); if (b == null || press == null && Tool(p) != null || ((Space)b.DataContext).Kind == "service") return false;
            Swell(b, delta); return true;
        }
        // Круг несут мышью: он растёт вокруг своей середины и дальше едет за рукой. Размер сохранится, когда круг отпустят.
        public bool Dragging { get { return drag != null; } }
        void Swell(Button b, int delta)
        {
            var s = (Space)b.DataContext; if (s.Kind == "service") return; double was = K(b); if (zoomId != s.Id) { KeepZoom(); zoomId = s.Id; zoomTo = Areas.Get(s.Id).Size; }
            zoomTo = Math.Max(s.Kind == "server" ? Areas.Usual : Areas.Min, Math.Min(Areas.Max, zoomTo + delta / 120.0 * (zoomTo < .55 ? .05 : .1))); Point c = Mark(b); Grow(b, zoomTo);
            b.BeginAnimation(Canvas.LeftProperty, null); b.BeginAnimation(Canvas.TopProperty, null); Canvas.SetLeft(b, c.X - Half * zoomTo); Canvas.SetTop(b, c.Y - Heart * zoomTo); Panel.SetZIndex(b, 1);
            if (drag == b) { moved = true; home.X += Half * (was - zoomTo); home.Y += Heart * (was - zoomTo); foreach (Button x in Kin(b)) { x.BeginAnimation(Canvas.LeftProperty, null); x.BeginAnimation(Canvas.TopProperty, null); } }
            Heat(); rays.InvalidateVisual(); zoomed.Stop(); zoomed.Start();
        }
        void KeepZoom()
        {
            zoomed.Stop(); if (zoomId == null) return; string id = zoomId; zoomId = null;
            try { Areas.Change(id, a => a.Size = zoomTo); } catch (Exception ex) { App.Notify("Размер круга не сохранился", ex.Message); }
            if (open && drag == null) Fill(false);
        }

        // ---- «Оптимизировать окна» ----
        // Что стоит вокруг кольца, в пикселях экрана. Места берём те, что выбрал человек, а не временные рядом с открытым окном.
        public void Survey(Scene s)
        {
            double w = Across, u = scale; Func<double, double, Point> at = (x, y) => new Point(area.L + x * u, area.T + y * u); var gone = new HashSet<string>(); foreach (Space x in spaces) if (Areas.Get(x.Id).Fold && !gone.Contains(x.Id)) foreach (string id in Areas.Sees(x.Id)) gone.Add(id);
            foreach (Space x in spaces.Where(x => !gone.Contains(x.Id)).Concat(Machines.All.Select(m => m.Node())))
            {
                Point p; if (x.Placed) p = at(mid.X + x.X, mid.Y + x.Y); else { Button b = field.Children.Cast<Button>().FirstOrDefault(q => ((Space)q.DataContext).Id == x.Id); if (b == null) continue; p = at(HomeX(b) + Half * K(b), HomeY(b) + Heart * K(b)); }
                s.Rounds.Add(new Tile { Id = x.Id, Kind = x.Kind == "server" ? "server" : "", Name = x.Name, X = p.X, Y = p.Y, K = Areas.Get(x.Id).Size });
            }
            var c = Saver.Set; bool one = Card(Saver.Sizes - 1, 304, 0) != null; double wide = Fit(c.Wide, 240, 560), h = c.Fold ? Strip : c.High > 0 ? Fit(c.High, 110, 900) : glance.Height, low = c.FoldLow ? Strip : Fit(c.Low, 96, 700), left = Moved ? c.X * (w - wide) : mid.X > w / 2 ? 10 : w - wide - 10, top = Moved ? c.Y * Depth : 10; Point o = at(left, top);
            if (one) s.Card = new Tile { Kind = c.Fold ? "fold" : "", X = o.X, Y = o.Y, W = wide * u, H = h * u }; if (Letters) s.News = new Tile { Kind = c.FoldLow ? "fold" : "", X = o.X, Y = o.Y + (one ? (h + Gap) * u : 0), W = wide * u, H = low * u };
        }
        public Before Laid()
        {
            var c = Saver.Set; var b = new Before { Wide = c.Wide, High = c.High, Low = c.Low, X = c.X, Y = c.Y }; foreach (Space x in spaces.Concat(Machines.All.Select(m => m.Node()))) b.Rounds.Add(new Spot0 { Id = x.Id, X = x.X, Y = x.Y, Placed = x.Placed, K = Areas.Get(x.Id).Size }); return b;
        }
        void Settle1(IEnumerable<Spot0> l)
        {
            Fresh(); foreach (Spot0 q in l)
            {
                Spot0 t = q; Space s = spaces.FirstOrDefault(x => x.Id == t.Id); if (s != null) { s.X = t.X; s.Y = t.Y; s.Placed = t.Placed; } else if (Machines.Get(t.Id) == null) continue; else if (t.Placed) Machines.Move(t.Id, t.X, t.Y); else Machines.Unplace(t.Id);
                if (Math.Abs(Areas.Get(t.Id).Size - t.K) > .001) Areas.Change(t.Id, a => a.Size = t.K);
            }
            Write(spaces);
        }
        public void Put(Scene s)
        {
            double u = s.U, w = (s.Work.R - s.Work.L) / u, h = (s.Work.B - s.Work.T) / u; Settle1(s.Rounds.Select(t => new Spot0 { Id = t.Id, X = (int)Math.Round((t.X - s.Cx) / u), Y = (int)Math.Round((t.Y - s.Cy) / u), Placed = true, K = t.K }));
            Tile top = s.Card ?? s.News; if (top == null) return; var c = Saver.Set; c.Wide = Fit(Math.Round(top.W / u), 240, 560); if (s.Card != null && !c.Fold) c.High = Math.Round(s.Card.H / u); if (s.News != null && !c.FoldLow) c.Low = Math.Round(s.News.H / u);
            c.X = w - c.Wide > 1 ? Fit((top.X - s.Work.L) / u / (w - c.Wide), 0, 1) : 0; c.Y = Fit((top.Y - s.Work.T) / u / h, 0, 1); Saver.Save();
        }
        public void Back(Before b) { Settle1(b.Rounds); var c = Saver.Set; c.Wide = b.Wide; c.High = b.High; c.Low = b.Low; c.X = b.X; c.Y = b.Y; Saver.Save(); }
        // ---- расстановка ----
        bool Fits(Point c, double k, List<Spot> taken)
        {
            if (c.X < Half * k || c.Y < Heart * k + 6 || c.X > Across - Half * k || c.Y > Depth - (Half * 2 - Heart) * k) return false;
            if ((c - mid).Length < 190 + Ring.More + 46 * k || Blocked(new Rect(c.X - Half * k - 2, c.Y - Heart * k - 2, Half * 2 * k + 4, Half * 2 * k + 4)) || !room.IsEmpty && room.IntersectsWith(new Rect(c.X - Half * k, c.Y - Heart * k, Half * 2 * k, Half * 2 * k))) return false;
            // подсказка с часами: её обходят и под замком, а когда кольцо отодвинут, круги возвращаются на своё
            double py = mid.Y + panel * (216 + Ring.More); if (Math.Abs(c.X - mid.X) < 171 + 64 * k && Math.Abs(c.Y + 18 * k - py) < 38 + 64 * k) return false;
            foreach (Button b in tools.Children) { if (Mine && (b == glance || b == news)) continue; Rect r = Place(b); if (Math.Abs(c.X - r.Left - r.Width / 2) < r.Width / 2 + 3 + 64 * k && Math.Abs(c.Y + 18 * k - r.Top - r.Height / 2) < r.Height / 2 + 4 + 64 * k) return false; }
            return !taken.Any(t => Math.Abs(t.At.X - c.X) < 61 * (k + t.K) && c.Y - Heart * k < t.At.Y + (Half * 2 - Heart) * t.K - 6 * t.K && t.At.Y - Heart * t.K < c.Y + (Half * 2 - Heart) * k - 6 * k);
        }
        // Желаемое место или ближайшее к нему свободное: у края экрана круги не должны лечь на кольцо.
        Point Free(Point want, double size, List<Spot> taken)
        {
            if (Fits(want, size, taken)) return want;
            for (double r = 8; r < 260; r += 8) for (int k = 0; k < 24; k++) { var c = new Point(want.X + Math.Sin(k * Math.PI / 12) * r, want.Y - Math.Cos(k * Math.PI / 12) * r); if (Fits(c, size, taken)) return c; }
            Point best = want; double min = double.MaxValue;
            for (double r = 250; r < 1500; r += 50)
                for (int k = 0; k < 24; k++)
                {
                    var c = new Point(mid.X + Math.Sin(k * Math.PI / 12) * r, mid.Y - Math.Cos(k * Math.PI / 12) * r); double len = (c - want).Length;
                    if (len < min && Fits(c, size, taken)) { best = c; min = len; }
                }
            return best;
        }
        // Сервер вместе с сервисами: ближайшее место, где вся группа помещается, не меняя расположения. null: такого рядом нет.
        Point? Group(Point want, double size, List<Vector> kin, List<Spot> taken)
        {
            // Если свободного места рядом нет, пусть сервисы лучше лягут на соседний круг, чем разбегутся.
            foreach (bool strict in new[] { true, false }) for (double r = 0; r < (strict ? 240 : 420); r += 8) for (int k = 0; k < (r == 0 ? 1 : 24); k++)
                {
                    var c = new Point(Math.Round(want.X + Math.Sin(k * Math.PI / 12) * r), Math.Round(want.Y - Math.Cos(k * Math.PI / 12) * r)); if (Fits(c, size, taken) && kin.All(v => Fits(c + v, Tiny, strict ? taken : new List<Spot>()))) return c;
                }
            return null;
        }
        // Место для новой области: по очереди вокруг кольца, всё дальше от центра.
        Point Next(double size, List<Spot> taken)
        {
            for (double r = 280; r < 1500; r += 130)
                foreach (int k in new[] { 9, 3, 10, 2, 8, 4, 0, 11, 1, 7, 5, 6 })
                {
                    var c = new Point(mid.X + Math.Sin(k * Math.PI / 6) * r, mid.Y - Math.Cos(k * Math.PI / 6) * r);
                    if (Fits(c, size, taken)) return c;
                }
            return Free(mid, size, taken);
        }

        void Fill(bool all, double part = 1)
        {
            Reserve(part); bool miss = false; field.Children.Clear();
            var taken = new List<Spot>(); var still = new Dictionary<Service, Point>(); int i = 0;
            // Свёрнутая область прячет всех, чью информацию видит. Соединения по кругу не прячут саму область.
            var gone = new HashSet<string>(); foreach (Space s in spaces) if (Areas.Get(s.Id).Fold && !gone.Contains(s.Id)) foreach (string id in Areas.Sees(s.Id)) gone.Add(id);
            foreach (Space s in spaces) { int n = Areas.Sees(s.Id).Count(id => spaces.Any(x => x.Id == id)); s.Fold = n == 0 ? "" : Areas.Get(s.Id).Fold ? "+" + n : "−"; }
            var boxes = new List<Machine>(); try { boxes = Machines.All; } catch (Exception ex) { App.Notify("Серверы не прочитались", ex.Message); }
            var tops = boxes.Select(m => { Space x = m.Node(); x.Fold = m.Services.Count == 0 ? "" : Areas.Get(m.Id).Fold ? "+" + m.Services.Count : "−"; return x; });
            var show = spaces.Where(x => !gone.Contains(x.Id)).Concat(tops).OrderByDescending(x => x.Placed).ToList(); double cap = Cap(show);
            foreach (Space s in show)
            {
                // Большому кругу не хватило места: показываем его меньше, выбранный размер не забываем.
                double size = Math.Min(cap, Areas.Get(s.Id).Size), least = Math.Min(size, walls.Length > 0 || !room.IsEmpty ? .4 : Areas.Usual); Point c; Machine own = s.Kind == "server" && s.Placed && !Areas.Get(s.Id).Fold ? boxes.First(m => m.Id == s.Id) : null; var held = own == null || RingLock.On ? new List<Service>() : own.Services.Where(x => x.Placed).ToList();
                Point? all4 = held.Count == 0 ? null : Group(new Point(mid.X + s.X, mid.Y + s.Y), size, held.Select(x => new Vector(x.X, x.Y)).ToList(), taken); if (all4 != null) { c = all4.Value; foreach (Service x in held) { still[x] = c + new Vector(x.X, x.Y); } }
                else for (; ; size = Math.Max(least, size - .1)) { c = s.Placed ? Free(new Point(mid.X + s.X, mid.Y + s.Y), size, taken) : Next(size, taken); if (size <= least || Fits(c, size, taken)) break; }
                if (!s.Placed && walls.Length == 0) { s.X = (int)(c.X - mid.X); s.Y = (int)(c.Y - mid.Y); s.Placed = true; }
                if (walls.Length > 0 && !Fits(c, size, taken)) continue; // места нет совсем: лучше не показать круг, чем положить его на кольцо
                miss |= !Fits(c, size, taken); taken.Add(new Spot { At = c, K = size }); foreach (Service x in held) if (still.ContainsKey(x)) taken.Add(new Spot { At = still[x], K = Tiny });
                if (RingLock.On && !RingLock.Now.At.ContainsKey(s.Id)) Stick(s.Id, (int)Math.Round(c.X - mid.X), (int)Math.Round(c.Y - mid.Y)); // новый круг тоже остаётся на месте
                Button b = Circle(s.Glyph, s.Name, c, size); b.DataContext = s;
                if (s.Kind == "server") b.ToolTip = "Сервер " + s.Name + ". Щелчок — открыть, правая кнопка — убрать, удерживать правую и крутить колёсико — размер"; else b.ToolTip = "Щелчок — войти в область. Правая кнопка — подчинённая область или удаление, удерживать правую и крутить колёсико — размер круга.\nБросьте круг на другой, чтобы соединить их." + (s.Links.Count > 0 ? "\nРозовый значок — открыть все сайты и программы (" + s.Links.Count + ")." : "");
                Space it = s;
                b.Click += delegate { if (!Mini(b) && it.Fold.Length > 0 && OnFold(aim ?? Mouse.GetPosition(b))) { Turn(it); return; } if (it.Kind == "server") { Stay(delegate { App.OpenServer(it.Id, null); }); return; } bool play = !Mini(b) && it.CanOpen && OnPlay(aim ?? Mouse.GetPosition(b)); if (play) Go(it.Open); else Stay(delegate { App.ShowRoom(it); }); };
                Press(b, delegate { if (it.Kind == "server") Erase(it); else Offer(b, it); }); // правая кнопка: быстрое удаление, всегда с вопросом
                Movable(b);
                if (all) Fly(b, c, i++);
            }
            if (miss && !room.IsEmpty) { Fill(all, squeeze - .15); return; } // кругу не хватило места: карточкам отводится меньше
            // Сервисы собираются вокруг своего сервера. Кому не хватило места, тот виден в окне сервера.
            foreach (Machine m in boxes.Where(m => !Areas.Get(m.Id).Fold)) { var kin = new List<Point>(); foreach (Service x in m.Services.OrderByDescending(q => q.Placed).ToList())
            {
                Button top = field.Children.Cast<Button>().FirstOrDefault(q => ((Space)q.DataContext).Id == m.Id); if (top == null) break; Point heart = new Point(HomeX(top) + Half * K(top), HomeY(top) + Heart * K(top)), spot = heart + new Vector(x.X, x.Y); bool held = still.ContainsKey(x); Point near = held ? still[x] : x.Placed ? Free(spot, Tiny, taken) : spot; Point? c = held || x.Placed && Fits(near, Tiny, taken) ? near : Around(heart, K(top), taken, kin) ?? Around(heart, K(top), taken, new List<Point>()); if (c == null) break; kin.Add(c.Value);
                Service job = x; string host = m.Id; var s = new Space { Kind = "service", Id = m.Id + "/" + x.Type + "/" + x.Name, Parent = m.Id, Job = x, Off = !x.On, Name = x.Name, Glyph = Machines.Glyph(x) };
                taken.Add(new Spot { At = c.Value, K = Tiny }); Button b = Circle(s.Glyph, x.Name.Length > 18 ? x.Name.Substring(0, 17) + "…" : x.Name, c.Value, Tiny); b.DataContext = s; b.ToolTip = Machines.Say(x) + ": " + x.Name + (x.On ? ", работает" : ", не работает") + (x.Type == "site" ? ". Щелчок откроет сайт" : ". Щелчок покажет состояние и записи");
                b.Click += delegate { if (job.Type == "site") Go(delegate { Actions.OpenBrowser(new List<string> { "https://" + job.Name + "/" }); }); else Stay(delegate { App.OpenServer(host, job); }); };
                Movable(b);
                b.MouseRightButtonUp += delegate { Stay(delegate { App.OpenServer(host, job.Type == "site" ? null : job); }); };
                if (all) Fly(b, c.Value, i++);
            } }
            Glance(); Veil(); rays.Mid = mid; rays.InvalidateVisual();
            if (!SystemParameters.ClientAreaAnimation) return;
            EventHandler draw = delegate { rays.InvalidateVisual(); }; CompositionTarget.Rendering += draw;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += delegate { t.Stop(); CompositionTarget.Rendering -= draw; }; t.Start();
        }
        const double Tiny = .66;
        // Линия от круга a к кружку b проходит сквозь кружок p.
        static bool Cut(Point a, Point b, Point p) { Vector d = b - a; double t = Math.Max(0, Math.Min(1, (p - a) * d / d.LengthSquared)); return (a + d * t - p).Length < 46 * Tiny + 5; }
        // Ближайшее свободное место рядом с кругом, лучше со стороны, противоположной кольцу.
        Point? Around(Point at, double k, List<Spot> taken, List<Point> kin)
        {
            Vector away = at - mid; double from = Math.Atan2(away.Y, away.X);
            for (double r = 46 * k + 64 * Tiny + 22; r < 330; r += 24) for (int n = 0; n < 24; n++) { double a = from + (n % 2 == 0 ? 1 : -1) * ((n + 1) / 2) * Math.PI / 12; var c = new Point(at.X + Math.Cos(a) * r, at.Y + Math.Sin(a) * r); if (Fits(c, Tiny, taken) && !kin.Any(p => Cut(at, c, p) || Cut(at, p, c))) return c; }
            return null;
        }
        void Turn(Space s) { try { Areas.Change(s.Id, a => a.Fold = !a.Fold); } catch (Exception ex) { App.Notify("Не запомнилось", ex.Message); } Fill(false); }
        // Меню стоит прямо у круга, а не отдельным окном: щелчки по нему обрабатываются так же, как по кругам.
        Border menu = new Border(); Rect plate = Rect.Empty;
        public bool Asks { get { return !plate.IsEmpty; } } // меню открыто: щелчок мимо закрывает только его
        void Shut() { if (plate.IsEmpty) return; plate = Rect.Empty; list.Children.Clear(); Heat(); }
        void Offer(Button b, Space s)
        {
            Shut(); var p = new StackPanel { Width = 270 }; bool full = spaces.Count >= SpaceStore.Max;
            Action<string, bool, Action> add = delegate(string text, bool on, Action a) { var i = new Button { Content = text, Height = 42, FontSize = 15, IsEnabled = on, Margin = new Thickness(0, p.Children.Count == 0 ? 0 : 6, 0, 0) }; i.Click += delegate { Shut(); a(); }; p.Children.Add(i); };
            add(full ? "Больше областей не поместится" : "Создать подчинённую область", !full, delegate { Create(s); });
            if (Mini(b) && s.CanOpen) add("Открыть сайты и программы", true, delegate { Go(s.Open); }); if (Mini(b) && s.Fold.Length > 0) add(Areas.Get(s.Id).Fold ? "Показать подчинённые" : "Скрыть подчинённые", true, delegate { Turn(s); });
            add("Удалить «" + (s.Name.Length > 18 ? s.Name.Substring(0, 17) + "…" : s.Name) + "»", true, delegate { Erase(s); });
            Point m = Mark(b); Spread(p, m, m.Y + (Half * 2 - Heart) * K(b) + 4, Heart * K(b) + 4);
        }
        // Меню совёнка: правая кнопка по его значку в середине кольца. at: середина значка на экране.
        public void Nest(Native.POINT at)
        {
            Shut(); var p = new StackPanel { Width = 250 }; bool here = Owl.Here; var from = new Point(at.X, at.Y);
            Action<string, Action> add = delegate(string text, Action a) { var i = new Button { Content = text, Height = 42, FontSize = 15, Margin = new Thickness(0, p.Children.Count == 0 ? 0 : 6, 0, 0) }; i.Click += delegate { Shut(); a(); }; p.Children.Add(i); };
            if (!here) add("Позвать совёнка", delegate { Owl.Toggle(from); }); else add("Поцеловать совёнка", Owl.Smooch);
            foreach (bool x in new[] { false, true }) { bool bed = x, has = Owl.Has(bed); add((has ? "Убрать " : "Добавить ") + (bed ? "кроватку" : "жёрдочку"), delegate { Owl.Give(bed, !has, from); }); }
            Cover(); Point c = new Point((at.X - area.L) / scale, (at.Y - area.T) / scale); Spread(p, c, c.Y + 18, 18); // Cover: меню должно лечь поверх кольца
        }
        // c: у чего открыли меню, low: верх меню под ним, up: отступ, если внизу нет места.
        void Spread(StackPanel p, Point c, double low, double up)
        {
            menu = new Border { Child = p, CornerRadius = new CornerRadius(24), Padding = new Thickness(12), Background = new SolidColorBrush(Hue.Argb(0xF4, 0x0B, 0x14, 0x22)) }; list.Children.Add(menu); menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); Size z = menu.DesiredSize;
            double x = Math.Max(6, Math.Min(Across - z.Width - 6, c.X - z.Width / 2)), y = low + z.Height + 6 <= Depth ? low : Math.Max(6, c.Y - up - z.Height);
            Canvas.SetLeft(menu, x); Canvas.SetTop(menu, y); plate = new Rect(x, y, z.Width, z.Height); Heat();
        }
        void Erase(Space s)
        {
            // Кольцо и открытые окна остаются: пропадает только сам круг.
            Stay(delegate
            {
                if (s.Kind == "server") { if (NeoWindow.Confirm(null, "Убрать сервер «" + s.Name + "» из NeoRing? На самом сервере ничего не изменится.", "Убрать")) Machines.Remove(s.Id); return; }
                if (NeoWindow.Confirm(null, Question(s), "Удалить")) { Discard(s.Id); if (open && drag == null) Fill(false); }
            });
        }
        public static string Question(Space s) { return "Удалить рабочую область «" + s.Name + "»?" + (ChatStore.Any(s.Id) ? " Её " + (Areas.Get(s.Id).Mix.Length > 0 ? "переписка" : "чаты") + " и заметки перенесутся в папку «Удалённые»." : ""); }
        void Discard(string id)
        {
            try { Areas.Free(id); } catch (Exception ex) { App.Notify("Область не удалена", ex.Message); return; }
            Fresh(); var l = spaces.Where(x => x.Id != id).ToList(); Write(l); spaces = l; App.RoomChanged(id, null);
            try { Areas.Retire(id); } catch (Exception ex) { App.Notify("Переписка области осталась в «Сессиях»", ex.Message); }
            try { ChatStore.RemoveArea(id); } catch (Exception ex) { App.Notify("Чаты области остались в папке Chats", ex.Message); }
            try { Areas.Remove(id); } catch (Exception ex) { App.Notify("Соединения области не убрались", ex.Message); }
        }
        Button Circle(string glyph, string name, Point c, double k)
        {
            var b = new Button { Style = Looks, Tag = glyph, Content = name }; Grow(b, k);
            Canvas.SetLeft(b, c.X - Half * k); Canvas.SetTop(b, c.Y - Heart * k); field.Children.Add(b); return b;
        }
        void Fly(Button b, Point to, int i)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            double k = K(b); Fly(b, Canvas.LeftProperty, mid.X - Half * k, to.X - Half * k, i); Fly(b, Canvas.TopProperty, mid.Y - Heart * k, to.Y - Heart * k, i);
            b.BeginAnimation(OpacityProperty, new DoubleAnimation(0, b.Opacity, TimeSpan.FromMilliseconds(300)) { FillBehavior = FillBehavior.Stop });
        }
        static void Fly(Button b, DependencyProperty p, double from, double to, int i)
        {
            b.BeginAnimation(p, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(360 + Math.Min(i, 8) * 30)) { EasingFunction = new BackEase { Amplitude = .35, EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }

        // ---- перетаскивание ----
        void Movable(Button b)
        {
            b.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { drag = b; moved = false; grab = e.GetPosition(field); home = new Point(HomeX(b), HomeY(b)); };
            b.PreviewMouseMove += delegate(object o, MouseEventArgs e) { if (drag == b && e.LeftButton == MouseButtonState.Pressed) Drag(b, e.GetPosition(field)); };
            b.PreviewMouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { if (drag == b && moved) { e.Handled = true; b.ReleaseMouseCapture(); Settle(b); } drag = null; KeepZoom(); };
        }
        // Кружочки сервисов этого сервера; у остальных кругов их нет.
        List<Button> Kin(Button top) { var s = (Space)top.DataContext; return s.Kind != "server" ? new List<Button>() : field.Children.Cast<Button>().Where(x => ((Space)x.DataContext).Kind == "service" && ((Space)x.DataContext).Parent == s.Id).ToList(); }
        void Drag(Button b, Point m)
        {
            if (!moved && (m - grab).Length < 6) return;
            if (!moved) { moved = true; b.BeginAnimation(Canvas.LeftProperty, null); b.BeginAnimation(Canvas.TopProperty, null); Panel.SetZIndex(b, 1); foreach (Button x in Kin(b)) { x.BeginAnimation(Canvas.LeftProperty, null); x.BeginAnimation(Canvas.TopProperty, null); } }
            var p = new Point(Math.Max(0, Math.Min(Across - Half * 2 * K(b), home.X + m.X - grab.X)), Math.Max(6, Math.Min(Depth - Half * 2 * K(b), home.Y + m.Y - grab.Y)));
            // Сервисы едут вместе со своим сервером, не меняя расположения. У края экрана останавливается вся группа.
            var kin = Kin(b); Vector step = p - new Point(Canvas.GetLeft(b), Canvas.GetTop(b));
            foreach (Button x in kin)
            {
                double l = Canvas.GetLeft(x), u = Canvas.GetTop(x), side = Half * 2 * K(x); step.X = Math.Max(Math.Min(0, -l), Math.Min(Math.Max(0, Across - side - l), step.X)); step.Y = Math.Max(Math.Min(0, 6 - u), Math.Min(Math.Max(0, Depth - side - u), step.Y));
            }
            p = new Point(Canvas.GetLeft(b), Canvas.GetTop(b)) + step; foreach (Button x in kin) { Canvas.SetLeft(x, Canvas.GetLeft(x) + step.X); Canvas.SetTop(x, Canvas.GetTop(x) + step.Y); }
            Canvas.SetLeft(b, p.X); Canvas.SetTop(b, p.Y); rays.Over = Onto(b); rays.InvalidateVisual();
        }
        // Круг, почти на середину которого сейчас попадает b.
        Button Onto(Button b) { return ((Space)b.DataContext).Kind.Length > 0 ? null : field.Children.Cast<Button>().FirstOrDefault(x => x != b && x.Visibility == Visibility.Visible && ((Space)x.DataContext).Kind.Length == 0 && (Mark(x) - Mark(b)).Length < Math.Max(14, 42 * K(x))); }
        void Settle(Button b)
        {
            var s = (Space)b.DataContext; Panel.SetZIndex(b, 0); Button onto = Onto(b); rays.Over = null;
            // Бросили на другой круг: соединяем, а сам круг возвращается на место.
            if (onto != null)
            {
                var to = (Space)onto.DataContext; bool had = Areas.Get(to.Id).From.Contains(s.Id);
                try { Areas.Link(s.Id, to.Id); App.Notify(had ? "Эти области уже соединены" : "Соединено: «" + s.Name + "» → «" + to.Name + "»", "Информация из «" + s.Name + "» видна в области «" + to.Name + "». Отсоединить можно там же, в «Обзоре»."); App.RoomChanged(to.Id, to); }
                catch (Exception ex) { App.Notify("Области не соединились", ex.Message); }
                Fill(false); return;
            }
            if (s.Kind == "service")
            {
                Button top = field.Children.Cast<Button>().FirstOrDefault(x => ((Space)x.DataContext).Id == s.Parent); if (top == null) { Fill(false); return; }
                Point put = Free(Mark(b), Tiny, field.Children.Cast<Button>().Where(x => x != b).Select(x => new Spot { At = Mark(x), K = K(x) }).ToList());
                var at = Kin(top).ToDictionary(x => ((Space)x.DataContext).Job, x => (x == b ? put : Mark(x)) - Mark(top));
                try { Machines.Arrange(s.Parent, at); } catch (Exception ex) { App.Notify("Место сервиса не сохранилось", ex.Message); }
                Fill(false); return;
            }
            // Если круг бросили на кольцо или на край другого круга, он встаёт рядом.
            var mine = Kin(b); var others = field.Children.Cast<Button>().Where(x => x != b && !mine.Contains(x)).Select(x => new Spot { At = Mark(x), K = K(x) }).ToList();
            Point c = Group(Mark(b), K(b), mine.Select(x => Mark(x) - Mark(b)).ToList(), others) ?? Free(Mark(b), K(b), others);
            s.X = (int)Math.Round(c.X - mid.X); s.Y = (int)Math.Round(c.Y - mid.Y); Stick(s.Id, s.X, s.Y);
            if (s.Kind == "server") { try { var at = Kin(b).ToDictionary(x => ((Space)x.DataContext).Job, x => Mark(x) - Mark(b)); Machines.Move(s.Id, s.X, s.Y); Machines.Arrange(s.Id, at); } catch (Exception ex) { App.Notify("Место сервера не сохранилось", ex.Message); } } else Save();
            Fill(false);
        }
        bool Save()
        {
            try { Fresh(); Write(spaces); return true; } catch (Exception ex) { App.Notify("Рабочие области не сохранились", ex.Message); return false; }
        }

        // ---- новая область ----
        public void Create() { Create(null); }
        // top: область, которой подчинится новая. Информация подчинённой видна в главной.
        void Create(Space top)
        {
            const string g = "\uE734\uE943\uE7FC\uEC4F\uE714\uE80F\uE719\uE787\uE70F\uE716\uEB51\uE91B";
            var s = new Space { Glyph = g[spaces.Count % g.Length].ToString() };
            Stay(delegate { Edit(s, top); });
        }
        // Сначала убираем кольцо с кругами, затем выполняем действие.
        void Go(Action a)
        {
            Action safe = delegate { try { a(); } catch (Exception ex) { App.Notify("Не получилось открыть", ex.Message); } };
            if (owner != null && owner.IsOpen && !owner.Fixed) owner.Leave(safe); else safe();
        }
        // Окно NeoRing открывается рядом с кольцом и пропадает вместе с ним.
        void Stay(Action a) { if (owner != null) owner.Beside(a); else a(); }
        SpaceEditor editor;
        public void Change(string id) { Fresh(); Space s = spaces.FirstOrDefault(x => x.Id == id); if (s != null) Edit(s); }
        // Ссылки правят прямо в окне области. Обычный текст среди них, как и раньше, уходит в заметку.
        public void Relink(string id, List<string> links)
        {
            Fresh(); var l = spaces.ToList(); int i = l.FindIndex(x => x.Id == id); if (i < 0) return; Space o = l[i];
            var s = new Space { Id = o.Id, Glyph = o.Glyph, Name = o.Name, X = o.X, Y = o.Y, Placed = o.Placed, Links = links }; s.MoveText(); l[i] = s; Write(l); spaces = l; App.RoomChanged(id, s); if (open) Fill(false);
        }
        void Edit(Space s, Space top = null)
        {
            if (editor != null) { editor.Wake(); return; } // сначала закончить с открытым окошком
            editor = Editor(s, top); editor.Closed += delegate { editor = null; };
            editor.Show(); Native.Keys(0xE8); editor.Activate();
        }
        // Подчинённый круг встаёт рядом с главным, со стороны, противоположной кольцу.
        void Beside(Space s, Space top)
        {
            var all = field.Children.Cast<Button>().ToList(); Button b = top == null ? null : all.FirstOrDefault(x => ((Space)x.DataContext).Id == top.Id); if (b == null) return;
            var taken = all.Select(x => new Spot { At = Mark(x), K = K(x) }).ToList(); Vector away = Mark(b) - mid; double from = Math.Atan2(away.Y, away.X); Point at = Mark(b);
            for (double q = 46 * K(b) + 46 + 60; q < 420; q += 20) for (int n = 0; n < 24; n++) { double a = from + (n % 2 == 0 ? 1 : -1) * ((n + 1) / 2) * Math.PI / 12; var c = new Point(at.X + Math.Cos(a) * q, at.Y + Math.Sin(a) * q); if (!Fits(c, 1, taken)) continue; s.X = (int)Math.Round(c.X - mid.X); s.Y = (int)Math.Round(c.Y - mid.Y); s.Placed = true; return; }
        }
        SpaceEditor Editor(Space s, Space top)
        {
            var w = new SpaceEditor(s, top == null ? "" : top.Name);
            w.Apply = delegate(Space result)
            {
                if (result == null) Areas.Free(s.Id); Fresh(); var l = spaces.ToList(); int i = l.FindIndex(x => x.Id == s.Id); string named = i < 0 ? null : l[i].Name; if (result != null) { result.Id = s.Id; result.MoveText(); }
                if (result == null) l.RemoveAll(x => x.Id == s.Id);
                else if (i < 0) { Beside(result, top); l.Add(result); }
                else { result.X = l[i].X; result.Y = l[i].Y; result.Placed = l[i].Placed; l[i] = result; }
                Write(l); spaces = l; if (i < 0 && result != null) Areas.Begin(result); App.RoomChanged(s.Id, result);
                if (result != null && named != null && named != result.Name) try { Areas.Rename(s.Id, result.Name); } catch (Exception ex) { App.Notify("Переписка области не переименовалась", ex.Message); }
                if (result == null) try { Areas.Retire(s.Id); } catch (Exception ex) { App.Notify("Переписка области осталась в «Сессиях»", ex.Message); }
                if (result == null) try { ChatStore.RemoveArea(s.Id); } catch (Exception ex) { App.Notify("Чаты области остались в папке Chats", ex.Message); }
                if (result == null) try { Areas.Remove(s.Id); } catch (Exception ex) { App.Notify("Соединения области не убрались", ex.Message); }
                if (i < 0 && top != null && l.Any(x => x.Id == top.Id)) try { Areas.Link(s.Id, top.Id); Areas.Change(top.Id, a => a.Fold = false); App.RoomChanged(top.Id, l.First(x => x.Id == top.Id)); } catch (Exception ex) { App.Notify("Область создана, но не соединилась", ex.Message); }
                if (open) Fill(false);
                if (i < 0) Dispatcher.BeginInvoke(new Action(delegate { App.ShowRoom(result); })); // новую область сразу открываем: внутри чат и тексты
            };
            return w;
        }
    }
    class SpaceEditor : NeoWindow
    {
        public Action<Space> Apply; // null в аргументе означает «удалить»
        // Новая область: только имя и кнопка. Значок, сайты и программы открываются по желанию.
        public SpaceEditor(Space s, string top = "") : base(top.Length > 0 ? "Подчинённая область" : s.Name.Length == 0 ? "Новая область" : s.Name, false)
        {
            bool fresh = s.Name.Length == 0; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight;
            var glyph = new ComboBox { Width = 58, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (char c in Settings.Glyphs) glyph.Items.Add(c.ToString());
            if (!glyph.Items.Contains(s.Glyph)) glyph.Items.Add(s.Glyph);
            glyph.SelectedItem = s.Glyph;
            var name = new TextBox { MaxLength = 30, Text = s.Name, Height = 56, FontSize = 24, Padding = new Thickness(14, 0, 14, 0), ToolTip = "Имя области" };
            System.Windows.Automation.AutomationProperties.SetName(name, "Имя области");
            var ghost = new TextBlock { Text = "Имя области", FontSize = 24, Opacity = .45 }; Hint.Follow(ghost, name);
            var field = new Grid(); field.Children.Add(name); field.Children.Add(ghost);
            about0 = Areas.Get(s.Id).About; about = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 1000, Height = 74, FontSize = 14, Margin = new Thickness(0, 10, 0, 0), VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(12, 10, 12, 8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Text = about0 };
            System.Windows.Automation.AutomationProperties.SetName(about, "Описание области"); var faint = new TextBlock { Text = "Описание: для чего эта область.\nМожно не заполнять", FontSize = 14, Opacity = .45 }; Hint.Follow(faint, about); var tale = new Grid(); tale.Children.Add(about); tale.Children.Add(faint);
            var links = new TextBox { AcceptsReturn = true, Height = 120, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Text = string.Join("\r\n", s.Links) };
            var err = Plate(new TextBlock { Foreground = new SolidColorBrush(Hue.Rgb(0xFF, 0x7A, 0xC2)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });

            var extra = new StackPanel { Visibility = fresh ? Visibility.Collapsed : Visibility.Visible };
            extra.Children.Add(Label("Сайты и программы, по одному в строке")); extra.Children.Add(links);
            extra.Children.Add(Label("Значок")); extra.Children.Add(glyph);
            size0 = Areas.Get(s.Id).Size; size = new Slider { Minimum = Areas.Min, Maximum = Areas.Max, Value = size0, SmallChange = .05, LargeChange = .1, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) }; System.Windows.Automation.AutomationProperties.SetName(size, "Размер круга");
            var dot = new Grid { Width = 104, Height = 104 }; dot.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Dark, Stroke = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), StrokeThickness = 2 }); var sign = new TextBlock { FontFamily = glyph.FontFamily, FontSize = 32, Foreground = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; dot.Children.Add(sign);
            var spot = new Grid { Width = 104, Height = 104 }; spot.Children.Add(dot); dot.RenderTransformOrigin = new Point(.5, .5); Action draw = delegate { double k = size.Value / Areas.Max; dot.RenderTransform = new ScaleTransform(k, k); sign.Text = glyph.SelectedItem as string ?? ""; }; size.ValueChanged += delegate { draw(); }; glyph.SelectionChanged += delegate { draw(); }; draw();
            every = new CheckBox { Content = "Такой размер у всех областей" }; var big = new DockPanel(); DockPanel.SetDock(spot, Dock.Right); big.Children.Add(spot); big.Children.Add(size); extra.Children.Add(Label("Размер круга на экране")); extra.Children.Add(big); extra.Children.Add(every);
            var save = new Button { Content = fresh ? "Создать" : "Сохранить", Height = 46, FontSize = 17, IsDefault = true, Margin = new Thickness(0, 12, 0, 0), Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)) };
            var more = new Button { Content = "Добавить сайты и программы", Margin = new Thickness(0, 8, 0, 0), BorderThickness = new Thickness(0), Visibility = fresh ? Visibility.Visible : Visibility.Collapsed };
            var del = new Button { Content = "Удалить область", Margin = new Thickness(0, 8, 0, 0), Visibility = fresh ? Visibility.Collapsed : Visibility.Visible };
            more.Click += delegate { extra.Visibility = Visibility.Visible; more.Visibility = Visibility.Collapsed; links.Focus(); UpdateLayout(); Arrange(); };

            var p = new StackPanel { Width = 340 };
            foreach (UIElement e in new UIElement[] { field, tale, extra, err, save, more, del }) p.Children.Add(e);
            if (top.Length > 0) p.Children.Insert(0, Plate(new TextBlock { Text = "Будет соединена с областью «" + top + "»: там станет видна её информация.", FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) }));
            Body = p;
            Loaded += delegate { if (ShowActivated) (fresh ? name : links).Focus(); };
            string was = string.Join("\r\n", s.Links); changed = () => name.Text != s.Name || about.Text != about0 || links.Text != was || (string)glyph.SelectedItem != s.Glyph || size.Value != size0 || every.IsChecked == true; id = s.Id;
            // Новую область закрыли крестиком: с именем она сохраняется, без имени исчезает.
            Closing += delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                if (!fresh || done || name.Text.Trim().Length == 0) return;
                Space r = Read(glyph, name, links, err);
                if (r == null || !Store(r, err)) e.Cancel = true;
            };
            save.Click += delegate { Space r = Read(glyph, name, links, err); if (r != null) Finish(r, err); };
            del.Click += delegate { if (Confirm(this, Orbit.Question(s), "Удалить")) Finish(null, err); };
        }
        bool done; TextBox about; string about0; Func<bool> changed; Slider size; CheckBox every; double size0; string id;
        // Ничего не вписано: окошко закрывается. Иначе сворачивается вместе с написанным.
        protected override void Away() { if (changed()) base.Away(); else { done = true; Close(); } }
        static Space Read(ComboBox glyph, TextBox name, TextBox links, TextBlock err)
        {
            var l = links.Text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            string n = name.Text.Trim();
            if (n.Length == 0) { err.Text = "Напишите название."; name.Focus(); return null; }
            string odd = l.FirstOrDefault(x => Regex.IsMatch(x, "^https?://", RegexOptions.IgnoreCase) && Space.Url(x) == null);
            if (odd != null) { err.Text = "Не похоже на адрес сайта: " + odd; links.Focus(); return null; }
            return new Space { Glyph = (string)glyph.SelectedItem, Name = n, Links = l };
        }
        bool Store(Space s, TextBlock err)
        {
            try
            {
                if (s != null && every.IsChecked == true) Areas.Resize(SpaceStore.Load().Select(x => x.Id).Where(x => x != null).Concat(new[] { id }).Distinct().ToList(), size.Value); else if (s != null && size.Value != size0) Areas.Change(id, a => a.Size = size.Value);
                if (s != null && about.Text != about0) { string say = about.Text.Trim(); Areas.Change(id, a => a.About = say); about0 = about.Text; }
                Apply(s); return done = true;
            } catch (Exception ex) { err.Text = "Не сохранилось: " + ex.Message; return false; }
        }
        void Finish(Space s, TextBlock err) { if (Store(s, err)) Close(); }
        static TextBlock Label(string s) { return Plate(new TextBlock { Text = s, FontSize = 12, Margin = new Thickness(0, 8, 0, 4), HorizontalAlignment = HorizontalAlignment.Left }); }
    }
}
