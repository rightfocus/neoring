// Шайба «Рисования»: круг, который летает по полотну, как в аэрохоккее, отскакивает от краёв и носит вокруг себя крутящиеся кольца.
// Какие кольца на ней надеты, решает человек: инструменты, цвета, толщина, масштаб, назад и вперёд. На лету она может оставлять за собой след.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    partial class DrawWindow
    {
        class Ring1 { public string K; public double A, V, Rest; } // A: на сколько оборотов повёрнуто; V: оборотов в секунду; Rest: недокрученное до следующего шага
        static readonly string[][] RingKinds = { new[] { "tools", "Инструменты" }, new[] { "colors", "Цвета" }, new[] { "size", "Толщина" }, new[] { "zoom", "Масштаб" }, new[] { "time", "Назад и вперёд" } };
        const double Core = 32, Gap1 = 37, Wide1 = 30; // Core: сама шайба; кольца начинаются с Gap1 и идут через Wide1
        bool puck, trail, hockey; readonly List<Ring1> rings = new List<Ring1>(); Point pp = new Point(-1, -1); Vector pv, hold; int heldRing = -1, usedRing; double heldAt; readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); double frameAt, rolled; Point handAt; Vector handV;
        Thing tail; readonly List<double> tailP = new List<double>(); double tailAt; PuckView disc1; Button puckB;
        double PuckR { get { return rings.Count == 0 ? Core : Gap1 + Wide1 * rings.Count; } }
        // -2: мимо, -1: сама шайба, дальше номер кольца.
        // С шайбой видно и обычную стрелку, а над кольцами руку: кружок кисти под шайбой не найти.
        void Arrow1() { Cursor c = !puck ? Cursors.None : down && (act == Act.Puck || act == Act.Ring) || !down && OnPuck(at) > -2 ? Cursors.Hand : Cursors.Arrow; if (host.Cursor != c) host.Cursor = c; }
        int OnPuck(Point p) { if (!puck) return -2; double d = (p - pp).Length; if (d <= Gap1 - 1) return -1; int i = (int)((d - Gap1 + 1) / Wide1); return i < rings.Count ? i : -2; }
        bool PuckBusy { get { return pv.Length > 0 || rings.Any(r => r.V != 0); } }

        void ShowPuck(bool on)
        {
            EndTail(); puck = on; pv = new Vector(); if (on && (pp.X < 0 || pp.X > host.ActualWidth || pp.Y > host.ActualHeight)) pp = new Point(host.ActualWidth / 2, host.ActualHeight / 2); if (on && rings.Count == 0) foreach (string k in new[] { "tools", "colors", "size" }) rings.Add(new Ring1 { K = k });
            Say(on ? "Потяните за середину и отпустите: шайба полетит. Нажмите на цвет или инструмент в кольце, и он выбран, а кольцо можно крутить. Щелчок в середине: добавить кольца и другое. С клавиатуры её ведут WASD и стрелки, если вы их не меняли" : "Шайба убрана"); PuckLook(); Later(); Live();
        }
        void PuckLook() { if (puck) { puckB.Background = new SolidColorBrush(Hue.Rgb(0xC2, 0x2F, 0x80)); puckB.Foreground = Brushes.White; } else { puckB.ClearValue(BackgroundProperty); puckB.ClearValue(ForegroundProperty); } disc1.InvalidateVisual(); }
        ContextMenu PuckMenu()
        {
            var m = new ContextMenu { PlacementTarget = host, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint }; Action<string, bool, Action> add = (s, on, a) => { var i = new MenuItem { Header = new TextBlock { Text = (on ? "● " : "○ ") + s } }; i.Click += delegate { a(); Later(); PuckLook(); Live(); }; m.Items.Add(i); };
            foreach (string[] k in RingKinds) { string id = k[0]; Ring1 r = rings.FirstOrDefault(x => x.K == id); add("Кольцо: " + k[1], r != null, delegate { if (r != null) rings.Remove(r); else rings.Add(new Ring1 { K = id }); }); }
            m.Items.Add(new Separator()); add("Рисует, пока летит", trail, delegate { EndTail(); trail = !trail; }); add("Отбивать кистью, как в аэрохоккее", hockey, delegate { hockey = !hockey; }); var keysM = new MenuItem { Header = "Клавиши шайбы…" }; keysM.Click += delegate { App.ShowPuckKeys(); }; m.Items.Add(keysM); m.Items.Add(new Separator()); var off = new MenuItem { Header = "Убрать шайбу" }; off.Click += delegate { ShowPuck(false); }; m.Items.Add(off); return m;
        }
        void PuckNotes(Dictionary<string, object> d) { d["puck"] = puck; d["rings"] = string.Join(",", rings.Select(r => r.K)); d["trail"] = trail; d["hockey"] = hockey; }
        void PuckRestore(Dictionary<string, object> d) { object v; rings.Clear(); if (d.TryGetValue("rings", out v) && v is string) foreach (string k in ((string)v).Split(',').Distinct()) if (RingKinds.Any(x => x[0] == k)) rings.Add(new Ring1 { K = k }); trail = d.TryGetValue("trail", out v) && Equals(v, true); hockey = d.TryGetValue("hockey", out v) && Equals(v, true); puck = d.TryGetValue("puck", out v) && Equals(v, true); }

        // ---- взяли, крутят, отпустили ----
        bool Grab()
        {
            int i = OnPuck(at); if (i == -2) return false; down = begun = true; wait = moved = false; from = first = at; path.Clear(); heldRing = i; act = i < 0 ? Act.Puck : Act.Ring; frameAt = clock.Elapsed.TotalSeconds; handAt = at; handV = new Vector();
            if (i < 0) { hold = pp - at; pv = new Vector(); } else { usedRing = i; rings[i].V = 0; heldAt = Angle(at); } picked.Visibility = Visibility.Collapsed; Live(); return true;
        }
        double Angle(Point p) { return Math.Atan2(p.X - pp.X, -(p.Y - pp.Y)) / (2 * Math.PI); }
        void Held(double dt)
        {
            if (act == Act.Puck) { Point was = pp; pp = at + hold; Fence(false); if (moved) Track(was); } else if (heldRing < rings.Count) { double a = Angle(at), d = Short(a - heldAt, 1); heldAt = a; if (!moved) { heldAt = Angle(from); return; } Ring1 r = rings[heldRing]; Spin(r, d); r.V = dt <= 0 ? 0 : r.V * .6 + d / dt * .4; }
        }
        void Drop1()
        {
            if (act == Act.Puck) { if (!moved) { PuckMenu().IsOpen = true; return; } if (handV.Length > 60) { keyed = false; pv = handV; if (pv.Length > 3200) pv *= 3200 / pv.Length; } else EndTail(); } else if (heldRing < rings.Count) { Ring1 r = rings[heldRing]; if (!moved) { r.V = 0; if (r.K == "tools" || r.K == "colors") PickAt(r.K == "tools", heldAt); return; } if (Math.Abs(r.V) < .12 || Math.Abs(handV.Length) < 25) r.V = 0; r.V = Clamp(r.V, -4, 4); }
        }
        // Повернуть кольцо на d оборотов, по часовой стрелке больше нуля.
        void Spin(Ring1 r, double d)
        {
            if (d == 0) return; r.A += d; spunAt = Environment.TickCount;
            if (r.K == "tools") { turn -= d * N; Tool1(); } else if (r.K == "colors") { hue -= d; hue -= Math.Floor(hue); hueSeen = hue; Tone(Tint(hue)); } else if (r.K == "size") { Sized(Now1 * Math.Pow(3, d)); sizedAt = int.MinValue / 2; } else if (r.K == "zoom") Zoom(Math.Pow(3, d), pp);
            else { r.Rest += d * 12; int n = (int)r.Rest; if (n == 0) return; r.Rest -= n; bool was = down; down = false; try { for (int i = 0; i < Math.Abs(n); i++) Back1(n < 0); } finally { down = was; } } // двенадцать шагов истории на оборот
        }
        bool PuckWheel(int delta) { int i = OnPuck(at); if (i == -2 || wheel != Wheel1.None || down) return false; if (rings.Count == 0) return false; if (i >= 0) usedRing = i; Ring1 r = rings[Math.Min(usedRing, rings.Count - 1)]; r.V = 0; Spin(r, r.K == "tools" ? delta / 120.0 / N : delta / Whole); Live(); return true; }

        // ---- полёт ----
        void Fence(bool bounce)
        {
            double r = Math.Min(PuckR, Math.Min(host.ActualWidth, host.ActualHeight) / 2 - 1), w = host.ActualWidth, h = host.ActualHeight; if (r < 1) return;
            if (pp.X < r) { pp.X = r; if (bounce) pv.X = Math.Abs(pv.X) * .86; } else if (pp.X > w - r) { pp.X = w - r; if (bounce) pv.X = -Math.Abs(pv.X) * .86; } if (pp.Y < r) { pp.Y = r; if (bounce) pv.Y = Math.Abs(pv.Y) * .86; } else if (pp.Y > h - r) { pp.Y = h - r; if (bounce) pv.Y = -Math.Abs(pv.Y) * .86; }
        }
        // Один кадр шайбы. Ответ: движется ли что-нибудь.
        bool PuckFrame()
        {
            double now = clock.Elapsed.TotalSeconds, dt = Clamp(now - frameAt, 0, .05); frameAt = now; if (!puck) return false; if (dt > 0) { Vector v = (at - handAt) / dt; handV = handV * .55 + v * .45; handAt = at; }
            if (down && (act == Act.Puck || act == Act.Ring)) { Held(dt); disc1.InvalidateVisual(); } if (!down && dt > 0) foreach (Ring1 r in rings.ToList()) if (r.V != 0) { Spin(r, r.V * dt); r.V *= Math.Exp(-1.5 * dt); if (Math.Abs(r.V) < .03) r.V = 0; } Steer(dt); Arrow1(); if (act == Act.Puck) return true;
            if (hockey && !down && over && wheel == Wheel1.None && handV.Length > 30) { Vector n = pp - at; double d = n.Length, reach = Core + 8; if (d < reach) { n = d > .1 ? n / d : handV / handV.Length; double push = Vector.Multiply(handV - pv, n); if (push > 0) { pv += n * push * 1.5; keyed = false; } if (pv.Length > 3200) pv *= 3200 / pv.Length; pp = at + n * reach; } }
            if (pv.Length > 0) { Point was = pp; pp += pv * dt; Point free = pp; Fence(!Steers); if (Steers) { if (pp.X != free.X) pv.X = 0; if (pp.Y != free.Y) pv.Y = 0; } pv *= Math.Exp(-.75 * dt); rolled += pv.Length * dt / 400; Track(was); if (pv.Length < 14 && !Steers) { pv = new Vector(); EndTail(); Later(); } } if (tail != null && pv.Length == 0 && !Steers) { EndTail(); Later(); } disc1.InvalidateVisual(); return PuckBusy || Steers;
        }
        // След за шайбой. Сменился цвет, инструмент или толщина: дальше идёт новый кусочек.
        void Track(Point was)
        {
            if (!trail || down && act != Act.Puck) return; double now = clock.Elapsed.TotalSeconds; string k = pen != "erase" && IsFree1 ? pen : "brush"; if (tail != null && (tailP.Count > 6000 || (tail.K != k || tail.C != color || tail.W != Math.Round(wide, 1)) && now - tailAt > .12)) EndTail();
            if (tail == null) { Point s = On(was); tail = new Thing { Id = Next, K = k, C = color, W = Math.Round(wide, 1) }; tailP.Clear(); tailP.Add(s.X); tailP.Add(s.Y); tailAt = now; } Point q = On(pp); double x = q.X - tailP[tailP.Count - 2], y = q.Y - tailP[tailP.Count - 1]; if (x * x + y * y < 4 / z / z) return; tailP.Add(q.X); tailP.Add(q.Y); tail = tail.With(t => t.P = tailP.ToArray()); board.Live(tail, tail.P);
        }
        void EndTail() { Thing t = tail; tail = null; if (t == null) return; board.Live(null, null); if (t.P.Length < 4) return; int id = Next; Put(things.Concat(new[] { Rounded(t.With(x => x.Id = id)) }).ToList(), "tail"); }

        // Секции джойстика на телефоне крутят то же самое. by: 1440 на оборот, по часовой стрелке больше нуля; у инструментов 120 на один. Пустое имя: только узнать, что выбрано.
        public static Dictionary<string, object> Remote(string ring, double by)
        {
            DrawWindow w = current; if (w == null || !w.IsVisible) return new Dictionary<string, object> { { "open", false } }; if (ring.Length > 0) { if (!RingKinds.Any(k => k[0] == ring)) throw new InvalidOperationException("Нет такой секции."); Ring1 r = w.rings.FirstOrDefault(x => x.K == ring) ?? w.far; if (r == w.far && r.K != ring) { r.K = ring; r.Rest = 0; } r.V = 0; if (w.spinner && w.sel.Count > 0) { if (!w.down && by != 0) w.Rotate(by / 4); by = 0; } else if (ring == "tools") w.Flash(Wheel1.Tools); else if (ring == "colors") w.Flash(Wheel1.Colors); else w.Hush1(); w.Spin(r, ring == "tools" ? by / 120 / N : by / Whole); w.disc1.InvalidateVisual(); w.Live(); }
            return new Dictionary<string, object> { { "open", true }, { "pen", w.pen }, { "color", Thing.Hex(w.color) }, { "size", Math.Round(w.Now1, 1) }, { "zoom", Math.Round(w.z, 3) }, { "back", w.back.Count }, { "forth", w.forth.Count }, { "id", w.doc.Id } };
        }
        readonly Ring1 far = new Ring1 { K = "" };

        class PuckView : FrameworkElement
        {
            readonly DrawWindow w; public PuckView(DrawWindow o) { w = o; IsHitTestVisible = false; ClipToBounds = true; }
            static Brush Ice(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
            static Pen Line(Brush b, double t) { var p = new Pen(b, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }
            static readonly Brush deep = Ice(0xE2, 0x0C, 0x13, 0x22), ink = Ice(0xFF, 0xD8, 0xF6, 0xFF); static readonly Pen rim = Line(Ice(0x70, 0x22, 0xE6, 0xFF), 1.2), tick = Line(Ice(0xB0, 0x8F, 0xD8, 0xF0), 1.6), hot = Line(Ice(0xFF, 0xFF, 0x3D, 0xA8), 2), body = Line(deep, Wide1 - 4); static readonly Pen[] tints = Enumerable.Range(0, 90).Select(i => new Pen(new SolidColorBrush(Tint((i + .5) / 90)), 15)).ToArray();
            static Point On(Point c, double r, double t) { return new Point(c.X + r * Math.Sin(t * 2 * Math.PI), c.Y - r * Math.Cos(t * 2 * Math.PI)); }
            FormattedText Text(string s, double size) { return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Look.Face, size, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip); }
            void Icon(DrawingContext d, Geometry g, Point p, double k, Brush b) { d.PushTransform(new MatrixTransform(k, 0, 0, k, p.X - 12 * k, p.Y - 12 * k)); d.DrawGeometry(null, new Pen(b, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g); d.Pop(); }
            protected override void OnRender(DrawingContext d)
            {
                if (!w.puck) return; Point c = w.pp; int over = w.down ? (w.act == Act.Ring ? w.heldRing : -1) : w.over ? w.OnPuck(w.at) : -2;
                for (int i = 0; i < w.rings.Count; i++)
                {
                    Ring1 r = w.rings[i]; double R = Gap1 + Wide1 * i + Wide1 / 2 - 1; d.DrawEllipse(null, body, c, R, R); d.DrawEllipse(null, i == over ? hot : rim, c, R + Wide1 / 2 - 2, R + Wide1 / 2 - 2);
                    if (r.K == "tools") { int now = Index(w.seen); Needle(d, c, R, Wide1 / 2 - 2, .6); for (int j = 0; j < N; j++) { Point p = On(c, R, (j - w.seen) / N); double k = Math.Min(.62, 2 * Math.PI * R / N / 26), h = w.Hot(j); if (h > 0) { d.PushOpacity(h); d.DrawEllipse(hot.Brush, null, p, 6 + 6.5 * h, 6 + 6.5 * h); d.Pop(); } Icon(d, Icons[j], p, k + (.76 - k) * h, j == now ? Brushes.White : ink); } }
                    else if (r.K == "colors") { for (int j = 0; j < 90; j++) d.DrawLine(tints[j], On(c, R, j / 90.0 - w.hueSeen), On(c, R, (j + 1.2) / 90 - w.hueSeen)); d.DrawEllipse(new SolidColorBrush(w.color), new Pen(Brushes.White, 2.5), On(c, R, 0), 11, 11); }
                    else
                    {
                        int n = r.K == "time" ? 12 : 36; for (int j = 0; j < n; j++) { double t = (double)j / n + r.A, far = Math.Abs(Short(t, 1)); if (far < .07) continue; double h = r.K == "size" ? 2 + 6 * (j + 1) / n : j % 3 == 0 ? 6 : 3.5; d.DrawLine(tick, On(c, R - h, t), On(c, R + h, t)); }
                        string s = r.K == "size" ? (w.Now1 < 10 ? w.Now1.ToString("0.#") : Math.Round(w.Now1).ToString()) : r.K == "zoom" ? Math.Round(w.z * 100) + "%" : "" + w.back.Count; FormattedText f = Text(s, r.K == "zoom" ? 10.5 : 12.5); Point o = On(c, R, 0); d.DrawText(f, new Point(o.X - f.Width / 2, o.Y - f.Height / 2));
                    }
                }
                var glow = new RadialGradientBrush(Color.FromArgb(0xFF, 0x1A, 0x2A, 0x44), Color.FromArgb(0xF4, 0x0A, 0x10, 0x1E)); d.DrawEllipse(glow, new Pen(new SolidColorBrush(Color.FromArgb(0x50, w.color.R, w.color.G, w.color.B)), 7), c, Core - 3, Core - 3); d.DrawEllipse(null, over == -1 ? hot : new Pen(new SolidColorBrush(w.color), 2.2), c, Core - 3, Core - 3);
                for (int j = 0; j < 3; j++) { double t = w.rolled + j / 3.0; for (int q = 0; q < 5; q++) d.DrawLine(tick, On(c, Core - 9, t + q * .022), On(c, Core - 9, t + (q + 1) * .022)); } Icon(d, Icons[w.PenAt], c, 1.05, Brushes.White); // дуги внутри шайбы крутятся, пока она летит
                if (over < 0) return; FormattedText l = Text(RingKinds.First(k => k[0] == w.rings[over].K)[1], 13); double y = c.Y + w.PuckR + 16; if (y > ActualHeight - 12) y = c.Y - w.PuckR - 16; d.DrawRoundedRectangle(deep, null, new Rect(c.X - l.Width / 2 - 9, y - l.Height / 2 - 3, l.Width + 18, l.Height + 6), 10, 10); d.DrawText(l, new Point(c.X - l.Width / 2, y - l.Height / 2));
            }
        }
    }
}
