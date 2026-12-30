// Закладки браузера внутри NeoRing: сохранить открытую страницу и открыть её потом. Лежат в Bookmarks.json рядом с программой.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    class SiteMark { public string Id = "", Url = "", Name = ""; }

    static class SiteMarks
    {
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Bookmarks.json"); static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 20000000 };
        static List<SiteMark> all; public static event Action Changed; public const int Long = 200, Most = 2000;
        static Exception No(string s) { return new InvalidOperationException(s); }
        static List<SiteMark> Now
        {
            get
            {
                if (all != null) return all; if (!File.Exists(FilePath)) return all = new List<SiteMark>();
                try { var l = Json.Deserialize<List<SiteMark>>(File.ReadAllText(FilePath, Encoding.UTF8)); if (l == null) throw No("файл пустой"); return all = l.Where(x => x != null && !string.IsNullOrEmpty(x.Id) && Good(x.Url)).ToList(); }
                catch (Exception ex) { throw No("Закладки не прочитались: " + ex.Message); } // не затираем файл, который не поняли
            }
        }
        static void Change(Action<List<SiteMark>> a)
        {
            var l = Load(); a(l); string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, Json.Serialize(l), new UTF8Encoding(false)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); all = l; var c = Changed; if (c != null) c();
        }
        public static List<SiteMark> Load() { return Now.Select(x => new SiteMark { Id = x.Id, Url = x.Url, Name = x.Name ?? "" }).ToList(); }
        // Закладкой бывает только страница сайта.
        public static bool Good(string url) { Uri u; return url != null && url.Length <= 8000 && Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https"); }
        static bool Same(string a, string b) { return a.TrimEnd('/') == b.TrimEnd('/'); }
        public static SiteMark Of(string url) { return Good(url) ? Load().FirstOrDefault(x => Same(x.Url, url)) : null; }
        public static string Tidy(string name, string url) { string n = Regex.Replace(name ?? "", @"\s+", " ").Trim(); if (n.Length == 0) n = Host(url); return n.Length > Long ? n.Substring(0, Long).TrimEnd() + "…" : n; }
        public static string Host(string url) { Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) ? (u.Host.StartsWith("www.") ? u.Host.Substring(4) : u.Host) : url; }
        public static void Add(string url, string name) { if (!Good(url)) throw No("Сначала откройте страницу сайта"); if (Of(url) != null) return; Change(l => { if (l.Count >= Most) throw No("Больше " + Most + " закладок не поместится"); l.Insert(0, new SiteMark { Id = Guid.NewGuid().ToString("N"), Url = url, Name = Tidy(name, url) }); }); }
        public static void Edit(string id, string name, string url)
        {
            string to = Space.Url((url ?? "").Trim()); if (!Good(to)) throw No("Проверьте адрес: он должен быть как example.com"); Change(l => { SiteMark m = l.FirstOrDefault(x => x.Id == id); if (m == null) throw No("Этой закладки уже нет"); if (l.Any(x => x.Id != id && Same(x.Url, to))) throw No("Такой адрес уже есть в закладках"); m.Url = to; m.Name = Tidy(name, to); });
        }
        public static void Drop(string id) { Change(l => l.RemoveAll(x => x.Id == id)); }
    }

    class SiteMarksWindow : NeoWindow
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } }
        readonly StackPanel list = new StackPanel(); readonly TextBox find = new TextBox { Height = 36, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center }, name = new TextBox { Height = 34, MaxLength = SiteMarks.Long, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center }, url = new TextBox { Height = 34, MaxLength = 8000, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 8) }), empty = new TextBlock { Text = "Найти закладку", Foreground = Brushes.White, Opacity = .5 };
        public BrowserWindow From; string editing; // From: окно браузера, в котором открыть; если его закрыли, откроется новое

        public SiteMarksWindow() : base("Закладки", true)
        {
            Width = 520; Height = 600; MinWidth = 380; MinHeight = 300; AutomationProperties.SetName(find, "Найти закладку"); AutomationProperties.SetName(name, "Название закладки"); AutomationProperties.SetName(url, "Адрес закладки");
            var top = new Grid(); top.Children.Add(find); top.Children.Add(empty); Hint.Follow(empty, find); var p = new DockPanel(); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(status, Dock.Top); p.Children.Add(top); p.Children.Add(status); p.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); Body = p;
            find.TextChanged += delegate { editing = null; Fill(); }; Action fresh = delegate { Dispatcher.BeginInvoke(new Action(Fill)); }; SiteMarks.Changed += fresh; Closed += delegate { SiteMarks.Changed -= fresh; };
            KeyEventHandler keys = delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Keep(); } else if (e.Key == Key.Escape) { e.Handled = true; editing = null; Fill(); } }; name.PreviewKeyDown += keys; url.PreviewKeyDown += keys; Fill();
        }
        void Try(string done, Action a) { try { a(); status.Text = done; } catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; } }
        void Keep() { string id = editing; Try("Сохранено", delegate { SiteMarks.Edit(id, name.Text, url.Text); editing = null; Fill(); }); }
        void Go(SiteMark m, bool fresh) { BrowserWindow w = BrowserWindow.Visit(m.Url, fresh ? null : From, this); if (w != null) From = w; }
        static Button Small(string s) { return new Button { Content = s, Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 6, 6, 0), Focusable = false }; }
        void Fill()
        {
            List<SiteMark> l; try { l = SiteMarks.Load(); } catch (Exception ex) { list.Children.Clear(); status.Text = ex.Message; return; }
            foreach (TextBox b in new[] { name, url }) { var was = b.Parent as Panel; if (was != null) was.Children.Remove(b); } list.Children.Clear(); string q = find.Text.Trim(); var see = l.Where(m => q.Length == 0 || (m.Name + " " + m.Url).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            if (see.Count == 0) list.Children.Add(new TextBlock { Text = l.Count == 0 ? "Закладок пока нет. Откройте страницу в браузере NeoRing и нажмите звёздочку рядом с адресом." : "Ничего не нашлось", Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) });
            foreach (SiteMark x in see)
            {
                SiteMark m = x; var p = new StackPanel(); var row = new WrapPanel();
                if (editing == m.Id) { p.Children.Add(name); p.Children.Add(url); var ok = Small("Сохранить"); ok.Foreground = Brushes.White; ok.Background = Deep; ok.Click += delegate { Keep(); }; var no = Small("Отмена"); no.Click += delegate { editing = null; Fill(); }; row.Children.Add(ok); row.Children.Add(no); }
                else
                {
                    p.Children.Add(new TextBlock { Text = m.Name, FontSize = 15, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }); p.Children.Add(new TextBlock { Text = SiteMarks.Host(m.Url), FontSize = 12, Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) });
                    var open = Small("Открыть"); open.Foreground = Brushes.White; open.Background = Deep; open.Click += delegate { Go(m, false); }; var more = Small("В новом окне"); more.Click += delegate { Go(m, true); }; var fix = Small("Изменить"); fix.Click += delegate { editing = m.Id; name.Text = m.Name; url.Text = m.Url; status.Text = ""; Fill(); name.Focus(); name.SelectAll(); };
                    var del = Small("Удалить"); del.Click += delegate { if (Confirm(this, "Удалить закладку «" + m.Name + "»?", "Удалить")) Try("Закладка удалена", delegate { SiteMarks.Drop(m.Id); }); }; foreach (Button b in new[] { open, more, fix, del }) { AutomationProperties.SetName(b, b.Content + ": " + m.Name); row.Children.Add(b); }
                }
                p.Children.Add(row); var box = new Border { Child = p, Background = Calm, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 0, 4, 8), ToolTip = editing == m.Id ? null : m.Url.Length > 300 ? m.Url.Substring(0, 300) + "…" : m.Url };
                if (editing != m.Id) { box.Cursor = Cursors.Hand; box.MouseLeftButtonUp += delegate { Go(m, false); }; } list.Children.Add(box);
            }
        }
    }
}
