// Общий неоновый вид: рамка окон, вопрос «да/нет», меню в трее.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using WF = System.Windows.Forms;
using GD = System.Drawing;

namespace NeoRing
{
    // Скошенная рамка со свечением.
    class NeoFrame : FrameworkElement
    {
        public const double Pad = 14;
        protected override void OnRender(DrawingContext d)
        {
            double l = Pad, t = Pad, r = ActualWidth - Pad, b = ActualHeight - Pad, c = 22, a = 90;
            if (r - l < 60 || b - t < 60) return;
            Color cy = Color.FromRgb(0x22, 0xE6, 0xFF), mg = Color.FromRgb(0xFF, 0x3D, 0xA8);
            // Невидимая кромка: за неё можно тянуть, меняя размер. Всё внутри прозрачно, видно рабочий стол.
            d.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), 12), new Rect(l, t, r - l, b - t));
            Glow(d, Path(false, new Point(l, t + c + a), new Point(l, t + c), new Point(l + c, t), new Point(l + c + a, t)), mg, 2.2);
            Glow(d, Path(false, new Point(r - a, t), new Point(r - c, t), new Point(r, t + c), new Point(r, t + a)), cy, 1.6);
            Glow(d, Path(false, new Point(r, b - c - a), new Point(r, b - c), new Point(r - c, b), new Point(r - c - a, b)), mg, 2.2);
            Glow(d, Path(false, new Point(l + a, b), new Point(l + c, b), new Point(l, b - c), new Point(l, b - a)), cy, 1.6);
            var tick = new Pen(new SolidColorBrush(Color.FromArgb(0x80, cy.R, cy.G, cy.B)), 1);
            for (double y = t + c + a + 14; y < b - a - 14; y += 12) { d.DrawLine(tick, new Point(l - 2, y), new Point(l + 3, y)); d.DrawLine(tick, new Point(r - 3, y), new Point(r + 2, y)); }
        }
        static Geometry Path(bool closed, params Point[] p)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(p[0], closed, closed); c.PolyLineTo(p, true, false); }
            g.Freeze(); return g;
        }
        static void Glow(DrawingContext d, Geometry g, Color c, double w)
        {
            double[,] s = { { 13, .07 }, { 7, .13 }, { 3, .26 }, { 0, 1 } };
            for (int i = 0; i < 4; i++) d.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(s[i, 1] * 255), c.R, c.G, c.B)), w + s[i, 0]), g);
        }
    }

    // Вращающийся «реактор» рядом с заголовком.
    class NeoCore : FrameworkElement
    {
        public NeoCore()
        {
            Width = Height = 40;
            if (!SystemParameters.ClientAreaAnimation) return;
            var turn = new RotateTransform(0, 20, 20); RenderTransform = turn;
            Loaded += delegate { turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(6))) { RepeatBehavior = RepeatBehavior.Forever }); };
            Unloaded += delegate { turn.BeginAnimation(RotateTransform.AngleProperty, null); };
        }
        protected override void OnRender(DrawingContext d)
        {
            var o = new Point(20, 20); Brush cy = new SolidColorBrush(Color.FromRgb(0x22, 0xE6, 0xFF)), mg = new SolidColorBrush(Color.FromRgb(0xFF, 0x3D, 0xA8));
            d.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xDB, 9, 13, 24)), null, o, 20, 20);
            d.DrawEllipse(null, new Pen(cy, 2) { DashStyle = new DashStyle(new double[] { 11, 6 }, 0) }, o, 17, 17);
            d.DrawEllipse(null, new Pen(mg, 2) { DashStyle = new DashStyle(new double[] { 15, 5 }, 0) }, o, 11, 11);
            d.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(Color.FromArgb(0x60, 0x22, 0xE6, 0xFF)), 5), o, 4, 4);
        }
    }

    class NeoWindow : Window
    {
        readonly TextBlock caption = new TextBlock { FontSize = 20, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        readonly ContentControl body = new ContentControl { Focusable = false };

        public NeoWindow(string title, bool resizable)
        {
            Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Settings.Theme));
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; UseLayoutRounding = true;
            FontFamily = new FontFamily("Bahnschrift, Segoe UI"); FontSize = 14; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = resizable ? ResizeMode.CanResize : ResizeMode.CanMinimize;
            if (resizable) WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), ResizeBorderThickness = new Thickness(NeoFrame.Pad + 5) });
            Caption(title);

            var close = Sys("\uE8BB", "Закрыть"); var min = Sys("\uE921", "Свернуть");
            close.Click += delegate { Close(); }; min.Click += delegate { WindowState = WindowState.Minimized; };
            var bar = new DockPanel { Background = Brushes.Transparent, Height = 44, Margin = new Thickness(NeoFrame.Pad + 22, NeoFrame.Pad + 8, NeoFrame.Pad + 22, 0) };
            DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(min, Dock.Right);
            var core = new NeoCore { Margin = new Thickness(0, 0, 8, 0) }; DockPanel.SetDock(core, Dock.Left); Plate(caption); caption.HorizontalAlignment = HorizontalAlignment.Left;
            bar.Children.Add(close); bar.Children.Add(min); bar.Children.Add(core); bar.Children.Add(caption);
            bar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

            var inner = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); inner.Children.Add(bar);
            body.Margin = new Thickness(NeoFrame.Pad + 22, 8, NeoFrame.Pad + 22, NeoFrame.Pad + 22); inner.Children.Add(body);
            var root = new Grid { RenderTransformOrigin = new Point(.5, .5) };
            root.Children.Add(new NeoFrame()); root.Children.Add(inner);
            Content = root;
            if (SystemParameters.ClientAreaAnimation)
            {
                var z = new ScaleTransform(); root.RenderTransform = z;
                Loaded += delegate
                {
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut }; var time = new Duration(TimeSpan.FromMilliseconds(220));
                    root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time));
                    z.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(.94, 1, time) { EasingFunction = ease });
                    z.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.94, 1, time) { EasingFunction = ease });
                };
            }
        }
        static Button Sys(string glyph, string tip) { var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Width = 34, Height = 30, Padding = new Thickness(0), Margin = new Thickness(8, 0, 0, 0), ToolTip = tip, Focusable = false }; System.Windows.Automation.AutomationProperties.SetName(b, tip); return b; }
        protected void Caption(string s) { Title = s; caption.Text = s; }
        protected UIElement Body { set { body.Content = value; } }

        public static readonly Brush Dark = new SolidColorBrush(Color.FromArgb(0xDB, 9, 13, 24));
        // Текст, лежащий прямо на рабочем столе: тёмная подложка по размеру строки, у пустого текста её нет.
        public static TextBlock Plate(TextBlock t)
        {
            var s = new Style(typeof(TextBlock));
            s.Setters.Add(new Setter(TextBlock.BackgroundProperty, Dark)); s.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(8, 4, 8, 4)));
            s.Setters.Add(new Setter(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0xD8, 0xF6, 0xFF))));
            var e = new Trigger { Property = TextBlock.TextProperty, Value = "" }; e.Setters.Add(new Setter(TextBlock.BackgroundProperty, Brushes.Transparent)); s.Triggers.Add(e);
            t.Style = s; return t;
        }

        public static bool Confirm(Window owner, string text, string yes)
        {
            var w = new NeoWindow("Подождите", false) { Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false };
            var ok = new Button { Content = yes, Margin = new Thickness(0, 0, 8, 0) }; var no = new Button { Content = "Отмена", IsCancel = true, IsDefault = true };
            ok.Click += delegate { w.DialogResult = true; };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) }; row.Children.Add(ok); row.Children.Add(no);
            var p = new StackPanel { Width = 360 }; p.Children.Add(Plate(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 21 })); p.Children.Add(row);
            w.Body = p;
            return w.ShowDialog() == true;
        }
    }

    // Меню значка в трее.
    class NeoMenu : WF.ToolStripProfessionalRenderer
    {
        class Colors : WF.ProfessionalColorTable
        {
            static readonly GD.Color Bg = GD.Color.FromArgb(9, 13, 24), Hot = GD.Color.FromArgb(92, 30, 70), Line = GD.Color.FromArgb(34, 230, 255), Pink = GD.Color.FromArgb(255, 61, 168);
            public override GD.Color ToolStripDropDownBackground { get { return Bg; } }
            public override GD.Color ImageMarginGradientBegin { get { return Bg; } }
            public override GD.Color ImageMarginGradientMiddle { get { return Bg; } }
            public override GD.Color ImageMarginGradientEnd { get { return Bg; } }
            public override GD.Color MenuBorder { get { return Line; } }
            public override GD.Color MenuItemBorder { get { return Pink; } }
            public override GD.Color MenuItemSelected { get { return Hot; } }
            public override GD.Color CheckBackground { get { return Pink; } }
            public override GD.Color CheckSelectedBackground { get { return Pink; } }
        }
        public NeoMenu() : base(new Colors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e) { e.TextColor = GD.Color.FromArgb(216, 246, 255); base.OnRenderItemText(e); }
    }
}
