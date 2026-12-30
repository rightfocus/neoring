// «Текстовый документ»: небольшое окно с текстом. Его можно закрепить на экране, а сохранённые документы открыть снова.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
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
    class TextPin { public string File = ""; public double X, Y, W, H; public bool Pin = true, Fold; public double Zoom = 1; } // открытый документ: какой, где стоит, закреплён ли поверх программ и свёрнут ли до названия, какого масштаба

    // Окошки, которые были открыты, после перезапуска возвращаются на свои места.
    // Документы лежат обычными файлами .txt в папке «Документы» рядом с программой. Первая строка файла: название.
    static class TextStore
    {
        public const int Most = 2000000;
        static string Root { get { return Path.GetDirectoryName(Config.Exe); } }
        public static string Dir { get { return Path.Combine(Root, "Документы"); } }
        static string PinFile { get { return Path.Combine(Root, "Texts.json"); } }
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        public static List<Note> All()
        {
            var l = new List<Note>(); if (!Directory.Exists(Dir)) return l;
            foreach (FileInfo f in new DirectoryInfo(Dir).GetFiles("*.txt").OrderByDescending(x => x.LastWriteTimeUtc)) try { l.Add(Read(f.FullName)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return l;
        }
        public static Note Read(string path) { return new Note { File = path, Text = File.ReadAllText(path, Encoding.UTF8) }; }
        public static void Save(Note n)
        {
            if (n.File == null)
            {
                Directory.CreateDirectory(Dir); string b = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")), p = b + ".txt"; for (int i = 2; File.Exists(p); i++) p = b + " (" + i + ").txt";
                File.WriteAllText(p, n.Text, Encoding.UTF8); n.File = p; return;
            }
            Directory.CreateDirectory(Dir); string tmp = n.File + ".tmp"; File.WriteAllText(tmp, n.Text, Encoding.UTF8); if (File.Exists(n.File)) File.Replace(tmp, n.File, null); else File.Move(tmp, n.File);
        }
        // Удалённый документ не стирается, а переезжает в подпапку.
        public static void Remove(Note n)
        {
            if (n.File == null || !File.Exists(n.File)) return; string bin = Path.Combine(Dir, "Удалённые"); Directory.CreateDirectory(bin); string to = Path.Combine(bin, Path.GetFileName(n.File)); if (File.Exists(to)) to = Path.Combine(bin, Guid.NewGuid().ToString("N") + ".txt"); File.Move(n.File, to);
        }
        // Чужой текстовый файл: UTF-8, а если это не он, то кодировка Windows.
        public static string Import(string path)
        {
            if (new FileInfo(path).Length > Most * 2L) throw new InvalidOperationException("файл слишком большой"); byte[] b = File.ReadAllBytes(path); string s;
            try { using (var r = new StreamReader(new MemoryStream(b), new UTF8Encoding(false, true), true)) s = r.ReadToEnd(); } catch (DecoderFallbackException) { s = Encoding.Default.GetString(b); }
            if (s.IndexOf('\0') >= 0) throw new InvalidOperationException("это не текстовый файл"); if (s.Length > Most) throw new InvalidOperationException("файл слишком большой"); return s;
        }
        public static List<TextPin> Pins()
        {
            try { if (!File.Exists(PinFile)) return new List<TextPin>(); return (Json.Deserialize<List<TextPin>>(File.ReadAllText(PinFile, Encoding.UTF8)) ?? new List<TextPin>()).Where(p => p != null && !string.IsNullOrEmpty(p.File) && p.File == Path.GetFileName(p.File) && File.Exists(Path.Combine(Dir, p.File))).ToList(); }
            catch (Exception) { return new List<TextPin>(); }
        }
        public static void Pins(List<TextPin> l)
        {
            string s = Json.Serialize(l), tmp = PinFile + ".tmp"; if (l.Count == 0 && !File.Exists(PinFile)) return; File.WriteAllText(tmp, s, Encoding.UTF8); if (File.Exists(PinFile)) File.Replace(tmp, PinFile, null); else File.Move(tmp, PinFile);
        }
    }

    // Документы на телефоне: те же самые, что здесь. Каждая правка приходит вместе с отпечатком текста (base), от которого её сделали.
    // Если текст с тех пор изменили на компьютере, не теряется ни один вариант: здешний остаётся, а присланный ложится рядом отдельным документом.
    static class TextLink
    {
        class Seen { public DateTime At; public long Size; public string Rev, Title, Line; }
        static readonly Dictionary<string, Seen> known = new Dictionary<string, Seen>(StringComparer.OrdinalIgnoreCase);
        static string S(D q, string k) { object v; return q.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
        static Exception No(string s) { return new InvalidOperationException(s); }
        static T Ui<T>(Func<T> f) { return Application.Current.Dispatcher.Invoke(f, DispatcherPriority.Normal, CancellationToken.None, TimeSpan.FromSeconds(20)); }
        public static string Flat(string s) { return s.Replace("\r\n", "\n").Replace('\r', '\n'); }
        static string Sum(string s) { ulong h = 14695981039346656037; foreach (char c in s) { h ^= c; h *= 1099511628211; } return h.ToString("x16"); }
        static string Rev(string text) { return Sum(Flat(text)); }
        static string PathOf(string id)
        {
            if (id.Length == 0 || id.Length > 120 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !id.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) throw No("Такого документа нет."); return Path.Combine(TextStore.Dir, id);
        }
        static FileInfo[] Files() { return Directory.Exists(TextStore.Dir) ? new DirectoryInfo(TextStore.Dir).GetFiles("*.txt").OrderByDescending(f => f.LastWriteTimeUtc).ToArray() : new FileInfo[0]; }
        static string Mark(FileInfo[] l) { return Sum(string.Join("|", l.Select(f => f.Name + f.LastWriteTimeUtc.Ticks + "." + f.Length))); }
        static Seen Look(FileInfo f)
        {
            Seen s; lock (known) if (known.TryGetValue(f.Name, out s) && s.At == f.LastWriteTimeUtc && s.Size == f.Length) return s;
            Note n = TextStore.Read(f.FullName); string t = Flat(n.Text), rest = t.IndexOf('\n') < 0 ? "" : t.Substring(t.IndexOf('\n') + 1); rest = Regex.Replace(rest.Length > 400 ? rest.Substring(0, 400) : rest, @"\s+", " ").Trim(); s = new Seen { At = f.LastWriteTimeUtc, Size = f.Length, Rev = Sum(t), Title = n.Title, Line = rest.Length > 120 ? rest.Substring(0, 120) : rest }; lock (known) known[f.Name] = s; return s;
        }
        static D Whole(string id, string text) { return new D { { "id", id }, { "rev", Rev(text) }, { "text", Flat(text) }, { "time", Reminder.Ms(File.GetLastWriteTimeUtc(PathOf(id))) } }; }
        public static D Phone(string act, D q)
        {
            if (act == "list") return List(S(q, "since"), S(q, "wait")); string id = S(q, "id"), rev = S(q, "base");
            if (act == "get") { string p = PathOf(id); if (!File.Exists(p)) throw No("Этого документа уже нет."); return Whole(id, TextStore.Read(p).Text); }
            if (act == "save") { string text = Flat(S(q, "text")); if (text.Length > TextStore.Most) throw No("Текст слишком длинный."); return Ui(() => Save(id, S(q, "key"), rev, text)); }
            if (act == "drop") return Ui(() => Drop(id, rev)); throw No("Эта версия NeoRing так не умеет.");
        }
        // Ждёт до wait секунд, пока что-нибудь изменится: правка с компьютера видна на телефоне почти сразу.
        static D List(string since, string wait)
        {
            double sec; double.TryParse(wait, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sec); DateTime end = DateTime.UtcNow.AddSeconds(Math.Max(0, Math.Min(10, sec))); FileInfo[] l; string now;
            for (; ; ) { l = Files(); now = Mark(l); if (now != since || DateTime.UtcNow >= end) break; Thread.Sleep(300); }
            if (now == since) return new D { { "rev", now }, { "same", true } }; var items = new List<D>();
            foreach (FileInfo f in l) try { Seen s = Look(f); items.Add(new D { { "id", f.Name }, { "title", s.Title }, { "line", s.Line }, { "rev", s.Rev }, { "time", Reminder.Ms(f.LastWriteTimeUtc) } }); } catch (IOException) { now = ""; } catch (UnauthorizedAccessException) { now = ""; } // не прочитался: в следующий раз спросят снова
            return new D { { "rev", now }, { "items", items } };
        }
        // Только в потоке окон. Открытое окно сначала записывает своё, чтобы сравнивать с последним текстом.
        static D Save(string id, string key, string rev, string text)
        {
            string p; bool made = id.Length == 0; if (made) { if (!Regex.IsMatch(key, "^[0-9a-f]{32}$")) throw No("Документ не сохранился: нет ключа."); if (text.Trim().Length == 0) throw No("Документ пустой."); id = "Телефон " + key.Substring(0, 16) + ".txt"; } // повтор той же просьбы попадёт в тот же документ
            p = PathOf(id); TextWindow w = TextWindow.Of(p); if (w != null && !w.Settle()) throw No("Документ сейчас не записывается на компьютере. Попробуйте ещё раз.");
            if (File.Exists(p))
            {
                string old = TextStore.Read(p).Text; if (Flat(old) == text) return Whole(id, old);
                if (Rev(old) != rev)
                {
                    // Тот же текст уже лежит рядом: значит, просьбу повторили.
                    string twin = Files().Where(f => f.Name != id).Where(f => { try { return Look(f).Rev == Sum(text); } catch (IOException) { return false; } }).Select(f => f.Name).FirstOrDefault(); if (twin == null) { var c = new Note { Text = Crlf(text) }; TextStore.Save(c); twin = Path.GetFileName(c.File); }
                    D both = Whole(id, old); both["copy"] = twin; return both;
                }
            }
            var n = new Note { File = p, Text = Crlf(text) }; TextStore.Save(n); if (w != null) w.Renew(n); return Whole(id, n.Text);
        }
        static string Crlf(string s) { return s.Replace("\n", "\r\n"); }
        static D Drop(string id, string rev)
        {
            string p = PathOf(id); TextWindow w = TextWindow.Of(p); if (w != null && !w.Settle()) throw No("Документ сейчас не записывается на компьютере. Попробуйте ещё раз."); if (!File.Exists(p)) return new D { { "gone", true } };
            string old = TextStore.Read(p).Text; if (Rev(old) != rev) { D now = Whole(id, old); now["kept"] = true; return now; } // на компьютере дописали: такой документ не удаляем
            TextStore.Remove(new Note { File = p }); if (w != null) w.Dropped(); return new D { { "gone", true } };
        }
    }

    class TextWindow : NeoWindow
    {
        static readonly List<TextWindow> all = new List<TextWindow>(); static DispatcherTimer save; static bool coming;
        const string Bare = "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'><ScrollViewer x:Name='PART_ContentHost' Background='#01000000' Padding='0' Margin='0'/></ControlTemplate>";
        const string Dot = "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Border x:Name='b' CornerRadius='11' Background='#01000000'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#3322E6FF'/></Trigger></ControlTemplate.Triggers></ControlTemplate>";
        const double Strip = 2 * NeoFrame.Pad + 44; // высота свёрнутого документа: одна строка с названием
        readonly TextBox name = Plain(15, false), edit = Plain(13.5, true);
        readonly TextBlock status = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)), Margin = new Thickness(0, 4, 14, 0), Visibility = Visibility.Collapsed };
        readonly DispatcherTimer auto = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }, calm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) }; readonly Button pin, fold; readonly StackPanel side = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed }; readonly Grid text = new Grid();
        Note note = new Note { Text = "" }; bool dirty, loading, folded, pulled; Rect seat = Rect.Empty; Point? grab; double tall;
        protected override bool Shrinks { get { return false; } } // и так маленький
        protected override bool Tiny { get { return true; } }

        static TextBox Plain(double size, bool many)
        {
            var x = new TextBox { Template = (ControlTemplate)Hue.Parse(Bare), FontSize = size, Height = double.NaN, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Brushes.White, CaretBrush = Brushes.White, MaxLength = many ? TextStore.Most : 200, AcceptsReturn = many, TextWrapping = many ? TextWrapping.Wrap : TextWrapping.NoWrap };
            if (many) { x.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; x.VerticalContentAlignment = VerticalAlignment.Top; } return x;
        }
        static Button Small1(string glyph, string tip, Action go)
        {
            var b = new Button { Template = (ControlTemplate)Hue.Parse(Dot), Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10.5, Width = 22, Height = 22, Foreground = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), Cursor = Cursors.Hand, Focusable = false, ToolTip = tip, VerticalAlignment = VerticalAlignment.Top }; AutomationProperties.SetName(b, tip); b.Click += delegate { go(); }; return b;
        }
        public TextWindow(Note n = null) : base("Документ", true)
        {
            Naked(); Width = 288; Height = 188; MinWidth = 180; MinHeight = 110; all.Add(this); if (n != null) note = n;
            Button more = null; more = Small1("\uE712", "Сохранённые документы и другие действия", delegate { Menu(more).IsOpen = true; }); pin = Small1("\uE718", "", delegate { Hold(!Pinned); }); var shut = Small1("\uE8BB", "Закрыть. Документ останется в сохранённых", Close); fold = Small1("\uE70E", "Свернуть до названия", delegate { Folded(!folded); }); Face();
            shut.FontSize = 9; side.Children.Add(more); side.Children.Add(pin); side.Children.Add(shut);
            AutomationProperties.SetName(name, "Название документа"); AutomationProperties.SetName(edit, "Текст документа"); name.ToolTip = "Название. Потяните, чтобы перенести заметку";
            var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.SizeAll }; DockPanel.SetDock(fold, Dock.Right); DockPanel.SetDock(side, Dock.Right); row.Children.Add(fold); row.Children.Add(side); row.Children.Add(Hinted(name, "Название"));
            var inside = new DockPanel { Margin = new Thickness(18, 14, 12, 12) }; DockPanel.SetDock(row, Dock.Top); DockPanel.SetDock(status, Dock.Bottom); text.Margin = new Thickness(0, 3, 6, 0); text.Children.Add(Hinted(edit, "Заметка, сохраняется сама")); inside.Children.Add(row); inside.Children.Add(status); inside.Children.Add(text);
            var corner = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 10 0 L 0 10 M 10 6 L 6 10"), Stroke = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), StrokeThickness = 1.8, Opacity = .75, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var grip = new Border { Child = corner, Background = Brushes.Transparent, Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6), Cursor = Cursors.SizeNWSE, ToolTip = "Потяните, чтобы поменять размер" }; System.Windows.Shell.WindowChrome.SetResizeGripDirection(grip, System.Windows.Shell.ResizeGripDirection.BottomRight); grips = grip;
            var card = new Grid(); card.Children.Add(new Border { CornerRadius = new CornerRadius(24), Background = new SolidColorBrush(Hue.Argb(0x40, 0x10, 0x2A, 0x3A)) }); card.Children.Add(new Border { CornerRadius = new CornerRadius(21), Margin = new Thickness(3), Background = new SolidColorBrush(Hue.Argb(0x70, 0x10, 0x2A, 0x3A)) }); card.Children.Add(new Border { CornerRadius = new CornerRadius(18), Margin = new Thickness(6), Background = new SolidColorBrush(Hue.Argb(0xEE, 0x0B, 0x16, 0x24)) }); card.Children.Add(inside); card.Children.Add(grip); Body = card;
            Fill(); name.TextChanged += delegate { Touch(); }; edit.TextChanged += delegate { Touch(); }; auto.Tick += delegate { Flush(); }; calm.Tick += delegate { calm.Stop(); status.Visibility = Visibility.Collapsed; };
            name.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter || e.Key == Key.Down) { e.Handled = true; if (folded) Folded(false); edit.Focus(); } };
            edit.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if ((e.Key == Key.Up || e.Key == Key.Back) && edit.SelectionLength == 0 && (e.Key == Key.Back ? edit.CaretIndex == 0 : edit.GetLineIndexFromCharacterIndex(edit.CaretIndex) <= 0)) { e.Handled = true; name.Focus(); name.CaretIndex = name.Text.Length; } };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (Flush() && note.File != null) Say("✓ Сохранено"); } };
            // Кнопки видны, только когда на окошко навели мышь: в остальное время это просто заметка.
            MouseEnter += delegate { side.Visibility = Visibility.Visible; }; MouseLeave += delegate { side.Visibility = Visibility.Collapsed; };
            // Окошко едет за любое место, а простой щелчок ставит туда курсор. Только в тексте, где уже пишут, мышь выделяет слова.
            card.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { bool own = grip.IsMouseOver || edit.IsMouseOver && (edit.IsKeyboardFocused && edit.Text.Length > 0 || Bar1(e.OriginalSource as DependencyObject)); grab = own || e.ClickCount > 1 ? (Point?)null : e.GetPosition(card); };
            card.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { grab = null; if (pulled) e.Handled = true; };
            card.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (grab == null) return; if (e.LeftButton != MouseButtonState.Pressed) { grab = null; return; } Vector v = e.GetPosition(card) - grab.Value; if (Math.Abs(v.X) < 5 && Math.Abs(v.Y) < 5) { e.Handled = true; return; }
                grab = null; e.Handled = true; pulled = true; try { Carry(e); } finally { pulled = false; if (Mouse.Captured != null) Mouse.Capture(null); }
            };
            Loaded += delegate { if (!Quiet) name.Focus(); }; LocationChanged += delegate { Seated(); }; SizeChanged += delegate { Seated(); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { if (!Flush() && !Confirm(this, status.Text + "\nЗакрыть документ и потерять последние правки?", "Закрыть")) e.Cancel = true; };
            Closed += delegate { auto.Stop(); calm.Stop(); all.Remove(this); Pins(); };
        }
        readonly Border grips;
        static bool Bar1(DependencyObject o) { while (o is Visual) { if (o is System.Windows.Controls.Primitives.ScrollBar) return true; o = VisualTreeHelper.GetParent(o); } return false; }
        // Свёрнутый документ: видно только название.
        void Folded(bool on)
        {
            if (on == folded) return; folded = on; text.Visibility = grips.Visibility = on ? Visibility.Collapsed : Visibility.Visible; if (on) { tall = Height; status.Visibility = Visibility.Collapsed; MinHeight = MaxHeight = Height = Big(Strip); } else { MaxHeight = double.PositiveInfinity; MinHeight = Big(110); Height = Math.Max(Big(110), tall); }
            fold.Content = on ? "\uE70D" : "\uE70E"; string t = on ? "Развернуть" : "Свернуть до названия"; fold.ToolTip = t; AutomationProperties.SetName(fold, t); Pins();
        }
        protected override void Rescaled(double was) { if (folded) tall = Big(2 * NeoFrame.Pad + (tall - 2 * NeoFrame.Pad) / was); }
        void Say(string s, bool stay = false) { status.Text = s; calm.Stop(); if (folded && !stay) return; status.Visibility = Visibility.Visible; if (!stay) calm.Start(); }
        void Hush2() { status.Text = ""; status.Visibility = Visibility.Collapsed; calm.Stop(); }
        static Grid Hinted(TextBox box, string text)
        {
            var t = new TextBlock { Text = text, FontSize = box.FontSize, Foreground = new SolidColorBrush(Hue.Rgb(0x6B, 0x8C, 0xA0)), IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis }; Hint.Follow(t, box); var g = new Grid { Cursor = Cursors.IBeam }; g.Children.Add(box); g.Children.Add(t); return g;
        }
        string Full1 { get { string a = name.Text.Trim(); return edit.Text.Length == 0 ? a : a + "\r\n" + edit.Text; } }
        void Fill() { int cut = note.Text.IndexOf('\n'); loading = true; name.Text = (cut < 0 ? note.Text : note.Text.Substring(0, cut)).TrimEnd('\r'); edit.Text = cut < 0 ? "" : note.Text.Substring(cut + 1); loading = false; dirty = false; Hush2(); }
        void Touch() { if (loading) return; dirty = true; auto.Stop(); auto.Start(); }
        bool Flush()
        {
            auto.Stop(); if (!dirty) return true; string s = Full1; if (note.File == null && s.Trim().Length == 0) { dirty = false; return true; }
            string was = note.Text; bool fresh = note.File == null; try { note.Text = s; TextStore.Save(note); dirty = false; if (status.Text.StartsWith("Не сохранилось")) Hush2(); if (fresh) Pins(); return true; } catch (Exception ex) { note.Text = was; Say("Не сохранилось: " + ex.Message, true); return false; }
        }
        bool Blank { get { return note.File == null && Full1.Trim().Length == 0; } }

        // ---- телефон меняет открытый документ ----
        public static TextWindow Of(string file) { return all.FirstOrDefault(x => x.note.File != null && string.Equals(x.note.File, file, StringComparison.OrdinalIgnoreCase)); }
        public bool Settle() { return Flush(); }
        public void Renew(Note n)
        {
            int at = edit.CaretIndex; string was = edit.Text; double y = edit.VerticalOffset; note = n; Fill(); string now = edit.Text; int same = 0, most = Math.Min(was.Length, now.Length); while (same < most && was[same] == now[same]) same++;
            if (at > same) at = Math.Max(same, at + now.Length - was.Length); edit.CaretIndex = Math.Max(0, Math.Min(now.Length, at)); edit.ScrollToVerticalOffset(y); Say("Обновлено с телефона");
        }
        public void Dropped() { auto.Stop(); dirty = false; note = new Note { Text = "" }; Close(); }

        // ---- меню ----
        ContextMenu Menu(Button at)
        {
            var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)];
            Action<string, Action> add = (s, a) => { var i = new MenuItem { Header = s.Replace("_", "__") }; i.Click += delegate { a(); }; m.Items.Add(i); };
            add("Новый документ", delegate { Fresh(); }); add("Открыть файл с компьютера…", Bring); if (!Blank) { add("Сохранить копию как…", Export); add("Удалить этот документ", Delete); }
            var l = new List<Note>(); try { l = TextStore.All().Where(n => n.File != note.File).Take(15).ToList(); } catch (Exception ex) { Say("Список не открылся: " + ex.Message); }
            if (l.Count > 0) { m.Items.Add(new MenuItem { Header = "Сохранённые документы:", IsEnabled = false }); foreach (Note n in l) { Note x = n; string t = x.Title.Trim(); add(t.Length > 42 ? t.Substring(0, 41) + "…" : t, delegate { Open(x.File); }); } }
            if (Directory.Exists(TextStore.Dir)) add("Показать папку с документами", delegate { Actions.Start("explorer.exe", "\"" + TextStore.Dir + "\""); }); return m;
        }
        // Пустое окно уже открыто: второе такое же ни к чему.
        public static TextWindow Fresh() { var w = all.FirstOrDefault(x => x.Blank); if (w == null) { w = new TextWindow(); w.Show(); } w.Wake(); return w; }
        public TextWindow Open(string file)
        {
            var w = all.FirstOrDefault(x => x.note.File != null && string.Equals(x.note.File, file, StringComparison.OrdinalIgnoreCase)); if (w != null) { w.Wake(); return w; }
            Note n; try { n = TextStore.Read(file); } catch (Exception ex) { Say("Не открылся: " + ex.Message); return null; }
            if (Blank) { note = n; Fill(); Pins(); return this; } w = new TextWindow(n); w.Show(); w.Wake(); return w;
        }
        void Bring() { var d = new Microsoft.Win32.OpenFileDialog { Title = "Какой текст открыть", Filter = "Текст|*.txt;*.md;*.log;*.csv|Все файлы|*.*" }; if (d.ShowDialog(this) == true) Bring(d.FileName); }
        // Открывается копия: сам файл на компьютере не меняется.
        void Bring(string path)
        {
            try { var n = new Note { Text = Path.GetFileNameWithoutExtension(path) + "\r\n" + TextStore.Import(path) }; TextStore.Save(n); var w = Open(n.File); if (w != null) w.Say("Это копия, сам файл не изменится"); } catch (Exception ex) { Say("Не открылся: " + ex.Message); }
        }
        void Export()
        {
            string t = name.Text.Trim(); foreach (char c in Path.GetInvalidFileNameChars()) t = t.Replace(c, ' '); var d = new Microsoft.Win32.SaveFileDialog { Title = "Куда сохранить копию", Filter = "Текст|*.txt", DefaultExt = ".txt", FileName = t.Trim().Length > 0 ? t.Trim() : "Документ" }; if (d.ShowDialog(this) != true) return;
            try { File.WriteAllText(d.FileName, Full1, Encoding.UTF8); Say("✓ Копия сохранена"); } catch (Exception ex) { Say("Копия не сохранилась: " + ex.Message); }
        }
        void Delete() { if (!Flush()) return; try { TextStore.Remove(note); } catch (Exception ex) { Say("Не удалилось: " + ex.Message); return; } note = new Note { Text = "" }; Fill(); Say("Перенесено в папку «Удалённые»"); Pins(); }

        // ---- закрепить: место и размер возвращаются после перезапуска ----
        void Face() { pin.Content = Pinned ? "\uE840" : "\uE718"; string s = Pinned ? "Закреплён на экране. Нажмите, чтобы отпустить" : "Закрепить на экране: останется, когда кольцо закроется"; pin.ToolTip = s; AutomationProperties.SetName(pin, s); }
        protected override bool PinShown { get { return false; } } protected override bool Movable { get { return false; } }
        void Hold(bool on) { Pinned = on; Face(); if (on) { Hold(); seat = new Rect(Left, Top, Width, folded ? tall : Height); } Pins(); }
        protected override void Settled() { Seated(); }
        void Seated() { if (!IsLoaded || Lent || Squeezed || Hidden || Moving || WindowState != WindowState.Normal || double.IsNaN(Left)) return; seat = new Rect(Left, Top, Width, folded ? tall : Height); Pins(); }
        static void Pins() { if (coming) return; if (save == null) { save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; save.Tick += delegate { save.Stop(); Pins1(); }; } save.Stop(); save.Start(); }
        static void Pins1()
        {
            foreach (TextWindow w in all) if (w.seat.IsEmpty && w.IsLoaded && !double.IsNaN(w.Left)) w.seat = new Rect(w.Left, w.Top, w.Width, w.folded ? w.tall : w.Height);
            try { TextStore.Pins(all.Where(w => w.note.File != null && !w.seat.IsEmpty).Select(w => new TextPin { File = Path.GetFileName(w.note.File), X = w.seat.X, Y = w.seat.Y, W = w.seat.Width, H = w.seat.Height, Pin = w.Pinned, Fold = w.folded, Zoom = w.Own }).ToList()); } catch (Exception ex) { App.Notify("Место документа не запомнилось", ex.Message); }
        }
        public static void Back()
        {
            coming = true; try
            {
                foreach (TextPin p in TextStore.Pins())
                {
                    Note n; try { n = TextStore.Read(Path.Combine(TextStore.Dir, p.File)); } catch (Exception) { continue; }
                    var w = new TextWindow(n) { Quiet = true, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual }; w.Born(p.Zoom); w.Width = Math.Max(w.MinWidth, Math.Min(4000, p.W)); w.Height = Math.Max(w.MinHeight, Math.Min(3000, p.H));
                    var v = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight); w.Left = Math.Max(v.Left - 20, Math.Min(v.Right - w.Width + 20, p.X)); w.Top = Math.Max(v.Top - 20, Math.Min(v.Bottom - w.Height + 20, p.Y));
                    // Незакреплённый документ ждёт кольца: появится вместе с ним на том же месте.
                    if (p.Pin) { w.Show(); if (p.Fold) w.Folded(true); w.Hold(true); }
                    else { w.Opacity = 0; w.Show(); if (p.Fold) w.Folded(true); w.Hold(); w.seat = new Rect(w.Left, w.Top, w.Width, p.H); TextWindow x = w; DependencyPropertyChangedEventHandler h = null; h = delegate { if (x.IsVisible) return; x.IsVisibleChanged -= h; x.Opacity = 1; }; x.IsVisibleChanged += h; w.Away(); }
                }
            }
            finally { coming = false; }
        }
    }
}
