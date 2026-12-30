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

        public static bool IsText(string f) { return Path.GetExtension(f).ToLowerInvariant() == ".txt"; }
        // Файл другого вида: он только хранится. NeoRing не читает его как текст, не отдаёт ИИ содержимое и сам не открывает.
        public static bool IsOther(string f) { return !IsImage(f) && !IsSound(f) && !IsText(f); }
        public const string Half = ".neotmp"; // так называется ещё не дописанный файл
        public static bool Seen(FileInfo f) { return !f.Name.EndsWith(Half, StringComparison.OrdinalIgnoreCase) && (!IsOther(f.Name) || (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0); }
        // Знаки, которые меняют направление письма, прячут настоящее расширение: в имени их быть не должно.
        public static string Plain(string s) { return new string(s.Where(c => !char.IsControl(c) && !(c == 0x200E || c == 0x200F || c >= 0x202A && c <= 0x202E || c >= 0x2066 && c <= 0x2069)).ToArray()); }
        public static string Weight(long n) { return n < 1024 ? n + " Б" : n < 1048576 ? (n / 1024.0).ToString("0.#") + " КБ" : (n / 1048576.0).ToString("0.#") + " МБ"; }
        // Всё, что Windows запускает, а не показывает.
        static readonly string[] Live = (".exe .msi .msp .mst .bat .cmd .com .scr .pif .cpl .dll .sys .ps1 .psm1 .psd1 .ps1xml .vbs .vbe .vb .js .jse .ws .wsf .wsh .wsc .sct .hta .lnk .url .website .reg .inf .jar .jnlp .msc .msh .appref-ms .application .appx .appxbundle .msix .msixbundle .appinstaller .gadget .chm .hlp .py .pyw .pyz .rb .pl .sh .scf .settingcontent-ms .library-ms .search-ms .iso .img .vhd .vhdx .xll .docm .dotm .xlsm .xltm .xlam .pptm .potm .ppam .ppsm .rdp .diagcab .theme .themepack .cab .accde .accdb .mdb .ade .adp .one").Split(' ');
        public static bool Runs(string f)
        {
            string e = Path.GetExtension(f).ToLowerInvariant(); return e.Length == 0 || Live.Contains(e) || (Environment.GetEnvironmentVariable("PATHEXT") ?? "").ToLowerInvariant().Split(';').Contains(e);
        }

        public static List<FileInfo> Load()
        {
            var l = new List<FileInfo>(); if (Directory.Exists(Dir)) l.AddRange(new DirectoryInfo(Dir).GetFiles()); if (Directory.Exists(Voices)) l.AddRange(new DirectoryInfo(Voices).GetFiles().Where(f => IsSound(f.Name)));
            return l.Where(Seen).OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name).ToList();
        }
        // Файл появляется в папке сразу целиком: телефон не должен увидеть половину.
        static string Put(string name, string ext, Action<string> write)
        {
            Directory.CreateDirectory(Dir);
            string b = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + " " + name), p = b + ext;
            for (int i = 2; File.Exists(p); i++) p = b + " (" + i + ")" + ext;
            write(p + Half); File.Move(p + Half, p);
            return p;
        }
        public static string AddText(string s) { return Put("Промт", ".txt", f => File.WriteAllText(f, s, new UTF8Encoding(false))); }
        public static void SetText(string f, string s) { File.WriteAllText(f + Half, s, new UTF8Encoding(false)); File.Replace(f + Half, f, null); BoardStore.Touch(f); }
        public static string AddImage(IDataObject d) { return Put("Снимок", ".png", f => Shot.Write(d, f)); }
        public static string AddPhoto(string jpg) { return Put("Фото", ".jpg", f => File.Copy(jpg, f)); }
        public static string AddDrawing(byte[] png) { return Put("Рисунок", ".png", f => File.WriteAllBytes(f, png)); }
        public static string AddTune(string name, byte[] wav) { return Put(name, ".wav", f => File.WriteAllBytes(f, wav)); }
        public static string AddSound(string name, string file) { return Put(name, Path.GetExtension(file), f => File.Copy(file, f)); }
        // ---- несколько картинок или файлов одной записью ----
        // Главным становится первый файл, остальные лежат в папке этой записи. Запись появляется последней, когда всё уже на месте.
        public const int MostGroup = 100; static readonly string[] More = { ".bmp", ".gif", ".tif", ".tiff" }; public static bool Picture(string f) { return IsImage(f) || More.Contains(Path.GetExtension(f).ToLowerInvariant()); }
        public static string AddGroup(IEnumerable<string> files)
        {
            var l = files.Distinct(StringComparer.OrdinalIgnoreCase).ToList(); if (l.Count == 0) throw new Exception("файлы не выбраны"); if (l.Count > MostGroup) throw new Exception("за один раз можно добавить до " + MostGroup + " файлов, выбрано " + l.Count);
            foreach (string f in l) if (!File.Exists(f)) throw new Exception("«" + Path.GetFileName(f) + "» не файл. Папку можно открыть и выбрать файлы в ней");
            string main = l.FirstOrDefault(IsImage) ?? l.FirstOrDefault(Picture) ?? l[0]; l.Remove(main); l.Insert(0, main); bool pics = l.All(Picture), turn = Picture(main) && !IsImage(main); string stem = Plain(Path.GetFileNameWithoutExtension(main)).Trim(); if (stem.Length > 80) stem = stem.Substring(0, 80).Trim(); string ext = turn ? ".png" : Path.GetExtension(main);
            return Put(pics ? l.Count > 1 ? "Картинки" : "Фото" : stem.Length > 0 ? stem : "Файл", ext, delegate(string tmp)
            {
                string at = tmp.Substring(0, tmp.Length - Half.Length), d = NoteFiles.Dir(at); if (Directory.Exists(d)) throw new Exception("папка этой записи уже занята, попробуйте ещё раз"); DateTime t = DateTime.UtcNow;
                try { One(main, tmp, turn); for (int i = 1; i < l.Count; i++) { string to = NoteFiles.Place(at, Path.GetFileName(l[i])); One(l[i], to, false); File.SetCreationTimeUtc(to, t.AddMilliseconds(i * 20)); } }
                catch (Exception) { if (File.Exists(tmp)) File.Delete(tmp); if (Directory.Exists(d)) Directory.Delete(d, true); throw; } // папку только что создали мы сами
            });
        }
        static void One(string from, string to, bool png)
        {
            if (!png) File.Copy(from, to); else { BitmapFrame b; using (var s = File.OpenRead(from)) try { b = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); } catch (Exception) { throw new Exception("«" + Path.GetFileName(from) + "» не открывается как картинка"); } var e = new PngBitmapEncoder(); e.Frames.Add(b); using (var o = File.Create(to)) e.Save(o); }
            File.SetAttributes(to, FileAttributes.Normal); File.SetLastWriteTimeUtc(to, DateTime.UtcNow);
        }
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
        // Другое фото или звук вместо прежнего. Имя записи не меняется, поэтому подпись, теги и карточка остаются при ней, а прежний файл ложится в «Удалённые».
        public static void Swap(string f, string with)
        {
            string tmp = f + Half, ext = Path.GetExtension(f).ToLowerInvariant(), other = Path.GetExtension(with).ToLowerInvariant(); if (string.Equals(Path.GetFullPath(f), Path.GetFullPath(with), StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                if (IsImage(f))
                {
                    BitmapFrame b; using (var s = File.OpenRead(with)) try { b = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); } catch (Exception) { throw new Exception("этот файл не открывается как картинка"); }
                    if (ext == other) File.Copy(with, tmp, true); else { BitmapEncoder e = ext == ".png" ? (BitmapEncoder)new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 93 }; e.Frames.Add(BitmapFrame.Create(ext == ".png" ? (BitmapSource)b : new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0))); using (var o = File.Create(tmp)) e.Save(o); }
                }
                else { if (ext != other) throw new Exception("нужен такой же вид файла, " + ext); File.Copy(with, tmp, true); }
                File.SetAttributes(tmp, FileAttributes.Normal); string bin = Path.Combine(Dir, "Удалённые"); Directory.CreateDirectory(bin); File.Copy(f, Free(Path.Combine(bin, Path.GetFileName(f)))); File.Replace(tmp, f, null); BoardStore.Touch(f);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        // Удалённое не стирается, а переносится в подпапку.
        // Ответ: строка, по которой запись вернёт Back.
        public static string Remove(string f)
        {
            string bin = Path.Combine(Dir, "Удалённые"); Directory.CreateDirectory(bin);
            string to = Path.Combine(bin, Path.GetFileName(f));
            if (File.Exists(to) || Directory.Exists(NoteFiles.Dir(to))) to = Path.Combine(bin, Guid.NewGuid().ToString("N") + Path.GetExtension(f));
            Card card = null; string last = null; try { card = BoardStore.Of(f); if (card != null) last = BoardStore.Title(f); } catch (Exception) { }
            File.Move(f, to); try { NoteFiles.Follow(f, to); } catch (IOException) { } // добавленные файлы идут следом
            if (card != null) try { BoardStore.SetText(card.Id, last); } catch (Exception) { } // карточка остаётся и помнит последний текст
            return Path.GetFileName(to) + "|" + Path.GetFileName(f);
        }
        // Вернуть удалённое. Подпись, теги и карточка помнят имя записи, поэтому находятся сами. null: такого в «Удалённых» нет.
        public static string Back(string was)
        {
            string[] p = (was ?? "").Split('|'); if (p.Length != 2 || p.Any(x => x.Length == 0 || x.Length > 255 || x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) || !string.Equals(Path.GetExtension(p[0]), Path.GetExtension(p[1]), StringComparison.OrdinalIgnoreCase)) return null;
            string from = Path.Combine(Dir, "Удалённые", p[0]), to = Path.Combine(Dir, p[1]); if (!File.Exists(from)) return null; for (int i = 2; File.Exists(to) || Directory.Exists(NoteFiles.Dir(to)); i++) to = Path.Combine(Dir, Path.GetFileNameWithoutExtension(p[1]) + " (" + i + ")" + Path.GetExtension(p[1]));
            File.Move(from, to); try { NoteFiles.Follow(from, to); } catch (IOException) { } try { BoardStore.Touch(to); } catch (Exception) { } return to;
        }
    }

    class MemoryWindow : NeoWindow
    {
        readonly StackPanel list = new StackPanel(); readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly TextBox prompt = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 70, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8), HorizontalAlignment = HorizontalAlignment.Left });
        readonly DispatcherTimer reload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        FileSystemWatcher watch, heard; MediaPlayer player; Button playing; readonly DispatcherTimer beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };

        // tags: теги новой записи или промта, который правят. show: какой тег показывать, null: всё. tagging: у какой записи раскрыты теги.
        readonly TagBar tags; readonly ComboBox filter = new ComboBox { Width = 190, Height = 30, FontSize = 13, ToolTip = "Какие записи показать" }; string show, tagging; bool filling;
        void Mark(string f) { if (tags.Chosen.Count > 0) TagStore.Set(f, tags.Chosen); tags.Chosen = new List<string>(); }
        readonly Button add = Btn("Добавить промт", 0);
        // Выбор нескольких записей для таск трекера. need: сколько записей показать, чтобы нашлась нужная. found: её обвести.
        readonly WrapPanel pickbar = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8) }; readonly HashSet<string> picked = new HashSet<string>(); readonly Button choose = Btn("Выбрать", 8), send = Btn("", 0), every = Btn("Отметить все", 8); bool picking; string aim, inside; int need; string found;
        readonly Dictionary<string, CheckBox> boxes = new Dictionary<string, CheckBox>();
        public void Pick(bool on, string to = null, string project = null) // to: на какую доску переносим, null: спросить
        {
            if (on && editing != null) { status.Text = "Сначала сохраните или отмените правку записи"; return; }
            picking = on; marking = false; last = null; drop.Visibility = Visibility.Collapsed; aim = to; inside = project; picked.Clear(); tagging = found = null; pickbar.Visibility = on ? Visibility.Visible : Visibility.Collapsed; choose.Visibility = on ? Visibility.Collapsed : Visibility.Visible; Fill(on ? "Отметьте записи, которые станут задачами" : null);
        }
        // Выделение нажатием. marks: рамки показанных записей по порядку; last: от неё тянется выделение с Shift; undone: что вернёт кнопка «Вернуть».
        readonly Dictionary<string, Border> marks = new Dictionary<string, Border>(); readonly List<string> order = new List<string>(); string last, press; List<string> undone = new List<string>(); readonly Button drop = Btn("", 0), undo = Btn("", 8); bool marking;
        static Brush Lit { get { return new SolidColorBrush(Color.FromArgb(70, 0x22, 0xE6, 0xFF)); } }
        void Paint1(string f) { Border b; if (!marks.TryGetValue(f, out b)) return; bool on = !picking && picked.Contains(f); b.Background = on ? Lit : Calm; b.BorderBrush = on || f == found ? new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)) : (Brush)Brushes.Transparent; }
        void Marked() { if (picking) return; bool on = marking || picked.Count > 0; pickbar.Visibility = on ? Visibility.Visible : Visibility.Collapsed; choose.Visibility = on ? Visibility.Collapsed : Visibility.Visible; drop.Visibility = Visibility.Visible; drop.Content = "Удалить" + (picked.Count > 0 ? ": " + picked.Count : ""); drop.IsEnabled = send.IsEnabled = picked.Count > 0; send.Content = "В таск трекер"; bool full = order.Count > 0 && order.All(x => picked.Contains(x) || x == editing); every.Content = full ? "Снять все" : "Отметить все"; every.IsEnabled = order.Count > 0; }
        void Toggle(string f, bool range)
        {
            if (f == editing) return; int a = range && last != null ? order.IndexOf(last) : -1, b = order.IndexOf(f); if (a >= 0 && b >= 0) { for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) if (order[i] != editing) { picked.Add(order[i]); Paint1(order[i]); } } else { if (!picked.Remove(f)) picked.Add(f); last = f; Paint1(f); }
            list.Focusable = true; list.FocusVisualStyle = null; list.Focus(); Marked(); status.Text = picked.Count > 0 ? "Выделено: " + picked.Count : "";
        }
        void All1() { bool on = !order.All(x => picked.Contains(x) || x == editing); foreach (string f in order) { if (on && f != editing) picked.Add(f); else picked.Remove(f); Paint1(f); } Marked(); status.Text = picked.Count > 0 ? "Выделено: " + picked.Count : ""; }
        void Unmark() { marking = false; foreach (string f in picked.ToList()) { picked.Remove(f); Paint1(f); } last = null; Marked(); status.Text = ""; }
        void Erase(IEnumerable<string> l)
        {
            var back = new List<string>(); string bad = null; Quiet(); double at = scroll.VerticalOffset; foreach (string f in l.ToList()) try { if (File.Exists(f)) back.Add(MemoryStore.Remove(f)); picked.Remove(f); if (editing == f) editing = draft = null; } catch (Exception ex) { bad = ex.Message; }
            if (back.Count > 0) { undone = back; undo.Content = "Вернуть: " + back.Count; undo.Visibility = Visibility.Visible; } if (bad == null) { marking = false; last = null; } Fill((back.Count > 0 ? "Перенесено в «Удалённые»: " + Said(back.Count) : "") + (bad == null ? "" : (back.Count > 0 ? ". " : "") + "Не всё удалилось: " + bad)); Marked(); scroll.ScrollToVerticalOffset(at);
        }
        void Restore() { int n = 0; string bad = null; foreach (string s in undone.ToList()) try { if (MemoryStore.Back(s) != null) n++; undone.Remove(s); } catch (Exception ex) { bad = ex.Message; } if (undone.Count == 0) undo.Visibility = Visibility.Collapsed; Fill(bad != null ? "Не всё вернулось: " + bad : n > 0 ? "Вернулось: " + Said(n) : "В папке «Удалённые» этих записей уже нет"); }
        void Count1() { send.Content = (BoardStore.FlowName(aim).Length > 0 ? "На доску «" + BoardStore.FlowName(aim).Replace("_", "__") + "»" : "В таск трекер") + (picked.Count > 0 ? ": " + picked.Count : ""); send.IsEnabled = picked.Count > 0; bool full = boxes.Count > 0 && boxes.Keys.All(picked.Contains); every.Content = full ? "Снять все" : "Отметить все"; every.IsEnabled = boxes.Count > 0; }
        static string Said(int n) { int d = n % 10, h = n % 100; return n + (d == 1 && h != 11 ? " запись" : d >= 2 && d <= 4 && (h < 12 || h > 14) ? " записи" : " записей"); }
        // Показать одну запись, например ту, из которой сделана карточка.
        public void Find(string f)
        {
            if (editing != null && editing != f) { status.Text = "Сначала сохраните или отмените правку записи"; return; } if (picking) Pick(false);
            show = null; int at = MemoryStore.Load().FindIndex(x => string.Equals(x.FullName, f, StringComparison.OrdinalIgnoreCase)); if (at < 0) { Fill("Этой записи в памяти уже нет"); return; }
            need = at + 1; found = f; Fill("Запись обведена"); var row = (FrameworkElement)list.Children[at]; Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { row.BringIntoView(); }));
        }
        // Запись правят прямо на её месте. more: дописывают к тексту, сам он не меняется. draft переживает обновление списка.
        DateTime told; string editing, draft; bool more; TextBox field;
        void Edit(string f, bool add1, string text) { if (!picking) { picked.Remove(f); Marked(); } editing = f; more = add1; draft = text; double at = scroll.VerticalOffset; Fill(null); scroll.ScrollToVerticalOffset(at); if (field != null) { field.Focus(); field.CaretIndex = field.Text.Length; Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { if (field != null) ((FrameworkElement)field.Parent).BringIntoView(); })); } }
        // used: добавленный файл, который стал главным; из добавленных он уходит.
        void Change(string f, string with, string used)
        {
            Quiet(); Try("Готово. Прежний файл лежит в папке «Удалённые»", delegate { MemoryStore.Swap(f, with); if (used != null) NoteFiles.Remove(used); });
        }
        void Done(string f, bool image)
        {
            Try("Сохранено", delegate
            {
                string t = draft.Trim(); bool plain = MemoryStore.IsText(f); if (!File.Exists(f)) throw new Exception("этой записи уже нет");
                if (plain) { if (t.Length == 0) throw new Exception(more ? "напишите, что добавить" : "текст пустой. Чтобы убрать запись, нажмите «Удалить»"); MemoryStore.SetText(f, more ? File.ReadAllText(f, Encoding.UTF8).TrimEnd() + "\r\n\r\n" + t : t); } else MemoStore.Set(f, t);
                editing = draft = null;
            });
        }
        public MemoryWindow() : base("Общая память", true)
        {
            Width = 700; Height = 700; MinWidth = 480; MinHeight = 420;
            System.Windows.Automation.AutomationProperties.SetName(prompt, "Промт");
            tags = new TagBar(s => status.Text = s) { Margin = new Thickness(0, 8, 0, 0) }; var shot = Btn("Снимок в память", 8); var paste = Btn("Из буфера", 8); var photos = Btn("Картинки", 8); photos.ToolTip = "Выбрать одну или несколько. Они лягут одной записью"; var any = Btn("Файлы", 8); any.ToolTip = "Выбрать один или несколько любых файлов. Они лягут одной записью. Ещё их можно перетащить в это окно"; var dir = Btn("Папка ▾", 8);
            shot.Foreground = Brushes.White; shot.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); shot.BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8));
            var row = new WrapPanel();
            foreach (Button b in new[] { add, shot, photos, any, paste, dir, choose }) { b.Margin = new Thickness(0, 8, 8, 0); row.Children.Add(b); }
            var top = new StackPanel(); top.Children.Add(prompt); top.Children.Add(tags); top.Children.Add(row); var see = new DockPanel(); filter.VerticalAlignment = VerticalAlignment.Center; System.Windows.Automation.AutomationProperties.SetName(filter, "Показать записи с тегом"); DockPanel.SetDock(filter, Dock.Right); see.Children.Add(filter); DockPanel.SetDock(undo, Dock.Right); undo.Margin = new Thickness(8, 0, 8, 0); undo.VerticalAlignment = VerticalAlignment.Center; see.Children.Add(undo); see.Children.Add(status); top.Children.Add(see);
            choose.ToolTip = "Нажимайте на записи, чтобы выделить их, и удалите сразу все или перенесите в таск трекер. Shift: выделить всё между двумя нажатиями"; drop.ToolTip = "Перенести выделенное в папку «Удалённые» (Delete)"; undo.Visibility = Visibility.Collapsed; undo.ToolTip = "Вернуть последнее удалённое"; send.Foreground = Brushes.White; send.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); var stop = Btn("Отмена", 8); pickbar.Children.Add(drop); send.Margin = new Thickness(8, 0, 0, 0); pickbar.Children.Add(send); pickbar.Children.Add(every); pickbar.Children.Add(stop); top.Children.Add(pickbar);
            choose.Click += delegate { marking = true; Marked(); status.Text = "Нажимайте на записи, чтобы выделить их"; }; stop.Click += delegate { if (picking) Pick(false); else Unmark(); }; drop.Click += delegate { Erase(picked); }; undo.Click += delegate { Restore(); };
            PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                if (picking || Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase || !marking && picked.Count == 0) return;
                if (e.Key == Key.Escape) { e.Handled = true; Unmark(); } else if (e.Key == Key.Delete && picked.Count > 0) { e.Handled = true; Erase(picked); } else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (!order.All(picked.Contains)) All1(); }
            };
            every.Click += delegate { if (!picking) { All1(); return; } bool on = !boxes.Keys.All(picked.Contains); foreach (var b in boxes.ToList()) b.Value.IsChecked = on; };
            send.Click += delegate { if (!picking) { var go = order.Where(picked.Contains).Where(f => BoardStore.Of(f) == null).ToList(); if (go.Count == 0) { status.Text = "Эти записи уже есть в таск трекере"; return; } Try(null, delegate { BoardStore.Where(send, null, to => Try(null, delegate { int n = BoardStore.PutFiles(to, "", go); Unmark(); Fill("На доске «" + BoardStore.FlowName(to) + "»: " + Said(n) + ", колонка «Нужно сделать»"); })); }); return; } Try(null, delegate { BoardStore.Where(send, aim, to => Try(null, delegate { int n = BoardStore.PutFiles(to, to == aim ? inside : "", MemoryStore.Load().Select(f => f.FullName).Where(picked.Contains)); Pick(false); status.Text = "На доске «" + BoardStore.FlowName(to) + "»: " + Said(n) + ", колонка «Нужно сделать»"; })); }); };
            filter.SelectionChanged += delegate { if (filling) return; found = null; show = filter.SelectedIndex > 0 ? (string)filter.SelectedItem : null; Fill(null); };
            var p = new DockPanel(); DockPanel.SetDock(top, Dock.Top); p.Children.Add(top);
            scroll.Content = list; p.Children.Add(scroll);
            Body = p;

            add.Click += delegate
            {
                if (prompt.Text.Trim().Length == 0) { status.Text = "Сначала напишите промт"; prompt.Focus(); return; }
                Try("Промт в памяти", delegate { Mark(MemoryStore.AddText(prompt.Text.Trim())); prompt.Clear(); });
            };
            shot.Click += delegate
            {
                WindowState = WindowState.Minimized; // чтобы окно не попало на снимок
                try { Shot.Take(d => { Mark(MemoryStore.AddImage(d)); Wake(); Fill("Снимок в памяти"); }); }
                catch (Exception ex) { Wake(); status.Text = "Не получилось: " + ex.Message; }
            };
            paste.Click += delegate
            {
                Try(null, delegate
                {
                    IDataObject d = Clipboard.GetDataObject();
                    string t = d == null ? null : d.GetData(DataFormats.UnicodeText) as string;
                    string[] l = d == null ? null : d.GetData(DataFormats.FileDrop) as string[]; if (l != null) { Group(l); return; }
                    if (d != null && Shot.Has(d)) { Mark(MemoryStore.AddImage(d)); Fill("Картинка в памяти"); }
                    else if (!string.IsNullOrWhiteSpace(t)) { Mark(MemoryStore.AddText(t.Trim())); Fill("Текст в памяти"); }
                    else status.Text = "В буфере нет ни картинки, ни текста";
                });
            };
            photos.Click += delegate { Many("Какие картинки добавить", "Картинки|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff"); }; any.Click += delegate { Many("Какие файлы добавить", "Все файлы|*.*"); };
            // Файлы можно бросить в любое место окна. У открытой правки свой приём: там они добавляются к самой записи.
            AllowDrop = true; DragEventHandler over = delegate(object o, DragEventArgs e) { if (editing != null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return; e.Effects = DragDropEffects.Copy; e.Handled = true; }; PreviewDragEnter += over; PreviewDragOver += over;
            PreviewDrop += delegate(object o, DragEventArgs e) { var l = editing != null ? null : e.Data.GetData(DataFormats.FileDrop) as string[]; if (l == null) return; e.Handled = true; Group(l); };
            prompt.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control) return; try { var l = Clipboard.GetData(DataFormats.FileDrop) as string[]; if (l != null) { e.Handled = true; Group(l); } } catch (COMException) { status.Text = "Буфер обмена занят другой программой, попробуйте ещё раз"; } };
            dir.Click += delegate { MemoryStore.Menu(this, dir, (s, bad) => status.Text = s); };
            reload.Tick += delegate { reload.Stop(); Fill((DateTime.UtcNow - told).TotalSeconds < 5 ? status.Text : null); };
            Fill(null);
            // Всё, что пришло с другого устройства, появляется само.
            Watch(); Action moved = delegate { Dispatcher.BeginInvoke(new Action(delegate { string s = status.Text; Watch(); Fill(null); if (s.Length > 0) status.Text = s; })); }; MemoryStore.Moved += moved; TagStore.Changed += moved; MemoStore.Changed += moved; BoardStore.Changed += moved;
            Closed += delegate { MemoryStore.Moved -= moved; TagStore.Changed -= moved; MemoStore.Changed -= moved; BoardStore.Changed -= moved; reload.Stop(); if (watch != null) watch.Dispose(); if (heard != null) heard.Dispose(); Quiet(); }; beat.Tick += delegate { Beat(); }; IsVisibleChanged += delegate { if (!IsVisible) Quiet(); };
            Loaded += delegate { if (ShowActivated) prompt.Focus(); };
        }
        void Many(string title, string filter) { var d = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter, Multiselect = true }; if (d.ShowDialog(this) == true) Group(d.FileNames); }
        bool adding;
        async void Group(string[] files)
        {
            if (adding) { status.Text = "Ещё добавляю прошлые файлы"; return; } adding = true; var mark1 = tags.Chosen; Fill("Добавляю: " + files.Length + "…");
            try { string f = await System.Threading.Tasks.Task.Run(() => MemoryStore.AddGroup(files)); if (mark1.Count > 0) { TagStore.Set(f, mark1); tags.Chosen = new List<string>(); } need = 0; Fill(files.Length == 1 ? "Файл в памяти" : "В памяти одной записью: " + files.Length); }
            catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; } finally { adding = false; }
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
        static Button Small(string s) { return new Button { Content = s, Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 4, 6, 0) }; }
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
            try
            {
                filling = true; filter.Items.Clear(); filter.Items.Add("Все записи"); foreach (var t in TagStore.All) filter.Items.Add(t.Name); if (show != null && !filter.Items.Contains(show)) show = null; filter.SelectedItem = show ?? "Все записи"; filling = false;
                if (show != null) files = files.Where(f => TagStore.Of(f.FullName).Contains(show)).ToList();
            }
            catch (Exception ex) { filling = false; status.Text = ex.Message; }
            bool typing = field != null && field.IsKeyboardFocused; int caret = field == null ? 0 : field.CaretIndex; field = null; Quiet(); list.Children.Clear(); boxes.Clear(); marks.Clear(); order.Clear(); int most = Math.Max(MemoryStore.Shown, need); Dictionary<string, Card> cards = new Dictionary<string, Card>(StringComparer.OrdinalIgnoreCase); string wrong = null; try { foreach (Card c in BoardStore.Load()) if (c.File.Length > 0) cards[c.File] = c; } catch (Exception ex) { wrong = ex.Message; }
            foreach (FileInfo f in files.Take(most)) { Card c; cards.TryGetValue(f.Name, out c); list.Children.Add(Row(f.FullName, f.LastWriteTime, c)); } if (picking) { picked.RemoveWhere(f => !boxes.ContainsKey(f)); Count1(); } else { picked.RemoveWhere(f => !marks.ContainsKey(f)); Marked(); }
            if (typing && field != null) { field.Focus(); field.CaretIndex = Math.Min(caret, field.Text.Length); }
            if (say != null) told = DateTime.UtcNow; status.Text = say ?? wrong ?? (files.Count == 0 && show != null ? "С тегом «" + show + "» записей нет" : files.Count == 0 ? "Пока пусто. Добавьте промт или снимок. Голосовые с телефона тоже появятся здесь" : files.Count > most ? "Показаны последние " + most + " из " + files.Count : "В памяти: " + files.Count);
        }
        UIElement Row(string f, DateTime when, Card card)
        {
            bool image = MemoryStore.IsImage(f), sound = MemoryStore.IsSound(f), other = MemoryStore.IsOther(f); string text = null; List<Tone> tune = null; BitmapImage pic = null; string bad = null;
            try
            {
                if (image)
                {
                    pic = new BitmapImage(); pic.BeginInit(); pic.CacheOption = BitmapCacheOption.OnLoad; pic.DecodePixelWidth = 260;
                    using (var s = File.OpenRead(f)) { pic.StreamSource = s; pic.EndInit(); }
                }
                else if (other) text = MemoryStore.Plain(Path.GetFileName(f)) + "\n" + MemoryStore.Weight(new FileInfo(f).Length); else if (sound && (tune = Tune.Read(f)) != null) text = "Мелодия" + (Tune.Title(f) == "Мелодия" ? "" : " «" + Tune.Title(f) + "»") + ", " + Tune.Time(Tune.Length(tune)); else if (sound) text = "Голосовое, " + Path.GetFileNameWithoutExtension(f); else text = File.ReadAllText(f, Encoding.UTF8);
            }
            catch (Exception ex) { pic = null; bad = "Не открывается: " + ex.Message; }

            bool plain = !image && !sound && !other && bad == null; string memo = ""; if (!plain) try { memo = MemoStore.Of(f); } catch (Exception ex) { status.Text = ex.Message; }
            var body = new StackPanel(); List<string> extra; try { extra = NoteFiles.List(f); } catch (Exception) { extra = new List<string>(); } bool sheet = editing != f && pic != null && extra.Any(MemoryStore.IsImage); // несколько картинок: ровная сетка вместо одной большой
            if (editing == f && plain && !more) { } // текст виден в поле ниже
            else if (sheet) body.Children.Add(new TextBlock { Text = extra.All(MemoryStore.IsImage) ? "Картинок: " + (extra.Count + 1) : "Файлов: " + (extra.Count + 1), FontSize = 13, Opacity = .8 }); else if (pic != null) body.Children.Add(new Image { Source = pic, MaxHeight = 140, MaxWidth = 260, HorizontalAlignment = HorizontalAlignment.Left });
            else body.Children.Add(new TextBlock { Text = bad ?? (text.Length > 600 ? text.Substring(0, 600) + "…" : text), Foreground = new SolidColorBrush(Hue.Rgb(0xD8, 0xF6, 0xFF)), TextWrapping = TextWrapping.Wrap, MaxHeight = 96, TextTrimming = TextTrimming.CharacterEllipsis });
            var toAi = Small("Спросить ИИ"); toAi.Foreground = Brushes.White; toAi.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); toAi.BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8));
            toAi.ToolTip = image ? "Отправить снимок. Вопрос к нему можно написать в поле сверху" : "Отправить этот промт"; toAi.IsEnabled = bad == null;
            toAi.Click += delegate
            {
                Try(null, delegate
                {
                    string q = prompt.Text.Trim(); if (!image) { App.AskAi(text, null); return; }
                    var shots = new[] { f }.Concat(extra.Where(MemoryStore.IsImage)).Take(16).ToList(); byte[] jpg = shots.Count > 1 ? Sheet(shots) : Jpeg(f); prompt.Clear(); App.AskAi((shots.Count > 1 ? "На снимке собраны " + shots.Count + " картинок, у каждой в углу её номер.\n\n" : "") + (memo.Length > 0 ? "Подпись к снимку: " + memo + "\n\n" : "") + (q.Length > 0 ? q : "Посмотри на снимок и коротко расскажи, что на нём главное и что можно сделать дальше."), jpg);
                });
            };
            if (sound) { toAi = Small("▶  Слушать"); toAi.Foreground = Brushes.White; toAi.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); toAi.MinWidth = 110; Button hear = toAi; hear.Click += delegate { Try(null, delegate { Listen(f, hear); }); }; }
            if (other) { toAi = Small("Показать в папке"); toAi.Click += delegate { Try(null, delegate { Actions.Start("explorer.exe", "/select,\"" + f + "\""); }); }; }
            var copy = Small("Скопировать"); var open = Small(tune != null ? "В пианино" : image || sound || other ? "Открыть" : "Изменить"); var del = Small("Удалить");
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            row.Children.Add(toAi); row.Children.Add(copy); row.Children.Add(open); row.Children.Add(del);
            row.Children.Add(new TextBlock { Text = when.ToString("dd.MM HH:mm"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 4, 0, 0) });
            if (editing == f)
            {
                field = new TextBox { Text = draft, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, MinHeight = plain && !more ? 130 : 84, MaxHeight = 340, MaxLength = plain ? 0 : MemoStore.Most, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 8, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                System.Windows.Automation.AutomationProperties.SetName(field, plain ? more ? "Что добавить" : "Текст записи" : "Подпись"); TextBox own = field; own.TextChanged += delegate { if (field == own) draft = own.Text; };
                Action leave = delegate { editing = draft = null; Fill("Ничего не изменилось"); }; own.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Done(f, image); } else if (e.Key == Key.Escape) { e.Handled = true; leave(); } };
                var ok = Small("Сохранить"); ok.Foreground = Brushes.White; ok.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); ok.ToolTip = "Ctrl+Enter"; ok.Click += delegate { Done(f, image); }; var no = Small("Отмена"); no.Click += delegate { leave(); }; var two = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) }; two.Children.Add(ok); two.Children.Add(no);
                // Файлы записи: своё фото или звук можно заменить, рядом добавить ещё.
                Func<string, FrameworkElement> cap = s => new TextBlock { Text = s, FontSize = 12, Margin = new Thickness(0, 10, 0, 0) }; bool main = !plain && tune == null;
                if (main)
                {
                    var self = new WrapPanel(); var swap = Small(image ? "Заменить фото" : other ? "Заменить файл" : "Заменить звук"); swap.Click += delegate { var d = new Microsoft.Win32.OpenFileDialog { Title = image ? "Какое фото поставить" : other ? "Какой файл поставить" : "Какой звук поставить", Filter = image ? "Фото и картинки|*.png;*.jpg;*.jpeg;*.bmp;*.gif" : (other ? "Такой же файл|*" : "Такой же звук|*") + Path.GetExtension(f) }; if (d.ShowDialog(this) == true) Change(f, d.FileName, null); }; self.Children.Add(swap);
                    if (image) { var take = Small("Убрать фото"); take.ToolTip = "Вместо него главным станет первое из добавленных фото"; take.Click += delegate { string next = NoteFiles.List(f).FirstOrDefault(MemoryStore.IsImage); if (next == null) status.Text = "Это единственное фото. Сначала добавьте другое или удалите запись целиком"; else Change(f, next, next); }; self.Children.Add(take); } body.Children.Add(self);
                }
                if (!more) { var pins = new PinStrip(this, () => new Note { File = f }, s => File.Exists(f), s => status.Text = s) { What = "записи" }; body.Children.Add(cap("Файлы")); body.Children.Add(pins); pins.Listen(body); pins.Fill(); }
                if (plain && more || !plain) body.Children.Add(new TextBlock { Text = plain ? "Что добавить в конец" : "Подпись", FontSize = 12, Margin = new Thickness(0, 10, 0, 0) }); body.Children.Add(field); body.Children.Add(two);
            }
            else if (memo.Length > 0) body.Children.Add(new TextBlock { Text = memo, Foreground = new SolidColorBrush(Hue.Rgb(0xD8, 0xF6, 0xFF)), TextWrapping = TextWrapping.Wrap, MaxHeight = 160, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = memo.Length > 300 ? memo : null, Margin = new Thickness(0, 8, 0, 0) });
            if (editing != f && !plain && (bad == null || image || sound || other)) { var note = Small("Изменить"); note.ToolTip = bad != null ? "Запись не открывается: можно заменить её файл или подписать" : "Подпись и файлы этой записи"; note.Click += delegate { Edit(f, false, memo); }; row.Children.Insert(3, note); }
            if ((editing != f || more) && Directory.Exists(NoteFiles.Dir(f))) { var kept1 = new PinStrip(this, () => new Note { File = f }, s => true, s => status.Text = s) { Plain = true }; if (sheet) { kept1.First = f; kept1.Side = 104; kept1.MaxHeight = 460; } if (extra.Count > 0) { body.Children.Add(kept1); kept1.Fill(); } }
            if (editing != f && !picking) body.Children.Add(row); List<string> mine; try { mine = TagStore.Of(f); } catch (Exception) { mine = new List<string>(); }
            if (tagging == f)
            {
                var bar = new TagBar(s => status.Text = s) { Margin = new Thickness(0, 10, 0, 0), Chosen = mine }; bar.Picked1 += delegate { Try(null, delegate { TagStore.Set(f, bar.Chosen); }); }; body.Children.Add(bar);
            }
            else if (mine.Count > 0) { var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; foreach (string n in mine) chips.Children.Add(TagBar.Chip(n, TagStore.Paint(n), false)); body.Children.Add(chips); }
            // Метка: эта запись ещё и карточка таск трекера, и в какой она колонке.
            if (card != null)
            {
                Button task = TagBar.Press(TagBar.Chip("Задача: " + BoardStore.Name(card.State) + " · " + BoardStore.FlowName(card.Flow), BoardStore.Paint(card.State), true, false), "Задача, " + BoardStore.Name(card.State) + ", доска " + BoardStore.FlowName(card.Flow)); task.ToolTip = "Эта запись есть в таск трекере. Щелчок: сменить колонку или доску"; task.HorizontalAlignment = HorizontalAlignment.Left; task.Margin = new Thickness(0, 10, 0, 0);
                task.Click += delegate { BoardStore.Menu(task, card, s => status.Text = s, true); }; body.Children.Add(task);
            }
            else { var task = Small("В таск трекер"); task.ToolTip = "Сделать из записи карточку в колонке «Нужно сделать»"; task.Click += delegate { Try(null, delegate { BoardStore.Where(task, null, to => Try(null, delegate { BoardStore.AddFiles(to, new[] { f }); status.Text = "Карточка на доске «" + BoardStore.FlowName(to) + "», колонка «Нужно сделать»"; })); }); }; row.Children.Insert(row.Children.Count - 1, task); }
            var mark = Small(tagging == f ? "Готово" : "Теги"); mark.Click += delegate { tagging = tagging == f ? null : f; double at = scroll.VerticalOffset; Fill(null); scroll.ScrollToVerticalOffset(at); }; row.Children.Insert(3, mark);
            copy.IsEnabled = bad == null;
            copy.Click += delegate
            {
                Try(null, delegate
                {
                    if (extra.Count > 0 && !plain) Clipboard.SetDataObject(Pack(f, extra), true); else if (image) Clipboard.SetDataObject(Pack(f, extra), true); else if (sound || other) { var d = new DataObject(); var files = new StringCollection(); files.Add(f); d.SetFileDropList(files); Clipboard.SetDataObject(d, true); } else Clipboard.SetText(text);
                    status.Text = "Скопировано, вставьте через Ctrl+V";
                });
            };
            open.Click += delegate { Try(null, delegate { if (tune != null) App.ShowPiano().Load(tune, Tune.Title(f), MemoStore.Of(f)); else if (image || sound || other || bad != null) { if (MemoryStore.Runs(f) && !NeoWindow.Confirm(this, "Открыть «" + MemoryStore.Plain(Path.GetFileName(f)) + "»?\n\nТакой файл может запустить программу или изменить компьютер. Открывайте, только если знаете, откуда он.", "Открыть")) return; Actions.Start(f, ""); } else Edit(f, false, text); }); };
            del.Click += delegate { Erase(new[] { f }); };
            var box = new Border { Child = body, Background = Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(10, 8, 10, 8), BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 0, 8) }; marks[f] = box; order.Add(f); Paint1(f);
            // Нажатие на саму запись выделяет её. Кнопки, поля и снимки внутри забирают свои нажатия себе.
            if (!picking && editing != f) { box.Cursor = Cursors.Hand; box.MouseLeftButtonDown += delegate { press = f; }; box.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { if (press != f) return; press = null; e.Handled = true; Toggle(f, Keyboard.Modifiers == ModifierKeys.Shift); }; }
            if (picking && card == null)
            {
                var on = new CheckBox { IsChecked = picked.Contains(f), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 12, 0) }; System.Windows.Automation.AutomationProperties.SetName(on, "Отметить запись " + Path.GetFileNameWithoutExtension(f)); boxes[f] = on;
                on.Checked += delegate { picked.Add(f); Count1(); }; on.Unchecked += delegate { picked.Remove(f); Count1(); };
                box.Child = null; var line = new DockPanel(); DockPanel.SetDock(on, Dock.Left); line.Children.Add(on); line.Children.Add(body); box.Child = line; box.Cursor = Cursors.Hand; box.MouseLeftButtonUp += delegate { on.IsChecked = on.IsChecked != true; };
            }
            return box;
        }
        // Для ИИ хватает 1600 точек по длинной стороне.
        public static byte[] Jpeg(string f, double most = 1600)
        {
            BitmapSource b; using (var s = File.OpenRead(f)) b = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            double k = Math.Min(1, most / Math.Max(b.PixelWidth, b.PixelHeight));
            var e = new JpegBitmapEncoder { QualityLevel = 85 }; e.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(new TransformedBitmap(b, new ScaleTransform(k, k)), PixelFormats.Bgr24, null, 0)));
            using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); }
        }
        // Несколько картинок одним листом: ИИ получает один снимок, у каждой картинки свой номер.
        internal static byte[] Sheet(List<string> l)
        {
            int cols = (int)Math.Ceiling(Math.Sqrt(l.Count)), rows = (l.Count + cols - 1) / cols; double side = Math.Floor(2000.0 / cols); var v = new DrawingVisual(); using (var d = v.RenderOpen())
            {
                d.DrawRectangle(Brushes.Black, null, new Rect(0, 0, cols * side, rows * side)); for (int i = 0; i < l.Count; i++)
                {
                    BitmapSource b; using (var s = File.OpenRead(l[i])) b = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); double k = Math.Min((side - 8) / b.PixelWidth, (side - 8) / b.PixelHeight), w = b.PixelWidth * k, h = b.PixelHeight * k, x = i % cols * side, y = i / cols * side;
                    d.DrawImage(b, new Rect(x + (side - w) / 2, y + (side - h) / 2, w, h)); d.DrawRectangle(Brushes.Black, null, new Rect(x + 4, y + 4, 44, 36)); d.DrawText(new FormattedText((i + 1).ToString(), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 26, Brushes.Yellow, 1), new Point(x + 10, y + 4));
                }
            }
            var r = new RenderTargetBitmap((int)(cols * side), (int)(rows * side), 96, 96, PixelFormats.Pbgra32); r.Render(v); var e = new JpegBitmapEncoder { QualityLevel = 85 }; e.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(r, PixelFormats.Bgr24, null, 0))); using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); }
        }
        // И картинка, и файл: одни программы вставляют первое, другие второе.
        static DataObject Pack(string f, List<string> extra)
        {
            var d = new DataObject(); var files = new StringCollection(); files.Add(f); foreach (string x in extra) files.Add(x); d.SetFileDropList(files); if (!MemoryStore.IsImage(f)) return d;
            using (var s = File.OpenRead(f)) d.SetImage(BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            return d;
        }
    }
}
