// Окно криптовалют слушается слов: просьба уходит в выбранную сессию Claude или Grok, а та отвечает списком действий.
// Сессия меняет только вид окна: монету, биржу, срок, линии и метки. Ключей, баланса и сделок здесь нет.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    // Что сейчас на графике. Собирается в окне, уходит в сессию вместе с просьбой.
    class RateScene { public string Coin, Market, Span; public List<string> Coins, Markets; public double Gap; public DateTime From, Till, A, B; public List<RateLine> Lines; public List<RateShape> Shapes; public List<RateMark> Marks; }
    class RateDo { public string Act = "", Text = ""; public double P1, P2; public DateTime T1, T2; }

    static class CryptoAi
    {
        const string Clock = "yyyy-MM-dd HH:mm"; public const int Most = 30; static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 4000000 };
        public static int Patience = 240; // сколько секунд ждать ответа
        const string Rules = "Это просьба из окна «Криптовалюты» программы NeoRing. Ты управляешь видом этого окна. Файлы не читай и не меняй, команды не запускай: всё нужное ниже. Ответь одним объектом JSON без пояснений вокруг: {\"n\":\"{N}\",\"say\":\"коротко по-русски и безлично (сделано, проведено), что сделано, или ответ на вопрос\",\"do\":[действия]}. Действия выполняются по порядку:\n"
            + "{\"act\":\"coin\",\"text\":\"BTC\"} показать монету из списка coins\n{\"act\":\"add\",\"text\":\"SOL\"} добавить монету в список и показать\n{\"act\":\"market\",\"text\":\"binance|htx|both\"}\n{\"act\":\"span\",\"text\":\"hour|day|week|month|year\"}\n{\"act\":\"gap\",\"p1\":0.1} считать разницу бирж от стольких процентов: 0.05, 0.1 или 0.3\n"
            + "{\"act\":\"zoom\",\"t1\":\"2026-01-05 10:00\",\"t2\":\"2026-01-05 14:00\"} приблизить этот отрезок\n{\"act\":\"whole\"} показать весь срок\n{\"act\":\"level\",\"p1\":95000} линия на уровне цены\n{\"act\":\"line\",\"t1\":\"…\",\"p1\":1,\"t2\":\"…\",\"p2\":2} линия между двумя точками\n{\"act\":\"erase\"} стереть линии этой монеты\n{\"act\":\"mark\",\"text\":\"пометка\"} сохранить метку с текущим курсом\n"
            + "Цены и время бери только из данных. После смены монеты, биржи или срока новых цен ты не видишь: линии по ним не проводи, а скажи повторить просьбу. Советов покупать или продавать не давай, прогнозов не обещай. Сделок, переводов и ключей здесь нет: если просят о них, ответь в say, что окно этого не умеет. Если просьба непонятна, do оставь пустым и задай вопрос в say.";

        static string N(double v) { return v.ToString("0.##########", CultureInfo.InvariantCulture); }
        public static string Ask(string wish, RateScene s, string n)
        {
            var lines = s.Lines.Select(l => new { market = l.Title, points = Thin(l.P, 90).Select(p => p.At.ToString(Clock) + " " + N(p.Price)).ToList() }).ToList();
            return Rules.Replace("{N}", n) + "\n\nСейчас в окне: " + Json.Serialize(new { coin = s.Coin, coins = s.Coins, market = s.Market, markets = s.Markets, span = s.Span, gap = s.Gap, now = DateTime.Now.ToString(Clock), from = s.From.ToString(Clock), till = s.Till.ToString(Clock), seen = new[] { s.A.ToString(Clock), s.B.ToString(Clock) }, charts = lines, drawn = s.Shapes.Select(x => x.Kind == "level" ? "level " + N(x.P1) : "line " + Rates.Local(x.At1).ToString(Clock) + " " + N(x.P1) + " - " + Rates.Local(x.At2).ToString(Clock) + " " + N(x.P2)).ToList(), marks = s.Marks.OrderByDescending(m => m.At).Take(20).Select(m => Rates.Local(m.At).ToString(Clock) + " " + N(m.Price) + " " + m.Market).ToList() }) + "\n\nПросьба: " + wish.Trim();
        }
        // Точек много, а края и крайние цены важны: из каждого куска берём самую низкую и самую высокую.
        static List<RatePoint> Thin(List<RatePoint> l, int most)
        {
            if (l.Count <= most) return l; var got = new HashSet<RatePoint> { l[0], l[l.Count - 1] }; int k = most / 2; for (int i = 0; i < k; i++) { var part = l.Skip(i * l.Count / k).Take((i + 1) * l.Count / k - i * l.Count / k).OrderBy(p => p.Price).ToList(); if (part.Count == 0) continue; got.Add(part[0]); got.Add(part[part.Count - 1]); } return got.OrderBy(p => p.At).ToList();
        }
        // null: в тексте нет ответа на эту просьбу. Незнакомые действия и негодные числа пропускаются.
        public static List<RateDo> Read(string text, string n, out string say)
        {
            say = ""; if (text == null) return null; int a = text.IndexOf('{'), b = text.LastIndexOf('}'); if (a < 0 || b <= a) return null; Dictionary<string, object> d; try { d = Json.Deserialize<Dictionary<string, object>>(text.Substring(a, b - a + 1)); } catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; }
            object v; if (d == null || !d.TryGetValue("n", out v) || !(v is string) || (string)v != n) return null; if (d.TryGetValue("say", out v) && v is string) say = ((string)v).Trim(); if (say.Length > 600) say = say.Substring(0, 600) + "…"; var res = new List<RateDo>(); object list; if (!d.TryGetValue("do", out list) || !(list is System.Collections.IEnumerable) || list is string) return res;
            foreach (object o in (System.Collections.IEnumerable)list)
            {
                var q = o as Dictionary<string, object>; if (q == null || res.Count >= Most) continue; Func<string, string> str = k => q.TryGetValue(k, out v) && v is string ? ((string)v).Trim() : ""; Func<string, double> num = k => { double x; return q.TryGetValue(k, out v) && v != null && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x) && !double.IsNaN(x) && !double.IsInfinity(x) ? x : 0; }; Func<string, DateTime> when = k => { DateTime t; return DateTime.TryParseExact(str(k), new[] { Clock, "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t.Year > 2000 && t.Year < 2200 ? t : DateTime.MinValue; };
                var x1 = new RateDo { Act = str("act"), Text = str("text"), P1 = num("p1"), P2 = num("p2"), T1 = when("t1"), T2 = when("t2") }; bool fine = false;
                switch (x1.Act) { case "coin": case "add": fine = Crypto.Clean(x1.Text) != null; break; case "market": fine = new[] { "binance", "htx", "both" }.Contains(x1.Text); break; case "span": fine = Rates.Spans.Any(s => s.Id == x1.Text); break; case "gap": fine = Gaps.Limits.Contains(x1.P1); break; case "zoom": fine = x1.T1 > DateTime.MinValue && x1.T2 > x1.T1; break; case "whole": case "erase": case "mark": fine = true; break; case "level": fine = x1.P1 > 0; break; case "line": fine = x1.P1 > 0 && x1.P2 > 0 && x1.T1 > DateTime.MinValue && x1.T2 > DateTime.MinValue && x1.T1 != x1.T2; break; }
                if (fine) { if (x1.Text.Length > 200) x1.Text = x1.Text.Substring(0, 200); res.Add(x1); }
            }
            return res;
        }
        // Отправляет просьбу в сессию и ждёт ответа именно на неё. Пустая session: начать новую, её номер вернётся в made.
        public static List<RateDo> Run(string kit, string session, string ask, string n, Func<bool> stop, Action<string> made, out string say)
        {
            Kit k = Kit.All.First(x => x.Key == kit); string mode = k.Modes.Any(m => m[0] == "look") ? "look" : k.Modes[0][0]; string id = session;
            if (id.Length == 0) { id = k.New(k.Project("Криптовалюты"), ask, mode, "", ""); made(id); } else { var got = Hand.Auto(kit, id, true, ask, mode); if (!got.Ok) throw new InvalidOperationException("Не передалось: " + got.Why); }
            DateTime end = DateTime.Now.AddSeconds(Patience); int idle = 0; say = "";
            while (DateTime.Now < end)
            {
                Thread.Sleep(700); if (stop()) return null; List<GrokLine> l = null; try { l = k.Talk(id); } catch (System.IO.IOException) { } if (l != null) foreach (GrokLine x in Enumerable.Reverse(l).Take(30)) if (x.Who == "grok") { var r = Read(x.Text, n, out say); if (r != null) return r; }
                bool busy; string step, q, bad, m1; k.Now(id, out busy, out step, out q, out bad, out m1); if (!busy && !string.IsNullOrEmpty(bad)) throw new InvalidOperationException(bad); if (!string.IsNullOrEmpty(q)) throw new InvalidOperationException("Сессия просит разрешение: ответьте ей в окне сессий и повторите просьбу"); idle = busy ? 0 : idle + 1;
                if (idle > 40 && session.Length == 0) throw new InvalidOperationException("Сессия закончила, но ответила непонятно. Попробуйте сказать иначе");
            }
            throw new InvalidOperationException("Ответа пока нет. Возможно, сессия занята другой работой");
        }
    }

    // Строка с просьбой над графиком: кто выполняет, в какой сессии и что сделать.
    class CryptoAsk : StackPanel
    {
        class Pick { public string Kit, Id, Name; public override string ToString() { return Name; } }
        readonly ComboBox who = new ComboBox { Width = 110, Height = 34, ToolTip = "Кто выполняет" }, where = new ComboBox { Width = 260, Height = 34, Margin = new Thickness(8, 0, 0, 0), ToolTip = "В какую сессию отправить" }; readonly TextBox wish = new TextBox { Height = 36, MaxLength = 2000 }; readonly Button go = new Button { Content = "Сделать", Height = 36, Margin = new Thickness(8, 0, 0, 0), Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)) };
        readonly TextBlock said = new TextBlock { FontSize = 14, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed }; bool filling, busy; volatile bool stopped; public Func<RateScene> Scene; public Func<RateDo, string> Do; public Action Keep; public bool Gone { set { if (value) stopped = true; } }
        string Who { get { return who.SelectedIndex == 1 ? "grok" : "claude"; } }
        public CryptoAsk()
        {
            Margin = new Thickness(0, 0, 0, 12); who.Items.Add("Claude"); who.Items.Add("Grok"); foreach (var x in new[] { new KeyValuePair<FrameworkElement, string>(who, "Кто выполняет просьбу"), new KeyValuePair<FrameworkElement, string>(where, "Сессия"), new KeyValuePair<FrameworkElement, string>(wish, "Просьба к окну криптовалют") }) AutomationProperties.SetName(x.Key, x.Value);
            var top = new WrapPanel(); top.Children.Add(who); top.Children.Add(where); var empty = new TextBlock { Text = "Например: покажи BTC за неделю и проведи уровень по минимуму", Foreground = Brushes.White, Opacity = .5 }; var box = new Grid(); box.Children.Add(wish); box.Children.Add(empty); Hint.Follow(empty, wish);
            var line = new DockPanel { Margin = new Thickness(0, 8, 0, 0) }; DockPanel.SetDock(go, Dock.Right); line.Children.Add(go); line.Children.Add(box); foreach (UIElement e in new UIElement[] { top, line, said }) Children.Add(e);
            who.SelectionChanged += delegate { if (filling) return; Crypto.Set.Ai = Who; Keep(); Sessions(); }; where.SelectionChanged += delegate { var p = where.SelectedItem as Pick; if (filling || p == null) return; Put(p.Id); Keep(); }; where.DropDownOpened += delegate { if (!busy) Sessions(); };
            go.Click += delegate { if (busy) { stopped = true; Say("Больше не жду. Сессия может ещё договорить, но окно не изменится"); return; } Go(); }; wish.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter && !busy) { e.Handled = true; Go(); } }; Loaded += delegate { filling = true; who.SelectedIndex = Crypto.Set.Ai == "grok" ? 1 : 0; filling = false; Sessions(); };
        }
        void Say(string s) { said.Text = s; said.Visibility = s.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
        static string Kept(string kit) { return (kit == "grok" ? Crypto.Set.GrokSession : Crypto.Set.ClaudeSession) ?? ""; }
        static void Put(string id, string kit) { if (kit == "grok") Crypto.Set.GrokSession = id; else Crypto.Set.ClaudeSession = id; }
        void Put(string id) { Put(id, Who); }
        async void Sessions()
        {
            string kit = Who; List<Pick> l; try { l = await Task.Run(() => Kit.All.First(x => x.Key == kit).Shown().Where(s => !s.Cloud).OrderByDescending(s => s.At).Take(60).Select(s => new Pick { Kit = kit, Id = s.Id, Name = s.Title }).ToList()); } catch (Exception ex) { Say("Список сессий не открылся: " + ex.Message); l = new List<Pick>(); }
            if (kit != Who || busy) return; filling = true; string kept = Kept(kit); where.Items.Clear(); where.Items.Add(new Pick { Kit = kit, Id = "", Name = "Новая сессия" }); foreach (Pick p in l) where.Items.Add(p); int at = where.Items.Cast<Pick>().ToList().FindIndex(p => p.Id == kept); where.SelectedIndex = Math.Max(0, at); filling = false;
        }
        async void Go()
        {
            string text = wish.Text.Trim(); if (text.Length == 0) { Say("Напишите, что сделать с графиком"); wish.Focus(); return; } var p = where.SelectedItem as Pick; string kit = Who, id = p == null ? "" : p.Id, n = Guid.NewGuid().ToString("N").Substring(0, 12), say = "", bad = null; List<RateDo> l = null; string ask; try { ask = CryptoAi.Ask(text, Scene(), n); } catch (Exception ex) { Say(ex.Message); return; }
            busy = true; stopped = false; go.Content = "Не ждать"; who.IsEnabled = where.IsEnabled = false; Say("Передала в " + (kit == "grok" ? "Grok" : "Claude") + ", жду ответ…"); Action<string> made = s => Dispatcher.BeginInvoke(new Action(delegate { Put(s, kit); Keep(); }));
            try { await Task.Run(delegate { l = CryptoAi.Run(kit, id, ask, n, () => stopped, made, out say); }); } catch (Exception ex) { bad = ex.Message; }
            busy = false; go.Content = "Сделать"; who.IsEnabled = where.IsEnabled = true; if (id.Length == 0) Sessions(); if (stopped) return; if (bad != null) { Say(bad); return; }
            var no = new List<string>(); foreach (RateDo d in l) { string why; try { why = Do(d); } catch (Exception ex) { why = ex.Message; } if (!string.IsNullOrEmpty(why)) no.Add(why); } wish.Clear(); Say((say.Length > 0 ? say : l.Count > 0 ? "Готово" : "Ответ пустой") + (no.Count > 0 ? "\nНе вышло: " + string.Join("; ", no.Distinct()) : ""));
        }
    }
}
