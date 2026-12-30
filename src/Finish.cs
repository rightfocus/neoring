// Карточки, переданные в сессию ИИ, сами переходят в «Сделано», когда сессия закончила задачу. Лежит в BoardWait.json рядом с программой.
// Вместе с задачами уходит просьба отметить готовое короткой строкой с кодом. По ней видно каждую задачу отдельно, даже в сессии, где идёт и другая работа.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace NeoRing
{
    class Waited { public string Card = "", Code = "", State = "", Say = ""; } // State: где карточка лежала после передачи; Say: чего ждёт сессия
    class Handed
    {
        public string Kit = "", Session = "", Last = ""; public long At; public List<Waited> Cards = new List<Waited>(); // Last: чем кончалась переписка до передачи
        internal bool Ran; internal DateTime Looked, Seen; // Ran: эту работу запустил сам NeoRing и видел, как она шла
    }

    static class Finish
    {
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "BoardWait.json"); static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static readonly object gate = new object(); static List<Handed> all;
        static List<Handed> Now
        {
            get
            {
                if (all != null) return all; List<Handed> l = null; try { if (File.Exists(FilePath)) l = Json.Deserialize<List<Handed>>(File.ReadAllText(FilePath, Encoding.UTF8)); } catch (ArgumentException) { } catch (InvalidOperationException) { }
                all = (l ?? new List<Handed>()).Where(h => h != null && h.Cards != null && h.Kit != null && h.Session != null).ToList(); return all;
            }
        }
        static void Save() { Now.RemoveAll(h => h.Cards.Count == 0); SongStore.Write(FilePath, Json.Serialize(Now)); }
        static string End(string s) { s = (s ?? "").Trim(); return s.Length > 200 ? s.Substring(s.Length - 200) : s; }
        static string Tail(Kit k, string id) { GrokLine l = k.Talk(id).LastOrDefault(x => x.Who == "grok"); return l == null ? "" : l.Text; }

        // До передачи: коды задач и то, чем кончается переписка сейчас.
        public static Handed Plan(string kit, string session, IEnumerable<string> ids, string key = "")
        {
            var h = new Handed { Kit = kit, Session = session }; foreach (string id in ids.Distinct()) h.Cards.Add(new Waited { Card = id, Code = "NR-" + (key.Length == 0 ? Guid.NewGuid().ToString("N") : Games.Hash(key + "\n" + id)).Substring(0, 6).ToLowerInvariant() }); // повтор той же просьбы с телефона даёт те же коды
            try { Kit k = Kit.All.FirstOrDefault(x => x.Key == kit); if (k != null) h.Last = End(Tail(k, session)); } catch (Exception) { } return h;
        }
        public static string Ask(Handed h)
        {
            if (h.Cards.Count == 0) return ""; string codes = h.Cards.Count == 1 ? "Код задачи: " + h.Cards[0].Code : "Коды задач по порядку: " + string.Join(", ", h.Cards.Select((c, i) => (i + 1) + " это " + c.Code));
            return "\n\n" + codes + ". Когда задача полностью готова, напиши в ответе отдельной строкой «NeoRing готово: " + h.Cards[0].Code + "» с её кодом, и карточка сама перейдёт в «Сделано». Если остановился и нужен ответ владельца, вместо этого напиши «NeoRing ждёт: " + h.Cards[0].Code + "».";
        }
        // После передачи. Ту же карточку могли отдать ещё раз: считается последняя передача.
        public static void Keep(Handed h)
        {
            if (h.Cards.Count == 0) return; try
            {
                var cards = BoardStore.Load(); foreach (Waited w in h.Cards) { Card c = cards.FirstOrDefault(x => x.Id == w.Card); w.State = c == null ? "" : c.State; } h.Cards.RemoveAll(w => w.State.Length == 0 || w.State == "done"); h.At = Reminder.Ms(DateTime.UtcNow);
                lock (gate) { foreach (Handed x in Now) x.Cards.RemoveAll(w => h.Cards.Any(y => y.Card == w.Card)); Now.Add(h); Save(); }
            }
            catch (Exception) { } // задача уже ушла: из-за отметки передача не должна выглядеть неудачной
        }
        // Для карточки в «Делаю».
        public static string Mark(string card) { lock (gate) { Waited w = Now.SelectMany(h => h.Cards).FirstOrDefault(x => x.Card == card); return w == null ? "" : w.Say; } }

        // Что сказано про каждый код в ответах сессии. Считается последняя отметка.
        public static Dictionary<string, bool> Read(IEnumerable<string> said)
        {
            var d = new Dictionary<string, bool>(); foreach (string s in said) foreach (Match m in Regex.Matches(s ?? "", @"NeoRing\W{1,4}(готово|жд[её]т)\W{1,6}((?:NR-[0-9a-f]{6}\W{0,8})+)", RegexOptions.IgnoreCase)) foreach (Match c in Regex.Matches(m.Groups[2].Value, "NR-[0-9a-f]{6}", RegexOptions.IgnoreCase)) d["NR-" + c.Value.Substring(3).ToLowerInvariant()] = m.Groups[1].Value.StartsWith("г", StringComparison.OrdinalIgnoreCase); return d;
        }
        // Раз в полминуты вместе с автоотправкой, в фоне.
        public static void Step()
        {
            List<Handed> l; lock (gate) { if (Now.Count == 0) return; long old = Reminder.Ms(DateTime.UtcNow.AddDays(-30)); if (Now.RemoveAll(h => h.At < old) > 0) Save(); l = Now.ToList(); } bool told = false;
            foreach (var g in l.GroupBy(h => h.Kit)) { Kit k = Kit.All.FirstOrDefault(x => x.Key == g.Key); if (k == null) continue; List<GrokSession> s; try { s = k.List(); } catch (Exception) { continue; } foreach (Handed h in g) try { if (One(k, h, s.FirstOrDefault(x => x.Id == h.Session))) told = true; } catch (Exception) { } }
            if (told) Auto.Tell();
        }
        static bool One(Kit k, Handed h, GrokSession s)
        {
            if (s == null) return false; bool own, busy; string step, ask, error, mode; k.Now(h.Session, out own, out step, out ask, out error, out mode); if (own) h.Ran = true; busy = own || s.State == "busy" || (s.Note ?? "").Contains("работает");
            DateTime now = DateTime.UtcNow; if (now - h.Looked < TimeSpan.FromMinutes(busy ? 3 : 10) && (busy || s.At == h.Seen)) return false; h.Looked = now; h.Seen = s.At; // долгая сессия большая, без нужды её не перечитываем
            var talk = k.Talk(h.Session); var said = Read(talk.Where(x => x.Who == "grok").Select(x => x.Text)); var ready = new List<Waited>(); bool changed = false; string say = ask.Length > 0 ? "Сессии нужно ваше разрешение" : error.Length > 0 ? "Сессия остановилась: " + error : "";
            foreach (Waited w in h.Cards) { bool ok; string one = busy ? "" : say; if (said.TryGetValue(w.Code, out ok)) { if (ok) { ready.Add(w); continue; } one = "Сессия ждёт вашего ответа"; } if (one != w.Say) { w.Say = one; changed = true; } }
            // Отметок нет совсем. Если работу запускал сам NeoRing и она дошла до конца, ответ и есть готовая задача. В чужой открытой сессии так решать нельзя: там мог закончиться другой разговор.
            if (h.Ran && !busy && say.Length == 0 && k.Later(h.Session, false).Length == 0 && !h.Cards.Any(w => said.ContainsKey(w.Code)))
            {
                GrokLine last = talk.LastOrDefault(x => x.Who == "grok" || x.Who == "me"); if (last != null && last.Who == "grok" && End(last.Text) != h.Last) { if (last.Text.TrimEnd().EndsWith("?")) { foreach (Waited w in h.Cards) if (w.Say.Length == 0) { w.Say = "Сессия ждёт вашего ответа"; changed = true; } } else ready.AddRange(h.Cards); }
            }
            if (ready.Count > 0)
            {
                var cards = BoardStore.Load(); foreach (Waited w in ready) { Card c = cards.FirstOrDefault(x => x.Id == w.Card); if (c != null && c.State == w.State && c.State != "done") BoardStore.SetState(c.Id, "done"); } // человек сам переставил карточку: его решение важнее
                lock (gate) h.Cards.RemoveAll(ready.Contains); changed = true;
            }
            if (changed) lock (gate) Save(); return changed;
        }
    }
}
