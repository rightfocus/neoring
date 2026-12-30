// Передать задачи из таск трекера в сессию ИИ, которая уже есть. Какие задачи и в какую сессию, решает человек.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    // Куда можно передать задачи и сама передача. Общее для окна и телефона, работает в фоне.
    static class Hand
    {
        public class Row { public Kit Kit; public GrokSession S; public string Why, Link = ""; public bool Far { get { return S.State == "elsewhere" && S.Peer.Length > 0; } } } // Why: почему сюда сейчас нельзя написать; Far: открыта в приложении Claude или в терминале, сообщение уходит прямо в неё; Link: адрес удалённого управления
        public class Sent { public bool Ok; public string Why = "", Link = "", Title = ""; }
        static readonly object gate = new object(); static readonly List<KeyValuePair<string, Sent>> done = new List<KeyValuePair<string, Sent>>();
        static Row Look(Kit k, GrokSession s)
        {
            var r = new Row { Kit = k, S = s };
            if (s.State == "elsewhere")
            {
                string how = string.IsNullOrEmpty(s.Note) ? "открыта в другом окне" : s.Note; r.Link = s.Link ?? ""; if (r.Far) return r;
                r.Why = how + (k == Kit.Claude ? ". Сообщения от других сессий она не принимает: обновите Claude и откройте её заново или закройте её там" : ". Закройте её там");
            }
            else if (s.State == "busy" && !k.Queues) r.Why = k.Name + " ещё работает, дождитесь ответа";
            return r;
        }
        static readonly string[][] There = { new[] { "there", "Права как в самой сессии" } };
        public static string[][] Rights(Row r) { return r.Far ? There : r.S.Cloud ? CursorCloud.Modes : r.Kit.Modes; }
        // У двух открытых сессий одно имя: Claude не поймёт, какой из них отдать сообщение.
        static void Twins(List<Row> l) { foreach (var g in l.Where(r => r.Far).GroupBy(r => r.S.Peer).Where(g => g.Count() > 1)) foreach (Row r in g) r.Why = "Открыты две сессии с одинаковым названием. Переименуйте одну из них в приложении Claude"; }
        public static List<Row> All(List<string> bad)
        {
            var got = new List<Row>();
            foreach (Kit k in Kit.All) try { bool here = k == Kit.Mix || Ai.Exe(k.Key) != null, sky = k == Kit.Cursor && NeoRing.Phone.Sky(); if (here || sky) got.AddRange(k.Shown().Where(s => here || s.Cloud).Select(s => Look(k, s))); } catch (Exception ex) { bad.Add(k.Name + ": " + ex.Message); }
            Twins(got); return got.OrderByDescending(r => r.S.At).ToList();
        }
        // Сессию смотрим заново прямо перед отправкой: пока человек выбирал, её могли открыть или закрыть. key: повтор той же отправки с телефона второй раз не уходит.
        public static Sent Give(string kit, string id, string text, string mode, string key)
        {
            lock (gate)
            {
                if (key.Length > 0) foreach (var p in done) if (p.Key == key) return p.Value;
                text = (text ?? "").Trim(); if (text.Length == 0) throw new InvalidOperationException("Напишите, что передать."); Kit k = Kit.All.FirstOrDefault(x => x.Key == kit); GrokSession s = k == null ? null : k.List().FirstOrDefault(x => x.Id == id); if (s == null) throw new InvalidOperationException("Этой сессии больше нет.");
                Row r = Look(k, s); if (r.Far && r.Why == null) Twins(k.List().Select(x => x.Id == id ? r : Look(k, x)).ToList()); if (r.Why != null) return new Sent { Why = r.Why, Link = r.Link, Title = s.Title }; if (!Rights(r).Any(m => m[0] == mode)) throw new InvalidOperationException("Выберите права для " + k.Name + ".");
                if (r.Far) ClaudeCode.Post(s.Peer, text); else k.Say(id, text, mode); var ok = new Sent { Ok = true, Title = s.Title }; if (key.Length > 0) { done.Add(new KeyValuePair<string, Sent>(key, ok)); if (done.Count > 100) done.RemoveAt(0); } return ok;
            }
        }
        // Автоотправка: права берутся с собой только туда, где сессию запускает сам NeoRing. alone == false: ждём, пока сессию откроют.
        public static Sent Auto(string kit, string id, bool alone, string text, string mode)
        {
            Kit k = Kit.All.FirstOrDefault(x => x.Key == kit); GrokSession s = k == null ? null : k.List().FirstOrDefault(x => x.Id == id); if (s == null) throw new InvalidOperationException("Выбранной сессии больше нет, выберите другую"); Row r = Look(k, s);
            if (r.Why == null && !r.Far && !alone) return new Sent { Why = "сессия «" + s.Title + "» сейчас не открыта в приложении " + k.Name, Title = s.Title }; return Give(kit, id, text, r.Far ? There[0][0] : mode, "");
        }
        // Переданные карточки из «Нужно сделать» переходят в «Делаю». Ответ: что не вышло.
        public static string Begin(IEnumerable<string> ids) { try { var l = ids.ToList(); foreach (string id in BoardStore.Load().Where(c => c.State == "todo" && l.Contains(c.Id)).Reverse().Select(c => c.Id).ToList()) BoardStore.SetState(id, "doing"); return ""; } catch (Exception ex) { return "Карточки остались на месте: " + ex.Message; } }
    }

    // Снимки и файлы для промта. Каждая отправка лежит в своей папке: сессия читает файлы оттуда, поэтому сразу после отправки стирать их нельзя.
    static class Shots
    {
        public static readonly string Dir = Path.Combine(Path.GetDirectoryName(Config.Exe), "Prompts");
        public static Func<System.Windows.Forms.Screen, IntPtr, bool, byte[]> Snap = (s, me, all) => Seen.Monitor(s, me, !all, 2400);
        public static bool In(string text) { return text != null && text.IndexOf(Dir, StringComparison.OrdinalIgnoreCase) >= 0 && Directory.Exists(Dir); }
        public static Note New() { string d; do d = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff") + ".txt"); while (Directory.Exists(NoteFiles.Dir(d))); return new Note { File = d, Text = "" }; }
        public static void Drop(Note n) { try { string d = NoteFiles.Dir(n.File); if (Directory.Exists(d)) Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        // Отправленное хранится 30 дней.
        public static void Old()
        {
            try { if (Directory.Exists(Dir)) foreach (var d in new DirectoryInfo(Dir).GetDirectories("????-??-?? ??-??-??-???.файлы")) if (d.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-30)) d.Delete(true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        // Каждый экран отдельным фото, слева направо. Ответ: сколько не получилось.
        public static int Take(Note n, IntPtr me, bool all, List<string> made)
        {
            foreach (string f in made) try { File.Delete(f); } catch (IOException) { } made.Clear(); int bad = 0, i = 0; var l = System.Windows.Forms.Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();
            foreach (var s in l) { i++; byte[] b = null; try { b = Snap(s, me, all); } catch (System.Runtime.InteropServices.ExternalException) { } if (b == null) { bad++; continue; } string f = NoteFiles.Place(n.File, l.Count > 1 ? "Экран " + i + ".jpg" : "Экран.jpg"); File.WriteAllBytes(f, b); made.Add(f); }
            return bad;
        }
        public static string With(string text, List<string> files) { return files.Count == 0 ? text : text + "\r\n\r\nПосмотри приложенные файлы:\r\n" + string.Join("\r\n", files.Select(f => "- " + f)); }
    }

    // cards == null: «Промт в сессию» со снимками экранов и файлами.
    class HandoffWindow : NeoWindow
    {
        static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } } static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } }
        readonly List<Card> cards; readonly StackPanel list = new StackPanel(); List<Hand.Row> all = new List<Hand.Row>(); Hand.Row aim; bool closed, sending; string[][] rights = new string[0][];
        readonly TextBox find = new TextBox { Height = 34, Width = 230, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Найти сессию по названию или папке", Margin = new Thickness(0, 0, 8, 6) };
        readonly TextBox text = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 130, MaxLength = 100000, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly ComboBox mode = new ComboBox { Width = 230, Height = 34, ToolTip = "Что можно делать без вопросов", Margin = new Thickness(0, 0, 10, 0) }; readonly CheckBox shift = new CheckBox { Content = "Перенести в «Делаю»", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        readonly Button go = new Button { Content = "Передать", Foreground = Brushes.White, Background = Deep, IsEnabled = false }, copy = new Button { Content = "Скопировать текст", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Чтобы вставить самому" };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 8) }); readonly Dictionary<string, Button> kits = new Dictionary<string, Button>(); string only = "";
        readonly bool free; readonly string auto; readonly CheckBox alone = new CheckBox { Content = "Запускать сессию самой, если она нигде не открыта", VerticalAlignment = VerticalAlignment.Center }; Note note; PinStrip pins; readonly List<string> made = new List<string>(); static string draft = ""; static bool whole = true; // draft: текст, который не успели отправить
        readonly CheckBox own = new CheckBox { Content = "Вместе с окнами NeoRing", IsChecked = whole, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }; readonly Button again = new Button { Content = "Снять экраны заново", Height = 34, FontSize = 13, Padding = new Thickness(12, 0, 12, 0) };
        readonly Button pile = new Button { Content = "Сложить в пакет", Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed, ToolTip = "Добавить к пакету этой сессии и пока не отправлять" }, fresh = new Button { Content = "＋ Новый пакет", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Новая сессия NeoRing, в которой копятся задачи" };
        // Задачи ложатся в пакет сессии NeoRing, к ИИ пока ничего не уходит. Пусто: новая сессия.
        void Heap(string id)
        {
            if (sending) return; try { bool made = id.Length == 0; var l = PileCards.Of(cards.Select(c => c.Id)); if (l.Count == 0) throw new InvalidOperationException("этих задач уже нет"); if (made) id = Kit.Mix.PileNew("", Kit.Mix.Project(""), l); int n = Kit.Mix.PilePut(id, l); Done = n == 0 ? "Эти задачи уже лежат в пакете" : "Сложено в пакет сессии «" + Kit.Mix.PileOf(id).Title + "», задач: " + n; Window up = Owner; string k = id; Close(); if (made) new PileWindow(k) { Owner = up }.ShowDialog(); } catch (Exception ex) { if (!closed) status.Text = "Не сложилось: " + ex.Message; }
        }
        public string Done; readonly Game game; // game: выбираем сессию для этой игры
        bool Home(Hand.Row r) { return game != null && Games.Inside(r.S.Folder, game.Dir); }

        public HandoffWindow(List<Card> cards, string auto = null) : base(auto != null && Games.By(auto) != null ? "Сессия игры" : auto != null ? "Автоотправка: выберите сессию" : cards == null ? "Промт в сессию" : "Передать в сессию", true)
        {
            this.auto = auto; game = auto == null ? null : Games.By(auto); free = cards == null; if (free) cards = new List<Card>(); this.cards = cards; Width = 680; Height = 720; MinWidth = 520; MinHeight = 520; ShowInTaskbar = false; AutomationProperties.SetName(find, "Найти сессию"); AutomationProperties.SetName(text, "Что передать"); AutomationProperties.SetName(mode, "Права"); text.Text = free ? draft : Compose(cards);
            var top = new WrapPanel(); top.Children.Add(find); foreach (string[] k in new[] { new[] { "", "Все" }, new[] { "claude", "Claude" }, new[] { "grok", "Grok" }, new[] { "cursor", "Cursor" }, new[] { "mix", "NeoRing" } }) { string key = k[0]; var b = kits[key] = new Button { Content = k[1], Height = 34, FontSize = 13, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 6) }; b.Click += delegate { only = key; Fill(); }; top.Children.Add(b); }
            var low = new StackPanel(); low.Children.Add(status); if (free) Files(low); else low.Children.Add(text); var opts = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; opts.Children.Add(mode); opts.Children.Add(shift); low.Children.Add(opts); var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; row.Children.Add(go); row.Children.Add(pile); row.Children.Add(fresh); row.Children.Add(copy); pile.Click += delegate { Heap(aim == null ? "" : aim.S.Id); }; fresh.Click += delegate { Heap(""); }; if (free) fresh.Visibility = Visibility.Collapsed; low.Children.Add(row);
            var p = new DockPanel(); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(low, Dock.Bottom); p.Children.Add(top); p.Children.Add(low); p.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); Body = p;
            find.TextChanged += delegate { Fill(); }; text.TextChanged += delegate { Look(); }; go.Click += delegate { Send(); }; Closed += delegate { closed = true; };
            copy.Click += delegate { try { Copy(Full()); status.Text = "Текст скопирован, вставьте его через Ctrl+V"; } catch (Exception) { status.Text = "Буфер обмена занят другой программой, попробуйте ещё раз"; } };
            if (auto != null) { text.Text = "-"; text.Visibility = shift.Visibility = pile.Visibility = fresh.Visibility = copy.Visibility = Visibility.Collapsed; go.Content = "Включить"; opts.Children.Add(alone); mode.ToolTip = "Что можно делать без вопросов, когда сессию запускает NeoRing. В открытой сессии действуют её собственные права"; alone.Click += delegate { Look(); }; if (game != null) go.Content = "Выбрать"; } status.Text = "Ищу сессии…"; Loaded += delegate { Load(); }; Fill();
        }
        int missed; IntPtr Me { get { return new System.Windows.Interop.WindowInteropHelper(this).Handle; } }
        string Full() { return free ? Shots.With(text.Text.Trim(), NoteFiles.List(note.File)) : text.Text; }
        void Files(StackPanel low)
        {
            Height = 780; MinHeight = 640; go.Content = "Отправить"; text.Height = 100; Task.Run(new Action(Shots.Old)); note = Shots.New(); pins = new PinStrip(this, () => note, s => !sending, s => status.Text = s) { Temp = true, What = "промта", Side = 104, MaxHeight = 124, Margin = new Thickness(0) }; pins.Listen(text); pins.AllowDrop = true;
            Snap(); again.Click += delegate { if (sending) return; Snap(); status.Text = missed > 0 ? "Не все экраны снялись" : "Экраны сняты заново"; }; own.Click += delegate { whole = own.IsChecked == true; if (!sending) Snap(); };
            var r = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; r.Children.Add(again); r.Children.Add(own); low.Children.Add(r); low.Children.Add(pins);
            var hint = new TextBlock { Text = "Что сделать? Например: посмотри на экраны и объясни ошибку", Foreground = Dim, TextWrapping = TextWrapping.Wrap }; var g = new Grid(); g.Children.Add(text); g.Children.Add(hint); low.Children.Add(g); Hint.Follow(hint, text);
            Closed += delegate { draft = text.Text; if (!sending) Shots.Drop(note); };
        }
        void Snap() { try { missed = Shots.Take(note, Me, whole, made); } catch (Exception ex) { missed = 1; status.Text = "Снимки не сохранились: " + ex.Message; } pins.Fill(); }
        // Одна задача уходит как есть, несколько — списком. От снимков и записей идёт подпись и путь к файлу.
        public static string Compose(List<Card> l)
        {
            var live = MemoryStore.Load().GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().FullName, StringComparer.OrdinalIgnoreCase); var parts = new List<string>();
            foreach (Card c in l)
            {
                string f = null, t = c.Text; if (c.File.Length > 0 && live.TryGetValue(c.File, out f)) { t = BoardStore.Title(f); if (!MemoryStore.IsText(f)) t += "\r\nФайл: " + f; else try { t = File.ReadAllText(f, Encoding.UTF8); } catch (Exception) { } } string more = BoardStore.Extra(c, f != null ? NoteFiles.List(f) : new List<string>()); parts.Add((t.Trim() + (more.Length > 0 ? "\r\n" + more.Replace("\n", "\r\n") : "")).Trim());
            }
            return parts.Count == 0 ? "" : parts.Count == 1 ? parts[0] : "Задачи:\r\n\r\n" + string.Join("\r\n\r\n", parts.Select((t, i) => (i + 1) + ". " + t));
        }
        async void Load()
        {
            var got = new List<Hand.Row>(); var bad = new List<string>(); try { await Task.Run(() => { got = Hand.All(bad); }); } catch (Exception ex) { bad.Add(ex.Message); }
            if (closed) return; string eye = missed > 0 ? "Не все экраны снялись. " : ""; all = game == null ? got : got.OrderByDescending(Home).ToList(); status.Text = eye + (bad.Count > 0 ? "Не все сессии прочитались. " + string.Join("; ", bad) : all.Count == 0 ? "Сессий пока нет. Новую можно начать в окне «Сессии»" : "Выберите сессию"); Fill();
        }
        static string When(DateTime t) { return Space.Ago(t); }
        void Fill()
        {
            foreach (var b in kits) if (b.Key == only) { b.Value.Background = Deep; b.Value.Foreground = Brushes.White; } else { b.Value.ClearValue(BackgroundProperty); b.Value.ClearValue(ForegroundProperty); }
            string q = find.Text.Trim(); list.Children.Clear(); var see = all.Where(r => (only == "" || r.Kit.Key == only) && (q.Length == 0 || (r.S.Title + " " + r.S.Folder).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)).ToList(); if (aim != null && !see.Contains(aim)) aim = null;
            foreach (Hand.Row x in see.Take(150))
            {
                Hand.Row r = x; bool on = r == aim; var p = new StackPanel(); p.Children.Add(new TextBlock { Text = r.S.Title, FontSize = 15, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
                p.Children.Add(new TextBlock { Text = r.Kit.Name + " · " + When(r.S.At) + ((r.S.Folder ?? "").Length > 0 ? " · " + r.S.Folder : ""), FontSize = 12, Opacity = .8, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) });
                string note = (Home(r) ? "Работала в папке этой игры. " : "") + (r.Why ?? (r.Far ? (string.IsNullOrEmpty(r.S.Note) ? "открыта в другом окне" : r.S.Note) + ". Сообщение уйдёт прямо в неё, ничего не откроется" : r.S.State == "busy" ? "работает: сообщение подождёт и уйдёт само" : r.S.State == "ask" ? "ждёт разрешения" : "")); if (note.Length > 0) p.Children.Add(new TextBlock { Text = note, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                var b = new Button { Content = p, Height = double.NaN, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 8, 8), Opacity = r.Why == null ? 1 : .6 }; AutomationProperties.SetName(b, r.Kit.Name + ", " + r.S.Title + (on ? ", выбрана" : "")); if (on) b.Background = Deep;
                b.Click += delegate { if (sending) return; if (r.Why != null && !(auto != null && r.S.State == "busy")) { status.Text = "Сюда сейчас нельзя: " + r.Why; return; } aim = r; status.Text = r.Kit.Name + ": " + r.S.Title; if (auto != null) alone.IsChecked = !r.Far; Fill(); }; list.Children.Add(b);
            }
            if (see.Count == 0 && all.Count > 0) list.Children.Add(new TextBlock { Text = "Ничего не нашлось", Foreground = Dim, Margin = new Thickness(4) }); Look();
        }
        Hand.Row shown;
        void Look()
        {
            if (aim != shown) { shown = aim; mode.Items.Clear(); rights = aim == null ? new string[0][] : auto != null && !aim.S.Cloud ? aim.Kit.Modes : Hand.Rights(aim); foreach (string[] m in rights) mode.Items.Add(m[1]); mode.SelectedIndex = rights.Length > 0 ? 0 : -1; }
            if (auto != null) { mode.Visibility = aim != null && alone.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; alone.IsEnabled = go.IsEnabled = aim != null; return; }
            mode.Visibility = aim != null && aim.Far ? Visibility.Collapsed : Visibility.Visible; shift.Visibility = free || cards.All(c => c.State != "todo") ? Visibility.Collapsed : Visibility.Visible; mode.IsEnabled = aim != null && !sending; go.IsEnabled = aim != null && !sending && text.Text.Trim().Length > 0; pile.Visibility = !free && aim != null && aim.Kit == Kit.Mix ? Visibility.Visible : Visibility.Collapsed;
        }
        async void Send()
        {
            if (sending || aim == null) return; if (auto != null) { try { Auto.Set(auto, aim.Kit.Key, aim.S.Id, aim.S.Title, mode.SelectedIndex >= 0 ? rights[mode.SelectedIndex][0] : "", alone.IsChecked == true); if (game != null) { Games.Took(game, aim.Kit.Key, aim.S.Id); Done = "Промты и задачи игры «" + game.Name + "» уходят в «" + aim.S.Title + "»"; Close(); return; } Done = "Автоотправка включена. Новые задачи из «Нужно сделать» сами уйдут в «" + aim.S.Title + "»"; Close(); } catch (Exception ex) { status.Text = "Не включилось: " + ex.Message; } return; }
            Hand.Row r = aim; var files = free ? NoteFiles.List(note.File) : new List<string>(); if (files.Count > 0 && r.S.Cloud) { status.Text = "Облачная сессия не увидит файлы с этого компьютера. Уберите их или выберите другую сессию"; return; }
            string t = free ? Shots.With(text.Text.Trim(), files) : text.Text.Trim(); Hand.Sent got = null; string m = mode.SelectedIndex >= 0 ? rights[mode.SelectedIndex][0] : "", bad = null; sending = true; Look(); status.Text = r.Far ? "Передаю в открытую сессию, это займёт несколько секунд…" : "Передаю…";
            Handed wait = null; var ids = free ? new List<string>() : cards.Select(c => c.Id).ToList(); try { await Task.Run(() => { wait = Finish.Plan(r.Kit.Key, r.S.Id, ids); got = Hand.Give(r.Kit.Key, r.S.Id, t + Finish.Ask(wait), m, ""); }); } catch (Exception ex) { bad = ex.Message; } sending = false;
            if (bad != null) { if (closed) return; status.Text = "Не передалось: " + bad; Look(); return; }
            if (!got.Ok) { r.Why = got.Why; if (closed) return; aim = null; shown = null; Fill(); status.Text = "Пока вы выбирали, сессия изменилась: " + got.Why; return; }
            if (free) { note = Shots.New(); made.Clear(); draft = text.Text = ""; if (closed) return; pins.Fill(); aim = null; Fill(); status.Text = "Отправлено в сессию «" + r.S.Title + "» (" + r.Kit.Name + ")" + (r.Far ? ". Если Claude спросит там, принять ли сообщение или открыть файлы, согласитесь" : ""); return; }
            string moved = ""; if (shift.IsChecked == true) { moved = Hand.Begin(cards.Select(c => c.Id)); if (moved.Length > 0) moved = ". " + moved; } Finish.Keep(wait);
            Done = "Передано в сессию «" + r.S.Title + "» (" + r.Kit.Name + ")" + (r.Far ? ". Если Claude спросит там, принять ли сообщение от другой сессии, согласитесь" : "") + moved;
            if (!closed) Close();
        }
        public static Action<string> Copy = delegate(string t) { Clipboard.SetText(t); };
    }
}
