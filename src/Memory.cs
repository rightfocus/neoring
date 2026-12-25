// Общая память: снимки и промты, которые нужны на разных устройствах.
// Это обычная папка: каждая картинка — файл .png или .jpg, каждый промт — файл .txt в UTF-8.
// По сети NeoRing сам ничего не открывает: папку отдаёт телефону NeoRing Link по защищённой связи.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NeoRing
{
    static class MemoryStore
    {
        const string Name = "NeoRing Память";
        public static string Usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Name), Dir = Usual;
        public static bool Custom { get { return !Same(Dir, Usual); } }
        public static event Action Moved;
        // Голосовые с телефона NeoRing Link складывает в свою папку. В памяти они видны вместе с остальным.
        public static string Voices = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NeoRing Голосовые");
        static readonly string[] Sounds = { ".m4a", ".mp3", ".wav", ".ogg" }; public static bool IsSound(string f) { return Sounds.Contains(Path.GetExtension(f).ToLowerInvariant()); }
        public const int Shown = 100;
        static readonly string[] Images = { ".png", ".jpg", ".jpeg" };
        public static bool IsImage(string f) { return Images.Contains(Path.GetExtension(f).ToLowerInvariant()); }

        public static List<FileInfo> Load()
        {
            var l = new List<FileInfo>(); if (Directory.Exists(Dir)) l.AddRange(new DirectoryInfo(Dir).GetFiles()); if (Directory.Exists(Voices)) l.AddRange(new DirectoryInfo(Voices).GetFiles().Where(f => IsSound(f.Name)));
            return l.Where(f => IsImage(f.Name) || IsSound(f.Name) || f.Extension.ToLowerInvariant() == ".txt").OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name).ToList();
        }
        // Файл появляется в папке сразу целиком: телефон не должен увидеть половину.
        static string Put(string name, string ext, Action<string> write)
        {
            Directory.CreateDirectory(Dir);
            string b = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + " " + name), p = b + ext;
            for (int i = 2; File.Exists(p); i++) p = b + " (" + i + ")" + ext;
            write(p + ".tmp"); File.Move(p + ".tmp", p);
            return p;
        }
        public static string AddText(string s) { return Put("Промт", ".txt", f => File.WriteAllText(f, s, new UTF8Encoding(false))); }
        public static string AddImage(IDataObject d) { return Put("Снимок", ".png", f => Shot.Write(d, f)); }
        public static string AddPhoto(string jpg) { return Put("Фото", ".jpg", f => File.Copy(jpg, f)); }
        // ---- другая папка ----
        static bool Same(string a, string b) { return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        static bool Inside(string a, string b) { return a.StartsWith(b.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        static bool IsLink(string d) { var i = new DirectoryInfo(d); return i.Exists && (i.Attributes & FileAttributes.ReparsePoint) != 0; }
        // В выбранной папке могут лежать чужие файлы, поэтому память получает в ней свою.
        public static string Place(string picked)
        {
            string d = Path.GetFullPath(picked); if (string.Equals(Path.GetFileName(d.TrimEnd('\\')), Name, StringComparison.OrdinalIgnoreCase)) return d;
            return Path.Combine(d, Name);
        }
        static string Free(string f) { string b = Path.Combine(Path.GetDirectoryName(f), Path.GetFileNameWithoutExtension(f)), e = Path.GetExtension(f), p = f; for (int i = 2; File.Exists(p) || Directory.Exists(p); i++) p = b + " (" + i + ")" + e; return p; }
        static void Prune(string d) { try { foreach (string x in Directory.GetDirectories(d)) if (!IsLink(x)) Prune(x); if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        // NeoRing Link отдаёт телефону обычную папку. На её месте остаётся ссылка на новую, и телефон ничего не замечает.
        static bool Bridge()
        {
            try
            {
                if (IsLink(Usual)) Directory.Delete(Usual); if (Directory.Exists(Usual)) return false; // там ещё что-то лежит
                using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c mklink /J \"" + Usual + "\" \"" + Dir + "\"") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(10000);
                if (!IsLink(Usual)) return false; if (Directory.Exists(Path.Combine(Usual, "."))) return true; Directory.Delete(Usual); return false;
            }
            catch (Exception) { return false; }
        }
        // Переносит память целиком. Не вышло хоть с одним файлом — всё возвращается назад. false: телефон новую папку не увидит.
        public static bool MoveTo(string to)
        {
            string from = Dir; to = Path.GetFullPath(to); if (Same(from, to)) return true;
            if (Inside(to, from) || Inside(from, to) || Inside(to, Usual)) throw new Exception("Новая папка не может лежать внутри прежней");
            bool link = Custom && IsLink(Usual); if (link) Directory.Delete(Usual); // убирается только ссылка, файлы лежат в настоящей папке
            var done = new List<string[]>();
            try
            {
                Directory.CreateDirectory(to);
                if (Directory.Exists(from)) foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                {
                    string at = Free(Path.Combine(to, f.Substring(from.TrimEnd('\\').Length + 1))); Directory.CreateDirectory(Path.GetDirectoryName(at)); File.Move(f, at); done.Add(new[] { f, at });
                }
                Dir = to; Config.Save();
            }
            catch (Exception)
            {
                Dir = from; foreach (string[] x in done) try { File.Move(x[1], x[0]); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                Prune(to); if (link) Bridge(); throw;
            }
            if (Directory.Exists(from)) Prune(from);
            bool seen = !Custom || Bridge(); if (Moved != null) Moved(); return seen;
        }
        class Holder : System.Windows.Forms.IWin32Window { public IntPtr Handle { get; set; } }
        // Меню «Папка памяти»: в настройках и в самом окне памяти.
        public static void Menu(Window w, Button at, Action<string, bool> say)
        {
            var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)];
            Action<string, bool, Action> add = delegate(string s, bool on, Action a) { var i = new MenuItem { Header = s.Replace("_", "__"), IsEnabled = on }; i.Click += delegate { try { a(); } catch (Exception ex) { say("Не получилось: " + ex.Message, true); } }; m.Items.Add(i); };
            string now = Dir.Length > 60 ? "…" + Dir.Substring(Dir.Length - 59) : Dir; add("Сейчас: " + now, false, delegate { });
            add("Открыть папку", true, delegate { Directory.CreateDirectory(Dir); Actions.Start(Dir, ""); });
            add("Выбрать другую…", true, delegate
            {
                using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Где хранить память NeoRing" })
                    if (d.ShowDialog(new Holder { Handle = new System.Windows.Interop.WindowInteropHelper(w).Handle }) == System.Windows.Forms.DialogResult.OK) Ask(w, Place(d.SelectedPath), say);
            });
            if (Custom) add("Вернуть обычную", true, delegate { Ask(w, Usual, say); });
            m.IsOpen = true;
        }
        static async void Ask(Window w, string to, Action<string, bool> say)
        {
            if (Same(to, Dir)) { say("Память уже лежит в этой папке", false); return; }
            try
            {
                int n = Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*", SearchOption.AllDirectories).Length : 0;
                if (!NeoWindow.Confirm(w, "Хранить память здесь?\n" + to + (n > 0 ? "\n\nФайлы памяти переедут туда, всего " + n + "." : ""), "Перенести")) return;
                say("Переношу память…", false); bool seen = await System.Threading.Tasks.Task.Run(() => MoveTo(to));
                say(seen ? "Память теперь в новой папке" : "Память в новой папке, но телефон её там не увидит", !seen);
            }
            catch (Exception ex) { say("Память осталась на прежнем месте: " + ex.Message, true); }
        }
        // Удалённое не стирается, а переносится в подпапку.
        public static void Remove(string f)
        {
            string bin = Path.Combine(Dir, "Удалённые"); Directory.CreateDirectory(bin);
            string to = Path.Combine(bin, Path.GetFileName(f));
            if (File.Exists(to)) to = Path.Combine(bin, Guid.NewGuid().ToString("N") + Path.GetExtension(f));
            File.Move(f, to);
        }
    }

    class MemoryWindow : NeoWindow
    {
        readonly StackPanel list = new StackPanel();
        readonly TextBox prompt = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 70, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8), HorizontalAlignment = HorizontalAlignment.Left });
        readonly DispatcherTimer reload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        FileSystemWatcher watch, heard; MediaPlayer player; Button playing; readonly DispatcherTimer beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };

        public MemoryWindow() : base("Общая память", true)
        {
            Width = 580; Height = 680; MinWidth = 440; MinHeight = 420;
            System.Windows.Automation.AutomationProperties.SetName(prompt, "Промт");
            var add = Btn("Добавить промт", 0); var shot = Btn("Снимок в память", 8); var paste = Btn("Из буфера", 8); var dir = Btn("Папка ▾", 8);
            shot.Foreground = Brushes.White; shot.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); shot.BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8));
            var row = new WrapPanel();
            foreach (Button b in new[] { add, shot, paste, dir }) { b.Margin = new Thickness(0, 8, 8, 0); row.Children.Add(b); }
            var top = new StackPanel(); top.Children.Add(prompt); top.Children.Add(row); top.Children.Add(status);
            var p = new DockPanel(); DockPanel.SetDock(top, Dock.Top); p.Children.Add(top);
            p.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Body = p;

            add.Click += delegate
            {
                if (prompt.Text.Trim().Length == 0) { status.Text = "Сначала напишите промт"; prompt.Focus(); return; }
                Try("Промт в памяти", delegate { MemoryStore.AddText(prompt.Text.Trim()); prompt.Clear(); });
            };
            shot.Click += delegate
            {
                WindowState = WindowState.Minimized; // чтобы окно не попало на снимок
                try { Shot.Take(d => { MemoryStore.AddImage(d); Wake(); Fill("Снимок в памяти"); }); }
                catch (Exception ex) { Wake(); status.Text = "Не получилось: " + ex.Message; }
            };
            paste.Click += delegate
            {
                Try(null, delegate
                {
                    IDataObject d = Clipboard.GetDataObject();
                    string t = d == null ? null : d.GetData(DataFormats.UnicodeText) as string;
                    if (d != null && Shot.Has(d)) { MemoryStore.AddImage(d); Fill("Картинка в памяти"); }
                    else if (!string.IsNullOrWhiteSpace(t)) { MemoryStore.AddText(t.Trim()); Fill("Текст в памяти"); }
                    else status.Text = "В буфере нет ни картинки, ни текста";
                });
            };
            dir.Click += delegate { MemoryStore.Menu(this, dir, (s, bad) => status.Text = s); };
            reload.Tick += delegate { reload.Stop(); Fill(null); };
            Fill(null);
            // Всё, что пришло с другого устройства, появляется само.
            Watch(); Action moved = delegate { Dispatcher.BeginInvoke(new Action(delegate { string s = status.Text; Watch(); Fill(null); if (s.Length > 0) status.Text = s; })); }; MemoryStore.Moved += moved;
            Closed += delegate { MemoryStore.Moved -= moved; reload.Stop(); if (watch != null) watch.Dispose(); if (heard != null) heard.Dispose(); Quiet(); }; beat.Tick += delegate { Beat(); }; IsVisibleChanged += delegate { if (!IsVisible) Quiet(); };
            Loaded += delegate { if (ShowActivated) prompt.Focus(); };
        }
        void Watch()
        {
            if (watch != null) { watch.Dispose(); watch = null; } if (heard != null) { heard.Dispose(); heard = null; }
            try
            {
                Directory.CreateDirectory(MemoryStore.Dir);
                watch = new FileSystemWatcher(MemoryStore.Dir) { NotifyFilter = NotifyFilters.FileName };
                FileSystemEventHandler h = delegate { Dispatcher.BeginInvoke(new Action(delegate { reload.Stop(); reload.Start(); })); };
                watch.Created += h; watch.Deleted += h; watch.Renamed += delegate(object s, RenamedEventArgs e) { h(s, e); };
                watch.EnableRaisingEvents = true;
                if (Directory.Exists(MemoryStore.Voices)) { heard = new FileSystemWatcher(MemoryStore.Voices) { NotifyFilter = NotifyFilters.FileName }; heard.Created += h; heard.Deleted += h; heard.Renamed += delegate(object s, RenamedEventArgs e) { h(s, e); }; heard.EnableRaisingEvents = true; }
            }
            catch (Exception ex) { status.Text = "Папка памяти сейчас недоступна: " + ex.Message; }
        }
        static Button Btn(string s, double left) { return new Button { Content = s, Margin = new Thickness(left, 0, 0, 0) }; }
        static Button Small(string s) { return new Button { Content = s, Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 6, 0) }; }
        void Try(string done, Action a)
        {
            try { a(); if (done != null) Fill(done); }
            catch (COMException) { status.Text = "Буфер обмена занят другой программой, попробуйте ещё раз"; }
            catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; }
        }

        // ---- голосовые ----
        static string Time(TimeSpan t) { return (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }
        void Quiet() { beat.Stop(); if (player != null) { player.Close(); player = null; } if (playing != null) { playing.Content = "▶  Слушать"; playing = null; } }
        void Beat() { if (player == null || playing == null) return; playing.Content = "■  " + Time(player.Position) + (player.NaturalDuration.HasTimeSpan ? " из " + Time(player.NaturalDuration.TimeSpan) : ""); }
        void Listen(string f, Button b)
        {
            bool stop = playing == b; Quiet(); if (stop) return; playing = b; var p = player = new MediaPlayer(); p.MediaEnded += delegate { if (player == p) Quiet(); }; p.MediaFailed += delegate(object s, ExceptionEventArgs e) { if (player != p) return; Quiet(); status.Text = "Запись не проигрывается здесь, нажмите «Открыть»"; };
            p.Open(new Uri(f)); p.Play(); Beat(); beat.Start();
        }
        void Fill(string say)
        {
            List<FileInfo> files;
            try { files = MemoryStore.Load(); } catch (Exception ex) { status.Text = "Память не прочиталась: " + ex.Message; return; }
            Quiet(); list.Children.Clear();
            foreach (FileInfo f in files.Take(MemoryStore.Shown)) list.Children.Add(Row(f.FullName, f.LastWriteTime));
            status.Text = say ?? (files.Count == 0 ? "Пока пусто. Добавьте промт или снимок. Голосовые с телефона тоже появятся здесь" : files.Count > MemoryStore.Shown ? "Показаны последние " + MemoryStore.Shown + " из " + files.Count : "В памяти: " + files.Count);
        }
        UIElement Row(string f, DateTime when)
        {
            bool image = MemoryStore.IsImage(f), sound = MemoryStore.IsSound(f); string text = null; BitmapImage pic = null; string bad = null;
            try
            {
                if (image)
                {
                    pic = new BitmapImage(); pic.BeginInit(); pic.CacheOption = BitmapCacheOption.OnLoad; pic.DecodePixelWidth = 260;
                    using (var s = File.OpenRead(f)) { pic.StreamSource = s; pic.EndInit(); }
                }
                else if (sound) text = "Голосовое, " + Path.GetFileNameWithoutExtension(f); else text = File.ReadAllText(f, Encoding.UTF8);
            }
            catch (Exception ex) { pic = null; bad = "Не открывается: " + ex.Message; }

            var body = new StackPanel();
            if (pic != null) body.Children.Add(new Image { Source = pic, MaxHeight = 140, MaxWidth = 260, HorizontalAlignment = HorizontalAlignment.Left });
            else body.Children.Add(new TextBlock { Text = bad ?? (text.Length > 600 ? text.Substring(0, 600) + "…" : text), Foreground = new SolidColorBrush(Hue.Rgb(0xD8, 0xF6, 0xFF)), TextWrapping = TextWrapping.Wrap, MaxHeight = 96, TextTrimming = TextTrimming.CharacterEllipsis });
            var toAi = Small("Спросить ИИ"); toAi.Foreground = Brushes.White; toAi.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); toAi.BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8));
            toAi.ToolTip = image ? "Отправить снимок. Вопрос к нему можно написать в поле сверху" : "Отправить этот промт"; toAi.IsEnabled = bad == null;
            toAi.Click += delegate
            {
                Try(null, delegate
                {
                    string q = prompt.Text.Trim(); if (!image) { App.AskAi(text, null); return; }
                    byte[] jpg = Jpeg(f); prompt.Clear(); App.AskAi(q.Length > 0 ? q : "Посмотри на снимок и коротко расскажи, что на нём главное и что можно сделать дальше.", jpg);
                });
            };
            if (sound) { toAi = Small("▶  Слушать"); toAi.Foreground = Brushes.White; toAi.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); toAi.MinWidth = 110; Button hear = toAi; hear.Click += delegate { Try(null, delegate { Listen(f, hear); }); }; }
            var copy = Small("Скопировать"); var open = Small("Открыть"); var del = Small("Удалить");
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            row.Children.Add(toAi); row.Children.Add(copy); row.Children.Add(open); row.Children.Add(del);
            row.Children.Add(new TextBlock { Text = when.ToString("dd.MM HH:mm"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            body.Children.Add(row);
            copy.IsEnabled = bad == null;
            copy.Click += delegate
            {
                Try(null, delegate
                {
                    if (image) Clipboard.SetDataObject(Pack(f), true); else if (sound) { var d = new DataObject(); var files = new StringCollection(); files.Add(f); d.SetFileDropList(files); Clipboard.SetDataObject(d, true); } else Clipboard.SetText(text);
                    status.Text = "Скопировано, вставьте через Ctrl+V";
                });
            };
            open.Click += delegate { Try(null, delegate { Actions.Start(f, ""); }); };
            del.Click += delegate { Try("Перенесено в папку «Удалённые»", delegate { Quiet(); MemoryStore.Remove(f); }); };
            return new Border { Child = body, Background = Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8) };
        }
        // Для ИИ хватает 1600 точек по длинной стороне.
        public static byte[] Jpeg(string f)
        {
            BitmapSource b; using (var s = File.OpenRead(f)) b = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            double k = Math.Min(1, 1600.0 / Math.Max(b.PixelWidth, b.PixelHeight));
            var e = new JpegBitmapEncoder { QualityLevel = 85 }; e.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(new TransformedBitmap(b, new ScaleTransform(k, k)), PixelFormats.Bgr24, null, 0)));
            using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); }
        }
        // И картинка, и файл: одни программы вставляют первое, другие второе.
        static DataObject Pack(string f)
        {
            var d = new DataObject(); var files = new StringCollection(); files.Add(f); d.SetFileDropList(files);
            using (var s = File.OpenRead(f)) d.SetImage(BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            return d;
        }
    }
}
