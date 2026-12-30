// Сбережения, доходы и расходы. Записи общие с телефоном, лежат в Money.json рядом с программой.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    // kind: in — доход, out — расход, fix — поправка «сколько есть на самом деле», cur — знак валюты в text.
    // cents: сумма в копейках, у fix бывает меньше нуля. Незнакомые поля сохраняются как есть.
    class Entry
    {
        public readonly Dictionary<string, object> Raw;
        public Entry(Dictionary<string, object> raw) { Raw = raw; }
        public Entry(string kind, long cents, string text, DateTime day) { Raw = new Dictionary<string, object>(); Raw["id"] = Guid.NewGuid().ToString("N"); Raw["deleted"] = false; Set(kind, cents, text, day); }
        public void Set(string kind, long cents, string text, DateTime day) { Raw["kind"] = kind; Raw["cents"] = cents; Raw["text"] = text; Raw["day"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); Touch(); }
        string S(string k) { object o; return Raw.TryGetValue(k, out o) ? o as string ?? "" : ""; }
        long L(string k) { object o; try { return Raw.TryGetValue(k, out o) && o != null ? Convert.ToInt64(o, CultureInfo.InvariantCulture) : 0; } catch (Exception) { return 0; } }
        public string Id { get { return S("id"); } }
        public string Kind { get { return S("kind"); } }
        public string Text { get { return S("text"); } }
        public long Cents { get { return L("cents"); } }
        // Откуда запись, если её сделал не человек. Название приложения присылает телефон, у старых записей его нет.
        public string From { get { string a = Regex.Replace(S("app"), @"\s+", " ").Trim(); if (a.Length > 60) a = a.Substring(0, 60); return S("bank") == "mono" ? "Из выписки monobank" : S("bank") == "privat" ? "ПриватБанк, счёт ФОП" : S("source") != "pay" ? "" : a.Length > 0 ? "Из уведомления: " + a : "Из уведомления"; } }
        public long Changed { get { return L("changed"); } }
        public DateTime? Day { get { DateTime t; return DateTime.TryParseExact(S("day"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : (DateTime?)null; } }
        public bool Live { get { object o; return !(Raw.TryGetValue("deleted", out o) && o is bool && (bool)o) && (Kind == "cur" || Day.HasValue && Math.Abs(Cents) <= MoneyStore.Max && (Kind == "fix" || Cents > 0 && (Kind == "in" || Kind == "out"))); } }
        void Touch() { Raw["changed"] = Math.Max(Changed + 1, Reminder.Ms(DateTime.UtcNow)); }
        public void Delete() { Raw["deleted"] = true; Touch(); }
        public long Effect { get { return Kind == "in" || Kind == "fix" ? Cents : Kind == "out" ? -Cents : 0; } }
    }

    static class MoneyStore
    {
        public const long Max = 100000000000000; // триллион
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Money.json");
        public static DateTime Stamp { get { return File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue; } }
        static List<Entry> Read()
        {
            if (!File.Exists(FilePath)) return new List<Entry>();
            string s; using (var f = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) s = r.ReadToEnd();
            var l = new JavaScriptSerializer { MaxJsonLength = 1 << 27 }.Deserialize<List<Dictionary<string, object>>>(s); if (l == null) throw new InvalidDataException("файл пустой");
            return l.Where(x => x != null).Select(x => new Entry(x)).ToList();
        }
        // Записи одновременно добавляет телефон через NeoRingLink, поэтому каждый раз ждём очереди и берём свежие.
        static T Locked<T>(Func<T> f)
        {
            using (var m = new Mutex(false, @"Local\NeoRing.Money"))
            {
                bool got; try { got = m.WaitOne(3000); } catch (AbandonedMutexException) { got = true; }
                if (!got) throw new IOException("записи заняты, попробуйте ещё раз"); try { return f(); } finally { m.ReleaseMutex(); }
            }
        }
        public static List<Entry> Load() { return Locked(new Func<List<Entry>>(Read)); }
        public static void Change(Action<List<Entry>> edit)
        {
            Locked(delegate
            {
                var l = Read(); edit(l); long old = Reminder.Ms(DateTime.UtcNow.AddDays(-30)); l.RemoveAll(r => !r.Live && r.Changed < old);
                string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = 1 << 27 }.Serialize(l.Select(r => r.Raw).ToList()), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); return 0;
            });
        }
        // Начать учёт сначала. Прежние записи остаются копией рядом с программой, телефон узнаёт об удалении при следующей связи.
        public static string Restart(bool keep)
        {
            string copy = null; Change(l =>
            {
                long had = Total(l); if (File.Exists(FilePath)) { string b = Path.Combine(Path.GetDirectoryName(FilePath), "Money до очистки " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")); copy = b + ".json"; for (int i = 2; File.Exists(copy); i++) copy = b + " (" + i + ").json"; File.Copy(FilePath, copy); }
                foreach (Entry x in l) if (x.Live && x.Kind != "cur") x.Delete(); if (keep && had != 0) l.Add(new Entry("fix", had, "", DateTime.Now));
            }); return copy;
        }
        public static long Total(List<Entry> l) { return l.Where(x => x.Live).Sum(x => x.Effect); }
        public static string Sign(List<Entry> l) { Entry c = l.Where(x => x.Live && x.Kind == "cur" && x.Text.Length > 0).OrderByDescending(x => x.Changed).FirstOrDefault(); return c == null ? "₴" : c.Text; }
        public static string Say(long cents, string sign)
        {
            long a = Math.Abs(cents); string s = (a / 100).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '\u00A0') + (a % 100 > 0 ? "," + (a % 100).ToString("00") : ""); return (cents < 0 ? "−" : "") + s + "\u00A0" + sign;
        }
        // «1 200,50», «20 тыс», «85»: null, если это не сумма.
        public static long? Parse(string s)
        {
            var m = Regex.Match(s.Trim().ToLowerInvariant(), @"^([\d \u00A0]*\d)(?:[.,](\d{1,2}))?\s*(тыс\w*\.?|к|k)?\s*(₴|грн\.?|\$|€|₽|руб\.?|zł)?$"); if (!m.Success) return null;
            decimal v; if (!decimal.TryParse(Regex.Replace(m.Groups[1].Value, @"[ \u00A0]", "") + "." + (m.Groups[2].Success ? m.Groups[2].Value : "0"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)) return null;
            if (m.Groups[3].Success) v *= 1000; return v > Max / 100 ? (long?)null : (long)(v * 100);
        }
    }

    // Остатки monobank. В банк ходит только телефон, токен остаётся у него. Компьютер получает готовые суммы и хранит последние рядом с программой.
    // {at: мс, mode: 0 на картах, 1 на картах и в банках, 2 по записям; denied; cards: [{name, code, cents, limit}], jars: [{name, code, cents, goal}]}, cents у карты без кредитного лимита.
    class BankPurse
    {
        public class Part { public string Id = "", Name = ""; public int Code; public long Cents, Limit, Goal; public bool Jar, Biz; }
        public DateTime At; public int Mode; public bool Denied; public List<Part> Parts = new List<Part>();
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Bank.json"); static readonly object gate = new object();
        public static long Stamp { get { return (File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath).Ticks : 0) * 31 + Privat.Stamp.Ticks; } }
        static long L(Dictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) && o != null ? Convert.ToInt64(o, CultureInfo.InvariantCulture) : 0; }
        static BankPurse Parse(Dictionary<string, object> d)
        {
            var p = new BankPurse { At = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(L(d, "at")).ToLocalTime(), Mode = (int)L(d, "mode") }; object o; p.Denied = d.TryGetValue("denied", out o) && o is bool && (bool)o; if (p.Mode < 0 || p.Mode > 2 || L(d, "at") <= 0) throw new InvalidDataException("остатки непонятные");
            foreach (string k in new[] { "cards", "jars" }) { var l = d.TryGetValue(k, out o) ? o as System.Collections.IEnumerable : null; if (l == null) continue; foreach (object e in l) { var x = e as Dictionary<string, object>; if (x == null || p.Parts.Count >= 60) continue; string n = x.TryGetValue("name", out o) ? o as string ?? "" : ""; n = Regex.Replace(n, @"\s+", " ").Trim(); if (n.Length > 60) n = n.Substring(0, 60); var y = new Part { Name = n, Code = (int)L(x, "code"), Cents = L(x, "cents"), Limit = L(x, "limit"), Goal = L(x, "goal"), Jar = k == "jars" }; if (y.Cents > MoneyStore.Max || y.Cents < -MoneyStore.Max) throw new InvalidDataException("сумма слишком большая"); y.Id = (y.Jar ? "jar|" : "card|") + y.Code + "|" + n; int twin = p.Parts.Count(z => z.Id == y.Id || z.Id.StartsWith(y.Id + "|#")); if (twin > 0) y.Id += "|#" + twin; p.Parts.Add(y); } }
            if (p.Parts.Count == 0) throw new InvalidDataException("остатков нет"); return p;
        }
        // Пришло с телефона. off: банк там отключили, прежние остатки больше не показываем.
        public static void Take(Dictionary<string, object> d)
        {
            lock (gate)
            {
                object o; if (d.TryGetValue("off", out o) && o is bool && (bool)o) { if (File.Exists(FilePath)) File.Delete(FilePath); BankView.Forget(); return; }
                BankPurse p = Parse(d), was = Load(); if (was != null && was.At > p.At) return; // у телефона с отставшей связью остатки старше
                var keep = new Dictionary<string, object>(); foreach (string k in new[] { "at", "mode", "denied", "cards", "jars" }) if (d.ContainsKey(k)) keep[k] = d[k]; string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(keep), new UTF8Encoding(false)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
        }
        // null: телефон остатков не присылал.
        public static BankPurse Load() { try { return File.Exists(FilePath) ? Parse(new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(FilePath, Encoding.UTF8))) : null; } catch (Exception) { return null; } }
        // Какую сумму показывать, выбирают на телефоне: в обоих местах она одна.
        public static BankPurse Shown()
        {
            BankPurse p = Load(); if (p != null && p.Mode == 2) return null; var l = Privat.Parts(); if (l.Count == 0) return p; if (p == null) p = new BankPurse { At = Privat.Now.At, Alone = true }; p.Parts.AddRange(l); return p;
        }
        public bool Alone; // подключён только счёт ФОП, карт monobank нет
        public static string Sign(int c) { return c == 980 ? "₴" : c == 840 ? "$" : c == 978 ? "€" : c == 985 ? "zł" : c == 826 ? "£" : "?"; }
        // Считается выбранное. Если выбраны только карты в валюте, вместо нуля гривен видна она.
        public string Sum(bool every)
        {
            var s = Parts.Where(x => Counted(x) && (x.Cents != 0 || x.Jar || x.Biz)).GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.Sum(x => x.Cents)); string other = Other(s); long uah; bool has = s.TryGetValue(980, out uah);
            return !has && other.Length > 0 ? other : MoneyStore.Say(uah, "₴") + (every && other.Length > 0 ? " · " + other : "");
        }
        static string Other(Dictionary<int, long> s) { return string.Join(" · ", s.Where(x => x.Key != 980 && x.Value != 0).OrderBy(x => x.Key).Select(x => MoneyStore.Say(x.Value, Sign(x.Key)))); }
        // Деньги в валюте, которые выбраны, но в сумму гривен не входят.
        public string Beside { get { var l = Parts.Where(x => Counted(x) && (x.Cents != 0 || x.Jar || x.Biz)).ToList(); return l.Any(x => x.Code == 980) ? Other(l.GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.Sum(x => x.Cents))) : ""; } }
        // Пока человек не выбрал сам, считается так, как настроено на телефоне: карты или карты с банками.
        public bool Usual(Part x) { return !x.Jar || Mode == 1; }
        public bool Counted(Part x) { return !BankView.Out(x.Id) && (BankView.In(x.Id) || Usual(x)); }
        public string When { get { return (At.Date == DateTime.Now.Date ? "сегодня в " : At.Date == DateTime.Now.Date.AddDays(-1) ? "вчера в " : At.ToString("d MMMM в ", new CultureInfo("ru-RU"))) + At.ToString("HH:mm"); } }
        public string List { get { return string.Join("\n", Parts.Where(Counted).Select(x => (x.Jar ? "Банка «" + x.Name + "»: " : x.Name + ": ") + MoneyStore.Say(x.Cents, Sign(x.Code)) + (x.Jar && x.Goal > 0 ? " из " + MoneyStore.Say(x.Goal, Sign(x.Code)) : x.Limit > 0 ? ", кредитный лимит " + MoneyStore.Say(x.Limit, Sign(x.Code)) + " не считается" : ""))); } }
    }

    // Что из денег показывать и считать на этом компьютере. In: считать, Out: скрыть и не считать.
    static class BankView
    {
        static string FilePath { get { return Path.Combine(Path.GetDirectoryName(BankPurse.FilePath), "BankView.json"); } }
        static Dictionary<string, bool> all; static string from;
        static Dictionary<string, bool> All { get { if (all == null || from != FilePath) { from = FilePath; all = null; try { if (File.Exists(from)) all = new JavaScriptSerializer().Deserialize<Dictionary<string, bool>>(File.ReadAllText(from, Encoding.UTF8)); } catch (Exception) { } all = all ?? new Dictionary<string, bool>(); } return all; } }
        public static bool In(string id) { bool v; return All.TryGetValue(id, out v) && v; }
        public static bool Out(string id) { bool v; return All.TryGetValue(id, out v) && !v; }
        public static bool Any { get { return All.Count > 0; } }
        // null: как обычно.
        public static void Set(IEnumerable<KeyValuePair<string, bool?>> l)
        {
            var d = new Dictionary<string, bool>(All); foreach (var x in l) if (x.Value.HasValue) d[x.Key] = x.Value.Value; else d.Remove(x.Key);
            SongStore.Write(FilePath, new JavaScriptSerializer().Serialize(d)); all = d;
        }
        public static void Forget() { try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch (Exception) { } all = null; }
    }

    class MoneyWindow : NeoWindow
    {
        static readonly CultureInfo Ru = new CultureInfo("ru-RU"); static Brush Plus { get { return new SolidColorBrush(Hue.Rgb(0x3D, 0xFF, 0xB0)); } } static readonly Brush Minus = new SolidColorBrush(Color.FromRgb(0xFF, 0x8F, 0xB8));
        readonly TextBlock total = new TextBlock { FontSize = 42, Foreground = Brushes.White }, month = new TextBlock { FontSize = 16, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, Width = 140 }, came = new TextBlock { FontSize = 18, Foreground = Plus }, gone = new TextBlock { FontSize = 18, Foreground = Minus }, status = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 6, 0, 0) };
        readonly TextBox sum = new TextBox { Width = 150, Height = 46, FontSize = 22, MaxLength = 24 }, note = new TextBox { Height = 46, FontSize = 16, MaxLength = 200, Margin = new Thickness(8, 0, 0, 0) };
        readonly ComboBox day = new ComboBox { Width = 130, Height = 46, Margin = new Thickness(8, 0, 0, 0) }, sign = new ComboBox { Width = 72, ToolTip = "Валюта" }; readonly CheckBox show = new CheckBox { Content = "Показывать сумму у кольца" };
        readonly StackPanel list = new StackPanel(), tops = new StackPanel { Width = 200, Margin = new Thickness(18, 0, 0, 0) }; readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; DateTime stamp = DateTime.MaxValue, shown; long banked; bool filling; List<Entry> all = new List<Entry>();
        readonly TextBlock bank = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 4), Visibility = Visibility.Collapsed }; Button real;
        // С банком суммы приходят сами: карты, банки и траты сразу на виду, а ручной ввод открывается кнопкой.
        readonly WrapPanel purse = new WrapPanel(), foot = new WrapPanel(); readonly StackPanel manual = new StackPanel(); readonly Button hand = new Button { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) }; bool open, linked;
        void Hand() { manual.Visibility = !linked || open ? Visibility.Visible : Visibility.Collapsed; hand.Visibility = linked ? Visibility.Visible : Visibility.Collapsed; hand.Content = open ? "Вручную и настройки ▴" : "Вручную и настройки ▾"; real.Visibility = !linked || old != null && old.Kind == "fix" ? Visibility.Visible : Visibility.Collapsed; }
        void Tile(string id, string name, string value, string small, Brush color, double part)
        {
            var s = new StackPanel(); s.Children.Add(new TextBlock { Text = name, FontSize = 13, Opacity = .8, TextTrimming = TextTrimming.CharacterEllipsis }); s.Children.Add(new TextBlock { Text = value, FontSize = 19, Foreground = color, Margin = new Thickness(0, 1, 0, 0) });
            if (part >= 0) s.Children.Add(new Border { Height = 4, Width = Math.Max(4, 144 * Math.Min(1, part)), CornerRadius = new CornerRadius(2), Background = Plus, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 1) }); if (small.Length > 0) s.Children.Add(new TextBlock { Text = small, FontSize = 12, Opacity = .75, TextWrapping = TextWrapping.Wrap });
            Button eye = Mini("\uED1A", "Скрыть" + (id.StartsWith("spend|") ? "" : " и не считать"), delegate { Hide1(id, name); }); eye.HorizontalAlignment = HorizontalAlignment.Right; eye.VerticalAlignment = VerticalAlignment.Bottom; eye.Margin = new Thickness(0, 0, -10, -6); eye.Opacity = 0; var g = new Grid { Background = Brushes.Transparent }; g.Children.Add(s); g.Children.Add(eye);
            var b = new Border { Background = Calm, CornerRadius = Round, Padding = new Thickness(14, 7, 14, 8), Margin = new Thickness(0, 0, 8, 8), Width = 174, Child = g, ToolTip = name + "\nПотяните, чтобы переставить" }; Action<double> dim = v => eye.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(v, TimeSpan.FromMilliseconds(150))); b.MouseEnter += delegate { dim(1); }; b.MouseLeave += delegate { dim(0); };
            purse.Children.Add(Isles.Id(b, id));
        }
        // ---- что показывать и считать ----
        bool choosing; Isles tiles; const string Day1 = "spend|day", Week = "spend|week", Mean = "spend|mean", Past = "spend|past";
        bool View(string said, params KeyValuePair<string, bool?>[] l) { try { BankView.Set(l); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; return false; } Fill(); status.Text = said; App.RefreshRing(); return true; }
        static KeyValuePair<string, bool?> Set1(string id, bool? v) { return new KeyValuePair<string, bool?>(id, v); }
        void Hide1(string id, string name) { View("Скрыто: " + name + ". Вернуть можно кнопкой «Что показывать»", Set1(id, false)); }
        void Choose(BankPurse b, int empty)
        {
            foot.Children.Clear(); int away = b.Parts.Count(x => x.Cents != 0 || x.Jar || x.Biz ? BankView.Out(x.Id) : false) + new[] { Day1, Week, Mean, Past }.Count(BankView.Out);
            var what = new Button { Content = choosing ? "Что показывать ▴" : "Что показывать ▾", Margin = new Thickness(0, 0, 0, 8) }; what.Click += delegate { choosing = !choosing; Choose(b, empty); }; foot.Children.Add(what);
            string note1 = string.Join(" · ", new[] { away > 0 ? "Скрыто: " + away : "", empty > 0 ? "Пустых карт: " + empty : "" }.Where(x => x.Length > 0)); foot.Children.Add(new TextBlock { Text = note1, FontSize = 13, Opacity = .75, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 8) }); if (!choosing) return;
            var box = new StackPanel(); Action<string> title = s => box.Children.Add(new TextBlock { Text = s, FontSize = 13, Opacity = .75, Margin = new Thickness(0, box.Children.Count == 0 ? 0 : 10, 0, 4) }); var parts = b.Parts.Where(x => x.Cents != 0 || x.Jar || x.Biz).OrderBy(x => x.Jar).ToList();
            Action<Panel, string, bool, Action<bool>> tick1 = (to, s, on, go) => { var c = new CheckBox { Content = s, IsChecked = on, Margin = new Thickness(0, 3, 18, 3), MinWidth = 250 }; c.Click += delegate { go(c.IsChecked == true); }; to.Children.Add(c); };
            title("Отмеченное видно и входит в общую сумму"); foreach (var bank in parts.GroupBy(x => x.Biz).OrderBy(x => x.Key))
            {
                box.Children.Add(new TextBlock { Text = bank.Key ? "ПриватБанк" : "monobank", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(0, 6, 0, 2) }); var pick = new WrapPanel(); foreach (var q in bank) { var x = q; tick1(pick, Full1(x) + " · " + MoneyStore.Say(x.Cents, BankPurse.Sign(x.Code)), b.Counted(x), on => View("", Set1(x.Id, on && b.Usual(x) ? (bool?)null : on))); } box.Children.Add(pick);
            }
            var fast = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; Action<string, string, Func<BankPurse.Part, bool?>> quick = (s, said, f) => { var x = new Button { Content = s, Margin = new Thickness(0, 0, 8, 6) }; x.Click += delegate { View(said, b.Parts.Select(p => Set1(p.Id, f(p))).ToArray()); }; fast.Children.Add(x); };
            bool jars1 = parts.Any(x => x.Jar), cards1 = b.Parts.Any(x => !x.Jar && !x.Biz), biz1 = parts.Any(x => x.Biz); if ((jars1 ? 1 : 0) + (cards1 ? 1 : 0) + (biz1 ? 1 : 0) > 1) { if (cards1) quick("Только карты", "Считаю только карты", p => !p.Jar && !p.Biz); if (jars1) quick("Только накопления", "Считаю только банки-накопления monobank", p => p.Jar); if (biz1) quick("Только ФОП", "Считаю только счета ФОП", p => p.Biz); quick("Всё вместе", "Считаю всё вместе", p => true); } quick("Как было", "Всё снова так, как настроено на телефоне", p => null); box.Children.Add(fast);
            title("Траты"); var more = new WrapPanel(); foreach (var q in new[] { new[] { Day1, "Траты сегодня" }, new[] { Week, "Траты за 7 дней" }, new[] { Mean, "В среднем за день" }, new[] { Past, "К прошлому месяцу" } }) { string id = q[0]; tick1(more, q[1], !BankView.Out(id), on => View("", Set1(id, on ? (bool?)null : false))); } box.Children.Add(more);
            var plate = new Border { Background = Calm, CornerRadius = Round, Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 8, 8), Child = box }; foot.Children.Add(plate);
        }
        static string Full1(BankPurse.Part p) { return p.Jar ? "Банка «" + p.Name + "»" : p.Name; }
        void Pockets(BankPurse b, string c)
        {
            purse.Children.Clear(); foot.Children.Clear(); if (b == null) return; int empty = 0;
            foreach (var p in b.Parts.OrderBy(x => x.Biz ? 2 : x.Jar ? 1 : 0))
            {
                if (p.Cents == 0 && !p.Jar && !p.Biz) { empty++; continue; } if (BankView.Out(p.Id)) continue; string g = BankPurse.Sign(p.Code), low = (p.Biz ? "ПриватБанк" : "monobank") + (p.Jar && p.Goal > 0 ? "\n" + Math.Min(100, p.Cents * 100 / p.Goal) + "% из " + MoneyStore.Say(p.Goal, g) : !p.Biz && p.Cents < 0 ? "\nИз кредитного лимита" : "");
                Tile(p.Id, Full1(p), MoneyStore.Say(p.Cents, g), low + (b.Counted(p) ? "" : (low.Length > 0 ? "\n" : "") + "не в общей сумме"), p.Cents < 0 ? Minus : Brushes.White, p.Jar && p.Goal > 0 ? Math.Max(0, (double)p.Cents / p.Goal) : -1);
            }
            DateTime d = DateTime.Now.Date, first = new DateTime(d.Year, d.Month, 1), prev = first.AddMonths(-1), upto = prev.AddDays(Math.Min(d.Day, DateTime.DaysInMonth(prev.Year, prev.Month)) - 1);
            Func<DateTime, DateTime, long> sum = (from, to) => all.Where(x => x.Live && x.Kind == "out" && x.Day.Value >= from && x.Day.Value <= to).Sum(x => x.Cents); long month1 = sum(first, d), before = sum(prev, upto), diff = month1 - before; Action<string, string, string, string, Brush> spend = (id, name, value, low, color) => { if (!BankView.Out(id)) Tile(id, name, value, low, color, -1); };
            spend(Day1, "Траты сегодня", MoneyStore.Say(sum(d, d), c), "", Brushes.White); spend(Week, "Траты за 7 дней", MoneyStore.Say(sum(d.AddDays(-6), d), c), "", Brushes.White);
            spend(Mean, "В среднем за день", MoneyStore.Say(month1 / d.Day / 100 * 100, c), "с начала месяца", Brushes.White); if (before > 0) spend(Past, "К прошлому месяцу", (diff > 0 ? "+" : "") + MoneyStore.Say(diff / 100 * 100, c), diff > 0 ? "больше на эту дату" : diff < 0 ? "меньше на эту дату" : "столько же", diff > 0 ? Minus : Plus);
            if (tiles == null) { tiles = new Isles("MoneyWindow.tiles", purse, delegate { try { Isles.Save(new[] { tiles }); } catch (Exception ex) { status.Text = "Порядок не сохранился: " + ex.Message; } }, true) { Easy = true }; isles.Add(tiles); } else tiles.Refresh(); Choose(b, empty);
        }
        static string Which(BankPurse b)
        {
            if (!b.Parts.Any(x => BankView.In(x.Id) || BankView.Out(x.Id))) return b.Alone ? "На счёте ФОП в ПриватБанке" : (b.Parts.Any(x => x.Biz) ? b.Mode == 1 ? "На картах, в банках и на счёте ФОП" : "На картах и счёте ФОП" : b.Mode == 1 ? "На картах и в банках monobank" : "На картах monobank"); var l = b.Parts.Where(x => b.Counted(x) && (x.Cents != 0 || x.Jar || x.Biz)).ToList(); int cards = l.Count(x => !x.Jar && !x.Biz), jars = l.Count(x => x.Jar), biz = l.Count(x => x.Biz);
            return l.Count == 0 ? "Ничего не выбрано" : l.Count == 1 ? Full1(l[0]) : "Выбрано " + string.Join(", ", new[] { cards > 0 ? "карт: " + cards : "", jars > 0 ? "банок: " + jars : "", biz > 0 ? "счетов ФОП: " + biz : "" }.Where(x => x.Length > 0));
        }
        // ---- ПриватБанк, счёт ФОП: подключают на телефоне, здесь видно счета и последние операции ----
        readonly Button fop = new Button { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) }; readonly Border fopBox = new Border { Background = Calm, CornerRadius = Round, Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 4, 8, 10) }; bool fopOpen;
        static TextBlock Say1(string s, double size, double dim) { return new TextBlock { Text = s, FontSize = size, Opacity = dim, TextWrapping = TextWrapping.Wrap }; }
        void Fop()
        {
            Privat b = Privat.Now; fop.Visibility = b == null ? Visibility.Collapsed : Visibility.Visible; fop.Content = "ПриватБанк ФОП" + (b != null && b.Denied ? " !" : "") + (fopOpen ? " ▴" : " ▾"); fopBox.Visibility = fopOpen && b != null ? Visibility.Visible : Visibility.Collapsed; fopBox.Child = null; if (!fopOpen || b == null) return; var p = new StackPanel(); fopBox.Child = p;
            p.Children.Add(Say1("Обновлено " + (b.At.Date == DateTime.Now.Date ? "сегодня в " : b.At.ToString("d MMMM в ", Ru)) + b.At.ToString("HH:mm") + (b.Denied ? ". Банк просит новый токен, обновите его на телефоне" : ""), 13, .8)); foreach (PrivatAcc a in b.Accs) { var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0) }; var v = new TextBlock { Text = MoneyStore.Say(a.Cents, BankPurse.Sign(a.Code)), FontSize = 18, Foreground = Brushes.White }; DockPanel.SetDock(v, Dock.Right); line.Children.Add(v); line.Children.Add(Say1(a.Name, 15, 1)); p.Children.Add(line); }
            if (b.Ops.Count > 0) p.Children.Add(new TextBlock { Text = "Последние операции", FontSize = 13, Opacity = .75, Margin = new Thickness(0, 12, 0, 2) }); foreach (PrivatOp o in b.Ops.Take(12))
            {
                var line = new DockPanel { Margin = new Thickness(0, 5, 0, 0), ToolTip = o.Why.Length > 0 ? o.Why : null }; var v = new TextBlock { Text = (o.In ? "+" : "−") + MoneyStore.Say(o.Cents, Sign1(o.Cur)), FontSize = 15, Foreground = o.Own ? Brushes.White : o.In ? Plus : Minus, Margin = new Thickness(10, 0, 0, 0) }; DockPanel.SetDock(v, Dock.Right); line.Children.Add(v);
                line.Children.Add(new TextBlock { Text = o.At.ToString("d MMM", Ru) + " · " + (o.Own ? "Перевод себе" : o.Who.Length > 0 ? o.Who : o.Why), FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis }); p.Children.Add(line);
            }
        }
        static string Sign1(string cur) { return cur == "UAH" ? "₴" : cur == "USD" ? "$" : cur == "EUR" ? "€" : cur == "PLN" ? "zł" : cur == "GBP" ? "£" : cur; }
        static readonly string[] Signs = { "₴", "$", "€", "₽", "zł", "£", "₸", "Br" };

        // Правка записи: поля сверху заполняются ею, а кнопки сохраняют её же. old: что правим.
        Entry old; readonly Button spent = new Button { Height = 42, FontSize = 16, Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)) }, got = new Button { Height = 42, FontSize = 16, Margin = new Thickness(8, 0, 0, 0), Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x12, 0x5C, 0x48)) }, back = new Button { Content = "Отмена", Height = 42, Margin = new Thickness(8, 0, 0, 0) };
        void Fix(Entry x)
        {
            old = x; bool f = x != null, real = f && x.Kind == "fix"; spent.Content = f ? "Сохранить как расход" : "− Расход"; got.Content = f ? "Сохранить как доход" : "+ Доход"; spent.Visibility = got.Visibility = real ? Visibility.Collapsed : Visibility.Visible; back.Visibility = f ? Visibility.Visible : Visibility.Collapsed;
            if (f) open = true; else if (linked) open = false; if (hand != null && this.real != null) Hand();
            foreach (var i in day.Items.Cast<ComboBoxItem>().Where(q => (string)q.ToolTip == "old").ToList()) { if (day.SelectedItem == i) day.SelectedIndex = 0; day.Items.Remove(i); }
            if (!f) { sum.Clear(); note.Clear(); day.SelectedIndex = 0; day.IsEnabled = note.IsEnabled = true; return; }
            day.IsEnabled = note.IsEnabled = !real; long c = real ? MoneyStore.Total(all) : x.Cents; sum.Text = c < 0 ? "" : (c / 100m).ToString("0.##", Ru); note.Text = x.Text;
            var d = day.Items.Cast<ComboBoxItem>().FirstOrDefault(q => (DateTime)q.Tag == x.Day.Value); if (d == null) { d = new ComboBoxItem { Tag = x.Day.Value, Content = x.Day.Value.ToString("d MMMM", Ru), ToolTip = "old" }; day.Items.Add(d); } day.SelectedItem = d;
            status.Text = real ? "Впишите, сколько денег на самом деле, и нажмите «Указать, сколько есть»" : "Исправьте запись и нажмите «Сохранить»"; sum.Focus(); sum.SelectAll();
        }
        static Button Mini(string glyph, string tip, Action a) { var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Width = 38, Height = 32, Padding = new Thickness(0), ToolTip = tip, Background = Brushes.Transparent }; System.Windows.Automation.AutomationProperties.SetName(b, tip); b.Click += delegate { a(); }; return b; }
        public MoneyWindow() : base("Сбережения", true)
        {
            Width = 820; Height = 620; MinWidth = 440; MinHeight = 420; shown = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1); System.Windows.Automation.AutomationProperties.SetName(sum, "Сумма"); System.Windows.Automation.AutomationProperties.SetName(note, "На что или откуда"); System.Windows.Automation.AutomationProperties.SetName(day, "День");
            real = new Button { Content = "Указать, сколько есть", ToolTip = "Напишите в поле суммы, сколько денег у вас сейчас, и нажмите", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) }; real.Click += delegate { Real(); };
            var top = new WrapPanel(); top.Children.Add(total); top.Children.Add(real); top.Children.Add(hand); top.Children.Add(fop); fop.Click += delegate { fopOpen = !fopOpen; Fop(); }; hand.Click += delegate { bool o = !open; if (old != null) { Fix(null); status.Text = ""; } open = o; Hand(); if (open) sum.Focus(); };
            var turn = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) }; turn.Children.Add(Mini("\uE76B", "Прошлый месяц", () => Page(-1))); turn.Children.Add(month); turn.Children.Add(Mini("\uE76C", "Следующий месяц", () => Page(1))); came.Margin = gone.Margin = new Thickness(18, 4, 0, 4); turn.Children.Add(came); turn.Children.Add(gone);
            for (int i = 0; i < 14; i++) { DateTime d = DateTime.Now.Date.AddDays(-i); day.Items.Add(new ComboBoxItem { Tag = d, Content = i == 0 ? "Сегодня" : i == 1 ? "Вчера" : d.ToString("d MMMM", Ru) }); } day.SelectedIndex = 0;
            var form = new DockPanel(); DockPanel.SetDock(sum, Dock.Left); DockPanel.SetDock(day, Dock.Right); form.Children.Add(sum); form.Children.Add(day); form.Children.Add(note);
            var caps = new DockPanel { Margin = new Thickness(8, 0, 0, 2) }; caps.Children.Add(new TextBlock { Text = "Сумма", Width = 166, FontSize = 13 }); caps.Children.Add(new TextBlock { Text = "На что или откуда", FontSize = 13 });
            Fix(null); back.Click += delegate { Fix(null); status.Text = ""; }; spent.Click += delegate { Add("out"); }; got.Click += delegate { Add("in"); };
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; row.Children.Add(spent); row.Children.Add(got); row.Children.Add(back); sign.Margin = new Thickness(16, 0, 8, 0); row.Children.Add(sign); row.Children.Add(show); var anew = new Button { Content = "Начать сначала ▾", Height = 42, Margin = new Thickness(16, 0, 0, 0), ToolTip = "Убрать прежние записи и считать траты с нуля" }; anew.Click += delegate { Anew(anew); }; row.Children.Add(anew);
            var head = new StackPanel(); foreach (UIElement e in new UIElement[] { caps, form, row }) manual.Children.Add(e); foreach (UIElement e in new UIElement[] { top, bank, fopBox, purse, foot, manual, status, turn }) head.Children.Add(e);
            foreach (string s in Signs) sign.Items.Add(s); sign.SelectionChanged += delegate { if (!filling && sign.SelectedItem != null) { string s = (string)sign.SelectedItem; Do(l => { l.ForEach(x => { if (x.Live && x.Kind == "cur") x.Delete(); }); l.Add(new Entry("cur", 0, s, DateTime.Now)); }, "Валюта: " + s + ". Суммы не пересчитываются"); } };
            show.IsChecked = Config.Money; show.Click += delegate { Config.Money = show.IsChecked == true; try { Config.Save(); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; } App.RefreshRing(); };
            var rows = new DockPanel(); DockPanel.SetDock(tops, Dock.Right); rows.Children.Add(tops); rows.Children.Add(list); var body = new StackPanel(); body.Children.Add(head); body.Children.Add(rows); Body = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body }; // плитки и список крутятся вместе: иначе в невысоком окне траты не видны
            foreach (TextBox t in new[] { sum, note }) t.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; if (old != null && old.Kind == "fix") Real(); else Add(old != null ? old.Kind : "out"); } };
            SizeChanged += delegate { tops.Visibility = Plain(ActualWidth) < 700 ? Visibility.Collapsed : Visibility.Visible; };
            tick.Tick += delegate { if (IsVisible && (tiles == null || !tiles.Held) && (MoneyStore.Stamp != stamp || BankPurse.Stamp != banked || Food.Stamp != fed)) Fill(); }; tick.Start(); Closed += delegate { tick.Stop(); }; Loaded += delegate { if (ShowActivated && !linked) sum.Focus(); }; Fill();
            if (status.Text.Length == 0) status.Text = BankPurse.Shown() != null || all.Any(x => x.Live && x.Kind != "cur") ? "" : "Сначала напишите, сколько у вас сейчас денег, и нажмите «Указать, сколько есть». Дальше записывайте доходы и расходы.";
        }
        void Anew(Button at)
        {
            if (!all.Any(x => x.Live && x.Kind != "cur")) { status.Text = "Записей пока нет, убирать нечего"; return; }
            var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; long has = MoneyStore.Total(all); string now = MoneyStore.Say(has, MoneyStore.Sign(all));
            foreach (bool k in new[] { true, false }) { bool keep = k; var i = new MenuItem { Header = keep ? "Убрать записи, а сумму " + now + " оставить" : "Убрать всё, начать с нуля" }; i.Click += delegate { Wipe(keep, now); }; m.Items.Add(i); } m.IsOpen = true;
        }
        void Wipe(bool keep, string now)
        {
            int n = all.Count(x => x.Live && x.Kind != "cur"); if (!Confirm(this, "Убрать все записи о доходах и расходах, всего " + n + "? На телефоне они тоже исчезнут. " + (keep ? "Останется только сумма " + now + "." : "Сумма станет нулевой.") + " Копия прежних записей сохранится на компьютере.", "Убрать")) return;
            try { MoneyStore.Restart(keep); } catch (Exception ex) { status.Text = "Записи остались на месте: " + ex.Message; return; }
            Fix(null); shown = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1); Fill(); App.RefreshRing(); status.Text = "Готово, траты считаются сначала" + (keep ? "" : ". Напишите, сколько у вас сейчас денег, и нажмите «Указать, сколько есть»");
        }
        void Page(int n) { shown = shown.AddMonths(n); Fill(); }
        bool Do(Action<List<Entry>> f, string said) { try { MoneyStore.Change(f); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; return false; } Fill(); status.Text = said; App.RefreshRing(); return true; }
        long? Sum(bool zero) { long? v = MoneyStore.Parse(sum.Text); if (v == null || v == 0 && !zero) { status.Text = "Напишите сумму числом, например 85 или 1 200,50"; sum.Focus(); return null; } return v; }
        void Add(string kind)
        {
            long? v = Sum(false); if (v == null) return; string t = note.Text.Trim(); DateTime d = (DateTime)((ComboBoxItem)day.SelectedItem).Tag; if (day.SelectedIndex == 0) d = DateTime.Now.Date;
            if (old != null)
            {
                string id = old.Id; bool was = false; shown = new DateTime(d.Year, d.Month, 1);
                if (Do(l => { Entry y = l.FirstOrDefault(q => q.Id == id && q.Live); if (y != null) { was = true; y.Set(kind, v.Value, t, d); } }, "")) { Fix(null); status.Text = was ? "Запись исправлена" : "Этой записи уже нет: её удалили на телефоне"; }
                return;
            }
            shown = new DateTime(d.Year, d.Month, 1); if (Do(l => l.Add(new Entry(kind, v.Value, t, d)), (kind == "in" ? "Доход записан: " : "Расход записан: ") + MoneyStore.Say(v.Value, (string)sign.SelectedItem) + (t.Length > 0 ? ", " + t : ""))) { sum.Clear(); note.Clear(); sum.Focus(); }
        }
        void Real()
        {
            long? v = Sum(true); if (v == null) return;
            if (old != null && old.Kind == "fix")
            {
                string id = old.Id; if (Do(l => { Entry y = l.FirstOrDefault(q => q.Id == id && q.Live); if (y != null) y.Set("fix", v.Value - (MoneyStore.Total(l) - y.Cents), y.Text, y.Day.Value); }, "")) { Fix(null); status.Text = "Сумма исправлена"; } return;
            }
            if (old != null) Fix(null);
            if (Do(l => { long d = v.Value - MoneyStore.Total(l); if (d != 0) l.Add(new Entry("fix", d, "", DateTime.Now)); }, "Записала: сейчас у вас " + MoneyStore.Say(v.Value, (string)sign.SelectedItem))) { sum.Clear(); sum.Focus(); }
        }
        // Заказ «Глово» под своей оплатой: только посмотреть, на суммы он не влияет.
        DateTime fed; readonly HashSet<string> seen = new HashSet<string>();
        UIElement Order(Entry x, Buy b)
        {
            var p = new StackPanel { Margin = new Thickness(0, 2, 0, 4) }; var goods = new StackPanel { Margin = new Thickness(0, 6, 8, 4), Visibility = seen.Contains(x.Id) ? Visibility.Visible : Visibility.Collapsed };
            Func<string> cap = () => (b.Near ? "Похоже на заказ " : "Заказ ") + b.Shop + (b.Items.Count > 0 ? ", строк: " + b.Items.Count : "") + (goods.Visibility == Visibility.Visible ? " ▴" : " ▾"); var go = new Button { Content = cap(), Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Что было в заказе" };
            go.Click += delegate { bool on = seen.Add(x.Id); if (!on) seen.Remove(x.Id); goods.Visibility = on ? Visibility.Visible : Visibility.Collapsed; go.Content = cap(); }; p.Children.Add(go);
            Action<string, string, double> line = (s, v, dim) => { var g = new DockPanel { Margin = new Thickness(2, 2, 0, 2), Opacity = dim }; var t = new TextBlock { Text = v, FontSize = 13, Foreground = Brushes.White, Margin = new Thickness(12, 0, 0, 0) }; DockPanel.SetDock(t, Dock.Right); g.Children.Add(t); g.Children.Add(new TextBlock { Text = s, FontSize = 13, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }); goods.Children.Add(g); };
            foreach (FoodItem i in b.Items) line(i.Name + (i.Count.Length > 0 ? " × " + i.Count : ""), i.Cents == 0 ? "" : Food.Num(i.Cents), 1); if (b.Items.Count == 0) line("Товары в этом заказе не записаны", "", .75); line("Всего в заказе от " + b.Day.ToString("d MMMM", Ru), Food.Num(b.Cents) + " ₴", .75);
            var full = new Button { Content = "Открыть в «Глово»", Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) }; full.Click += delegate { App.ShowFood(b.File); }; goods.Children.Add(full); p.Children.Add(goods); return p;
        }
        void Fill()
        {
            try { stamp = MoneyStore.Stamp; all = MoneyStore.Load(); } catch (Exception ex) { status.Text = "Записи не прочитались: " + ex.Message; return; }
            string c = MoneyStore.Sign(all); filling = true; if (!sign.Items.Contains(c)) sign.Items.Add(c); sign.SelectedItem = c; filling = false; banked = BankPurse.Stamp; fed = Food.Stamp; BankPurse b = BankPurse.Shown(); string own = MoneyStore.Say(MoneyStore.Total(all), c);
            // Подключён банк: сверху настоящий остаток, а итог записей рядом, чтобы было видно, откуда какая цифра.
            linked = b != null; Hand(); Fop(); Pockets(b, c); total.Text = b == null ? own : b.Sum(false); total.ToolTip = b == null ? null : b.List + "\nПо записям: " + own; bank.Visibility = b == null ? Visibility.Collapsed : Visibility.Visible; if (b != null) bank.Text = Which(b) + ", " + b.When + (b.Beside.Length > 0 ? ", ещё " + b.Beside : "") + (b.Denied ? ". Банк просит новый токен, обновите его на телефоне" : "");
            string m = shown.ToString("MMMM yyyy", Ru); month.Text = char.ToUpper(m[0]) + m.Substring(1);
            var now = all.Where(x => x.Live && x.Kind != "cur" && x.Day.Value.Year == shown.Year && x.Day.Value.Month == shown.Month).OrderByDescending(x => x.Day).ThenByDescending(x => x.Changed).ToList();
            came.Text = "Доходы " + MoneyStore.Say(now.Where(x => x.Kind == "in").Sum(x => x.Cents), c); gone.Text = "Расходы " + MoneyStore.Say(now.Where(x => x.Kind == "out").Sum(x => x.Cents), c);
            list.Children.Clear(); DateTime? last = null; var orders = new Dictionary<string, Buy>(); try { foreach (Buy o in Food.Load()) if (o.Pay.Length > 0) orders[o.Pay] = o; } catch (Exception) { } // без «Глово» деньги видны как обычно
            foreach (Entry r in now.Take(400))
            {
                Entry x = r; if (x.Day != last) { last = x.Day; int ago = (DateTime.Now.Date - x.Day.Value).Days; list.Children.Add(new TextBlock { Text = ago == 0 ? "Сегодня" : ago == 1 ? "Вчера" : x.Day.Value.ToString("d MMMM, dddd", Ru), FontSize = 13, Opacity = .75, Margin = new Thickness(8, 8, 0, 4) }); }
                var line = new DockPanel(); Button del = Mini("\uE74D", "Удалить запись", delegate { if (Confirm(this, "Удалить запись «" + Name1(x) + "», " + MoneyStore.Say(x.Cents, c) + "?", "Удалить") && Do(l => { Entry y = l.FirstOrDefault(q => q.Id == x.Id); if (y != null) y.Delete(); }, "Запись удалена")) if (old != null && old.Id == x.Id) { Fix(null); status.Text = "Запись удалена"; } }); DockPanel.SetDock(del, Dock.Right); line.Children.Add(del); Button fix = Mini("\uE70F", "Изменить запись", delegate { Fix(x); }); DockPanel.SetDock(fix, Dock.Right); line.Children.Add(fix);
                var v = new TextBlock { Text = (x.Effect > 0 ? "+" : "") + MoneyStore.Say(x.Effect, c), FontSize = 17, Foreground = x.Kind == "fix" ? Cyan : x.Effect > 0 ? Plus : Minus, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) }; DockPanel.SetDock(v, Dock.Right); line.Children.Add(v);
                var what = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; what.Children.Add(new TextBlock { Text = Name1(x), FontSize = 15, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }); if (x.From.Length > 0) what.Children.Add(new TextBlock { Text = x.From, FontSize = 12, Opacity = .75, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 2) }); line.Children.Add(what); Buy order; UIElement whole = line; if (orders.TryGetValue(x.Id, out order)) { var two = new StackPanel(); two.Children.Add(line); two.Children.Add(Order(x, order)); whole = two; } list.Children.Add(new Border { Background = Calm, CornerRadius = Round, Padding = new Thickness(14, 4, 6, 4), Margin = new Thickness(0, 0, 0, 5), Child = whole });
            }
            if (now.Count == 0) list.Children.Add(new TextBlock { Text = "В этом месяце записей нет", Margin = new Thickness(8, 8, 0, 0) }); else if (now.Count > 400) list.Children.Add(new TextBlock { Text = "Показаны последние 400 записей", Margin = new Thickness(8, 4, 0, 0) });
            tops.Children.Clear(); var g = now.Where(x => x.Kind == "out").GroupBy(x => Name1(x).ToLowerInvariant()).Select(x => new { Name = Name1(x.First()), Sum = x.Sum(y => y.Cents) }).OrderByDescending(x => x.Sum).Take(6).ToList(); if (g.Count == 0) return;
            tops.Children.Add(new TextBlock { Text = "Больше всего", FontSize = 13, Opacity = .75, Margin = new Thickness(0, 18, 0, 6) });
            foreach (var x in g) { tops.Children.Add(new TextBlock { Text = x.Name + " · " + MoneyStore.Say(x.Sum, c), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = x.Name }); tops.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Minus, Opacity = .8, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(6, 196.0 * x.Sum / g[0].Sum), Margin = new Thickness(0, 4, 0, 10) }); }
        }
        static string Name1(Entry x) { return x.Text.Length > 0 ? x.Text : x.Kind == "fix" ? "Уточнение суммы" : x.Kind == "in" ? "Доход" : "Расход"; }
    }
}
