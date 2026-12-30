// Начальная страница движка игр: карточки проектов и новая игра в одно нажатие. Здесь же общий рисунок «как в теннисе»: тёмный зал, бирюзовая сетка, светящиеся линии.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    // Цвета и линии стола для настольного тенниса.
    static class Neon
    {
        public static readonly Brush Table = Slope("#063038", "#09484F", "#0E686F"), Hall = Slope("#040710", "#081022", "#0A2434", "#060C16"), Pane = B(0xE6, 0x07, 0x1A, 0x20), Card = B(0xFF, 0x0A, 0x2E, 0x36), Lit = B(0xFF, 0x0E, 0x5C, 0x62);
        public static readonly Pen Thin = P(B(70, 36, 190, 180), 1), Main = P(B(125, 90, 255, 220), 1.35), Edge = P(B(255, 0xF8, 0xFC, 0xFF), 2), Glow = P(B(110, 70, 255, 220), 7);
        public static readonly Brush Shine = Round1();
        static Brush B(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
        static Pen P(Brush b, double w) { var p = new Pen(b, w) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
        static Brush Slope(params string[] c) { var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; for (int i = 0; i < c.Length; i++) b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c[i]), i / (c.Length - 1.0))); b.Freeze(); return b; }
        static Brush Round1() { var b = new RadialGradientBrush(); b.GradientStops.Add(new GradientStop(Color.FromArgb(80, 46, 196, 186), 0)); b.GradientStops.Add(new GradientStop(Color.FromArgb(30, 24, 90, 120), .5)); b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 10, 40, 60), 1)); b.Freeze(); return b; }
        // Пол уходит вдаль: сетка от горизонта к зрителю.
        public static void Floor(DrawingContext d, double w, double h, double sky)
        {
            d.DrawRectangle(Hall, null, new Rect(0, 0, w, h)); d.DrawEllipse(Shine, null, new Point(w / 2, sky), w * .8, h * .22); double deep = h - sky; if (deep < 4) return;
            d.PushClip(new RectangleGeometry(new Rect(0, sky, w, deep))); for (int i = 1; i < 40; i++) { double y = sky + deep / (i * .5) * .5; if (y < sky + 6) break; d.DrawLine(i % 4 == 0 ? Main : Thin, new Point(0, y), new Point(w, y)); }
            for (int i = -30; i <= 30; i++) d.DrawLine(i % 4 == 0 ? Main : Thin, new Point(w / 2 + i * w * .012, sky), new Point(w / 2 + i * w * .11, h)); d.Pop();
        }
    }

    class NeonFloor : FrameworkElement
    {
        readonly double sky; public NeonFloor(double at) { sky = at; IsHitTestVisible = false; ClipToBounds = true; }
        protected override void OnRender(DrawingContext d) { if (ActualWidth > 4 && ActualHeight > 4) Neon.Floor(d, ActualWidth, ActualHeight, ActualHeight * sky); }
    }

    // Картинка уровня для карточки. 2D виден сбоку или сверху, 3D лежит в глубину, как стол.
    class LevelPic : FrameworkElement
    {
        readonly MapLevel map; public LevelPic(MapLevel m) { map = m; IsHitTestVisible = false; ClipToBounds = true; }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 20 || h < 20) return; bool deep = map.View == "3d"; Neon.Floor(d, w, h, h * (deep ? .3 : .62));
            double mw = Math.Max(1, map.W), mh = Math.Max(1, map.H), k = Math.Min((w - 28) / mw, (h - 24) / mh), far = 1.1; Func<double, double, Point> at;
            if (deep) at = (x, y) => { double v = y / mh, s = 1 / (1 + far * v); return new Point(w / 2 + (x / mw - .5) * w * .92 * s, h - 12 - (h * .62) * v * (1 + far) * s); };
            else at = (x, y) => new Point(w / 2 + (x - mw / 2) * k, h / 2 - (y - mh / 2) * k);
            Geometry field = Shape(new[] { at(0, 0), at(mw, 0), at(mw, mh), at(0, mh) }); d.DrawGeometry(null, Neon.Glow, field); d.DrawGeometry(Neon.Table, Neon.Edge, field); d.PushClip(field);
            double step = Math.Max(1, Math.Ceiling(mw / 20)); for (double x = step; x < mw; x += step) d.DrawLine(Neon.Thin, at(x, 0), at(x, mh)); for (double y = step; y < mh; y += step) d.DrawLine(Neon.Thin, at(0, y), at(mw, y));
            foreach (MapItem t in map.Items.OrderBy(i => deep ? -i.Y : 0).Take(400))
            {
                Color c = Thing.Hex(t.C, Colors.White); var q = t.Points().Select(p => at(p.X, p.Y)).ToArray(); if (q.Length < 2) continue; double up = deep ? Math.Min(h * .22, Math.Max(3, t.T * h * .03)) : 0;
                if (up > 0) { var low = new SolidColorBrush(Color.FromRgb((byte)(c.R * .5), (byte)(c.G * .5), (byte)(c.B * .5))); for (double z = 0; z < up; z += 1.5) d.DrawGeometry(low, null, Shape(q.Select(p => new Point(p.X, p.Y - z)).ToArray())); }
                d.DrawGeometry(new SolidColorBrush(c), new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), .8), Shape(q.Select(p => new Point(p.X, p.Y - up)).ToArray()));
            }
            Point me = at(map.Hero.X, map.Hero.Y); if (deep) me.Y -= 6; d.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, 255, 61, 168)), null, me, 10, 10); d.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 61, 168)), new Pen(Brushes.White, 1.2), me, 5.5, 5.5); d.Pop();
        }
        static Geometry Shape(Point[] p) { var g = new StreamGeometry(); using (var z = g.Open()) { z.BeginFigure(p[0], true, true); z.PolyLineTo(p.Skip(1).ToList(), true, true); } g.Freeze(); return g; }
    }

    partial class EngineWindow
    {
        readonly Grid home = new Grid { Visibility = Visibility.Collapsed }; readonly WrapPanel shelf1 = new WrapPanel(), fresh = new WrapPanel(); readonly TextBox title = new TextBox { Height = 34, MaxLength = 60, Width = 210 }, idea = new TextBox { Height = 34, MaxLength = 20000 }; readonly ComboBox who = new ComboBox { Width = 120, Height = 34, ToolTip = "Кто из ИИ будет делать эту игру" };
        readonly DispatcherTimer look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; readonly HashSet<string> works = new HashSet<string>(); string drawn; bool making; const double Wide1 = 236;
        static readonly Dictionary<string, string> Kinds1 = new Dictionary<string, string> { { "2d", "Шарик, прыжки и звёзды" }, { "plat", "Герой бежит и прыгает" }, { "3d", "Объёмный мир" }, { "race", "Машина и трасса" } };
        public bool AtHome { get { return home.Visibility == Visibility.Visible; } }

        void HomeSetup(Grid root)
        {
            foreach (Kit k in new[] { NeoRing.Kit.Claude, NeoRing.Kit.Grok }) who.Items.Add(k.Title); who.SelectedIndex = Config.Ai == "grok" ? 1 : 0; AutomationProperties.SetName(who, "Кто делает игру"); AutomationProperties.SetName(title, "Название новой игры"); AutomationProperties.SetName(idea, "Какой должна быть новая игра");
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 10), LastChildFill = true }; var a = Hinted(title, "Название"); a.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(who, Dock.Right); line.Children.Add(who); line.Children.Add(a); var b = Hinted(idea, "О чём игра? Можно не писать, получится готовый пример"); b.Margin = new Thickness(0, 0, 8, 0); line.Children.Add(b);
            foreach (string[] k in GameStart.Kinds) { string key = k[0]; var m = MapLevel.Fresh(GameStart.Solid(key) ? "3d" : "side", ""); if (key == "race") m.Hero = m.Hero.With(h => h.Kind = "car"); string what; Kinds1.TryGetValue(key, out what); var c = Sheet(new LevelPic(m) { Height = 104 }, "+ " + k[1], what ?? "", null); c.ToolTip = "Создать игру и сразу открыть её"; AutomationProperties.SetName(c, "Новая игра: " + k[1]); c.Click += delegate { Make1(key); }; fresh.Children.Add(c); }
            var tie = Btn("Подключить готовый проект…", "Проект LibGDX останется в своей папке"); tie.HorizontalAlignment = HorizontalAlignment.Left; tie.Margin = new Thickness(0, 2, 0, 10); tie.Click += delegate { App.ShowGames(); };
            var p = new StackPanel { Margin = new Thickness(20, 14, 10, 14) }; p.Children.Add(Big1("Мои игры", 0)); p.Children.Add(shelf1); p.Children.Add(Big1("Новая игра", 12)); p.Children.Add(line); p.Children.Add(fresh); p.Children.Add(tie);
            home.Children.Add(new Border { CornerRadius = new CornerRadius(20), ClipToBounds = true, Child = new NeonFloor(.36) { Opacity = .6 } }); home.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }); root.Children.Add(home);
            look.Tick += delegate { if (AtHome && IsVisible) Cards(false); }; look.Start(); Closed += delegate { look.Stop(); };
        }
        static TextBlock Big1(string s, double top) { return new TextBlock { Text = s, FontSize = 19, Foreground = Brushes.White, Margin = new Thickness(2, top, 0, 10) }; }
        static Grid Hinted(TextBox t, string s) { var tip = new TextBlock { Text = s, FontSize = 13, Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis }; Hint.Follow(tip, t); var g = new Grid(); g.Children.Add(t); g.Children.Add(tip); return g; }

        // Карточка-ярлычок: картинка, название, строка о том, что сейчас с игрой, и кнопки под ней.
        static Button Sheet(FrameworkElement pic, string name, string say, UIElement low)
        {
            pic.SizeChanged += delegate { pic.Clip = new RectangleGeometry(new Rect(0, 0, pic.ActualWidth, pic.ActualHeight + 14), 14, 14); }; var p = new StackPanel(); p.Children.Add(pic); p.Children.Add(new TextBlock { Text = name, FontSize = 15, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 8, 12, 0) }); p.Children.Add(new TextBlock { Text = say, FontSize = 12, Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 2, 12, 10) }); if (low != null) p.Children.Add(low);
            var face = new FrameworkElementFactory(typeof(Border)); face.Name = "b"; face.SetValue(Border.CornerRadiusProperty, new CornerRadius(14)); face.SetValue(Border.BackgroundProperty, Neon.Card); var c = new FrameworkElementFactory(typeof(ContentPresenter)); face.AppendChild(c); var t = new ControlTemplate(typeof(Button)) { VisualTree = face }; foreach (DependencyProperty on in new[] { UIElement.IsMouseOverProperty, UIElement.IsKeyboardFocusedProperty }) { var hot = new Trigger { Property = on, Value = true }; hot.Setters.Add(new Setter(Border.BackgroundProperty, Neon.Lit, "b")); t.Triggers.Add(hot); }
            return new Button { Template = t, Content = p, Width = Wide1, Height = double.NaN, Padding = new Thickness(0), Margin = new Thickness(0, 0, 14, 14), Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        }

        public void Home()
        {
            Curtain(true); if (G != null) Keep(); drawn = null; home.Visibility = Visibility.Visible; desk.Visibility = Visibility.Collapsed; Say(Games.Lacks()); Cards(true);
        }
        void Desk() { home.Visibility = Visibility.Collapsed; desk.Visibility = Visibility.Visible; }

        void Cards(bool force)
        {
            List<Game> l; try { l = Games.All(); } catch (Exception ex) { Say("Список игр не прочитался: " + ex.Message); return; }
            string last = Last; l = l.OrderByDescending(g => g.Dir == last).ToList(); var now = l.Select(g => { string step; bool on, ask; Games.State(g, out step, out on, out ask); return new { G = g, On = on, Ask = ask, Runs = Games.Runs(g), Bad = Games.Bad(g).Length > 0, Wait = works.Contains(g.Dir) }; }).ToList();
            string sign = string.Join("|", now.Select(x => x.G.Dir + x.G.Name + x.G.Kit + x.On + x.Ask + x.Runs + x.Bad + x.Wait)); if (!force && sign == drawn) return; drawn = sign; shelf1.Children.Clear(); if (l.Count == 0) { shelf1.Children.Add(Word("Здесь появятся ваши игры. Нажмите ниже на любую карточку, и первая готова.", 0)); return; }
            foreach (var one in now)
            {
                var x = one; Game g = x.G; ImageSource face = GameMenus.Picture(g); MapLevel m = null; if (!g.Far) try { m = MapBook.Load(g).Maps[0]; } catch (Exception) { } // карта повреждена: покажем пустой зал
                ImageSource look1 = LookPic(g); try { if (m != null && MapBook.Load(g).On) look1 = null; } catch (Exception) { } var pic = new Grid { Height = 118 }; pic.Children.Add(look1 != null ? new Image { Source = look1, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : m != null ? (UIElement)new LevelPic(m) : new NeonFloor(.4)); if (face != null) pic.Children.Add(new Image { Source = face, Width = m == null ? 72 : 38, Height = m == null ? 72 : 38, HorizontalAlignment = m == null ? HorizontalAlignment.Center : HorizontalAlignment.Left, VerticalAlignment = m == null ? VerticalAlignment.Center : VerticalAlignment.Top, Margin = new Thickness(m == null ? 0 : 8) });
                string kind = (GameStart.Kinds.FirstOrDefault(k => k[0] == g.Dim) ?? new[] { "", "" })[1]; string say = x.Wait ? "минутку…" : x.Runs ? "игра запущена" : x.On ? g.With.Name + " работает над ней" : x.Ask ? g.With.Name + " ждёт разрешения" : x.Bad ? "есть ошибка, откройте «Ещё»" : g.Far ? "подключённый проект" : kind + " · " + g.With.Name;
                var row = new DockPanel { Margin = new Thickness(10, 0, 10, 10) }; var go = Btn(x.Runs ? "Закрыть" : "Играть", (x.Runs ? "Закрыть игру " : "Играть: ") + g.Name); go.Foreground = Brushes.White; go.Background = play.Background; go.IsEnabled = !x.Wait; go.Click += delegate(object o, RoutedEventArgs e) { e.Handled = true; Run1(g); }; var etc = Btn("Ещё", "Настройки, меню, звуки, иконка, папка: " + g.Name); etc.Margin = new Thickness(0); etc.Click += delegate(object o, RoutedEventArgs e) { e.Handled = true; App.ShowGames(g); }; DockPanel.SetDock(etc, Dock.Right); row.Children.Add(etc); row.Children.Add(go);
                var c = Sheet(pic, g.Name, say, row); c.ToolTip = g.Far ? "Открыть настройки проекта" : "Открыть редактор"; AutomationProperties.SetName(c, "Проект: " + g.Name); c.Click += delegate { if (g.Far) App.ShowGames(g); else { Open(g); map.Focus(); } }; shelf1.Children.Add(c);
            }
        }
        async void Run1(Game g)
        {
            if (Games.Runs(g)) { Games.Stop(g); return; } if (!g.Far) { Open(g); if (G != null && G.Dir == g.Dir) Play(); return; } if (!works.Add(g.Dir)) return; Say("Собираю «" + g.Name + "»…"); Cards(false); string bad = ""; try { await Task.Run(delegate { Games.Play(g, delegate { }); }); bad = Games.Bad(g); } catch (Exception ex) { bad = ex.Message; }
            works.Remove(g.Dir); if (shut) return; Say(bad.Length > 0 ? "Игра не собралась. Нажмите «Ещё», там ошибка и кнопка «Исправить»" : g.Far ? "Gradle собирает и запускает игру, окно появится само" : "Игра запущена в своём окне"); Cards(false);
        }
        async void Make1(string kind)
        {
            if (making) return; making = true; fresh.IsEnabled = false; string n = title.Text.Trim(), text = idea.Text.Trim(), kit = who.SelectedIndex == 1 ? "grok" : "claude", bad = ""; if (n.Length == 0) n = Name1(); Say("Создаю игру…"); Game g = null;
            try { await Task.Run(delegate { g = Games.Create(n, kit, kind, GameStart.All, "third"); if (text.Length > 0) Games.Ask(g, text); }); } catch (Exception ex) { bad = ex.Message; }
            making = false; if (shut) return; fresh.IsEnabled = true; if (g == null) { Say("Игра не создалась: " + bad); return; } title.Clear(); idea.Clear(); Open(g); map.Focus(); if (bad.Length > 0) { ask.Text = text; Say("Игра создана, но просьба ИИ не ушла: " + bad); } else Say(text.Length > 0 ? g.With.Name + " делает игру. Пример уже можно запустить кнопкой «Играть»" : "Готово. Ставьте фигуры на карту или нажмите «Играть»");
        }
        static string Name1() { var l = Games.All().Select(g => g.Name).ToList(); string s = "Моя игра"; for (int i = 2; l.Contains(s); i++) s = "Моя игра " + i; return s; }
    }
}
