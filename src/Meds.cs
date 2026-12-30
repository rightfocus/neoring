// Медикаменты: что, когда и сколько принимать, напоминания и отметки о приёме. Только напоминает и записывает, советов о дозах не даёт.
// Лежат в Meds.dat рядом с программой, зашифрованные учётной записью Windows. Телефон обменивается теми же записями.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
    class Med { public string Id, Name = "", Dose = "", Since = "", Till = ""; public List<string> Times = new List<string>(); public List<int> Days = new List<int>(); public bool On = true, Deleted; public long Changed; } // Days: 1 понедельник … 7 воскресенье, пусто: каждый день
    class Take { public string Id, Med, Slot = "", State = "taken", Name = "", Dose = ""; public long At, Changed; public bool Deleted; } // Slot: время по расписанию, "" вне расписания
    class Dose { public Med Med; public DateTime Slot; public Take Take; public string Key { get { return Med.Id + "|" + MedStore.Out(Slot); } } }

    static class MedStore
    {
        class Book { public List<Med> Meds = new List<Med>(); public List<Take> Takes = new List<Take>(); }
        const string Form = "yyyy-MM-ddTHH:mm"; public const int Hours = 6; // столько часов ждём отметку, потом это пропуск
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Meds.dat"); static readonly byte[] Salt = Encoding.UTF8.GetBytes("NeoRing.Meds.1"); static readonly object Gate = new object(); static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; static Book book;
        static readonly Dictionary<string, DateTime> later = new Dictionary<string, DateTime>(); // «Через 10 минут», до перезапуска
        public static event Action Changed; // приходит и из потока связи с телефоном
        static Exception No(string s) { return new InvalidOperationException(s); }
        public static string Out(DateTime t) { return t.ToString(Form, CultureInfo.InvariantCulture); }
        public static DateTime? In(string s) { DateTime t; return DateTime.TryParseExact(s, Form, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : (DateTime?)null; }
        public static long Now1 { get { return Reminder.Ms(DateTime.UtcNow); } }
        static Book Now
        {
            get
            {
                if (book != null) return book; if (!File.Exists(FilePath)) return book = new Book();
                try { return book = Json.Deserialize<Book>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Salt, DataProtectionScope.CurrentUser))) ?? new Book(); }
                catch (Exception ex) { throw No("Медикаменты не прочитались: " + ex.Message); } // не затираем то, что не смогли прочитать
            }
        }
        static void Change(Action<Book> a)
        {
            lock (Gate)
            {
                string was = Json.Serialize(Now); Book b = Json.Deserialize<Book>(was); a(b); long old = Reminder.Ms(DateTime.UtcNow.AddDays(-30)); b.Meds.RemoveAll(m => m.Deleted && m.Changed < old); b.Takes.RemoveAll(t => t.Deleted && t.Changed < old); string s = Json.Serialize(b); if (s == was) return;
                string tmp = FilePath + ".tmp"; File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(s), Salt, DataProtectionScope.CurrentUser)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); book = b;
            }
            var c = Changed; if (c != null) c();
        }
        public static List<Med> Meds { get { lock (Gate) return Now.Meds.Where(m => !m.Deleted).OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); } }
        public static List<Take> Takes(DateTime from) { lock (Gate) return Now.Takes.Where(t => !t.Deleted && Day(t) >= from).OrderByDescending(When).ToList(); }
        public static DateTime When(Take t) { DateTime? s = In(t.Slot); return s ?? PhoneLog.At(t.At); }
        public static DateTime Day(Take t) { return When(t).Date; }
        // Приёмы по расписанию за день. Take == null: отметки нет.
        public static List<Dose> Day(DateTime day)
        {
            lock (Gate)
            {
                var r = new List<Dose>(); int w = ((int)day.DayOfWeek + 6) % 7 + 1; string key = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                foreach (Med m in Now.Meds.Where(m => !m.Deleted && m.On && (m.Days.Count == 0 || m.Days.Contains(w)) && (m.Till.Length == 0 || string.CompareOrdinal(key, m.Till) <= 0)))
                    foreach (string t in m.Times) { DateTime? s = In(key + "T" + t), since = In(m.Since); if (s == null || since != null && s < since) continue; var d = new Dose { Med = m, Slot = s.Value }; d.Take = Now.Takes.FirstOrDefault(x => x.Id == d.Key && !x.Deleted); r.Add(d); }
                return r.OrderBy(x => x.Slot).ThenBy(x => x.Med.Name).ToList();
            }
        }
        // Что пора принять сейчас.
        public static List<Dose> Due(DateTime now) { return Day(now.Date.AddDays(-1)).Concat(Day(now.Date)).Where(d => { DateTime l; return d.Take == null && d.Slot <= now && d.Slot > now.AddHours(-Hours) && !(later.TryGetValue(d.Key, out l) && l > now); }).ToList(); }
        public static void Later(Dose d, int minutes) { lock (Gate) later[d.Key] = DateTime.Now.AddMinutes(minutes); }
        // Без ответа шесть часов: пропуск. Записывается, чтобы история не менялась вместе с расписанием.
        static DateTime swept;
        public static void Sweep(DateTime now)
        {
            if ((now - swept).TotalMinutes < 5 && now >= swept) return; swept = now; var l = Enumerable.Range(0, 31).SelectMany(i => Day(now.Date.AddDays(-i))).Where(d => d.Take == null && d.Slot <= now.AddHours(-Hours)).ToList(); if (l.Count == 0) return;
            Change(b => { foreach (Dose d in l) Merge(b, new Take { Id = d.Key, Med = d.Med.Id, Slot = Out(d.Slot), State = "missed", Name = d.Med.Name, Dose = d.Med.Dose, Changed = Math.Max(1, Reminder.Ms(d.Slot.ToUniversalTime())) }, true); });
        }
        static void Merge(Book b, Take t, bool own)
        {
            int i = b.Takes.FindIndex(x => x.Id == t.Id); if (i < 0) { b.Takes.Add(t); return; } Take had = b.Takes[i]; bool weak = t.State == "missed", was = had.State == "missed";
            if (own && weak && had.Deleted) { t.Changed = had.Changed + 1; b.Takes[i] = t; return; } if (weak != was ? was : t.Changed > had.Changed) b.Takes[i] = t;
        }
        public static void Mark(Dose d, string state, DateTime at)
        {
            Change(b => { int i = b.Takes.FindIndex(x => x.Id == d.Key); long last = i < 0 ? 0 : b.Takes[i].Changed; var t = new Take { Id = d.Key, Med = d.Med.Id, Slot = Out(d.Slot), State = state, Name = d.Med.Name, Dose = d.Med.Dose, At = state == "taken" ? Reminder.Ms(at.ToUniversalTime()) : 0, Changed = Math.Max(last + 1, Now1) }; if (i < 0) b.Takes.Add(t); else b.Takes[i] = t; });
        }
        public static void Extra(Med m, DateTime at) { Change(b => b.Takes.Add(new Take { Id = Guid.NewGuid().ToString("N"), Med = m.Id, Name = m.Name, Dose = m.Dose, At = Reminder.Ms(at.ToUniversalTime()), Changed = Now1 })); }
        public static Take Last(string med) { lock (Gate) return Now.Takes.Where(t => !t.Deleted && t.Med == med && t.State == "taken").OrderByDescending(t => t.At).FirstOrDefault(); }
        public static void Fix(string id, Action<Take> a) { Change(b => { Take t = b.Takes.FirstOrDefault(x => x.Id == id); if (t == null) return; a(t); t.Changed = Math.Max(t.Changed + 1, Now1); }); }
        static bool Good(Med m) { return m != null && Regex.IsMatch(m.Id ?? "", "^[0-9a-f]{32}$") && m.Name != null && m.Name.Trim().Length > 0 && m.Name.Length <= 80 && m.Dose != null && m.Dose.Length <= 80 && m.Times != null && m.Times.Count <= 12 && m.Times.All(t => t != null && Regex.IsMatch(t, @"^([01]\d|2[0-3]):[0-5]\d$")) && m.Days != null && m.Days.All(x => x > 0 && x < 8) && (m.Since == "" || In(m.Since) != null) && m.Till != null && Regex.IsMatch(m.Till, @"^(\d{4}-\d\d-\d\d)?$") && m.Changed > 0; }
        static bool Good(Take t) { return t != null && Regex.IsMatch(t.Id ?? "", @"^[0-9a-f]{32}(\|\d{4}-\d\d-\d\dT\d\d:\d\d)?$") && Regex.IsMatch(t.Med ?? "", "^[0-9a-f]{32}$") && t.Slot != null && (t.Slot == "" ? t.Id.Length == 32 : In(t.Slot) != null && t.Id == t.Med + "|" + t.Slot) && (t.State == "taken" || t.State == "skipped" || t.State == "missed") && (t.State != "taken" || t.At > 946684800000L) && t.At >= 0 && t.At < 4102444800000L && t.Name != null && t.Name.Length <= 80 && t.Dose != null && t.Dose.Length <= 80 && t.Changed > 0; }
        public static void Put(Med m)
        {
            Change(b =>
            {
                int i = b.Meds.FindIndex(x => x.Id == m.Id); Med had = i < 0 ? null : b.Meds[i]; m.Times = m.Times.Distinct().OrderBy(x => x).ToList(); m.Days = m.Days.Distinct().OrderBy(x => x).ToList(); if (m.Days.Count == 7) m.Days.Clear();
                // Новое расписание и продлённый после перерыва курс действуют с этой минуты, иначе за прошлые дни появились бы ложные пропуски.
                if (had == null || !had.On && m.On || !had.Times.SequenceEqual(m.Times) || !had.Days.SequenceEqual(m.Days) || had.Till != m.Till && had.Till.Length > 0 && string.CompareOrdinal(had.Till, DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0) m.Since = Out(DateTime.Now); else m.Since = had.Since;
                m.Changed = Math.Max(had == null ? 0 : had.Changed + 1, Now1); if (!Good(m)) throw No("Проверьте название и время"); if (i < 0) b.Meds.Add(m); else b.Meds[i] = m;
            });
        }
        public static void Drop(string id) { Change(b => { Med m = b.Meds.FirstOrDefault(x => x.Id == id); if (m != null) { m.Deleted = true; m.Changed = Math.Max(m.Changed + 1, Now1); } }); }
        // ---- телефон ----
        static T Read<T>(object o) { return Json.ConvertToType<T>(o); }
        static List<object> Items(D q, string k) { object o; q.TryGetValue(k, out o); var l = o as System.Collections.IEnumerable; return l == null || o is string ? new List<object>() : l.Cast<object>().ToList(); }
        public static D Phone(string act, D q)
        {
            if (act != "sync") throw No("Эта версия NeoRing так не умеет."); List<Med> meds; List<Take> takes; try { meds = Items(q, "meds").Select(Read<Med>).ToList(); takes = Items(q, "takes").Select(Read<Take>).ToList(); } catch (Exception) { throw No("Не поняла записи о лекарствах."); }
            if (!meds.All(Good) || !takes.All(Good) || meds.Count > 200 || takes.Count > 20000) throw No("Не поняла записи о лекарствах.");
            Change(b => { foreach (Med m in meds) { int i = b.Meds.FindIndex(x => x.Id == m.Id); if (i < 0) b.Meds.Add(m); else if (m.Changed > b.Meds[i].Changed) b.Meds[i] = m; } foreach (Take t in takes) Merge(b, t, false); });
            string edge = Out(DateTime.Now.AddDays(-400)); long from = Reminder.Ms(DateTime.UtcNow.AddDays(-400));
            lock (Gate) return new D { { "meds", Now.Meds.Select(m => new D { { "id", m.Id }, { "name", m.Name }, { "dose", m.Dose }, { "times", m.Times.ToList() }, { "days", m.Days.ToList() }, { "since", m.Since }, { "till", m.Till }, { "on", m.On }, { "deleted", m.Deleted }, { "changed", m.Changed } }).ToList() },
                { "takes", Now.Takes.Where(t => t.Slot == "" ? t.At > from : string.CompareOrdinal(t.Slot, edge) > 0).Select(t => new D { { "id", t.Id }, { "med", t.Med }, { "slot", t.Slot }, { "at", t.At }, { "state", t.State }, { "name", t.Name }, { "dose", t.Dose }, { "deleted", t.Deleted }, { "changed", t.Changed } }).ToList() } };
        }
        // «8, 14:30 и 20.00» → 08:00, 14:30, 20:00. null: не поняла.
        public static List<string> Clock(string s)
        {
            var r = new List<string>(); foreach (string x in Regex.Split(s, @"[,;\s]+").Where(x => x.Length > 0 && x != "и" && x != "в")) { Match m = Regex.Match(x, @"^(\d{1,2})(?:[:.](\d\d))?$"); if (!m.Success) return null; int h = int.Parse(m.Groups[1].Value), n = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0; if (h > 23 || n > 59) return null; r.Add(h.ToString("00") + ":" + n.ToString("00")); } return r.Distinct().OrderBy(x => x).ToList();
        }
        public static string Full(string name, string dose) { return dose.Length > 0 ? name + ", " + dose : name; }
    }

    class MedsWindow : NeoWindow
    {
        static Brush Cy { get { return new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)); } } static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } } static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x97)); static readonly Brush Bad = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x90)); static readonly string[] Week = { "пн", "вт", "ср", "чт", "пт", "сб", "вс" };
        readonly StackPanel today = new StackPanel(), mine = new StackPanel(), past = new StackPanel(), form = new StackPanel(); readonly TextBox name = Field("Название", 80), dose = Field("Доза, например 1 таблетка", 80), length = Field("Сколько дней", 3); readonly StackPanel hours = new StackPanel(); readonly List<TextBox> slots = new List<TextBox>(); readonly Button[] often = new Button[4]; readonly Button[] days = new Button[7]; /* slots: время каждого приёма */ readonly HashSet<int> on = new HashSet<int>();
        readonly Button save = new Button { Content = "Сохранить", Foreground = Brushes.White, Background = Deep }, back = new Button { Content = "Отмена", Margin = new Thickness(8, 0, 0, 0) }, add = new Button { Content = "+ Добавить лекарство", Foreground = Brushes.White, Background = Deep, HorizontalAlignment = HorizontalAlignment.Left }; readonly TextBlock formName = Text("", 16, Cy, 0), status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left });
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) }; Med old; string timing; readonly TextBox clock = new TextBox { Width = 80, Height = 28, FontSize = 13, MaxLength = 5, Padding = new Thickness(6, 2, 6, 2) }; // timing: у какой отметки правят время
        static TextBox Field(string what, int max) { var t = new TextBox { Height = 34, MaxLength = max, ToolTip = what }; AutomationProperties.SetName(t, what); return t; }
        static TextBlock Text(string s, double size, Brush b, double top) { return new TextBlock { Text = s, FontSize = size, Foreground = b, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) }; }
        static Border Box(UIElement e) { return new Border { Background = Calm, CornerRadius = Round, Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 0, 0, 10), Child = e }; }
        static Button Small(string s, bool main, Action a) { var b = new Button { Content = s, Height = 28, FontSize = 12, Padding = new Thickness(11, 0, 11, 0), Margin = new Thickness(0, 0, 6, 4) }; if (main) { b.Foreground = Brushes.White; b.Background = Deep; } b.Click += delegate { a(); }; return b; }
        public MedsWindow() : base("Медикаменты", true)
        {
            Width = 660; Height = 650; MinWidth = 460; MinHeight = 420; AutomationProperties.SetName(clock, "Время приёма");
            var week = new WrapPanel(); for (int i = 0; i < 7; i++) { int k = i + 1; days[i] = new Button { Content = Week[i], Width = 46, Height = 32, FontSize = 13, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 4) }; days[i].Click += delegate { if (!on.Remove(k)) on.Add(k); Light(); }; week.Children.Add(days[i]); }
            form.Children.Add(formName); Action<string, UIElement> put = (s, e) => { form.Children.Add(Text(s, 13, Dim, 10)); ((FrameworkElement)e).Margin = new Thickness(0, 4, 0, 0); form.Children.Add(e); }; put("Название", name); put("Доза, если нужно: «1 таблетка», «5 мл»", dose); var many = new WrapPanel(); for (int i = 0; i < 4; i++) { int k = i + 1; often[i] = new Button { Content = k == 1 ? "1 раз" : k + " раза", Width = 76, Height = 32, FontSize = 13, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 4) }; often[i].Click += delegate { Often(k); }; many.Children.Add(often[i]); } many.Children.Add(Small("+ Ещё приём", false, delegate { if (slots.Count >= 12) { status.Text = "Не больше 12 приёмов в день"; return; } Slot1("").Focus(); Hours(); }));
            put("Сколько раз в день", many); put("Время каждого приёма, например 8:00. Без времени напоминаний не будет", hours); put("По каким дням. Ничего не выбрано: каждый день", week); length.Width = 90; length.HorizontalAlignment = HorizontalAlignment.Left; put("Сколько дней, считая сегодня. Пусто: постоянно", length);
            var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) }; foot.Children.Add(save); foot.Children.Add(back); form.Children.Add(foot); var edit = Box(form);
            var p = new StackPanel(); foreach (UIElement e in new UIElement[] { Box(today), edit, Box(mine), Box(past) }) p.Children.Add(e); p.Children.Add(Text("NeoRing только напоминает и записывает. Дозу и время назначает врач. Напоминания приходят, пока компьютер включён.", 12, Dim, 2));
            var body = new DockPanel(); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status); body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p, Margin = new Thickness(0, 0, 0, 6) }); Body = body; edit.Visibility = Visibility.Collapsed; form.Tag = edit;
            add.Click += delegate { Edit(new Med()); }; back.Click += delegate { edit.Visibility = Visibility.Collapsed; }; save.Click += delegate { Keep(); }; clock.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Clock1(); } };
            Action fresh = delegate { Dispatcher.BeginInvoke(new Action(Fill)); }; MedStore.Changed += fresh; tick.Tick += delegate { if (IsVisible && timing == null) Fill(); }; tick.Start(); Closed += delegate { MedStore.Changed -= fresh; tick.Stop(); }; IsVisibleChanged += delegate { if (IsVisible) Fill(); }; Fill();
        }
        void Light() { for (int i = 0; i < 7; i++) if (on.Contains(i + 1)) { days[i].Background = Deep; days[i].Foreground = Brushes.White; } else { days[i].ClearValue(BackgroundProperty); days[i].ClearValue(ForegroundProperty); } }
        // ---- время каждого приёма: своя строка ----
        static readonly string[][] Usual = { new[] { "08:00" }, new[] { "08:00", "20:00" }, new[] { "08:00", "14:00", "20:00" }, new[] { "08:00", "12:00", "16:00", "20:00" } };
        TextBox Slot1(string at) { var t = Field("Время приёма", 5); t.Width = 90; t.Text = at; t.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Keep(); } }; slots.Add(t); Hours(); return t; }
        void Hours()
        {
            foreach (DockPanel d in hours.Children.OfType<DockPanel>()) d.Children.Clear(); hours.Children.Clear();
            for (int i = 0; i < slots.Count; i++)
            {
                TextBox t = slots[i]; AutomationProperties.SetName(t, "Время приёма " + (i + 1)); var d = new DockPanel { Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Left }; d.Children.Add(new TextBlock { Text = (i + 1) + "-й приём", Width = 86, FontSize = 14, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center }); d.Children.Add(t);
                var x = Small("Убрать", false, delegate { slots.Remove(t); Hours(); }); x.Margin = new Thickness(10, 0, 0, 0); x.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetName(x, "Убрать приём " + (i + 1)); d.Children.Add(x); hours.Children.Add(d);
            }
            for (int i = 0; i < 4; i++) if (slots.Count == i + 1) { often[i].Background = Deep; often[i].Foreground = Brushes.White; } else { often[i].ClearValue(BackgroundProperty); often[i].ClearValue(ForegroundProperty); }
        }
        // Своё время не трогаем. Пустым строкам и нашим же подсказкам ставим обычные часы.
        void Often(int n)
        {
            var had = slots.Select(t => t.Text.Trim()).ToList(); bool ours = had.All(t => t.Length == 0) || Usual.Any(u => u.SequenceEqual(had)); if (ours) { slots.Clear(); foreach (string t in Usual[n - 1]) Slot1(t); return; }
            while (slots.Count > n) slots.RemoveAt(slots.Count - 1); while (slots.Count < n) Slot1(""); Hours(); TextBox free = slots.FirstOrDefault(t => t.Text.Trim().Length == 0); if (free != null) free.Focus();
        }
        void Edit(Med m)
        {
            old = m; formName.Text = m.Id == null ? "Новое лекарство" : "Изменить лекарство"; name.Text = m.Name; dose.Text = m.Dose; slots.Clear(); foreach (string t in m.Times) Slot1(t); if (m.Id == null) Slot1(""); Hours(); on.Clear(); foreach (int d in m.Days) on.Add(d); DateTime till; length.Text = m.Till.Length > 0 && DateTime.TryParse(m.Till, CultureInfo.InvariantCulture, DateTimeStyles.None, out till) ? Math.Max(0, (till - DateTime.Now.Date).Days + 1).ToString() : ""; Light(); var e = (Border)form.Tag; e.Visibility = Visibility.Visible; UpdateLayout(); var all = (Panel)e.Parent; ((ScrollViewer)all.Parent).ScrollToVerticalOffset(e.TranslatePoint(new Point(), all).Y); name.Focus();
        }
        void Keep()
        {
            var t = new List<string>(); int n = 0; if (name.Text.Trim().Length == 0) { status.Text = "Напишите название"; name.Focus(); return; } 
            if (slots.Any(x => x.Text.Trim().Length > 0)) for (int i = 0; i < slots.Count; i++)
            {
                var one = slots[i].Text.Trim().Length == 0 ? null : MedStore.Clock(slots[i].Text); if (one != null && one.Count == 1 && !t.Contains(one[0])) { t.Add(one[0]); continue; }
                status.Text = (i + 1) + "-й приём: " + (slots[i].Text.Trim().Length == 0 ? "напишите время или нажмите «Убрать»" : one == null || one.Count != 1 ? "время не поняла, напишите так: 8:00" : "такое время уже есть"); slots[i].Focus(); return;
            }
            if (length.Text.Trim().Length > 0 && (!int.TryParse(length.Text.Trim(), out n) || n < 0)) { status.Text = "Сколько дней: напишите число"; length.Focus(); return; } if (t.Count > 12) { status.Text = "Не больше 12 приёмов в день"; return; }
            try { MedStore.Put(new Med { Id = old.Id ?? Guid.NewGuid().ToString("N"), Name = name.Text.Trim(), Dose = dose.Text.Trim(), Times = t, Days = on.ToList(), Till = length.Text.Trim().Length == 0 ? "" : DateTime.Now.Date.AddDays(n - 1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), On = old.On }); ((Border)form.Tag).Visibility = Visibility.Collapsed; status.Text = t.Count > 0 ? "Сохранено, напомню вовремя" : "Сохранено без напоминаний"; } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; }
        }
        void Try(string done, Action a) { try { a(); status.Text = done; } catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; } }
        void Clock1()
        {
            var t = MedStore.Clock(clock.Text); if (t == null || t.Count != 1) { status.Text = "Напишите время так: 8:20"; return; } string id = timing; timing = null;
            Try("Время исправлено", delegate { MedStore.Fix(id, x => { DateTime at = MedStore.When(x).Date + TimeSpan.Parse(t[0], CultureInfo.InvariantCulture); if (at > DateTime.Now) throw new InvalidOperationException("это время ещё не наступило"); x.At = Reminder.Ms(at.ToUniversalTime()); x.State = "taken"; }); }); Fill();
        }
        static string Said(Take t) { return t.State == "taken" ? "Принято в " + PhoneLog.At(t.At).ToString("HH:mm") : t.State == "skipped" ? "Пропущено" : "Не отмечено"; }
        UIElement Line(string left, string title, string right, Brush color, params Button[] act)
        {
            var g = new DockPanel { Margin = new Thickness(0, 10, 0, 0) }; if (left.Length > 0) { var a = new TextBlock { Text = left, Width = 58, FontSize = 16, Foreground = Cy }; DockPanel.SetDock(a, Dock.Left); g.Children.Add(a); } var p = new StackPanel(); p.Children.Add(new TextBlock { Text = title, FontSize = 16, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
            if (right.Length > 0) p.Children.Add(new TextBlock { Text = right, FontSize = 13, Foreground = color, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) }); if (act.Length > 0) { var w = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; foreach (UIElement b in act) w.Children.Add(b); p.Children.Add(w); } g.Children.Add(p); return g;
        }
        Button[] Marked(Take t, bool undo)
        {
            var l = new List<Button> { Small(t.State == "taken" ? "Изменить время" : "Всё же принято", false, delegate { timing = t.Id; clock.Text = t.State == "taken" ? PhoneLog.At(t.At).ToString("HH:mm") : t.Slot.Length > 0 ? t.Slot.Substring(11) : ""; Fill(); clock.Focus(); clock.SelectAll(); status.Text = "Напишите, во сколько приняли, и нажмите Enter"; }) };
            if (undo && t.State != "missed") l.Add(Small("Снять отметку", false, delegate { Try("Отметка снята", delegate { MedStore.Fix(t.Id, x => x.Deleted = true); }); })); return l.ToArray();
        }
        UIElement Row(Take t, bool undo, string left)
        {
            Brush c = t.State == "taken" ? Good : t.State == "skipped" ? Dim : Bad; var e = (DockPanel)Line(left, MedStore.Full(t.Name, t.Dose), Said(t) + (t.Slot.Length == 0 ? ", вне расписания" : ""), c, Marked(t, undo)); if (timing == t.Id) { var w = (WrapPanel)((StackPanel)e.Children[e.Children.Count - 1]).Children[2]; w.Children.Clear(); var was = clock.Parent as Panel; if (was != null) was.Children.Remove(clock); w.Children.Add(clock); clock.Margin = new Thickness(0, 0, 8, 0); w.Children.Add(Small("Сохранить", true, Clock1)); w.Children.Add(Small("Отмена", false, delegate { timing = null; Fill(); })); } return e;
        }
        void Now(Med m)
        {
            Take l = MedStore.Last(m.Id); DateTime at; if (l != null && ((at = PhoneLog.At(l.At)) > DateTime.Now.AddHours(-4)) && !Confirm(this, "«" + m.Name + "» уже отмечено в " + at.ToString("HH:mm") + ". Записать ещё один приём?", "Записать ещё один")) return; Try("Записано: " + MedStore.Full(m.Name, m.Dose) + ", " + DateTime.Now.ToString("HH:mm"), delegate { MedStore.Extra(m, DateTime.Now); });
        }
        void Fill()
        {
            List<Dose> d; List<Med> meds; List<Take> takes; DateTime now = DateTime.Now; try { MedStore.Sweep(now); d = MedStore.Day(now.Date); meds = MedStore.Meds; takes = MedStore.Takes(now.Date.AddDays(-13)); } catch (Exception ex) { status.Text = ex.Message; return; }
            foreach (StackPanel p in new[] { today, mine, past }) p.Children.Clear(); var was = clock.Parent as Panel; if (was != null) was.Children.Remove(clock);
            today.Children.Add(Text("Сегодня" + (d.Count > 0 ? ": принято " + d.Count(x => x.Take != null && x.Take.State == "taken") + " из " + d.Count : ""), 16, Cy, 0)); var over = MedStore.Due(now).Where(x => x.Slot.Date < now.Date).ToList(); // вчерашний вечер, на который ещё не ответили
            foreach (Dose x in over.Concat(d))
            {
                Dose o = x; string time = o.Slot.ToString("HH:mm"); if (o.Take != null) { today.Children.Add(Row(o.Take, true, time)); continue; } bool soon = o.Slot > now;
                today.Children.Add(Line(time, MedStore.Full(o.Med.Name, o.Med.Dose), soon ? "Ещё не время" : o.Slot.Date < now.Date ? "Со вчерашнего дня, отметки нет" : "Пора, отметки ещё нет", soon ? Dim : Bad, Small("Принято", !soon, delegate { Try("Записано в " + DateTime.Now.ToString("HH:mm"), delegate { MedStore.Mark(o, "taken", DateTime.Now); }); }), Small("Пропустить", false, delegate { Try("Пропуск записан", delegate { MedStore.Mark(o, "skipped", DateTime.Now); }); })));
            }
            var ids = new HashSet<string>(d.Select(x => x.Key)); var rest = takes.Where(t => MedStore.Day(t) == now.Date && !ids.Contains(t.Id)).ToList(); foreach (Take t in rest) today.Children.Add(Row(t, true, MedStore.When(t).ToString("HH:mm"))); if (over.Count + d.Count + rest.Count == 0) today.Children.Add(Text(meds.Count == 0 ? "Добавьте первое лекарство, и здесь появятся приёмы." : "Сегодня приёмов нет.", 14, Dim, 8));
            mine.Children.Add(Text("Мои медикаменты", 16, Cy, 0));
            foreach (Med x in meds)
            {
                Med m = x; bool done = m.Till.Length > 0 && string.CompareOrdinal(m.Till, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0; string how = (m.Times.Count == 0 ? "без напоминаний" : string.Join(", ", m.Times)) + (m.Days.Count > 0 ? " · " + string.Join(", ", m.Days.Select(i => Week[i - 1])) : m.Times.Count > 0 ? " · каждый день" : "") + (done ? " · курс закончен" : m.Till.Length > 0 ? " · до " + DateTime.Parse(m.Till, CultureInfo.InvariantCulture).ToString("d MMMM", Saver.Ru) : "") + (m.On ? "" : " · на паузе");
                var line = (DockPanel)Line("", MedStore.Full(m.Name, m.Dose), how, Dim, Small("Принять сейчас", false, delegate { Now(m); }), Small("Изменить", false, delegate { Edit(m); }), Small(m.On ? "Пауза" : "Продолжить", false, delegate { Try(m.On ? "Напоминания на паузе" : "Напоминания снова идут", delegate { MedStore.Put(new Med { Id = m.Id, Name = m.Name, Dose = m.Dose, Times = m.Times.ToList(), Days = m.Days.ToList(), Till = m.Till, On = !m.On }); }); }), Small("Удалить", false, delegate { if (Confirm(this, "Удалить «" + m.Name + "»? Напоминаний больше не будет, история приёмов останется.", "Удалить")) Try("Удалено", delegate { MedStore.Drop(m.Id); }); })); mine.Children.Add(line);
                // Каждый приём за сегодня: принято, пропущено, ждёт отметки или ещё впереди.
                var own = d.Where(q => q.Med.Id == m.Id).ToList(); if (own.Count == 0) continue; var marks = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Foreground = Dim }; marks.Inlines.Add(new System.Windows.Documents.Run("Сегодня принято " + own.Count(q => q.Take != null && q.Take.State == "taken") + " из " + own.Count + ":  ") { Foreground = Brushes.White });
                foreach (Dose q in own) { string st = q.Take != null ? q.Take.State : q.Slot > now ? "" : "wait"; marks.Inlines.Add(new System.Windows.Documents.Run(q.Slot.ToString("HH:mm") + (st == "taken" ? " ✓ принято" : st == "skipped" ? " пропущено" : st == "missed" ? " не отмечено" : st == "wait" ? " пора" : " впереди") + (q == own[own.Count - 1] ? "" : ",  ")) { Foreground = st == "taken" ? Good : st == "missed" || st == "wait" ? Bad : Dim }); }
                ((StackPanel)line.Children[0]).Children.Insert(2, marks);
            }
            add.Margin = new Thickness(0, 14, 0, 0); mine.Children.Add(add); past.Children.Add(Text("Последние две недели", 16, Cy, 0)); var plan = takes.Where(t => t.Slot.Length > 0 && MedStore.Day(t) < now.Date).ToList(); if (plan.Count > 0) past.Children.Add(Text("Принято " + plan.Count(t => t.State == "taken") + " из " + plan.Count + " по расписанию", 14, Brushes.White, 6));
            var before = takes.Where(t => MedStore.Day(t) < now.Date).GroupBy(t => MedStore.Day(t)).OrderByDescending(g => g.Key).ToList(); if (before.Count == 0) past.Children.Add(Text("Пока пусто.", 14, Dim, 8)); foreach (var g in before) { past.Children.Add(Text(g.Key.ToString("d MMMM, dddd", Saver.Ru), 13, Dim, 14)); foreach (Take t in g.OrderBy(MedStore.When)) past.Children.Add(Row(t, false, MedStore.When(t).ToString("HH:mm"))); }
        }
    }
}
