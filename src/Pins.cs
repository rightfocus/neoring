// Файлы и снимки в заметке. Лежат в папке рядом с её текстом: «2026-12-25 10-00-00.файлы».
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NeoRing
{
    static class NoteFiles
    {
        const string End = ".файлы";
        public static string Dir(string note) { return Path.Combine(Path.GetDirectoryName(note), (Path.GetExtension(note).ToLowerInvariant() == ".txt" ? Path.GetFileNameWithoutExtension(note) : Path.GetFileName(note)) + End); }
        public static List<string> List(string note)
        {
            string d = note == null ? null : Dir(note); if (d == null || !Directory.Exists(d)) return new List<string>();
            return new DirectoryInfo(d).GetFiles().Where(f => !f.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).OrderBy(f => f.CreationTimeUtc).Select(f => f.FullName).ToList();
        }
        public static bool Any(Note n) { return n.File != null && Directory.Exists(Dir(n.File)) && List(n.File).Count > 0; }
        // Заметку удалили или перенесли: её файлы идут следом.
        public static void Follow(string from, string to) { string a = Dir(from), b = Dir(to); if (Directory.Exists(a) && !Directory.Exists(b)) Directory.Move(a, b); }
        public static string Place(string note, string name) { string d = Dir(note); Directory.CreateDirectory(d); return ChatStore.Free(d, name); }
        // Убранный файл не стирается, а лежит в «Удалённых» внутри этой же папки.
        public static void Remove(string f) { if (!File.Exists(f)) return; string bin = Path.Combine(Path.GetDirectoryName(f), "Удалённые"); Directory.CreateDirectory(bin); File.Move(f, ChatStore.Free(bin, Path.GetFileName(f))); }
    }

    // Полоска под текстом заметки: кнопка «Файл», миниатюры снимков и имена файлов.
    class PinStrip : ScrollViewer
    {
        readonly WrapPanel all = new WrapPanel(); readonly NeoWindow owner; readonly Func<Note> note; readonly Func<string, bool> keep; readonly Action<string> tell; int turn; public bool Plain; public string First; // First: главный файл записи, он встаёт в сетку первым
        public string What = "заметки"; public bool Temp; public double Side = 56; // Temp: копии для одной отправки, убранное стирается, а не хранится; Side: высота снимков
        // Plain: только посмотреть; What: откуда убираем файл
        // keep: сохранить заметку, чтобы у неё появился файл; пустой даёт переданное название. false: не вышло.
        public PinStrip(NeoWindow owner, Func<Note> note, Func<string, bool> keep, Action<string> tell)
        {
            this.owner = owner; this.note = note; this.keep = keep; this.tell = tell; Content = all; MaxHeight = 132; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Focusable = false; Margin = new Thickness(0, 8, 0, 0);
            PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e) { var up = VisualTreeHelper.GetParent(this) as UIElement; if (up == null || ScrollableHeight > 0) return; e.Handled = true; up.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent }); }; // прокручивать нечего: колесо листает весь список
        }
        // Ctrl+V и перетаскивание работают на всей странице заметки.
        public void Listen(FrameworkElement page)
        {
            page.AllowDrop = true;
            page.PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                bool paste = e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control || e.Key == Key.Insert && Keyboard.Modifiers == ModifierKeys.Shift; if (!paste) return;
                try { if (Paste(Clipboard.GetDataObject())) e.Handled = true; } catch (COMException) { tell("Буфер обмена занят, попробуйте ещё раз"); }
            };
            DragEventHandler over = delegate(object o, DragEventArgs e) { if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return; e.Effects = DragDropEffects.Copy; e.Handled = true; }; page.PreviewDragEnter += over; page.PreviewDragOver += over;
            page.PreviewDrop += delegate(object o, DragEventArgs e) { var l = e.Data.GetData(DataFormats.FileDrop) as string[]; if (l != null) { e.Handled = true; Add(l); } };
        }
        // Текст вставляет само поле, поэтому false. Картинка из буфера становится файлом.
        public bool Paste(IDataObject d)
        {
            if (d == null) return false; var l = d.GetData(DataFormats.FileDrop) as string[]; if (l != null) { Add(l); return true; } if (d.GetDataPresent(DataFormats.UnicodeText) || !Shot.Has(d)) return false;
            string name = "Снимок " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"); if (note() == null || !keep(name)) return true;
            try { string to = NoteFiles.Place(note().File, name + ".png"), tmp = to + ".tmp"; try { Shot.Write(d, tmp); File.Move(tmp, to); } finally { if (File.Exists(tmp)) File.Delete(tmp); } tell("Снимок добавлен"); } catch (COMException) { throw; } catch (Exception ex) { tell("Картинка не вставилась: " + ex.Message); }
            Fill(); return true;
        }
        public async void Add(IEnumerable<string> files)
        {
            var l = files.ToList(); Note n = note(); if (n == null || l.Count == 0 || !keep(Path.GetFileNameWithoutExtension(l[0]))) return; string at = n.File; var bad = new List<string>(); int ok = 0; tell("Добавляю…");
            await System.Threading.Tasks.Task.Run(delegate
            {
                foreach (string f in l) try
                {
                    if (!File.Exists(f)) { bad.Add(Path.GetFileName(f) + ": это не файл"); continue; } string to = NoteFiles.Place(at, Path.GetFileName(f)), tmp = to + ".tmp";
                    try { File.Copy(f, tmp); File.SetAttributes(tmp, FileAttributes.Normal); File.SetCreationTimeUtc(tmp, DateTime.UtcNow); File.Move(tmp, to); ok++; } finally { if (File.Exists(tmp)) File.Delete(tmp); }
                }
                catch (Exception ex) { bad.Add(Path.GetFileName(f) + ": " + ex.Message); }
            });
            tell(bad.Count > 0 ? "Не добавилось: " + string.Join("; ", bad) : ok == 1 ? "Файл добавлен" : "Файлы добавлены: " + ok); Fill();
        }
        public void Fill()
        {
            int me = ++turn; all.Children.Clear(); if (Plain) { try { foreach (string f in (First != null ? new[] { First } : new string[0]).Concat(NoteFiles.List(note().File))) all.Children.Add(Card(f, me)); } catch (Exception ex) { tell("Файлы не прочитались: " + ex.Message); } return; } var plus = new Button { Content = "＋ Файл или снимок", Height = 30, FontSize = 12, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 8), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Выбрать файл. Ещё можно перетащить его сюда или вставить снимок через Ctrl+V" };
            plus.Click += delegate { var d = new Microsoft.Win32.OpenFileDialog { Title = "Какие файлы добавить", Multiselect = true }; if (d.ShowDialog(owner) == true) Add(d.FileNames); }; all.Children.Add(plus);
            Note n = note(); List<string> l; try { l = n == null ? new List<string>() : NoteFiles.List(n.File); } catch (Exception ex) { tell("Файлы не прочитались: " + ex.Message); return; }
            foreach (string f in l) all.Children.Add(Card(f, me));
        }
        FrameworkElement Card(string f, int me)
        {
            string name = Path.GetFileName(f); bool pic = ChatFile.Kind(f) == "image"; var b = new Button { Height = pic ? Side : 30, Padding = pic ? new Thickness(0) : new Thickness(12, 0, 12, 0), FontSize = 12, ToolTip = name + "\nЩелчок: открыть", Content = "📎 " + (name.Length > 28 ? name.Substring(0, 25) + "…" : name) };
            System.Windows.Automation.AutomationProperties.SetName(b, name); b.Click += delegate { try { if (MemoryStore.Runs(f) && !NeoWindow.Confirm(owner, "Открыть «" + MemoryStore.Plain(name) + "»?\n\nТакой файл может запустить программу или изменить компьютер. Открывайте, только если знаете, откуда он.", "Открыть")) return; Actions.Start(f, ""); } catch (Exception ex) { tell("Не открылось: " + ex.Message); } }; if (pic) Thumb(b, f, me);
            if (Plain) { b.Margin = new Thickness(0, 0, 8, 8); return b; }
            var r = new Button { Content = "\uE8AB", FontFamily = new FontFamily("Segoe MDL2 Assets"), Width = 24, Height = 24, Padding = new Thickness(0), FontSize = 10, ToolTip = "Заменить другим файлом" }; System.Windows.Automation.AutomationProperties.SetName(r, "Заменить " + name);
            r.Click += delegate { var d = new Microsoft.Win32.OpenFileDialog { Title = "На какой файл заменить" }; if (d.ShowDialog(owner) == true) Swap(f, d.FileName); };
            var x = new Button { Content = "✕", Width = 24, Height = 24, Padding = new Thickness(0), FontSize = 10, ToolTip = "Убрать из " + What }; System.Windows.Automation.AutomationProperties.SetName(x, "Убрать " + name);
            x.Click += delegate { try { if (Temp) { File.Delete(f); tell(""); } else { NoteFiles.Remove(f); tell("Убрано. Файл лежит в папке «Удалённые»"); } } catch (Exception ex) { tell("Не убралось: " + ex.Message); } Fill(); };
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 8) }; p.Children.Add(b); if (!Temp) p.Children.Add(r); p.Children.Add(x); return p;
        }
        // Новый файл встаёт на место прежнего, а прежний уходит в «Удалённые».
        public void Swap(string f, string with)
        {
            try { string to = NoteFiles.Place(note().File, Path.GetFileName(with)), tmp = to + ".tmp"; try { File.Copy(with, tmp); File.SetAttributes(tmp, FileAttributes.Normal); File.SetCreationTimeUtc(tmp, File.GetCreationTimeUtc(f)); File.Move(tmp, to); } finally { if (File.Exists(tmp)) File.Delete(tmp); } NoteFiles.Remove(f); tell("Файл заменён"); } catch (Exception ex) { tell("Не заменилось: " + ex.Message); } Fill();
        }
        async void Thumb(Button b, string f, int me)
        {
            try
            {
                var i = await System.Threading.Tasks.Task.Run(() => { var q = new BitmapImage(); using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { q.BeginInit(); q.CacheOption = BitmapCacheOption.OnLoad; q.DecodePixelHeight = (int)(2 * Side); q.StreamSource = s; q.EndInit(); } q.Freeze(); return q; });
                if (me != turn) return; double w = Math.Max(40, Math.Min(Side * 120 / 56, Side * i.PixelWidth / i.PixelHeight)); b.Content = new Border { Width = w, Height = Side, CornerRadius = new CornerRadius(12), Background = new ImageBrush(i) { Stretch = Stretch.UniformToFill } };
            }
            catch (Exception) { b.Height = 30; b.Padding = new Thickness(12, 0, 12, 0); } // не открылась: остаётся имя
        }
    }
}
