// Автоотправка: новые задачи с доски таск трекера сами уходят в выбранную сессию ИИ. Лежит в BoardAuto.json рядом с программой.
// Задача уходит из «Нужно сделать» один раз и переходит в «Делаю». Вернули её обратно: уйдёт снова.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace NeoRing
{
    // Сообщение могло дойти, но подтверждения нет. Сам NeoRing его не повторяет, чтобы одна задача не пришла дважды.
    class Unsure : InvalidOperationException { public Unsure(string s) : base(s) { } }

    // Для одной доски или, если Flow вида «доска/проект», для одного её проекта: у проекта может быть своя сессия. Alone: можно ли запускать сессию самой, когда она нигде не открыта. Checked, Taken: когда смотрели доску и когда последний раз отдали задачи. Held: отправляли, но не знаем, дошло ли.
    class AutoRule
    {
        public string Flow = "", Kit = "", Session = "", Title = "", Mode = "", Note = ""; public bool On, Alone; public long Checked, Taken; public int Count; public List<string> Held = new List<string>(); public Dictionary<string, long> Sent = new Dictionary<string, long>();
        internal string Seen = ""; internal DateTime SeenAt, Next; internal int Fails; // Seen: содержимое новых задач при прошлой проверке
    }

    static class Auto
    {
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "BoardAuto.json"); static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static readonly object gate = new object(), one = new object(); static List<AutoRule> all; static Timer timer; static DateTime saved; public static event Action Changed;
        public static Func<string, string, bool, string, string, Hand.Sent> Give = Hand.Auto; // в проверках подменяется, чтобы ничего не отправлять
        public static TimeSpan Calm = TimeSpan.FromSeconds(40); public const int Pack = 10, Inline = 8000; // Calm: столько задача должна пролежать без правок; Inline: длинный текст уходит файлом
        static List<AutoRule> Now
        {
            get
            {
                if (all != null) return all; if (!File.Exists(FilePath)) return all = new List<AutoRule>(); List<AutoRule> l; try { l = Json.Deserialize<List<AutoRule>>(File.ReadAllText(FilePath, Encoding.UTF8)); } catch (ArgumentException) { l = null; } catch (InvalidOperationException) { l = null; } if (l == null) throw new InvalidOperationException("Настройки автоотправки не прочитались. Файл BoardAuto.json оставлен как есть.");
                foreach (AutoRule r in l) { r.Held = r.Held ?? new List<string>(); r.Sent = r.Sent ?? new Dictionary<string, long>(); r.Note = r.Note ?? ""; if (r.Held.Count > 0 && r.Note.StartsWith("Отправляю")) r.Note = "NeoRing закрылся посреди отправки. Загляните в сессию: дошли ли задачи (" + r.Held.Count + ")?"; } return all = l;
            }
        }
        static void Save() { SongStore.Write(FilePath, Json.Serialize(Now)); saved = DateTime.UtcNow; }
        internal static void Tell() { var c = Changed; if (c != null) c(); }
        static AutoRule Copy(AutoRule r) { return r == null ? null : Json.Deserialize<AutoRule>(Json.Serialize(r)); }
        public static AutoRule Of(string flow) { lock (gate) return Copy(Now.FirstOrDefault(r => r.Flow == flow)); }
        public static List<AutoRule> Rules() { lock (gate) return Now.Select(Copy).ToList(); }
        static void Edit(string flow, Action<AutoRule> a) { lock (gate) { AutoRule r = Now.FirstOrDefault(x => x.Flow == flow); if (r == null) return; a(r); Save(); } Tell(); }
        public static void Set(string flow, string kit, string session, string title, string mode, bool alone)
        {
            lock (gate) { AutoRule r = Now.FirstOrDefault(x => x.Flow == flow); if (r == null) Now.Add(r = new AutoRule { Flow = flow }); r.Kit = kit; r.Session = session; r.Title = title ?? ""; r.Mode = mode; r.Alone = alone; r.On = true; r.Note = ""; r.Next = DateTime.MinValue; r.Fails = 0; Save(); } Tell(); Soon();
        }
        public static void Turn(string flow, bool on) { Edit(flow, r => { r.On = on; r.Note = ""; r.Next = DateTime.MinValue; r.Fails = 0; }); if (on) Soon(); }
        // Человек посмотрел сессию и решает сам: отправить ещё раз или считать, что задачи дошли.
        public static void Again(string flow, bool send) { AutoRule was = Of(flow); if (was == null) return; if (!send) { string bad = Hand.Begin(was.Held); if (bad.Length > 0) throw new InvalidOperationException(bad); } Edit(flow, r => { r.Held.Clear(); r.Note = ""; r.Next = DateTime.MinValue; }); if (send) Soon(); }
        public static void Start() { timer = new Timer(delegate { Step(); }, null, 15000, 30000); }
        public static void Soon() { if (timer != null) timer.Change(500, 30000); }

        // Одна проверка всех досок. Идёт в фоне и никогда не идёт две сразу.
        public static void Step()
        {
            if (!Monitor.TryEnter(one)) return; try { foreach (AutoRule r in Rules()) if (r.On) try { Board(r.Flow); } catch (Exception ex) { string s = ex.Message; lock (gate) { AutoRule x = Now.FirstOrDefault(y => y.Flow == r.Flow); if (x != null) x.Note = s; } } Finish.Step(); Tell(); } catch (Exception) { } finally { Monitor.Exit(one); } // настройки не прочитались: об этом скажет окно трекера
        }
        public static string Key(string board, string project) { return string.IsNullOrEmpty(project) ? board : board + "/" + project; }
        static void Board(string flow)
        {
            int cut = flow.IndexOf('/'); string board = cut < 0 ? flow : flow.Substring(0, cut), project = cut < 0 ? "" : flow.Substring(cut + 1);
            var flows = BoardStore.Flows(); Flow own = flows.FirstOrDefault(f => f.Id == board); Part part = own == null || cut < 0 ? null : own.Projects.FirstOrDefault(p => p.Id == project); if (own == null || (cut >= 0 && part == null)) { lock (gate) { Now.RemoveAll(r => r.Flow == flow); Save(); } return; }
            var cards = BoardStore.Load(); AutoRule rule; List<Card> todo; string sign; DateTime now = DateTime.UtcNow; lock (gate)
            {
                rule = Now.First(r => r.Flow == flow); rule.Checked = Reminder.Ms(now); foreach (string k in rule.Sent.Keys.Where(k => !cards.Any(c => c.Id == k)).ToList()) rule.Sent.Remove(k); rule.Held.RemoveAll(k => !cards.Any(c => c.Id == k && c.State == "todo"));
                todo = cards.Where(c => c.Flow == board && (part != null ? c.Project == project : !Now.Any(r => c.Project.Length > 0 && r.Flow == board + "/" + c.Project)) && c.State == "todo" && !rule.Held.Contains(c.Id)).Take(Pack).ToList(); if ((now - saved).TotalMinutes > 5) Save(); if (todo.Count == 0) { rule.Seen = ""; if (rule.Held.Count == 0) rule.Note = ""; return; } if (now < rule.Next) return;
            }
            string name = part == null ? own.Name : own.Name + ": " + part.Name, text = Compose(name, todo); sign = text; lock (gate) { if (rule.Seen != sign) { rule.Seen = sign; rule.SeenAt = now; if (Calm > TimeSpan.Zero) { rule.Note = "Новых задач: " + todo.Count + ", отправлю в течение минуты"; return; } } if (now - rule.SeenAt < Calm) return; }
            var ids = todo.Select(c => c.Id).ToList(); if (text.Length > Inline) { Note n = Shots.New(); string f = NoteFiles.Place(n.File, "Задачи.md"); File.WriteAllText(f, text, new UTF8Encoding(true)); text = Head(name) + "Задач: " + todo.Count + ". Они длинные, поэтому лежат в файле. Прочитай его целиком и выполни:\n" + f; }
            // Отметка ложится на диск до отправки: если компьютер выключится посередине, задачи не уйдут второй раз сами.
            Edit(flow, r => { r.Held.AddRange(ids); r.Note = "Отправляю задач: " + ids.Count + "…"; }); Hand.Sent got = null; string bad = null; bool unsure = false; Handed wait = Finish.Plan(rule.Kit, rule.Session, ids); try { got = Give(rule.Kit, rule.Session, rule.Alone, text + Finish.Ask(wait), rule.Mode); } catch (Exception ex) { bad = ex.Message; unsure = ex.GetBaseException() is Unsure; }
            if (unsure) { Finish.Keep(wait); Edit(flow, r => r.Note = bad); App.Tell("Автоотправка задач", bad); return; }
            if (bad != null || !got.Ok) { bool first = false; Edit(flow, r => { r.Held.RemoveAll(ids.Contains); first = r.Fails++ == 0 && bad != null; r.Next = DateTime.UtcNow.AddMinutes(bad == null ? 1 : Math.Min(30, r.Fails * 3)); r.Note = (bad == null ? "Ждёт: " + got.Why : "Не отправилось: " + bad) + ". Попробую ещё раз сам"; }); if (first) App.Tell("Автоотправка задач", "Не отправилось: " + bad); return; }
            string moved = Hand.Begin(ids); Finish.Keep(wait); Edit(flow, r => { long at = Reminder.Ms(DateTime.UtcNow); foreach (string k in ids) r.Sent[k] = at; if (moved.Length == 0) r.Held.RemoveAll(ids.Contains); r.Taken = at; r.Count = ids.Count; r.Fails = 0; r.Next = DateTime.MinValue; r.Title = string.IsNullOrEmpty(got.Title) ? r.Title : got.Title; r.Seen = ""; r.Note = moved; });
        }

        // ---- что уходит ----
        static string Head(string board) { return "Задачи с доски «" + board + "» из таск трекера NeoRing. Владелец включил для этой доски автоотправку в эту сессию.\n\n"; }
        public static string Compose(string board, List<Card> l)
        {
            var live = MemoryStore.Load().GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().FullName, StringComparer.OrdinalIgnoreCase); return Head(board) + string.Join("\n\n", l.Select((c, i) => (l.Count > 1 ? (i + 1) + ". " : "") + Whole(c, live)));
        }
        // Всё, что есть у карточки: подпись, полный текст, сама запись, приложенные к ней файлы. Новые поля карточки попадут сюда сами.
        static string Whole(Card c, Dictionary<string, string> live)
        {
            var s = new List<string>(); var files = new List<string>(); string f; if (c.File.Length > 0 && live.TryGetValue(c.File, out f))
            {
                string memo = MemoStore.Of(f); if (memo.Length > 0) s.Add(memo); if (MemoryStore.IsText(f)) s.Add(File.ReadAllText(f, Encoding.UTF8).Trim()); else { if (memo.Length == 0) s.Add(BoardStore.Title(f)); files.Add(f); } files.AddRange(NoteFiles.List(f));
            }
            else s.Add(c.Text.Trim());
            foreach (FieldInfo x in typeof(Card).GetFields(BindingFlags.Public | BindingFlags.Instance)) { if (Array.IndexOf(new[] { "Id", "Text", "File", "State", "Flow", "Note", "Subs", "Project", "Hours" }, x.Name) >= 0) continue; object v = x.GetValue(c); if (v == null || "".Equals(v)) continue; string t = v as string ?? Json.Serialize(v); if (t != "[]" && t != "{}") s.Add(x.Name + ": " + t); }
            s.Add(BoardStore.Extra(c, files)); return string.Join("\n", s.Where(x => x.Length > 0)).Replace("\r\n", "\n");
        }
        static string When(long ms) { return ms == 0 ? "ещё нет" : Space.Ago(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime()); }
        public static string About(AutoRule r) { return (r.On ? "Автоотправка в «" : "Автоотправка выключена, сессия «") + r.Title + "». Проверено: " + When(r.Checked) + ". Взято в работу: " + When(r.Taken) + (r.Count > 0 ? ", задач " + r.Count : "") + (r.Note.Length > 0 ? "\n" + r.Note : ""); }
        public static string Mark(AutoRule r, string card) { long t; string s = Finish.Mark(card); return s.Length > 0 ? s : r != null && r.Sent.TryGetValue(card, out t) ? "Передано в сессию " + When(t) : ""; }
        public static List<Dictionary<string, object>> Phone() { return Rules().Select(r => new Dictionary<string, object> { { "flow", r.Flow }, { "kit", r.Kit }, { "on", r.On }, { "title", r.Title }, { "checked", r.Checked }, { "taken", r.Taken }, { "count", r.Count }, { "note", r.Note } }).ToList(); }
    }
}
