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
        public string File, Text;
        public string Title
        {
            get
            {
                string s = (Text ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0);
                return s ?? "Новая заметка";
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
            File.Move(n.File, to);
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

        public static string Exe()
        {
            string p = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? "", @".local\bin\claude.exe");
            if (File.Exists(p)) return p;
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                try { p = Path.Combine(d.Trim().Trim('"'), "claude.exe"); if (File.Exists(p)) return p; } catch (ArgumentException) { }
            return null;
        }
        static ProcessStartInfo Info(string args)
        {
            var si = new ProcessStartInfo(Exe(), args) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
            // Используем именно вход пользователя, а не настройки, случайно унаследованные от другой программы.
            foreach (string k in si.EnvironmentVariables.Keys.Cast<string>().ToList())
                if (k.StartsWith("claude", StringComparison.OrdinalIgnoreCase) || k.StartsWith("anthropic", StringComparison.OrdinalIgnoreCase)) si.EnvironmentVariables.Remove(k);
            return si;
        }
        static ProcessStartInfo Hidden(string args)
        {
            var si = Info(args);
            si.CreateNoWindow = true; si.RedirectStandardInput = si.RedirectStandardOutput = si.RedirectStandardError = true;
            si.StandardOutputEncoding = si.StandardErrorEncoding = new UTF8Encoding(false);
            return si;
        }
        public static bool LoggedIn()
        {
            if (Exe() == null) return false;
            using (var p = Process.Start(Hidden("auth status")))
            {
                p.StandardInput.Close();
                var err = p.StandardError.ReadToEndAsync();
                var o = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(20000)) { p.Kill(); return false; }
                return Regex.IsMatch(o.Result, "\"loggedIn\"\\s*:\\s*true");
            }
        }
        public static Process Login() { return Process.Start(Info("auth login")); }

        public static Result Ask(string prompt, Action<Process> started)
        {
            // --tools "" отключает все инструменты: ИИ только отвечает текстом и не трогает файлы на компьютере.
            using (var p = Process.Start(Hidden("-p --model opus --effort medium --tools \"\" --safe-mode --strict-mcp-config --no-session-persistence --output-format text --system-prompt \"" + Rules + "\"")))
            {
                started(p);
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                try
                {
                    byte[] b = new UTF8Encoding(false).GetBytes(prompt);
                    p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Flush(); p.StandardInput.Close();
                }
                catch (IOException) { } // программа завершилась раньше: причина будет в её выводе
                if (!p.WaitForExit(180000)) { p.Kill(); return new Result { Text = "Ответ не пришёл за три минуты. Проверьте интернет и попробуйте ещё раз." }; }
                string text = o.Result.Trim(), err = e.Result.Trim();
                if (p.ExitCode == 0 && text.Length > 0) return new Result { Ok = true, Text = text };
                string all = (text + "\n" + err).Trim();
                bool login = Regex.IsMatch(all, "not logged in|/login|authenticat|401", RegexOptions.IgnoreCase);
                if (all.Length > 400) all = all.Substring(0, 400) + "…";
                return new Result { NeedLogin = login, Text = login ? "Нужно войти в аккаунт Claude." : "Claude не смог ответить. " + all };
            }
        }
    }

    class Life : NeoWindow
    {
        static readonly Color Cy = Color.FromRgb(0x22, 0xE6, 0xFF), Mg = Color.FromRgb(0xFF, 0x3D, 0xA8), Dim = Color.FromRgb(0x8F, 0xB4, 0xC8);
        readonly ListBox list = new ListBox();
        readonly TextBox edit = Area();
        readonly TextBox ask = Area();
        readonly StackPanel chat = new StackPanel();
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly Button send = new Button { Content = "Спросить", Width = 110, Padding = new Thickness(0) };
        readonly Button hint = new Button { Content = "Подсказка ИИ к заметке" };
        readonly CheckBox useNote = new CheckBox { Content = "Показать ИИ открытую заметку" };
        readonly Border connect = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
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
        bool aiMode;

        public Life(bool ai) : base("", true)
        {
            Height = 660; MinHeight = 480;
            list.Background = Brushes.Transparent; list.BorderThickness = new Thickness(0); ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            edit.FontSize = 15; connect.BorderBrush = Br(Mg); connect.Background = Dark; Plate(status); status.Foreground = Br(Dim);

            var add = new Button { Content = "+ Новая заметка", Margin = new Thickness(0, 0, 0, 10) };
            var left = new DockPanel(); Dock(left, add, System.Windows.Controls.Dock.Top); left.Children.Add(list);

            var del = new Button { Content = "Удалить" };
            var bar = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            Dock(bar, hint, System.Windows.Controls.Dock.Left); Dock(bar, del, System.Windows.Controls.Dock.Right);
            status.HorizontalAlignment = HorizontalAlignment.Center; bar.Children.Add(status);
            var mid = new DockPanel(); Dock(mid, bar, System.Windows.Controls.Dock.Bottom); mid.Children.Add(edit);

            var site = new Button { Content = "Спросить на сайте" };
            var cb = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; cb.Children.Add(login); cb.Children.Add(site);
            var cs = new StackPanel(); cs.Children.Add(connectText); cs.Children.Add(cb); connect.Child = cs;
            ask.Height = 84;
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            Dock(row, send, System.Windows.Controls.Dock.Right); row.Children.Add(useNote);
            Dock(right, Head("Спросить ИИ"), System.Windows.Controls.Dock.Top); Dock(right, connect, System.Windows.Controls.Dock.Top);
            Dock(right, row, System.Windows.Controls.Dock.Bottom); Dock(right, ask, System.Windows.Controls.Dock.Bottom);
            scroll.Content = chat; scroll.Margin = new Thickness(0, 0, 0, 10); right.Children.Add(scroll);

            var g = grid;
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(mid, 1); Grid.SetColumn(right, 2); mid.Margin = new Thickness(16, 0, 0, 0); right.Margin = new Thickness(20, 0, 0, 0);
            g.Children.Add(left); g.Children.Add(mid); g.Children.Add(right);
            Body = g;

            Bubble("Напишите, что хочется изменить или что беспокоит, и получите несколько небольших шагов. Enter — отправить, Shift+Enter — новая строка.", false, false);

            try { foreach (Note n in NoteStore.Load()) list.Items.Add(Row(n)); } catch (Exception ex) { status.Text = "Заметки не прочитались: " + ex.Message; }
            list.SelectionChanged += delegate { var i = list.SelectedItem as ListBoxItem; if (i != null) Show((Note)i.Tag); };
            if (list.Items.Count > 0) list.SelectedIndex = 0; else NewNote();

            add.Click += delegate { NewNote(); edit.Focus(); };
            del.Click += delegate { Delete(); };
            edit.TextChanged += delegate { if (loading) return; dirty = true; current.Text = edit.Text; status.Text = ""; autosave.Stop(); autosave.Start(); };
            autosave.Tick += delegate { Flush(); };
            hint.Click += delegate
            {
                if (edit.Text.Trim().Length == 0) { status.Text = "Сначала напишите заметку"; edit.Focus(); return; }
                Send("Дай подсказку к моей заметке «" + current.Title + "»", true);
            };
            send.Click += delegate { if (busy) Stop(); else SendTyped(); };
            ask.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; if (!busy) SendTyped(); } };
            login.Click += delegate { Login(); };
            site.Click += delegate
            {
                string q = ask.Text.Trim();
                try { if (q.Length > 0) Clipboard.SetText(q); Process.Start("https://claude.ai/new"); connectText.Text = q.Length > 0 ? "Вопрос скопирован: на сайте нажмите Ctrl+V и Enter." : "Сайт открыт, задайте вопрос там."; }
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
            right.Visibility = ai ? Visibility.Visible : Visibility.Collapsed;
            grid.ColumnDefinitions[2].Width = ai ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            MinWidth = ai ? 900 : 620; Width = ai ? 1120 : 740;
            if (IsLoaded) Left -= (Width - before) / 2;
            if (ai) Dispatcher.BeginInvoke(new Action(CheckLogin)); // через очередь окна, чтобы после await вернуться в его поток
        }

        // ---- заметки ----
        static ListBoxItem Row(Note n) { return new ListBoxItem { Tag = n, Content = Label(n) }; }
        static TextBlock Label(Note n) { return new TextBlock { Text = n.Title, TextTrimming = TextTrimming.CharacterEllipsis }; }
        void Show(Note n)
        {
            if (n == current) return;
            Flush();
            loading = true; current = n; edit.Text = n.Text; loading = false; status.Text = "";
        }
        void NewNote()
        {
            var empty = list.Items.Cast<ListBoxItem>().FirstOrDefault(i => string.IsNullOrWhiteSpace(((Note)i.Tag).Text));
            if (empty == null) { empty = Row(new Note { Text = "" }); list.Items.Insert(0, empty); }
            list.SelectedItem = empty;
        }
        bool Flush()
        {
            autosave.Stop();
            if (!dirty) return true;
            try
            {
                NoteStore.Save(current); dirty = false; status.Text = "Сохранено";
                foreach (ListBoxItem i in list.Items) if (i.Tag == current) i.Content = Label(current);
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
                var b = new Button { Content = "Сохранить в заметки", Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                b.Click += delegate
                {
                    if (!Flush()) return;
                    var n = new Note { Text = text };
                    try { NoteStore.Save(n); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; return; }
                    var r = Row(n); list.Items.Insert(0, r); list.SelectedItem = r; b.Content = "Сохранено"; b.IsEnabled = false;
                };
                p.Children.Add(b);
            }
            chat.Children.Add(new Border { Child = p, Background = Br(mine ? Color.FromArgb(0xE6, 0x3A, 0x16, 0x32) : Color.FromArgb(0xDB, 0x0D, 0x16, 0x26)), BorderBrush = Br(mine ? Mg : Color.FromRgb(0x2B, 0x5C, 0x74)), BorderThickness = new Thickness(1), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(mine ? 40 : 0, 0, mine ? 6 : 40, 10) });
            scroll.ScrollToEnd();
        }
        void SendTyped()
        {
            string q = ask.Text.Trim();
            if (q.Length == 0) { ask.Focus(); return; }
            Send(q, useNote.IsChecked == true);
        }
        async void Send(string q, bool withNote)
        {
            if (busy) return;
            if (!aiMode) SetMode(true);
            if (Ai.Exe() == null || connect.Visibility == Visibility.Visible) { if (ask.Text.Trim().Length == 0) ask.Text = q; ShowConnect("Чтобы ИИ ответил здесь, подключите Claude."); return; }
            var sb = new StringBuilder();
            foreach (var h in history.Skip(Math.Max(0, history.Count - 6))) sb.Append("Пользователь: ").Append(h[0]).Append("\n\nТы: ").Append(h[1]).Append("\n\n");
            string full = q;
            if (withNote && edit.Text.Trim().Length > 0) full += "\n\nМоя заметка:\n" + edit.Text.Trim();
            string prompt = sb.Length > 0 ? "Предыдущий разговор:\n\n" + sb + "Новое сообщение пользователя:\n" + full : full;
            string typed = ask.Text;
            ask.Clear(); Bubble(q, true, false);
            busy = true; stopped = false; send.Content = "Стоп"; hint.IsEnabled = false;
            Bubble("Думаю…", false, false); var wait = chat.Children[chat.Children.Count - 1];
            Ai.Result r;
            try { r = await Task.Run(() => Ai.Ask(prompt, p => { running = p; if (stopped) p.Kill(); })); }
            catch (Exception ex) { r = new Ai.Result { Text = "Не получилось запустить Claude: " + ex.Message }; }
            running = null; busy = false; send.Content = "Спросить"; hint.IsEnabled = true;
            chat.Children.Remove(wait);
            if (stopped) { Bubble("Остановлено.", false, false); return; }
            if (r.Ok) history.Add(new[] { full, r.Text });
            else if (ask.Text.Length == 0) ask.Text = typed; // чтобы вопрос не пришлось набирать заново
            Bubble(r.Text, false, r.Ok);
            if (r.NeedLogin) ShowConnect("Чтобы ИИ ответил здесь, подключите Claude.");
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
            connectText.Text = Ai.Exe() == null ? "Программа Claude на этом компьютере не найдена. Вопрос можно задать на сайте." : s + " Откроется браузер, войдите там в свой аккаунт. Это нужно один раз.";
            connect.Visibility = Visibility.Visible;
        }
        async void CheckLogin()
        {
            bool ok;
            try { ok = await Task.Run(() => Ai.LoggedIn()); } catch (Exception) { ok = false; }
            if (ok) connect.Visibility = Visibility.Collapsed; else ShowConnect("Чтобы ИИ отвечал прямо здесь, подключите Claude.");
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
