// Окно «VST»: плагины дорожки по порядку, звук идёт сверху вниз.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NeoRing
{
    class ChainWindow : NeoWindow
    {
        static Brush dim;
        static Brush bad;
        static Brush cardBg;
        static StreamGeometry arrowGeo;

        static Brush Dim
        {
            get
            {
                if (dim == null)
                {
                    var b = new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8));
                    if (b.CanFreeze) b.Freeze();
                    dim = b;
                }
                return dim;
            }
        }

        static Brush Bad
        {
            get
            {
                if (bad == null)
                {
                    var b = new SolidColorBrush(Hue.Rgb(0xF0, 0x8A, 0x8A));
                    if (b.CanFreeze) b.Freeze();
                    bad = b;
                }
                return bad;
            }
        }

        static Brush CardBg
        {
            get
            {
                if (cardBg == null)
                {
                    var b = new SolidColorBrush(Hue.Argb(0x30, 0x5F, 0xA8, 0xC8));
                    if (b.CanFreeze) b.Freeze();
                    cardBg = b;
                }
                return cardBg;
            }
        }

        static StreamGeometry ArrowGeo()
        {
            if (arrowGeo != null) return arrowGeo;
            var geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(8, 1), false, false);
                ctx.LineTo(new Point(8, 9), true, true);
                ctx.BeginFigure(new Point(4.2, 6.2), false, false);
                ctx.LineTo(new Point(8, 11), true, true);
                ctx.LineTo(new Point(11.8, 6.2), true, true);
            }
            geo.Freeze();
            arrowGeo = geo;
            return geo;
        }

        static TextBlock Word(string s)
        {
            return new TextBlock { Text = s, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
        }

        public readonly Track T;
        readonly Action add;
        readonly Action<Plug> show;
        readonly Action<Plug> again;
        readonly Action changed;

        readonly ScrollViewer scroll;
        readonly StackPanel chain;
        readonly TextBlock trackLine;
        readonly TextBlock emptyLine;
        readonly TextBlock say;
        readonly Button addBtn;
        readonly Button tune;
        TuneWindow words;

        readonly List<Row> slots = new List<Row>();
        readonly List<Bit> gaps = new List<Bit>();
        readonly List<Memo> memo = new List<Memo>();
        string memoTrack = "";

        bool built;
        bool building;
        bool dragging;
        bool armed;
        bool inFinish;
        bool defer;
        bool gone;
        int dragIndex = -1;
        int insertAt = -1;
        Plug dragPlug;
        Plug dragPred;
        Plug dragSucc;
        FrameworkElement dragGrip;
        double startX;
        double startY;
        Plug wantFocus;

        public ChainWindow(Track t, Action add, Action<Plug> show, Action<Plug> again, Action changed)
            : base("VST · " + t.Name, true)
        {
            T = t;
            this.add = add;
            this.show = show;
            this.again = again;
            this.changed = changed;
            Width = 440;
            Height = 520;
            MinWidth = 340;
            MinHeight = 320;

            chain = new StackPanel();
            var track = new TextBlock { FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            trackLine = Plate(track);
            trackLine.Foreground = Dim;
            emptyLine = Word("Плагинов пока нет. Добавьте первый, звук пойдёт через него");
            var next = new TextBlock { Text = "Дальше: обработка звука и громкость", FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 2) };
            next = Plate(next);
            next.Foreground = Dim;
            var root = new StackPanel();
            root.Children.Add(trackLine);
            root.Children.Add(emptyLine);
            root.Children.Add(chain);
            root.Children.Add(next);

            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = root, Focusable = false };
            addBtn = new Button { Content = "+ Добавить плагин", Height = 34, Margin = new Thickness(0, 10, 0, 6), HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(addBtn, "Добавить плагин");
            ToolTipService.SetShowOnDisabled(addBtn, true);
            addBtn.Click += delegate { OnAdd(); };
            var status = new TextBlock { FontSize = 13, Foreground = Dim, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left };
            say = Plate(status);
            say.Foreground = Dim;

            var body = new DockPanel();
            DockPanel.SetDock(say, Dock.Bottom);
            body.Children.Add(say);
            tune = new Button { Content = "Настроить словами", Height = 34, Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Stretch, ToolTip = "Опишите звук, а ИИ покрутит ручки плагинов" };
            AutomationProperties.SetName(tune, "Настроить словами");
            tune.Click += delegate { Words(); };
            DockPanel.SetDock(tune, Dock.Bottom);
            body.Children.Add(tune);
            DockPanel.SetDock(addBtn, Dock.Bottom);
            body.Children.Add(addBtn);
            body.Children.Add(scroll);
            Body = body;

            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key != Key.Escape) return;
                if (!dragging && !armed) return;
                Finish(false);
                e.Handled = true;
            };
            Again();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            gone = true;
            if (dragging || armed) Finish(false);
            base.OnClosing(e);
        }

        public void Again()
        {
            if (gone) return;
            if (dragging)
            {
                defer = true;
                return;
            }
            if (built && !defer && Same()) return;
            defer = false;
            Build();
        }

        void Build()
        {
            if (building || chain == null) return;
            building = true;
            try
            {
                Plug keep = wantFocus;
                wantFocus = null;
                if (keep == null) keep = FocusedPlug();
                double offset = scroll == null ? 0 : scroll.VerticalOffset;
                chain.Children.Clear();
                slots.Clear();
                gaps.Clear();
                memo.Clear();
                Plug[] all = Live();
                int shown = 0;
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++) if (all[i] != null) shown++;
                    int index = 0;
                    for (int i = 0; i < all.Length; i++)
                    {
                        Plug p = all[i];
                        if (p == null) continue;
                        AddCard(p, index, shown);
                        index++;
                        if (index < shown) AddGap();
                    }
                }
                string track = T == null || T.Name == null ? "" : T.Name;
                memoTrack = track;
                PutChrome(shown, track);
                built = true;
                if (scroll != null) scroll.ScrollToVerticalOffset(offset);
                if (keep != null) QueueFocus(keep);
            }
            finally
            {
                building = false;
            }
        }

        void PutChrome(int n, string track)
        {
            string cap = "Дорожка «" + track + "»";
            trackLine.Text = cap;
            trackLine.Foreground = Dim;
            AutomationProperties.SetName(trackLine, cap);
            string sayText;
            if (n <= 0) sayText = "Цепочка пуста";
            else if (n >= 12) sayText = "Добавить больше нельзя";
            else sayText = "Звук идёт сверху вниз";
            say.Text = sayText;
            say.Foreground = Dim;
            AutomationProperties.SetName(say, sayText);
            tune.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            bool room = n < 12;
            addBtn.IsEnabled = room;
            addBtn.ToolTip = room ? "Новый плагин встанет в конец цепочки" : "Не больше 12 плагинов";
            emptyLine.Visibility = n <= 0 ? Visibility.Visible : Visibility.Collapsed;
            chain.Visibility = n <= 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        void AddCard(Plug plug, int index, int count)
        {
            string name = PlugName(plug);
            string status;
            Brush statusBrush;
            bool off;
            Describe(plug, out status, out statusBrush, out off);

            var move = new TranslateTransform();
            var card = new Border();
            card.CornerRadius = new CornerRadius(14);
            card.Background = CardBg;
            card.Padding = new Thickness(10, 8, 8, 8);
            card.RenderTransform = move;
            card.Focusable = true;
            card.Cursor = Cursors.Hand;
            card.Opacity = off ? 0.55 : 1;
            card.SnapsToDevicePixels = true;
            AutomationProperties.SetName(card, (index + 1).ToString() + ". " + name + ", " + Low(status));

            var num = new TextBlock();
            num.Text = (index + 1).ToString();
            num.FontSize = 14;
            num.Foreground = Brushes.White;
            num.Width = 22;
            num.TextAlignment = TextAlignment.Center;
            num.VerticalAlignment = VerticalAlignment.Center;

            Border grip = MakeGrip();
            AutomationProperties.SetName(grip, "Перетащить: " + name);

            var title = new TextBlock();
            title.Text = name;
            title.FontSize = 15;
            title.Foreground = Brushes.White;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.TextWrapping = TextWrapping.NoWrap;
            title.ToolTip = name;

            var sub = new TextBlock();
            sub.Text = status;
            sub.FontSize = 12;
            sub.Foreground = statusBrush;
            sub.TextWrapping = TextWrapping.Wrap;
            sub.Margin = new Thickness(0, 2, 0, 0);
            string err = plug.Error;
            if (!string.IsNullOrEmpty(err)) sub.ToolTip = status + "\n" + err;
            else sub.ToolTip = status;

            var mid = new StackPanel();
            mid.Margin = new Thickness(8, 0, 8, 0);
            mid.VerticalAlignment = VerticalAlignment.Center;
            mid.Children.Add(title);
            mid.Children.Add(sub);

            var box = new CheckBox();
            box.IsChecked = !off;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Margin = new Thickness(0, 0, 6, 0);
            box.ToolTip = "Включён";
            AutomationProperties.SetName(box, "Включён: " + name);

            var more = new Button();
            more.Content = "⋯";
            more.Width = 36;
            more.Height = 32;
            more.Padding = new Thickness(0);
            more.FontSize = 16;
            more.VerticalAlignment = VerticalAlignment.Center;
            more.ToolTip = "Действия";
            AutomationProperties.SetName(more, "Действия: " + name);
            ContextMenu menu = BuildMenu(plug, index, count);
            more.Click += delegate { OpenMenu(more, menu); };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(num, 0);
            Grid.SetColumn(grip, 1);
            Grid.SetColumn(mid, 2);
            Grid.SetColumn(box, 3);
            Grid.SetColumn(more, 4);
            grid.Children.Add(num);
            grid.Children.Add(grip);
            grid.Children.Add(mid);
            grid.Children.Add(box);
            grid.Children.Add(more);
            card.Child = grid;
            chain.Children.Add(card);

            var row = new Row();
            row.Plug = plug;
            row.Card = card;
            row.Shift = move;
            row.Sub = sub;
            row.Box = box;
            row.Grip = grip;
            slots.Add(row);

            var mem = new Memo();
            mem.Plug = plug;
            mem.Name = name;
            mem.Error = err;
            mem.Off = off;
            mem.Ready = plug.Ready;
            memo.Add(mem);

            box.Checked += delegate { SetOff(plug, false); };
            box.Unchecked += delegate { SetOff(plug, true); };

            bool press = false;
            Point pressAt = new Point();
            card.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (Inside(grip, e.OriginalSource) || Inside(box, e.OriginalSource) || Inside(more, e.OriginalSource))
                {
                    press = false;
                    return;
                }
                press = true;
                pressAt = e.GetPosition(card);
                try { card.Focus(); }
                catch (Exception) { }
            };
            card.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (!press) return;
                press = false;
                if (dragging || armed) return;
                Point up = e.GetPosition(card);
                double dx = up.X - pressAt.X;
                double dy = up.Y - pressAt.Y;
                if (dx * dx + dy * dy > 36) return;
                Open(plug);
                e.Handled = true;
            };
            card.PreviewKeyDown += delegate(object sender, KeyEventArgs e) { OnCardKey(plug, e); };

            grip.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Left) return;
                e.Handled = true;
                try { card.Focus(); }
                catch (Exception) { }
                Arm(row, grip, e);
            };
            grip.MouseMove += delegate(object sender, MouseEventArgs e) { OnGripMove(row, e); };
            grip.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Left) return;
                e.Handled = true;
                OnGripUp(row);
            };
            grip.LostMouseCapture += delegate(object sender, MouseEventArgs e) { OnGripLost(row); };
            grip.MouseWheel += delegate(object sender, MouseWheelEventArgs e) { OnGripWheel(e); };
        }

        void AddGap()
        {
            var move = new TranslateTransform();
            FrameworkElement view = MakeArrow();
            view.RenderTransform = move;
            view.IsHitTestVisible = false;
            chain.Children.Add(view);
            var bit = new Bit();
            bit.View = view;
            bit.Shift = move;
            gaps.Add(bit);
        }

        static Border MakeGrip()
        {
            var dots = new Canvas { Width = 9, Height = 14, IsHitTestVisible = false };
            Brush fill = Dim;
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    var dot = new Ellipse { Width = 3, Height = 3, Fill = fill, IsHitTestVisible = false };
                    Canvas.SetLeft(dot, c * 6);
                    Canvas.SetTop(dot, r * 5);
                    dots.Children.Add(dot);
                }
            }
            var grip = new Border();
            grip.Child = dots;
            grip.Background = Brushes.Transparent;
            grip.Cursor = Cursors.SizeAll;
            grip.Padding = new Thickness(4, 6, 6, 6);
            grip.VerticalAlignment = VerticalAlignment.Center;
            grip.Focusable = false;
            grip.ToolTip = "Перетащите вверх или вниз";
            return grip;
        }

        static FrameworkElement MakeArrow()
        {
            var path = new Path();
            path.Data = ArrowGeo();
            path.Stroke = NeoWindow.Cyan;
            path.StrokeThickness = 1.5;
            path.StrokeStartLineCap = PenLineCap.Round;
            path.StrokeEndLineCap = PenLineCap.Round;
            path.StrokeLineJoin = PenLineJoin.Round;
            path.Fill = Brushes.Transparent;
            path.Opacity = 0.5;
            path.HorizontalAlignment = HorizontalAlignment.Center;
            path.VerticalAlignment = VerticalAlignment.Center;
            path.Stretch = Stretch.None;
            path.SnapsToDevicePixels = true;
            path.IsHitTestVisible = false;
            var box = new Grid { Height = 18, IsHitTestVisible = false };
            box.Children.Add(path);
            return box;
        }

        ContextMenu BuildMenu(Plug plug, int index, int count)
        {
            var menu = new ContextMenu();
            if (plug.Error == null)
            {
                var open = new MenuItem { Header = "Открыть окно плагина" };
                AutomationProperties.SetName(open, "Открыть окно плагина");
                open.Click += delegate { Open(plug); };
                menu.Items.Add(open);
            }
            else
            {
                var run = new MenuItem { Header = "Запустить снова" };
                AutomationProperties.SetName(run, "Запустить снова");
                run.Click += delegate { Restart(plug); };
                menu.Items.Add(run);
            }
            var up = new MenuItem { Header = "Выше", IsEnabled = index > 0 };
            AutomationProperties.SetName(up, "Выше");
            up.Click += delegate { Shift(plug, -1); };
            menu.Items.Add(up);
            var down = new MenuItem { Header = "Ниже", IsEnabled = index < count - 1 };
            AutomationProperties.SetName(down, "Ниже");
            down.Click += delegate { Shift(plug, 1); };
            menu.Items.Add(down);
            var del = new MenuItem { Header = "Убрать" };
            AutomationProperties.SetName(del, "Убрать");
            del.Click += delegate { RemovePlug(plug); };
            menu.Items.Add(del);
            return menu;
        }

        void OpenMenu(Button more, ContextMenu menu)
        {
            if (gone || dragging || more == null || menu == null) return;
            menu.PlacementTarget = more;
            menu.Placement = PlacementMode.Bottom;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (gone) return;
                try
                {
                    menu.PlacementTarget = more;
                    menu.IsOpen = true;
                }
                catch (Exception) { }
            }));
        }

        void OnCardKey(Plug plug, KeyEventArgs e)
        {
            if (gone || e == null) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                if (dragging || armed)
                {
                    Finish(false);
                    e.Handled = true;
                }
                return;
            }
            if (dragging) return;
            if (key == Key.Delete)
            {
                RemovePlug(plug);
                e.Handled = true;
                return;
            }
            if (key == Key.Enter)
            {
                Open(plug);
                e.Handled = true;
                return;
            }
            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0 || e.Key == Key.System;
            if (!alt) return;
            if (key == Key.Up)
            {
                Shift(plug, -1);
                e.Handled = true;
            }
            else if (key == Key.Down)
            {
                Shift(plug, 1);
                e.Handled = true;
            }
        }

        void Words()
        {
            if (words != null) { words.Activate(); return; }
            words = new TuneWindow(T, delegate { if (changed != null) changed(); }) { Owner = this };
            words.Closed += delegate { words = null; };
            words.Show();
        }

        void OnAdd()
        {
            if (gone || add == null) return;
            if (Count(Live()) >= 12) return;
            add();
        }

        void Open(Plug plug)
        {
            if (gone || plug == null || show == null) return;
            show(plug);
        }

        void Restart(Plug plug)
        {
            if (gone || plug == null || again == null) return;
            again(plug);
        }

        void SetOff(Plug plug, bool off)
        {
            if (gone || plug == null || plug.Row == null) return;
            if (plug.Row.Off == off) return;
            plug.Row.Off = off;
            string status;
            Brush brush;
            bool nowOff;
            Describe(plug, out status, out brush, out nowOff);
            for (int i = 0; i < slots.Count; i++)
            {
                if (!ReferenceEquals(slots[i].Plug, plug)) continue;
                slots[i].Card.Opacity = nowOff ? 0.55 : 1;
                slots[i].Sub.Text = status;
                slots[i].Sub.Foreground = brush;
                string err = plug.Error;
                if (!string.IsNullOrEmpty(err)) slots[i].Sub.ToolTip = status + "\n" + err;
                else slots[i].Sub.ToolTip = status;
                AutomationProperties.SetName(slots[i].Card, (i + 1).ToString() + ". " + PlugName(plug) + ", " + Low(status));
                if (slots[i].Box != null) AutomationProperties.SetName(slots[i].Box, "Включён: " + PlugName(plug));
                break;
            }
            for (int i = 0; i < memo.Count; i++)
            {
                if (!ReferenceEquals(memo[i].Plug, plug)) continue;
                memo[i].Off = off;
                break;
            }
            try
            {
                if (changed != null) changed();
            }
            finally
            {
                Again();
            }
        }

        void Shift(Plug plug, int dir)
        {
            if (dragging || gone || plug == null || T == null || T.Fx == null) return;
            Plug[] fresh = T.Fx.All;
            if (fresh == null || fresh.Length < 2) return;
            int i = IndexOf(fresh, plug);
            if (i < 0)
            {
                Again();
                return;
            }
            int j = i + dir;
            while (j >= 0 && j < fresh.Length && fresh[j] == null) j += dir;
            if (j < 0 || j >= fresh.Length) return;
            if (ReferenceEquals(fresh[i], fresh[j])) return;
            Plug[] copy = new Plug[fresh.Length];
            for (int k = 0; k < fresh.Length; k++) copy[k] = fresh[k];
            Plug tmp = copy[i];
            copy[i] = copy[j];
            copy[j] = tmp;
            wantFocus = plug;
            T.Fx.All = copy;
            try
            {
                if (changed != null) changed();
            }
            finally
            {
                Again();
            }
        }

        void RemovePlug(Plug plug)
        {
            if (dragging || gone || plug == null || T == null || T.Fx == null) return;
            Plug[] fresh = T.Fx.All;
            if (fresh == null) return;
            int i = IndexOf(fresh, plug);
            if (i < 0)
            {
                Again();
                return;
            }
            Plug[] copy = new Plug[fresh.Length - 1];
            int w = 0;
            for (int k = 0; k < fresh.Length; k++) if (k != i) copy[w++] = fresh[k];
            Plug focus = null;
            for (int k = i; k < copy.Length; k++) if (copy[k] != null) { focus = copy[k]; break; }
            if (focus == null)
            {
                for (int k = Math.Min(i - 1, copy.Length - 1); k >= 0; k--) if (copy[k] != null) { focus = copy[k]; break; }
            }
            wantFocus = focus;
            T.Fx.All = copy;
            try
            {
                if (changed != null) changed();
            }
            finally
            {
                Again();
            }
        }

        void Arm(Row row, FrameworkElement grip, MouseButtonEventArgs e)
        {
            if (dragging || gone || row == null || grip == null) return;
            if (!grip.CaptureMouse()) return;
            armed = true;
            dragGrip = grip;
            dragPlug = row.Plug;
            dragIndex = IndexOfSlot(row);
            Point p = e.GetPosition(chain);
            startX = p.X;
            startY = p.Y;
            insertAt = dragIndex;
        }

        void OnGripMove(Row row, MouseEventArgs e)
        {
            if (gone || row == null || e == null) return;
            if (!armed && !dragging) return;
            if (!ReferenceEquals(dragPlug, row.Plug)) return;
            if (e.LeftButton != MouseButtonState.Pressed) return;
            Point p = e.GetPosition(chain);
            double dx = p.X - startX;
            double dy = p.Y - startY;
            if (!dragging)
            {
                if (dx * dx + dy * dy < 16) return;
                if (!BeginDrag())
                {
                    Disarm();
                    return;
                }
            }
            Follow(dy);
            MoveGap(p.Y);
        }

        void OnGripUp(Row row)
        {
            if (row != null && dragPlug != null && !ReferenceEquals(row.Plug, dragPlug)) return;
            if (dragging) Finish(true);
            else Disarm();
        }

        void OnGripLost(Row row)
        {
            if (inFinish) return;
            if (dragGrip != null && row != null && !ReferenceEquals(dragGrip, row.Grip)) return;
            if (dragging) Finish(false);
            else if (armed) Disarm();
        }

        void OnGripWheel(MouseWheelEventArgs e)
        {
            if (!dragging || scroll == null || e == null) return;
            double next = scroll.VerticalOffset - (e.Delta * 0.4);
            if (next < 0) next = 0;
            scroll.ScrollToVerticalOffset(next);
            scroll.UpdateLayout();
            e.Handled = true;
            Point p = Mouse.GetPosition(chain);
            Follow(p.Y - startY);
            MoveGap(p.Y);
        }

        bool BeginDrag()
        {
            if (dragIndex < 0 || dragIndex >= slots.Count) return false;
            if (chain != null) chain.UpdateLayout();
            MeasureHomes();
            dragging = true;
            insertAt = dragIndex;
            Panel.SetZIndex(slots[dragIndex].Card, 40);
            slots[dragIndex].Card.Background = new SolidColorBrush(Hue.Rgb(0x1C, 0x3A, 0x48)); // непрозрачная, пока её несут
            RememberNeighbors();
            return true;
        }

        void MeasureHomes()
        {
            double y = 0;
            int g = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                Row s = slots[i];
                s.Home = y;
                double h = s.Card.ActualHeight;
                if (h < 1) h = s.Card.DesiredSize.Height;
                if (h < 1) h = 56;
                s.Size = h;
                y += h;
                if (i < slots.Count - 1 && g < gaps.Count)
                {
                    Bit b = gaps[g];
                    g++;
                    b.Home = y;
                    double gh = b.View.ActualHeight;
                    if (gh < 1) gh = 18;
                    b.Size = gh;
                    y += gh;
                }
            }
        }

        void Follow(double dy)
        {
            if (dragIndex < 0 || dragIndex >= slots.Count) return;
            TranslateTransform t = slots[dragIndex].Shift;
            if (t == null) return;
            t.BeginAnimation(TranslateTransform.YProperty, null);
            t.Y = dy;
        }

        void MoveGap(double pointerY)
        {
            int insert = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (i == dragIndex) continue;
                double mid = slots[i].Home + (slots[i].Size * 0.5);
                if (pointerY > mid) insert++;
            }
            if (insert == insertAt) return;
            insertAt = insert;
            RememberNeighbors();
            ApplyGoals();
        }

        void RememberNeighbors()
        {
            dragPred = null;
            dragSucc = null;
            int seen = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (i == dragIndex) continue;
                if (seen == insertAt - 1) dragPred = slots[i].Plug;
                if (seen == insertAt) dragSucc = slots[i].Plug;
                seen++;
            }
        }

        void ApplyGoals()
        {
            var others = new List<int>();
            for (int i = 0; i < slots.Count; i++) if (i != dragIndex) others.Add(i);
            var order = new List<int>();
            for (int i = 0; i <= others.Count; i++)
            {
                if (i == insertAt) order.Add(dragIndex);
                if (i < others.Count) order.Add(others[i]);
            }
            double y = 0;
            for (int i = 0; i < order.Count; i++)
            {
                Row s = slots[order[i]];
                s.Goal = y - s.Home;
                y += s.Size;
                if (i < order.Count - 1 && i < gaps.Count)
                {
                    Bit b = gaps[i];
                    b.Goal = y - b.Home;
                    y += b.Size;
                }
            }
            for (int i = 0; i < slots.Count; i++)
            {
                if (i == dragIndex) continue;
                Slide(slots[i].Shift, slots[i].Sent, slots[i].Goal);
                slots[i].Sent = slots[i].Goal;
            }
            for (int i = 0; i < gaps.Count; i++)
            {
                Slide(gaps[i].Shift, gaps[i].Sent, gaps[i].Goal);
                gaps[i].Sent = gaps[i].Goal;
            }
        }

        static void Slide(TranslateTransform t, double sent, double goal)
        {
            if (t == null) return;
            if (Math.Abs(sent - goal) < 0.4) return;
            double from = t.Y;
            if (double.IsNaN(from) || double.IsInfinity(from)) from = 0;
            var a = new DoubleAnimation();
            a.From = from;
            a.To = goal;
            a.Duration = new Duration(TimeSpan.FromMilliseconds(140));
            a.FillBehavior = FillBehavior.HoldEnd;
            var ease = new QuadraticEase();
            ease.EasingMode = EasingMode.EaseOut;
            a.EasingFunction = ease;
            t.BeginAnimation(TranslateTransform.YProperty, a);
        }

        void Finish(bool commit)
        {
            if (inFinish) return;
            if (!dragging && !armed) return;
            inFinish = true;
            try
            {
                bool wasDrag = dragging;
                dragging = false;
                armed = false;
                FrameworkElement grip = dragGrip;
                dragGrip = null;
                if (grip != null && grip.IsMouseCaptured)
                {
                    try { grip.ReleaseMouseCapture(); }
                    catch (Exception) { }
                }
                Plug movedPlug = dragPlug;
                bool moved = false;
                if (commit && wasDrag && !gone) moved = TryApply();
                dragPlug = null;
                dragIndex = -1;
                dragPred = null;
                dragSucc = null;
                insertAt = -1;
                if (moved) wantFocus = movedPlug;
                try
                {
                    if (moved && !gone && changed != null) changed();
                }
                finally
                {
                    if (!gone && (defer || !Same())) Again();
                    else if (wasDrag) ResetMotion();
                }
            }
            finally
            {
                inFinish = false;
            }
        }

        void Disarm()
        {
            armed = false;
            FrameworkElement grip = dragGrip;
            dragGrip = null;
            dragPlug = null;
            dragIndex = -1;
            insertAt = -1;
            if (grip != null && grip.IsMouseCaptured)
            {
                try { grip.ReleaseMouseCapture(); }
                catch (Exception) { }
            }
        }

        bool TryApply()
        {
            if (T == null || T.Fx == null || dragPlug == null) return false;
            Plug[] fresh = T.Fx.All;
            if (fresh == null) return false;
            var list = new List<Plug>();
            bool found = false;
            for (int i = 0; i < fresh.Length; i++)
            {
                Plug p = fresh[i];
                if (!found && ReferenceEquals(p, dragPlug))
                {
                    found = true;
                    continue;
                }
                list.Add(p);
            }
            if (!found) return false;
            int at;
            if (dragSucc != null)
            {
                int si = IndexOf(list, dragSucc);
                if (si >= 0) at = si;
                else at = AfterPred(list);
            }
            else if (dragPred != null) at = AfterPred(list);
            else at = Clamp(insertAt, list.Count);
            if (at < 0) at = 0;
            if (at > list.Count) at = list.Count;
            list.Insert(at, dragPlug);
            if (list.Count == fresh.Length)
            {
                bool same = true;
                for (int i = 0; i < fresh.Length; i++)
                {
                    if (!ReferenceEquals(list[i], fresh[i]))
                    {
                        same = false;
                        break;
                    }
                }
                if (same) return false;
            }
            T.Fx.All = list.ToArray();
            return true;
        }

        int AfterPred(List<Plug> list)
        {
            if (list == null) return 0;
            if (dragPred != null)
            {
                int pi = IndexOf(list, dragPred);
                if (pi >= 0) return pi + 1;
            }
            return Clamp(insertAt, list.Count);
        }

        void ResetMotion()
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Row s = slots[i];
                if (s.Shift != null)
                {
                    s.Shift.BeginAnimation(TranslateTransform.YProperty, null);
                    s.Shift.Y = 0;
                }
                s.Sent = 0;
                s.Goal = 0;
                if (s.Card != null) { Panel.SetZIndex(s.Card, 0); s.Card.Background = CardBg; }
            }
            for (int i = 0; i < gaps.Count; i++)
            {
                Bit b = gaps[i];
                if (b.Shift != null)
                {
                    b.Shift.BeginAnimation(TranslateTransform.YProperty, null);
                    b.Shift.Y = 0;
                }
                b.Sent = 0;
                b.Goal = 0;
            }
        }

        bool Same()
        {
            Plug[] all = Live();
            string track = T == null || T.Name == null ? "" : T.Name;
            if (!string.Equals(memoTrack, track, StringComparison.Ordinal)) return false;
            int m = 0;
            if (all != null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    Plug p = all[i];
                    if (p == null) continue;
                    if (m >= memo.Count) return false;
                    if (!Fit(memo[m], p)) return false;
                    m++;
                }
            }
            return m == memo.Count;
        }

        static bool Fit(Memo m, Plug p)
        {
            if (m == null || !ReferenceEquals(m.Plug, p)) return false;
            if (m.Ready != p.Ready) return false;
            if (!string.Equals(m.Error, p.Error, StringComparison.Ordinal)) return false;
            if (!string.Equals(m.Name, PlugName(p), StringComparison.Ordinal)) return false;
            bool off = p.Row != null && p.Row.Off;
            if (m.Off != off) return false;
            return true;
        }

        Plug[] Live()
        {
            if (T == null || T.Fx == null) return null;
            return T.Fx.All;
        }

        static int Count(Plug[] all)
        {
            if (all == null) return 0;
            int n = 0;
            for (int i = 0; i < all.Length; i++) if (all[i] != null) n++;
            return n;
        }

        Plug FocusedPlug()
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Border card = slots[i].Card;
                if (card != null && card.IsKeyboardFocusWithin) return slots[i].Plug;
            }
            return null;
        }

        void QueueFocus(Plug plug)
        {
            Border card = null;
            for (int i = 0; i < slots.Count; i++)
            {
                if (ReferenceEquals(slots[i].Plug, plug))
                {
                    card = slots[i].Card;
                    break;
                }
            }
            if (card == null) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (gone) return;
                try
                {
                    card.Focus();
                    card.BringIntoView();
                }
                catch (Exception) { }
            }));
        }

        int IndexOfSlot(Row row)
        {
            for (int i = 0; i < slots.Count; i++) if (ReferenceEquals(slots[i], row)) return i;
            return -1;
        }

        static int IndexOf(Plug[] all, Plug plug)
        {
            if (all == null || plug == null) return -1;
            for (int i = 0; i < all.Length; i++) if (ReferenceEquals(all[i], plug)) return i;
            return -1;
        }

        static int IndexOf(List<Plug> all, Plug plug)
        {
            if (all == null || plug == null) return -1;
            for (int i = 0; i < all.Count; i++) if (ReferenceEquals(all[i], plug)) return i;
            return -1;
        }

        static int Clamp(int v, int max)
        {
            if (v < 0) return 0;
            if (v > max) return max;
            return v;
        }

        static void Describe(Plug p, out string text, out Brush brush, out bool off)
        {
            string err = null;
            bool ready = false;
            off = false;
            if (p != null)
            {
                err = p.Error;
                ready = p.Ready;
                if (p.Row != null) off = p.Row.Off;
            }
            if (off)
            {
                text = "Выключен, звук идёт мимо";
                brush = Dim;
                return;
            }
            if (err != null)
            {
                text = "Не работает: ошибка";
                brush = Bad;
                return;
            }
            if (!ready)
            {
                text = "Запускается…";
                brush = Dim;
                return;
            }
            text = "Работает";
            brush = Dim;
        }

        static string PlugName(Plug p)
        {
            if (p != null && p.Row != null && !string.IsNullOrEmpty(p.Row.Name)) return PlugItem.Short(p.Row.Name);
            return "Плагин";
        }

        static string Low(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.ToLower(CultureInfo.CurrentCulture);
        }

        static bool Inside(DependencyObject root, object source)
        {
            if (root == null) return false;
            DependencyObject node = source as DependencyObject;
            int guard = 0;
            while (node != null && guard < 48)
            {
                guard++;
                if (ReferenceEquals(node, root)) return true;
                DependencyObject parent = null;
                if (node is Visual) parent = VisualTreeHelper.GetParent(node);
                if (parent == null) parent = LogicalTreeHelper.GetParent(node);
                if (parent == null)
                {
                    FrameworkContentElement content = node as FrameworkContentElement;
                    if (content != null) parent = content.Parent;
                }
                if (ReferenceEquals(parent, node)) return false;
                node = parent;
            }
            return false;
        }

        sealed class Memo
        {
            public Plug Plug;
            public string Name;
            public string Error;
            public bool Off;
            public bool Ready;
        }

        sealed class Bit
        {
            public FrameworkElement View;
            public TranslateTransform Shift;
            public double Home;
            public double Size;
            public double Goal;
            public double Sent;
        }

        sealed class Row
        {
            public Plug Plug;
            public Border Card;
            public TranslateTransform Shift;
            public TextBlock Sub;
            public CheckBox Box;
            public FrameworkElement Grip;
            public double Home;
            public double Size;
            public double Goal;
            public double Sent;
        }
    }
}
