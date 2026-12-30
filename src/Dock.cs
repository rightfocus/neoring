// Ряды кнопок под кольцом: у каждой кнопки своя ячейка, её меняют мышью. Лежит в Dock.json рядом с программой.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace NeoRing
{
    // Glyph, Name, Type, Target заполнены у гостей: у кнопок, которые перенесли сюда из кольца.
    class Nook { public int Col, Row; public string Glyph, Name, Type, Target; public Item Item { get { return new Item(Glyph, Name ?? "", Type, Target ?? ""); } } public Nook At(int c, int r) { return new Nook { Col = c, Row = r, Glyph = Glyph, Name = Name, Type = Type, Target = Target }; } public bool Same(Nook c) { return c.Col == Col && c.Row == Row; } }

    static class Dock1
    {
        public const int Side = 6, Pitch = 62; // Side: сколько ячеек по бокам от середины; Pitch: высота ряда
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Dock.json"); static Dictionary<string, Nook> now; public static event Action Changed;
        static Dictionary<string, Nook> First()
        {
            var d = new Dictionary<string, Nook>(); string[] row = { "act", "build", "plans", "code", "create", "gear", "bell", "coins", "lens" }; for (int i = 0; i < row.Length; i++) d[row[i]] = new Nook { Col = i - 4 }; d["tidy"] = new Nook { Col = -4, Row = 1 }; d["toys"] = new Nook { Col = -3, Row = 1 }; d["tone"] = new Nook { Col = -2, Row = 1 }; return d;
        }
        public static readonly Dictionary<string, Nook> Usual = First();
        public static double X(int col) { return col == 0 ? 0 : Math.Sign(col) * (12 + 60 * Math.Abs(col)); }
        public static Dictionary<string, Nook> Now
        {
            get
            {
                if (now != null) return now; Dictionary<string, Nook> l = null;
                try { if (File.Exists(FilePath)) l = new JavaScriptSerializer().Deserialize<Dictionary<string, Nook>>(File.ReadAllText(FilePath, Encoding.UTF8)); } catch (Exception) { } // ряды не прочитались: кнопки стоят как обычно
                return now = Whole(l ?? new Dictionary<string, Nook>());
            }
        }
        // ---- кольцо и поле под ним ----
        // Обычные кнопки поля, у которых есть действие и для кольца. Плюс всегда остаётся под кольцом: вокруг него строится весь ряд.
        static readonly string[][] Kin = { new[] { "act", "act", "\uE945", "Выполнить действия" }, new[] { "build", "sessions", "\uE756", "Сессии" }, new[] { "plans", "templates", "\uE81E", "Шаблоны действий" }, new[] { "code", "change", "\uE943", "Изменить NeoRing" }, new[] { "gear", "settings", "\uE713", "Настройки" }, new[] { "bell", "remind", "\uEA8F", "Напоминания" }, new[] { "coins", "crypto", "\uE8D4", "Криптовалюты" }, new[] { "lens", "webcam", "\uE714", "ВебКамера" }, new[] { "tidy", "tidy", "\uE737", "Оптимизировать окна" }, new[] { "toys", "games", "\uE7FC", "Создание игр" }, new[] { "tone", "sounds", "\uE767", "Генерация звуков" } };
        static readonly HashSet<string> gone = new HashSet<string>(); const string Guest = "+", Mark = "*", Ball = "*2", Frame = "*3", Bag = "*4"; // Ball: то же для «Настольного тенниса». gone: обычные кнопки, которые сейчас в кольце. Mark: «Память» уже ставили сюда сами, второй раз не надо
        public static bool Here(string id) { return Now.ContainsKey(id); }
        // Чем станет кнопка поля в кольце. null: её переносить нельзя.
        public static Item ForRing(string id) { Nook n; if (Now.TryGetValue(id, out n) && n.Type != null) return n.Item; string[] k = Kin.FirstOrDefault(x => x[0] == id); return k == null ? null : new Item(k[2], k[3], k[1], ""); }
        // Кнопка ушла в кольцо.
        public static void Take(string id) { var l = Copy(); if (!l.Remove(id)) return; bool usual = Usual.ContainsKey(id); if (usual) gone.Add(id); try { Keep(Whole(l)); } catch (Exception) { if (usual) gone.Remove(id); throw; } Tell(); }
        // Кнопка пришла из кольца. Если такая здесь уже есть, она просто встаёт на указанное место.
        public static string Add(Item i, Nook to)
        {
            var l = Copy(); string[] k = i.Type == "run" ? null : Kin.FirstOrDefault(x => x[1] == i.Type); string id = k != null ? k[0] : l.Where(x => x.Value.Type == i.Type && (i.Type != "run" || x.Value.Target == i.Target)).Select(x => x.Key).FirstOrDefault() ?? Guest + Guid.NewGuid().ToString("N").Substring(0, 8);
            Nook n = k != null ? new Nook() : new Nook { Glyph = i.Glyph, Name = i.Name, Type = i.Type, Target = i.Target }; l.Remove(id); if (to == null) to = Free(l, new Nook { Col = 0, Row = 1 }); Move1(l, id, n.At(to.Col, to.Row)); bool was = gone.Remove(id); try { Keep(Whole(l)); } catch (Exception) { if (was) gone.Add(id); throw; } Tell(); return id;
        }
        // Место занято: прежняя кнопка отходит в ближайшую свободную ячейку.
        static void Move1(Dictionary<string, Nook> l, string id, Nook to) { string other = l.Where(x => x.Value.Same(to)).Select(x => x.Key).FirstOrDefault(); l[id] = to; if (other != null && other != id) { Nook f = Free(l, to); l[other] = l[other].At(f.Col, f.Row); } }
        static Nook Free(Dictionary<string, Nook> l, Nook near) { var all = new List<Nook>(); for (int r = 0; r < 10; r++) for (int c = -4; c <= 4; c++) all.Add(new Nook { Col = c, Row = r }); return all.Where(c => !l.Values.Any(c.Same)).OrderBy(c => Math.Abs(c.Col - near.Col) + 1.5 * Math.Abs(c.Row - near.Row) + (c.Row < near.Row ? .1 : 0)).First(); }
        static Dictionary<string, Nook> Copy() { return Now.ToDictionary(x => x.Key, x => x.Value.At(x.Value.Col, x.Value.Row)); } static void Tell() { Action c = Changed; if (c != null) c(); }
        static bool Known(string id, Nook n) { return Usual.ContainsKey(id) || id.StartsWith(Guest) && !string.IsNullOrEmpty(n.Glyph) && Config.Types.Any(t => t[0] == n.Type && t[0] != "none"); }
        // Каждой кнопке ровно одна ячейка: новая кнопка или испорченная запись встаёт на обычное место, а если занято, в свободное.
        static Dictionary<string, Nook> Whole(Dictionary<string, Nook> l)
        {
            var d = new Dictionary<string, Nook>(); Func<Nook, bool> free = c => !d.Values.Any(c.Same);
            if (now == null || l.Count == 0) { gone.Clear(); foreach (var x in l) if (x.Value != null && x.Value.Row == -1 && x.Key != "create" && Usual.ContainsKey(x.Key)) gone.Add(x.Key); }
            foreach (var x in l) if (x.Value != null && Known(x.Key, x.Value) && !gone.Contains(x.Key) && Math.Abs(x.Value.Col) <= Side && x.Value.Row >= 0 && x.Value.Row < 10 && free(x.Value)) d[x.Key] = x.Value.At(x.Value.Col, x.Value.Row);
            foreach (var x in Usual.Where(u => !d.ContainsKey(u.Key) && !gone.Contains(u.Key))) d[x.Key] = free(x.Value) ? new Nook { Col = x.Value.Col, Row = x.Value.Row } : Free(d, x.Value);
            foreach (var x in l) if (x.Value != null && !d.ContainsKey(x.Key) && !gone.Contains(x.Key) && Known(x.Key, x.Value)) { Nook c = Free(d, x.Value); d[x.Key] = x.Value.At(c.Col, c.Row); }
            if (now == null && !l.ContainsKey(Mark) || l.Count == 0) if (!d.Values.Any(x => x.Type == "memory")) { Nook c = Free(d, new Nook { Col = -1, Row = 1 }); d[Guest + "memory"] = new Nook { Col = c.Col, Row = c.Row, Glyph = "\uE8F1", Name = "Память", Type = "memory", Target = "" }; }
            if (now == null && !l.ContainsKey(Ball) || l.Count == 0) if (!d.Values.Any(x => x.Type == "tennis")) { Nook c = Free(d, new Nook { Row = 1 }); d[Guest + "tennis"] = new Nook { Col = c.Col, Row = c.Row, Glyph = "\uEFF8", Name = "Настольный теннис", Type = "tennis", Target = "" }; }
            if (now == null && !l.ContainsKey(Frame) || l.Count == 0) if (!d.Values.Any(x => x.Type == "widget")) { Nook c = Free(d, new Nook { Col = 1, Row = 1 }); d[Guest + "widget"] = new Nook { Col = c.Col, Row = c.Row, Glyph = "\uE78B", Name = "Окошко с программой", Type = "widget", Target = "" }; }
            if (now == null && !l.ContainsKey(Bag) || l.Count == 0) if (!d.Values.Any(x => x.Type == "glovo")) { Nook c = Free(d, new Nook { Col = 2, Row = 1 }); d[Guest + "glovo"] = new Nook { Col = c.Col, Row = c.Row, Glyph = "\uE7BF", Name = "Глово", Type = "glovo", Target = "" }; }
            var rows = d.Values.Select(c => c.Row).Distinct().OrderBy(r => r).ToList(); foreach (Nook c in d.Values) c.Row = rows.IndexOf(c.Row); return d; // опустевший ряд исчезает
        }
        public static int Rows(string but = null) { return Now.Where(x => x.Key != but).Max(x => x.Value.Row) + 1; }
        // Ячейка занята: кнопки меняются местами.
        public static void Put(string id, Nook to)
        {
            var l = Copy(); Nook old = l[id]; if (old.Same(to)) return; string other = l.Where(x => x.Value.Same(to)).Select(x => x.Key).FirstOrDefault();
            l[id] = old.At(to.Col, to.Row); if (other != null) l[other] = l[other].At(old.Col, old.Row); Keep(Whole(l));
        }
        public static void Reset() { Keep(Whole(new Dictionary<string, Nook>())); Tell(); }
        static void Keep(Dictionary<string, Nook> l)
        {
            var all = new Dictionary<string, Nook>(l); foreach (string id in gone) all[id] = new Nook { Row = -1 }; all[Mark] = new Nook { Row = -1 }; all[Ball] = new Nook { Row = -1 }; all[Frame] = new Nook { Row = -1 }; all[Bag] = new Nook { Row = -1 };
            string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(all), new UTF8Encoding(false)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); now = l;
        }
    }
}
