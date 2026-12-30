// Окно «Плагины»: встроенные плагины дорожки в ряд, звук идёт слева направо.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NeoRing
{
    class RackWindow : NeoWindow
    {
        const double Wide = 148, High = 112, Step = Wide + 26; static readonly Brush Dim = Still(Hue.Rgb(0x8F, 0xB4, 0xC8)), Card = Still(Hue.Rgb(0x14, 0x2B, 0x38)), Lit = Still(Hue.Rgb(0x1C, 0x3F, 0x50)); static Brush Still(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public readonly Track T; readonly Func<int> rate; readonly Action changed; readonly Canvas row = new Canvas { Height = High + 8, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left }; readonly ScrollViewer strip; readonly TextBlock none; readonly WrapPanel shelf = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; readonly TextBlock shelfName; readonly Dictionary<Slot, Border> cards = new Dictionary<Slot, Border>(); readonly Dictionary<Slot, OwnFxWindow> open = new Dictionary<Slot, OwnFxWindow>();
        Slot held; bool moving; Point from; double was; int now;

        public RackWindow(Track t, Func<int> rate, Action changed, Action vst) : base("Плагины: " + t.Name, true)
        {
            T = t; this.rate = rate; this.changed = changed; Width = 780; Height = 560; MinWidth = 420; MinHeight = 320; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var top = new DockPanel(); var v = new Button { Content = "VST", Height = 32, Focusable = false, ToolTip = "Плагины VST этой дорожки. Они срабатывают раньше" }; v.Click += delegate { vst(); }; DockPanel.SetDock(v, Dock.Right); top.Children.Add(v); top.Children.Add(new TextBlock { Text = "Звук идёт слева направо. Перетащите плагин левее, чтобы он сработал раньше.", Foreground = Dim, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
            strip = new ScrollViewer { Content = row, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Height = High + 26, Margin = new Thickness(0, 12, 0, 0), Focusable = false }; strip.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e) { if (Keyboard.Modifiers != ModifierKeys.None || strip.ScrollableWidth < 1) return; strip.ScrollToHorizontalOffset(strip.HorizontalOffset - e.Delta); e.Handled = true; };
            none = new TextBlock { Text = "Здесь пока пусто. Нажмите на плагин внизу, и он встанет в ряд.", Foreground = Dim, FontSize = 14, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false }; var line = new Grid(); line.Children.Add(strip); line.Children.Add(none);
            shelfName = new TextBlock { Text = "Добавить", Foreground = Brushes.White, FontSize = 15, Margin = new Thickness(0, 14, 0, 0) };
            foreach (OwnFx f in Rack.Shown) { string key = f.Key; var words = new StackPanel(); words.Children.Add(new TextBlock { Text = f.Title, Foreground = Brushes.White, FontSize = 14 }); words.Children.Add(new TextBlock { Text = f.About, Foreground = Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) }); var b = new Button { Content = words, Width = 218, Height = 74, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 10, 10), HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top, Focusable = true, ToolTip = f.About }; AutomationProperties.SetName(b, "Добавить: " + f.Title); b.Click += delegate { Add(key); }; shelf.Children.Add(b); }
            var body = new DockPanel(); foreach (UIElement e in new UIElement[] { top, line, shelfName }) { DockPanel.SetDock(e, Dock.Top); body.Children.Add(e); } body.Children.Add(new ScrollViewer { Content = shelf, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Padding = new Thickness(0, 0, 6, 0) }); Body = body;
            row.MouseMove += Moved; row.MouseLeftButtonUp += delegate { Drop(true); }; row.LostMouseCapture += delegate { Drop(false); }; Closed += delegate { foreach (OwnFxWindow w in open.Values.ToList()) w.Close(); }; Again();
        }
        public void Add(string key)
        {
            if (T.Own.All.Length >= Rack.Most) { shelfName.Text = "Добавить (на одной дорожке может быть до " + Rack.Most + " плагинов)"; return; } OwnFx f = Rack.Make(key); if (f == null) return; var s = new Slot(f); Rack.Ready(s, rate()); T.Own.All = T.Own.All.Concat(new[] { s }).ToArray(); Again(); changed(); strip.ScrollToRightEnd(); Knobs(s);
        }
        public void Drop(Slot s) { OwnFxWindow w; if (open.TryGetValue(s, out w)) w.Close(); T.Own.All = T.Own.All.Where(x => x != s).ToArray(); shelfName.Text = "Добавить"; Again(); changed(); }
        public void Put(Slot s, int to) { var l = T.Own.All.ToList(); int i = l.IndexOf(s); to = Math.Max(0, Math.Min(l.Count - 1, to)); if (i < 0 || i == to) return; l.RemoveAt(i); l.Insert(to, s); T.Own.All = l.ToArray(); changed(); }
        public void Knobs(Slot s) { OwnFxWindow w; if (open.TryGetValue(s, out w)) { w.Activate(); return; } w = new OwnFxWindow(s.Fx, T.Name, changed) { Owner = this }; open[s] = w; w.Closed += delegate { open.Remove(s); }; w.Show(); }

        // Карточки по порядку. Старые остаются на месте, чтобы перестановка была плавной.
        public void Again()
        {
            Slot[] all = T.Own.All; foreach (Slot s in cards.Keys.Where(x => !all.Contains(x)).ToList()) { row.Children.Remove(cards[s]); cards.Remove(s); OwnFxWindow w; if (open.TryGetValue(s, out w)) w.Close(); }
            for (int i = 0; i < all.Length; i++) { Border b; if (!cards.TryGetValue(all[i], out b)) { cards[all[i]] = b = Made(all[i]); row.Children.Add(b); Canvas.SetLeft(b, i * Step); Canvas.SetTop(b, 4); } else if (all[i] != held) Slide(b, i * Step); Look(all[i], i); }
            row.Width = Math.Max(1, all.Length * Step); none.Visibility = all.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        static void Slide(Border b, double to) { double at = Canvas.GetLeft(b); if (Math.Abs(at - to) < .5) { b.BeginAnimation(Canvas.LeftProperty, null); Canvas.SetLeft(b, to); return; } b.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(160)) { EasingFunction = new QuadraticEase() }); }
        void Look(Slot s, int i) { Border b = cards[s]; ((UIElement)((Grid)b.Child).Children[0]).Opacity = s.Off ? .45 : 1; ((TextBlock)b.Tag).Text = s.Off ? "выключен" : i == 0 ? "первый" : (i + 1) + "-й"; AutomationProperties.SetName(b, s.Fx.Title + ", место " + (i + 1) + (s.Off ? ", выключен" : "")); }
        Border Made(Slot s)
        {
            var name = new TextBlock { Text = s.Fx.Title, Foreground = Brushes.White, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis }; var place = new TextBlock { Foreground = Dim, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) }; var words = new StackPanel { Margin = new Thickness(12, 10, 32, 0), VerticalAlignment = VerticalAlignment.Top }; words.Children.Add(name); words.Children.Add(place);
            Func<string, string, Button> small = (text, tip) => { var x = new Button { Content = text, Height = 28, Padding = new Thickness(10, 0, 10, 0), FontSize = 12, Focusable = false, ToolTip = tip }; AutomationProperties.SetName(x, tip + ": " + s.Fx.Title); return x; };
            var knobs = small("Ручки", "Открыть ручки"); knobs.Click += delegate { Knobs(s); }; knobs.HorizontalAlignment = HorizontalAlignment.Left; var on = new CheckBox { IsChecked = !s.Off, Focusable = false, ToolTip = "Включить или выключить", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; AutomationProperties.SetName(on, "Включить или выключить: " + s.Fx.Title); on.Click += delegate { s.Off = on.IsChecked != true; Again(); changed(); };
            var foot = new Grid { Margin = new Thickness(10, 0, 10, 10), VerticalAlignment = VerticalAlignment.Bottom }; foot.Children.Add(knobs); foot.Children.Add(on); var x1 = small("×", "Убрать с дорожки"); x1.Width = 26; x1.Height = 26; x1.Padding = new Thickness(0); x1.HorizontalAlignment = HorizontalAlignment.Right; x1.VerticalAlignment = VerticalAlignment.Top; x1.Margin = new Thickness(0, 6, 6, 0); x1.Click += delegate { Drop(s); };
            var arrow = new TextBlock { Text = "→", Foreground = Dim, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, -22, 0), IsHitTestVisible = false }; var all = new Grid(); all.Children.Add(words); all.Children.Add(foot); all.Children.Add(x1); all.Children.Add(arrow);
            var b = new Border { Width = Wide, Height = High, CornerRadius = new CornerRadius(16), Background = Card, Child = all, Tag = place, Cursor = Cursors.SizeWE, Focusable = true, FocusVisualStyle = null, ToolTip = "Потяните влево или вправо. Двойной щелчок открывает ручки" };
            b.GotKeyboardFocus += delegate { b.Background = Lit; }; b.LostKeyboardFocus += delegate { b.Background = Card; }; b.KeyDown += delegate(object o, KeyEventArgs e) { bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0; int i = Array.IndexOf(T.Own.All, s); if (ctrl && (e.Key == Key.Left || e.Key == Key.Right)) { Put(s, i + (e.Key == Key.Left ? -1 : 1)); Again(); e.Handled = true; } else if (e.Key == Key.Enter && e.OriginalSource == b) { Knobs(s); e.Handled = true; } else if (e.Key == Key.Delete) { Drop(s); e.Handled = true; } };
            b.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { b.Focus(); e.Handled = true; if (e.ClickCount == 2) { Knobs(s); return; } Grab(s, e.GetPosition(row)); }; return b;
        }

        // ---- перетаскивание по горизонтали ----
        void Grab(Slot s, Point p) { held = s; moving = false; from = p; Border b = cards[s]; was = Canvas.GetLeft(b); b.BeginAnimation(Canvas.LeftProperty, null); Canvas.SetLeft(b, was); now = Array.IndexOf(T.Own.All, s); row.CaptureMouse(); }
        void Moved(object o, MouseEventArgs e) { if (held == null) return; if (e.LeftButton != MouseButtonState.Pressed) { Drop(true); return; } double side = e.GetPosition(strip).X; if (moving && side < 30) strip.ScrollToHorizontalOffset(strip.HorizontalOffset - 12); else if (moving && side > strip.ActualWidth - 30) strip.ScrollToHorizontalOffset(strip.HorizontalOffset + 12); Pull(e.GetPosition(row)); }
        void Pull(Point p)
        {
            if (held == null) return; if (!moving) { if (Math.Abs(p.X - from.X) < 5) return; moving = true; Panel.SetZIndex(cards[held], 5); cards[held].Background = Lit; } int count = T.Own.All.Length; double x = Math.Max(-20, Math.Min((count - 1) * Step + 20, was + p.X - from.X)); Canvas.SetLeft(cards[held], x); int to = Math.Max(0, Math.Min(count - 1, (int)Math.Round(x / Step))); if (to == now) return; now = to;
            var l = T.Own.All.Where(s => s != held).ToList(); l.Insert(to, held); for (int i = 0; i < l.Count; i++) if (l[i] != held) Slide(cards[l[i]], i * Step);
        }
        void Drop(bool keep) { Slot s = held; if (s == null) return; held = null; bool did = moving; moving = false; row.ReleaseMouseCapture(); Border b; if (!cards.TryGetValue(s, out b)) return; Panel.SetZIndex(b, 0); b.Background = b.IsKeyboardFocused ? Lit : Card; if (did && keep) Put(s, now); Again(); }
    }
}
