// Карта игры: что лежит в assets/map.json. Её рисует редактор (MapCanvas, EngineWindow), а читает игра (GameMap.java).
// Метры, ось y вверх, поворот в градусах против часовой стрелки. Меняя запись здесь, меняйте и GameMap.java.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    // Фигура на карте. Не меняется: правка делает копию, поэтому отмена хранит просто прежние списки.
    class MapItem
    {
        public string Id = "", S = "box", Role = "wall", C = "#1C8FB0"; // S: вид фигуры, Role: что она делает в игре
        public double X, Y, W = 1, H = 1, A, Z, T = 1; // X, Y: середина; Z и T: низ и высота в 3D
        public double Dx, Dy, Sp = 2; // для Role = move: куда ездит от своего места и с какой скоростью
        public static readonly string[][] Shapes = { new[] { "box", "Прямоугольник" }, new[] { "tri", "Треугольник" }, new[] { "wedge", "Уголок" }, new[] { "ball", "Круг" }, new[] { "hex", "Шестиугольник" }, new[] { "star", "Звезда" }, new[] { "ramp", "Горка 3D" } };
        public static readonly string[][] Roles = { new[] { "wall", "Стоит на месте" }, new[] { "fall", "Падает и толкается" }, new[] { "move", "Ездит туда и обратно" }, new[] { "jump", "Подбрасывает" }, new[] { "ice", "Скользкая" }, new[] { "water", "Вода" }, new[] { "coin", "Собрать" }, new[] { "foe", "Враг, ходит" }, new[] { "hurt", "Ранит" }, new[] { "goal", "Выход с уровня" }, new[] { "decor", "Просто украшение" } };
        public MapItem With(Action<MapItem> change) { var t = (MapItem)MemberwiseClone(); change(t); return t; }
        public static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 10); }
        public static double Turned(double a) { if (double.IsNaN(a) || double.IsInfinity(a)) return 0; a = Math.Round(a % 360, 1); if (a < 0) a += 360; return a >= 360 ? 0 : a; }
        public bool Round { get { return S == "ball" || S == "star"; } }
        static readonly Point[] Box = { new Point(-.5, -.5), new Point(.5, -.5), new Point(.5, .5), new Point(-.5, .5) }, Tri = { new Point(-.5, -.5), new Point(.5, -.5), new Point(0, .5) }, Wedge = { new Point(-.5, -.5), new Point(.5, -.5), new Point(.5, .5) };
        static readonly Point[] Hex = Enumerable.Range(0, 6).Select(i => new Point(Math.Cos(i * Math.PI / 3) / 2, Math.Sin(i * Math.PI / 3) / 2)).ToArray(), Ball = Enumerable.Range(0, 32).Select(i => new Point(Math.Cos(i * Math.PI / 16) / 2, Math.Sin(i * Math.PI / 16) / 2)).ToArray(), Star = Enumerable.Range(0, 10).Select(i => { double r = i % 2 == 0 ? .5 : .21, a = Math.PI / 2 + i * Math.PI / 5; return new Point(Math.Cos(a) * r, Math.Sin(a) * r); }).ToArray();
        // Углы фигуры на карте, с учётом размера и поворота.
        public Point[] Points()
        {
            Point[] u = S == "tri" ? Tri : S == "wedge" ? Wedge : S == "hex" ? Hex : S == "ball" ? Ball : S == "star" ? Star : Box; double a = A * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            return u.Select(p => { double x = p.X * W, y = p.Y * H; return new Point(X + x * c - y * s, Y + x * s + y * c); }).ToArray();
        }
        public Rect Bounds() { var p = Points(); double l = p.Min(q => q.X), b = p.Min(q => q.Y); return new Rect(l, b, p.Max(q => q.X) - l, p.Max(q => q.Y) - b); } // Rect.Top здесь нижний край
        // Попадает ли место карты в фигуру; near: сколько метров прибавить вокруг, чтобы легче взять мелкую.
        public bool Hit(double x, double y, double near)
        {
            double a = -A * Math.PI / 180, dx = x - X, dy = y - Y, px = dx * Math.Cos(a) - dy * Math.Sin(a), py = dx * Math.Sin(a) + dy * Math.Cos(a); if (Math.Abs(px) > W / 2 + near || Math.Abs(py) > H / 2 + near) return false; if (S == "box" || S == "ramp" || Math.Min(W, H) < near * 4) return true;
            var p = Points(); bool inside = false; for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) if (p[i].Y > y != p[j].Y > y && x < (p[j].X - p[i].X) * (y - p[i].Y) / (p[j].Y - p[i].Y) + p[i].X) inside = !inside; return inside;
        }
        static double Num(D d, string k, double or) { object v; if (!d.TryGetValue(k, out v) || v == null) return or; try { double x = Convert.ToDouble(v, CultureInfo.InvariantCulture); return double.IsNaN(x) || double.IsInfinity(x) ? or : x; } catch (Exception) { return or; } }
        internal static double In(D d, string k, double or, double a, double b) { return Math.Max(a, Math.Min(b, Num(d, k, or))); }
        internal static string Str(D d, string k, string or) { object v; return d.TryGetValue(k, out v) && v is string ? (string)v : or; }
        internal static string One(string[][] all, string s, string or) { return all.Any(x => x[0] == s) ? s : or; }
        internal static string Hue(string s, string or) { return s != null && System.Text.RegularExpressions.Regex.IsMatch(s, @"\A#[0-9A-Fa-f]{6}\z") ? s : or; }
        public static MapItem Read(D d)
        {
            var t = new MapItem { Id = Str(d, "i", ""), S = One(Shapes, Str(d, "s", ""), "box"), Role = One(Roles, Str(d, "role", ""), "wall"), C = Hue(Str(d, "c", ""), "#1C8FB0"), X = In(d, "x", 0, -5000, 5000), Y = In(d, "y", 0, -5000, 5000), W = In(d, "w", 1, .05, 2000), H = In(d, "h", 1, .05, 2000), A = Turned(Num(d, "a", 0)), Z = In(d, "z", 0, -100, 500), T = In(d, "t", 1, .05, 500), Dx = In(d, "dx", 0, -500, 500), Dy = In(d, "dy", 0, -500, 500), Sp = In(d, "sp", 2, .05, 50) };
            if (t.Id.Length == 0) t.Id = NewId(); return t;
        }
        internal static double Cut(double x) { return Math.Round(x, 3); }
        public D Write() { var d = new D { { "i", Id }, { "s", S }, { "role", Role }, { "x", Cut(X) }, { "y", Cut(Y) }, { "w", Cut(W) }, { "h", Cut(H) }, { "a", Cut(A) }, { "c", C }, { "z", Cut(Z) }, { "t", Cut(T) } }; if (Role == "move" || Role == "foe") { d["dx"] = Cut(Dx); d["dy"] = Cut(Dy); d["sp"] = Cut(Sp); } return d; }
    }

    class MapHero
    {
        public string Kind = "ball", Cam = "third"; public double X = 2, Y = 2, A;
        public static readonly string[][] Kinds = { new[] { "ball", "Шарик" }, new[] { "man", "Человечек" }, new[] { "owl", "Совёнок" }, new[] { "car", "Машина" } };
        public MapHero With(Action<MapHero> change) { var t = (MapHero)MemberwiseClone(); change(t); return t; }
    }

    // Один уровень.
    class MapLevel
    {
        public string Name = "Уровень 1", View = "side", Sky = "#0A1020", Ground = "#1B3550"; public double W = 40, H = 20, Gravity = 14; public MapHero Hero = new MapHero(); public List<MapItem> Items = new List<MapItem>();
        public static readonly string[][] Views = { new[] { "side", "2D сбоку" }, new[] { "top", "2D сверху" }, new[] { "3d", "3D" } };
        public MapLevel Copy() { var t = (MapLevel)MemberwiseClone(); t.Items = new List<MapItem>(Items); return t; } // Hero и фигуры не меняются на месте
        // Первый уровень: немного земли, игрок и выход, чтобы сразу было что запустить.
        public static MapLevel Fresh(string view, string name)
        {
            var m = new MapLevel { Name = name, View = view }; Action<string, string, double, double, double, double, string> add = (s, role, x, y, w, h, c) => m.Items.Add(new MapItem { Id = MapItem.NewId(), S = s, Role = role, X = x, Y = y, W = w, H = h, C = c, T = role == "goal" ? 3 : 1 });
            if (view == "side") { add("box", "wall", 20, .5, 40, 1, "#1C6E8C"); add("box", "wall", 11, 3, 4, .4, "#1C8FB0"); add("wedge", "wall", 18, 1.75, 3, 1.5, "#1C8FB0"); add("ball", "coin", 11, 4.2, .6, .6, "#FFD34E"); add("box", "goal", 37, 2.5, 1, 3, "#7CFF6B"); m.Hero = new MapHero { X = 3, Y = 2 }; }
            else { add("box", "wall", 12, 10, 1, 8, "#1C8FB0"); add("tri", "wall", 22, 6, 3, 3, "#9A8CFF"); add("ball", "coin", 18, 12, .8, .8, "#FFD34E"); add("box", "goal", 36, 10, 2, 2, "#7CFF6B"); m.Hero = new MapHero { X = 4, Y = 10 }; }
            return m;
        }
        public static MapLevel Read(D d)
        {
            var m = new MapLevel { Name = MapItem.Str(d, "name", "Уровень"), View = MapItem.One(Views, MapItem.Str(d, "view", ""), "side"), Sky = MapItem.Hue(MapItem.Str(d, "sky", ""), "#0A1020"), Ground = MapItem.Hue(MapItem.Str(d, "ground", ""), "#1B3550"), W = MapItem.In(d, "w", 40, 5, 1000), H = MapItem.In(d, "h", 20, 5, 1000), Gravity = MapItem.In(d, "gravity", 14, 0, 60) }; if (m.Name.Length > 60) m.Name = m.Name.Substring(0, 60);
            object v; var h = d.TryGetValue("hero", out v) ? v as D : null; if (h != null) m.Hero = new MapHero { Kind = MapItem.One(MapHero.Kinds, MapItem.Str(h, "kind", ""), "ball"), Cam = MapItem.One(GameStart.Views, MapItem.Str(h, "cam", ""), "third"), X = MapItem.In(h, "x", 2, -5000, 5000), Y = MapItem.In(h, "y", 2, -5000, 5000), A = MapItem.Turned(MapItem.In(h, "a", 0, -100000, 100000)) };
            var seen = new HashSet<string>(); if (d.TryGetValue("items", out v) && v is object[]) foreach (object o in (object[])v) { var x = o as D; if (x == null) continue; var t = MapItem.Read(x); if (!seen.Add(t.Id)) { t.Id = MapItem.NewId(); seen.Add(t.Id); } m.Items.Add(t); if (m.Items.Count >= 3000) break; } return m;
        }
        public D Write() { return new D { { "name", Name }, { "view", View }, { "sky", Sky }, { "ground", Ground }, { "w", MapItem.Cut(W) }, { "h", MapItem.Cut(H) }, { "gravity", MapItem.Cut(Gravity) }, { "hero", new D { { "kind", Hero.Kind }, { "cam", Hero.Cam }, { "x", MapItem.Cut(Hero.X) }, { "y", MapItem.Cut(Hero.Y) }, { "a", MapItem.Cut(Hero.A) } } }, { "items", Items.Select(i => i.Write()).ToArray() } }; }
    }

    // Все уровни одной игры. On: «Играть» запускает карту, а не готовую сцену с кодом.
    class MapBook
    {
        public bool On = true; public List<MapLevel> Maps = new List<MapLevel>(); static readonly UTF8Encoding utf = new UTF8Encoding(false);
        public static string PathOf(Game g) { return Path.Combine(g.Dir, "assets", "map.json"); }
        public static bool Has(Game g) { return !g.Far && File.Exists(PathOf(g)); }
        public static MapBook Read(string s)
        {
            D d; try { d = Sketch.Json.DeserializeObject(s) as D; } catch (Exception) { d = null; } object v; if (d == null || !d.TryGetValue("maps", out v) || !(v is object[])) throw new InvalidOperationException("Карта игры повреждена. Файл assets/map.json не тронут.");
            var b = new MapBook { Maps = ((object[])v).OfType<D>().Select(MapLevel.Read).Take(200).ToList() }; b.On = !(d.TryGetValue("on", out v) && v is bool) || (bool)v; if (b.Maps.Count == 0) b.Maps.Add(MapLevel.Fresh("side", "Уровень 1")); return b;
        }
        public static MapBook Load(Game g) { if (Has(g)) return Read(File.ReadAllText(PathOf(g), Encoding.UTF8)); var b = new MapBook { On = GameStart.Stock(g) }; /* свою игру карта сама не подменяет */ b.Maps.Add(MapLevel.Fresh(GameStart.Solid(g.Dim) ? "3d" : "side", "Уровень 1")); if (g.Dim == "race") b.Maps[0].Hero = b.Maps[0].Hero.With(h => h.Kind = "car"); return b; }
        public string Text() { return Sketch.Json.Serialize(new D { { "v", 1 }, { "on", On }, { "maps", Maps.Select(m => m.Write()).ToArray() } }); }
        public void Save(Game g) { Directory.CreateDirectory(Path.GetDirectoryName(PathOf(g))); SongStore.Write(PathOf(g), Text()); }
    }
}
