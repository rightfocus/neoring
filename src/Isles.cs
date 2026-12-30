// Поля окна можно переставить: зажать, перенести и отпустить. Соседи сами расступаются, порядок запоминается.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace NeoRing
{
    // Карточки в ряд по долям ширины. Если карточки ряда не занимают всю ширину, они растягиваются.
    class Deck : Panel
    {
        public Func<UIElement, double> Part = delegate { return 1; }; public double Gap = 8; bool one; public bool One { get { return one; } set { if (one == value) return; one = value; InvalidateMeasure(); } }
        List<List<UIElement>> Lines()
        {
            var l = new List<List<UIElement>>(); double had = 9; foreach (UIElement e in InternalChildren) { if (e.Visibility == Visibility.Collapsed) continue; double p = one ? 1 : Part(e); if (had + p > 1.001) { l.Add(new List<UIElement>()); had = 0; } l[l.Count - 1].Add(e); had += p; } return l;
        }
        double[] Wide(List<UIElement> l, double w) { double sum = l.Sum(e => one ? 1 : Part(e)), free = Math.Max(0, w - Gap * (l.Count - 1)); return l.Select(e => free * (one ? 1 : Part(e)) / sum).ToArray(); }
        protected override Size MeasureOverride(Size s)
        {
            double w = double.IsInfinity(s.Width) ? 1000 : s.Width, h = 0; foreach (UIElement e in InternalChildren) if (e.Visibility == Visibility.Collapsed) e.Measure(s); foreach (var l in Lines()) { double[] p = Wide(l, w); double top = 0; for (int i = 0; i < l.Count; i++) { l[i].Measure(new Size(p[i], double.PositiveInfinity)); top = Math.Max(top, l[i].DesiredSize.Height); } h += top; } return new Size(double.IsInfinity(s.Width) ? w : 0, h);
        }
        protected override Size ArrangeOverride(Size s)
        {
            double y = 0; foreach (var l in Lines()) { double[] p = Wide(l, s.Width); double x = 0, top = l.Max(e => e.DesiredSize.Height); for (int i = 0; i < l.Count; i++) { l[i].Arrange(new Rect(x, y, p[i], top)); x += p[i] + Gap; } y += top; } return s;
        }
    }

    class Isles
    {
        // Чьё это место, если поля создаются заново: например, название биржи.
        public static readonly DependencyProperty IdProperty = DependencyProperty.RegisterAttached("Id", typeof(string), typeof(Isles)); public static T Id<T>(T e, string id) where T : UIElement { e.SetValue(IdProperty, id); return e; }
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Isles.json"); static Dictionary<string, string[]> saved;
        static Dictionary<string, string[]> Saved { get { if (saved == null) { try { if (File.Exists(FilePath)) saved = new JavaScriptSerializer().Deserialize<Dictionary<string, string[]>>(File.ReadAllText(FilePath, Encoding.UTF8)); } catch (Exception) { } saved = saved ?? new Dictionary<string, string[]>(); } return saved; } }
        static Isles aimed; // над чем зажали: вложенное поле важнее внешнего

        readonly string key; readonly Panel p; readonly bool live; readonly Action moved; List<UIElement> own; readonly HashSet<UIElement> still; readonly DispatcherTimer wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) }; FrameworkElement item, over; Point from, grip; bool lifted, ready; Transform had; System.Windows.Media.Effects.Effect glow; double dim; readonly List<Dock> docks; readonly bool fill; Cursor arrow; string[] want;
        public bool Easy; public bool Held { get { return lifted || ready; } } // Easy: поле без своих кнопок, его берут сразу, без удержания
        // still: что остаётся на месте, например название карточки. За него переносят саму карточку. live: поля создаются заново, у каждого свой Id, после этого зовут Refresh.
        public Isles(string key, Panel p, Action moved, bool live = false, params UIElement[] still)
        {
            this.key = key; this.p = p; this.moved = moved; this.live = live; this.still = new HashSet<UIElement>(still); own = p.Children.Cast<UIElement>().ToList(); var d = p as DockPanel; if (d != null) { docks = own.Select(DockPanel.GetDock).ToList(); fill = d.LastChildFill; if (fill && own.Count > 0) this.still.Add(own[own.Count - 1]); }
            Saved.TryGetValue(key, out want); Refresh();
            p.PreviewMouseLeftButtonDown += Down; p.PreviewMouseMove += Move; p.PreviewMouseLeftButtonUp += Up; p.LostMouseCapture += delegate(object s, MouseEventArgs e) { if (lifted && Mouse.Captured != p) Drop(); }; wait.Tick += delegate { wait.Stop(); if (aimed == this && item != null && Same && Mouse.LeftButton == MouseButtonState.Pressed) Arm(); };
        }
        string Name(UIElement e) { return (string)e.GetValue(IdProperty) ?? (live ? null : own.IndexOf(e).ToString()); }
        // Поля собраны заново: расставить их так, как человек поставил.
        public void Refresh()
        {
            if (live) { if (lifted || ready) { lifted = ready = false; item = null; aimed = null; p.Cursor = arrow; if (p.IsMouseCaptured) p.ReleaseMouseCapture(); } wait.Stop(); item = null; own = p.Children.Cast<UIElement>().ToList(); still.Clear(); foreach (UIElement e in own) if (Name(e) == null) still.Add(e); }
            if (want == null) return; if (live) Sort(want); else if (Good(want)) Put(want);
        }
        // Новые поля, которых в записи нет, остаются после прежних.
        void Sort(string[] o) { var spots = Enumerable.Range(0, own.Count).Where(i => !still.Contains(own[i])).ToList(); var l = spots.Select(i => own[i]).OrderBy(e => { int k = Array.IndexOf(o, Name(e)); return k < 0 ? int.MaxValue : k; }).ToList(); var r = own.ToList(); for (int i = 0; i < l.Count; i++) r[spots[i]] = l[i]; Place(r); }
        void Place(List<UIElement> l) { for (int i = 0; i < l.Count; i++) if (p.Children[i] != l[i]) { p.Children.Remove(l[i]); p.Children.Insert(i, l[i]); } }
        // Записан порядок, а у DockPanel через двоеточие и сторона.
        bool Good(string[] o) { int n = own.Count, x; if (o == null || o.Length != n) return false; var l = o.Select(s => s.Split(':')).ToList(); return l.All(q => int.TryParse(q[0], out x) && x >= 0 && x < n && (docks == null ? q.Length == 1 : q.Length == 2 && int.TryParse(q[1], out x) && x >= 0 && x < 4)) && l.Select(q => int.Parse(q[0])).Distinct().Count() == n && (!fill || int.Parse(l[n - 1][0]) == n - 1); }
        void Put(string[] o) { Place(o.Select(s => own[int.Parse(s.Split(':')[0])]).ToList()); if (docks != null) foreach (string s in o) { string[] q = s.Split(':'); DockPanel.SetDock(own[int.Parse(q[0])], (Dock)int.Parse(q[1])); } }
        string[] Now { get { return p.Children.Cast<UIElement>().Where(e => Name(e) != null).Select(e => Name(e) + (docks == null ? "" : ":" + (int)DockPanel.GetDock(e))).ToArray(); } }
        string[] First { get { return own.Where(e => Name(e) != null).Select((e, i) => Name(e) + (docks == null ? "" : ":" + (int)docks[i])).ToArray(); } }
        bool Same { get { return p.Children.Count == own.Count && p.Children.Cast<UIElement>().All(own.Contains); } } // программа сама поменяла состав: это список, а не поля
        static bool Eq(string[] a, string[] b) { return a == b || a != null && b != null && a.SequenceEqual(b); }
        string[] Kept { get { string[] o; return Saved.TryGetValue(key, out o) ? o : null; } }
        public bool Fresh { get { return !Eq(want, Kept); } } // передвинуто, но не сохранено
        public bool Moved { get { return want != null; } }
        // Сохранить или вернуть сразу все поля окна.
        public static void Save(IEnumerable<Isles> l) { foreach (Isles x in l) if (x.want == null) Saved.Remove(x.key); else Saved[x.key] = x.want; SongStore.Write(FilePath, new JavaScriptSerializer().Serialize(Saved)); }
        // saved: к сохранённому, иначе к тому, как было с самого начала.
        public static void Back(IEnumerable<Isles> l, bool saved) { foreach (Isles x in l) { x.want = saved ? x.Kept : null; if (!x.Same) continue; if (x.live) x.Place(x.own); else x.Put(x.First); x.Refresh(); } }

        static bool Busy(DependencyObject o, DependencyObject stop) { for (; o != null && o != stop; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o)) { var v = o as ScrollViewer; if (v != null && v.TemplatedParent is TextBoxBase) continue; var text = o as TextBox; if (text != null && !text.AcceptsReturn && !text.IsReadOnly) continue; if (o is TextBoxBase || o is Slider || o is ScrollBar || o is ComboBox || o is ItemsControl || o is ScrollViewer || o is System.Windows.Interop.HwndHost || o is Ring) return true; } return false; } // за них тянут по-своему
        // Найти в окне всё, что можно переставлять: ряды кнопок и поля, лежащие друг за другом. Списки записей сюда не попадают, при создании окна они пусты.
        public static readonly object Fixed = new object();
        public static void All(string name, object o, Action moved, List<Isles> into, string path = "", int deep = 0)
        {
            if (deep > 14 || o == null || o is ItemsControl || o is ButtonBase || o is TextBoxBase) return; var q = o as Panel; if (q != null)
            {
                bool stay = q.Tag == Fixed; var l = q.Children.Cast<UIElement>().ToList(); Type t = q.GetType(); if (!stay && l.Count > 1 && !l.Any(e => e is System.Windows.Shapes.Shape) && (t == typeof(WrapPanel) || t == typeof(DockPanel) || t == typeof(StackPanel))) into.Add(new Isles(name + path + ":" + string.Concat(l.Select(e => e.GetType().Name.Substring(0, 2))), q, moved)); for (int i = 0; i < l.Count; i++) All(name, l[i], moved, into, path + "/" + i, deep + 1); return;
            }
            var b = o as Decorator; if (b != null) { All(name, b.Child, moved, into, path + "/b", deep + 1); return; } var c = o as ContentControl; if (c != null) All(name, c.Content, moved, into, path + "/c", deep + 1);
        }
        FrameworkElement Child(DependencyObject o) { while (o != null) { DependencyObject up = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o); if (up == p) return o as FrameworkElement; o = up; } return null; }
        void Down(object s, MouseButtonEventArgs e)
        {
            var o = e.OriginalSource as DependencyObject; FrameworkElement c = Child(o); if (c == null || still.Contains(c)) return; if (aimed != null) aimed.Forget(); aimed = null; if (Busy(o, p)) return; if (!Same) return; aimed = this; item = c; from = e.GetPosition(p); wait.Stop(); wait.Start();
        }
        void Forget() { wait.Stop(); if (lifted) return; if (ready) Calm(); item = null; }
        void Move(object s, MouseEventArgs e) { if (lifted) { e.Handled = true; Drag(e.GetPosition(p)); return; } if (item == null) return; Point q = e.GetPosition(p); if (ready && e.LeftButton == MouseButtonState.Pressed) { if (Math.Abs(q.X - from.X) > 5 || Math.Abs(q.Y - from.Y) > 5) { e.Handled = true; Lift(); Drag(q); } return; } if (Easy && aimed == this && Same && e.LeftButton == MouseButtonState.Pressed) { if (Math.Abs(q.X - from.X) > 5 || Math.Abs(q.Y - from.Y) > 5) { wait.Stop(); e.Handled = true; Lift(); Drag(q); } return; } if (e.LeftButton != MouseButtonState.Pressed || Math.Abs(q.X - from.X) > 7 || Math.Abs(q.Y - from.Y) > 7) Forget(); }
        void Up(object s, MouseButtonEventArgs e) { if (!lifted) { Forget(); return; } e.Handled = true; Drop(); }

        static Rect Slot(FrameworkElement f) { return LayoutInformation.GetLayoutSlot(f); }
        void Lift()
        {
            if (!ready) Arm(); ready = false; lifted = true; over = null; had = item.RenderTransform; Rect r = Slot(item); grip = new Point(from.X - r.X, from.Y - r.Y); Panel.SetZIndex(item, 50); item.Opacity = Math.Min(dim, .82); Mouse.Capture(p);
        }
        // Подержали: поле светится, теперь его можно нести. Если просто отпустить, кнопка нажмётся как обычно.
        void Arm() { ready = true; dim = item.Opacity; glow = item.Effect; arrow = p.Cursor; p.Cursor = Cursors.SizeAll; item.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Hue.Rgb(0x22, 0xE6, 0xFF), BlurRadius = 22, ShadowDepth = 0, Opacity = .9 }; }
        void Calm() { ready = false; p.Cursor = arrow; item.Effect = glow; }
        static bool Flat(UIElement e) { Dock d = DockPanel.GetDock(e); return d == Dock.Left || d == Dock.Right; }
        // В DockPanel поле встаёт к той же стороне, что и сосед, а над главным полем окна: к ближнему его краю.
        bool Aim(ref FrameworkElement hit, Point q, out int to, out Dock side)
        {
            side = Dock.Left; to = 0; if (docks == null) return hit != null; UIElement main = fill ? p.Children[p.Children.Count - 1] : null; if (hit == null) { var m = main as FrameworkElement; if (m == null || m == item || !m.IsVisible || !Slot(m).Contains(q)) return false; hit = m; }
            if (hit == main) { Rect r = Slot(hit); side = Flat(item) ? (q.X < r.X + r.Width / 2 ? Dock.Left : Dock.Right) : q.Y < r.Y + r.Height / 2 ? Dock.Top : Dock.Bottom; to = p.Children.Count - 2; return DockPanel.GetDock(item) != side; } if (Flat(hit) != Flat(item)) return false; side = DockPanel.GetDock(hit); return true;
        }
        void Drag(Point q)
        {
            FrameworkElement hit = null; foreach (UIElement u in p.Children) { var f = u as FrameworkElement; if (f != null && f != item && f.IsVisible && !still.Contains(f) && Slot(f).Contains(q)) { hit = f; break; } }
            int put; Dock side; bool can = Aim(ref hit, q, out put, out side); if (hit == null) over = null; else if (can && (hit != over || still.Contains(hit)))
            {
                over = hit; var was = p.Children.Cast<UIElement>().OfType<FrameworkElement>().Where(f => f != item).ToDictionary(f => f, f => Seen(f)); int to = still.Contains(hit) ? put : p.Children.IndexOf(hit); if (docks != null) DockPanel.SetDock(item, side); p.Children.Remove(item); p.Children.Insert(to, item); if (!p.IsMouseCaptured) Mouse.Capture(p); p.UpdateLayout();
                foreach (var x in was) Slide(x.Key, x.Value); 
            }
            Rect r = Slot(item); item.RenderTransform = new TranslateTransform(q.X - grip.X - r.X, q.Y - grip.Y - r.Y);
        }
        // Где поле видно сейчас: если оно ещё едет, новое движение начнётся оттуда же, без рывка.
        static Rect Seen(FrameworkElement f) { Rect r = Slot(f); var t = f.RenderTransform as TranslateTransform; if (t != null) r.Offset(t.X, t.Y); return r; }
        static void Slide(FrameworkElement f, Rect was) { Rect r = Slot(f); if (Math.Abs(r.X - was.X) + Math.Abs(r.Y - was.Y) < .5 || !SystemParameters.ClientAreaAnimation) return; var t = new TranslateTransform(); f.RenderTransform = t; var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var time = TimeSpan.FromMilliseconds(220); t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(was.X - r.X, 0, time) { EasingFunction = ease }); t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(was.Y - r.Y, 0, time) { EasingFunction = ease }); }
        void Drop()
        {
            if (!lifted) return; lifted = false; FrameworkElement f = item; item = null; over = null; aimed = null; p.Cursor = arrow; if (p.IsMouseCaptured) p.ReleaseMouseCapture(); f.Opacity = dim; f.Effect = glow; Panel.SetZIndex(f, 0); var t = f.RenderTransform as TranslateTransform; f.RenderTransform = had ?? Transform.Identity; if (t != null) { Rect r = Slot(f); Slide(f, new Rect(r.X + t.X, r.Y + t.Y, r.Width, r.Height)); }
            string[] past = want; want = Now.SequenceEqual(First) ? null : Now;
            // Скрытое поле потом вернётся на своё место.
            if (live && past != null) { var l = Now.ToList(); for (int i = 0; i < past.Length; i++) if (!l.Contains(past[i])) l.Insert(i == 0 ? 0 : l.IndexOf(past[i - 1]) + 1, past[i]); if (l.Count > Now.Length) want = l.ToArray(); } if (moved != null) moved();
        }
    }
}
