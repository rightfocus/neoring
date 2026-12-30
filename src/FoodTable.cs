// Таблица товаров в окне «Глово»: что сколько раз куплено, почём и на что ушло больше всего.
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
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    class FoodRow { public string Name, Kind; public bool About; public int Times; public decimal Count; public long Cents; public DateTime Last; public List<DateTime> Days = new List<DateTime>(); public long Unit { get { return Count > 0 ? (long)Math.Round(Cents / Count) : Cents; } } }

    static class FoodKinds
    {
        public const string Other = "Другое", Fees = "Доставка и сборы";
        // Порядок важен: «шоколад молочный» это сладкое, а не молочное. Слова сравниваются с начала слова, по-русски и по-украински.
        static readonly string[][] Words = {
            new[]{Fees,"сервисн|сервісн|сбор|збір|доставк|чаев|чайов|пакет|скидк|знижк|промоакц"},
            new[]{"Для дома","серветк|салфетк|папір|бумаг|рушник|порош|миюч|моющ|мило|мыло|шампун|зубн|губк|засіб|средств|освіжув|батарейк|фольг|корм"},
            new[]{"Алкоголь","пиво|вино(?!град)|віскі|виски|горілк|водк|коньяк|сидр|ігрист|игрист|шампанськ|шампанск|лікер|ликер|джин|ром(?!аш)|вермут"},
            new[]{"Сладкое","шоколад|зеф[иі]р|цукерк|конфет|печив|печень|торт|тістечк|пирожн|морозив|морожен|вафл|мармелад|халв|мед(?!\\w)|мёд|варення|варень|джем|батончик|цукор|сахар|круасан|круассан|пастил|макарун"},
            new[]{"Рыба","риб|рыб|тун[ец]|лосос|сьомг|семг|сёмг|форел|осел|сельд|скумбр|кревет|хек|минта|минтай|ікр|икр|краб|кальмар|мід[іи]|миди|шпрот"},
            new[]{"Мясо и колбаса","ялович|говяд|свинин|курк|куряч|куриц|курин|індич|индей|індик|фарш|шинк|ветчин|бужен|ковбас|колбас|сосиск|сардельк|бекон|балик|балык|сало|печінк|печен[кь]|філе|филе|стегн|крил|гомілк|шашлик|шашлык|хамон|салям|м.яс|мяс|паштет"},
            new[]{"Молочное и яйца","молок|сир(?!оп)|сыр|сметан|кеф[иі]р|йогурт|творо|творіг|вершк|сливк|сливочн|масло верш|ряжанк|ряженк|закваск|яйц|яєц|моцарел|моццарел|бринз|пармезан"},
            new[]{"Хлеб и выпечка","хл[іе]б|лаваш|батон|булк|булоч|багет|піта|пита|тортиль|тост|сухар|сушк|пиріж|пирож|чіабат|чиабат"},
            new[]{"Чай, кофе и напитки","чай|ча[юя]|кав|кофе|какао|вода|сік|сок|кола|coca|pepsi|лимонад|напій|напит|морс|компот|квас|енергет|энергет"},
            new[]{"Овощи и фрукты","банан|лимон|яблу|яблок|апельс|мандар|груш|виноград|авокадо|полуниц|клубн|малин|чорниц|черник|ківі|киви|хурм|гранат|грейпфрут|ананас|помідор|помидор|томат|ог[іу]р|картоп|картоф|морк|цибул|лук|часни|чесно|капуст|буряк|свекл|перець болг|перец болг|кабач|баклаж|гарбуз|тыкв|салат|зелен|кріп|укроп|петруш|шпинат|рукол|редис|гриб|печериц|шампін|шампин|горіх|орех|імбир|имбир|лайм|фрукт|овоч|овощ"},
            new[]{"Бакалея и готовое","приправ|спеці|специ|перець|перец|сіль|соль|ол[іи]я|масло|рис|греч|вівся|овся|макарон|спагет|паст|борошн|мук|круп|кус-?кус|булгур|сочев|чечев|квасол|фасол|горох|нут|соус|кетчуп|майонез|гірчиц|горчиц|оцет|уксус|дріждж|дрожж|пельмен|вареник|піц|пицц|суші|суши|суп|консерв|оливк|маслин|чіпс|чипс|снек|горішк|насінн|семеч"} };
        public static readonly string[] All = Words.Select(w => w[0]).Where(w => w != Fees).Concat(new[] { Other, Fees }).ToArray();
        static readonly Regex[] Rx = Words.Select(w => new Regex(@"(?<!\w)(?:" + w[1] + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled)).ToArray();
        public static string Key(string s) { return Regex.Replace(s.ToLowerInvariant().Replace('’', '\''), @"[\s…]+", " ").Trim(' ', '.', ','); }
        // Свой выбор человека для товара. Лежит рядом с покупками.
        static string FilePath { get { return Path.Combine(Food.Dir, "Виды.json"); } } static readonly object gate = new object();
        public static Dictionary<string, string> Own() { lock (gate) try { return File.Exists(FilePath) ? new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new Dictionary<string, string>() : new Dictionary<string, string>(); } catch (Exception) { return new Dictionary<string, string>(); } }
        public static void Set(string name, string kind)
        {
            if (!All.Contains(kind)) throw new InvalidOperationException("Такого вида нет."); string k = Key(name); if (k.Length == 0 || k.Length > 200) throw new InvalidOperationException("Не поняла, какой это товар.");
            lock (gate) { var d = Own(); if (Guess(name) == kind) d.Remove(k); else d[k] = kind; Directory.CreateDirectory(Food.Dir); string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(d), new UTF8Encoding(false)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); }
        }
        // Чьё слово стоит в названии раньше, тот и вид; при равенстве важнее порядок списка.
        public static string Guess(string name) { int best = -1, at = int.MaxValue; for (int i = 0; i < Rx.Length; i++) { Match m = Rx[i].Match(name); if (m.Success && m.Index < at) { at = m.Index; best = i; } } return best < 0 ? Other : Words[best][0]; }
        public static string Of(string name, Dictionary<string, string> own) { string k; return own.TryGetValue(Key(name), out k) && All.Contains(k) ? k : Guess(name); }
        // Товары покупки с ценами. Остаток суммы ложится на товары без цены: один получает его целиком, несколько поровну, тогда about. Покупка без товаров: одна строка с её названием.
        public static List<FoodItem> Spread(Buy b, out HashSet<FoodItem> about)
        {
            about = new HashSet<FoodItem>(); if (b.Items.Count == 0) return new List<FoodItem> { new FoodItem { Name = b.Shop, Cents = b.Cents } }; long left = b.Cents - b.Sum; int n = b.Items.Count(i => i.Cents == 0); if (n == 0 || left <= 0) return b.Items;
            var r = new List<FoodItem>(); int k = 0; foreach (FoodItem i in b.Items) { if (i.Cents != 0) { r.Add(i); continue; } var x = new FoodItem { Name = i.Name, Count = i.Count, Cents = left / n + (k++ < left % n ? 1 : 0) }; r.Add(x); if (n > 1) about.Add(x); } return r;
        }
        // Одинаковые названия складываются в одну строку. rest: на сколько товары не сошлись с суммой покупок.
        public static List<FoodRow> Table(IEnumerable<Buy> l, out long rest)
        {
            rest = 0; var own = Own(); var d = new Dictionary<string, FoodRow>(); foreach (Buy b in l)
            {
                HashSet<FoodItem> about; var goods = Spread(b, out about); rest += b.Cents - goods.Sum(x => x.Cents); foreach (FoodItem i in goods)
                {
                    string k = Key(i.Name); FoodRow r; if (!d.TryGetValue(k, out r)) d[k] = r = new FoodRow { Name = i.Name, Kind = Of(i.Name, own) }; decimal n; if (!decimal.TryParse(i.Count.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n) || n <= 0) n = 1; r.Times++; if (about.Contains(i)) r.About = true; r.Count += n; r.Cents += i.Cents; if (b.Day > r.Last) r.Last = b.Day; if (!r.Days.Contains(b.Day.Date)) r.Days.Add(b.Day.Date);
                }
            } return d.Values.OrderByDescending(r => r.Cents).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        public static List<KeyValuePair<string, long>> Sums(List<FoodRow> l) { return l.GroupBy(r => r.Kind).Select(g => new KeyValuePair<string, long>(g.Key, g.Sum(r => r.Cents))).OrderByDescending(g => g.Value).ToList(); }
        public static D Phone(string act, D q)
        {
            object o; Func<string, string> s = k => q.TryGetValue(k, out o) ? o as string ?? "" : ""; if (act == "kind") { Set(s("name"), s("kind")); return new D(); }
            string m = s("month"); var all = Food.Load(); long rest, none; if (m.Length > 0) all = all.Where(b => b.Day.ToString("yyyy-MM", CultureInfo.InvariantCulture) == m).ToList(); var t = Table(all, out rest);
            Func<List<FoodRow>, List<D>> pack = l => l.Take(1000).Select(r => new D { { "name", r.Name }, { "kind", r.Kind }, { "times", r.Times }, { "count", r.Count }, { "cents", r.Cents }, { "unit", r.Unit }, { "about", r.About }, { "last", r.Last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) } }).ToList();
            if (s("by") == "day") return new D { { "month", m }, { "rest", rest }, { "all", All }, { "days", all.GroupBy(b => b.Day.Date).OrderByDescending(g => g.Key).Take(100).Select(g => new D { { "day", g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, { "cents", g.Sum(b => b.Cents) }, { "shops", string.Join(", ", g.Select(b => b.Shop).Distinct()) }, { "rows", pack(Table(g, out none)) } }).ToList() } };
            return new D { { "month", m }, { "rest", rest }, { "all", All }, { "kinds", Sums(t).Select(k => new D { { "name", k.Key }, { "cents", k.Value } }).ToList() }, { "rows", pack(t) } };
        }
        // Каждая купленная позиция отдельной строкой, для Excel. Название, похожее на формулу, остаётся текстом.
        public static string Csv(IEnumerable<Buy> l)
        {
            var own = Own(); Func<string, string> c = x => { if (x.Length > 0 && "=+-@\t".IndexOf(x[0]) >= 0) x = "'" + x; return "\"" + x.Replace("\"", "\"\"") + "\""; }; Func<long, string> n = x => (x < 0 ? "-" : "") + Math.Abs(x) / 100 + "," + (Math.Abs(x) % 100).ToString("00"); var s = new StringBuilder("Дата;Магазин;Товар;Вид;Количество;Цена за 1;Сумма;Примечание\r\n");
            foreach (Buy b in l.OrderBy(x => x.Day)) { HashSet<FoodItem> about; var goods = Spread(b, out about); long off = b.Cents - goods.Sum(x => x.Cents); foreach (FoodItem i in goods) { decimal k; if (!decimal.TryParse(i.Count.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out k) || k <= 0) k = 1; s.Append(b.Day.ToString("dd.MM.yyyy") + ";" + c(b.Shop) + ";" + c(i.Name) + ";" + c(Of(i.Name, own)) + ";" + k.ToString(CultureInfo.InvariantCulture).Replace('.', ',') + ";" + (i.Cents == 0 ? "" : n((long)Math.Round(i.Cents / k))) + ";" + (i.Cents == 0 ? "" : n(i.Cents)) + ";" + (about.Contains(i) ? c("примерно, поровну") : "") + "\r\n"); } if (off != 0) s.Append(b.Day.ToString("dd.MM.yyyy") + ";" + c(b.Shop) + ";" + c("Разница с суммой покупки") + ";;;;" + n(off) + ";\r\n"); } return s.ToString();
        }
    }

    // Сама таблица: виды полосками, под ними товары. Щелчок по заголовку меняет порядок, по виду над таблицей: показать только его.
    class FoodTable : StackPanel
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Cy { get { return new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)); } }
        static bool daily = true; string sort = "sum", only; bool wide; List<Buy> buys = new List<Buy>(); List<FoodRow> rows = new List<FoodRow>(); long rest; public Action<string> Say; public Action Changed;
        public void Show(IEnumerable<Buy> l) { buys = l.ToList(); rows = FoodKinds.Table(buys, out rest); if (only != null && rows.All(r => r.Kind != only)) only = null; Draw(); }
        static TextBlock T(string s, double size, Brush b, bool right = false) { return new TextBlock { Text = s, FontSize = size, Foreground = b, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, TextAlignment = right ? TextAlignment.Right : TextAlignment.Left, Margin = new Thickness(right ? 10 : 0, 0, 0, 0) }; }
        static Grid Line(bool date = true) { var g = new Grid { MinHeight = 34 }; foreach (double w in new[] { -1.0, date ? 74 : 0, 130, 62, 84, 92 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) }); return g; }
        static void Put(Grid g, UIElement e, int c) { Grid.SetColumn(e, c); g.Children.Add(e); }
        void Draw()
        {
            Children.Clear(); if (rows.Count == 0) { var no = T("Здесь появятся товары из ваших покупок.", 14, Dim); no.TextWrapping = TextWrapping.Wrap; Children.Add(no); return; }
            long most = Math.Max(1, FoodKinds.Sums(rows).Max(k => k.Value)), all = Math.Max(1, rows.Where(r => r.Cents > 0).Sum(r => r.Cents)); var kinds = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var sums = FoodKinds.Sums(rows); foreach (var k in sums.Where((x, i) => wide || sums.Count <= 6 || i < 5 || x.Key == only))
            {
                string kind = k.Key; var g = new Grid { Background = Brushes.Transparent, Height = 26, Opacity = only == null || only == kind ? 1 : .45 }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) }); Put(g, T(kind, 13, Brushes.White), 0);
                var bar = new Grid { Height = 10, VerticalAlignment = VerticalAlignment.Center }; double part = Math.Max(0, (double)k.Value / most); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) }); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) }); bar.Children.Add(new Border { Background = Cy, Opacity = .75, CornerRadius = new CornerRadius(4) }); Put(g, bar, 1);
                Put(g, T(Food.Num(k.Value) + " ₴ · " + Math.Round(100.0 * k.Value / all) + "%", 13, Brushes.White, true), 2); var b = new Button { Content = g, Height = 26, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Template = Bare, Cursor = Cursors.Hand, ToolTip = only == kind ? "Показать все товары" : "Показать только этот вид" }; AutomationProperties.SetName(b, kind + ", " + Food.Num(k.Value) + " ₴"); b.Click += delegate { only = only == kind ? null : kind; Draw(); }; kinds.Children.Add(b);
            }
            if (sums.Count > 6) { var more = new Button { Content = T(wide ? "Свернуть виды" : "Все виды: " + sums.Count, 12, Cy), Template = Bare, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, Height = 26 }; more.Click += delegate { wide = !wide; Draw(); }; kinds.Children.Add(more); }
            Children.Add(kinds); var how = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; foreach (bool d0 in new[] { true, false }) { bool d = d0; var b = new Button { Content = d ? "По дням" : "Общий список", Height = 28, FontSize = 12, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0), ToolTip = d ? "Товары под датой покупки" : "Одинаковые товары одной строкой" }; if (daily == d) { b.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); b.Foreground = Brushes.White; } b.Click += delegate { daily = d; if (d && sort == "date") sort = "sum"; Draw(); }; how.Children.Add(b); } Children.Add(how);
            var head = Line(!daily); string[][] cols = { new[] { "name", "Товар" }, new[] { "date", "Дата" }, new[] { "kind", "Вид" }, new[] { "count", "Кол-во" }, new[] { "unit", "Цена за 1" }, new[] { "sum", "Сумма, ₴" } };
            for (int i = 0; i < cols.Length; i++) { string id = cols[i][0]; if (daily && id == "date") continue; var t = T(cols[i][1] + (sort == id ? " ↓" : ""), 12, sort == id ? Brushes.White : Dim, i > 2); var b = new Button { Content = t, Template = Bare, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch, ToolTip = "Упорядочить" }; AutomationProperties.SetName(b, "Упорядочить: " + cols[i][1]); b.Click += delegate { sort = id; Draw(); }; Put(head, b, i); } Children.Add(head);
            if (!daily) Rows(rows, true); else foreach (var g0 in buys.GroupBy(b => b.Day.Date).OrderByDescending(g => g.Key).Take(60))
            {
                long none; var t = FoodKinds.Table(g0, out none).Where(r => only == null || r.Kind == only).ToList(); if (t.Count == 0) continue; var ru = CultureInfo.GetCultureInfo("ru-RU"); var cap = new DockPanel { Margin = new Thickness(0, 14, 0, 6) }; var sum = T(Food.Num(only == null ? g0.Sum(b => b.Cents) : t.Sum(r => r.Cents)) + " ₴", 16, Cy, true); DockPanel.SetDock(sum, Dock.Right); cap.Children.Add(sum);
                var day = T(g0.Key.ToString(g0.Key.Year == DateTime.Today.Year ? "d MMMM, dddd" : "d MMMM yyyy, dddd", ru), 16, Cy); day.Inlines.Add(new System.Windows.Documents.Run("   " + string.Join(", ", g0.Select(b => b.Shop).Distinct())) { FontSize = 12, Foreground = Dim }); cap.Children.Add(day); Children.Add(cap); Rows(t, false);
            }
            string foot = (rows.Any(r => r.About) ? "≈ примерно: цен не было, сумма покупки разделена поровну. Точные цены можно вписать: «Покупки», «Изменить». " : "") + (rest != 0 ? "Товары не сходятся с суммами покупок на " + Food.Num(Math.Abs(rest)) + " ₴." : ""); if (foot.Length > 0) { var t = T(foot, 12, Dim); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 10, 0, 0); Children.Add(t); }
        }
        void Rows(List<FoodRow> from, bool date)
        {
            IEnumerable<FoodRow> l = from.Where(r => only == null || r.Kind == only); l = sort == "name" ? l.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase) : sort == "date" ? l.OrderByDescending(r => r.Last).ThenByDescending(r => r.Cents) : sort == "kind" ? l.OrderBy(r => r.Kind).ThenByDescending(r => r.Cents) : sort == "count" ? l.OrderByDescending(r => r.Count) : sort == "unit" ? l.OrderByDescending(r => r.Unit) : l.OrderByDescending(r => r.Cents);
            foreach (FoodRow r0 in l.Take(500))
            {
                FoodRow r = r0; var g = Line(date); var name = T(r.Name, 13, Brushes.White); name.ToolTip = r.Name; Put(g, name, 0); if (date) { var day = T(r.Last.ToString("dd.MM.yy"), 12, Dim); day.Background = Brushes.Transparent; day.ToolTip = (r.Days.Count > 1 ? "Последняя покупка. Все даты:\n" : "Дата покупки: ") + string.Join("\n", r.Days.OrderByDescending(x => x).Take(20).Select(x => x.ToString("dd.MM.yyyy"))) + (r.Days.Count > 20 ? "\n…" : ""); Put(g, day, 1); } var kind = new Button { Content = T(r.Kind, 12, Dim), Template = Bare, Cursor = Cursors.Hand, ToolTip = "Сменить вид", HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(8, 0, 0, 0) }; AutomationProperties.SetName(kind, "Вид товара " + r.Name + ": " + r.Kind); kind.Click += delegate { Choose(kind, r); }; Put(g, kind, 2);
                Put(g, T(r.Count.ToString("0.##", CultureInfo.GetCultureInfo("ru-RU")), 13, Brushes.White, true), 3); Put(g, T(r.Cents == 0 ? "—" : (r.About ? "≈ " : "") + Food.Num(r.Unit), 13, Dim, true), 4); Put(g, T(r.Cents == 0 ? "—" : (r.About ? "≈ " : "") + Food.Num(r.Cents), 13, Brushes.White, true), 5); Children.Add(new Border { Child = g, BorderBrush = new SolidColorBrush(Color.FromArgb(40, 0x8F, 0xB4, 0xC8)), BorderThickness = new Thickness(0, 1, 0, 0) });
            }
        }
        void Choose(Button b, FoodRow r) { var m = new ContextMenu { PlacementTarget = b }; foreach (string k0 in FoodKinds.All) { string k = k0; var i = new MenuItem { Header = k, IsChecked = k == r.Kind }; i.Click += delegate { try { FoodKinds.Set(r.Name, k); Changed(); Say("«" + r.Name + "» теперь: " + k); } catch (Exception ex) { Say(ex.Message); } }; m.Items.Add(i); } m.IsOpen = true; }
        static ControlTemplate bare; static ControlTemplate Bare { get { return bare ?? (bare = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Background='Transparent'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border></ControlTemplate>")); } }
    }
}
