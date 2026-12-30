// Рисунок «Рисования»: набор предметов на бесконечном полотне. Здесь сами предметы, их вид, папка с рисунками и обмен с телефоном.
// Вид и запись одинаковы на компьютере и на телефоне: меняя что-то здесь, меняйте и там.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    // Предмет не меняется: правка делает его копию. Поэтому отмена хранит просто прежние списки предметов.
    class Thing
    {
        public int Id; public string K = "pencil", F, T = ""; public Color C = Colors.White; public double W = 4; public double[] P = new double[0]; public int? A, B; public double R; // R: поворот фигуры или надписи вокруг своей середины, градусы по часовой стрелке; точки P при этом как без поворота
        D raw = new D(); // raw: поля, которых эта версия не знает, остаются как были
        public static readonly string[] Free = { "pencil", "brush", "nib", "neon", "marker", "spray", "dash", "erase" }, Figures = { "rect", "oval", "rhomb", "tri" }, Lines = { "line", "arrow" };
        public bool IsFree { get { return Array.IndexOf(Free, K) >= 0; } } public bool IsFigure { get { return Array.IndexOf(Figures, K) >= 0; } } public bool IsLine { get { return Array.IndexOf(Lines, K) >= 0; } } public bool IsText { get { return K == "text"; } }
        public bool Turns { get { return IsFigure || IsText; } } public bool Known { get { return P.Length >= 2 && (IsFree || IsText || (IsFigure || IsLine) && P.Length >= 4); } }
        public Thing With(Action<Thing> change) { var t = (Thing)MemberwiseClone(); change(t); return t; }
        static double Num(object o) { return Convert.ToDouble(o, CultureInfo.InvariantCulture); }
        static int? Whole(D d, string k) { object v; if (!d.TryGetValue(k, out v) || v == null) return null; try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch (Exception) { return null; } }
        public static Color Hex(string s, Color or) { int n; return s != null && s.Length == 7 && s[0] == '#' && int.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n) ? Color.FromRgb((byte)(n >> 16), (byte)(n >> 8), (byte)n) : or; }
        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        public static Thing Read(D d)
        {
            var t = new Thing { raw = d }; object v; t.Id = Whole(d, "i") ?? 0; t.K = d.TryGetValue("k", out v) ? v as string ?? "" : ""; t.C = Hex(d.TryGetValue("c", out v) ? v as string : null, Colors.White); t.F = d.TryGetValue("f", out v) ? v as string : null; if (t.F != null && t.F.Length != 7) t.F = null; t.T = d.TryGetValue("t", out v) ? v as string ?? "" : ""; t.A = Whole(d, "a"); t.B = Whole(d, "b");
            try { if (d.TryGetValue("w", out v)) t.W = Num(v); if (d.TryGetValue("p", out v) && v is IEnumerable && !(v is string)) t.P = ((IEnumerable)v).Cast<object>().Select(Num).ToArray(); } catch (Exception) { t.P = new double[0]; } try { if (t.Turns && d.TryGetValue("r", out v) && v != null) t.R = Round(Num(v)); } catch (Exception) { } if (t.P.Length % 2 == 1) t.P = t.P.Take(t.P.Length - 1).ToArray();
            if (double.IsNaN(t.W) || t.W <= 0) t.W = 1; if (t.P.Any(x => double.IsNaN(x) || double.IsInfinity(x))) t.P = new double[0]; return t;
        }
        public static double Round(double r) { if (double.IsNaN(r) || double.IsInfinity(r)) return 0; r = Math.Round(r % 360, 1); if (r < 0) r += 360; r = Math.Round(r, 1); return r >= 360 ? 0 : r; }
        // Незнакомый вид записывается ровно таким, каким пришёл.
        public D Write()
        {
            var d = new D(raw); d["i"] = Id; if (!Known) return d; d["k"] = K; d["c"] = Hex(C); d["w"] = Math.Round(W, 2); d["p"] = P.Select(x => Math.Round(x, 1)).ToArray(); if (F != null) d["f"] = F; else d.Remove("f"); if (T.Length > 0) d["t"] = T; else d.Remove("t"); if (A.HasValue) d["a"] = A.Value; else d.Remove("a"); if (B.HasValue) d["b"] = B.Value; else d.Remove("b"); if (Turns) { double r = Round(R); if (r > 0) d["r"] = r; else d.Remove("r"); } return d;
        }
    }

    class Sketch
    {
        public string Id, Name = ""; public bool White; public long At; public List<Thing> Things = new List<Thing>(); D raw = new D();
        public static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 100 }; } }
        public static string NewId() { return "d" + Guid.NewGuid().ToString("N").Substring(0, 16); }
        public static Sketch Fresh() { return new Sketch { Id = NewId(), Name = "Рисунок " + DateTime.Now.ToString("dd.MM HH-mm"), At = Reminder.Ms(DateTime.UtcNow) }; }
        public static Sketch Read(string s)
        {
            D d; try { d = Json.DeserializeObject(s) as D; } catch (Exception) { d = null; } object v; if (d == null || !d.TryGetValue("items", out v) || !(v is object[])) throw new InvalidOperationException("Рисунок повреждён.");
            var k = new Sketch { raw = d, Id = d.ContainsKey("id") ? d["id"] as string : null, Name = d.ContainsKey("name") ? d["name"] as string ?? "" : "", White = d.ContainsKey("paper") && Equals(d["paper"], "white") }; try { k.At = d.TryGetValue("at", out v) ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0; } catch (Exception) { }
            var seen = new HashSet<int>(); foreach (object o in (object[])d["items"]) { var x = o as D; if (x == null) continue; Thing t = Thing.Read(x); if (!seen.Add(t.Id)) { int n = seen.Max() + 1; t = t.With(y => y.Id = n); seen.Add(n); } k.Things.Add(t); } return k;
        }
        public Sketch Copy(List<Thing> things) { var k = (Sketch)MemberwiseClone(); k.Things = things; return k; }
        public string Text()
        {
            var d = new D(raw); d["v"] = d.ContainsKey("v") ? d["v"] : 1; d["id"] = Id; d["name"] = Name; d["paper"] = White ? "white" : "dark"; d["at"] = At; Dictionary<int, Thing> map = Look.Map(Things);
            d["items"] = Things.Select(t => { double[] p = Look.Ends(t, map); return (p == t.P ? t : t.With(x => x.P = p)).Write(); }).ToArray(); return Json.Serialize(d);
        }
        // Сам рисунок без имени и времени: по нему видно, что прислали то же самое.
        public string Body() { return (White ? "w" : "d") + Json.Serialize(Things.Select(t => new SortedDictionary<string, object>(t.Write(), StringComparer.Ordinal)).ToArray()); }
    }

    // Как предметы выглядят и где они лежат.
    static class Look
    {
        public static readonly Color Dark = Color.FromRgb(0x0B, 0x10, 0x20), White = Colors.White; public static readonly Typeface Face = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static Brush Ink(Color c, double a = 1) { var b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * a), c.R, c.G, c.B)); b.Freeze(); return b; }
        static Pen Line(Color c, double w, double a = 1) { return new Pen(Ink(c, a), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; }
        static Pen Done(Pen p) { p.Freeze(); return p; }
        static Color Mix(Color c, double k) { return Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k)); }
        static Point At(double[] p, int i) { return new Point(p[2 * i], p[2 * i + 1]); }
        static Point Mid(Point a, Point b) { return new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2); }
        // Точки от a до z одной плавной линией через середины отрезков.
        static Geometry Path(double[] p, int a, int z)
        {
            int n = p.Length / 2; var g = new StreamGeometry(); using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(a == 0 ? At(p, 0) : Mid(At(p, a - 1), At(p, a)), false, false); for (int j = a; j <= z; j++) { if (j == n - 1) c.LineTo(At(p, j), true, true); else if (j == 0) c.LineTo(Mid(At(p, 0), At(p, 1)), true, true); else c.QuadraticBezierTo(At(p, j), Mid(At(p, j), At(p, j + 1)), true, true); }
            } g.Freeze(); return g;
        }
        public static FormattedText Words(string s, double size, Color c) { return new FormattedText(s.Replace("\r", ""), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, Math.Max(1, Math.Min(2000, size)), Ink(c), 1.0); }

        // dots: точки сетки листа. Ластик стирает рисунок, а сетка под ним остаётся.
        public static void Draw(DrawingContext d, Thing t, double[] p, bool white, Brush dots = null)
        {
            if (!t.Known) return; if (t.K == "erase" && dots != null) { foreach (Brush b in new[] { Ink(white ? White : Dark), dots }) if (p.Length == 2) d.DrawEllipse(b, null, At(p, 0), t.W / 2, t.W / 2); else d.DrawGeometry(null, new Pen(b, t.W) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Path(p, 0, p.Length / 2 - 1)); return; } int n = p.Length / 2; double w = t.W; Color c = t.K == "erase" ? (white ? White : Dark) : t.C;
            if (t.IsText) { if (t.T.Length == 0) return; if (t.R != 0) d.PushTransform(Spun(t.R, Pivot(t, p))); d.DrawText(Words(t.T, w, c), At(p, 0)); if (t.R != 0) d.Pop(); return; }
            if (t.IsFigure)
            {
                d.DrawGeometry(t.F == null ? null : Ink(Thing.Hex(t.F, c)), Done(Line(c, w)), Outline(t, p)); if (t.T.Length == 0) return; Color on = Letters(t); FormattedText f = Words(t.T, 16, on); f.TextAlignment = TextAlignment.Center; Point o = Pivot(t, p); if (t.R != 0) d.PushTransform(Spun(t.R, o)); d.DrawText(f, new Point(o.X, o.Y - f.Height / 2)); if (t.R != 0) d.Pop(); return;
            }
            if (t.IsLine)
            {
                Point a = At(p, 0), b = At(p, 1); Pen q = Done(Line(c, w)); d.DrawLine(q, a, b); if (t.K != "arrow" || a == b) return; double f = Math.Atan2(a.Y - b.Y, a.X - b.X), l = Math.Max(10, 3.5 * w), s = 28 * Math.PI / 180; foreach (double x in new[] { f - s, f + s }) d.DrawLine(q, b, new Point(b.X + l * Math.Cos(x), b.Y + l * Math.Sin(x))); return;
            }
            if (t.K == "spray") { d.DrawGeometry(Ink(c), null, Drops(t.Id, p, w)); return; }
            if (n == 1) { Point o = At(p, 0); if (t.K == "neon") { d.DrawEllipse(Ink(c, .1), null, o, w * 1.5, w * 1.5); d.DrawEllipse(Ink(c, .18), null, o, w, w); d.DrawEllipse(Ink(c, .35), null, o, w * .7, w * .7); d.DrawEllipse(Ink(Mix(c, .75)), null, o, w / 4, w / 4); } else d.DrawEllipse(Ink(c, t.K == "marker" ? .4 : 1), null, o, w / 2, w / 2); return; }
            if (t.K == "brush")
            {
                Func<int, double> k = j => w * Math.Min(1, .25 + .75 * Math.Min(j, n - 1 - j) / 6); for (int j = 0; j < n; ) { int z = j; while (z + 1 < n && Math.Abs(k(z + 1) - k(j)) < 1e-9) z++; d.DrawGeometry(null, Done(Line(c, k(j))), Path(p, j, z)); j = z + 1; } return;
            }
            if (t.K == "nib")
            {
                double e = w * .35; var g = new StreamGeometry { FillRule = FillRule.Nonzero }; using (StreamGeometryContext s = g.Open()) for (int j = 1; j < n; j++)
                {
                    Point a = At(p, j - 1), b = At(p, j); if (a == b) continue; bool turn = (b.X - a.X) + (b.Y - a.Y) < 0; double q = turn ? -e : e; s.BeginFigure(new Point(a.X + q, a.Y - q), true, true); s.LineTo(new Point(b.X + q, b.Y - q), false, false); s.LineTo(new Point(b.X - q, b.Y + q), false, false); s.LineTo(new Point(a.X - q, a.Y + q), false, false); // все кусочки обходим в одну сторону, иначе на пересечениях были бы дырки
                }
                g.Freeze(); d.DrawGeometry(Ink(c), Done(Line(c, Math.Max(.5, w * .06))), g); return;
            }
            Geometry line = Path(p, 0, n - 1); if (t.K == "neon") { d.DrawGeometry(null, Done(Line(c, 3 * w, .1)), line); d.DrawGeometry(null, Done(Line(c, 2 * w, .18)), line); d.DrawGeometry(null, Done(Line(c, 1.4 * w, .35)), line); d.DrawGeometry(null, Done(Line(Mix(c, .75), .5 * w)), line); return; }
            Pen u = Line(c, w, t.K == "marker" ? .4 : 1); if (t.K == "dash") { u.DashStyle = new DashStyle(new[] { 2.5, 2.0 }, 0); u.DashCap = PenLineCap.Round; } d.DrawGeometry(null, Done(u), line);
        }
        // Надпись на закрашенной фигуре тёмная или светлая, чтобы читалась.
        public static Color Letters(Thing t) { if (t.F == null) return t.C; Color f = Thing.Hex(t.F, t.C); return .299 * f.R + .587 * f.G + .114 * f.B > 150 ? Dark : White; }
        // Капли зависят только от номера предмета, поэтому на телефоне они лежат так же.
        static Geometry Drops(int id, double[] p, double w)
        {
            long s = id; double q = Math.Max(.5, w / 40); var size = new Size(q, q); var g = new StreamGeometry { FillRule = FillRule.Nonzero }; using (StreamGeometryContext c = g.Open())
                for (int j = 0; j < p.Length / 2; j++) for (int k = 0; k < 10; k++)
                {
                    s = (s * 1103515245 + 12345) & 0x7fffffff; double u1 = s / 2147483648.0; s = (s * 1103515245 + 12345) & 0x7fffffff; double f = 2 * Math.PI * s / 2147483648.0, r = w / 2 * Math.Sqrt(u1), x = p[2 * j] + r * Math.Cos(f), y = p[2 * j + 1] + r * Math.Sin(f);
                    c.BeginFigure(new Point(x + q, y), true, true); c.ArcTo(new Point(x - q, y), size, 0, false, SweepDirection.Clockwise, false, false); c.ArcTo(new Point(x + q, y), size, 0, false, SweepDirection.Clockwise, false, false);
                }
            g.Freeze(); return g;
        }
        public static Rect Box(double[] p) { double l = p[0], t = p[1], r = l, b = t; for (int i = 2; i + 1 < p.Length; i += 2) { l = Math.Min(l, p[i]); r = Math.Max(r, p[i]); t = Math.Min(t, p[i + 1]); b = Math.Max(b, p[i + 1]); } return new Rect(l, t, r - l, b - t); }
        // ---- поворот ----
        public static Transform Spun(double r, Point o) { var t = new RotateTransform(r, o.X, o.Y); t.Freeze(); return t; }
        public static Point Spin(Point q, Point o, double r) { if (r == 0) return q; double f = r * Math.PI / 180, s = Math.Sin(f), c = Math.Cos(f), x = q.X - o.X, y = q.Y - o.Y; return new Point(o.X + x * c - y * s, o.Y + x * s + y * c); }
        // Рамка предмета, как будто его не поворачивали, и её середина: вокруг неё он и повёрнут.
        public static Rect Own(Thing t, double[] p) { if (!t.IsText) return Box(p); FormattedText f = Words(t.T.Length == 0 ? " " : t.T, t.W, t.C); return new Rect(p[0], p[1], Math.Max(4, f.WidthIncludingTrailingWhitespace), Math.Max(4, f.Height)); }
        public static Point Pivot(Thing t, double[] p) { Rect r = Own(t, p); return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }
        // Место предмета вместе с толщиной линии и поворотом.
        public static Rect Bounds(Thing t, double[] p)
        {
            Rect r = Own(t, p); if (t.Turns) { if (t.R == 0) return r; Point o = Pivot(t, p); return Box(Corners(t, r).Select(c => Spin(c, o, t.R)).SelectMany(c => new[] { c.X, c.Y }).ToArray()); } double k = t.K == "neon" ? 1.5 : t.K == "arrow" ? 1.5 : .5; r.Inflate(t.W * k, t.W * k); return r;
        }
        static Point[] Corners(Thing t, Rect r)
        {
            double x = r.X + r.Width / 2, y = r.Y + r.Height / 2; if (t.K == "rhomb") return new[] { new Point(x, r.Top), new Point(r.Right, y), new Point(x, r.Bottom), new Point(r.Left, y) }; if (t.K == "tri") return new[] { new Point(x, r.Top), r.BottomRight, r.BottomLeft };
            if (t.K == "oval") return Enumerable.Range(0, 48).Select(i => new Point(x + r.Width / 2 * Math.Cos(i * Math.PI / 24), y + r.Height / 2 * Math.Sin(i * Math.PI / 24))).ToArray(); return new[] { r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft };
        }
        public static Geometry Outline(Thing t, double[] p)
        {
            Rect r = Box(p); Geometry g; if (t.K == "oval") g = new EllipseGeometry(r); else if (t.K == "rect") { double q = Math.Min(12, Math.Min(r.Width, r.Height) / 4); g = new RectangleGeometry(r, q, q); }
            else { var s = new StreamGeometry(); Point[] c = Corners(t, r); using (StreamGeometryContext x = s.Open()) { x.BeginFigure(c[0], true, true); x.PolyLineTo(c.Skip(1).ToArray(), true, true); } g = s; } if (t.R != 0) g.Transform = Spun(t.R, Pivot(t, p)); g.Freeze(); return g;
        }
        static double Away(Point q, Point a, Point b) { double dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy, u = l > 0 ? Math.Max(0, Math.Min(1, ((q.X - a.X) * dx + (q.Y - a.Y) * dy) / l)) : 0, x = q.X - a.X - u * dx, y = q.Y - a.Y - u * dy; return Math.Sqrt(x * x + y * y); }
        public static bool Inside(Thing t, Point q)
        {
            Rect r = Box(t.P); q = Spin(q, Center(t), -t.R); if (!r.Contains(q)) return false; Point[] c = Corners(t, r); bool yes = false; for (int i = 0, j = c.Length - 1; i < c.Length; j = i++) if ((c[i].Y > q.Y) != (c[j].Y > q.Y) && q.X < (c[j].X - c[i].X) * (q.Y - c[i].Y) / (c[j].Y - c[i].Y) + c[i].X) yes = !yes; return yes;
        }
        public static bool Hits(Thing t, double[] p, Point q, double near)
        {
            if (!t.Known) return false; Point was = q; if (t.Turns) q = Spin(q, Pivot(t, p), -t.R); Rect r = t.Turns ? Own(t, p) : Bounds(t, p); r.Inflate(near + t.W / 2, near + t.W / 2); if (!r.Contains(q)) return false; if (t.IsText) return true; double d = near + t.W / 2;
            if (t.IsFigure) { if ((t.F != null || t.T.Length > 0) && Inside(t, was)) return true; Point[] c = Corners(t, Box(p)); for (int i = 0; i < c.Length; i++) if (Away(q, c[i], c[(i + 1) % c.Length]) <= d) return true; return false; }
            if (p.Length == 2) return (q - At(p, 0)).Length <= d; for (int i = 1; i < p.Length / 2; i++) if (Away(q, At(p, i - 1), At(p, i)) <= d) return true; return false;
        }
        // Что лежит под точкой, начиная с верхнего. Пустая фигура берётся за край, а если под точкой больше ничего нет, то и за середину.
        public static Thing Under(List<Thing> l, Point q, double near)
        {
            Dictionary<int, Thing> map = Map(l); for (int i = l.Count - 1; i >= 0; i--) if (l[i].K != "erase" && Hits(l[i], Ends(l[i], map), q, near)) return l[i]; return Figure(l, q);
        }
        public static Thing Figure(List<Thing> l, Point q) { for (int i = l.Count - 1; i >= 0; i--) if (l[i].IsFigure && l[i].Known && Inside(l[i], q)) return l[i]; return null; }

        // ---- связи ----
        public static Dictionary<int, Thing> Map(IEnumerable<Thing> l) { var m = new Dictionary<int, Thing>(); foreach (Thing t in l) m[t.Id] = t; return m; }
        static Point Center(Thing t) { Rect r = Box(t.P); return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }
        // Точка на границе фигуры, куда смотрит луч из её центра.
        static Point Edge(Thing t, Point to) { Point o = Center(t); return Spin(Edge0(t, Spin(to, o, -t.R)), o, t.R); }
        static Point Edge0(Thing t, Point to)
        {
            Rect r = Box(t.P); Point o = Center(t); double dx = to.X - o.X, dy = to.Y - o.Y; if (Math.Abs(dx) + Math.Abs(dy) < 1e-6 || r.Width < .1 || r.Height < .1) return o; if (t.K == "oval") { double k = 1 / Math.Sqrt(4 * dx * dx / r.Width / r.Width + 4 * dy * dy / r.Height / r.Height); return new Point(o.X + dx * k, o.Y + dy * k); }
            Point[] c = Corners(t, r); double best = double.MaxValue; for (int i = 0; i < c.Length; i++) { Point a = c[i], b = c[(i + 1) % c.Length]; double ex = b.X - a.X, ey = b.Y - a.Y, z = dx * ey - dy * ex; if (Math.Abs(z) < 1e-9) continue; double u = ((a.X - o.X) * ey - (a.Y - o.Y) * ex) / z, v = ((a.X - o.X) * dy - (a.Y - o.Y) * dx) / z; if (u > 0 && v >= -1e-9 && v <= 1 + 1e-9 && u < best) best = u; } return best == double.MaxValue ? o : new Point(o.X + dx * best, o.Y + dy * best);
        }
        // Концы линии с учётом фигур, к которым она прикреплена. Нет связей: те же самые точки, без копии.
        public static double[] Ends(Thing t, Dictionary<int, Thing> map)
        {
            if (!t.A.HasValue && !t.B.HasValue || !t.IsLine || t.P.Length < 4) return t.P; Thing a = null, b = null; if (t.A.HasValue) map.TryGetValue(t.A.Value, out a); if (t.B.HasValue) map.TryGetValue(t.B.Value, out b); if (a != null && !(a.IsFigure && a.Known)) a = null; if (b != null && !(b.IsFigure && b.Known)) b = null; if (a == null && b == null) return t.P;
            Point s = At(t.P, 0), e = At(t.P, 1), sa = a != null ? Center(a) : s, eb = b != null ? Center(b) : e; if (a != null) s = Edge(a, eb); if (b != null) e = Edge(b, sa); return new[] { s.X, s.Y, e.X, e.Y };
        }
        public static byte[] Png(List<Thing> l, bool white)
        {
            Dictionary<int, Thing> map = Map(l); Rect all = Rect.Empty; foreach (Thing t in l) if (t.Known && t.K != "erase") all.Union(Bounds(t, Ends(t, map))); if (all.IsEmpty) throw new InvalidOperationException("рисунок пустой"); all.Inflate(40, 40);
            double k = Math.Min(2, 4000 / Math.Max(all.Width, all.Height)); int w = Math.Max(1, (int)Math.Ceiling(all.Width * k)), h = Math.Max(1, (int)Math.Ceiling(all.Height * k)); var v = new DrawingVisual(); using (DrawingContext d = v.RenderOpen())
            {
                d.DrawRectangle(Ink(white ? White : Dark), null, new Rect(0, 0, w, h)); d.PushTransform(new MatrixTransform(k, 0, 0, k, -all.X * k, -all.Y * k)); foreach (Thing t in l) Draw(d, t, Ends(t, map), white); d.Pop();
            }
            var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0))); using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); }
        }
    }

    // Рисунки лежат файлами в папке «Рисунки» рядом с программой, по одному на рисунок.
    static class SketchStore
    {
        public class Info { public string Id, Name, Rev, Sum; public long At, Size; public DateTime Time; }
        public static string Root = Path.GetDirectoryName(Config.Exe); public static string Dir { get { return Path.Combine(Root, "Рисунки"); } } static string Facts { get { return Path.Combine(Root, "Draw.json"); } }
        static readonly object gate = new object(); static readonly Dictionary<string, Info> known = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
        static readonly string[] Bad = { "con", "prn", "aux", "nul" };
        public static bool Good(string id) { return id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,64}\z") && !Bad.Contains(id.ToLowerInvariant()) && !Regex.IsMatch(id, @"\A(com|lpt)[0-9]\z", RegexOptions.IgnoreCase); }
        static string PathOf(string id) { if (!Good(id)) throw new InvalidOperationException("Такого рисунка нет."); return Path.Combine(Dir, id + ".json"); }
        public static string Hash(string s) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s)), 0, 12).Replace("-", "").ToLowerInvariant(); }
        public static bool Has(string id) { return Good(id) && File.Exists(PathOf(id)); }
        public static string Text(string id) { lock (gate) return File.ReadAllText(PathOf(id), Encoding.UTF8); }
        public static void Save(string id, string text) { lock (gate) { Directory.CreateDirectory(Dir); SongStore.Write(PathOf(id), text); } }
        public static List<Info> All()
        {
            var l = new List<Info>(); lock (gate)
            {
                if (!Directory.Exists(Dir)) return l; foreach (FileInfo f in new DirectoryInfo(Dir).GetFiles("*.json"))
                {
                    string id = Path.GetFileNameWithoutExtension(f.Name); if (!Good(id)) continue; Info x; if (known.TryGetValue(id, out x) && x.Time == f.LastWriteTimeUtc && x.Size == f.Length) { l.Add(x); continue; }
                    try { string s = File.ReadAllText(f.FullName, Encoding.UTF8); Sketch k = Sketch.Read(s); x = new Info { Id = id, Name = k.Name, Rev = Hash(s), Sum = Hash(k.Body()), At = k.At > 0 ? k.At : Reminder.Ms(f.LastWriteTimeUtc), Time = f.LastWriteTimeUtc, Size = f.Length }; known[id] = x; l.Add(x); } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (InvalidOperationException) { } // испорченный файл не трогаем и не показываем
                }
            }
            return l.OrderByDescending(x => x.At).ToList();
        }
        // Удалённый рисунок переезжает в подпапку.
        public static void Remove(string id)
        {
            lock (gate) { string p = PathOf(id); if (!File.Exists(p)) return; string bin = Path.Combine(Dir, "Удалённые"); Directory.CreateDirectory(bin); string to = Path.Combine(bin, id + ".json"); if (File.Exists(to)) to = Path.Combine(bin, id + " " + Guid.NewGuid().ToString("N").Substring(0, 6) + ".json"); File.Move(p, to); }
        }
        public static void Note(D d) { SongStore.Write(Facts, Sketch.Json.Serialize(d)); }
        public static D Notes() { try { if (File.Exists(Facts)) return Sketch.Json.Deserialize<D>(File.ReadAllText(Facts, Encoding.UTF8)); } catch (Exception) { } return null; } // без записи просто обычная кисть
    }

    // Правки, которые телефон прислал, пока рисунок открыт и там и здесь. Одни и те же правки можно наложить дважды: выйдет то же самое.
    class Lay
    {
        public readonly Dictionary<int, Thing> Items = new Dictionary<int, Thing>(); public readonly HashSet<int> Gone = new HashSet<int>(); public List<int> Order; public bool? White; public string Name;
        public bool Empty { get { return Items.Count == 0 && Gone.Count == 0 && Order == null && White == null && Name == null; } }
        static IEnumerable<object> All(D q, string k) { object v; return q.TryGetValue(k, out v) && v is IEnumerable && !(v is string) ? ((IEnumerable)v).Cast<object>() : new object[0]; }
        public static Lay Read(D q, string key = "items")
        {
            var a = new Lay(); object v; try
            {
                foreach (object o in All(q, key)) { var d = (D)o; int i = Convert.ToInt32(d["i"], CultureInfo.InvariantCulture); a.Items[i] = Thing.Read(d); } if (key != "items") return a; foreach (object o in All(q, "gone")) a.Gone.Add(Convert.ToInt32(o, CultureInfo.InvariantCulture));
                if (q.TryGetValue("order", out v) && v != null) a.Order = All(q, "order").Select(o => Convert.ToInt32(o, CultureInfo.InvariantCulture)).Distinct().ToList();
            }
            catch (Exception) { throw new InvalidOperationException("Правки рисунка не разобрались."); }
            if (q.TryGetValue("paper", out v) && v is string) a.White = (string)v == "white"; if (q.TryGetValue("name", out v) && v is string && ((string)v).Trim().Length > 0) a.Name = ((string)v).Trim(); return a;
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Thing, string> marks = new System.Runtime.CompilerServices.ConditionalWeakTable<Thing, string>();
        // Предмет одной строкой: по ней видно, изменился ли он.
        public static string Mark(Thing t) { return marks.GetValue(t, x => Sketch.Json.Serialize(new SortedDictionary<string, object>(x.Write(), StringComparer.Ordinal))); }
        // here: что есть в рисунке сейчас. Прежние виды из отмены получают новые предметы телефона, но не те, что здесь нарисовали позже.
        public List<Thing> On(List<Thing> l, HashSet<int> here = null)
        {
            bool any = false; var to = new List<Thing>(l.Count + Items.Count); var met = new HashSet<int>(); foreach (Thing t in l) { met.Add(t.Id); Thing n; if (Gone.Contains(t.Id)) any = true; else if (Items.TryGetValue(t.Id, out n) && Mark(n) != Mark(t)) { to.Add(n); any = true; } else to.Add(t); }
            foreach (Thing t in Items.Values) if (!met.Contains(t.Id) && !Gone.Contains(t.Id) && (here == null || !here.Contains(t.Id))) { to.Add(t); any = true; }
            if (Order != null) { Dictionary<int, Thing> map = Look.Map(to); var row = new Queue<Thing>(Order.Where(map.ContainsKey).Select(i => map[i])); var known = new HashSet<int>(Order); for (int i = 0; i < to.Count; i++) if (known.Contains(to[i].Id)) { Thing t = row.Dequeue(); if (t != to[i]) any = true; to[i] = t; } }
            return any ? to : l;
        }
    }

    // Те же рисунки на телефоне. Каждая правка приходит с отпечатком (base) того, от чего её сделали: если на компьютере рисунок с тех пор изменили, останутся оба.
    static class SketchLink
    {
        static string S(D q, string k) { object v; return q.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
        static Exception No(string s) { return new InvalidOperationException(s); }
        static T Ui<T>(Func<T> f) { return Application.Current.Dispatcher.Invoke(f, DispatcherPriority.Normal, CancellationToken.None, TimeSpan.FromSeconds(25)); }
        public static D Phone(string act, D q)
        {
            string id = S(q, "id"); if (act == "list") return new D { { "items", SketchStore.All().Select(x => new D { { "id", x.Id }, { "name", x.Name }, { "at", x.At }, { "rev", x.Rev } }).ToList() } };
            if (act == "get") { if (!SketchStore.Has(id)) throw No("Этого рисунка уже нет."); string s = SketchStore.Text(id); return new D { { "id", id }, { "rev", SketchStore.Hash(s) }, { "doc", s } }; }
            if (act == "save") { string doc = S(q, "doc"); if (doc.Length > 8000000) throw No("Рисунок слишком большой."); if (!SketchStore.Good(id)) throw No("Рисунок не сохранился: неверный номер."); Sketch k = Sketch.Read(doc); if (k.Id != id) { k.Id = id; doc = k.Text(); } return Ui(() => Save(id, S(q, "base"), doc, k)); }
            if (act == "live") { Lay a = Lay.Read(q), g = Lay.Read(q, "draft"); string rev = S(q, "rev"); return Ui(() => { if (!a.Empty || g.Items.Count > 0) DrawWindow.Follow(id); DrawWindow w = DrawWindow.Of(id); if (w == null) return Live(id, rev, a); w.Ghost(g); D r; try { r = Live(id, rev, a); } finally { w.Ghosts(); } List<Thing> own = w.Draft; if (own.Count > 0) r["draft"] = own.Select(t => t.Write()).ToList(); return r; }); }
            if (act == "ai" || act == "aistate" || act == "aistop") return DrawAi.Phone(act, q, Lay.Read(q).Items.Values.ToList()); if (act == "state") return Ui(() => DrawWindow.Remote("", 0)); if (act == "spin") { double by; object v; if (!q.TryGetValue("by", out v) || !double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out by) || double.IsNaN(by) || Math.Abs(by) > 14400) throw No("Не поняла поворот."); return Ui(() => DrawWindow.Remote(S(q, "ring"), by)); }
            if (act == "drop") return Ui(() => Drop(id, S(q, "base"))); if (act == "open") return Ui(() => { if (id.Length > 0 && !SketchStore.Has(id)) throw No("Этого рисунка на компьютере нет."); App.ShowDraw(id.Length > 0 ? id : null); return new D(); }); throw No("Эта версия NeoRing так не умеет.");
        }
        // ---- рисуют сразу на телефоне и на компьютере ----
        // Телефон раз в полсекунды, а пока рисуют чаще, присылает свои правки и отпечаток (rev) вида, от которого их сделал, а в ответ получает чужие.
        class Shot
        {
            public string Id, Rev; public Sketch K; public DateTime Time; public long Size; public Dictionary<int, Thing> Map; public Dictionary<int, string> Marks = new Dictionary<int, string>(); public int[] Order;
            public Shot(Sketch k) { K = k; Map = new Dictionary<int, Thing>(); Dictionary<int, Thing> all = Look.Map(k.Things); foreach (Thing t in k.Things) { double[] p = Look.Ends(t, all); Thing x = p == t.P ? t : t.With(y => y.P = p); Map[t.Id] = x; Marks[t.Id] = Lay.Mark(x); } Order = k.Things.Select(t => t.Id).ToArray(); }
            public bool Same(Shot o) { return K.White == o.K.White && K.Name == o.K.Name && Order.SequenceEqual(o.Order) && Order.All(i => Marks[i] == o.Marks[i]); }
        }
        static readonly List<Shot> shots = new List<Shot>(); // последние виды, которые знает телефон
        static Shot Keep(Shot s, string id, string rev) { var f = new FileInfo(Path.Combine(SketchStore.Dir, id + ".json")); s.Id = id; s.Rev = rev; s.Time = f.LastWriteTimeUtc; s.Size = f.Length; shots.RemoveAll(x => x.Id == id && x.Rev == rev); shots.Add(s); if (shots.Count > 24) shots.RemoveAt(0); return s; }
        static Shot OnDisk(string id)
        {
            if (!SketchStore.Has(id)) return null; var f = new FileInfo(Path.Combine(SketchStore.Dir, id + ".json")); Shot s = shots.LastOrDefault(x => x.Id == id); if (s != null && s.Time == f.LastWriteTimeUtc && s.Size == f.Length) return s;
            string text = SketchStore.Text(id); Sketch k = Sketch.Read(text); k.Id = id; return Keep(new Shot(k), id, SketchStore.Hash(text));
        }
        static D Live(string id, string rev, Lay a)
        {
            DrawWindow w = DrawWindow.Of(id); if (w != null) w.Quiet1(); if (!SketchStore.Has(id) && (w == null || w.Blank)) throw No("Этого рисунка уже нет.");
            Shot now = OnDisk(id), was = shots.LastOrDefault(x => x.Id == id && x.Rev == rev); Sketch k = null; if (w != null) k = w.Join(a);
            else if (!a.Empty) { List<Thing> l = a.On(now.K.Things); if (l != now.K.Things || a.White.HasValue && a.White != now.K.White || a.Name != null && a.Name != now.K.Name) { k = now.K.Copy(l); if (a.White.HasValue) k.White = a.White.Value; if (a.Name != null) k.Name = a.Name; k.At = Reminder.Ms(DateTime.UtcNow); } }
            if (k != null) { string text = k.Text(); SketchStore.Save(id, text); if (w != null) w.Joined(); now = Keep(new Shot(k), id, SketchStore.Hash(text)); }
            D r = Fine(id, now.Rev); if (now.Rev == rev) return r; if (was == null) { r["doc"] = SketchStore.Text(id); return r; }
            Sketch mine = was.K.Copy(a.On(was.K.Things)); if (a.White.HasValue) mine.White = a.White.Value; if (a.Name != null) mine.Name = a.Name; if (new Shot(mine).Same(now)) return r;
            string m; r["items"] = now.Order.Where(i => !was.Marks.TryGetValue(i, out m) || m != now.Marks[i]).Select(i => now.Map[i].Write()).ToList(); r["gone"] = was.Order.Where(i => !now.Marks.ContainsKey(i)).ToList(); r["order"] = now.Order; r["paper"] = now.K.White ? "white" : "dark"; r["name"] = now.K.Name; return r;
        }
        static void Settle(DrawWindow w) { if (w != null && !w.Settle()) throw No("Рисунок сейчас меняют на компьютере. Попробуйте ещё раз."); }
        static D Save(string id, string rev, string doc, Sketch k)
        {
            DrawWindow w = DrawWindow.Of(id); Settle(w); if (SketchStore.Has(id))
            {
                string old = SketchStore.Text(id), now = SketchStore.Hash(old); if (old == doc) return Fine(id, now); Sketch was = null; try { was = Sketch.Read(old); } catch (InvalidOperationException) { } string body = SketchStore.Hash(k.Body()); if (was != null && was.Name == k.Name && SketchStore.Hash(was.Body()) == body) return Fine(id, now);
                if (now != rev)
                {
                    SketchStore.Info twin = SketchStore.All().FirstOrDefault(x => x.Id != id && x.Sum == body && x.Name.EndsWith(" (с телефона)")); D r = Fine(id, now); if (twin != null) { r["copy"] = twin.Id; return r; } // просьбу повторили
                    k.Id = Sketch.NewId(); k.Name += " (с телефона)"; SketchStore.Save(k.Id, k.Text()); r["copy"] = k.Id; return r;
                }
            }
            SketchStore.Save(id, doc); if (w != null) w.Renew(k); return Fine(id, SketchStore.Hash(doc));
        }
        static D Fine(string id, string rev) { return new D { { "id", id }, { "rev", rev } }; }
        static D Drop(string id, string rev)
        {
            DrawWindow w = DrawWindow.Of(id); Settle(w); if (!SketchStore.Has(id)) return new D(); if (SketchStore.Hash(SketchStore.Text(id)) != rev) return new D { { "kept", true } }; SketchStore.Remove(id); if (w != null) w.Dropped(); return new D();
        }
    }
}
