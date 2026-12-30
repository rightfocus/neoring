// Напоминания: «завтра в 9 позвонить маме». Список общий с телефоном, лежит в Reminders.json рядом с программой.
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
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    // Время местное, без часового пояса. Поля, которых эта версия не знает, сохраняются как есть.
    class Reminder
    {
        const string Form = "yyyy-MM-ddTHH:mm";
        public readonly Dictionary<string, object> Raw;
        public Reminder(Dictionary<string, object> raw) { Raw = raw; }
        public Reminder(string text, DateTime at, string repeat) { Raw = new Dictionary<string, object>(); Raw["id"] = Guid.NewGuid().ToString("N"); Raw["snooze"] = ""; Raw["done"] = Raw["deleted"] = false; Set(text, at, repeat); }
        public void Set(string text, DateTime at, string repeat) { Raw["text"] = text; Raw["at"] = Out(at); Raw["repeat"] = repeat; Raw["snooze"] = ""; Raw["done"] = false; if (repeat == "month") Raw["dom"] = at.Day; else Raw.Remove("dom"); Touch(); }
        string S(string k) { object o; return Raw.TryGetValue(k, out o) ? o as string ?? "" : ""; }
        bool B(string k) { object o; return Raw.TryGetValue(k, out o) && o is bool && (bool)o; }
        static string Out(DateTime t) { return t.ToString(Form, CultureInfo.InvariantCulture); }
        static DateTime? In(string s) { DateTime t; return DateTime.TryParseExact(s, Form, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : (DateTime?)null; }
        public string Id { get { return S("id"); } }
        public string Text { get { return S("text"); } }
        public string Repeat { get { return S("repeat"); } }
        public DateTime? At { get { return In(S("at")); } }
        public DateTime? When { get { return In(S("snooze")) ?? At; } }
        public bool Live { get { return !B("done") && !B("deleted") && When.HasValue; } }
        public long Changed { get { object o; try { return Raw.TryGetValue("changed", out o) ? Convert.ToInt64(o) : 0; } catch (Exception) { return 0; } } }
        void Touch() { Raw["changed"] = Math.Max(Changed + 1, Ms(DateTime.UtcNow)); }
        public static long Ms(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
        public void Delete() { Raw["deleted"] = true; Touch(); }
        public void Later(DateTime t) { Raw["snooze"] = Out(t); Touch(); }
        public void Done(DateTime now)
        {
            if (Repeat.Length == 0 || !At.HasValue) Raw["done"] = true;
            else { object o; int dom = 0; if (Raw.TryGetValue("dom", out o)) int.TryParse(Convert.ToString(o), out dom); DateTime t = At.Value; do t = Next(t, Repeat, dom); while (t <= now); Raw["at"] = Out(t); Raw["snooze"] = ""; }
            Touch();
        }
        public static DateTime Next(DateTime t, string repeat, int dom)
        {
            if (repeat == "week") return t.AddDays(7);
            if (repeat == "month") { t = t.AddMonths(1); return dom > t.Day ? t.AddDays(Math.Min(dom, DateTime.DaysInMonth(t.Year, t.Month)) - t.Day) : t; } // 31-е число не съезжает после февраля
            do t = t.AddDays(1); while (repeat == "weekdays" && (t.DayOfWeek == DayOfWeek.Saturday || t.DayOfWeek == DayOfWeek.Sunday)); return t;
        }
    }

    static class ReminderStore
    {
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Reminders.json");
        public static DateTime Stamp { get { return File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue; } }
        static List<Reminder> Read()
        {
            if (!File.Exists(FilePath)) return new List<Reminder>();
            string s; using (var f = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) s = r.ReadToEnd();
            var l = new JavaScriptSerializer().Deserialize<List<Dictionary<string, object>>>(s); if (l == null) throw new InvalidDataException("файл напоминаний пустой");
            return l.Where(x => x != null).Select(x => new Reminder(x)).ToList();
        }
        // Список одновременно меняет NeoRingLink по просьбе телефона, поэтому каждый раз ждём очереди и берём свежий.
        static T Locked<T>(Func<T> f)
        {
            using (var m = new Mutex(false, @"Local\NeoRing.Reminders"))
            {
                bool got; try { got = m.WaitOne(3000); } catch (AbandonedMutexException) { got = true; }
                if (!got) throw new IOException("список занят, попробуйте ещё раз"); try { return f(); } finally { m.ReleaseMutex(); }
            }
        }
        public static List<Reminder> Load() { return Locked(new Func<List<Reminder>>(Read)); }
        public static void Change(Action<List<Reminder>> edit)
        {
            Locked(delegate
            {
                var l = Read(); edit(l); long old = Reminder.Ms(DateTime.UtcNow.AddDays(-30)); l.RemoveAll(r => !r.Live && r.Changed < old);
                string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(l.Select(r => r.Raw).ToList()), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); return 0;
            });
        }
        public static void Edit(string id, Action<Reminder> f) { Change(l => { Reminder r = l.FirstOrDefault(x => x.Id == id); if (r != null) f(r); }); }
        public static void Add(string text, DateTime at, string repeat) { Change(l => l.Add(new Reminder(text, at, repeat))); }
    }

    // Понимает время, сказанное обычными словами.
    class Phrase
    {
        public string Text; public DateTime? At; public string Repeat = "";
        static readonly CultureInfo Ru = new CultureInfo("ru-RU");
        static readonly string[] Months = { "января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря" };
        static readonly string[] Days = { "воскресень", "понедельник", "вторник", "сред", "четверг", "пятниц", "суббот" };
        static readonly string[] Every = { "каждое воскресенье", "каждый понедельник", "каждый вторник", "каждую среду", "каждый четверг", "каждую пятницу", "каждую субботу" };
        static readonly Dictionary<string, int> Words = new Dictionary<string, int> { {"один",1},{"одну",1},{"два",2},{"две",2},{"три",3},{"четыре",4},{"пять",5},{"шесть",6},{"семь",7},{"восемь",8},{"девять",9},{"десять",10},{"одиннадцать",11},{"двенадцать",12},{"пятнадцать",15},{"двадцать",20},{"тридцать",30},{"сорок",40},{"пятьдесят",50} };
        static readonly string Num = @"(\d{1,3}|" + string.Join("|", Words.Keys) + ")", Month = "(" + string.Join("|", Months) + ")", Day = "(" + string.Join("|", Days) + @")\w*";
        static int N(string s) { int n; return Words.TryGetValue(s, out n) ? n : int.Parse(s); }
        string low, src;
        Match Take(string re)
        {
            Match m = Regex.Match(low, @"(?<![\w.:])" + re + @"(?![\w])"); if (!m.Success) return m;
            string gap = new string(' ', m.Length); low = low.Substring(0, m.Index) + gap + low.Substring(m.Index + m.Length); src = src.Substring(0, m.Index) + gap + src.Substring(m.Index + m.Length); return m;
        }
        public static Phrase Parse(string said, DateTime now)
        {
            var p = new Phrase { src = said.Replace('\r', ' ').Replace('\n', ' ') }; p.low = p.src.ToLowerInvariant().Replace('ё', 'е'); p.Read(now);
            string t = Regex.Replace(p.src, @"\s+", " ").Trim(' ', ',', '.', '-', ':', ';'); t = Regex.Replace(t, @"^(о том,? )?(что |чтобы )", "", RegexOptions.IgnoreCase); p.Text = t.Length > 0 ? char.ToUpper(t[0]) + t.Substring(1) : ""; return p;
        }
        void Read(DateTime now)
        {
            Take(@"(напомни(ть|те)?|(поставь|создай|добавь) напоминание)( мне)?( пожалуйста)?"); int week = -1; string part = null; Match m;
            if (Take(@"(по будням|в будни|кажд\w+ будн\w+( день)?)").Success) Repeat = "weekdays";
            else if ((m = Take(@"(кажд\w+|по) " + Day)).Success) { Repeat = "week"; week = Array.IndexOf(Days, m.Groups[2].Value); }
            else if (Take(@"(кажд\w+ недел\w+|еженедельно)").Success) Repeat = "week";
            else if (Take(@"(кажд\w+ месяц|ежемесячно)").Success) Repeat = "month";
            else if ((m = Take(@"(кажд\w+ (день|утро|вечер)|ежедневно)")).Success) { Repeat = "day"; part = m.Groups[2].Value == "утро" ? "утром" : m.Groups[2].Value == "вечер" ? "вечером" : null; }

            if (Take("через полчаса").Success) { At = Up(now.AddMinutes(30)); return; }
            if (Take("через полтора часа").Success) { At = Up(now.AddMinutes(90)); return; }
            DateTime? date = null; bool exact = false;
            m = Take("через (?:" + Num + @" )?(минут\w*|мин|час|часа|часов|день|дня|дней|недел\w+|месяц\w*)");
            if (m.Success)
            {
                int n = m.Groups[1].Success ? N(m.Groups[1].Value) : 1; string u = m.Groups[2].Value;
                if (u.StartsWith("мин")) { At = Up(now.AddMinutes(n)); return; } if (u.StartsWith("час")) { At = Up(now.AddHours(n)); return; }
                date = u.StartsWith("нед") ? now.Date.AddDays(7 * n) : u.StartsWith("мес") ? now.Date.AddMonths(n) : now.Date.AddDays(n); exact = true;
            }
            // Время
            int h = -1, min = 0; bool sure = false;
            if ((m = Take(@"(?:(?:в|во|к) )?(\d{1,2}):(\d{2})(?: (?<q>утра|дня|вечера|ночи))?")).Success || (m = Take(@"(?:в|во|к) (\d{1,2})[.\- ](\d{2})(?: (?<q>утра|дня|вечера|ночи))?(?! " + Month + @"|\.\d| минут| час)")).Success) { h = int.Parse(m.Groups[1].Value); min = int.Parse(m.Groups[2].Value); sure = m.Groups[1].Length == 2; }
            else if ((m = Take(@"(?:в|во|к) " + Num + @"(?: час\w*)?(?: (?<q>утра|дня|вечера|ночи))?(?! " + Month + @"|\.\d| минут| раз)")).Success) h = N(m.Groups[1].Value);
            else if ((m = Take(@"(?:в|к) час(?: (?<q>дня|ночи))?")).Success) h = 1;
            else if (Take("(в|к) полдень").Success) { h = 12; sure = true; } else if (Take("(в|к) полночь").Success) { h = 0; sure = true; }
            string half = h < 0 ? "" : m.Groups["q"].Value; Match q = Take("(утром|днем|вечером|ночью)"); if (q.Success) part = q.Groups[1].Value;
            if (h > 23 || min > 59) { h = -1; At = null; return; }
            bool any = half.Length > 0 || part != null || sure;
            if (h >= 0 && h <= 12 && !sure)
            {
                string w = half.Length > 0 ? half : part ?? "";
                if (w.StartsWith("веч") || w.StartsWith("дн") && h < 8) { if (h < 12) h += 12; else if (w.StartsWith("веч")) h = 0; }
                else if (w.StartsWith("ноч")) { if (h == 12) h = 0; else if (h >= 8) h += 12; }
                else if (w.Length == 0 && h >= 1 && h <= 5) { h += 12; any = true; } // «в 3» обычно значит днём
            }
            // День
            if (Take("послезавтра").Success) { date = now.Date.AddDays(2); exact = true; } else if (Take("завтра").Success) { date = now.Date.AddDays(1); exact = true; } else if (Take("сегодня").Success) { date = now.Date; exact = true; }
            else if ((m = Take(@"(?:к )?(\d{1,2}) " + Month + @"(?: (\d{4})(?: года?)?)?")).Success) { date = Make(m.Groups[3].Value, Array.IndexOf(Months, m.Groups[2].Value) + 1, m.Groups[1].Value, now, ref exact); if (date == null) return; }
            else if ((m = Take(@"(\d{1,2})\.(\d{2})(?:\.(\d{4}|\d{2}))?")).Success) { date = Make(m.Groups[3].Value, int.Parse(m.Groups[2].Value), m.Groups[1].Value, now, ref exact); if (date == null) return; }
            else if (week < 0 && (m = Take("(?:в|во) (?:эт\\w+ |следующ\\w+ )?" + Day)).Success) week = Array.IndexOf(Days, m.Groups[1].Value);

            bool today = date == now.Date; if (h < 0 && part != null) h = part == "утром" ? 9 : part == "днем" ? 14 : part == "вечером" ? 19 : 23;
            if (h < 0) { if (date == null && week < 0 && Repeat.Length == 0 || today) return; h = 9; }
            if (week >= 0) { date = now.Date.AddDays((week - (int)now.DayOfWeek + 7) % 7); if (date.Value.AddHours(h).AddMinutes(min) <= now) date = date.Value.AddDays(7); exact = true; }
            DateTime t = (date ?? now.Date).AddHours(h).AddMinutes(min);
            // «в 9» после девяти утра: сегодня вечером, если этот час ещё впереди.
            if (t <= now && !any && h >= 6 && h <= 11 && (date == null || today)) t = t.AddHours(12);
            if (t <= now) { if (date == null || Repeat.Length > 0) { int dom = t.Day; do t = Repeat.Length == 0 ? t.AddDays(1) : Reminder.Next(t, Repeat, dom); while (t <= now); } else { At = null; return; } }
            if (Repeat == "weekdays") while (t.DayOfWeek == DayOfWeek.Saturday || t.DayOfWeek == DayOfWeek.Sunday) t = t.AddDays(1);
            At = t;
        }
        static DateTime Up(DateTime t) { t = t.AddSeconds(59); return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0); }
        static DateTime? Make(string year, int month, string day, DateTime now, ref bool exact)
        {
            int d = int.Parse(day), y = year.Length == 0 ? now.Year : int.Parse(year) + (year.Length == 2 ? 2000 : 0); exact = true; if (month < 1 || month > 12 || y < now.Year || y > now.Year + 50 || d < 1) return null;
            if (year.Length == 0) for (int i = 0; i < 5 && (d > DateTime.DaysInMonth(y, month) || new DateTime(y, month, d) < now.Date); i++) y++; return d > DateTime.DaysInMonth(y, month) ? (DateTime?)null : new DateTime(y, month, d);
        }
        public static string Say(DateTime t, DateTime now)
        {
            int d = (t.Date - now.Date).Days; string s = d == 0 ? "сегодня" : d == 1 ? "завтра" : d == -1 ? "вчера" : (d > 1 && d < 7 ? t.ToString("dddd, ", Ru) : "") + t.ToString(t.Year == now.Year ? "d MMMM" : "d MMMM yyyy", Ru); return s + " в " + t.ToString("HH:mm", Ru);
        }
        public static string SayRepeat(string r, DateTime at) { return r == "day" ? "каждый день" : r == "weekdays" ? "по будням" : r == "week" ? Every[(int)at.DayOfWeek] : r == "month" ? "каждый месяц" : ""; }
        // Обратно в слова, чтобы напоминание можно было поправить той же строкой.
        public static string Words1(Reminder r) { DateTime t = r.At.Value; return (r.Repeat.Length > 0 ? SayRepeat(r.Repeat, t) + " " : "") + (r.Repeat.Length == 0 || r.Repeat == "month" ? t.ToString("dd.MM.yyyy ", CultureInfo.InvariantCulture) : "") + "в " + t.ToString("HH:mm", CultureInfo.InvariantCulture); }
    }

    // Точный выбор: день в календаре, часы и минуты. Числа можно набрать, прокрутить колёсиком или нажать стрелки.
    class WhenPick : DockPanel
    {
        static readonly CultureInfo Ru = new CultureInfo("ru-RU");
        readonly TextBlock month = new TextBlock { FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; readonly UniformGrid days = new UniformGrid { Columns = 7 };
        readonly TextBox hour = Num("Часы"), min = Num("Минуты"); DateTime shown; bool quiet;
        public DateTime Value { get; private set; } public event Action Picked;
        static TextBox Num(string name) { var t = new TextBox { Width = 76, Height = 58, FontSize = 30, MaxLength = 2, TextAlignment = TextAlignment.Center, Padding = new Thickness(2, 0, 2, 0), ToolTip = name + ": наберите или прокрутите колёсиком" }; System.Windows.Automation.AutomationProperties.SetName(t, name); return t; }
        static Button Flat(string s, string name, Action a) { var b = new Button { Content = s, Width = 40, Height = 30, Padding = new Thickness(0), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12 }; System.Windows.Automation.AutomationProperties.SetName(b, name); b.Click += delegate { a(); }; return b; }
        public WhenPick()
        {
            LastChildFill = false; var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) }; Button prev = Flat("\uE76B", "Прошлый месяц", () => Page(-1)), next = Flat("\uE76C", "Следующий месяц", () => Page(1)); SetDock(prev, Dock.Left); SetDock(next, Dock.Right); top.Children.Add(prev); top.Children.Add(next); top.Children.Add(month);
            var names = new UniformGrid { Columns = 7 }; foreach (string s in new[] { "пн", "вт", "ср", "чт", "пт", "сб", "вс" }) names.Children.Add(new TextBlock { Text = s, FontSize = 12, Opacity = .7, HorizontalAlignment = HorizontalAlignment.Center });
            var left = new StackPanel { Width = 308 }; left.Children.Add(top); left.Children.Add(names); left.Children.Add(days); left.MouseWheel += delegate(object s, MouseWheelEventArgs e) { Page(e.Delta < 0 ? 1 : -1); e.Handled = true; }; Children.Add(left);
            var clock = new StackPanel { Orientation = Orientation.Horizontal }; clock.Children.Add(Wheel(hour, 1, 24)); clock.Children.Add(new TextBlock { Text = ":", FontSize = 30, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 6) }); clock.Children.Add(Wheel(min, 5, 60));
            var right = new StackPanel { Margin = new Thickness(36, 4, 0, 0) }; right.Children.Add(new TextBlock { Text = "Время", FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) }); right.Children.Add(clock); Children.Add(right);
        }
        UIElement Wheel(TextBox t, int step, int max)
        {
            Action<int> turn = d => { int n; if (!int.TryParse(t.Text, out n) || n >= max) n = 0; n = d > 0 ? (n / step + 1) * step : (n + step - 1) / step * step - step; t.Text = ((n + max) % max).ToString("00"); };
            var p = new StackPanel { Background = Brushes.Transparent }; string what = t == hour ? "Час" : "Минуты"; Button up = Flat("\uE70E", what + " больше", () => turn(1)), down = Flat("\uE70D", what + " меньше", () => turn(-1)); up.Width = down.Width = 60; p.Children.Add(up); p.Children.Add(t); p.Children.Add(down);
            p.MouseWheel += delegate(object s, MouseWheelEventArgs e) { turn(e.Delta); e.Handled = true; };
            t.PreviewTextInput += delegate(object s, TextCompositionEventArgs e) { e.Handled = !e.Text.All(c => c >= '0' && c <= '9'); }; t.GotKeyboardFocus += delegate { t.SelectAll(); }; t.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (!t.IsKeyboardFocused) { t.Focus(); e.Handled = true; } };
            t.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Up || e.Key == Key.Down) { turn(e.Key == Key.Up ? 1 : -1); e.Handled = true; } };
            t.LostKeyboardFocus += delegate { Show(Value); };
            t.TextChanged += delegate { int h, m; if (!quiet && int.TryParse(hour.Text, out h) && int.TryParse(min.Text, out m) && h < 24 && m < 60) { Value = Value.Date.AddHours(h).AddMinutes(m); if (Picked != null) Picked(); if (t == hour && t.IsKeyboardFocused && t.Text.Length == 2 && t.CaretIndex == 2) min.Focus(); } };
            return p;
        }
        void Page(int n) { DateTime m = shown.AddMonths(n); if (m < new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1) || m.Year > DateTime.Now.Year + 49) return; shown = m; Draw(); }
        // Показать время, не сообщая о выборе. Поле, в котором сейчас пишут, не трогаем.
        public void Show(DateTime t)
        {
            bool same = Value.Date == t.Date && days.Children.Count > 0; Value = t; quiet = true; if (!hour.IsKeyboardFocused) hour.Text = t.Hour.ToString("00"); if (!min.IsKeyboardFocused) min.Text = t.Minute.ToString("00"); quiet = false;
            if (!same) { shown = new DateTime(t.Year, t.Month, 1); Draw(); }
        }
        void Draw()
        {
            string s = shown.ToString("MMMM yyyy", Ru); month.Text = char.ToUpper(s[0]) + s.Substring(1); days.Children.Clear(); for (int i = ((int)shown.DayOfWeek + 6) % 7; i > 0; i--) days.Children.Add(new UIElement());
            for (int n = 1; n <= DateTime.DaysInMonth(shown.Year, shown.Month); n++)
            {
                DateTime d = shown.AddDays(n - 1); bool on = d == Value.Date, now = d == DateTime.Now.Date; var b = new Button { Content = n.ToString(), Width = 42, Height = 30, Padding = new Thickness(0), FontSize = 15, IsEnabled = d >= DateTime.Now.Date, Background = Brushes.Transparent, Foreground = now ? NeoWindow.Cyan : Brushes.White }; if (on) b.Background = new SolidColorBrush(Hue.Rgb(0xB0, 0x2A, 0x78));
                System.Windows.Automation.AutomationProperties.SetName(b, d.ToString("d MMMM yyyy", Ru)); b.Click += delegate { Value = d + Value.TimeOfDay; Draw(); if (Picked != null) Picked(); }; days.Children.Add(b);
            }
        }
    }

    class RemindWindow : NeoWindow
    {
        readonly TextBox line = new TextBox { Height = 44, FontSize = 17, Padding = new Thickness(10, 0, 10, 0), MaxLength = 1000 };
        readonly TextBlock seen = Plate(new TextBlock { FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
        readonly Button add = new Button { Content = "Напомнить", Height = 44, FontSize = 16, Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(8, 0, 0, 0), Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), IsEnabled = false };
        readonly StackPanel list = new StackPanel(); string editing; bool closed, picking; readonly WhenPick pick = new WhenPick { Margin = new Thickness(0, 4, 0, 14), Visibility = Visibility.Collapsed }; DateTime stamp = DateTime.MaxValue; readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        const string Ask = "Напишите, о чём и когда: «завтра в 9 позвонить маме», «через час чай», «каждый понедельник в 10 отчёт»";
        static Button Sign(string glyph, string tip) { var b = new Button { Content = glyph, ToolTip = tip, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, Width = 38, Height = 34, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0) }; System.Windows.Automation.AutomationProperties.SetName(b, tip); return b; }

        public RemindWindow() : base("Напоминания", true)
        {
            Width = 780; Height = 600; MinWidth = 600; MinHeight = 380; System.Windows.Automation.AutomationProperties.SetName(line, "О чём и когда напомнить");
            var mic = Sign("\uE720", "Сказать голосом"); mic.Width = 50; mic.Height = 44; mic.FontSize = 18; mic.Click += delegate { VoiceWindow.Dictate(this, line, () => closed); };
            var top = new DockPanel(); DockPanel.SetDock(add, Dock.Right); DockPanel.SetDock(mic, Dock.Right); top.Children.Add(add); top.Children.Add(mic); top.Children.Add(line);
            var quick = new WrapPanel { Margin = new Thickness(0, 10, 0, 12) };
            var exact = new StackPanel { Orientation = Orientation.Horizontal }; exact.Children.Add(new TextBlock { Text = "\uE787", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15, Foreground = Cyan, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }); exact.Children.Add(new TextBlock { Text = "Дата и время" });
            var open = new Button { Content = exact, Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 6), ToolTip = "Выбрать точный день, часы и минуты" }; System.Windows.Automation.AutomationProperties.SetName(open, "Дата и время"); open.Click += delegate { bool on = pick.Visibility != Visibility.Visible; pick.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (on && !Phrase.Parse(line.Text, DateTime.Now).At.HasValue) Put(); }; quick.Children.Add(open);
            pick.Show(Soon()); pick.Picked += Put;
            foreach (string s in new[] { "через 10 минут", "через час", "вечером", "завтра утром", "каждый день", "по будням" }) { string w = s; var b = new Button { Content = w, Height = 32, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 6) }; b.Click += delegate { Phrase p = Phrase.Parse(line.Text, DateTime.Now); line.Text = (p.Text + " " + w).Trim(); line.CaretIndex = p.Text.Length; line.Focus(); }; quick.Children.Add(b); }
            var head = new StackPanel(); head.Children.Add(top); head.Children.Add(seen); head.Children.Add(quick); head.Children.Add(pick);
            var body = new DockPanel(); DockPanel.SetDock(head, Dock.Top); body.Children.Add(head); body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list }); Body = body;
            line.TextChanged += delegate { Look(); }; add.Click += delegate { Save(); }; line.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Save(); } };
            tick.Tick += delegate { if (ReminderStore.Stamp != stamp) Fill(); }; tick.Start(); Closed += delegate { closed = true; tick.Stop(); }; Loaded += delegate { if (ShowActivated) line.Focus(); };
            Look(); Fill();
        }
        public void Suggest(string s) { editing = null; add.Content = "Напомнить"; line.Text = s; line.CaretIndex = s.Length; line.Focus(); }
        static DateTime Soon() { DateTime t = DateTime.Now.AddHours(1); return t.Date.AddHours(t.Hour); }
        // Выбранное в календаре записывается в ту же строку словами, поэтому видно, что получилось.
        void Put()
        {
            Phrase p = Phrase.Parse(line.Text, DateTime.Now); string r = p.Repeat == "day" ? "каждый день " : p.Repeat == "weekdays" ? "по будням " : p.Repeat == "week" ? "каждую неделю " : p.Repeat == "month" ? "каждый месяц " : "";
            picking = true; line.Text = p.Text + " " + r + pick.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + " в " + pick.Value.ToString("HH:mm", CultureInfo.InvariantCulture); picking = false; line.CaretIndex = p.Text.Length; Look();
        }
        void Look()
        {
            DateTime now = DateTime.Now; Phrase p = Phrase.Parse(line.Text, now); if (p.At.HasValue && !picking) pick.Show(p.At.Value); add.IsEnabled = p.At.HasValue && p.Text.Length > 0;
            if (line.Text.Trim().Length == 0) seen.Text = Ask;
            else if (!p.At.HasValue) seen.Text = pick.Visibility == Visibility.Visible && pick.Value <= now ? "Это время уже прошло, выберите позже" : "Когда напомнить? Допишите время, которое ещё не прошло, или нажмите кнопку ниже";
            else seen.Text = (p.Repeat.Length > 0 ? Phrase.SayRepeat(p.Repeat, p.At.Value) + ", первый раз " : "Напомню ") + Phrase.Say(p.At.Value, now) + (p.Text.Length > 0 ? ": " + p.Text : ". О чём?");
        }
        void Save()
        {
            Phrase p = Phrase.Parse(line.Text, DateTime.Now); if (!p.At.HasValue || p.Text.Length == 0) { Look(); return; }
            try { if (editing != null) { string id = editing; ReminderStore.Change(l => { Reminder r = l.FirstOrDefault(x => x.Id == id); if (r == null) l.Add(new Reminder(p.Text, p.At.Value, p.Repeat)); else r.Set(p.Text, p.At.Value, p.Repeat); }); } else ReminderStore.Add(p.Text, p.At.Value, p.Repeat); } catch (Exception ex) { seen.Text = "Не сохранилось: " + ex.Message; return; }
            editing = null; add.Content = "Напомнить"; line.Clear(); pick.Visibility = Visibility.Collapsed; seen.Text = "Готово. Напомню " + Phrase.Say(p.At.Value, DateTime.Now); Fill(); line.Focus();
        }
        void Fill()
        {
            List<Reminder> all; try { stamp = ReminderStore.Stamp; all = ReminderStore.Load(); } catch (Exception ex) { seen.Text = "Напоминания не прочитались: " + ex.Message; return; }
            list.Children.Clear(); DateTime now = DateTime.Now;
            foreach (Reminder r in all.Where(x => x.Live).OrderBy(x => x.When))
            {
                Reminder x = r; var edit = Sign("\uE70F", "Изменить"); var del = Sign("\uE74D", "Удалить"); var row = new DockPanel(); DockPanel.SetDock(del, Dock.Right); DockPanel.SetDock(edit, Dock.Right); row.Children.Add(del); row.Children.Add(edit);
                string rep = x.Repeat.Length > 0 && x.At.HasValue ? " · " + Phrase.SayRepeat(x.Repeat, x.At.Value) : "";
                var t = new StackPanel(); t.Children.Add(new TextBlock { Text = x.Text, FontSize = 16, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }); t.Children.Add(new TextBlock { Text = Phrase.Say(x.When.Value, now) + rep, FontSize = 13, Foreground = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), Margin = new Thickness(0, 3, 0, 0) }); row.Children.Add(t);
                edit.Click += delegate { editing = x.Id; add.Content = "Сохранить"; line.Text = x.Text + " " + (x.At.HasValue ? Phrase.Words1(x) : ""); line.CaretIndex = x.Text.Length; pick.Visibility = Visibility.Visible; line.Focus(); };
                del.Click += delegate { if (!Confirm(this, "Удалить напоминание «" + x.Text + "»?", "Удалить")) return; try { ReminderStore.Edit(x.Id, y => y.Delete()); } catch (Exception ex) { seen.Text = "Не удалилось: " + ex.Message; } if (editing == x.Id) Suggest(""); Fill(); };
                list.Children.Add(new Border { Background = Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 9, 9, 9), Margin = new Thickness(0, 0, 0, 8), Child = row });
            }
            if (list.Children.Count == 0) list.Children.Add(Plate(new TextBlock { Text = "Пока ничего не запланировано", FontSize = 14, HorizontalAlignment = HorizontalAlignment.Left }));
        }
    }

    // Карточка поверх всех окон. Не забирает клавиатуру и ждёт ответа.
    class RemindCard : Window
    {
        static RemindCard now; static DateTime stamp = DateTime.MaxValue; static List<Reminder> all = new List<Reminder>(); static bool told, told2; static string shown = "";
        readonly StackPanel list = new StackPanel(); readonly DispatcherTimer top = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        public static void Watch() { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; t.Tick += delegate { Check(); }; t.Start(); Check(); }
        static void Check()
        {
            try { DateTime s = ReminderStore.Stamp; if (s != stamp) { all = ReminderStore.Load(); stamp = s; told = false; } } catch (Exception ex) { if (!told) App.Notify("Напоминания не прочитались", ex.Message); told = true; }
            var due = all.Where(r => r.Live && r.When <= DateTime.Now).OrderBy(r => r.When).ToList(); var pills = new List<Dose>(); try { MedStore.Sweep(DateTime.Now); pills = MedStore.Due(DateTime.Now); told2 = false; } catch (Exception ex) { if (!told2) App.Notify("Медикаменты не прочитались", ex.Message); told2 = true; }
            string key = string.Join("|", due.Select(r => r.Id + r.When + r.Text).Concat(pills.Select(x => x.Key + x.Med.Name + x.Med.Dose))); if (key == shown) return;
            shown = key;
            if (due.Count + pills.Count == 0) { if (now != null) now.Close(); return; }
            if (now == null) { now = new RemindCard(); now.Closed += delegate { now.top.Stop(); now = null; }; now.Fill(due, pills); now.Show(); now.top.Start(); } else now.Fill(due, pills);
        }
        RemindCard()
        {
            Title = "Напоминание"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height; Width = 400;
            FontFamily = new FontFamily("Bahnschrift, Segoe UI"); Resources.MergedDictionaries.Add((ResourceDictionary)Hue.Parse(Settings.Theme)); Content = list;
            Left = SystemParameters.WorkArea.Right - 412; Top = SystemParameters.WorkArea.Top + 12;
            SourceInitialized += delegate { IntPtr h = new WindowInteropHelper(this).Handle; Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000); };
            top.Tick += delegate { Native.SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); }; // остаёмся над окнами, открытыми позже
        }
        // Лекарства показываются первыми. Отметка сохраняется со временем нажатия.
        void Pill(Dose d)
        {
            var p = new StackPanel(); p.Children.Add(new TextBlock { Text = "МЕДИКАМЕНТЫ · " + Phrase.Say(d.Slot, DateTime.Now), FontSize = 12, Foreground = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)) }); p.Children.Add(new TextBlock { Text = MedStore.Full(d.Med.Name, d.Med.Dose), FontSize = 19, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10) });
            var row = new WrapPanel(); row.Children.Add(Push("Принято", true, () => MedStore.Mark(d, "taken", DateTime.Now))); row.Children.Add(Push("Через 10 минут", false, () => MedStore.Later(d, 10))); row.Children.Add(Push("Пропустить", false, () => MedStore.Mark(d, "skipped", DateTime.Now))); p.Children.Add(row);
            list.Children.Add(new Border { Background = new SolidColorBrush(Hue.Argb(0xF5, 0x0D, 0x14, 0x24)), CornerRadius = NeoWindow.Round, Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 0, 0, 10), Child = p });
        }
        static Button Push(string s, bool main, Action a)
        {
            var b = new Button { Content = s, Height = 36, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0), Focusable = false }; if (main) { b.Foreground = Brushes.White; b.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); b.BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)); }
            b.Click += delegate { try { a(); } catch (Exception ex) { App.Notify("Отметка не сохранилась", ex.Message); return; } Check(); }; return b;
        }
        void Fill(List<Reminder> due, List<Dose> pills)
        {
            list.Children.Clear(); foreach (Dose d in pills.Take(4)) Pill(d); int room = Math.Max(0, 4 - pills.Count), rest = due.Count + pills.Count - 4;
            foreach (Reminder r in due.Take(room))
            {
                Reminder x = r; var p = new StackPanel(); string rep = x.Repeat.Length > 0 && x.At.HasValue ? " · " + Phrase.SayRepeat(x.Repeat, x.At.Value) : "";
                p.Children.Add(new TextBlock { Text = "НАПОМИНАНИЕ · " + Phrase.Say(x.When.Value, DateTime.Now) + rep, FontSize = 12, Foreground = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), TextWrapping = TextWrapping.Wrap });
                p.Children.Add(new ScrollViewer { MaxHeight = 110, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 10), Content = new TextBlock { Text = x.Text, FontSize = 19, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap } });
                var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(Act("Готово", true, x, y => y.Done(DateTime.Now))); row.Children.Add(Act("Через 10 минут", false, x, y => y.Later(DateTime.Now.AddMinutes(10)))); row.Children.Add(Act("Через час", false, x, y => y.Later(DateTime.Now.AddHours(1)))); p.Children.Add(row);
                list.Children.Add(new Border { Background = new SolidColorBrush(Hue.Argb(0xF5, 0x0D, 0x14, 0x24)), CornerRadius = NeoWindow.Round, Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 0, 0, 10), Child = p });
            }
            if (rest > 0) list.Children.Add(NeoWindow.Plate(new TextBlock { Text = "И ещё " + rest + ". Покажу, когда ответите на эти", FontSize = 13 }));
        }
        static Button Act(string s, bool main, Reminder r, Action<Reminder> f)
        {
            var b = new Button { Content = s, Height = 36, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0), Focusable = false }; if (main) { b.Foreground = Brushes.White; b.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); b.BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)); }
            b.Click += delegate { try { ReminderStore.Edit(r.Id, f); } catch (Exception ex) { App.Notify("Напоминание не изменилось", ex.Message); return; } Check(); }; return b;
        }
    }
}
