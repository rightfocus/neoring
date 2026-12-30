// Карта игры для телефона: телефон открывает её, правит и просит компьютер запустить игру. Файл на диске один, assets/map.json.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    static class MapPhone
    {
        static readonly object gate = new object(); static readonly HashSet<string> building = new HashSet<string>();
        static string S(D q, string k) { object v; return q.TryGetValue(k, out v) ? v as string ?? "" : ""; }
        static string Rev(string text) { return Games.Hash("a" + text) + Games.Hash(text + "b") + text.Length; }
        static Game Of(D q) { string id = S(q, "id"); Game g = Games.All().FirstOrDefault(x => x.Id == id); if (g == null) throw new InvalidOperationException("Этой игры на компьютере уже нет."); return g; }
        static Game Own(D q) { Game g = Of(q); if (g.Far) throw new InvalidOperationException("Карта есть у игр, созданных в NeoRing. У подключённого проекта свои уровни."); return g; }
        static string Disk(Game g) { return MapBook.Has(g) ? File.ReadAllText(MapBook.PathOf(g), Encoding.UTF8) : ""; }

        public static bool Can(string act) { return act == "mapkit" || act == "map" || act == "mapsave" || act == "play" || act == "stop"; }
        public static D Answer(string act, D q)
        {
            if (act == "mapkit") return new D { { "items", MapSet.Sets.Select(s => new D { { "group", s.Group }, { "name", s.Name }, { "views", s.Views }, { "parts", s.Items().Select(i => i.Write()).ToArray() } }).ToArray() } };
            if (act == "stop") { Games.Stop(Of(q)); return new D { { "note", "" } }; }
            if (act == "play") return new D { { "note", Play(Of(q)) } };
            Game g = Own(q); if (act == "map") return Read(g, S(q, "rev"));
            object raw; q.TryGetValue("doc", out raw); D doc = raw as D; if (doc == null && raw is string) try { doc = Sketch.Json.DeserializeObject((string)raw) as D; } catch (ArgumentException) { } catch (InvalidOperationException) { }
            if (doc == null) throw new InvalidOperationException("Карта пришла повреждённой, на компьютере она не изменилась."); MapBook b;
            try { b = MapBook.Read(Sketch.Json.Serialize(doc)); } catch (InvalidOperationException) { throw new InvalidOperationException("Карта пришла повреждённой, на компьютере она не изменилась."); }
            string text = Sketch.Json.Serialize(More(Sketch.Json.DeserializeObject(b.Text()), doc));
            lock (gate)
            {
                string now = Disk(g), rev = now.Length == 0 ? "" : Rev(now); if (S(q, "base") != rev) { D r = Read(g, ""); r["clash"] = true; return r; }
                if (text != now) { Directory.CreateDirectory(Path.GetDirectoryName(MapBook.PathOf(g))); SongStore.Write(MapBook.PathOf(g), text); } return new D { { "rev", Rev(Disk(g)) } };
            }
        }
        static D Read(Game g, string known)
        {
            string now = Disk(g), rev = now.Length == 0 ? "" : Rev(now); MapBook b = MapBook.Load(g); var r = new D { { "rev", rev }, { "on", b.On }, { "note", b.On ? "" : "Эта игра карту пока не читает: «Играть» запускает её собственный код. Включите «Играть карту» или попросите ИИ переделать игру под карту." } };
            if (rev.Length == 0 || rev != known) r["doc"] = Sketch.Json.Serialize(More(Sketch.Json.DeserializeObject(b.Text()), now.Length == 0 ? null : Sketch.Json.DeserializeObject(now))); return r;
        }
        // Проверенная карта и то, чего эта версия не знает: такие поля возвращаем как были. Фигуры сверяем по их i.
        static object More(object good, object raw)
        {
            var g = good as D; var r = raw as D; if (g != null && r != null) { foreach (var p in r) { object v; if (!g.TryGetValue(p.Key, out v)) g[p.Key] = p.Value; else if (v is D || v is object[]) g[p.Key] = More(v, p.Value); } return g; }
            var a = good as object[]; var b = raw as object[]; if (a == null || b == null) return good; var ids = new Dictionary<string, D>(); foreach (D x in b.OfType<D>()) { string i = S(x, "i"); if (i.Length > 0 && !ids.ContainsKey(i)) ids[i] = x; }
            var plain = b.OfType<D>().ToArray(); return a.Select((x, n) => { var d = x as D; if (d == null) return x; D old; if (d.ContainsKey("i")) return ids.TryGetValue(S(d, "i"), out old) ? More(d, old) : d; return n < plain.Length ? More(d, plain[n]) : d; }).ToArray();
        }
        // Сборка идёт дольше, чем телефон ждёт ответа: до 12 секунд ждём вместе с ним, дальше она закончится сама.
        static string Play(Game g)
        {
            if (Games.Runs(g)) return ""; string no = Games.Lacks(g.Far); if (no.Length > 0) return no; lock (building) if (!building.Add(g.Dir)) return "Игра уже собирается, окно появится само.";
            var t = Task.Run(() => { try { if (MapBook.Has(g)) MapCode.Lay(g); Games.Play(g, delegate { }); string bad = Games.Bad(g); return bad.Length == 0 ? "" : "Игра не собралась: " + (bad.Length > 500 ? bad.Substring(0, 500) + "…" : bad); } catch (Exception ex) { return ex.Message; } finally { lock (building) building.Remove(g.Dir); } });
            return t.Wait(12000) ? t.Result : "Игра собирается, окно на компьютере появится само.";
        }
    }
}
