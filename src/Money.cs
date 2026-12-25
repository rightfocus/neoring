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

    class MoneyWindow : NeoWindow
    {
        static readonly CultureInfo Ru = new CultureInfo("ru-RU"); static readonly Brush Plus = new SolidColorBrush(Hue.Rgb(0x3D, 0xFF, 0xB0)), Minus = new SolidColorBrush(Color.FromRgb(0xFF, 0x8F, 0xB8));
        readonly TextBlock total = new TextBlock { FontSize = 42, Foreground = Brushes.White }, month = new TextBlock { FontSize = 16, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, Width = 140 }, came = new TextBlock { FontSize = 18, Foreground = Plus }, gone = new TextBlock { FontSize = 18, Foreground = Minus }, status = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 6, 0, 0) };
        readonly TextBox sum = new TextBox { Width = 150, Height = 46, FontSize = 22, MaxLength = 24 }, note = new TextBox { Height = 46, FontSize = 16, MaxLength = 200, Margin = new Thickness(8, 0, 0, 0) };
        readonly ComboBox day = new ComboBox { Width = 130, Height = 46, Margin = new Thickness(8, 0, 0, 0) }, sign = new ComboBox { Width = 72, ToolTip = "Валюта" }; readonly CheckBox show = new CheckBox { Content = "Показывать сумму у кольца" };
        readonly StackPanel list = new StackPanel(), tops = new StackPanel { Width = 200, Margin = new Thickness(18, 0, 0, 0) }; readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; DateTime stamp = DateTime.MaxValue, shown; bool filling; List<Entry> all = new List<Entry>();
        static readonly string[] Signs = { "₴", "$", "€", "₽", "zł", "£", "₸", "Br" };

        static Button Mini(string glyph, string tip, Action a) { var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Width = 38, Height = 32, Padding = new Thickness(0), ToolTip = tip, Background = Brushes.Transparent }; System.Windows.Automation.AutomationProperties.SetName(b, tip); b.Click += delegate { a(); }; return b; }
        public MoneyWindow() : base("Сбережения", true)
        {
            Width = 820; Height = 620; MinWidth = 440; MinHeight = 420; shown = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1); System.Windows.Automation.AutomationProperties.SetName(sum, "Сумма"); System.Windows.Automation.AutomationProperties.SetName(note, "На что или откуда"); System.Windows.Automation.AutomationProperties.SetName(day, "День");
            var real = new Button { Content = "Указать, сколько есть", ToolTip = "Напишите в поле суммы, сколько денег у вас сейчас, и нажмите", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) }; real.Click += delegate { Real(); };
            var top = new WrapPanel(); top.Children.Add(total); top.Children.Add(real);
            var turn = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) }; turn.Children.Add(Mini("\uE76B", "Прошлый месяц", () => Page(-1))); turn.Children.Add(month); turn.Children.Add(Mini("\uE76C", "Следующий месяц", () => Page(1))); came.Margin = gone.Margin = new Thickness(18, 4, 0, 4); turn.Children.Add(came); turn.Children.Add(gone);
            for (int i = 0; i < 14; i++) { DateTime d = DateTime.Now.Date.AddDays(-i); day.Items.Add(new ComboBoxItem { Tag = d, Content = i == 0 ? "Сегодня" : i == 1 ? "Вчера" : d.ToString("d MMMM", Ru) }); } day.SelectedIndex = 0;
            var form = new DockPanel(); DockPanel.SetDock(sum, Dock.Left); DockPanel.SetDock(day, Dock.Right); form.Children.Add(sum); form.Children.Add(day); form.Children.Add(note);
            var caps = new DockPanel { Margin = new Thickness(8, 0, 0, 2) }; caps.Children.Add(new TextBlock { Text = "Сумма", Width = 166, FontSize = 13 }); caps.Children.Add(new TextBlock { Text = "На что или откуда", FontSize = 13 });
            var spent = new Button { Content = "− Расход", Height = 42, FontSize = 16, Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)) }; var got = new Button { Content = "+ Доход", Height = 42, FontSize = 16, Margin = new Thickness(8, 0, 0, 0), Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x12, 0x5C, 0x48)) }; spent.Click += delegate { Add("out"); }; got.Click += delegate { Add("in"); };
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; row.Children.Add(spent); row.Children.Add(got); sign.Margin = new Thickness(16, 0, 8, 0); row.Children.Add(sign); row.Children.Add(show);
            var head = new StackPanel(); foreach (UIElement e in new UIElement[] { top, turn, caps, form, row, status }) head.Children.Add(e);
            foreach (string s in Signs) sign.Items.Add(s); sign.SelectionChanged += delegate { if (!filling && sign.SelectedItem != null) { string s = (string)sign.SelectedItem; Do(l => { l.ForEach(x => { if (x.Live && x.Kind == "cur") x.Delete(); }); l.Add(new Entry("cur", 0, s, DateTime.Now)); }, "Валюта: " + s + ". Суммы не пересчитываются"); } };
            show.IsChecked = Config.Money; show.Click += delegate { Config.Money = show.IsChecked == true; try { Config.Save(); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; } App.RefreshRing(); };
            var body = new DockPanel(); DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(tops, Dock.Right); body.Children.Add(head); body.Children.Add(tops); body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Margin = new Thickness(0, 10, 0, 0) }); Body = body;
            foreach (TextBox t in new[] { sum, note }) t.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Add("out"); } };
            SizeChanged += delegate { tops.Visibility = ActualWidth < 700 ? Visibility.Collapsed : Visibility.Visible; };
            tick.Tick += delegate { if (IsVisible && MoneyStore.Stamp != stamp) Fill(); }; tick.Start(); Closed += delegate { tick.Stop(); }; Loaded += delegate { if (ShowActivated) sum.Focus(); }; Fill();
            if (status.Text.Length == 0) status.Text = all.Any(x => x.Live && x.Kind != "cur") ? "" : "Сначала напишите, сколько у вас сейчас денег, и нажмите «Указать, сколько есть». Дальше записывайте доходы и расходы.";
        }
        void Page(int n) { shown = shown.AddMonths(n); Fill(); }
        bool Do(Action<List<Entry>> f, string said) { try { MoneyStore.Change(f); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; return false; } Fill(); status.Text = said; App.RefreshRing(); return true; }
        long? Sum(bool zero) { long? v = MoneyStore.Parse(sum.Text); if (v == null || v == 0 && !zero) { status.Text = "Напишите сумму числом, например 85 или 1 200,50"; sum.Focus(); return null; } return v; }
        void Add(string kind)
        {
            long? v = Sum(false); if (v == null) return; string t = note.Text.Trim(); DateTime d = (DateTime)((ComboBoxItem)day.SelectedItem).Tag; if (day.SelectedIndex == 0) d = DateTime.Now.Date;
            shown = new DateTime(d.Year, d.Month, 1); if (Do(l => l.Add(new Entry(kind, v.Value, t, d)), (kind == "in" ? "Доход записан: " : "Расход записан: ") + MoneyStore.Say(v.Value, (string)sign.SelectedItem) + (t.Length > 0 ? ", " + t : ""))) { sum.Clear(); note.Clear(); sum.Focus(); }
        }
        void Real()
        {
            long? v = Sum(true); if (v == null) return;
            if (Do(l => { long d = v.Value - MoneyStore.Total(l); if (d != 0) l.Add(new Entry("fix", d, "", DateTime.Now)); }, "Записала: сейчас у вас " + MoneyStore.Say(v.Value, (string)sign.SelectedItem))) { sum.Clear(); sum.Focus(); }
        }
        void Fill()
        {
            try { stamp = MoneyStore.Stamp; all = MoneyStore.Load(); } catch (Exception ex) { status.Text = "Записи не прочитались: " + ex.Message; return; }
            string c = MoneyStore.Sign(all); filling = true; if (!sign.Items.Contains(c)) sign.Items.Add(c); sign.SelectedItem = c; filling = false; total.Text = MoneyStore.Say(MoneyStore.Total(all), c); string m = shown.ToString("MMMM yyyy", Ru); month.Text = char.ToUpper(m[0]) + m.Substring(1);
            var now = all.Where(x => x.Live && x.Kind != "cur" && x.Day.Value.Year == shown.Year && x.Day.Value.Month == shown.Month).OrderByDescending(x => x.Day).ThenByDescending(x => x.Changed).ToList();
            came.Text = "Доходы " + MoneyStore.Say(now.Where(x => x.Kind == "in").Sum(x => x.Cents), c); gone.Text = "Расходы " + MoneyStore.Say(now.Where(x => x.Kind == "out").Sum(x => x.Cents), c);
            list.Children.Clear(); DateTime? last = null;
            foreach (Entry r in now.Take(400))
            {
                Entry x = r; if (x.Day != last) { last = x.Day; int ago = (DateTime.Now.Date - x.Day.Value).Days; list.Children.Add(new TextBlock { Text = ago == 0 ? "Сегодня" : ago == 1 ? "Вчера" : x.Day.Value.ToString("d MMMM, dddd", Ru), FontSize = 13, Opacity = .75, Margin = new Thickness(8, 8, 0, 4) }); }
                var line = new DockPanel(); Button del = Mini("\uE74D", "Удалить запись", delegate { if (Confirm(this, "Удалить запись «" + Name1(x) + "», " + MoneyStore.Say(x.Cents, c) + "?", "Удалить")) Do(l => { Entry y = l.FirstOrDefault(q => q.Id == x.Id); if (y != null) y.Delete(); }, "Запись удалена"); }); DockPanel.SetDock(del, Dock.Right); line.Children.Add(del);
                var v = new TextBlock { Text = (x.Effect > 0 ? "+" : "") + MoneyStore.Say(x.Effect, c), FontSize = 17, Foreground = x.Kind == "fix" ? Cyan : x.Effect > 0 ? Plus : Minus, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) }; DockPanel.SetDock(v, Dock.Right); line.Children.Add(v);
                line.Children.Add(new TextBlock { Text = Name1(x), FontSize = 15, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }); list.Children.Add(new Border { Background = Calm, CornerRadius = Round, Padding = new Thickness(14, 4, 6, 4), Margin = new Thickness(0, 0, 0, 5), Child = line });
            }
            if (now.Count == 0) list.Children.Add(new TextBlock { Text = "В этом месяце записей нет", Margin = new Thickness(8, 8, 0, 0) }); else if (now.Count > 400) list.Children.Add(new TextBlock { Text = "Показаны последние 400 записей", Margin = new Thickness(8, 4, 0, 0) });
            tops.Children.Clear(); var g = now.Where(x => x.Kind == "out").GroupBy(x => Name1(x).ToLowerInvariant()).Select(x => new { Name = Name1(x.First()), Sum = x.Sum(y => y.Cents) }).OrderByDescending(x => x.Sum).Take(6).ToList(); if (g.Count == 0) return;
            tops.Children.Add(new TextBlock { Text = "Больше всего", FontSize = 13, Opacity = .75, Margin = new Thickness(0, 18, 0, 6) });
            foreach (var x in g) { tops.Children.Add(new TextBlock { Text = x.Name + " · " + MoneyStore.Say(x.Sum, c), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = x.Name }); tops.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Minus, Opacity = .8, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(6, 196.0 * x.Sum / g[0].Sum), Margin = new Thickness(0, 4, 0, 10) }); }
        }
        static string Name1(Entry x) { return x.Text.Length > 0 ? x.Text : x.Kind == "fix" ? "Уточнение суммы" : x.Kind == "in" ? "Доход" : "Расход"; }
    }
}
