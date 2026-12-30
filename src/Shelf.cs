// Полка сэмплов: дерево папок, свои метки и память о том, в каких песнях звук уже стоит.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace NeoRing
{
    class SampleMark { public string Name = "", Color = "#22E6FF"; }
    // Метки лежат рядом с программой, а песни, где звук стоит, читаются из самих песен: удалили песню, и отметка пропала.
    static class SampleBook
    {
        public class Book { public List<SampleMark> Marks = new List<SampleMark>(); public Dictionary<string, string> Files = new Dictionary<string, string>(); }
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Samples.json"); static Book book;
        static Book Now
        {
            get
            {
                if (book != null) return book; Book b = null; if (File.Exists(FilePath)) try { b = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Book>(File.ReadAllText(FilePath)); } catch (Exception) { File.Copy(FilePath, FilePath + ".bad", true); }
                if (b == null) b = new Book { Marks = { new SampleMark { Name = "Любимый", Color = "#FF3DA8" }, new SampleMark { Name = "Попробовать", Color = "#22E6FF" }, new SampleMark { Name = "Не подходит", Color = "#7F98A8" } } };
                b.Marks = (b.Marks ?? new List<SampleMark>()).Where(m => m != null && !string.IsNullOrWhiteSpace(m.Name)).ToList(); b.Files = new Dictionary<string, string>(b.Files ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase); return book = b;
            }
        }
        public static List<SampleMark> Marks { get { return Now.Marks; } }
        public static SampleMark Of(string file) { string n; return Now.Files.TryGetValue(file, out n) ? Now.Marks.FirstOrDefault(m => m.Name == n) : null; }
        static void Save() { SongStore.Write(FilePath, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(book)); }
        public static void Set(string file, string mark) { if (mark == null) Now.Files.Remove(file); else Now.Files[file] = mark; Save(); }
        public static string Add(string name, string color)
        {
            name = Regex.Replace(name ?? "", @"\s+", " ").Trim(); if (name.Length > 30) name = name.Substring(0, 30).Trim(); if (name.Length == 0) return null; SampleMark m = Now.Marks.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase)); if (m == null) Now.Marks.Add(m = new SampleMark { Name = name }); m.Color = color; Save(); return m.Name;
        }
        public static void Forget(string name) { Now.Marks.RemoveAll(m => m.Name == name); foreach (string f in Now.Files.Where(x => x.Value == name).Select(x => x.Key).ToList()) Now.Files.Remove(f); Save(); }

        // Путь сэмпла и названия песен. В старых песнях откуда взят звук не записано: там сверяются имя и размер файла.
        public static Dictionary<string, List<string>> Uses(List<Sample> all)
        {
            var r = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase); var paths = new HashSet<string>(all.Select(s => s.File), StringComparer.OrdinalIgnoreCase); var names = all.ToLookup(s => Path.GetFileName(s.File), StringComparer.OrdinalIgnoreCase);
            Action<string, string> put = (f, song) => { List<string> l; if (!r.TryGetValue(f, out l)) r[f] = l = new List<string>(); if (!l.Contains(song)) l.Add(song); };
            foreach (var d in SongStore.List())
            {
                SongStore.Song s; try { s = SongStore.Read(d.Key); } catch (Exception) { continue; }
                foreach (BeatRow w in (s.Tracks ?? new List<SongStore.TrackRow>()).Where(t => t != null && !t.Draft && t.Beat != null && t.Beat.Rows != null).SelectMany(t => t.Beat.Rows))
                {
                    if (w == null || string.IsNullOrEmpty(w.Sample) || w.Sample[0] == '@') continue; if (!string.IsNullOrEmpty(w.From) && paths.Contains(w.From)) { put(w.From, d.Value); continue; }
                    try { var f = new FileInfo(Path.Combine(d.Key, "Сэмплы", w.Sample)); if (!f.Exists) continue; string plain = Regex.Replace(Path.GetFileNameWithoutExtension(w.Sample), @" \(\d+\)$", "") + Path.GetExtension(w.Sample); foreach (Sample x in names[w.Sample].Concat(plain == w.Sample ? new Sample[0] : names[plain])) if (new FileInfo(x.File).Length == f.Length) put(x.File, d.Value); } catch (Exception) { } // файл мог исчезнуть
                }
            }
            return r;
        }
    }

    // Строка на полке: папка или звук. Свойства показывает список.
    class ShelfRow : INotifyPropertyChanged
    {
        public static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } public static Brush Faint { get { return new SolidColorBrush(Hue.Rgb(0x4A, 0x6A, 0x7C)); } } public static Brush Cyan { get { return new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)); } }
        public ShelfDir Dir; public Sample Sample; public int Depth; public bool Open; public SampleMark Mark; public List<string> Songs;
        public string Name { get { return Dir != null ? Dir.Name : Sample.Name; } }
        public Thickness Pad { get { return new Thickness(Math.Min(Depth, 6) * 14, 0, 0, 0); } }
        public string Lead { get { return Dir != null ? (Open ? "▾" : "▸") : Mark != null ? "●" : "○"; } }
        public Brush LeadInk { get { if (Dir != null) return Cyan; if (Mark == null) return Faint; try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(Mark.Color)); } catch (FormatException) { return Cyan; } } }
        public Brush Ink { get { return Dir != null ? Cyan : Brushes.White; } }
        public string Note { get { return Dir != null ? Dir.Count.ToString() : Songs == null || Songs.Count == 0 ? "" : "♪ " + Songs[0] + (Songs.Count > 1 ? " +" + (Songs.Count - 1) : ""); } }
        public string Tip { get { return Dir != null ? Dir.Path : (Sample.Where.Length > 0 ? Sample.Where + "\n" : "") + Path.GetFileName(Sample.File) + (Mark != null ? "\nМетка: " + Mark.Name : "") + (Songs != null && Songs.Count > 0 ? "\nУже стоит в песнях: " + string.Join(", ", Songs.Take(12)) + (Songs.Count > 12 ? " и ещё " + (Songs.Count - 12) : "") : ""); } }
        public override string ToString() { return Name + (Mark != null ? ", метка " + Mark.Name : "") + (Songs != null && Songs.Count > 0 ? ", уже в песнях" : ""); }
        public event PropertyChangedEventHandler PropertyChanged; public void Changed() { var c = PropertyChanged; if (c != null) c(this, new PropertyChangedEventArgs("")); }
    }
    class ShelfDir { public string Name, Path; public int Count; public List<ShelfDir> Dirs = new List<ShelfDir>(); public List<Sample> Files = new List<Sample>(); }

    class Shelf
    {
        readonly ListBox list; readonly ObservableCollection<ShelfRow> rows = new ObservableCollection<ShelfRow>(); readonly HashSet<string> kept = new HashSet<string>(); HashSet<string> open; public Dictionary<string, List<string>> Used = new Dictionary<string, List<string>>();
        public Shelf(ListBox l)
        {
            list = l; open = kept; list.ItemsSource = rows; const string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
            list.ItemContainerStyle = (Style)XamlReader.Parse("<Style " + ns + " TargetType='ListBoxItem'><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='ToolTip' Value='{Binding Tip}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='b' Background='Transparent' CornerRadius='8' Padding='4,4,6,4'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#4024506A'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='#8C7A2A5E'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
            list.ItemTemplate = (DataTemplate)XamlReader.Parse("<DataTemplate " + ns + "><DockPanel Margin='{Binding Pad}' Background='Transparent'><TextBlock DockPanel.Dock='Left' Tag='lead' Width='20' FontSize='13' Text='{Binding Lead}' Foreground='{Binding LeadInk}' Background='Transparent'/><TextBlock DockPanel.Dock='Right' FontSize='11' Foreground='#8FB4C8' MaxWidth='104' TextTrimming='CharacterEllipsis' VerticalAlignment='Center' Margin='8,0,0,0' Text='{Binding Note}'/><TextBlock Text='{Binding Name}' FontSize='13' Foreground='{Binding Ink}' TextTrimming='CharacterEllipsis'/></DockPanel></DataTemplate>");
        }
        // found: это итог поиска. Немного звуков показываются сразу раскрытыми, много остаётся по папкам.
        public void Show(List<Sample> l, bool found)
        {
            var top = new ShelfDir { Name = "", Path = "" }; var by = new Dictionary<string, ShelfDir>(StringComparer.OrdinalIgnoreCase) { { "", top } }; foreach (Sample s in l) { ShelfDir d = Dir(by, s.Where); d.Files.Add(s); } Count(top);
            open = !found ? kept : new HashSet<string>(l.Count <= 300 ? by.Keys : Enumerable.Empty<string>()); rows.Clear(); foreach (ShelfRow r in Under(top, 0)) rows.Add(r); if (rows.Count > 0) list.ScrollIntoView(rows[0]);
        }
        static ShelfDir Dir(Dictionary<string, ShelfDir> by, string path) { ShelfDir d; if (by.TryGetValue(path, out d)) return d; int i = path.LastIndexOf('\\'); d = new ShelfDir { Name = path.Substring(i + 1), Path = path }; by[path] = d; Dir(by, i < 0 ? "" : path.Substring(0, i)).Dirs.Add(d); return d; }
        static int Count(ShelfDir d) { return d.Count = d.Files.Count + d.Dirs.Sum(x => Count(x)); }
        List<ShelfRow> Under(ShelfDir d, int depth)
        {
            var l = new List<ShelfRow>(); foreach (ShelfDir x in d.Dirs.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                ShelfDir s = x; string name = s.Name; while (s.Files.Count == 0 && s.Dirs.Count == 1) { s = s.Dirs[0]; name += " › " + s.Name; } if (s != x) s = new ShelfDir { Name = name, Path = s.Path, Count = s.Count, Dirs = s.Dirs, Files = s.Files }; // папка, где лежит одна папка, щелчка не стоит
                var r = new ShelfRow { Dir = s, Depth = depth, Open = open.Contains(s.Path) }; l.Add(r); if (r.Open) l.AddRange(Under(s, depth + 1));
            }
            l.AddRange(d.Files.Select(f => Fresh(new ShelfRow { Sample = f, Depth = depth }))); return l;
        }
        ShelfRow Fresh(ShelfRow r) { if (r.Sample != null) { r.Mark = SampleBook.Of(r.Sample.File); List<string> s; r.Songs = Used.TryGetValue(r.Sample.File, out s) ? s : null; } return r; }
        public void Toggle(ShelfRow r)
        {
            int i = rows.IndexOf(r); if (i < 0 || r.Dir == null) return; r.Open = !r.Open; if (r.Open) { open.Add(r.Dir.Path); foreach (ShelfRow x in Under(r.Dir, r.Depth + 1)) rows.Insert(++i, x); } else { open.Remove(r.Dir.Path); while (i + 1 < rows.Count && rows[i + 1].Depth > r.Depth) rows.RemoveAt(i + 1); } r.Changed();
        }
        public void Refresh() { foreach (ShelfRow r in rows) if (r.Sample != null) { Fresh(r); r.Changed(); } }
        public static ShelfRow At(ListBox l, object source) { var i = ItemsControl.ContainerFromElement(l, source as DependencyObject) as ListBoxItem; return i == null ? null : i.DataContext as ShelfRow; }
        public static bool OnMark(object source) { var t = source as TextBlock; return t != null && t.Tag as string == "lead"; }
    }

    // Своя метка: слово и цвет.
    class SampleMarkWindow : NeoWindow
    {
        static readonly string[] Paints = { "#FF3DA8", "#22E6FF", "#FFD23D", "#5CFF9D", "#B07CFF", "#FF8A3D" };
        public SampleMarkWindow(Action<string> done) : base("Своя метка", false)
        {
            Width = 420; SizeToContent = SizeToContent.Height; var name = new TextBox { Height = 36, MaxLength = 30 }; System.Windows.Automation.AutomationProperties.SetName(name, "Название метки"); string color = Paints[2]; var dots = new WrapPanel { Margin = new Thickness(0, 12, 0, 12) }; var save = new Button { Content = "Поставить", Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 120, IsDefault = true };
            Action draw = null; draw = delegate { dots.Children.Clear(); foreach (string p in Paints) { string c = p; var b = new Button { Content = c == color ? "●" : "○", FontSize = 20, Width = 42, Height = 36, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 0), Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)), Focusable = false }; System.Windows.Automation.AutomationProperties.SetName(b, "Цвет " + c); b.Click += delegate { color = c; draw(); }; dots.Children.Add(b); } }; draw();
            save.Click += delegate { string n; try { n = SampleBook.Add(name.Text, color); } catch (Exception ex) { App.Notify("Метка не сохранилась", ex.Message); return; } if (n == null) { name.Focus(); return; } Close(); done(n); }; KeyDown += delegate(object o, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Close(); } };
            var s = new StackPanel(); s.Children.Add(new TextBlock { Text = "Как назвать", FontSize = 13, Foreground = ShelfRow.Dim, Margin = new Thickness(0, 0, 0, 6) }); s.Children.Add(name); s.Children.Add(dots); s.Children.Add(save); Body = s; Loaded += delegate { name.Focus(); };
        }
    }
}
