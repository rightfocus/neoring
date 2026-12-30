// Настольный теннис: телефон вместо ракетки. Телефон присылает поворот и взмах, игра здесь. Без телефона играют мышью.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    // Кадр движения с телефона, 27 байт, старшим байтом вперёд: 14, играем 1 или 0, поворот x y z w (short, ×32767), угловая скорость x y z (рад/с ×1000),
    // ускорение без тяготения x y z (м/с² ×100), кнопки (1 «ровно», 2 подача), мс (int). Оси телефона: x вправо, y к верхнему краю, z из экрана.
    class Racket
    {
        const double Arm = .45, Most = 12; // Arm: от локтя до ракетки, м
        P3 ahead = new P3(0, 1, 0), push; bool known; int last; double[] turn = { 0, 0, 0, 1 }; P3 spin; int buttons;
        static double S(byte[] d, int i) { return (short)(d[i] << 8 | d[i + 1]); }
        static P3 Turn(double[] q, P3 v) { var u = new P3(q[0], q[1], q[2]); P3 t = u.Cross(v) * 2; return v + t * q[3] + u.Cross(t); }
        // «Ровно»: туда, куда сейчас смотрит спинка телефона, и стоит соперник. Телефон лежит плашмя: вперёд смотрит его верхний край.
        void Centre() { P3 f = Turn(turn, new P3(0, 0, -1)); if (Math.Abs(f.Z) > .8) f = Turn(turn, new P3(0, 1, 0)); f.Z = 0; if (f.Length > .05) { ahead = f.Unit; known = true; } }
        P3 ToTable(P3 v) { var right = new P3(ahead.Y, -ahead.X, 0); return new P3(v.Dot(right), v.Z, -v.Dot(ahead)); }
        public static bool Good(byte[] d) { return d.Length >= 27 && d[0] == 14; }
        public void Take(byte[] d)
        {
            var q = new[] { S(d, 2) / 32767, S(d, 4) / 32767, S(d, 6) / 32767, S(d, 8) / 32767 }; double n = Math.Sqrt(q.Sum(x => x * x)); if (n < .5) return; for (int i = 0; i < 4; i++) q[i] /= n; turn = q;
            spin = new P3(S(d, 10), S(d, 12), S(d, 14)) * .001; var a = Turn(turn, new P3(S(d, 16), S(d, 18), S(d, 20)) * .01); int now = d[23] << 24 | d[24] << 16 | d[25] << 8 | d[26]; double dt = known ? unchecked(now - last) / 1000.0 : 0; last = now; if (dt < 0 || dt > .2) dt = 0;
            // Ускорение складывается в скорость, но быстро забывается: ошибка датчика иначе копилась бы.
            push = (push + a * dt) * Math.Exp(-dt / .22); int was = buttons; buttons = d[22]; if (!known || (buttons & 1) != 0 && (was & 1) == 0) { Centre(); push = new P3(); }
        }
        public Grip Now()
        {
            P3 face = ToTable(Turn(turn, new P3(0, 0, -1))), up = ToTable(Turn(turn, new P3(0, 1, 0))), v = ToTable(Turn(turn, spin.Cross(new P3(0, Arm, 0))) + push); if (face.Z > 0) face = face * -1; // бьют любой стороной
            double l = v.Length; if (l > Most) v = v * (Most / l); return new Grip { Face = face, Up = up, Speed = v, Serve = (buttons & 2) != 0 };
        }
    }

    // Связь с телефоном: кадры приходят в потоке пульта, окно забирает их в своём.
    static class TennisLink
    {
        static readonly object gate = new object(); static Racket hand; static int stamp; static Action<byte[]> send; static volatile bool open;
        public static void Open(bool on) { open = on; if (!on) { Tell(14, 0); lock (gate) { hand = null; send = null; } } }
        public static void Frame(byte[] d, Action<byte[]> back)
        {
            if (!Racket.Good(d)) return; if (d[1] == 0) { lock (gate) if (send == back) { hand = null; send = null; } return; }
            if (!open) { back(new byte[] { 14, 0 }); return; } lock (gate) { if (hand == null || send != back) hand = new Racket(); send = back; hand.Take(d); stamp = Environment.TickCount; }
        }
        public static void Gone(Action<byte[]> back) { lock (gate) if (send == back) { hand = null; send = null; } }
        // null: телефон не играет или замолчал.
        public static Grip Now() { lock (gate) return hand == null || unchecked(Environment.TickCount - stamp) > 500 ? null : hand.Now(); }
        public static void Tell(params byte[] b) { Action<byte[]> s; lock (gate) s = send; if (s != null) System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { s(b); } catch (Exception) { } }); } // связь оборвалась: пульт заметит это сам
    }

    // Звуки игры считаются на месте: щелчок ракетки, стол, сетка, пол и короткие ноты.
    class TennisSound : IDisposable
    {
        class One { public float[] S; public int At; public float K; }
        static readonly Dictionary<string, float[]> made = Make(); readonly List<One> on = new List<One>(); Speaker speaker; public bool Mute;
        static Dictionary<string, float[]> Make()
        {
            var r = new Random(7); Func<double, Func<double, double>, float[]> w = (sec, f) => { var a = new float[(int)(sec * Speaker.Rate)]; for (int i = 0; i < a.Length; i++) { double t = i / (double)Speaker.Rate; a[i] = (float)(f(t) * Math.Min(1, t * 2000) * Math.Min(1, (sec - t) * 200)); } return a; };
            Func<double, double, double, double> tone = (t, hz, fade) => Math.Sin(2 * Math.PI * hz * t) * Math.Exp(-t * fade); Func<double> hiss = () => r.NextDouble() * 2 - 1; Func<double[], double, Func<double, double>> notes = (hz, step) => t => { double s = 0; for (int i = 0; i < hz.Length; i++) if (t >= i * step) s += tone(t - i * step, hz[i], 7) * .4; return s; };
            return new Dictionary<string, float[]> { { "bat", w(.09, t => tone(t, 1050, 70) * .8 + tone(t, 2300, 120) * .3 + hiss() * Math.Exp(-t * 400) * .4) }, { "table", w(.08, t => tone(t, 1650, 95) * .6 + tone(t, 640, 80) * .35) }, { "net", w(.14, t => hiss() * Math.Exp(-t * 40) * .25) }, { "floor", w(.12, t => tone(t, 300, 50) * .5 + tone(t, 820, 90) * .2) },
                { "point", w(.55, notes(new[] { 659.3, 880.0 }, .1)) }, { "lost", w(.55, notes(new[] { 440.0, 349.2 }, .13)) }, { "win", w(1.3, notes(new[] { 523.3, 659.3, 784.0, 1046.5 }, .13)) } };
        }
        public void Play(string name, double k) { float[] s; if (Mute || !made.TryGetValue(name, out s)) return; if (speaker != null && speaker.Dead) { speaker.Dispose(); speaker = null; } if (speaker == null) try { speaker = new Speaker(Fill); } catch (Exception) { Mute = true; return; } lock (on) { if (on.Count > 12) on.RemoveAt(0); on.Add(new One { S = s, K = (float)Math.Max(.15, Math.Min(1, k)) }); } }
        void Fill(short[] to, int n) { lock (on) { for (int i = 0; i < n; i++) { float v = 0; foreach (One o in on) if (o.At < o.S.Length) v += o.S[o.At++] * o.K; short x = (short)(Math.Max(-1, Math.Min(1, v * .6f)) * 32000); to[2 * i] = to[2 * i + 1] = x; } on.RemoveAll(o => o.At >= o.S.Length); } }
        public void Dispose() { if (speaker != null) speaker.Dispose(); speaker = null; }
    }

    class TennisWindow : NeoWindow
    {
        readonly TennisView view = new TennisView(); readonly TennisScene scene = new TennisScene { Trail = new List<P3>() }; readonly TennisSound sound = new TennisSound(); TennisGame game;
        readonly ComboBox level = new ComboBox { Width = 130, Height = 34, Margin = new Thickness(0, 0, 8, 6), ToolTip = "Сила соперника" }, upto = new ComboBox { Width = 110, Height = 34, Margin = new Thickness(0, 0, 8, 6), ToolTip = "До скольких очков" }; readonly CheckBox mute = new CheckBox { Content = "Звуки", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 6) };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center }); readonly Stopwatch clock = new Stopwatch(); bool running, was, first = true; double flash;
        // Игра с компьютера. pult: последним играли мышью или клавишами, а не телефоном; hold: где держат ракетку; pace: как быстро её ведут; hard: щёлкнули, следующий удар сильнее.
        bool pult, keyed, serve; P3 hold = new P3(.25, 1, 1.65), pace; double hard, seen, shown = 6; Point spot; Native.POINT old; readonly HashSet<Key> keys = new HashSet<Key>(); readonly Border foot; public static Func<Native.POINT> Fake; // Fake: проверка без настоящей мыши
        public TennisWindow() : base("Настольный теннис", true)
        {
            Width = 900; Height = 640; MinWidth = 480; MinHeight = 400; AutomationProperties.SetName(level, "Сила соперника"); AutomationProperties.SetName(upto, "До скольких очков"); AutomationProperties.SetName(view, "Стол"); foreach (string s in new[] { "Легко", "Обычно", "Сильно" }) level.Items.Add(s); upto.Items.Add("До 5"); upto.Items.Add("До 11"); level.SelectedIndex = 0; upto.SelectedIndex = 0;
            var again = new Button { Content = "Новая партия", Height = 34, Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 0, 8, 6) }; again.Click += delegate { Fresh(); view.Focus(); }; level.SelectionChanged += delegate { Fresh(); }; upto.SelectionChanged += delegate { Fresh(); }; mute.Click += delegate { sound.Mute = mute.IsChecked != true; };
            var bar = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) }; foreach (UIElement e in new UIElement[] { level, upto, again, mute }) bar.Children.Add(e); var body = new DockPanel(); var low = new StackPanel(); low.Children.Add(status); low.Children.Add(bar); foot = new Border { Child = low, CornerRadius = new CornerRadius(22), Padding = new Thickness(18, 10, 10, 4), HorizontalAlignment = HorizontalAlignment.Center, Background = new SolidColorBrush(Hue.Argb(0xD8, 0x0B, 0x14, 0x22)) }; DockPanel.SetDock(foot, Dock.Bottom); body.Children.Add(foot); body.Children.Add(view); Body = body; Ghost(); Say(false);
            view.Focusable = true; view.FocusVisualStyle = null; 
            view.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { view.Focus(); Hit(); e.Handled = true; }; view.KeyDown += delegate(object o, KeyEventArgs e) { bool side = e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.A || e.Key == Key.D; if (side) { keys.Add(e.Key); keyed = pult = true; } else if (e.Key == Key.Up || e.Key == Key.W) Tilt(-.12); else if (e.Key == Key.Down || e.Key == Key.S) Tilt(.12); else if (e.Key == Key.Space) { if (!e.IsRepeat) Hit(); } else return; e.Handled = true; };
            view.MouseWheel += delegate(object o, MouseWheelEventArgs e) { if (Keyboard.Modifiers != ModifierKeys.None) return; e.Handled = true; Tilt(e.Delta > 0 ? -.12 : .12); };
            view.KeyUp += delegate(object o, KeyEventArgs e) { keys.Remove(e.Key); }; view.LostKeyboardFocus += delegate { keys.Clear(); }; foreach (ComboBox c in new[] { level, upto }) c.DropDownClosed += delegate { view.Focus(); };
            Fresh(); IsVisibleChanged += delegate { Run(IsVisible); }; Closed += delegate { Run(false); sound.Dispose(); }; Loaded += delegate { view.Focus(); };
        }
        void Fresh() { if (level.SelectedIndex < 0 || upto.SelectedIndex < 0) return; game = new TennisGame(level.SelectedIndex, upto.SelectedIndex == 0 ? 5 : 11); game.Sound += Heard; hard = 0; }
        void Heard(string name, double k)
        {
            sound.Play(name, k); if (name == "bat" && game.BallSpeed.Z < 0) { flash = 1; TennisLink.Tell(14, 1, (byte)Math.Max(40, Math.Min(255, k * 255))); } else if (name == "point" || name == "lost" || name == "win") TennisLink.Tell(14, 2);
        }
        // Окно спрятано: игра стоит, телефон узнаёт, что вибрировать и слать движения незачем.
        void Run(bool on) { if (on == running) return; running = on; TennisLink.Open(on); if (on) { seen = 0; clock.Restart(); CompositionTarget.Rendering += Frame; } else CompositionTarget.Rendering -= Frame; }
        // Щелчок или пробел: подаёт, а в розыгрыше делает ближайший удар сильнее.
        void Hit() { pult = true; if (game.Phase == Phase.Over) { game.Again(); return; } if (game.Phase == Phase.Wait) serve = game.MyServe; else hard = .5; }
        Native.POINT Where() { if (Fake != null) return Fake(); Native.POINT p; Native.GetCursorPos(out p); return p; }
        // Пока окно раскрывается или прячется, оно сжато в точку, и пересчитать место мыши нельзя: остаётся прежнее.
        static Point Local(Visual v, Native.POINT p, Point was) { try { return v.PointFromScreen(new Point(p.X, p.Y)); } catch (InvalidOperationException) { return was; } }
        Grip Mouse1(double dt)
        {
            Native.POINT p = Where(); if (Math.Abs(p.X - old.X) + Math.Abs(p.Y - old.Y) > 2) { old = p; keyed = false; if (IsLoaded && PresentationSource.FromVisual(view) != null) spot = Local(view, p, spot); } P3 was1 = hold;
            if (keyed) { double way = (keys.Contains(Key.Right) || keys.Contains(Key.D) ? 1 : 0) - (keys.Contains(Key.Left) || keys.Contains(Key.A) ? 1 : 0); hold.X = Math.Max(-1.2, Math.Min(1.2, hold.X + way * 2.6 * dt)); hold.Y = 1; } else hold = view.Under(spot, game.Me.At.Z);
            if (dt > 0) { P3 v = (hold - was1) * (1 / dt); v.Z = 0; double l = v.Length; if (l > 6) v = v * (6 / l); pace = pace + (v - pace) * (1 - Math.Exp(-dt * 14)); }
            hard = Math.Max(0, hard - dt); var h = new Grip { Mouse = true, Hold = hold, Speed = pace, Hard = hard > 0, Serve = serve }; serve = false; Lean(h, dt); return h;
        }
        // Наклон ракетки с компьютера. set: его ставят колёсиком и он держится; к нему добавляется само движение: ведут вверх, ракетка накрывает мяч, вниз подрезает.
        const double LeanMost = .7; double set, lay, side, roll, told;
        void Lean(Grip h, double dt)
        {
            Func<double, double, double> cap = (v, m) => Math.Max(-m, Math.Min(m, v)); double k = 1 - Math.Exp(-dt * 13), up = cap(pace.Y * .11, .32);
            lay += (cap(set - up, LeanMost) - lay) * k; side += (cap(pace.X * .12, .42) - side) * k; roll += (cap(hold.X * 1.05 + pace.X * .08, 1.25) - roll) * k; // справа и слева от себя ракетку держат боком
            h.Face = new P3(Math.Sin(side) * Math.Cos(lay), Math.Sin(lay), -Math.Cos(side) * Math.Cos(lay)); h.Up = new P3(Math.Sin(roll), Math.Cos(roll), 0); told = Math.Max(0, told - dt);
        }
        void Tilt(double way) { set = Math.Max(-LeanMost, Math.Min(LeanMost, set + way)); if (Math.Abs(set) < .03) set = 0; told = 1.6; pult = true; }
        string Told { get { int g = (int)Math.Round(Math.Abs(set) * 180 / Math.PI); return g == 0 ? "Ракетка прямо" : set < 0 ? "Закрыта " + g + "°" : "Открыта " + g + "°"; } }
        // Название, кнопки и настройки видны, пока мышь возле них, перед началом и после партии. Во время игры остаётся только стол.
        void Chrome(double dt)
        {
            seen += dt; bool on = seen < shown || game.Phase == Phase.Over || level.IsDropDownOpen || upto.IsDropDownOpen || foot.IsKeyboardFocusWithin; if (!on && PresentationSource.FromVisual(this) != null) { Native.POINT p = Where(); Point q = Local(this, p, new Point(-1, -1)); on = q.X > 0 && q.X < ActualWidth && q.Y > 0 && q.Y < ActualHeight && (q.Y < HeadEnd || q.Y > ActualHeight - foot.ActualHeight - 40); }
            double to = on ? 1 : 0, o = foot.Opacity; o = o < to ? Math.Min(to, o + dt * 6) : Math.Max(to, o - dt * 2.5); if (o != foot.Opacity) { foot.Opacity = o; Ghost(o); foot.IsHitTestVisible = o > .3; }
        }
        void Frame(object o, EventArgs e) { double dt = clock.Elapsed.TotalSeconds; clock.Restart(); Go(Math.Min(.1, dt)); }
        void Go(double dt)
        {
            Grip h = TennisLink.Now(); if (h != null && (h.Serve || h.Speed.Length > 3)) pult = false; bool phone = h != null && !pult; if (phone != was || first) { first = false; was = phone; Say(phone); } game.Step(dt, phone ? h : Mouse1(dt)); Chrome(dt); flash = Math.Max(0, flash - dt * 4);
            scene.Ball = game.Ball; scene.BallShown = game.BallShown; scene.Trail = game.Trail; scene.Me = game.Me; scene.Foe = game.Foe; scene.Mine = game.Mine; scene.Yours = game.Yours; scene.MyServe = game.MyServe; scene.Say = told > 0 && !phone && game.Phase != Phase.Over && game.Phase != Phase.Point ? Told : game.Say; scene.Hint = game.Hint; scene.Phone = phone; scene.Flash = flash; view.Show(scene);
        }
        void Say(bool phone) { status.Text = phone ? "Телефон стал ракеткой. Держите его крепко! Наклон телефона наклоняет ракетку: верх вперёд закручивает мяч сверху, назад поднимает его. «Ровно» на телефоне: повернитесь к экрану и нажмите" : "Ракетка едет за мышью, а мяч отбивает сама: подведите её под мяч. Щелчок или пробел подаёт, в игре бьёт сильнее. Колёсико наклоняет ракетку: от себя закрывает, к себе открывает. Можно и стрелками"; }
    }
}
