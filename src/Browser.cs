// Окошко «Браузер»: кольцо с рабочими областями. Рабочая область — набор сайтов, программ и папок, открываемых вместе.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    class Space
    {
        public string Glyph = "\uE734", Name = "";
        public List<string> Links = new List<string>();

        // Возвращает адрес сайта или null, если строка — программа, папка или файл.
        public static string Url(string s)
        {
            s = s.Trim();
            if (!s.Contains("://"))
            {
                if (!Regex.IsMatch(s, @"^[\w-]+(\.[\w-]+)+([/?#:].*)?$") || Regex.IsMatch(s, @"^[^/?#]+\.(exe|lnk|bat|cmd|msc|url|txt|docx?|xlsx?|pdf)$", RegexOptions.IgnoreCase)) return null;
                s = "https://" + s;
            }
            Uri u;
            return Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") ? u.AbsoluteUri : null;
        }
        public void Open()
        {
            var urls = Links.Select(Url).Where(u => u != null).ToList();
            if (urls.Count > 0) Actions.OpenBrowser(urls);
            var bad = new List<string>();
            foreach (string l in Links.Where(x => Url(x) == null))
                try { Actions.Open(l); } catch (Exception) { bad.Add(l); }
            if (bad.Count > 0) App.Notify("Не открылось: " + Name, string.Join("\n", bad));
        }
    }

    static class SpaceStore
    {
        public const int Max = 7;
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Workspaces.txt");
        public static List<Space> Load()
        {
            var l = new List<Space>();
            if (!File.Exists(FilePath)) return l;
            foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                var m = Regex.Match(line, @"^\[([0-9A-F]{4})\|(.*)\]$");
                if (m.Success) l.Add(new Space { Glyph = ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber)).ToString(), Name = m.Groups[2].Value });
                else if (l.Count > 0 && line.Trim().Length > 0) l[l.Count - 1].Links.Add(line.Trim());
            }
            return l.Take(Max).ToList();
        }
        public static void Save(List<Space> l)
        {
            var sb = new StringBuilder();
            foreach (Space s in l) { sb.AppendFormat("[{0:X4}|{1}]\r\n", (int)s.Glyph[0], s.Name); foreach (string x in s.Links) sb.Append(x).Append("\r\n"); }
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }
    }

    class BrowserWindow : NeoWindow
    {
        readonly Ring ring = new Ring { Width = 350, Height = 350 };
        readonly TextBlock name = new TextBlock { FontSize = 18, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock tip = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xA9, 0xC4, 0xD6)), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Height = 34, Margin = new Thickness(0, 4, 0, 0) };
        List<Space> spaces = new List<Space>();

        public BrowserWindow() : base("Браузер", false)
        {
            SizeToContent = SizeToContent.WidthAndHeight;
            var area = new Border { Background = Brushes.Transparent, Child = ring, Cursor = Cursors.Hand };
            var p = new StackPanel { Width = 350 }; p.Children.Add(area);
            var info = new StackPanel(); info.Children.Add(name); info.Children.Add(tip);
            p.Children.Add(new Border { Child = info, Background = Dark, BorderBrush = new SolidColorBrush(Color.FromRgb(0x22, 0xE6, 0xFF)), BorderThickness = new Thickness(1), Padding = new Thickness(12, 8, 12, 4), Margin = new Thickness(10, 14, 10, 0) });
            Body = p;
            try { spaces = SpaceStore.Load(); } catch (Exception ex) { App.Notify("Рабочие области не прочитались", ex.Message); }
            Fill();
            area.MouseMove += delegate(object s, MouseEventArgs e) { Select(ring.Hit(e.GetPosition(ring))); };
            area.MouseLeave += delegate { Select(-1); };
            area.MouseLeftButtonUp += delegate { Run(); };
            area.MouseRightButtonUp += delegate { Edit(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                int n = ring.Items.Count;
                if (e.Key == Key.Right) Select((ring.Sel + 1) % n);
                else if (e.Key == Key.Left) Select((Math.Max(ring.Sel, 0) + n - 1) % n);
                else if (e.Key == Key.Enter) Run();
                else if (e.Key == Key.F2) Edit();
                else if (e.Key == Key.Escape) Close();
                else return;
                e.Handled = true;
            };
            Loaded += delegate { ring.Open(); };
            Closed += delegate { ring.Animate(false); };
        }
        void Fill()
        {
            var l = new List<Item> { new Item("\uE774", "Открыть браузер", "", "Обычное окно браузера") };
            foreach (Space s in spaces) l.Add(new Item(s.Glyph, s.Name, "", "Щелчок — открыть всё (" + s.Links.Count + "), правая кнопка — изменить"));
            if (spaces.Count < SpaceStore.Max) l.Add(new Item("\uE710", "Создать рабочую область", "", "Сайты и программы, которые откроются вместе"));
            ring.Items = l; Select(-1);
        }
        void Select(int i)
        {
            ring.Sel = i;
            name.Text = i < 0 ? "Рабочие области" : ring.Items[i].Name;
            tip.Text = i < 0 ? "Наведите на сектор" : ring.Items[i].Target;
        }
        void Run()
        {
            int i = ring.Sel;
            if (i < 0) return;
            if (i > spaces.Count) { EditSpace(null); return; }
            Close();
            try { if (i == 0) Actions.OpenBrowser(null); else spaces[i - 1].Open(); }
            catch (Exception ex) { App.Notify("Не получилось открыть", ex.Message); }
        }
        void Edit() { int i = ring.Sel; if (i >= 1 && i <= spaces.Count) EditSpace(spaces[i - 1]); }
        void EditSpace(Space s)
        {
            var w = new SpaceEditor(s) { Owner = this };
            w.Apply = delegate(Space result)
            {
                var l = spaces.ToList();
                if (s == null) l.Add(result); else if (result == null) l.Remove(s); else l[l.IndexOf(s)] = result;
                SpaceStore.Save(l); spaces = l; Fill();
            };
            w.ShowDialog();
        }
    }

    class SpaceEditor : NeoWindow
    {
        public Action<Space> Apply; // null в аргументе означает «удалить»
        public SpaceEditor(Space s) : base(s == null ? "Новая рабочая область" : "Рабочая область", false)
        {
            SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
            var glyph = new ComboBox { Width = 58, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, Margin = new Thickness(0, 0, 8, 0) };
            foreach (char c in Settings.Glyphs) glyph.Items.Add(c.ToString());
            string g = s == null ? "\uE734" : s.Glyph;
            if (!glyph.Items.Contains(g)) glyph.Items.Add(g);
            glyph.SelectedItem = g;
            var name = new TextBox { MaxLength = 30, Text = s == null ? "" : s.Name };
            var links = new TextBox { AcceptsReturn = true, Height = 170, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Text = s == null ? "" : string.Join("\r\n", s.Links) };
            var err = Plate(new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0xC2)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            var top = new DockPanel(); top.Children.Add(glyph); top.Children.Add(name);

            var save = new Button { Content = "Сохранить", Margin = new Thickness(0, 0, 8, 0) }; var cancel = new Button { Content = "Отмена", IsCancel = true }; var del = new Button { Content = "Удалить" };
            var row = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
            row.Children.Add(save); row.Children.Add(cancel);
            if (s != null) { DockPanel.SetDock(del, Dock.Right); row.Children.Add(del); }

            var p = new StackPanel { Width = 440 };
            p.Children.Add(Label("Значок и название, например «Работа»")); p.Children.Add(top);
            p.Children.Add(Label("Что открывать: по одному в строке. Сайт, программа или папка")); p.Children.Add(links);
            p.Children.Add(Label("Например: youtube.com или notepad.exe")); p.Children.Add(err); p.Children.Add(row);
            Body = p;
            Loaded += delegate { name.Focus(); };
            save.Click += delegate
            {
                var l = links.Text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                string n = name.Text.Trim();
                if (n.Length == 0) { err.Text = "Напишите название."; name.Focus(); return; }
                if (l.Count == 0) { err.Text = "Добавьте хотя бы один сайт или программу."; links.Focus(); return; }
                string odd = l.FirstOrDefault(x => x.StartsWith("[") || x.Contains("://") && Space.Url(x) == null);
                if (odd != null) { err.Text = "Не похоже на адрес сайта: " + odd; links.Focus(); return; }
                Finish(new Space { Glyph = (string)glyph.SelectedItem, Name = n, Links = l }, err);
            };
            del.Click += delegate { if (Confirm(this, "Удалить рабочую область «" + s.Name + "»?", "Удалить")) Finish(null, err); };
        }
        void Finish(Space s, TextBlock err)
        {
            try { Apply(s); } catch (Exception ex) { err.Text = "Не сохранилось: " + ex.Message; return; }
            Close();
        }
        static TextBlock Label(string s) { return Plate(new TextBlock { Text = s, FontSize = 12, Margin = new Thickness(0, 8, 0, 4), HorizontalAlignment = HorizontalAlignment.Left }); }
    }
}
