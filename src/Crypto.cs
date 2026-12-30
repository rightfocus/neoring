// Окно «Криптовалюты»: свои монеты с ценой на Binance и HTX рядом и баланс на этих биржах. Пусто, пока человек не подключит биржу своим ключом и не добавит монеты.
// Только посмотреть: ни сделок, ни советов здесь нет.
using System;
using System.Collections.Generic;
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
using System.Windows.Threading;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    static class Crypto
    {
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Crypto.json"); public const int Most = 40;
        public class Setup { public List<string> Pairs = new List<string>(); public string Coin = "", Where = "", Span = "day", Ai = "claude", ClaudeSession = "", GrokSession = ""; public double Gap = .1; public List<RateMark> Marks = new List<RateMark>(); public List<RateShape> Shapes = new List<RateShape>(); }
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer(); static Setup set; static readonly Regex Sign = new Regex("^[A-Z0-9]{1,15}$");
        public static Setup Set { get { if (set == null) { try { set = File.Exists(FilePath) ? Json.Deserialize<Setup>(File.ReadAllText(FilePath, Encoding.UTF8)) : null; } catch (Exception) { try { File.Copy(FilePath, FilePath + ".bad", true); } catch (Exception) { } } set = set ?? new Setup(); set.Coin = set.Coin ?? ""; set.Where = set.Where ?? ""; set.Shapes = (set.Shapes ?? new List<RateShape>()).Where(x => x != null && x.Coin != null && x.P1 > 0 && x.P2 > 0).ToList(); set.Marks = (set.Marks ?? new List<RateMark>()).Where(m => m != null && m.Coin != null && Sign.IsMatch(m.Coin) && m.Price > 0 && m.At > 0 && m.At < 7258118400000L).ToList(); foreach (RateMark m in set.Marks) { m.Market = m.Market ?? ""; m.Note = m.Note ?? ""; } set.Pairs = (set.Pairs ?? new List<string>()).Where(x => x != null && Sign.IsMatch(x)).Distinct().Take(Most).ToList(); } return set; } }
        public static void Save() { string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, Json.Serialize(Set), new UTF8Encoding(false)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); }
        // «btc», «BTC/USDT», «$sol» и русские названия самых известных монет.
        public static string Clean(string s)
        {
            string t = Regex.Replace(s.Trim().ToUpperInvariant(), @"[\s$/_-]", ""); if (t.Length > 4 && t.EndsWith("USDT")) t = t.Substring(0, t.Length - 4);
            var known = new Dictionary<string, string> { { "БИТКОИН", "BTC" }, { "БИТКОЙН", "BTC" }, { "BITCOIN", "BTC" }, { "ЭФИР", "ETH" }, { "ЭФИРИУМ", "ETH" }, { "ETHEREUM", "ETH" }, { "СОЛАНА", "SOL" }, { "SOLANA", "SOL" }, { "ТОН", "TON" }, { "TONCOIN", "TON" }, { "ТРОН", "TRX" }, { "TRON", "TRX" }, { "РИПЛ", "XRP" }, { "RIPPLE", "XRP" }, { "ДОГИ", "DOGE" }, { "ДОГКОИН", "DOGE" }, { "DOGECOIN", "DOGE" }, { "ЛАЙТКОИН", "LTC" }, { "LITECOIN", "LTC" } }; string k; if (known.TryGetValue(t, out k)) t = k; return Sign.IsMatch(t) ? t : null;
        }
        public static string Say(double? v) { if (!v.HasValue) return "—"; double x = v.Value; int n = x >= 10000 ? 0 : x >= 1 ? 2 : x >= .01 ? 4 : 8; string s = x.ToString("N" + n, Saver.Ru); if (n > 2) s = s.TrimEnd('0').TrimEnd(','); return "$" + s; }
        public static string Much(double v) { return v.ToString(v >= 1000 ? "#,0.##" : v >= 1 ? "0.####" : "0.########", Saver.Ru); }
        public static string Move(double? v) { return !v.HasValue ? "" : (v.Value >= .005 ? "▲ " : v.Value <= -.005 ? "▼ " : "") + Math.Abs(v.Value).ToString("0.00", Saver.Ru) + "%"; }

        // ---- Для телефона: то же, что в окне, готовыми строками. Ключи бирж с компьютера не уходят, обратно тоже не приходят: телефон может только вписать новый ----
        class Held { public string Key; public Dictionary<string, Quote> Q = new Dictionary<string, Quote>(); public List<Holding> H; public string Bad; public DateTime At; }
        static readonly Dictionary<string, Held> held = Market.All.ToDictionary(m => m.Id, m => new Held());
        static T Ui<T>(Func<T> f) { return Application.Current.Dispatcher.Invoke(f, DispatcherPriority.Normal, System.Threading.CancellationToken.None, TimeSpan.FromSeconds(20)); }
        static string Text(D q, string k) { object v; return q.TryGetValue(k, out v) ? v as string ?? "" : ""; }
        static int Way(double? v) { return v >= .005 ? 1 : v <= -.005 ? -1 : 0; }
        static D Mark(RateMark m) { return new D { { "coin", m.Coin }, { "price", Say(m.Price) }, { "market", m.Market }, { "at", m.At }, { "note", m.Note }, { "id", Name(m) } }; }
        static string Name(RateMark m) { return m.At + "|" + m.Coin + "|" + m.Market; }
        public static event Action Changed; // открытое окно подхватывает сделанное с телефона
        static D Done(string say) { Ui(() => { if (Changed != null) Changed(); return 0; }); return new D { { "say", say } }; }
        static Exception No(string s) { return new InvalidOperationException(s); }
        // Не из потока окон.
        public static D Phone(string act, D q)
        {
            if (act == "chart") return Chart(q); if (act == "gap") return Gap1(q); if (act == "add") return Add(Text(q, "coin"));
            if (act == "drop") { string c = Text(q, "coin"); Ui(() => { Set.Pairs.Remove(c); Save(); return 0; }); return Done(c + " больше не показывается"); }
            if (act == "mark") return Mark1(Text(q, "coin"), Text(q, "where"), Text(q, "note").Trim());
            if (act == "note" || act == "unmark")
            {
                string key = Text(q, "mark"), note = Regex.Replace(Text(q, "note"), @"\s+", " ").Trim(); if (note.Length > 200) note = note.Substring(0, 200);
                Ui(() => { RateMark m = Set.Marks.FirstOrDefault(x => Name(x) == key); if (m == null) throw No("Этой метки больше нет"); if (act == "note") Rates.Rename(m, note); else Rates.Remove(m); return 0; }); return Done(act == "note" ? "Пометка сохранена" : "Метка удалена");
            }
            if (act == "join" || act == "off")
            {
                Market m = Market.All.FirstOrDefault(x => x.Id == Text(q, "market")); if (m == null) throw No("Такой биржи нет"); if (act == "off") { MarketKeys.Set(m.Id, null); Held h = held[m.Id]; lock (h) { h.Key = null; h.H = null; h.Q = new Dictionary<string, Quote>(); } return Done(m.Title + " отключена"); }
                var k = new MarketKey { Key = Text(q, "key").Trim(), Secret = Text(q, "secret").Trim() }; if (k.Key.Length < 10 || k.Secret.Length < 10 || Regex.IsMatch(k.Key + k.Secret, @"[^\x21-\x7E]")) throw No("Вставьте оба значения целиком: сам ключ и секретный ключ"); m.Check(k); MarketKeys.Set(m.Id, k); return Done(m.Title + " подключена");
            }
            if (act != "list") throw new InvalidOperationException("Эта версия NeoRing так не умеет.");
            var s = Ui(() => new { Pairs = Set.Pairs.ToList(), Coin = Set.Pairs.Contains(Set.Coin) ? Set.Coin : Set.Pairs.FirstOrDefault() ?? "", Set.Where, Set.Span, Marks = Set.Marks.OrderByDescending(m => m.At).Take(100).ToList(), All = Set.Marks.Count });
            var on = Market.All.Where(m => m.On).ToList(); Task.WaitAll(on.Select(m => Task.Run(() => Look(m, s.Pairs))).ToArray());
            var see = on.Select(m => { Held h = held[m.Id]; lock (h) return new { M = m, h.Q, h.H, h.Bad }; }).ToList(); var coins = new List<D>();
            foreach (string c in s.Pairs)
            {
                var prices = new List<D>(); var p = new List<double>();
                foreach (var x in see) { Quote k; bool has = x.Q.TryGetValue(c, out k); if (has) p.Add(k.Price); prices.Add(new D { { "market", x.M.Title }, { "known", has }, { "price", has ? Say(k.Price) : "нет цены" }, { "move", has && k.Day.HasValue ? Move(k.Day) + " за сутки" : "" }, { "way", has ? Way(k.Day) : 0 } }); }
                coins.Add(new D { { "name", c }, { "prices", prices }, { "diff", see.Count == 2 && p.Count == 2 && p[0] > 0 ? (Math.Abs(p[1] / p[0] - 1) * 100).ToString("0.00", Saver.Ru) + "%" : "" } });
            }
            var rich = see.Where(x => x.H != null).ToList(); var all = rich.SelectMany(x => x.H.Select(h => new { H = h, S = x.M.Title })).OrderByDescending(x => x.H.Worth ?? -1).ToList(); var big = all.Where(x => x.H.Worth >= 1).Take(60).ToList(); var small = all.Except(big).ToList();
            return new D
            {
                { "markets", Market.All.Select(m => { var x = see.FirstOrDefault(y => y.M == m); return new D { { "id", m.Id }, { "title", m.Title }, { "on", x != null }, { "ready", x != null && x.H != null }, { "text", x == null ? "Не подключена" : x.H == null ? x.Bad ?? "Загружаю…" : "Баланс " + Say(x.H.Sum(h => h.Worth ?? 0)) } }; }).ToList() },
                { "coins", coins }, { "bad", string.Join(". ", see.Where(x => x.Bad != null).Select(x => x.Bad).Distinct()) }, { "coin", s.Coin }, { "where", s.Where }, { "span", Rates.Span(s.Span).Id }, { "spans", Rates.Spans.Select(x => new D { { "id", x.Id }, { "name", x.Name } }).ToList() },
                { "marks", s.Marks.Select(Mark).ToList() }, { "more", s.All - s.Marks.Count }, { "edit", true }, { "sites", Market.All.ToDictionary(m => m.Id, m => (object)m.Site) }, { "sum", rich.Count == 0 ? "" : Say(rich.Sum(x => x.H.Sum(h => h.Worth ?? 0))) },
                { "purse", big.Select(x => new D { { "coin", x.H.Coin }, { "amount", Much(x.H.Amount) }, { "market", x.S }, { "worth", Say(x.H.Worth) } }).ToList() }, { "small", string.Join(", ", small.Take(30).Select(x => x.H.Coin + " " + Much(x.H.Amount))) + (small.Count > 30 ? "…" : "") }
            };
        }
        static D Add(string text)
        {
            string c = Clean(text); if (c == null || c == "USDT") throw No("Напишите короткое название монеты латиницей, например BTC"); var on = Market.All.Where(m => m.On).ToList(); if (on.Count == 0) throw No("Сначала подключите биржу"); if (Ui(() => Set.Pairs.Contains(c))) throw No(c + " уже в списке"); if (!on.Any(m => m.Knows(c))) throw No("Монеты " + c + " нет на подключённых биржах");
            Ui(() => { if (Set.Pairs.Contains(c)) return 0; if (Set.Pairs.Count >= Most) throw No("В списке уже " + Most + " монет, уберите лишние"); Set.Pairs.Add(c); Save(); return 0; }); return Done(c + " в списке");
        }
        // Курс берётся в момент нажатия, как и в окне.
        static D Mark1(string c, string where, string note)
        {
            if (!Ui(() => Set.Pairs.Contains(c))) throw No("Этой монеты больше нет в списке на компьютере"); if (note.Length > 200) note = note.Substring(0, 200); note = Regex.Replace(note, @"\s+", " "); var on = Market.All.Where(m => m.On).ToList(); var pick = on.Where(m => m.Id == where).ToList(); if (pick.Count == 0) pick = on; var bad = new List<string>();
            var l = pick.Select(m => Task.Run(() => { try { Quote k; if (m.Quotes(new List<string> { c }).TryGetValue(c, out k)) return new RateMark { Coin = c, Market = m.Title, Price = k.Price, At = Rates.Ms(DateTime.Now), Note = note }; } catch (Exception ex) { lock (bad) bad.Add(ex.Message); } return null; })).ToArray(); Task.WaitAll(l);
            var fine = l.Select(t => t.Result).Where(x => x != null).ToList(); if (fine.Count == 0) throw No(bad.Count > 0 ? "Метка не сохранилась: " + bad[0] : "На этой бирже нет " + c); Ui(() => { Rates.Add(fine); return 0; }); return Done("Метка сохранена: " + string.Join(", ", fine.Select(m => m.Market + " " + Say(m.Price))) + (bad.Count > 0 ? ". " + bad[0] : ""));
        }
        // Баланс не чаще раза в минуту, как и в окне. Если биржа не ответила, остаются прежние числа и её объяснение.
        static void Look(Market m, List<string> coins)
        {
            Held h = held[m.Id]; lock (h)
            {
                MarketKey k = MarketKeys.Of(m.Id); if (k == null) return; if (h.Key != k.Key) { h.Key = k.Key; h.Q = new Dictionary<string, Quote>(); h.H = null; }
                h.Bad = null; try { h.Q = m.Quotes(coins); if (h.H == null || (DateTime.UtcNow - h.At).TotalSeconds > 55) { h.H = m.Balance(); h.At = DateTime.UtcNow; } } catch (Exception ex) { h.Bad = ex.Message; }
            }
        }
        // Разница цен для телефона. Цены меняются раз в минуту, поэтому один и тот же ответ живёт почти минуту. p: время в секундах и на сколько процентов HTX дороже Binance.
        static readonly Dictionary<string, KeyValuePair<DateTime, List<GapPoint>>> gapped = new Dictionary<string, KeyValuePair<DateTime, List<GapPoint>>>();
        static D Gap1(D q)
        {
            string c = Text(q, "coin"); RateSpan s = Rates.Span(Text(q, "span")); if (!Ui(() => Set.Pairs.Contains(c))) throw No("Этой монеты больше нет в списке на компьютере");
            DateTime till = DateTime.Now; var l = new List<GapPoint>(); string no = null; var off = Market.All.Where(m => !m.On).Select(m => m.Title).ToList();
            if (off.Count > 0) no = "Чтобы сравнить цены, подключите " + string.Join(" и ", off) + " своим ключом";
            else
            {
                string k = c + "|" + s.Id; KeyValuePair<DateTime, List<GapPoint>> was; bool has; lock (gapped) has = gapped.TryGetValue(k, out was) && (DateTime.UtcNow - was.Key).TotalSeconds < 50;
                if (has) l = was.Value; else { l = Gaps.Of(c, s); lock (gapped) { if (gapped.Count > 40) gapped.Clear(); gapped[k] = new KeyValuePair<DateTime, List<GapPoint>>(DateTime.UtcNow, l); } }
                if (l.Count == 0) no = c + " торгуется не на обеих биржах";
            }
            return new D { { "step", s.Step }, { "from", Rates.Ms(till - s.Long) }, { "till", Rates.Ms(till) }, { "empty", no ?? "Для сравнения пока мало сделок" }, { "p", l.Select(p => new object[] { Rates.Ms(p.At) / 1000, Math.Round(p.By, 4) }).ToList() } };
        }
        static D Chart(D q)
        {
            string c = Text(q, "coin"), where = Text(q, "where"); RateSpan s = Rates.Span(Text(q, "span")); var marks = Ui(() => Set.Pairs.Contains(c) ? Set.Marks.Where(m => m.Coin == c).ToList() : null); if (marks == null) throw new InvalidOperationException("Этой монеты больше нет в списке на компьютере"); // в адрес биржи попадает только монета из своего списка
            var on = Market.All.Where(m => m.On).ToList(); var pick = on.Where(m => m.Id == where).ToList(); if (pick.Count == 0) pick = on; DateTime till = DateTime.Now, from = till - s.Long; var bad = new List<string>();
            var l = pick.Select(m => Task.Run(() => { try { return m.Knows(c) ? new RateLine { Title = m.Title, Second = m.Id == "htx", P = m.History(c, s).Where(p => p.At >= from).ToList() } : null; } catch (Exception ex) { lock (bad) bad.Add(ex.Message); return null; } })).ToArray(); Task.WaitAll(l);
            return new D
            {
                { "lines", l.Select(t => t.Result).Where(x => x != null && x.P.Count > 1).Select(x => { double a = x.P[0].Price, b = x.P[x.P.Count - 1].Price; return new D { { "title", x.Title }, { "second", x.Second }, { "last", Say(b) }, { "move", a > 0 ? Move((b / a - 1) * 100) : "" }, { "p", x.P.Select(p => new object[] { Rates.Ms(p.At), p.Price }).ToList() } }; }).ToList() },
                { "empty", bad.Count > 0 ? "График не загрузился. " + string.Join(". ", bad.Distinct()) : c + " здесь не торгуется" }, { "from", Rates.Ms(from) }, { "till", Rates.Ms(till) },
                { "marks", marks.Where(m => m.At >= Rates.Ms(from)).Take(200).Select(m => new D { { "at", m.At }, { "price", m.Price }, { "market", m.Market }, { "note", m.Note } }).ToList() }
            };
        }
    }

    class CryptoWindow : NeoWindow
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static readonly Brush Rise = new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x97)); static readonly Brush Fall = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x90)); static Brush Wine { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } }
        class Side { public Market M; public Dictionary<string, Quote> Q = new Dictionary<string, Quote>(); public List<Holding> H; public string Bad; }
        readonly List<Side> sides = Market.All.Select(m => new Side { M = m }).ToList(); readonly WrapPanel cards = new WrapPanel(); readonly StackPanel form = new StackPanel(), rows = new StackPanel(), purse = new StackPanel(); readonly DockPanel bar = new DockPanel { Margin = new Thickness(0, 4, 0, 6) };
        readonly TextBox coin = new TextBox { Height = 36, MaxLength = 30, ToolTip = "Например BTC, ETH или SOL" }; readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left }); readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }; bool loading, once, gone, checking; Isles cardsAt, rowsAt, purseAt; int turn; DateTime at; readonly RatePanel graph;
        static TextBlock T(string s, double size, Brush b) { return new TextBlock { Text = s, FontSize = size, Foreground = b, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; }
        static PasswordBox Secret1() { return new PasswordBox { Height = 34, MaxLength = 200, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, Background = Calm, Foreground = Brushes.White, CaretBrush = Brushes.White, BorderBrush = new SolidColorBrush(Hue.Argb(0x66, 0x22, 0xE6, 0xFF)) }; }
        static Button Btn(string s, bool main = false) { var b = new Button { Content = s, Height = 34, Margin = new Thickness(0, 0, 8, 0) }; if (main) { b.Foreground = Brushes.White; b.Background = Wine; } return b; }
        static Border Card(UIElement e) { return new Border { Child = e, Background = Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(16, 9, 12, 9), Margin = new Thickness(0, 0, 0, 8) }; }
        public CryptoWindow() : base("Криптовалюты", true)
        {
            Width = 760; Height = 640; MinWidth = 520; MinHeight = 380; Growable(); AutomationProperties.SetName(coin, "Монета"); var add = Btn("Добавить монету", true); add.Height = 36; add.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(add, Dock.Right); bar.Children.Add(add); bar.Children.Add(coin);
            graph = new RatePanel(this, s => status.Text = s) { More = c => { coin.Text = c; Add(); } }; var all = new StackPanel(); foreach (UIElement e in new UIElement[] { cards, form, bar, rows, graph, purse }) all.Children.Add(e); var body = new DockPanel(); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status); body.Children.Add(new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 8), Focusable = false }); Body = body; cardsAt = Island("cards", cards, true); rowsAt = Island("rows", rows, true); purseAt = Island("purse", purse, true);
            add.Click += delegate { Add(); }; coin.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Add(); } }; tick.Tick += delegate { Fresh(); }; IsVisibleChanged += delegate { if (IsVisible) { tick.Start(); Fresh(); } else tick.Stop(); }; Action far = delegate { foreach (Side s in sides.Where(x => !x.M.On)) { s.H = null; s.Bad = null; s.Q.Clear(); } turn++; Draw(); Fresh(); }; Crypto.Changed += far; Closed += delegate { gone = graph.Gone = true; tick.Stop(); Crypto.Changed -= far; }; Draw(); if (!Any) status.Text = "Подключите биржу своим ключом, и здесь появятся цены и баланс";
        }
        bool Any { get { return sides.Any(s => s.M.On); } }

        // ---- биржи ----
        void Draw()
        {
            cards.Children.Clear(); foreach (Side s in sides)
            {
                Side me = s; var p = new DockPanel { Width = 300 }; Button b; if (s.M.On) { b = Btn("Отключить"); b.Click += delegate { Off(me); }; } else { b = Btn("Подключить", true); b.Click += delegate { Form(me.M); }; } b.Margin = new Thickness(8, 0, 0, 0); b.Height = 30; AutomationProperties.SetName(b, b.Content + " " + s.M.Title); DockPanel.SetDock(b, Dock.Right); p.Children.Add(b);
                var t = new StackPanel(); t.Children.Add(T(s.M.Title, 17, Brushes.White)); t.Children.Add(T(!s.M.On ? "Не подключена" : s.H == null ? s.Bad ?? "Загружаю…" : "Баланс " + Crypto.Say(s.H.Sum(x => x.Worth ?? 0)), 13, s.M.On && s.H != null ? Brushes.White : Dim)); if (s.Bad != null) t.ToolTip = s.Bad; p.Children.Add(t); Border c = Card(p); c.Margin = new Thickness(0, 0, 8, 8); cards.Children.Add(Isles.Id(c, s.M.Id));
            }
            cardsAt.Refresh();            bar.Visibility = Any ? Visibility.Visible : Visibility.Collapsed; Rows(); Purse();
        }
        void Form(Market m)
        {
            form.Children.Clear(); if (m == null) return; var p = new StackPanel(); p.Children.Add(T("Ключ " + m.Title, 16, Brushes.White)); p.Children.Add(new TextBlock { Text = "На сайте биржи создайте ключ API только для чтения: " + (m.Id == "binance" ? "оставьте галочку «Enable Reading», остальные снимите" : "отметьте только «Read-Only»") + ". С ключом, которому разрешены сделки или вывод, программа работать не станет. Ключ хранится на этом компьютере в зашифрованном виде.", FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) });
            var key = Secret1(); var secret = Secret1(); AutomationProperties.SetName(key, "Ключ"); AutomationProperties.SetName(secret, "Секретный ключ"); foreach (var x in new[] { new { N = m.Id == "htx" ? "Access Key" : "API Key", B = key }, new { N = "Secret Key", B = secret } }) { var line = new DockPanel { Margin = new Thickness(0, 0, 0, 8) }; var n = T(x.N, 13, Dim); n.Width = 100; DockPanel.SetDock(n, Dock.Left); line.Children.Add(n); line.Children.Add(x.B); p.Children.Add(line); }
            var ok = Btn("Подключить", true); var site = Btn("Где взять ключ"); var no = Btn("Отмена"); var row = new WrapPanel(); foreach (Button b in new[] { ok, site, no }) row.Children.Add(b); p.Children.Add(row); no.Click += delegate { Form(null); }; site.Click += delegate { try { Actions.Start(m.Site, ""); } catch (Exception ex) { status.Text = "Сайт не открылся: " + ex.Message; } }; ok.Click += delegate { Join(m, key, secret, ok); }; secret.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Join(m, key, secret, ok); } }; form.Children.Add(Card(p)); key.Focus();
        }
        async void Join(Market m, PasswordBox key, PasswordBox secret, Button ok)
        {
            if (checking) return; var k = new MarketKey { Key = key.Password.Trim(), Secret = secret.Password.Trim() }; if (k.Key.Length < 10 || k.Secret.Length < 10 || Regex.IsMatch(k.Key + k.Secret, @"[^\x21-\x7E]")) { status.Text = "Вставьте оба значения целиком: сам ключ и секретный ключ"; return; }
            checking = true; ok.IsEnabled = false; status.Text = "Проверяю ключ…"; string bad = null; try { await Task.Run(delegate { m.Check(k); MarketKeys.Set(m.Id, k); }); } catch (Exception ex) { bad = ex.Message; } checking = false; if (gone) return; ok.IsEnabled = true;
            if (bad != null) { status.Text = bad; return; } key.Clear(); secret.Clear(); Form(null); status.Text = m.Title + " подключена"; Draw(); Fresh();
        }
        void Off(Side s)
        {
            if (!Confirm(this, "Отключить " + s.M.Title + "? Ключ сотрётся с этого компьютера. На сайте биржи он останется, удалить его можно там.", "Отключить")) return;
            try { MarketKeys.Set(s.M.Id, null); } catch (Exception ex) { status.Text = "Не отключилось: " + ex.Message; return; } s.H = null; s.Bad = null; s.Q.Clear(); turn++; status.Text = s.M.Title + " отключена"; Draw();
        }

        // ---- монеты ----
        void Keep() { try { Crypto.Save(); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; } }
        async void Add()
        {
            if (coin.Text.Trim().Length == 0) { status.Text = "Напишите монету, например BTC"; coin.Focus(); return; } string c = Crypto.Clean(coin.Text); if (c == null || c == "USDT") { status.Text = "Напишите короткое название монеты латиницей, например BTC"; return; }
            if (Crypto.Set.Pairs.Contains(c)) { status.Text = c + " уже в списке"; return; } if (Crypto.Set.Pairs.Count >= Crypto.Most) { status.Text = "В списке уже " + Crypto.Most + " монет, уберите лишние"; return; } status.Text = "Ищу " + c + "…"; bool has = false; string bad = null;
            var on = sides.Where(s => s.M.On).Select(s => s.M).ToList(); try { has = await Task.Run(() => on.Any(m => m.Knows(c))); } catch (Exception ex) { bad = ex.Message; } if (gone) return; if (!has) { status.Text = bad ?? "Монеты " + c + " нет на подключённых биржах"; return; }
            if (!Crypto.Set.Pairs.Contains(c)) Crypto.Set.Pairs.Add(c); Crypto.Set.Coin = c; status.Text = c + " в списке"; Keep(); coin.Clear(); Rows(); graph.Turn(); Fresh();
        }
        async void Fresh()
        {
            if (loading) { once = true; return; } var on = sides.Where(s => s.M.On).ToList(); if (on.Count == 0 || gone) return; loading = true; int me = turn; var coins = Crypto.Set.Pairs.ToList(); bool full = (DateTime.Now - at).TotalSeconds > 55 || on.Any(s => s.H == null);
            await Task.WhenAll(on.Select(async s =>
            {
                Dictionary<string, Quote> q = null; List<Holding> h = null; string bad = null; try { await Task.Run(delegate { q = s.M.Quotes(coins); if (full) h = s.M.Balance(); }); } catch (Exception ex) { bad = ex.Message; }
                if (gone || me != turn || !s.M.On) return; s.Bad = bad; if (q != null) s.Q = q; if (h != null) s.H = h;
            }));
            loading = false; if (gone) return; if (full) at = DateTime.Now; Draw(); if (me == turn) { var bad = on.Where(s => s.M.On && s.Bad != null).Select(s => s.Bad).Distinct().ToList(); status.Text = bad.Count > 0 ? string.Join(". ", bad) : "Обновлено в " + DateTime.Now.ToString("HH:mm:ss"); graph.Load(); } if (once) { once = false; Fresh(); }
        }
        static Grid Line(params double[] w) { var g = new Grid(); foreach (double x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(x) }); return g; }
        static void Put(Grid g, int c, UIElement e) { Grid.SetColumn(e, c); g.Children.Add(e); }
        // Для каких монет рисуются графики: из списка и те, что есть на счету. Нет ни тех, ни других: самые известные.
        static List<string> Mine(List<Side> on)
        {
            var l = Crypto.Set.Pairs.Concat(on.Where(s => s.H != null).SelectMany(s => s.H).Where(h => h.Worth >= 1).OrderByDescending(h => h.Worth).Select(h => h.Coin).Where(c => !Regex.IsMatch(c, "^(USDT|USDC|FDUSD|TUSD|DAI|BUSD|USD)$") && Crypto.Clean(c) == c)).Distinct().Take(Crypto.Most).ToList(); return l.Count > 0 ? l : new List<string> { "BTC", "ETH" };
        }
        void Rows()
        {
            rows.Children.Clear(); var on = sides.Where(s => s.M.On).ToList(); var mine = Mine(on); graph.Fill(on.Count == 0 ? new List<Market>() : Market.All.ToList(), mine); if (on.Count == 0) return; if (Crypto.Set.Pairs.Count == 0) { rows.Children.Add(new TextBlock { Text = "Добавьте монеты, за которыми хотите следить." + (mine.Count > 0 ? " А пока ниже графики " + (on.Any(s => s.H != null && s.H.Any(h => h.Coin == mine[0])) ? "монет с вашего счёта" : "самых известных") : ""), TextWrapping = TextWrapping.Wrap, Foreground = Dim, Margin = new Thickness(8, 4, 0, 10) }); return; }
            var w = new List<double> { 110 }; w.AddRange(on.Select(x => 0.0)); if (on.Count == 2) w.Add(110); w.Add(34); var cap = Line(w.ToArray()); cap.Margin = new Thickness(16, 4, 12, 4); Put(cap, 0, T("Монета", 12, Dim)); for (int i = 0; i < on.Count; i++) Put(cap, i + 1, T(on[i].M.Title, 12, Dim)); if (on.Count == 2) { var d = T("Разница", 12, Dim); d.ToolTip = "Насколько цены на двух биржах отличаются"; Put(cap, 3, d); } rows.Children.Add(cap);
            foreach (string c in Crypto.Set.Pairs)
            {
                string one = c; var g = Line(w.ToArray()); Put(g, 0, T(c, 17, Brushes.White)); var p = new List<double>();
                for (int i = 0; i < on.Count; i++) { Quote q; var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; if (on[i].Q.TryGetValue(c, out q)) { p.Add(q.Price); s.Children.Add(T(Crypto.Say(q.Price), 16, Brushes.White)); var m = T(q.Day.HasValue ? Crypto.Move(q.Day) + " за сутки" : "", 12, q.Day >= .005 ? Rise : q.Day <= -.005 ? Fall : Dim); s.Children.Add(m); } else s.Children.Add(T(on[i].Q.Count == 0 && on[i].Bad == null && loading ? "…" : "нет цены", 13, Dim)); Put(g, i + 1, s); }
                if (on.Count == 2) Put(g, 3, T(p.Count == 2 && p[0] > 0 ? (Math.Abs(p[1] / p[0] - 1) * 100).ToString("0.00", Saver.Ru) + "%" : "—", 14, Dim)); var del = new Button { Content = "✕", Width = 26, Height = 26, Padding = new Thickness(0), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right, ToolTip = "Убрать из списка" }; AutomationProperties.SetName(del, "Убрать " + c); del.Click += delegate { Crypto.Set.Pairs.Remove(one); status.Text = one + " больше не показывается"; Keep(); Rows(); }; Put(g, w.Count - 1, del); rows.Children.Add(Isles.Id(Card(g), c));
            }
            rowsAt.Refresh();
        }
        void Purse()
        {
            purse.Children.Clear(); var on = sides.Where(s => s.M.On && s.H != null).ToList(); if (on.Count == 0) return; double sum = on.Sum(s => s.H.Sum(h => h.Worth ?? 0)); purse.Children.Add(new TextBlock { Text = "Мой баланс: " + Crypto.Say(sum), FontSize = 18, Foreground = Brushes.White, Margin = new Thickness(8, 8, 0, 8) });
            var all = on.SelectMany(s => s.H.Select(h => new { H = h, S = s.M.Title })).OrderByDescending(x => x.H.Worth ?? -1).ToList(); if (all.Count == 0) { purse.Children.Add(new TextBlock { Text = "Монет на счетах нет", Foreground = Dim, Margin = new Thickness(8, 0, 0, 8) }); return; }
            var big = all.Where(x => x.H.Worth >= 1).Take(60).ToList(); foreach (var x in big) { var g = Line(110, 0, 110, 120); Put(g, 0, T(x.H.Coin, 16, Brushes.White)); Put(g, 1, T(Crypto.Much(x.H.Amount), 14, Brushes.White)); Put(g, 2, T(x.S, 13, Dim)); var v = T(Crypto.Say(x.H.Worth), 15, Brushes.White); v.HorizontalAlignment = HorizontalAlignment.Right; Put(g, 3, v); purse.Children.Add(Isles.Id(Card(g), x.S + " " + x.H.Coin)); }
            var small = all.Except(big).ToList(); if (small.Count > 0) purse.Children.Add(new TextBlock { Text = "Ещё мелочь и монеты без цены: " + string.Join(", ", small.Take(30).Select(x => x.H.Coin + " " + Crypto.Much(x.H.Amount))) + (small.Count > 30 ? "…" : ""), FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 8) }); purseAt.Refresh();
        }
    }
}
