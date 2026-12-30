// Окно ручек своего эффекта: описание, готовые наборы и регуляторы.
using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NeoRing
{
    class OwnFxWindow : NeoWindow
    {
        readonly OwnFx fx;
        readonly Action changed;
        readonly FxCell[] rows;
        readonly DispatcherTimer timer;
        int firedAt;
        bool wait, closed;

        public OwnFxWindow(OwnFx fx, string track, Action changed) : base(fx.Title + " · " + track, true)
        {
            this.fx = fx;
            this.changed = changed;
            FxInk.Need();
            Width = fx.Knobs != null && fx.Knobs.Length > 15 ? 1140 : 560; // у эквалайзера все полосы ложатся в два ряда
            MaxHeight = 640;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            firedAt = Environment.TickCount - 1000;
            timer = new DispatcherTimer();
            timer.Tick += OnPulse;

            var root = new StackPanel();
            if (!string.IsNullOrEmpty(fx.About))
            {
                var about = Plate(new TextBlock { Text = fx.About, TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left });
                about.Foreground = FxInk.Muted;
                root.Children.Add(about);
            }

            var reset = Make("По умолчанию", Defaults);
            reset.Margin = new Thickness(8, 0, 0, 6);
            reset.HorizontalAlignment = HorizontalAlignment.Right;
            reset.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(reset, Dock.Right);
            var presets = new WrapPanel();
            var list = fx.Presets;
            if (list != null)
            {
                foreach (FxPreset preset in list)
                {
                    FxPreset item = preset;
                    if (item == null) continue;
                    presets.Children.Add(Make(item.Name ?? "Набор", delegate { Use(item.Set); }));
                }
            }
            var bar = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 2, 0, 4) };
            bar.Children.Add(reset);
            bar.Children.Add(presets);
            root.Children.Add(bar);

            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            var knobs = fx.Knobs ?? new FxKnob[0];
            rows = new FxCell[knobs.Length];
            var set = fx.Set;
            for (int i = 0; i < knobs.Length; i++)
            {
                FxKnob knob = knobs[i];
                if (knob == null) continue;
                int index = i;
                double cur = knob.Usual;
                if (set != null && i < set.Length) cur = set[i];
                Action<double> turn = delegate(double v) { Apply(index, v); };
                FxCell slot = knob.Marks != null && knob.Marks.Length > 0 ? new FxCell(new FxSwitch(knob, cur, turn)) : new FxCell(new FxDial(knob, cur, turn));
                rows[i] = slot;
                wrap.Children.Add(slot.View);
            }
            root.Children.Add(wrap);

            Body = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Padding = new Thickness(4, 2, 4, 8) };
            ContentRendered += Shown;
            Closed += OnClosed;
        }

        // ИИ или другой код мог записать fx.Set — показать заново.
        public void Again()
        {
            var set = fx.Set;
            var knobs = fx.Knobs;
            if (set == null || knobs == null || rows == null) return;
            int n = set.Length;
            if (knobs.Length < n) n = knobs.Length;
            if (rows.Length < n) n = rows.Length;
            for (int i = 0; i < n; i++) if (rows[i] != null) rows[i].Read(set[i]);
        }

        void Use(double[] set)
        {
            var knobs = fx.Knobs;
            if (knobs == null || set == null) return;
            int n = knobs.Length;
            if (set.Length < n) n = set.Length;
            for (int i = 0; i < n; i++) fx.Turn(i, set[i]);
            Again();
            Touch();
        }

        void Defaults()
        {
            var knobs = fx.Knobs;
            if (knobs == null) return;
            for (int i = 0; i < knobs.Length; i++) if (knobs[i] != null) fx.Turn(i, knobs[i].Usual);
            Again();
            Touch();
        }

        void Apply(int i, double v)
        {
            var knobs = fx.Knobs;
            if (knobs == null || i < 0 || i >= knobs.Length) return;
            fx.Turn(i, v);
            var set = fx.Set;
            if (set != null && i < set.Length && rows != null && i < rows.Length && rows[i] != null) rows[i].Read(set[i]);
            Touch();
        }

        // Сразу, но changed не чаще раза в 200 мс. Хвост обязателен.
        void Touch()
        {
            if (closed) return;
            int left = 200 - unchecked(Environment.TickCount - firedAt);
            if (left <= 0)
            {
                wait = false;
                timer.Stop();
                firedAt = Environment.TickCount;
                if (changed != null) changed();
            }
            else
            {
                wait = true;
                if (!timer.IsEnabled)
                {
                    timer.Interval = TimeSpan.FromMilliseconds(left < 1 ? 1 : left);
                    timer.Start();
                }
            }
        }

        void OnPulse(object sender, EventArgs e)
        {
            timer.Stop();
            if (!wait || closed) return;
            wait = false;
            firedAt = Environment.TickCount;
            if (changed != null) changed();
        }

        void Shown(object sender, EventArgs e)
        {
            ContentRendered -= Shown;
            if (closed) return;
            double h = ActualHeight;
            if (h > 640) h = 640;
            if (h < 1) return;
            SizeToContent = SizeToContent.Manual;
            Height = h;
        }

        void OnClosed(object sender, EventArgs e)
        {
            closed = true;
            timer.Stop();
            if (rows != null) for (int i = 0; i < rows.Length; i++) if (rows[i] != null) rows[i].Stop();
            Mouse.Capture(null);
        }

        Button Make(string text, Action click)
        {
            var b = new Button();
            b.Content = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 12 };
            b.Height = 28;
            b.Margin = new Thickness(0, 0, 6, 6);
            b.Padding = new Thickness(10, 0, 10, 0);
            b.Foreground = Brushes.White;
            b.Background = FxInk.Panel;
            b.BorderBrush = FxInk.Edge;
            b.BorderThickness = new Thickness(1);
            b.Cursor = Cursors.Hand;
            b.OverridesDefaultStyle = true;
            b.FocusVisualStyle = FxInk.Ring();
            b.Template = FxInk.Button();
            AutomationProperties.SetName(b, text);
            if (click != null) b.Click += delegate { click(); };
            return b;
        }
    }

    class FxCell
    {
        readonly FxDial dial;
        readonly FxSwitch mark;
        public FxCell(FxDial dial) { this.dial = dial; }
        public FxCell(FxSwitch mark) { this.mark = mark; }
        public UIElement View { get { return dial != null ? (UIElement)dial : mark; } }
        public void Read(double v) { if (dial != null) dial.Read(v); else mark.Read(v); }
        public void Stop() { if (dial != null) dial.Stop(); else mark.Stop(); }
    }

    // Круглая ручка 54: дуга 270°, свечение, риска, имя и значение.
    class FxDial : FrameworkElement
    {
        const double KnobY = 31;
        const double KnobR = 25;
        readonly FxKnob knob;
        readonly Action<double> on;
        double value;
        bool drag, dead;
        Point last;
        DispatcherTimer later;
        FxValueBox edit;

        public FxDial(FxKnob knob, double value, Action<double> on)
        {
            FxInk.Need();
            this.knob = knob;
            this.on = on;
            this.value = knob.Fit(value);
            Width = 96;
            Height = 122;
            Margin = new Thickness(0, 2, 0, 6);
            Focusable = true;
            FocusVisualStyle = null;
            Cursor = Cursors.Hand;
            AutomationProperties.SetName(this, Label());
            IsKeyboardFocusedChanged += delegate { InvalidateVisual(); };
        }

        public void Read(double v)
        {
            if (edit != null) edit.Finish(false, false);
            value = knob.Fit(v);
            InvalidateVisual();
            AutomationProperties.SetName(this, Label());
        }

        public void Stop()
        {
            dead = true;
            drag = false;
            if (later != null) later.Stop();
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (edit != null) edit.Finish(false, false);
        }

        string Label() { return (knob.Name ?? "Ручка") + ", " + knob.Say(value); }

        string Raw()
        {
            double v = knob.Fit(value);
            return v.ToString("0.######", CultureInfo.GetCultureInfo("ru-RU"));
        }

        void Set(double v)
        {
            v = knob.Fit(v);
            if (v == value) return;
            value = v;
            InvalidateVisual();
            AutomationProperties.SetName(this, Label());
            if (on != null) on(value);
        }

        bool OnKnob(Point p)
        {
            double dx = p.X - ActualWidth / 2, dy = p.Y - KnobY;
            return dx * dx + dy * dy <= 29 * 29;
        }

        bool OnValue(Point p) { return p.Y >= 94; }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            if (e.ClickCount >= 2)
            {
                if (later != null) later.Stop();
                if (edit != null) edit.Finish(false, false);
                if (drag && IsMouseCaptured) ReleaseMouseCapture();
                drag = false;
                Set(knob.Usual);
                e.Handled = true;
                return;
            }
            Point p = e.GetPosition(this);
            if (OnValue(p) || !OnKnob(p)) { e.Handled = true; return; }
            drag = true;
            last = p;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            bool was = drag;
            if (drag)
            {
                drag = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
            }
            if (!was && e.ClickCount == 1 && OnValue(e.GetPosition(this)))
            {
                Arm();
                e.Handled = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = e.GetPosition(this);
            if (!drag) Cursor = OnValue(p) ? Cursors.IBeam : OnKnob(p) ? Cursors.Hand : Cursors.Arrow;
            if (!drag || !IsMouseCaptured) return;
            double dy = last.Y - p.Y;
            if (Math.Abs(dy) < 0.5) return;
            last = p;
            double span = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? 900.0 : 180.0;
            Set(knob.At(knob.Part(value) + dy / span));
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            drag = false;
            base.OnLostMouseCapture(e);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) return;
            if (edit != null) { e.Handled = true; return; }
            int n = e.Delta / 120;
            if (n == 0) n = e.Delta > 0 ? 1 : -1;
            double step = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? 1.0 / 200.0 : 1.0 / 40.0;
            Set(knob.At(knob.Part(value) + n * step));
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (edit != null) return;
            if (e.Key == Key.Enter) { Open(); e.Handled = true; return; }
            double step = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? 1.0 / 200.0 : 1.0 / 40.0;
            if (e.Key == Key.Up || e.Key == Key.Right) { Set(knob.At(knob.Part(value) + step)); e.Handled = true; }
            else if (e.Key == Key.Down || e.Key == Key.Left) { Set(knob.At(knob.Part(value) - step)); e.Handled = true; }
            else if (e.Key == Key.Home) { Set(knob.Min); e.Handled = true; }
            else if (e.Key == Key.End) { Set(knob.Max); e.Handled = true; }
        }

        void Arm()
        {
            if (dead) return;
            if (later == null)
            {
                later = new DispatcherTimer();
                later.Interval = TimeSpan.FromMilliseconds(FxClick.Ms());
                later.Tick += delegate { later.Stop(); Open(); };
            }
            later.Stop();
            later.Start();
        }

        void Open()
        {
            if (dead || edit != null) return;
            edit = new FxValueBox(this, this, 4, 92, Raw(), knob.Name ?? "Значение", Try);
        }

        bool Try(string text)
        {
            double v;
            if (!FxRead.Try(knob, text, out v)) return false;
            Set(v);
            return true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 10 || h < 10) return;
            double cx = w / 2, part = knob.Part(value);
            if (IsKeyboardFocused)
            {
                var ring = new Pen(FxInk.Hot, 1.4);
                ring.DashStyle = DashStyles.Dash;
                dc.DrawRoundedRectangle(null, ring, new Rect(1.5, 1.5, w - 3, h - 3), 8, 8);
            }
            var center = new Point(cx, KnobY);
            dc.DrawEllipse(FxInk.Disc, null, center, 18, 18);
            var track = Arc(center, KnobR, 0, 1);
            dc.DrawGeometry(null, new Pen(FxInk.Track, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, track);
            double a = 0, b = part;
            if (knob.Min < 0 && knob.Max > 0) a = knob.Part(0);
            if (a > b) { double t = a; a = b; b = t; }
            var span = Arc(center, KnobR, a, b);
            if (span != null)
            {
                var wide = new Pen(FxInk.Hot, 12) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                var mid = new Pen(FxInk.Hot, 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                var pen = new Pen(FxInk.Hot, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.PushOpacity(0.16);
                dc.DrawGeometry(null, wide, span);
                dc.Pop();
                dc.PushOpacity(0.38);
                dc.DrawGeometry(null, mid, span);
                dc.Pop();
                dc.DrawGeometry(null, pen, span);
            }
            if (knob.Min < 0 && knob.Max > 0) Tick(dc, center, knob.Part(0), 22, 28, FxInk.Muted, 1.2);
            Tick(dc, center, part, 8, 27, Brushes.White, 2);
            DrawLabel(dc, knob.Name ?? "", 64, 11, Brushes.White, 2);
            DrawLabel(dc, knob.Say(value), 96, 12, FxInk.Hot, 1);
        }

        void Tick(DrawingContext dc, Point c, double part, double r0, double r1, Brush brush, double thick)
        {
            var pen = new Pen(brush, thick);
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            dc.DrawLine(pen, Polar(c, r0, part), Polar(c, r1, part));
        }

        static Point Polar(Point c, double r, double part)
        {
            double a = (135.0 + 270.0 * part) * Math.PI / 180.0;
            return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
        }

        static Geometry Arc(Point c, double r, double part0, double part1)
        {
            double sweep = (part1 - part0) * 270.0;
            if (sweep < 0.4) return null;
            double a0 = (135.0 + 270.0 * part0) * Math.PI / 180.0;
            double a1 = (135.0 + 270.0 * part1) * Math.PI / 180.0;
            var g = new StreamGeometry();
            using (StreamGeometryContext x = g.Open())
            {
                x.BeginFigure(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0)), false, false);
                x.ArcTo(new Point(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1)), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        void DrawLabel(DrawingContext dc, string text, double y, double size, Brush brush, int lines)
        {
            double tw = Math.Max(8, ActualWidth - 8);
            var ft = new FormattedText(text ?? "", CultureInfo.GetCultureInfo("ru-RU"), FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, Dip());
            ft.MaxTextWidth = tw;
            ft.MaxLineCount = lines;
            ft.Trimming = TextTrimming.CharacterEllipsis;
            ft.TextAlignment = TextAlignment.Center;
            dc.DrawText(ft, new Point((ActualWidth - tw) / 2, y));
        }

        double Dip()
        {
            double d = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            return d > 0 ? d : 1;
        }
    }

    // Marks: ряд кнопок или список, если положений больше пяти.
    class FxSwitch : Border
    {
        readonly FxKnob knob;
        readonly Action<double> on;
        readonly TextBlock title;
        readonly TextBlock valueText;
        readonly Button[] buttons;
        readonly ComboBox combo;
        int index;
        bool mute, dead;
        DispatcherTimer later;
        FxValueBox edit;

        public FxSwitch(FxKnob knob, double value, Action<double> on)
        {
            FxInk.Need();
            this.knob = knob;
            this.on = on;
            Width = 96;
            Margin = new Thickness(0, 2, 0, 6);
            Padding = new Thickness(3);
            CornerRadius = new CornerRadius(6);
            Background = Brushes.Transparent;
            BorderBrush = Brushes.Transparent;
            BorderThickness = new Thickness(1);
            Focusable = true;
            FocusVisualStyle = FxInk.Ring();
            IsKeyboardFocusWithinChanged += delegate { BorderBrush = IsKeyboardFocusWithin ? FxInk.Hot : Brushes.Transparent; };

            var pile = new StackPanel();
            title = new TextBlock { Text = knob.Name ?? "", Foreground = Brushes.White, FontSize = 11, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 34, Margin = new Thickness(0, 0, 0, 4), Cursor = Cursors.Hand };
            title.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                Focus();
                if (e.ClickCount >= 2)
                {
                    if (later != null) later.Stop();
                    Choose(knob.Usual);
                    e.Handled = true;
                }
            };
            pile.Children.Add(title);

            int n = knob.Marks.Length;
            int cur = (int)knob.Fit(value);
            if (n > 5)
            {
                combo = new ComboBox { Width = 88, Height = 26, HorizontalAlignment = HorizontalAlignment.Center, FocusVisualStyle = FxInk.Ring() };
                for (int i = 0; i < n; i++) combo.Items.Add(knob.Marks[i] ?? "");
                AutomationProperties.SetName(combo, knob.Name ?? "Положение");
                combo.SelectionChanged += OnCombo;
                pile.Children.Add(combo);
            }
            else
            {
                buttons = new Button[n];
                var flow = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                for (int i = 0; i < n; i++)
                {
                    int at = i;
                    string mark = knob.Marks[i] ?? "";
                    var caption = new TextBlock { Text = mark, Foreground = Brushes.White, FontSize = 11, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 84 };
                    var b = new Button { Content = caption, MinWidth = 28, MaxWidth = 90, MinHeight = 22, Margin = new Thickness(2), Padding = new Thickness(3, 2, 3, 2), Cursor = Cursors.Hand, OverridesDefaultStyle = true, FocusVisualStyle = FxInk.Ring(), Template = FxInk.Button() };
                    AutomationProperties.SetName(b, (knob.Name ?? "Положение") + ": " + mark);
                    b.Click += delegate { Choose(at); };
                    buttons[i] = b;
                    flow.Children.Add(b);
                }
                pile.Children.Add(flow);
            }

            valueText = new TextBlock { Foreground = FxInk.Hot, FontSize = 12, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 0), Cursor = Cursors.IBeam, Focusable = true, FocusVisualStyle = FxInk.Ring() };
            AutomationProperties.SetName(valueText, (knob.Name ?? "Ручка") + ", ввод значения");
            valueText.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                valueText.Focus();
                if (e.ClickCount >= 2)
                {
                    if (later != null) later.Stop();
                    Choose(knob.Usual);
                    e.Handled = true;
                }
            };
            valueText.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 1) { Arm(); e.Handled = true; }
            };
            valueText.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { Open(); e.Handled = true; }
            };
            valueText.GotKeyboardFocus += delegate { valueText.TextDecorations = TextDecorations.Underline; };
            valueText.LostKeyboardFocus += delegate { valueText.TextDecorations = null; };
            valueText.Visibility = Visibility.Collapsed; // выбранное и так видно на кнопках
            pile.Children.Add(valueText);
            Child = pile;
            Show(cur);
            PreviewKeyDown += OnKey;
        }

        public void Read(double v)
        {
            if (edit != null) edit.Finish(false, false);
            Show((int)knob.Fit(v));
        }

        public void Stop()
        {
            dead = true;
            if (later != null) later.Stop();
            if (edit != null) edit.Finish(false, false);
        }

        void OnCombo(object sender, SelectionChangedEventArgs e)
        {
            if (mute || combo.SelectedIndex < 0) return;
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                mute = true;
                combo.SelectedIndex = index;
                mute = false;
                return;
            }
            Choose(combo.SelectedIndex);
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (edit != null) return;
            if (combo != null && combo.IsDropDownOpen) return;
            if (e.Key == Key.Enter) return;
            if (e.Key == Key.Up || e.Key == Key.Right) { Choose(index + 1); e.Handled = true; }
            else if (e.Key == Key.Down || e.Key == Key.Left) { Choose(index - 1); e.Handled = true; }
            else if (e.Key == Key.Home) { Choose(knob.Min); e.Handled = true; }
            else if (e.Key == Key.End) { Choose(knob.Max); e.Handled = true; }
        }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            base.OnPreviewMouseWheel(e);
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) return;
            if (edit != null) { e.Handled = true; return; }
            if (combo != null && combo.IsDropDownOpen) return;
            int n = e.Delta / 120;
            if (n == 0) n = e.Delta > 0 ? 1 : -1;
            Choose(index + n);
            e.Handled = true;
        }

        void Choose(double raw)
        {
            int i = (int)knob.Fit(raw);
            if (i == index) return;
            Show(i);
            if (buttons != null && i >= 0 && i < buttons.Length)
            {
                for (int b = 0; b < buttons.Length; b++)
                    if (buttons[b].IsKeyboardFocused) { buttons[i].Focus(); break; }
            }
            if (on != null) on(i);
        }

        void Show(int i)
        {
            index = i;
            mute = true;
            string say = knob.Marks.Length == 0 ? i.ToString(CultureInfo.GetCultureInfo("ru-RU")) : knob.Say(i);
            valueText.Text = say;
            if (combo != null && combo.SelectedIndex != i) combo.SelectedIndex = i;
            if (buttons != null)
            {
                for (int b = 0; b < buttons.Length; b++)
                {
                    bool onb = b == i;
                    buttons[b].Background = onb ? FxInk.On : FxInk.Panel;
                    buttons[b].BorderBrush = FxInk.Edge;
                    buttons[b].BorderThickness = new Thickness(1);
                    buttons[b].Foreground = Brushes.White;
                }
            }
            mute = false;
            AutomationProperties.SetName(this, (knob.Name ?? "Ручка") + ", " + say);
        }

        void Arm()
        {
            if (dead) return;
            if (later == null)
            {
                later = new DispatcherTimer();
                later.Interval = TimeSpan.FromMilliseconds(FxClick.Ms());
                later.Tick += delegate { later.Stop(); Open(); };
            }
            later.Stop();
            later.Start();
        }

        void Open()
        {
            if (dead || edit != null) return;
            edit = new FxValueBox(valueText, valueText, 0, 0, valueText.Text, knob.Name ?? "Значение", Try, true);
        }

        bool Try(string text)
        {
            double v;
            if (!FxRead.Try(knob, text, out v)) return false;
            Choose(v);
            return true;
        }
    }

    class FxValueBox
    {
        readonly FrameworkElement back;
        readonly Func<string, bool> done;
        Popup pop;
        TextBox box;
        bool shut;

        public FxValueBox(FrameworkElement back, UIElement place, double x, double y, string text, string name, Func<string, bool> done, bool under)
        {
            this.back = back;
            this.done = done;
            box = new TextBox();
            box.Text = text ?? "";
            box.Width = 88;
            box.FontSize = 13;
            box.Foreground = Brushes.White;
            box.Background = FxInk.Field;
            box.BorderBrush = FxInk.Hot;
            box.BorderThickness = new Thickness(1);
            box.CaretBrush = Brushes.White;
            box.SelectionBrush = FxInk.On;
            box.Padding = new Thickness(4, 2, 4, 2);
            box.TextAlignment = TextAlignment.Center;
            box.FocusVisualStyle = FxInk.Ring();
            box.MaxLength = 80;
            SpellCheck.SetIsEnabled(box, false);
            AutomationProperties.SetName(box, name ?? "Значение");
            box.PreviewKeyDown += OnKey;
            box.LostKeyboardFocus += OnLost;
            pop = new Popup();
            pop.PlacementTarget = place;
            pop.Placement = under ? PlacementMode.Bottom : PlacementMode.Relative;
            pop.HorizontalOffset = x;
            pop.VerticalOffset = y;
            pop.StaysOpen = true;
            pop.AllowsTransparency = true;
            pop.Child = box;
            pop.IsOpen = true;
            box.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(FocusBox));
        }

        public FxValueBox(FrameworkElement back, UIElement place, double x, double y, string text, string name, Func<string, bool> done)
            : this(back, place, x, y, text, name, done, false) { }

        void FocusBox()
        {
            if (box == null) return;
            box.Focus();
            box.SelectAll();
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; Finish(true, true); }
            else if (e.Key == Key.Escape) { e.Handled = true; Finish(false, true); }
        }

        void OnLost(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (!shut) Finish(true, false);
        }

        public void Finish(bool save, bool focusBack)
        {
            if (shut) return;
            string text = box != null ? box.Text : "";
            if (save && done != null)
            {
                shut = true;
                bool ok = done(text);
                if (!ok)
                {
                    shut = false;
                    if (focusBack && box != null) { box.Focus(); box.SelectAll(); }
                    else Close(false);
                    return;
                }
            }
            else shut = true;
            Close(focusBack);
        }

        void Close(bool focusBack)
        {
            shut = true;
            var b = box;
            var p = pop;
            box = null;
            pop = null;
            if (b != null)
            {
                b.PreviewKeyDown -= OnKey;
                b.LostKeyboardFocus -= OnLost;
            }
            if (p != null)
            {
                p.IsOpen = false;
                p.Child = null;
            }
            if (focusBack && back != null) back.Focus();
        }
    }

    class FxRead
    {
        public static bool Try(FxKnob knob, string text, out double v)
        {
            v = knob.Usual;
            if (text == null) return false;
            string t = text.Trim();
            if (t.Length == 0) return false;
            if (knob.Marks != null)
            {
                for (int i = 0; i < knob.Marks.Length; i++)
                    if (string.Equals(knob.Marks[i], t, StringComparison.CurrentCultureIgnoreCase)) { v = i; return true; }
            }
            if (knob.Unit != null && knob.Unit.Length > 0 && t.EndsWith(knob.Unit, StringComparison.CurrentCultureIgnoreCase))
                t = t.Substring(0, t.Length - knob.Unit.Length).Trim();
            t = t.Replace(" ", "");
            double n;
            string comma = t.IndexOf(',') < 0 ? t.Replace('.', ',') : t;
            if (double.TryParse(comma, NumberStyles.Float, CultureInfo.GetCultureInfo("ru-RU"), out n)) { v = n; return true; }
            if (double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n)) { v = n; return true; }
            return false;
        }
    }

    class FxInk
    {
        public static Brush Hot, Track, Disc, Muted, Panel, Edge, On, Field, Focus;
        static ControlTemplate button;
        static Style ring;

        public static void Need()
        {
            if (Hot != null) return;
            Hot = new SolidColorBrush(Hue.Rgb(0, 214, 206));
            Track = new SolidColorBrush(Hue.Rgb(46, 68, 80));
            Disc = new SolidColorBrush(Hue.Rgb(10, 18, 26));
            Muted = new SolidColorBrush(Hue.Rgb(176, 196, 204));
            Panel = new SolidColorBrush(Hue.Rgb(16, 34, 42));
            Edge = Brushes.Transparent; // окна программы без контуров
            On = new SolidColorBrush(Hue.Rgb(0, 108, 106));
            Field = new SolidColorBrush(Hue.Rgb(8, 20, 28));
            Focus = new SolidColorBrush(Hue.Rgb(160, 255, 244));
        }

        public static ControlTemplate Button()
        {
            if (button != null) return button;
            Need();
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            bd.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, false);
            bd.AppendChild(cp);
            var t = new ControlTemplate(typeof(Button));
            t.VisualTree = bd;
            var over = new Trigger();
            over.Property = UIElement.IsMouseOverProperty;
            over.Value = true;
            over.Setters.Add(new Setter(Border.BorderBrushProperty, Focus, "bd"));
            var press = new Trigger();
            press.Property = ButtonBase.IsPressedProperty;
            press.Value = true;
            press.Setters.Add(new Setter(Border.BackgroundProperty, On, "bd"));
            var focus = new Trigger();
            focus.Property = UIElement.IsKeyboardFocusedProperty;
            focus.Value = true;
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Focus, "bd"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "bd"));
            t.Triggers.Add(over);
            t.Triggers.Add(press);
            t.Triggers.Add(focus);
            button = t;
            return button;
        }

        public static Style Ring()
        {
            if (ring != null) return ring;
            Need();
            var rect = new FrameworkElementFactory(typeof(Rectangle));
            rect.SetValue(Shape.StrokeProperty, Focus);
            rect.SetValue(Shape.StrokeThicknessProperty, 1.5);
            rect.SetValue(Rectangle.RadiusXProperty, 3.0);
            rect.SetValue(Rectangle.RadiusYProperty, 3.0);
            rect.SetValue(FrameworkElement.MarginProperty, new Thickness(-2));
            var dash = new DoubleCollection();
            dash.Add(2);
            dash.Add(2);
            dash.Freeze();
            rect.SetValue(Shape.StrokeDashArrayProperty, dash);
            var ct = new ControlTemplate();
            ct.VisualTree = rect;
            ring = new Style();
            ring.Setters.Add(new Setter(Control.TemplateProperty, ct));
            return ring;
        }
    }

    class FxClick
    {
        [DllImport("user32.dll")]
        static extern uint GetDoubleClickTime();
        public static int Ms()
        {
            uint ms = GetDoubleClickTime();
            if (ms < 100 || ms > 2000) return 500;
            return (int)ms;
        }
    }
}
