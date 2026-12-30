// Задача изнутри: описание, подзадачи и файлы. Текст и подзадачи лежат в Tasks.json, файлы в папке «Задачи» рядом с ним.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NeoRing
{
    class SubTask { public string Id = "", Text = ""; public bool Done; }

    static partial class BoardStore
    {
        public const int LongNote = 20000, ManySubs = 200, LongSub = 500, BigFile = 8 << 20;
        // Папка с файлами задачи считается от этого имени, как у заметок.
        public static string Place(string id) { return Path.Combine(Path.GetDirectoryName(FilePath), "Задачи", id + ".txt"); }
        public static List<string> Files(string id) { try { return NoteFiles.List(Place(id)); } catch (IOException) { return new List<string>(); } catch (UnauthorizedAccessException) { return new List<string>(); } }
        static string Note1(string s) { s = (s ?? "").Replace("\r\n", "\n").TrimEnd(); if (s.Length > LongNote) throw No("Слишком длинное описание, не больше 20 000 знаков"); return s; }
        static string Sub1(string s) { s = System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\s+", " ").Trim(); if (s.Length == 0) throw No("Напишите подзадачу"); return s.Length > LongSub ? s.Substring(0, LongSub) : s; }
        // was: что видел тот, кто правит. null: не проверять.
        public static void SetNote(string id, string text, string was = null) { string s = Note1(text); Change(b => { Card c = Get(b, id); if (was != null && c.Note != s && c.Note != Note1(was)) throw No("Описание тем временем изменили на компьютере. Откройте задачу заново"); c.Note = s; }); }
        public static void AddSub(string id, string text, string sub = null) { string s = Sub1(text); Change(b => { Card c = Get(b, id); if (sub != null && c.Subs.Any(x => x.Id == sub)) return; if (c.Subs.Count >= ManySubs) throw No("Больше " + ManySubs + " подзадач не поместится"); c.Subs.Add(new SubTask { Id = sub ?? Guid.NewGuid().ToString("N"), Text = s }); }); }
        public static void SetSub(string id, string sub, string text, bool? done) { string s = text == null ? null : Sub1(text); Change(b => { SubTask x = Get(b, id).Subs.FirstOrDefault(y => y.Id == sub); if (x == null) throw No("Этой подзадачи уже нет"); if (s != null) x.Text = s; if (done.HasValue) x.Done = done.Value; }); }
        public static void DropSub(string id, string sub) { Change(b => Get(b, id).Subs.RemoveAll(x => x.Id == sub)); }
        public static void Attach(string id, IEnumerable<string> files)
        {
            if (!Load().Any(c => c.Id == id)) throw No("Этой карточки уже нет"); string at = Place(id); var had = Files(id).Select(f => new FileInfo(f)).ToList();
            foreach (string f in files) { var i = new FileInfo(f); if (had.Any(x => x.Name == i.Name && x.Length == i.Length)) continue; string to = NoteFiles.Place(at, i.Name), tmp = to + ".tmp"; try { File.Copy(f, tmp); File.SetCreationTimeUtc(tmp, DateTime.UtcNow); File.Move(tmp, to); } finally { if (File.Exists(tmp)) File.Delete(tmp); } } Tell();
        }
        public static void Tell() { var c = Changed; if (c != null) c(); }
        static string FileOf(string id, string name) { string f = Files(id).FirstOrDefault(x => Path.GetFileName(x) == name); if (f == null) throw No("Этого файла у задачи уже нет"); return f; } // только из списка самой задачи: чужой путь сюда не пройдёт
        // Просьбы телефона про содержимое задачи. null: просьба не отсюда.
        static Dictionary<string, object> Inside(string act, Dictionary<string, object> q, string id, Dictionary<string, string> live, ref bool known)
        {
            string sub = S(q, "sub"); known = true; if (act == "note") SetNote(id, S(q, "text"), q.ContainsKey("was") ? S(q, "was") : null); else if (act == "subadd") AddSub(id, S(q, "text"), Own(sub)); else if (act == "subset") SetSub(id, sub, q.ContainsKey("text") ? S(q, "text") : null, q.ContainsKey("done") ? S(q, "done") == "1" : (bool?)null); else if (act == "subdrop") DropSub(id, sub);
            else if (act == "attach") { var l = TagStore.Names(q, "files").Where(live.ContainsKey).Select(f => live[f]).ToList(); if (l.Count == 0) throw No("Этих записей в памяти уже нет."); Attach(id, l); } else if (act == "filedrop") { NoteFiles.Remove(FileOf(id, S(q, "name"))); Tell(); }
            else if (act == "file") { string f = FileOf(id, S(q, "name")); long n = new FileInfo(f).Length; if (n > BigFile) throw No("Файл больше 8 МБ, откройте его на компьютере."); return new Dictionary<string, object> { { "name", Path.GetFileName(f) }, { "size", n }, { "data", Convert.ToBase64String(File.ReadAllBytes(f)) } }; }
            else known = false; return null;
        }
        // Описание, подзадачи и файлы для сессии ИИ. files: что ещё приложить.
        public static string Extra(Card c, List<string> files)
        {
            var s = new List<string>(); string project = ProjectName(c.Project); if (project.Length > 0) s.Add("Проект: " + project); if (c.Hours > 0) s.Add("Оценка времени: " + Time(c.Hours)); if (c.Note.Length > 0) s.Add("Описание:\n" + c.Note); if (c.Subs.Count > 0) s.Add("Подзадачи:\n" + string.Join("\n", c.Subs.Select(x => (x.Done ? "[x] " : "[ ] ") + x.Text))); var all = files.Concat(NoteFiles.List(Place(c.Id))).ToList(); if (all.Count > 0) s.Add("Файлы к задаче, посмотри их:\n" + string.Join("\n", all.Select(x => "- " + x))); return string.Join("\n", s);
        }
    }

    class CardWindow : NeoWindow
    {
        static readonly Dictionary<string, CardWindow> open = new Dictionary<string, CardWindow>();
        public static void Open(string id, Window owner, bool time = false) { CardWindow w; if (!open.TryGetValue(id, out w)) { open[id] = w = new CardWindow(id); w.Closed += delegate { open.Remove(id); }; w.Show(); } w.Wake(); if (time) { w.mins.Focus(); w.mins.SelectAll(); } }
        // Сразу к названию нового проекта.
        public static void Project(string id, Window owner) { Open(id, owner); CardWindow w; if (open.TryGetValue(id, out w)) w.Fresh(true); }
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } }
        readonly string id; bool filling, closed; string subs = null, titled, noted; readonly StackPanel list = new StackPanel(); readonly TextBlock count = new TextBlock { FontSize = 15, Foreground = Brushes.White, Margin = new Thickness(4, 0, 0, 6) }, place = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 8) };
        readonly TextBox text = Big(60, 160, BoardStore.Most, "Задача"), note = Big(120, 420, BoardStore.LongNote, "Описание"), add = new TextBox { Height = 34, MaxLength = BoardStore.LongSub, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) }); readonly DispatcherTimer late = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; readonly PinStrip pins; readonly Button source = new Button { Content = "Открыть запись в памяти", Height = 30, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left }; readonly TextBox mins = new TextBox { Width = 78, Height = 32, FontSize = 14, MaxLength = 30, Padding = new Thickness(10, 0, 10, 0), ToolTip = "Минуты, например 90. Пусто: без оценки" }, hours = new TextBox { Width = 78, Height = 32, FontSize = 14, MaxLength = 30, Padding = new Thickness(10, 0, 10, 0), ToolTip = "Часы, например 1,5. Пусто: без оценки" }; readonly WrapPanel usual = new WrapPanel { Margin = new Thickness(0, 0, 0, 6), Tag = Isles.Fixed }; bool pairing, timed, minute = true; readonly TextBox born = new TextBox { Width = 180, Height = 28, FontSize = 13, MaxLength = BoardStore.Long, Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 8, 8), Visibility = Visibility.Collapsed }; readonly Button part = new Button { Height = 28, FontSize = 12.5, Margin = new Thickness(0, 0, 8, 8), ToolTip = "Назначить проект" }, col = new Button { Height = 28, FontSize = 12.5, Margin = new Thickness(0, 0, 8, 8), ToolTip = "Перенести в другую колонку" }; readonly Image shot = new Image { MaxHeight = 240, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand, ToolTip = "Открыть снимок" }; string shown;
        static TextBox Big(double min, double max, int most, string name) { var t = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, MinHeight = min, MaxHeight = max, MaxLength = most, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10, 8, 10, 8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 12) }; AutomationProperties.SetName(t, name); return t; }
        static TextBlock Head(string s) { return new TextBlock { Text = s, FontSize = 15, Foreground = Brushes.White, Margin = new Thickness(4, 0, 0, 6) }; }
        Card Mine { get { return BoardStore.Load().FirstOrDefault(c => c.Id == id); } }
        static string Live(Card c) { return c.File.Length == 0 ? null : MemoryStore.Load().Where(f => string.Equals(f.Name, c.File, StringComparison.OrdinalIgnoreCase)).Select(f => f.FullName).FirstOrDefault(); }

        public CardWindow(string id) : base("Задача", true)
        {
            this.id = id; Width = 620; Height = 760; MinWidth = 420; MinHeight = 420; Growable(); AutomationProperties.SetName(add, "Новая подзадача"); var p = new StackPanel { Margin = new Thickness(0, 0, 8, 0) }; pins = new PinStrip(this, () => new Note { File = BoardStore.Place(id), Text = "" }, s => true, s => { status.Text = s; BoardStore.Tell(); }) { What = "задачи", Side = 96, MaxHeight = 260 }; pins.Listen(p);
            p.Children.Add(place); var where = new WrapPanel { Tag = Isles.Fixed }; where.Children.Add(part); where.Children.Add(born); where.Children.Add(col); var clock = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Tag = Isles.Fixed }; clock.Children.Add(new TextBlock { Text = "Оценка времени", FontSize = 13, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 10, 0) }); Action<string> word = delegate(string s) { clock.Children.Add(new TextBlock { Text = s, FontSize = 13, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 8, 0) }); }; clock.Children.Add(mins); word("мин  ="); clock.Children.Add(hours); word("ч"); AutomationProperties.SetName(mins, "Оценка времени в минутах"); AutomationProperties.SetName(hours, "Оценка времени в часах");
            foreach (TextBox one in new[] { mins, hours }) { TextBox x = one; x.TextChanged += delegate { if (!pairing) Pair(x == mins); }; x.LostKeyboardFocus += delegate { Try(Hours); }; x.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Try(Hours); x.SelectAll(); } }; }
            foreach (double h in BoardStore.Spans) { double v = h; var b = new Button { Content = BoardStore.Time(v), Tag = v, Height = 28, FontSize = 12.5, Margin = new Thickness(0, 0, 6, 6) }; b.Click += delegate { Try(delegate { minute = true; Show(v); timed = true; Hours(); }); }; usual.Children.Add(b); }
            part.Click += delegate { Menu(part, true); }; col.Click += delegate { Menu(col, false); }; text.Margin = new Thickness(0, 0, 0, 8); p.Children.Add(text); p.Children.Add(where); p.Children.Add(clock); p.Children.Add(usual); AutomationProperties.SetName(born, "Название нового проекта");
            born.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Fresh(false); } else if (e.Key == Key.Enter) { e.Handled = true; Try(delegate { Card c = Mine; if (c == null) return; string made = BoardStore.AddProject(c.Flow, born.Text); BoardStore.SetProject(id, made); Fresh(false); status.Text = "Проект добавлен"; }); } }; p.Children.Add(shot); p.Children.Add(source); p.Children.Add(Head("Описание")); p.Children.Add(note); p.Children.Add(count); p.Children.Add(list); var plus = new Button { Content = "Добавить", Height = 34, Foreground = Brushes.White, Background = Deep, Margin = new Thickness(8, 0, 0, 0) }; var row = new DockPanel { Margin = new Thickness(0, 4, 0, 14), Tag = Isles.Fixed }; DockPanel.SetDock(plus, Dock.Right); row.Children.Add(plus); row.Children.Add(add); p.Children.Add(row); p.Children.Add(Head("Файлы и снимки")); p.Children.Add(pins);
            var give = new Button { Content = "В сессию ИИ", Height = 34, Foreground = Brushes.White, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Передать задачу со всем содержимым" }; give.Click += delegate { Try(delegate { Save(); Card c = Mine; if (c != null) App.Handoff(new List<Card> { c }, s => status.Text = s); }); };
            var all = new DockPanel(); DockPanel.SetDock(status, Dock.Bottom); DockPanel.SetDock(give, Dock.Bottom); all.Children.Add(status); all.Children.Add(give); all.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); Body = all; status.Text = "Всё сохраняется само";
            Action put = delegate { Try(delegate { BoardStore.AddSub(id, add.Text); add.Clear(); Fill(); add.Focus(); }); }; plus.Click += delegate { put(); }; add.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; put(); } };
            text.TextChanged += delegate { Late(); }; note.TextChanged += delegate { Late(); }; late.Tick += delegate { Try(Save); }; source.Click += delegate { Card c = Mine; string f = c == null ? null : Live(c); if (f != null) { App.ShowMemory(); App.MemoryFind(f); } }; shot.MouseLeftButtonUp += delegate { Try(delegate { if (shown != null) Actions.Start(shown, ""); }); };
            Action fresh = delegate { Dispatcher.BeginInvoke(new Action(delegate { if (!closed) Fill(); })); }; BoardStore.Changed += fresh; Closing += delegate { Try(Hours); Try(Save); }; Closed += delegate { closed = true; late.Stop(); BoardStore.Changed -= fresh; }; Fill(); pins.Fill();
        }
        // Минуты и часы показывают одно и то же время. Верным считаем то поле, в котором писали последним.
        double Told() { string s = (minute ? mins : hours).Text.Trim(); return BoardStore.HoursOf(minute && s.Length > 0 && s.All(ch => char.IsDigit(ch) || ch == ',' || ch == '.') ? s + " мин" : s); }
        void Pair(bool first) { minute = first; timed = true; string s = ""; double h = 0; try { h = Told(); s = first ? InHours(h) : InMinutes(h); } catch (Exception) { } pairing = true; (first ? hours : mins).Text = s; pairing = false; Mark(h); }
        void Show(double h) { pairing = true; mins.Text = InMinutes(h); hours.Text = InHours(h); pairing = false; Mark(h); }
        void Mark(double h) { foreach (Button b in usual.Children) { bool on = Math.Abs((double)b.Tag - h) < .005; if (on) { b.Foreground = Brushes.White; b.Background = Deep; } else { b.ClearValue(ForegroundProperty); b.ClearValue(BackgroundProperty); } } }
        static string InMinutes(double h) { return h > 0 ? Math.Round(h * 60).ToString("0") : ""; }
        static string InHours(double h) { return h > 0 ? h.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) : ""; }
        void Hours() { if (Mine == null || !timed) return; double h = Told(); timed = false; BoardStore.SetHours(id, h); Show(h); status.Text = h > 0 ? "Оценка: " + BoardStore.Time(h) : "Оценки времени нет"; }
        // Пока на доске нет ни одного проекта, выбирать не из чего: кнопки проекта нет.
        void Spot() { Card c = Mine; part.Visibility = born.Visibility != Visibility.Visible && c != null && BoardStore.HasProjects(c.Flow) ? Visibility.Visible : Visibility.Collapsed; }
        void Fresh(bool on) { born.Text = ""; born.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Spot(); if (on) { born.Focus(); status.Text = "Напишите название проекта и нажмите Enter"; } }
        void Menu(Button at, bool project)
        {
            Card c = Mine; Flow f = c == null ? null : BoardStore.Flows().FirstOrDefault(x => x.Id == c.Flow); if (f == null) return; var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; Action<string, Action> add = (s, a) => { var i = new MenuItem { Header = s }; i.Click += delegate { Try(a); }; m.Items.Add(i); };
            if (!project) foreach (Part x in f.Cols) { string k = x.Id; add((k == c.State ? "● " : "") + x.Name.Replace("_", "__"), delegate { if (k != c.State) BoardStore.SetState(id, k); }); } else { BoardStore.InProject(c, f, add); add("Новый проект…", delegate { Fresh(true); }); } m.IsOpen = true;
        }
        void Try(Action a) { try { a(); } catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; } }
        void Late() { if (filling) return; late.Stop(); late.Start(); }
        void Save()
        {
            late.Stop(); Card c = Mine; if (c == null) return; string n = note.Text.Replace("\r\n", "\n").TrimEnd(), t = text.Text.Trim(); if (n != noted) { BoardStore.SetNote(id, n, noted); noted = n; } if (!text.IsReadOnly && t.Length > 0 && t != titled) { BoardStore.SetText(id, t); titled = t; }
        }
        // Пока поле не дописано, чужие правки его не трогают.
        void Fill()
        {
            Card c; string f; try { c = Mine; f = c == null ? null : Live(c); } catch (Exception ex) { status.Text = ex.Message; return; } if (c == null) { Close(); return; } filling = true; string inside = BoardStore.ProjectName(c.Project); place.Text = BoardStore.FlowName(c.Flow) + (inside.Length > 0 ? " · " + inside : "") + " · " + BoardStore.Name(c.State); if (!timed) Show(c.Hours); Spot(); part.Content = "Проект: " + (inside.Length > 0 ? inside.Replace("_", "__") : "не выбран") + "  ▾"; col.Content = "Колонка: " + BoardStore.Name(c.State).Replace("_", "__") + "  ▾"; place.Foreground = new SolidColorBrush(BoardStore.Paint(c.State));
            string t = f != null ? BoardStore.Title(f) : c.Text; text.IsReadOnly = f != null; text.ToolTip = f != null ? "Текст берётся из записи памяти" : null; if (titled == null || text.Text.Trim() == titled) { if (text.Text.Trim() != t.Trim()) text.Text = t; titled = t.Trim(); } if (noted == null || note.Text.Replace("\r\n", "\n").TrimEnd() == noted) { if (noted != c.Note) note.Text = c.Note; noted = c.Note; } filling = false;
            source.Visibility = f != null ? Visibility.Visible : Visibility.Collapsed; string pic = f != null && MemoryStore.IsImage(f) ? f : null; if (pic != shown) { shown = pic; shot.Source = null; if (pic != null) try { var b = new BitmapImage(); using (var s = new FileStream(pic, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelHeight = 480; b.StreamSource = s; b.EndInit(); } b.Freeze(); shot.Source = b; } catch (Exception) { } } shot.Visibility = shot.Source == null ? Visibility.Collapsed : Visibility.Visible;
            string now = string.Join("\n", c.Subs.Select(x => x.Id + x.Done + x.Text)); if (now == subs) return; if (list.IsKeyboardFocusWithin && subs != null && Keyboard.FocusedElement is TextBox && c.Subs.Count == list.Children.Count) return; subs = now; count.Text = "Подзадачи" + (c.Subs.Count > 0 ? "  " + c.Subs.Count(x => x.Done) + " из " + c.Subs.Count : ""); list.Children.Clear(); foreach (SubTask x in c.Subs) list.Children.Add(Row1(x));
        }
        UIElement Row1(SubTask x)
        {
            var on = new CheckBox { IsChecked = x.Done, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) }; AutomationProperties.SetName(on, "Готово: " + x.Text); on.Click += delegate { Try(delegate { BoardStore.SetSub(id, x.Id, null, on.IsChecked == true); Fill(); }); };
            var t = new TextBox { Text = x.Text, Height = 32, MaxLength = BoardStore.LongSub, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, Opacity = x.Done ? .55 : 1, TextDecorations = x.Done ? TextDecorations.Strikethrough : null }; AutomationProperties.SetName(t, "Подзадача"); Action keep = delegate { Try(delegate { string s = t.Text.Trim(); if (s == x.Text) return; if (s.Length == 0) { t.Text = x.Text; return; } BoardStore.SetSub(id, x.Id, s, null); }); }; t.LostKeyboardFocus += delegate { keep(); }; t.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; keep(); add.Focus(); } };
            var no = new Button { Content = "✕", Width = 30, Height = 30, Padding = new Thickness(0), FontSize = 11, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Убрать подзадачу" }; AutomationProperties.SetName(no, "Убрать подзадачу " + x.Text); no.Click += delegate { Try(delegate { BoardStore.DropSub(id, x.Id); Fill(); }); }; var p = new DockPanel { Margin = new Thickness(0, 0, 0, 6), Tag = Isles.Fixed }; DockPanel.SetDock(on, Dock.Left); DockPanel.SetDock(no, Dock.Right); p.Children.Add(on); p.Children.Add(no); p.Children.Add(t); return p;
        }
    }
}
