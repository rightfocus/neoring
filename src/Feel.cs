// Самочувствие: короткие заметки о себе и о жизни с оценкой и тегами. Их видно в «Карте жизни» рядом со сном, шагами и тратами.
// Лежат в Feelings.dat рядом с программой, зашифрованные учётной записью Windows. В общую папку памяти не попадают.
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
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    class Feeling { public string Id, Text = ""; public long At; public int Mood; public List<string> Tags = new List<string>(); public DateTime Day { get { return PhoneLog.At(At).Date; } } } // Mood: 1–5, 0 без оценки

    static class FeelStore
    {
        class Book { public List<Feeling> All = new List<Feeling>(); public List<string> Gone = new List<string>(); } // Gone: удалённые, чтобы телефон их не вернул
        public static readonly string[] Moods = { "Очень плохо", "Плохо", "Средне", "Хорошо", "Отлично" }; public const int Long = 4000; public const string Usual = "Самочувствие";
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Feelings.dat"); static readonly byte[] Salt = Encoding.UTF8.GetBytes("NeoRing.Feel.1"); static readonly object Gate = new object(); static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; static Book book;
        public static event Action Changed; // приходит и из потока связи с телефоном
        static Exception No(string s) { return new InvalidOperationException(s); }
        static Book Now
        {
            get
            {
                if (book != null) return book; if (!File.Exists(FilePath)) return book = new Book();
                try { return book = Json.Deserialize<Book>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Salt, DataProtectionScope.CurrentUser))) ?? new Book(); }
                catch (Exception ex) { throw No("Записи о самочувствии не прочитались: " + ex.Message); } // не затираем то, что не смогли прочитать
            }
        }
        static void Change(Action<Book> a)
        {
            lock (Gate)
            {
                Book b = Json.Deserialize<Book>(Json.Serialize(Now)); a(b); string tmp = FilePath + ".tmp"; File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Serialize(b)), Salt, DataProtectionScope.CurrentUser));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); book = b;
            }
            var c = Changed; if (c != null) c();
        }
        public static List<Feeling> Load() { lock (Gate) return Now.All.OrderByDescending(x => x.At).ToList(); }
        public static void Put(Feeling f)
        {
            f.Text = Regex.Replace(f.Text ?? "", @"[^\S\r\n]+", " ").Trim(); if (f.Text.Length > Long) throw No("Запись слишком длинная, не больше " + Long + " знаков"); if (f.Mood < 0 || f.Mood > 5) throw No("Не поняла оценку"); if (f.Text.Length == 0 && f.Mood == 0) throw No("Напишите пару слов или отметьте, как вы");
            if (!Regex.IsMatch(f.Id ?? "", "^[0-9a-f]{32}$") || f.At < 946684800000L || f.At > Reminder.Ms(DateTime.UtcNow.AddDays(1))) throw No("Не поняла запись с телефона."); var known = TagStore.List(true).Select(x => x.Name).ToList(); f.Tags = known.Where(f.Tags.Contains).ToList();
            Change(b => { if (b.Gone.Contains(f.Id)) return; int i = b.All.FindIndex(x => x.Id == f.Id); if (i >= 0) b.All[i] = f; else b.All.Add(f); });
        }
        public static void Drop(string id) { Change(b => { if (b.All.RemoveAll(x => x.Id == id) == 0) return; b.Gone.Add(id); if (b.Gone.Count > 5000) b.Gone.RemoveAt(0); }); }
        // Тег переименовали или убрали (to == null).
        public static void Retag(string was, string to) { lock (Gate) if (!Now.All.Any(x => x.Tags.Contains(was))) return; Change(b => { foreach (Feeling f in b.All) { int i = f.Tags.IndexOf(was); if (i < 0) continue; if (to == null) f.Tags.RemoveAt(i); else f.Tags[i] = to; } }); }
        public static int Used(string tag) { lock (Gate) return Now.All.Count(x => x.Tags.Contains(tag)); }
        static string S(D q, string k) { object v; return q.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
        public static D Phone(string act, D q)
        {
            if (act == "put") { long at; int mood; if (!long.TryParse(S(q, "at"), out at) || !int.TryParse(S(q, "mood").Length == 0 ? "0" : S(q, "mood"), out mood)) throw No("Не поняла запись с телефона."); Put(new Feeling { Id = S(q, "id"), At = at, Text = S(q, "text"), Mood = mood, Tags = TagStore.Names(q, "tags") }); }
            else if (act == "drop") Drop(S(q, "id")); else if (act != "list") throw No("Эта версия NeoRing так не умеет.");
            return new D { { "items", Load().Select(x => new D { { "id", x.Id }, { "at", x.At }, { "text", x.Text }, { "mood", x.Mood }, { "tags", x.Tags } }).ToList() } };
        }
    }

    class FeelWindow : NeoWindow
    {
        static Brush Cy { get { return new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)); } } static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } }
        readonly TextBox text = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 96, MaxLength = FeelStore.Long, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 0) };
        readonly Button[] moods = new Button[5]; readonly TagBar tags; readonly ComboBox day = new ComboBox { Width = 170, Height = 34, ToolTip = "За какой день" }; readonly StackPanel list = new StackPanel(); readonly Button save = new Button { Content = "Сохранить", Foreground = Brushes.White, Background = Deep }, back = new Button { Content = "Отмена", Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 8) }); int mood; Feeling old;
        public FeelWindow() : base("Рассказать о самочувствии", true)
        {
            Width = 640; Height = 640; MinWidth = 460; MinHeight = 440; AutomationProperties.SetName(text, "Как вы себя чувствуете и что происходит"); AutomationProperties.SetName(day, "День"); tags = new TagBar(s => status.Text = s, true) { Margin = new Thickness(0, 10, 0, 0) };
            var how = new WrapPanel(); for (int i = 0; i < 5; i++) { int k = i + 1; moods[i] = new Button { Content = FeelStore.Moods[i], Height = 34, FontSize = 13, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 6) }; moods[i].Click += delegate { mood = mood == k ? 0 : k; Light(); }; how.Children.Add(moods[i]); }
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; var map = new Button { Content = "Карта жизни", Margin = new Thickness(8, 0, 0, 0) }; map.Click += delegate { App.ShowMap(); }; day.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(day); row.Children.Add(save); row.Children.Add(back); row.Children.Add(map);
            var top = new StackPanel(); top.Children.Add(new TextBlock { Text = "Как вы?", FontSize = 16, Foreground = Cy, Margin = new Thickness(0, 0, 0, 8) }); foreach (UIElement e in new UIElement[] { how, text, tags, row, status }) top.Children.Add(e);
            var p = new DockPanel(); DockPanel.SetDock(top, Dock.Top); p.Children.Add(top); p.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); Body = p;
            save.Click += delegate { Keep(); }; back.Click += delegate { Fix(null); status.Text = ""; }; text.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Keep(); } };
            Action fresh = delegate { Dispatcher.BeginInvoke(new Action(Fill)); }; FeelStore.Changed += fresh; TagStore.Changed += fresh; Closed += delegate { FeelStore.Changed -= fresh; TagStore.Changed -= fresh; }; Loaded += delegate { if (ShowActivated) text.Focus(); }; Fix(null); Fill();
        }
        void Light() { for (int i = 0; i < 5; i++) if (mood == i + 1) { moods[i].Background = Deep; moods[i].Foreground = Brushes.White; } else { moods[i].ClearValue(BackgroundProperty); moods[i].ClearValue(ForegroundProperty); } }
        void Days(DateTime want)
        {
            day.Items.Clear(); for (int i = 0; i < 14; i++) { DateTime d = DateTime.Now.Date.AddDays(-i); day.Items.Add(new ComboBoxItem { Tag = d, Content = i == 0 ? "Сегодня" : i == 1 ? "Вчера" : d.ToString("d MMMM, ddd", Saver.Ru) }); }
            if (!day.Items.Cast<ComboBoxItem>().Any(x => (DateTime)x.Tag == want)) day.Items.Add(new ComboBoxItem { Tag = want, Content = want.ToString("d MMMM yyyy", Saver.Ru) }); day.SelectedItem = day.Items.Cast<ComboBoxItem>().First(x => (DateTime)x.Tag == want);
        }
        void Fix(Feeling f)
        {
            old = f; mood = f == null ? 0 : f.Mood; text.Text = f == null ? "" : f.Text; try { tags.Chosen = f != null ? f.Tags : TagStore.List(true).Select(t => t.Name).Where(n => n == FeelStore.Usual).ToList(); } catch (Exception ex) { status.Text = ex.Message; }
            Days(f == null ? DateTime.Now.Date : f.Day); back.Visibility = f == null ? Visibility.Collapsed : Visibility.Visible; Light(); if (f != null) { text.Focus(); text.CaretIndex = text.Text.Length; }
        }
        void Keep()
        {
            DateTime d = (DateTime)((ComboBoxItem)day.SelectedItem).Tag, now = DateTime.Now; if (old == null && day.SelectedIndex == 0) d = now.Date; DateTime at = old != null ? d + PhoneLog.At(old.At).TimeOfDay : d == now.Date ? now : d.AddHours(12); if (at > now) at = now;
            try { FeelStore.Put(new Feeling { Id = old != null ? old.Id : Guid.NewGuid().ToString("N"), At = Reminder.Ms(at.ToUniversalTime()), Text = text.Text, Mood = mood, Tags = tags.Chosen }); Fix(null); status.Text = "Записала. Это видно в «Карте жизни»"; } catch (Exception ex) { status.Text = ex.Message; }
        }
        static Button Small(string s) { return new Button { Content = s, Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 6, 0) }; }
        void Fill()
        {
            List<Feeling> l; try { l = FeelStore.Load(); } catch (Exception ex) { status.Text = ex.Message; return; } list.Children.Clear(); if (l.Count == 0) list.Children.Add(new TextBlock { Text = "Записей пока нет. Их видите только вы: они зашифрованы и лежат на этом компьютере.", Foreground = Dim, TextWrapping = TextWrapping.Wrap });
            foreach (Feeling x in l.Take(200))
            {
                Feeling f = x; var p = new StackPanel(); DateTime at = PhoneLog.At(f.At); p.Children.Add(new TextBlock { Text = at.ToString(at.Year == DateTime.Now.Year ? "d MMMM, HH:mm" : "d MMMM yyyy, HH:mm", Saver.Ru) + (f.Mood > 0 ? "   " + FeelStore.Moods[f.Mood - 1] : ""), FontSize = 13, Foreground = Dim }); if (f.Text.Length > 0) p.Children.Add(new TextBlock { Text = f.Text, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 4, 0, 0) });
                var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; foreach (string n in f.Tags) row.Children.Add(TagBar.Chip(n, TagStore.Paint(n, true), false)); var fix = Small("Изменить"); fix.Click += delegate { Fix(f); status.Text = "Исправьте запись сверху и нажмите «Сохранить»"; }; var del = Small("Удалить");
                del.Click += delegate { if (!Confirm(this, "Удалить эту запись? Вернуть её будет нельзя.", "Удалить")) return; try { FeelStore.Drop(f.Id); if (old != null && old.Id == f.Id) Fix(null); status.Text = "Запись удалена"; } catch (Exception ex) { status.Text = "Не удалилось: " + ex.Message; } }; row.Children.Add(fix); row.Children.Add(del); p.Children.Add(row);
                list.Children.Add(new Border { Child = p, Background = Calm, CornerRadius = Round, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 8) });
            }
            if (l.Count > 200) list.Children.Add(new TextBlock { Text = "Показаны последние 200 записей", Foreground = Dim });
        }
    }
}
