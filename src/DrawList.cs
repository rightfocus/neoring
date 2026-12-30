// Окно «Рисунки»: выбрать один, чтобы открыть, или отметить несколько и удалить.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NeoRing
{
    class DrawList : NeoWindow
    {
        static readonly Brush Dim = Still(Hue.Rgb(0x8F, 0xB4, 0xC8)), Card = Still(Hue.Rgb(0x10, 0x20, 0x2C)), Lit = Still(Hue.Rgb(0x1C, 0x4A, 0x5C)); static Brush Still(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        readonly Action<string> open; readonly Func<string> now; readonly Action<string> gone; readonly HashSet<string> picked = new HashSet<string>(); readonly Dictionary<string, Border> tiles = new Dictionary<string, Border>(); readonly WrapPanel list = new WrapPanel(); readonly TextBlock empty; readonly Button all, drop; List<SketchStore.Info> rows = new List<SketchStore.Info>(); string last; readonly Queue<KeyValuePair<string, Image>> waits = new Queue<KeyValuePair<string, Image>>(); bool shut, busy;
        public DrawList(Action<string> open, Func<string> now, Action<string> gone) : base("Рисунки", true)
        {
            this.open = open; this.now = now; this.gone = gone; Width = 760; Height = 600; MinWidth = 380; MinHeight = 300; WindowStartupLocation = WindowStartupLocation.CenterOwner; all = new Button { Height = 34, Focusable = false, Margin = new Thickness(0, 0, 10, 0) }; drop = new Button { Height = 34, Focusable = false }; all.Click += delegate { if (picked.Count == rows.Count) picked.Clear(); else foreach (var x in rows) picked.Add(x.Id); Look1(); }; drop.Click += delegate { Drop(); };
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) }; var two = new StackPanel { Orientation = Orientation.Horizontal }; two.Children.Add(all); two.Children.Add(drop); DockPanel.SetDock(two, Dock.Right); top.Children.Add(two); top.Children.Add(new TextBlock { Text = "Щелчок открывает. Чтобы выделить, нажмите кружок на картинке.", Foreground = Dim, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
            empty = new TextBlock { Text = "Сохранённых рисунков пока нет", Foreground = Dim, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; var mid = new Grid(); mid.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Padding = new Thickness(0, 0, 6, 0) }); mid.Children.Add(empty); var p = new DockPanel(); DockPanel.SetDock(top, Dock.Top); p.Children.Add(top); p.Children.Add(mid); Body = p;
            Closed += delegate { shut = true; }; Activated += delegate { Fill(); }; PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Delete && picked.Count > 0) { Drop(); e.Handled = true; } else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) { foreach (var x in rows) picked.Add(x.Id); Look1(); e.Handled = true; } }; Fill();
        }
        string sign;
        public void Fill()
        {
            var l = SketchStore.All(); string s = string.Join("|", l.Select(x => x.Id + x.Rev)) + now(); if (s == sign) return; sign = s; rows = l; picked.RemoveWhere(id => !l.Any(x => x.Id == id)); list.Children.Clear(); tiles.Clear(); waits.Clear(); foreach (var x in l) list.Children.Add(Tile(x)); empty.Visibility = l.Count == 0 ? Visibility.Visible : Visibility.Collapsed; Look1(); Next();
        }
        // Картинки рисуются по одной, чтобы окно открылось сразу.
        void Next()
        {
            if (busy || shut || waits.Count == 0) return; busy = true; Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { busy = false; if (shut || waits.Count == 0) return; var w = waits.Dequeue(); try { byte[] b = DrawList.Small(w.Key); if (b != null) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelWidth = 320; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze(); w.Value.Source = i; } } catch (Exception) { } /* пустой рисунок остаётся без картинки */ Next(); }));
        }
        static byte[] Small(string id) { Sketch k = Sketch.Read(SketchStore.Text(id)); return k.Things.Count == 0 ? null : Look.Png(k.Things, k.White); }
        Border Tile(SketchStore.Info x)
        {
            string id = x.Id, name = x.Name.Length > 0 ? x.Name : "Без названия"; var img = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(6) }; waits.Enqueue(new KeyValuePair<string, Image>(id, img)); var words = new StackPanel { Margin = new Thickness(10, 4, 10, 8) }; words.Children.Add(new TextBlock { Text = name, Foreground = Brushes.White, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }); words.Children.Add(new TextBlock { Text = id == now() ? "открыт сейчас" : Space.Ago(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(x.At).ToLocalTime()), Foreground = Dim, FontSize = 12 });
            var dot = new Button { Width = 30, Height = 30, Padding = new Thickness(0), FontSize = 14, Focusable = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0), ToolTip = "Выделить. С Shift: все до этого места" }; AutomationProperties.SetName(dot, "Выделить: " + name); dot.Click += delegate { Pick(id, (Keyboard.Modifiers & ModifierKeys.Shift) != 0); };
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(118) }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(words, 1); g.Children.Add(img); g.Children.Add(words); g.Children.Add(dot); var b = new Border { Width = 162, Margin = new Thickness(0, 0, 12, 12), CornerRadius = new CornerRadius(14), Background = Card, Child = g, Tag = dot, Cursor = Cursors.Hand, ToolTip = name }; AutomationProperties.SetName(b, name);
            b.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { if (picked.Count > 0 || Keyboard.Modifiers != ModifierKeys.None) Pick(id, (Keyboard.Modifiers & ModifierKeys.Shift) != 0); else { open(id); Close(); } e.Handled = true; }; tiles[id] = b; return b;
        }
        void Pick(string id, bool row)
        {
            int a = rows.FindIndex(x => x.Id == last), b = rows.FindIndex(x => x.Id == id); if (row && a >= 0 && b >= 0) for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) picked.Add(rows[i].Id); else if (!picked.Remove(id)) picked.Add(id); last = id; Look1();
        }
        void Look1() { foreach (var t in tiles) { bool on = picked.Contains(t.Key); t.Value.Background = on ? Lit : Card; var d = (Button)t.Value.Tag; d.Content = on ? "✓" : "○"; AutomationProperties.SetItemStatus(t.Value, on ? "Выделен" : ""); } all.Content = rows.Count > 0 && picked.Count == rows.Count ? "Снять выделение" : "Выделить все"; all.IsEnabled = rows.Count > 0; drop.Content = picked.Count > 0 ? "Удалить: " + picked.Count : "Удалить"; drop.IsEnabled = picked.Count > 0; }
        void Drop()
        {
            var l = rows.Where(x => picked.Contains(x.Id)).ToList(); if (l.Count == 0) return; if (!Confirm(this, (l.Count == 1 ? "Удалить рисунок «" + l[0].Name + "»? Он переедет" : "Удалить выделенные рисунки: " + l.Count + "? Они переедут") + " в папку «Удалённые» внутри «Рисунков».", "Удалить")) return; Drop(l.Select(x => x.Id));
        }
        internal void Drop(IEnumerable<string> ids) { string bad = null; foreach (string id in ids.ToList()) try { SketchStore.Remove(id); picked.Remove(id); gone(id); } catch (Exception ex) { bad = ex.Message; } Fill(); if (bad != null) App.Notify("Не все рисунки удалились", bad); }
    }
}
