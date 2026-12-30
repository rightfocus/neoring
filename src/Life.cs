// Окно «Улучшить свою жизнь»: заметки и подсказки ИИ.
// ИИ работает через установленную программу Claude Code (claude.exe) и аккаунт, в который вошёл пользователь.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    class Note
    {
        public string Disk; public DateTime Seen; // что и когда лежало в файле: его мог поправить телефон
        public string File, Text;
        public string Title
        {
            get
            {
                string s = (Text ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0);
                s = (s ?? "").TrimStart('☐', '☑', '•', ' '); return s.Length > 0 ? s : "Новая страница";
            }
        }
    }

    // Каждая заметка хранится отдельным текстовым файлом в папке Notes рядом с программой.
    static class NoteStore
    {
        static readonly string Dir = Path.Combine(Path.GetDirectoryName(Config.Exe), "Notes");
        public static List<Note> Load()
        {
            if (!Directory.Exists(Dir)) return new List<Note>();
            return new DirectoryInfo(Dir).GetFiles("*.txt").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => new Note { File = f.FullName, Text = File.ReadAllText(f.FullName, Encoding.UTF8) }).ToList();
        }
        public static void Save(Note n)
        {
            if (n.File == null)
            {
                if (n.Text.Trim().Length == 0) return;
                Directory.CreateDirectory(Dir);
                string b = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")), p = b + ".txt";
                for (int i = 2; File.Exists(p); i++) p = b + " (" + i + ").txt";
                n.File = p;
            }
            // Сначала во временный файл, чтобы сбой посреди записи не испортил заметку.
            string tmp = n.File + ".tmp";
            File.WriteAllText(tmp, n.Text, Encoding.UTF8);
            if (File.Exists(n.File)) File.Replace(tmp, n.File, null); else File.Move(tmp, n.File);
        }
        // Удалённые заметки не стираются, а переносятся в подпапку.
        public static void Remove(Note n)
        {
            if (n.File == null || !File.Exists(n.File)) return;
            string bin = Path.Combine(Dir, "Удалённые");
            Directory.CreateDirectory(bin);
            string to = Path.Combine(bin, Path.GetFileName(n.File));
            if (File.Exists(to)) to = Path.Combine(bin, Guid.NewGuid().ToString("N") + ".txt");
            File.Move(n.File, to); NoteFiles.Follow(n.File, to);
        }
    }

    static class Ai
    {
        const string Rules = "Ты добрый и практичный помощник в маленьком окне на рабочем столе. Пользователь пишет заметки и вопросы о том, как улучшить свою жизнь. "
            + "Отвечай на языке пользователя, тепло и по делу: сначала главное, затем до пяти конкретных небольших шагов, первый из которых можно сделать сегодня. Обычно хватает 80-150 слов. "
            + "Если не хватает важных сведений, задай один уточняющий вопрос. Не льсти и не выдумывай факты. Не угадывай пол пользователя, выбирай нейтральные формулировки. "
            + "В вопросах здоровья, права и денег честно говори, когда нужен специалист. Если человек пишет о намерении навредить себе или об опасности, мягко и прямо предложи сейчас же обратиться в местную экстренную службу или к близкому человеку. "
            + "Пиши обычным текстом без разметки Markdown, списки начинай с тире.";

        public class Result { public bool Ok, NeedLogin; public string Text; }

        // Картинка (image/jpeg) или PDF, которые ИИ увидит вместе с вопросом.
        public class Part { public string Type; public byte[] Data; }
        // who: кто отвечает; null означает общий выбор программы.
        public static bool IsGrok(string who) { return (who ?? Config.Ai) == "grok"; }
        static bool Grok { get { return IsGrok(null); } }
        public static string NameOf(string who) { return IsGrok(who) ? "Grok" : "Claude"; }
        public static string Name { get { return NameOf(null); } }
        public static string Site { get { return Grok ? "https://grok.com/" : "https://claude.ai/new"; } }
        public static event Action Changed;
        // Выбор, кто отвечает. Один на всю программу.
        public static ComboBox Picker(Window w)
        {
            var c = new ComboBox { Width = 104, ToolTip = "Кто отвечает" }; c.Items.Add("Claude"); c.Items.Add("Grok"); System.Windows.Automation.AutomationProperties.SetName(c, "Кто отвечает");
            Action sync = delegate { c.SelectedIndex = Grok ? 1 : 0; }; sync();
            c.SelectionChanged += delegate
            {
                string now = c.SelectedIndex == 1 ? "grok" : "claude"; if (now == Config.Ai) return;
                Config.Ai = now; try { Config.Save(); } catch (Exception ex) { App.Notify("Выбор не сохранился", ex.Message); }
                if (Changed != null) Changed();
            };
            Changed += sync; w.Closed += delegate { Changed -= sync; }; return c;
        }
        public static string Exe(string who = null)
        {
            if (who == "cursor") return CursorKit.Find(); if (IsGrok(who)) return NeoRing.Grok.Exe();
            string p = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? "", @".local\bin\claude.exe");
            if (File.Exists(p)) return p;
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                try { p = Path.Combine(d.Trim().Trim('"'), "claude.exe"); if (File.Exists(p)) return p; } catch (ArgumentException) { }
            return null;
        }
        static ProcessStartInfo Info(string args, string who)
        {
            var si = new ProcessStartInfo(Exe(who), args) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
            // Используем именно вход пользователя, а не настройки, случайно унаследованные от другой программы.
            foreach (string k in si.EnvironmentVariables.Keys.Cast<string>().ToList())
                if (k.StartsWith("claude", StringComparison.OrdinalIgnoreCase) || k.StartsWith("anthropic", StringComparison.OrdinalIgnoreCase)) si.EnvironmentVariables.Remove(k);
            return si;
        }
        public static ProcessStartInfo Hidden(string args, string who)
        {
            var si = Info(args, who);
            si.CreateNoWindow = true; si.RedirectStandardInput = si.RedirectStandardOutput = si.RedirectStandardError = true;
            si.StandardOutputEncoding = si.StandardErrorEncoding = new UTF8Encoding(false);
            return si;
        }
        public static bool LoggedIn(string who = null)
        {
            bool grok = IsGrok(who);
            if (Exe(who) == null) return false; if (who == "cursor") return CursorKit.LoggedIn();
            using (var p = Process.Start(Hidden(grok ? "models" : "auth status", who)))
            {
                p.StandardInput.Close();
                var err = p.StandardError.ReadToEndAsync();
                var o = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(20000)) { p.Kill(); return false; }
                return grok ? p.ExitCode == 0 && Regex.IsMatch(o.Result + err.Result, "you are logged in|XAI_API_KEY", RegexOptions.IgnoreCase) : Regex.IsMatch(o.Result, "\"loggedIn\"\\s*:\\s*true");
            }
        }
        public static Process Login(string who = null) { App.CloseRing(); return Process.Start(Info(who == "cursor" ? "login" : IsGrok(who) ? "login --oauth" : "auth login", who)); }

        static readonly System.Web.Script.Serialization.JavaScriptSerializer Json = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public static string Pack(string prompt, IEnumerable<Part> parts)
        {
            var content = parts.Select(p => (object)new { type = p.Type == "application/pdf" ? "document" : "image", source = new { type = "base64", media_type = p.Type, data = Convert.ToBase64String(p.Data) } }).ToList();
            content.Add(new { type = "text", text = prompt });
            return Json.Serialize(new { type = "user", message = new { role = "user", content = content } }) + "\n";
        }
        // Ответ приходит строками JSON, итог лежит в последней строке типа result.
        static string Unpack(string lines, out bool failed)
        {
            failed = true;
            foreach (string s in lines.Split('\n').Reverse())
            {
                Dictionary<string, object> d;
                try { d = Json.DeserializeObject(s) as Dictionary<string, object>; } catch (ArgumentException) { continue; }
                object t, e, r;
                if (d == null || !d.TryGetValue("type", out t) || (t as string) != "result") continue;
                failed = d.TryGetValue("is_error", out e) && true.Equals(e);
                return d.TryGetValue("result", out r) ? ((r as string) ?? "").Trim() : "";
            }
            return lines;
        }
        // jpg: снимок окна, который ИИ увидит вместе с вопросом.
        public static Result Ask(string prompt, Action<Process> started, string rules = null, byte[] jpg = null) { return Ask(prompt, started, rules, jpg == null ? new List<Part>() : new List<Part> { new Part { Type = "image/jpeg", Data = jpg } }, null); }
        public static Result Ask(string prompt, Action<Process> started, string rules, List<Part> parts, string who)
        {
            parts = parts ?? new List<Part>(); if (IsGrok(who)) return NeoRing.Grok.Ask(Hidden("", who), prompt, started, rules ?? Rules, parts);
            bool plain = parts.Count == 0;
            // --tools "" отключает все инструменты: ИИ только отвечает текстом и не трогает файлы на компьютере.
            using (var p = Process.Start(Hidden("-p --model opus --effort medium --tools \"\" --safe-mode --strict-mcp-config --no-session-persistence " + (plain ? "--output-format text" : "--input-format stream-json --output-format stream-json --verbose") + " --system-prompt \"" + (rules ?? Rules) + "\"", who)))
            {
                started(p);
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                try
                {
                    byte[] b = new UTF8Encoding(false).GetBytes(plain ? prompt : Pack(prompt, parts));
                    p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Flush(); p.StandardInput.Close();
                }
                catch (IOException) { } // программа завершилась раньше: причина будет в её выводе
                if (!p.WaitForExit(180000)) { p.Kill(); return new Result { Text = "Ответ не пришёл за три минуты. Проверьте интернет и попробуйте ещё раз." }; }
                string text = o.Result.Trim(), err = e.Result.Trim(); bool failed = false;
                if (!plain) text = Unpack(text, out failed);
                if (p.ExitCode == 0 && !failed && text.Length > 0) return new Result { Ok = true, Text = text };
                string all = (text + "\n" + err).Trim();
                bool login = Regex.IsMatch(all, "not logged in|/login|authenticat|401", RegexOptions.IgnoreCase);
                if (all.Length > 400) all = all.Substring(0, 400) + "…";
                return new Result { NeedLogin = login, Text = login ? "Нужно войти в аккаунт Claude." : "Claude не смог ответить. " + all };
            }
        }
    }

    class Life : NeoWindow
    {
        static Color Cy { get { return Hue.Rgb(0x22, 0xE6, 0xFF); } }
        static Color Mg { get { return Hue.Rgb(0xFF, 0x3D, 0xA8); } }
        static Color Dim { get { return Hue.Rgb(0x8F, 0xB4, 0xC8); } }
        readonly ListBox list = new ListBox();
        // Страница: первая строка файла — название, остальное — текст.
        readonly TextBox title = new TextBox { FontSize = 20, Height = 44, MaxLength = 200, Margin = new Thickness(0, 0, 0, 8) };
        readonly TextBox edit = Area();
        readonly TextBox ask = Area();
        readonly StackPanel chat = new StackPanel();
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly Button send = new Button { Content = "Спросить", Width = 110, Padding = new Thickness(0) };
        readonly Button hint = new Button { Content = "Спросить ИИ", ToolTip = "ИИ прочитает эту страницу и даст подсказку", Padding = new Thickness(10, 0, 10, 0) };
        readonly CheckBox useNote = new CheckBox { Content = "Показать ИИ открытую страницу" };
        readonly Border connect = new Border { CornerRadius = NeoWindow.Round, Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
        readonly TextBlock connectText = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
        readonly Button login = new Button { Content = "Подключить Claude", Margin = new Thickness(0, 0, 8, 0) };
        readonly TextBlock status = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        readonly DispatcherTimer autosave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        readonly List<string[]> history = new List<string[]>();
        Note current; bool loading, dirty, stopped; Process running; bool busy;

        static TextBox Area() { return new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; }
        static Brush Br(Color c) { return new SolidColorBrush(c); }
        static TextBlock Head(string s) { return Plate(new TextBlock { Text = s, FontSize = 16, Margin = new Thickness(0, 0, 0, 10), Foreground = Br(Cy), HorizontalAlignment = HorizontalAlignment.Left }); }

        readonly Grid grid = new Grid();
        readonly DockPanel right = new DockPanel();
        readonly Button pages = new Button { Content = "Мои страницы", Margin = new Thickness(0, 0, 0, 10) };
        Action place; bool aiMode; PinStrip pins;

        public Life(bool ai) : base("", true)
        {
            Height = 660; MinHeight = 480;
            list.Background = Brushes.Transparent; list.BorderThickness = new Thickness(0); ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            edit.FontSize = 15; connect.Background = Calm; Plate(status); status.Foreground = Br(Dim);

            var add = new Button { Content = "+ Новая страница", Height = 40, FontSize = 16, Margin = new Thickness(0, 0, 0, 10), Foreground = Brushes.White, Background = Br(Hue.Rgb(0x5C, 0x1E, 0x46)), BorderBrush = Br(Mg) };
            var left = new DockPanel(); Dock(left, add, System.Windows.Controls.Dock.Top); left.Children.Add(list);

            var del = new Button { Content = "\uE74D", FontFamily = new FontFamily("Segoe MDL2 Assets"), Padding = new Thickness(9, 0, 9, 0), ToolTip = "Удалить страницу (она останется в папке «Удалённые»)" };
            var task = new Button { Content = "☐ Дело", Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Строка с галочкой. Щёлкните по квадратику, когда сделано" };
            var item = new Button { Content = "• Список", Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Строка списка" };
            System.Windows.Automation.AutomationProperties.SetName(del, "Удалить страницу"); System.Windows.Automation.AutomationProperties.SetName(title, "Название страницы"); System.Windows.Automation.AutomationProperties.SetName(edit, "Текст страницы");
            var bar = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
            Dock(bar, task, System.Windows.Controls.Dock.Left); Dock(bar, item, System.Windows.Controls.Dock.Left); Dock(bar, hint, System.Windows.Controls.Dock.Left); Dock(bar, del, System.Windows.Controls.Dock.Right);
            var mid = new DockPanel(); Dock(mid, bar, System.Windows.Controls.Dock.Bottom);
            pins = new PinStrip(this, () => current, Named1, s => { status.Text = s; }); Dock(mid, pins, System.Windows.Controls.Dock.Bottom); pins.Listen(mid);
            status.HorizontalAlignment = HorizontalAlignment.Right; status.VerticalAlignment = VerticalAlignment.Bottom; status.Margin = new Thickness(0, 0, 12, 8); status.IsHitTestVisible = false;
            Dock(mid, Hinted(title, "Название страницы", null), System.Windows.Controls.Dock.Top); mid.Children.Add(Hinted(edit, "Просто начните писать…\nВсё сохраняется само.", status));
            task.Click += delegate { Mark("☐ "); }; item.Click += delegate { Mark("• "); };
            title.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter || e.Key == Key.Down) { e.Handled = true; edit.Focus(); } };
            edit.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && NextLine()) e.Handled = true; };
            edit.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (Tick(e.GetPosition(edit))) e.Handled = true; };
            var site = new Button { Content = "Спросить на сайте" };
            var cb = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; cb.Children.Add(login); cb.Children.Add(site);
            var cs = new StackPanel(); cs.Children.Add(connectText); cs.Children.Add(cb); connect.Child = cs;
            ask.Height = 84;
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            Dock(row, send, System.Windows.Controls.Dock.Right); row.Children.Add(useNote);
            var top = new DockPanel(); pages.Click += delegate { SetMode(false); }; Dock(top, pages, System.Windows.Controls.Dock.Right);
            var who = Ai.Picker(this); who.Margin = new Thickness(8, 0, 8, 10); Dock(top, who, System.Windows.Controls.Dock.Right);
            // Новому собеседнику прежний разговор не передаём.
            Action other = delegate { history.Clear(); login.Content = "Подключить " + Ai.Name; Bubble("Теперь отвечает " + Ai.Name + ". Разговор начинается заново.", false, false); connect.Visibility = Visibility.Collapsed; CheckLogin(); };
            Ai.Changed += other; Closed += delegate { Ai.Changed -= other; }; login.Content = "Подключить " + Ai.Name;
            top.Children.Add(Head("Спросить ИИ"));
            Dock(right, top, System.Windows.Controls.Dock.Top); Dock(right, connect, System.Windows.Controls.Dock.Top);
            Dock(right, row, System.Windows.Controls.Dock.Bottom); Dock(right, ask, System.Windows.Controls.Dock.Bottom);
            scroll.Content = chat; scroll.Margin = new Thickness(0, 0, 0, 10); right.Children.Add(scroll);

            var g = grid;
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(mid, 1); Grid.SetColumn(right, 2); mid.Margin = new Thickness(16, 0, 0, 0); right.Margin = new Thickness(20, 0, 0, 0);
            g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
            // Узкое окно (рядом с кольцом): в заметках список сверху, страница под ним; в «Улучшить жизнь» только разговор с ИИ.
            place = delegate
            {
                double w = Plain(double.IsNaN(Width) ? ActualWidth : Width); bool slim = !aiMode && w < 620, talk = aiMode && w < 900; var star = new GridLength(1, GridUnitType.Star); var zero = new GridLength(0);
                left.Visibility = mid.Visibility = talk ? Visibility.Collapsed : Visibility.Visible; right.Visibility = aiMode ? Visibility.Visible : Visibility.Collapsed; pages.Visibility = talk ? Visibility.Visible : Visibility.Collapsed;
                g.RowDefinitions[0].Height = slim ? new GridLength(150) : star; g.RowDefinitions[1].Height = slim ? star : zero;
                g.ColumnDefinitions[0].Width = talk ? zero : new GridLength(210); g.ColumnDefinitions[1].Width = talk ? zero : star; g.ColumnDefinitions[2].Width = aiMode ? star : zero;
                Grid.SetColumnSpan(left, slim ? 3 : 1); Grid.SetRow(mid, slim ? 1 : 0); Grid.SetColumn(mid, slim ? 0 : 1); Grid.SetColumnSpan(mid, slim ? 3 : 1);
                mid.Margin = slim ? new Thickness(0, 12, 0, 0) : new Thickness(16, 0, 0, 0); right.Margin = new Thickness(talk ? 0 : 20, 0, 0, 0);
            };
            SizeChanged += delegate { place(); };
            g.Children.Add(left); g.Children.Add(mid); g.Children.Add(right);
            Body = g;

            Bubble("Напишите, что хочется изменить или что беспокоит, и получите несколько небольших шагов. Enter — отправить, Shift+Enter — новая строка.", false, false);

            try { foreach (Note n in NoteStore.Load()) list.Items.Add(Row(n)); } catch (Exception ex) { status.Text = "Заметки не прочитались: " + ex.Message; }
            list.SelectionChanged += delegate { var i = list.SelectedItem as ListBoxItem; if (i != null) Show((Note)i.Tag); };
            if (ai && list.Items.Count > 0) list.SelectedIndex = 0; else NewNote(); // заметки открываются сразу с чистой страницы

            add.Click += delegate { NewNote(); title.Focus(); };
            del.Click += delegate { Delete(); };
            TextChangedEventHandler typed = delegate
            {
                if (loading) return;
                dirty = true; current.Text = title.Text.Length == 0 && edit.Text.Length == 0 ? "" : title.Text + "\r\n" + edit.Text; status.Text = "Сохраняю…"; Relabel(); autosave.Stop(); autosave.Start();
            };
            title.TextChanged += typed; edit.TextChanged += typed;
            autosave.Tick += delegate { Flush(); };
            hint.Click += delegate
            {
                if (current.Text.Trim().Length == 0) { status.Text = "Сначала напишите что-нибудь"; edit.Focus(); return; }
                Send("Дай подсказку к моей странице «" + current.Title + "»", true);
            };
            send.Click += delegate { if (busy) Stop(); else SendTyped(); };
            ask.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; if (!busy) SendTyped(); } };
            login.Click += delegate { Login(); };
            site.Click += delegate
            {
                string q = ask.Text.Trim();
                try { if (q.Length > 0) Clipboard.SetText(q); App.CloseRing(); Process.Start(Ai.Site); connectText.Text = q.Length > 0 ? "Вопрос скопирован: на сайте нажмите Ctrl+V и Enter." : "Сайт открыт, задайте вопрос там."; }
                catch (Exception ex) { connectText.Text = "Не получилось: " + ex.Message; }
            };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!Flush() && Confirm(this, "Заметка не сохранилась. Закрыть окно и потерять изменения?", "Закрыть") == false) { e.Cancel = true; return; }
                Stop();
            };
            SetMode(ai);
            Loaded += delegate { if (!ShowActivated) return; if (aiMode) ask.Focus(); else edit.Focus(); };
        }
        static void Dock(DockPanel p, UIElement e, Dock d) { DockPanel.SetDock(e, d); p.Children.Add(e); }

        // Одно окно в двух видах: только заметки или заметки вместе с ИИ. Так правки заметок не расходятся.
        public void SetMode(bool ai)
        {
            double before = Width;
            aiMode = ai;
            Caption(ai ? "Улучшить свою жизнь" : "Заметки");
            MinWidth = Big(440); Width = Math.Min(Big(ai ? 1120 : 740), SystemParameters.WorkArea.Width); place();
            if (IsLoaded) { Left -= (Width - before) / 2; Arrange(); place(); }
            if (ai) Dispatcher.BeginInvoke(new Action(CheckLogin)); // через очередь окна, чтобы после await вернуться в его поток
        }

        // ---- заметки ----
        static ListBoxItem Row(Note n) { return new ListBoxItem { Tag = n, Content = Label(n) }; }
        static TextBlock Label(Note n) { return new TextBlock { Foreground = System.Windows.Media.Brushes.White, Text = n.Title, TextTrimming = TextTrimming.CharacterEllipsis }; }
        void Show(Note n)
        {
            if (n == current) return;
            Flush();
            int cut = n.Text.IndexOf('\n');
            loading = true; current = n; title.Text = (cut < 0 ? n.Text : n.Text.Substring(0, cut)).TrimEnd('\r'); edit.Text = cut < 0 ? "" : n.Text.Substring(cut + 1); loading = false; status.Text = "Сохраняется сама"; pins.Fill();
        }
        // К пустой странице добавляют файл: она получает его имя и сохраняется.
        bool Named1(string name) { if (current.Text.Trim().Length == 0) title.Text = name; else if (current.File == null) dirty = true; return Flush() && current.File != null; }
        void Relabel() { foreach (ListBoxItem i in list.Items) if (i.Tag == current) i.Content = Label(current); }
        // Поле с бледной подсказкой, пока в нём пусто.
        static Grid Hinted(TextBox box, string text, UIElement over)
        {
            var t = new TextBlock { Text = text, FontSize = box.FontSize, Foreground = Br(Hue.Rgb(0x6B, 0x8C, 0xA0)), IsHitTestVisible = false }; if (box.AcceptsReturn) t.LineHeight = box.FontSize * 1.6;
            Hint.Follow(t, box);
            var g = new Grid(); g.Children.Add(box); g.Children.Add(t); if (over != null) g.Children.Add(over); return g;
        }
        // ---- галочки и списки: это обычные знаки в тексте, поэтому файл остаётся простым ----
        int LineStart(int at) { return at == 0 ? 0 : edit.Text.LastIndexOf('\n', at - 1) + 1; }
        string Prefix(int start) { string s = edit.Text.Substring(start, Math.Min(2, edit.Text.Length - start)); return s == "☐ " || s == "☑ " || s == "• " ? s : ""; }
        void Put(int at, int cut, string s, int caret) { edit.Select(at, cut); edit.SelectedText = s; edit.Select(caret, 0); }
        // Сделать текущую строку делом или пунктом; повторное нажатие убирает значок.
        void Mark(string sign)
        {
            int at = edit.CaretIndex, start = LineStart(at); string old = Prefix(start);
            string now = old == sign || old == "☑ " && sign == "☐ " ? "" : sign;
            Put(start, old.Length, now, Math.Max(start + now.Length, at + now.Length - old.Length)); edit.Focus();
        }
        // Enter продолжает список, а на пустом пункте заканчивает его.
        bool NextLine()
        {
            int at = edit.CaretIndex, start = LineStart(at); string old = Prefix(start);
            if (old.Length == 0 || at < start + old.Length || edit.SelectionLength > 0) return false;
            int end = edit.Text.IndexOfAny(new[] { '\r', '\n' }, start); if (end < 0) end = edit.Text.Length;
            if (edit.Text.Substring(start + old.Length, end - start - old.Length).Trim().Length == 0) { Put(start, end - start, "", start); return true; }
            string add = "\r\n" + (old == "• " ? old : "☐ "); Put(at, 0, add, at + add.Length); return true;
        }
        bool Tick(Point p)
        {
            int i = edit.GetCharacterIndexFromPoint(p, false);
            if (i < 0 || i != LineStart(i) || edit.Text[i] != '☐' && edit.Text[i] != '☑') return false;
            int caret = edit.CaretIndex; Put(i, 1, edit.Text[i] == '☐' ? "☑" : "☐", caret); return true;
        }
        void NewNote()
        {
            var empty = list.Items.Cast<ListBoxItem>().FirstOrDefault(i => string.IsNullOrWhiteSpace(((Note)i.Tag).Text) && !NoteFiles.Any((Note)i.Tag));
            if (empty == null) { empty = Row(new Note { Text = "" }); list.Items.Insert(0, empty); }
            list.SelectedItem = empty;
        }
        bool Flush()
        {
            autosave.Stop();
            if (!dirty) return true;
            try
            {
                NoteStore.Save(current); dirty = false; status.Text = "✓ Сохранено, страница сохраняется сама";
                Relabel();
                return true;
            }
            catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; return false; }
        }
        void Delete()
        {
            autosave.Stop();
            try { if (dirty) Flush(); NoteStore.Remove(current); } catch (Exception ex) { status.Text = "Не удалилось: " + ex.Message; return; }
            dirty = false;
            var item = list.Items.Cast<ListBoxItem>().First(i => i.Tag == current);
            list.Items.Remove(item);
            if (list.Items.Count > 0) list.SelectedIndex = 0; else NewNote();
            status.Text = "Перенесено в папку «Удалённые»";
        }

        // ---- ИИ ----
        void Bubble(string text, bool mine, bool canSave)
        {
            var t = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, BorderThickness = new Thickness(0), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Padding = new Thickness(0) };
            var p = new StackPanel(); p.Children.Add(t);
            if (canSave)
            {
                var b = new Button { Content = "Сохранить страницей", Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                b.Click += delegate
                {
                    if (!Flush()) return;
                    var n = new Note { Text = text };
                    try { NoteStore.Save(n); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; return; }
                    var r = Row(n); list.Items.Insert(0, r); list.SelectedItem = r; b.Content = "Сохранено"; b.IsEnabled = false;
                };
                p.Children.Add(b);
            }
            chat.Children.Add(new Border { Child = p, Background = mine ? NeoWindow.Mine : NeoWindow.Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(mine ? 40 : 0, 0, mine ? 6 : 40, 10) });
            scroll.ScrollToEnd();
        }
        void SendTyped()
        {
            string q = ask.Text.Trim();
            if (q.Length == 0) { ask.Focus(); return; }
            Send(q, useNote.IsChecked == true);
        }
        public void Give(string q, byte[] jpg)
        {
            if (busy) { ask.Text = q; Bubble("Я ещё отвечаю на прошлый вопрос. Этот промт ждёт в поле ниже." + (jpg == null ? "" : " Снимок отправьте ещё раз из памяти."), false, false); return; }
            Send(q, false, jpg);
        }
        async void Send(string q, bool withNote, byte[] jpg = null)
        {
            if (busy) return;
            if (!aiMode) SetMode(true);
            if (Ai.Exe() == null || connect.Visibility == Visibility.Visible) { if (ask.Text.Trim().Length == 0) ask.Text = q; ShowConnect("Чтобы ИИ ответил здесь, подключите " + Ai.Name + "."); return; }
            var sb = new StringBuilder();
            foreach (var h in history.Skip(Math.Max(0, history.Count - 6))) sb.Append("Пользователь: ").Append(h[0]).Append("\n\nТы: ").Append(h[1]).Append("\n\n");
            string full = q;
            if (withNote && current.Text.Trim().Length > 0) full += "\n\nМоя страница заметок:\n" + current.Text.Trim();
            string prompt = sb.Length > 0 ? "Предыдущий разговор:\n\n" + sb + "Новое сообщение пользователя:\n" + full : full;
            string typed = ask.Text;
            ask.Clear(); Bubble(jpg == null ? q : "[снимок] " + q, true, false);
            busy = true; stopped = false; send.Content = "Стоп"; hint.IsEnabled = false;
            Bubble("Думаю…", false, false); var wait = chat.Children[chat.Children.Count - 1];
            Ai.Result r;
            try { r = await Task.Run(() => Ai.Ask(prompt, p => { running = p; if (stopped) p.Kill(); }, null, jpg)); }
            catch (Exception ex) { r = new Ai.Result { Text = "Не получилось запустить " + Ai.Name + ": " + ex.Message }; }
            running = null; busy = false; send.Content = "Спросить"; hint.IsEnabled = true;
            chat.Children.Remove(wait);
            if (stopped) { Bubble("Остановлено.", false, false); return; }
            if (r.Ok) history.Add(new[] { full, r.Text });
            else if (ask.Text.Length == 0) ask.Text = typed; // чтобы вопрос не пришлось набирать заново
            Bubble(r.Text, false, r.Ok);
            if (r.NeedLogin) ShowConnect("Чтобы ИИ ответил здесь, подключите " + Ai.Name + ".");
        }
        void Stop()
        {
            if (!busy) return;
            stopped = true;
            try { if (running != null) running.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        }
        void ShowConnect(string s)
        {
            login.Visibility = Ai.Exe() == null ? Visibility.Collapsed : Visibility.Visible;
            connectText.Text = Ai.Exe() == null ? "Программа " + Ai.Name + " на этом компьютере не найдена. Вопрос можно задать на сайте." : s + " Откроется браузер, войдите там в свой аккаунт. Это нужно один раз.";
            connect.Visibility = Visibility.Visible;
        }
        async void CheckLogin()
        {
            bool ok;
            try { ok = await Task.Run(() => Ai.LoggedIn()); } catch (Exception) { ok = false; }
            if (ok) connect.Visibility = Visibility.Collapsed; else ShowConnect("Чтобы ИИ отвечал прямо здесь, подключите " + Ai.Name + ".");
        }
        async void Login()
        {
            login.IsEnabled = false; connectText.Text = "Войдите в аккаунт в браузере. Чёрное окно закроется само, не закрывайте его раньше.";
            try { await Task.Run(() => { using (var p = Ai.Login()) p.WaitForExit(); }); }
            catch (Exception ex) { connectText.Text = "Не получилось: " + ex.Message; login.IsEnabled = true; return; }
            login.IsEnabled = true; CheckLogin();
        }
    }
}
