// Таск трекер: карточки в трёх колонках. Лежит в Tasks.json рядом с программой.
// Карточка бывает своя или сделанная из записи общей памяти. Во втором случае хранится имя файла, а текст и картинка берутся из самой записи.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NeoRing
{
    class Card { public string Id = "", Text = "", File = "", State = "todo", Flow = "work", Note = "", Project = ""; public double Hours; public List<SubTask> Subs = new List<SubTask>(); } // File: имя записи в памяти, пусто у своей карточки. Text у карточки из памяти запасной, на случай если запись удалят

    class Part { public string Id = "", Name = ""; } // проект внутри доски или её колонка

    class Flow { public string Id = "", Name = ""; public List<Part> Projects = new List<Part>(), Cols = new List<Part>(); } // отдельная доска со своими карточками: «Работа», «Жизнь» и те, что добавит человек

    static partial class BoardStore
    {
        public const int Most = 4000; public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Tasks.json");
        public static readonly string[][] States = { new[] { "todo", "Нужно сделать" }, new[] { "doing", "Делаю" }, new[] { "done", "Сделано" } };
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; static readonly object Gate = new object(); static Book all;
        class Book { public List<Flow> Flows = new List<Flow>(); public List<Card> Cards = new List<Card>(); }
        public const int Long = 40, Many = 20;
        static List<Flow> Usual { get { return new List<Flow> { new Flow { Id = "work", Name = "Работа" }, new Flow { Id = "life", Name = "Жизнь" } }; } }
        public static event Action Changed;
        static Exception No(string s) { return new InvalidOperationException(s); }
        static Book Now
        {
            get
            {
                if (all != null) return all; if (!File.Exists(FilePath)) { var b0 = new Book { Flows = Usual }; b0.Flows.ForEach(Whole); return all = b0; }
                try
                {
                    string s = File.ReadAllText(FilePath, Encoding.UTF8).Trim(); // в первой версии был просто список карточек, без досок
                    Book b = s.StartsWith("[") ? new Book { Cards = Json.Deserialize<List<Card>>(s) } : Json.Deserialize<Book>(s); if (b == null) throw No("файл пустой");
                    b.Flows = (b.Flows ?? new List<Flow>()).Where(f => f != null && !string.IsNullOrEmpty(f.Id) && !string.IsNullOrEmpty(f.Name)).ToList(); if (b.Flows.Count == 0) b.Flows = Usual; b.Flows.ForEach(Whole);
                    b.Cards = (b.Cards ?? new List<Card>()).Where(c => c != null && !string.IsNullOrEmpty(c.Id)).ToList();
                    foreach (Card c in b.Cards) { c.Text = c.Text ?? ""; c.File = c.File ?? ""; c.Note = c.Note ?? ""; c.Subs = (c.Subs ?? new List<SubTask>()).Where(x => x != null && !string.IsNullOrEmpty(x.Id) && !string.IsNullOrEmpty(x.Text)).ToList(); if (!b.Flows.Any(f => f.Id == c.Flow)) c.Flow = b.Flows[0].Id; Flow at = b.Flows.First(f => f.Id == c.Flow); if (!at.Cols.Any(x => x.Id == c.State)) c.State = "todo"; if (!at.Projects.Any(x => x.Id == c.Project)) c.Project = ""; if (!(c.Hours > 0 && c.Hours <= MostHours)) c.Hours = 0; }
                    return all = b;
                }
                catch (Exception ex) { throw No("Задачи не прочитались: " + ex.Message); } // не затираем файл, который не поняли
            }
        }
        static bool Basic(string state) { return States.Any(s => s[0] == state); }
        // Три основные колонки есть всегда, свои могут стоять между ними.
        static void Whole(Flow f)
        {
            Func<List<Part>, List<Part>> clean = l => (l ?? new List<Part>()).Where(x => x != null && !string.IsNullOrEmpty(x.Id) && !string.IsNullOrEmpty(x.Name)).GroupBy(x => x.Id).Select(g => g.First()).ToList(); f.Projects = clean(f.Projects); f.Cols = clean(f.Cols);
            for (int i = 0; i < States.Length; i++) { string[] s = States[i]; Part p = f.Cols.FirstOrDefault(x => x.Id == s[0]); if (p != null) p.Name = s[1]; else if (i == 0) f.Cols.Insert(0, new Part { Id = s[0], Name = s[1] }); else f.Cols.Insert(f.Cols.FindIndex(x => x.Id == States[i - 1][0]) + 1, new Part { Id = s[0], Name = s[1] }); }
        }
        static Flow Copy(Flow f) { return new Flow { Id = f.Id, Name = f.Name, Projects = f.Projects.Select(x => new Part { Id = x.Id, Name = x.Name }).ToList(), Cols = f.Cols.Select(x => new Part { Id = x.Id, Name = x.Name }).ToList() }; }
        static Card Copy(Card c) { return new Card { Id = c.Id, Text = c.Text, File = c.File, State = c.State, Flow = c.Flow, Note = c.Note, Project = c.Project, Hours = c.Hours, Subs = c.Subs.Select(x => new SubTask { Id = x.Id, Text = x.Text, Done = x.Done }).ToList() }; }
        static void Change(Action<Book> a)
        {
            lock (Gate)
            {
                var b = new Book { Cards = Now.Cards.Select(Copy).ToList(), Flows = Now.Flows.Select(Copy).ToList() }; a(b); string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, Json.Serialize(b), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); all = b;
            }
            var c = Changed; if (c != null) c();
        }
        static Card Get(Book b, string id) { Card c = b.Cards.FirstOrDefault(x => x.Id == id); if (c == null) throw No("Этой карточки уже нет"); return c; }
        public static string Name(string state) { string[] s = States.FirstOrDefault(x => x[0] == state); if (s != null) return s[1]; Part p = Flows().SelectMany(f => f.Cols).FirstOrDefault(x => x.Id == state); if (p == null) throw No("Этой колонки уже нет"); return p.Name; }
        // Цвет колонки: он же у метки в памяти.
        static readonly byte[][] Own1 = { new byte[] { 0x5C, 0xA8, 0xFF }, new byte[] { 0xB0, 0x7C, 0xFF }, new byte[] { 0x2C, 0xE6, 0xE6 }, new byte[] { 0xF2, 0xE8, 0x5C } };
        public static Color Paint(string state) { if (!Basic(state)) { byte[] o = Own1[(state ?? "").Sum(x => (int)x) % Own1.Length]; return Hue.Rgb(o[0], o[1], o[2]); } return state == "done" ? Hue.Rgb(0x3D, 0xFF, 0xA0) : state == "doing" ? Color.FromRgb(0xFF, 0xB0, 0x38) : Hue.Rgb(0xFF, 0x3D, 0xA8); }
        public static List<Card> Load() { lock (Gate) return Now.Cards.Select(Copy).ToList(); }
        public static List<Flow> Flows() { lock (Gate) return Now.Flows.Select(Copy).ToList(); }
        public static string FlowName(string id) { Flow f = Flows().FirstOrDefault(x => x.Id == id); return f == null ? "" : f.Name; }
        public static Card Of(string file) { string f = Path.GetFileName(file); lock (Gate) { Card c = Now.Cards.FirstOrDefault(x => x.File.Length > 0 && string.Equals(x.File, f, StringComparison.OrdinalIgnoreCase)); return c == null ? null : Copy(c); } }
        static string Fit(string t) { t = (t ?? "").Trim(); if (t.Length == 0) throw No("Напишите, что нужно сделать"); return t.Length > Most ? t.Substring(0, Most).TrimEnd() + "…" : t; }
        static string Known(Book b, string flow) { if (!b.Flows.Any(f => f.Id == flow)) throw No("Этой доски уже нет"); return flow; }
        // id приходит с телефона: повтор той же просьбы не сделает вторую карточку.
        public static void Add(string flow, string text, string id = null) { AddTo(flow, "", text, id); }
        public static void AddTo(string flow, string project, string text, string id = null) { string t = Fit(text); Change(b => { string to = Known(b, flow); if (id != null && b.Cards.Any(c => c.Id == id)) return; b.Cards.Insert(0, new Card { Id = id ?? Guid.NewGuid().ToString("N"), Text = t, Flow = to, Project = Real(b, to, project) }); }); }
        // ---- доски ----
        static string Title1(Book b, string name, string own) { string n = System.Text.RegularExpressions.Regex.Replace(name ?? "", @"\s+", " ").Trim(); if (n.Length == 0) throw No("Напишите название доски"); if (n.Length > Long) throw No("Слишком длинное название, не больше " + Long + " знаков"); if (b.Flows.Any(f => f.Id != own && string.Equals(f.Name, n, StringComparison.CurrentCultureIgnoreCase))) throw No("Доска «" + n + "» уже есть"); return n; }
        public static string AddFlow(string name, string id = null) { string made = id ?? Guid.NewGuid().ToString("N"); Change(b => { if (b.Flows.Any(f => f.Id == made)) return; string n = Title1(b, name, null); if (b.Flows.Count >= Many) throw No("Больше " + Many + " досок не поместится"); var made1 = new Flow { Id = made, Name = n }; Whole(made1); b.Flows.Add(made1); }); return made; }
        public static void RenameFlow(string id, string name) { Change(b => { Known(b, id); b.Flows.First(f => f.Id == id).Name = Title1(b, name, id); }); }
        // before: перед какой доской встать, null: в конец.
        public static void MoveFlow(string id, string before) { if (id == before) return; var l = Flows(); int at = l.FindIndex(f => f.Id == id); if (before != null && !l.Any(f => f.Id == before)) throw No("Этой доски уже нет"); if (at >= 0 && (at + 1 < l.Count ? l[at + 1].Id : null) == before) return; Change(b => { Known(b, id); Flow f = b.Flows.First(x => x.Id == id); b.Flows.Remove(f); int to = before == null ? -1 : b.Flows.FindIndex(x => x.Id == before); if (to < 0) b.Flows.Add(f); else b.Flows.Insert(to, f); }); }
        // Доска уходит вместе с карточками, записи памяти остаются.
        public static void DropFlow(string id) { Change(b => { Known(b, id); if (b.Flows.Count < 2) throw No("Это последняя доска, её нельзя удалить"); b.Flows.RemoveAll(f => f.Id == id); b.Cards.RemoveAll(c => c.Flow == id); }); }
        public static void ToFlow(string id, string flow) { Change(b => { Card c = Get(b, id); if (c.Flow == flow) return; c.Flow = Known(b, flow); c.Project = ""; if (!Basic(c.State)) c.State = "doing"; b.Cards.Remove(c); b.Cards.Insert(0, c); }); }
        // ---- проекты внутри доски и свои колонки ----
        public const int ManyParts = 50, ManyCols = 12;
        static Flow Board1(Book b, string flow) { Known(b, flow); return b.Flows.First(f => f.Id == flow); }
        static string Real(Book b, string flow, string project) { if (string.IsNullOrEmpty(project)) return ""; if (!Board1(b, flow).Projects.Any(p => p.Id == project)) throw No("Этого проекта на доске уже нет"); return project; }
        static string Title2(List<Part> l, string name, string own, string what) { string n = System.Text.RegularExpressions.Regex.Replace(name ?? "", @"\s+", " ").Trim(); if (n.Length == 0) throw No("Напишите название"); if (n.Length > Long) throw No("Слишком длинное название, не больше " + Long + " знаков"); if (l.Any(p => p.Id != own && string.Equals(p.Name, n, StringComparison.CurrentCultureIgnoreCase))) throw No(what + " «" + n + "» уже есть"); return n; }
        static void Shove(List<Part> l, string id, string before) { Part p = l.First(x => x.Id == id); if (before == id) return; l.Remove(p); int at = before == null ? -1 : l.FindIndex(x => x.Id == before); if (at < 0) l.Add(p); else l.Insert(at, p); }
        static Flow WithProject(Book b, string id) { Flow f = b.Flows.FirstOrDefault(x => x.Projects.Any(p => p.Id == id)); if (f == null) throw No("Этого проекта уже нет"); return f; }
        public static string ProjectName(string id) { return string.IsNullOrEmpty(id) ? "" : Flows().SelectMany(f => f.Projects).Where(p => p.Id == id).Select(p => p.Name).FirstOrDefault() ?? ""; }
        public static string AddProject(string flow, string name, string id = null) { string made = id ?? Guid.NewGuid().ToString("N"); Change(b => { Flow f = Board1(b, flow); if (b.Flows.Any(x => x.Projects.Any(p => p.Id == made))) return; if (f.Projects.Count >= ManyParts) throw No("Больше " + ManyParts + " проектов не поместится"); f.Projects.Add(new Part { Id = made, Name = Title2(f.Projects, name, null, "Проект") }); }); return made; }
        public static void RenameProject(string id, string name) { Change(b => { Flow f = WithProject(b, id); f.Projects.First(p => p.Id == id).Name = Title2(f.Projects, name, id, "Проект"); }); }
        public static void MoveProject(string id, string before) { Change(b => Shove(WithProject(b, id).Projects, id, before)); }
        // Задачи проекта остаются на доске, просто без проекта.
        public static void DropProject(string id) { Change(b => { WithProject(b, id).Projects.RemoveAll(p => p.Id == id); foreach (Card c in b.Cards) if (c.Project == id) c.Project = ""; }); }
        // ---- оценка времени ---- В часах, 0: оценки нет. «2», «2,5», «30 мин», «1 ч 30 мин».
        public const double MostHours = 1000;
        public static double HoursOf(string s)
        {
            s = (s ?? "").Trim().ToLowerInvariant().Replace(',', '.'); if (s.Length == 0) return 0; var m = System.Text.RegularExpressions.Regex.Match(s, @"\A(?:(?<h>\d{1,5}(?:\.\d{1,4})?)(?:\s*(?:часов|часа|час|ч|h)\.?|(?=\s|\z)))?\s*(?:(?<m>\d{1,5})\s*(?:м|мин|минут|минуты|минута|m)\.?)?\z"); if (!m.Success) throw No("Напишите время числом часов, например 2 или 1,5"); var n = System.Globalization.CultureInfo.InvariantCulture; double h = (m.Groups["h"].Success ? double.Parse(m.Groups["h"].Value, n) : 0) + (m.Groups["m"].Success ? double.Parse(m.Groups["m"].Value, n) / 60 : 0); if (h > MostHours) throw No("Слишком много, не больше 1000 часов"); return Math.Round(h, 4);
        }
        public static string Time(double h) { int all = (int)Math.Round(h * 60); if (all <= 0) return ""; if (all < 60) return all + " мин"; double r = Math.Round(all / 60.0, 2); return Math.Abs(r * 60 - all) < .01 ? r.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + " ч" : all / 60 + " ч " + all % 60 + " мин"; }
        public static bool HasProjects(string flow) { Flow f = Flows().FirstOrDefault(x => x.Id == flow); return f != null && f.Projects.Count > 0; }
        public static readonly double[] Spans = { .25, .5, .75, 1, 1.5, 2, 3, 4, 8 };
        public static void SetHours(string card, double h) { Change(b => Get(b, card).Hours = h); }
        public static void SetProject(string card, string project) { Change(b => { Card c = Get(b, card); c.Project = Real(b, c.Flow, project); }); }
        // Новая колонка встаёт перед «Сделано», если та последняя.
        public static string AddCol(string flow, string name, string id = null) { string made = id ?? Guid.NewGuid().ToString("N"); Change(b => { Flow f = Board1(b, flow); if (b.Flows.Any(x => x.Cols.Any(p => p.Id == made))) return; if (f.Cols.Count >= ManyCols) throw No("Больше " + ManyCols + " колонок не поместится"); var p1 = new Part { Id = made, Name = Title2(f.Cols, name, null, "Колонка") }; int at = f.Cols[f.Cols.Count - 1].Id == "done" ? f.Cols.Count - 1 : f.Cols.Count; f.Cols.Insert(at, p1); }); return made; }
        static Flow WithCol(Book b, string flow, string id) { Flow f = Board1(b, flow); if (!f.Cols.Any(p => p.Id == id)) throw No("Этой колонки уже нет"); return f; }
        public static void RenameCol(string flow, string id, string name) { if (Basic(id)) throw No("Основную колонку переименовать нельзя"); Change(b => { Flow f = WithCol(b, flow, id); f.Cols.First(p => p.Id == id).Name = Title2(f.Cols, name, id, "Колонка"); }); }
        public static void MoveCol(string flow, string id, string before) { Change(b => Shove(WithCol(b, flow, id).Cols, id, before)); }
        // Карточки из убранной колонки переходят в «Делаю», а не в «Нужно сделать»: иначе автоотправка приняла бы их за новые.
        public static void DropCol(string flow, string id) { if (Basic(id)) throw No("Основную колонку удалить нельзя"); Change(b => { WithCol(b, flow, id).Cols.RemoveAll(p => p.Id == id); foreach (Card c in b.Cards) if (c.State == id) c.State = "doing"; }); }
        // Одна карточка на запись. Возвращает, сколько добавлено: те, что уже в трекере, остаются в своих колонках.
        public static int AddFiles(string flow, IEnumerable<string> files) { return PutFiles(flow, "", files); }
        public static int PutFiles(string flow, string project, IEnumerable<string> files)
        {
            var l = files.Where(File.Exists).GroupBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).Select(g => g.First()).Where(f => Of(f) == null).ToList(); if (l.Count == 0) return 0;
            var add = l.Select(f => new Card { Id = Guid.NewGuid().ToString("N"), File = Path.GetFileName(f), Text = Title(f), Flow = flow }).ToList(); Change(b => { Known(b, flow); string p = Real(b, flow, project); add.ForEach(c => c.Project = p); b.Cards.InsertRange(0, add); }); return add.Count;
        }
        // before: перед какой карточкой встать, null: в конец колонки.
        public static void Move(string id, string state, string before)
        {
            Name(state); if (id == before) return; Change(b => { Card c = Get(b, id); WithCol(b, c.Flow, state); b.Cards.Remove(c); c.State = state; int at = before == null ? -1 : b.Cards.FindIndex(x => x.Id == before); if (at < 0) b.Cards.Add(c); else b.Cards.Insert(at, c); });
        }
        // Несколько задач сразу: встают наверх колонки в том же порядке. Вернёт, сколько перенесли.
        public static int SetStates(ICollection<string> ids, string state) { Name(state); int n = 0; Change(b => { var l = b.Cards.Where(c => ids.Contains(c.Id) && c.State != state).ToList(); n = l.Count; foreach (Card c in l) { b.Cards.Remove(c); c.State = state; } b.Cards.InsertRange(0, l); }); return n; }
        public static void SetState(string id, string state) { var l = Load(); Card own = l.FirstOrDefault(c => c.Id == id); string first = l.Where(c => own != null && c.Flow == own.Flow && c.State == state && c.Id != id).Select(c => c.Id).FirstOrDefault(); Move(id, state, first); }
        // На сколько мест подвинуть карточку внутри её колонки: -1 выше, 1 ниже. Дальше края не двигает.
        public static bool Shift(string id, int by) { return Shift1(id, by, null); }
        // only: видны только задачи этого проекта, места считаются среди них. null: видны все.
        public static string Only; static bool Seen(Card c, string only) { return only == null || c.Project == only; }
        static bool Shift1(string id, int by, string only)
        {
            var l = Load(); Card own = l.FirstOrDefault(c => c.Id == id); if (own == null) return false; var near = l.Where(c => c.Flow == own.Flow && c.State == own.State && Seen(c, only)).Select(c => c.Id).ToList(); int at = near.IndexOf(id), to = Math.Max(0, Math.Min(near.Count - 1, at + by)); if (to == at) return false;
            near.RemoveAt(at); Move(id, own.State, to < near.Count ? near[to] : null); return true;
        }
        static void Lift(Card card, Action<string, Action> add) { string only = Only != null && card.Project == Only ? Only : null; var near = Load().Where(c => c.Flow == card.Flow && c.State == card.State && Seen(c, only)).Select(c => c.Id).ToList(); int at = near.IndexOf(card.Id); if (at > 0) add("Выше", delegate { Shift1(card.Id, -1, only); }); if (at >= 0 && at < near.Count - 1) add("Ниже", delegate { Shift1(card.Id, 1, only); }); if (at > 1) add("В самый верх", delegate { Shift1(card.Id, -at, only); }); }
        public static void Places(Card card, Action<string, Action> add) { Lift(card, add); Moves(card, add); }
        public static void SetText(string id, string text) { string t = Fit(text); Change(b => Get(b, id).Text = t); }
        // Запись памяти поменяли: открытый трекер покажет новое.
        public static void Touch(string file) { if (Of(file) == null) return; var c = Changed; if (c != null) c(); }
        public static void Drop(string id) { Change(b => b.Cards.RemoveAll(c => c.Id == id)); }
        // Чем назвать запись памяти в карточке.
        public static string Title(string f)
        {
            string memo = ""; try { memo = MemoStore.Of(f); } catch (Exception) { } if (memo.Length > 0) return memo;
            if (MemoryStore.IsImage(f)) return "Снимок, " + Path.GetFileNameWithoutExtension(f); if (MemoryStore.IsSound(f)) return "Запись, " + Path.GetFileNameWithoutExtension(f); if (MemoryStore.IsOther(f)) return "Файл, " + MemoryStore.Plain(Path.GetFileName(f));
            try { string t = File.ReadAllText(f, Encoding.UTF8).Trim(); return t.Length > Most ? t.Substring(0, Most) + "…" : t.Length > 0 ? t : Path.GetFileNameWithoutExtension(f); } catch (Exception) { return Path.GetFileNameWithoutExtension(f); }
        }
        // ---- телефон ---- Любое действие возвращает доски и карточки целиком.
        static string S(Dictionary<string, object> q, string k) { object v; return q.TryGetValue(k, out v) ? v as string ?? "" : ""; }
        static string Own(string id) { if (id.Length == 0) return null; if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[0-9a-f]{32}\z")) throw No("Не поняла номер"); return id; }
        public static Dictionary<string, object> Phone(string act, Dictionary<string, object> q)
        {
            string id = S(q, "id"), flow = S(q, "flow"), state = S(q, "state"), before = S(q, "before"); var live = MemoryStore.Load().GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().FullName, StringComparer.OrdinalIgnoreCase);
            // Передача задач в сессию ИИ: text (что уйдёт), targets (куда можно), hand (передать).
            if (act == "compose") { var ids = TagStore.Names(q, "ids"); return new Dictionary<string, object> { { "text", HandoffWindow.Compose(Load().Where(c => ids.Contains(c.Id)).ToList()) } }; }
            if (act == "targets")
            {
                var bad = new List<string>(); var rows = Hand.All(bad); return new Dictionary<string, object> { { "failed", bad }, { "sessions", rows.Take(150).Select(r => new Dictionary<string, object> { { "kit", r.Kit.Key }, { "name", r.Kit.Name }, { "id", r.S.Id }, { "title", r.S.Title ?? "" }, { "cwd", r.S.Cloud ? CursorCloud.Mark : r.S.Folder ?? "" }, { "time", (long)(r.S.At.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds }, { "busy", r.S.State == "busy" }, { "can", r.Why == null }, { "why", r.Why ?? "" }, { "link", r.Link }, { "modes", Hand.Rights(r).Select(m => new Dictionary<string, object> { { "id", m[0] }, { "name", m[1] } }).ToList() } }).ToList() } };
            }
            bool inner = false; var got = Inside(act, q, id, live, ref inner); if (got != null) return got; Hand.Sent sent = null; string note = ""; if (inner) { } else if (act == "hand") { var ids = TagStore.Names(q, "ids"); Handed wait = Finish.Plan(S(q, "who"), id, ids, S(q, "key")); string words = S(q, "text").Trim(); sent = Hand.Give(S(q, "who"), id, words.Length == 0 ? "" : words + Finish.Ask(wait), S(q, "mode"), S(q, "key")); if (sent.Ok && S(q, "shift") == "1") note = Hand.Begin(ids); if (sent.Ok) Finish.Keep(wait); }
            else if (act == "add") AddTo(flow, S(q, "project"), S(q, "text"), Own(id)); else if (act == "files") { var l = TagStore.Names(q, "files").Where(live.ContainsKey).Select(f => live[f]).ToList(); if (l.Count == 0) throw No("Этих записей в памяти уже нет."); PutFiles(flow, S(q, "project"), l); }
            else if (act == "move") { Name(state); if (q.ContainsKey("before")) Move(id, state, before.Length > 0 ? before : null); else SetState(id, state); }
            else if (act == "flow") ToFlow(id, flow); else if (act == "text") { Card c = Load().FirstOrDefault(x => x.Id == id); if (c != null && live.ContainsKey(c.File)) throw No("Эта карточка из памяти: меняйте саму запись."); SetText(id, S(q, "text")); } else if (act == "drop") Drop(id);
            else if (act == "flowadd") AddFlow(S(q, "name"), Own(id)); else if (act == "flowname") RenameFlow(id, S(q, "name")); else if (act == "flowmove") MoveFlow(id, before.Length > 0 ? before : null); else if (act == "flowdrop") DropFlow(id);
            else if (act == "hours") SetHours(id, HoursOf(S(q, "hours"))); else if (act == "project") SetProject(id, S(q, "project")); else if (act == "projadd") AddProject(flow, S(q, "name"), Own(id)); else if (act == "projname") RenameProject(id, S(q, "name")); else if (act == "projmove") MoveProject(id, before.Length > 0 ? before : null); else if (act == "projdrop") DropProject(id);
            else if (act == "coladd") AddCol(flow, S(q, "name"), Own(id)); else if (act == "colname") RenameCol(flow, id, S(q, "name")); else if (act == "colmove") MoveCol(flow, id, before.Length > 0 ? before : null); else if (act == "coldrop") DropCol(flow, id); else if (act != "list") throw No("Эта версия NeoRing так не умеет.");
            // state понимает и прежнее приложение: карточка из своей колонки видна ему в «Делаю». Настоящая колонка в col.
            var all1 = new Dictionary<string, object> { { "states", States.Select(s => new Dictionary<string, object> { { "id", s[0] }, { "name", s[1] } }).ToList() }, { "flows", Flows().Select(f => new Dictionary<string, object> { { "id", f.Id }, { "name", f.Name }, { "projects", f.Projects.Select(p => new Dictionary<string, object> { { "id", p.Id }, { "name", p.Name } }).ToList() }, { "cols", f.Cols.Select(p => new Dictionary<string, object> { { "id", p.Id }, { "name", p.Name }, { "own", !Basic(p.Id) } }).ToList() } }).ToList() },
                { "cards", Load().Select(c => { string f; bool on = live.TryGetValue(c.File, out f); return new Dictionary<string, object> { { "id", c.Id }, { "flow", c.Flow }, { "state", Basic(c.State) ? c.State : "doing" }, { "col", c.State }, { "project", c.Project }, { "hours", c.Hours }, { "text", on ? Title(f) : c.Text }, { "file", c.File }, { "gone", c.File.Length > 0 && !on }, { "note", c.Note }, { "subs", c.Subs.Select(x => new Dictionary<string, object> { { "id", x.Id }, { "text", x.Text }, { "done", x.Done } }).ToList() }, { "files", Files(c.Id).Select(x => new Dictionary<string, object> { { "name", Path.GetFileName(x) }, { "size", new FileInfo(x).Length } }).ToList() } }; }).ToList() }, { "auto", Auto.Phone() } };
            if (sent != null) { all1["sent"] = sent.Ok; all1["why"] = sent.Why; all1["link"] = sent.Link; all1["title"] = sent.Title; all1["note"] = note; } return all1;
        }
        // Куда перенести записи. Доска одна или уже выбрана: без вопроса.
        public static void Where(Button at, string aim, Action<string> go)
        {
            var l = Flows(); if (l.Any(f => f.Id == aim)) { go(aim); return; } if (l.Count == 1) { go(l[0].Id); return; }
            var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)];
            foreach (Flow f in l) { string id = f.Id; var i = new MenuItem { Header = f.Name.Replace("_", "__") }; i.Click += delegate { go(id); }; m.Items.Add(i); } m.IsOpen = true;
        }
        static void Others(Card card, Action<string, Action> add) { foreach (Flow f in Flows()) { string id = f.Id; if (id != card.Flow) add("На доску «" + f.Name.Replace("_", "__") + "»", delegate { ToFlow(card.Id, id); }); } }
        public static void Moves(Card card, Action<string, Action> add) { Flow at = Flows().FirstOrDefault(f => f.Id == card.Flow); if (at != null) { foreach (Part s in at.Cols) { string k = s.Id; add((k == card.State ? "● " : "") + s.Name.Replace("_", "__"), delegate { if (k != card.State) SetState(card.Id, k); }); } InProject(card, at, add); } Others(card, add); }
        public static void InProject(Card card, Flow at, Action<string, Action> add) { foreach (Part p in at.Projects) { string k = p.Id; add((k == card.Project ? "● " : "") + "Проект «" + p.Name.Replace("_", "__") + "»", delegate { if (k != card.Project) SetProject(card.Id, k); }); } if (card.Project.Length > 0) add("Без проекта", delegate { SetProject(card.Id, ""); }); }
        // Меню карточки: одно и то же в трекере и в памяти.
        public static void Menu(Button at, Card card, Action<string> say, bool memory)
        {
            var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)];
            Action<string, Action> add = (s, a) => { var i = new MenuItem { Header = s }; i.Click += delegate { try { a(); } catch (Exception ex) { say("Не получилось: " + ex.Message); } }; m.Items.Add(i); };
            if (memory) Moves(card, add); else Places(card, add); if (memory) add("Открыть таск трекер", delegate { App.ShowBoard(); }); add("Передать в сессию…", delegate { App.Handoff(new List<Card> { card }, say); }); add("Убрать из таск трекера", delegate { Drop(card.Id); say("Карточки больше нет, запись осталась в памяти"); }); m.IsOpen = true;
        }
    }

    partial class BoardWindow : NeoWindow
    {
        static Brush Cy { get { return new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)); } } static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } } static Brush Pale { get { return new SolidColorBrush(Hue.Rgb(0xD8, 0xF6, 0xFF)); } }
        readonly TextBox text = new TextBox { Height = 38, MaxLength = BoardStore.Most, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 8) });
        StackPanel[] cols = new StackPanel[0]; TextBlock[] heads = new TextBlock[0], times = new TextBlock[0]; Border[] boxes = new Border[0]; List<Part> lane = new List<Part>(); string shaped;
        readonly Grid grid = new Grid(); readonly ScrollViewer wide = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        // Проекты доски: какой показан. Нет в списке: все, пусто: задачи без проекта.
        static readonly Dictionary<string, string> shown = new Dictionary<string, string>(); string Only { get { string s; return shown.TryGetValue(flow, out s) ? s : null; } }
        readonly WrapPanel parts = new WrapPanel { Margin = new Thickness(0, 0, 0, 4), Tag = Isles.Fixed }; readonly TextBox title = new TextBox { Height = 28, FontSize = 13, MaxLength = BoardStore.Long, Padding = new Thickness(8, 1, 8, 1) }; string calling; // calling: «p» проект или «c» колонка, дальше её id, у новой пусто
        static string flow = "work"; readonly WrapPanel tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) }; readonly TextBox name = new TextBox { Width = 180, Height = 30, FontSize = 13, MaxLength = BoardStore.Long, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 6) }; string naming; // naming: какую доску называют, пусто: новую
        Point grab; string held;
        // Выбор задач для сессии ИИ. Отмеченные остаются отмеченными и на другой доске.
        bool picking; readonly HashSet<string> picked = new HashSet<string>(); readonly WrapPanel pickbar = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8) }; readonly Button give = new Button { Height = 34, Foreground = Brushes.White }, choose = new Button { Content = "Выделить", Height = 38, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Отметить несколько задач: передать их в сессию ИИ или перенести в «Сделано»" }, ready = new Button { Content = "Сделано", Height = 34, Foreground = Brushes.White, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Перенести отмеченные задачи в колонку «Сделано»" };
        void Pick(bool on) { picking = on; picked.Clear(); pickbar.Visibility = on ? Visibility.Visible : Visibility.Collapsed; choose.IsEnabled = !on; status.Text = on ? "Отметьте задачи" : ""; Fill(); }
        void Count1() { give.Content = "Выбрать сессию" + (picked.Count > 0 ? ": задач " + picked.Count : ""); give.IsEnabled = ready.IsEnabled = picked.Count > 0; }

        public BoardWindow() : base("Таск трекер", true)
        {
            Width = 960; Height = 640; MinWidth = 660; MinHeight = 420; Growable(); AutomationProperties.SetName(text, "Новая задача");
            var add = new Button { Content = "Добавить", Foreground = Brushes.White, Background = Deep, Height = 38, Margin = new Thickness(8, 0, 0, 0) }; var mem = new Button { Content = "Из памяти", Height = 38, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Открыть память: отметьте одну или несколько записей и перенесите сюда" };
            var top = new DockPanel(); DockPanel.SetDock(choose, Dock.Right); DockPanel.SetDock(mem, Dock.Right); DockPanel.SetDock(add, Dock.Right); top.Children.Add(choose); top.Children.Add(mem);
            give.Background = Deep; var stop = new Button { Content = "Отмена", Height = 34, Margin = new Thickness(8, 0, 0, 0) }; pickbar.Children.Add(give); pickbar.Children.Add(ready); pickbar.Children.Add(stop); ready.Click += delegate { Try(null, delegate { int n = BoardStore.SetStates(picked.ToList(), "done"); Pick(false); status.Text = n > 0 ? "Перенесла в «Сделано»: " + n : "Эти задачи уже в «Сделано»"; }); }; choose.Click += delegate { Pick(true); }; stop.Click += delegate { Pick(false); };
            give.Click += delegate { Try(null, delegate { var l = BoardStore.Load().Where(c => picked.Contains(c.Id)).ToList(); if (l.Count > 0) App.Handoff(l, s => { Pick(false); status.Text = s; }); }); }; top.Children.Add(add); top.Children.Add(text);
            wide.Content = grid; wide.SizeChanged += delegate { Stretch(); };
            var all = new DockPanel(); DockPanel.SetDock(tabs, Dock.Top); DockPanel.SetDock(parts, Dock.Top); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(status, Dock.Top); DockPanel.SetDock(pickbar, Dock.Top); DockPanel.SetDock(auto, Dock.Top); all.Children.Add(tabs); all.Children.Add(parts); all.Children.Add(auto); all.Children.Add(top); all.Children.Add(status); all.Children.Add(pickbar); all.Children.Add(wide); Body = all; Over(air);
            Action put = delegate { Try("Задача добавлена", delegate { BoardStore.AddTo(flow, Only, text.Text); text.Clear(); }); }; add.Click += delegate { put(); }; text.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; put(); } }; mem.Click += delegate { App.ShowMemory(); App.MemoryPick(flow, Only); };
            Action fresh = delegate { Dispatcher.BeginInvoke(new Action(Fill)); }; BoardStore.Changed += fresh; MemoStore.Changed += fresh; MemoryStore.Moved += fresh; Action mine = delegate { Dispatcher.BeginInvoke(new Action(AutoRow)); }; Auto.Changed += mine; Closed += delegate { Auto.Changed -= mine; BoardStore.Changed -= fresh; MemoStore.Changed -= fresh; MemoryStore.Moved -= fresh; }; IsVisibleChanged += delegate { if (IsVisible) Fill(); };
            AutomationProperties.SetName(name, "Название доски"); name.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; naming = null; Fill(); } else if (e.Key == Key.Enter) { e.Handled = true; Try(naming.Length > 0 ? "Доска переименована" : "Доска добавлена", delegate { if (naming.Length > 0) BoardStore.RenameFlow(naming, name.Text); else flow = BoardStore.AddFlow(name.Text); naming = null; Fill(); }); } };
            title.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { e.Handled = true; calling = null; status.Text = ""; Fill(); }
                else if (e.Key == Key.Enter) { e.Handled = true; Try(null, delegate { bool project = calling[0] == 'p'; string id = calling.Substring(1), n = title.Text; if (project) { if (id.Length > 0) BoardStore.RenameProject(id, n); else shown[flow] = BoardStore.AddProject(flow, n); } else if (id.Length > 0) BoardStore.RenameCol(flow, id, n); else BoardStore.AddCol(flow, n); calling = null; status.Text = id.Length > 0 ? "Переименовано" : project ? "Проект добавлен. Новые задачи попадут в него, пока он выбран" : "Колонка добавлена"; Fill(); }); }
            };
            Slots(); Fill(); Loaded += delegate { if (ShowActivated) text.Focus(); };
        }
        // ---- колонки ---- Пересобираются, когда меняется доска или её колонки.
        void Shape(Flow own)
        {
            string key = own.Id + "|" + string.Join("|", own.Cols.Select(p => p.Id + p.Name)) + "|" + (calling != null && calling[0] == 'c' ? calling : ""); if (key == shaped) return; shaped = key; lane = own.Cols; int count = lane.Count; Drop1(title); grid.Children.Clear(); grid.ColumnDefinitions.Clear(); cols = new StackPanel[count]; heads = new TextBlock[count]; times = new TextBlock[count]; boxes = new Border[count];
            for (int i = 0; i < count; i++)
            {
                int n = i; Part part = lane[i]; string state = part.Id; Color c = BoardStore.Paint(state); grid.ColumnDefinitions.Add(new ColumnDefinition()); cols[i] = new StackPanel(); times[i] = new TextBlock { FontSize = 12, Foreground = Dim, Margin = new Thickness(23, -6, 0, 8), Visibility = Visibility.Collapsed }; heads[i] = new TextBlock { FontSize = count > 3 ? 14 : 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                var head = new DockPanel { Margin = new Thickness(4, 0, 0, 10), MinHeight = 24, Tag = Isles.Fixed, Background = Brushes.Transparent }; var dot = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) }; DockPanel.SetDock(dot, Dock.Left); head.Children.Add(dot);
                var more = Small("⋯"); more.Height = 24; more.Cursor = Cursors.Hand; more.Padding = new Thickness(6, 0, 6, 0); more.Margin = new Thickness(2, 0, 0, 0); more.ToolTip = "Что сделать с колонкой"; AutomationProperties.SetName(more, "Колонка " + part.Name); more.Click += delegate { ColMenu(more, part, n).IsOpen = true; }; head.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; ColMenu(more, part, n).IsOpen = true; }; DockPanel.SetDock(more, Dock.Right); head.Children.Add(more); if (calling != "c" + state) Handle(head, n); if (calling == "c" + state) { title.Width = double.NaN; title.Margin = new Thickness(0); head.Children.Add(title); } else head.Children.Add(heads[i]);
                var scroll = new ScrollViewer { Content = cols[i], VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; var p = new DockPanel { Tag = Isles.Fixed }; DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(times[i], Dock.Top); p.Children.Add(head); p.Children.Add(times[i]); p.Children.Add(scroll);
                var box = boxes[i] = new Border { Child = p, Background = Calm, CornerRadius = Round, Padding = new Thickness(12, 12, 10, 8), Margin = new Thickness(i == 0 ? 0 : 5, 0, 5, 0), AllowDrop = true, BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent }; Grid.SetColumn(box, i); grid.Children.Add(box);
                box.DragOver += delegate(object o, DragEventArgs e) { bool ok = e.Data.GetDataPresent("NeoRing.Card"); e.Effects = ok ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; if (!ok) return; box.BorderBrush = new SolidColorBrush(c); if (gap != null) return; double y = e.GetPosition(scroll).Y; if (y < 34) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 14); else if (y > scroll.ActualHeight - 34) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 14); };
                box.DragLeave += delegate { box.BorderBrush = Brushes.Transparent; };
                box.Drop += delegate(object o, DragEventArgs e) { box.BorderBrush = Brushes.Transparent; string id = e.Data.GetData("NeoRing.Card") as string; e.Handled = true; if (id != null) Try(null, delegate { BoardStore.Move(id, state, gap != null && gap.Parent == cols[n] ? Behind() : Before(n, e.GetPosition(cols[n]).Y, id)); }); };
            }
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); UIElement last; if (calling == "c") { title.Width = 170; title.Margin = new Thickness(5, 12, 0, 0); title.VerticalAlignment = VerticalAlignment.Top; last = title; } else { var plus = new Button { Content = "+", Width = 30, Height = 30, Padding = new Thickness(0), FontSize = 16, Margin = new Thickness(3, 10, 0, 0), VerticalAlignment = VerticalAlignment.Top, Focusable = false, ToolTip = "Добавить свою колонку" }; AutomationProperties.SetName(plus, "Добавить колонку"); plus.Click += delegate { Call2("c", ""); }; last = plus; }
            Grid.SetColumn(last, count); grid.Children.Add(last); Stretch();
        }
        static void Drop1(FrameworkElement e) { var p = e.Parent as Panel; if (p != null) p.Children.Remove(e); }
        // Колонки делят ширину окна поровну, но уже 212 точек не становятся: дальше доска листается вбок.
        void Stretch() { double need = lane.Count * 212 + (calling == "c" ? 175 : 33); grid.Width = Math.Max(need, Math.Max(0, wide.ActualWidth)); }
        void Call2(string id, string was) { naming = null; calling = id; title.Text = was; Fill(); title.Focus(); title.SelectAll(); if (id == "c") wide.ScrollToRightEnd(); status.Text = "Напишите название " + (id[0] == 'p' ? "проекта" : "колонки") + " и нажмите Enter"; }
        Action<string, Action> Items(Button at, out ContextMenu menu) { var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; menu = m; return (s, a) => { var i = new MenuItem { Header = s }; i.Click += delegate { Try(null, a); }; m.Items.Add(i); }; }
        ContextMenu ColMenu(Button at, Part c, int n)
        {
            ContextMenu m; var add = Items(at, out m); string own = flow; bool basic = BoardStore.States.Any(s => s[0] == c.Id); var l = lane.Select(x => x.Id).ToList(); if (!basic) add("Переименовать", delegate { Call2("c" + c.Id, c.Name); });
            if (n > 0) add("Левее", delegate { BoardStore.MoveCol(own, c.Id, l[n - 1]); }); if (n < l.Count - 1) add("Правее", delegate { BoardStore.MoveCol(own, c.Id, n + 2 < l.Count ? l[n + 2] : null); }); add("Добавить колонку", delegate { Call2("c", ""); });
            if (!basic) add("Удалить колонку", delegate { int k = BoardStore.Load().Count(x => x.State == c.Id); if (k > 0 && !Confirm(this, "Удалить колонку «" + c.Name + "»? Задачи из неё (" + k + ") перейдут в «Делаю».", "Удалить")) return; BoardStore.DropCol(own, c.Id); status.Text = "Колонка удалена"; }); return m;
        }
        // ---- проекты доски ---- Щелчок показывает задачи одного проекта, карточку можно бросить на проект.
        void Projects(Flow own, List<Card> l)
        {
            string only = Only; if (only != null && (only.Length > 0 ? !own.Projects.Any(p => p.Id == only) : own.Projects.Count == 0)) { shown.Remove(flow); only = null; } BoardStore.Only = only; if (calling != null && calling.Length > 1 && !own.Projects.Concat(own.Cols).Any(p => p.Id == calling.Substring(1))) calling = null; bool had = title.IsKeyboardFocused; if (calling != null && calling[0] == 'p' || title.Parent == parts) Drop1(title); parts.Children.Clear(); var left = l.Where(c => c.Flow == flow && c.State != "done").ToList();
            Action<string, string, Part> chip = (id, s, p) =>
            {
                if (p != null && calling == "p" + p.Id) { Field1(); return; } bool on = only == id; int n = id == null ? left.Count : left.Count(c => c.Project == id); var b = Small(s.Replace("_", "__") + (n > 0 ? "  " + n : "")); b.Height = 28; b.FontSize = 13; b.Margin = new Thickness(0, 0, 6, 6); b.AllowDrop = id != null; if (on) { b.Foreground = Brushes.White; b.Background = Deep; }
                b.ToolTip = id == null ? "Все задачи доски" : (id.Length == 0 ? "Задачи без проекта" : "Показать только этот проект") + ". Сюда можно бросить карточку" + (p != null ? ". Правая кнопка: переименовать или удалить" : ""); AutomationProperties.SetName(b, (p != null ? "Проект " : "") + s + (on ? ", выбран" : ""));
                b.Click += delegate { if (id == null) shown.Remove(flow); else shown[flow] = id; calling = null; if (!picking) status.Text = ""; Fill(); }; if (p != null) b.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; PartMenu(b, own, p).IsOpen = true; };
                b.DragOver += delegate(object o, DragEventArgs e) { e.Effects = e.Data.GetDataPresent("NeoRing.Card") ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; }; b.Drop += delegate(object o, DragEventArgs e) { e.Handled = true; string card = e.Data.GetData("NeoRing.Card") as string; if (card != null) Try(id.Length > 0 ? "Задача в проекте «" + s + "»" : "Задача без проекта", delegate { BoardStore.SetProject(card, id); }); }; parts.Children.Add(b);
            };
            if (own.Projects.Count > 0) { chip(null, "Все", null); foreach (Part p in own.Projects) chip(p.Id, p.Name, p); chip("", "Без проекта", null); }
            if (calling == "p") Field1(); else { var plus = Small("+ проект"); plus.Height = 28; plus.Margin = new Thickness(0, 0, 6, 6); plus.ToolTip = "Добавить проект внутри доски «" + own.Name + "»"; plus.Click += delegate { Call2("p", ""); }; parts.Children.Add(plus); }
            if (only != null && only.Length > 0) { Part p = own.Projects.First(x => x.Id == only); var more = Small("⋯"); more.Height = 28; more.Margin = new Thickness(0, 0, 0, 6); more.ToolTip = "Переименовать или удалить проект"; AutomationProperties.SetName(more, "Что сделать с проектом"); more.Click += delegate { PartMenu(more, own, p).IsOpen = true; }; parts.Children.Add(more); } if (had && calling != null && calling[0] == 'p') title.Focus();
        }
        void Field1() { Drop1(title); title.Width = 180; title.Margin = new Thickness(0, 0, 6, 6); parts.Children.Add(title); }
        ContextMenu PartMenu(Button at, Flow own, Part p)
        {
            ContextMenu m; var add = Items(at, out m); var l = own.Projects.Select(x => x.Id).ToList(); int n = l.IndexOf(p.Id); add("Переименовать", delegate { Call2("p" + p.Id, p.Name); }); if (n > 0) add("Левее", delegate { BoardStore.MoveProject(p.Id, l[n - 1]); }); if (n >= 0 && n < l.Count - 1) add("Правее", delegate { BoardStore.MoveProject(p.Id, n + 2 < l.Count ? l[n + 2] : null); });
            add("Удалить проект", delegate { int k = BoardStore.Load().Count(c => c.Project == p.Id); if (k > 0 && !Confirm(this, "Удалить проект «" + p.Name + "»? Задачи из него (" + k + ") останутся на доске без проекта.", "Удалить")) return; BoardStore.DropProject(p.Id); status.Text = "Проект удалён"; }); return m;
        }
        // Автоотправка этой доски: куда, когда проверяли и когда брали в работу.
        readonly DockPanel auto = new DockPanel { Margin = new Thickness(0, 0, 0, 8), Tag = Isles.Fixed }; string autoSeen;
        void AutoRow()
        {
            string aimed = Auto.Key(flow, Only); if (Only == null && flow == Games.Flow() && BoardStore.HasProjects(flow)) { AutoGames(); return; }
            AutoRule r; string bad = ""; try { r = Auto.Of(aimed); } catch (Exception ex) { r = null; bad = ex.Message; } string say = bad.Length > 0 ? bad : r == null ? (string.IsNullOrEmpty(Only) ? "Новые задачи с этой доски могут сами уходить в одну сессию ИИ" : "Новые задачи этого проекта могут сами уходить в его сессию ИИ") : Auto.About(r), key = aimed + "|" + say + "|" + (r == null ? "" : r.On + "" + r.Held.Count); if (key == autoSeen) return; bool sent = autoSeen != null && r != null && r.Taken > autoTaken; autoSeen = key; autoTaken = r == null ? 0 : r.Taken; auto.Children.Clear();
            var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(row, Dock.Right); Action<string, string, Action> add = (s, tip, a) => { var b = Small(s); b.Margin = new Thickness(6, 0, 0, 0); b.ToolTip = tip; b.Click += delegate { Try(null, a); }; row.Children.Add(b); }; string own = aimed; Action pick = delegate { var w = new HandoffWindow(null1, own) { Owner = this }; w.ShowDialog(); if (w.Done != null) status.Text = w.Done; };
            if (r != null && r.Held.Count > 0 && r.Note.IndexOf("Отправляю", StringComparison.Ordinal) != 0) { add("Отправить ещё раз", "В сессии этих задач нет", delegate { Auto.Again(own, true); }); add("Уже дошли", "Задачи в сессии есть, перенести их в «Делаю»", delegate { Auto.Again(own, false); }); }
            if (r == null) add("Включить автоотправку", "Выбрать сессию, в которую уходят новые задачи", pick); else { if (r.On) add("Проверить сейчас", "Не ждать следующей проверки", delegate { Auto.Soon(); }); add("Другая сессия", "Выбрать, куда отправлять", pick); add(r.On ? "Выключить" : "Включить", "Автоотправка этой доски", delegate { Auto.Turn(own, !r.On); }); }
            auto.Children.Add(row); auto.Children.Add(new TextBlock { Text = say, FontSize = 12.5, Foreground = r != null && r.On ? Pale : Dim, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) }); if (sent) Fill();
        }
        // Доска «Игры»: у каждого проекта своя сессия, здесь общая сводка.
        void AutoGames()
        {
            string say; try { Flow f = BoardStore.Flows().First(x => x.Id == flow); var l = Auto.Rules(); say = "Задачи каждой игры сами уходят в её сессию. " + string.Join(". ", f.Projects.Select(p => { AutoRule r = l.FirstOrDefault(x => x.Flow == Auto.Key(flow, p.Id)); return p.Name + ": " + (r == null ? "сессия не выбрана" : !r.On ? "выключено" : "«" + r.Title + "»" + (r.Note.Length > 0 ? " (" + r.Note + ")" : "")); })) + ". Чтобы настроить одну игру, выберите её проект"; } catch (Exception ex) { say = ex.Message; }
            string key = flow + "|" + say; if (key == autoSeen) return; autoSeen = key; auto.Children.Clear(); auto.Children.Add(new TextBlock { Text = say, FontSize = 12.5, Foreground = Pale, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 0) });
        }
        static readonly List<Card> null1 = new List<Card>(); long autoTaken;
        // Доски сверху. На чужую доску можно бросить карточку.
        void Tabs(List<Flow> flows, List<Card> l)
        {
            if (!flows.Any(f => f.Id == flow)) flow = flows[0].Id; if (!string.IsNullOrEmpty(naming) && !flows.Any(f => f.Id == naming)) naming = null; bool had = name.IsKeyboardFocused; tabs.Children.Clear();
            foreach (Flow x in flows)
            {
                Flow f = x; if (naming == f.Id) { tabs.Children.Add(name); continue; } bool on = f.Id == flow; int left = l.Count(c => c.Flow == f.Id && c.State != "done");
                var b = new Button { Content = f.Name.Replace("_", "__") + (left > 0 ? "  " + left : ""), Height = 32, FontSize = 14, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 6), AllowDrop = true, ToolTip = on ? "Потяните, чтобы переставить доску. Правая кнопка: переименовать или удалить" : "Открыть доску. Сюда можно бросить карточку, а саму доску можно перетащить" }; b.Tag = f.Id; Pull(b, f); AutomationProperties.SetName(b, "Доска " + f.Name + (on ? ", открыта" : "")); if (on) { b.Foreground = Brushes.White; b.Background = Deep; }
                b.Click += delegate { flow = f.Id; naming = calling = null; wide.ScrollToHorizontalOffset(0); if (!picking) status.Text = ""; Fill(); }; b.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; TabMenu(b, f).IsOpen = true; };
                b.DragOver += delegate(object o, DragEventArgs e) { if (e.Data.GetDataPresent("NeoRing.Flow")) return; e.Effects = e.Data.GetDataPresent("NeoRing.Card") ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; }; b.Drop += delegate(object o, DragEventArgs e) { if (e.Data.GetDataPresent("NeoRing.Flow")) return; e.Handled = true; string id = e.Data.GetData("NeoRing.Card") as string; if (id != null && !on) Try("Карточка на доске «" + f.Name + "»", delegate { BoardStore.ToFlow(id, f.Id); }); };
                tabs.Children.Add(b);
            }
            if (naming == "") tabs.Children.Add(name); else { var plus = Small("+ доска"); plus.Height = 32; plus.Margin = new Thickness(0, 0, 8, 6); plus.ToolTip = "Добавить свою доску"; plus.Click += delegate { Call("", ""); }; tabs.Children.Add(plus); }
            Flow own = flows.First(f => f.Id == flow); var more = Small("⋯"); more.Height = 32; more.Margin = new Thickness(0, 0, 0, 6); more.ToolTip = "Переименовать или удалить доску"; AutomationProperties.SetName(more, "Что сделать с доской"); more.Click += delegate { TabMenu(more, own).IsOpen = true; }; tabs.Children.Add(more); if (had && naming != null) name.Focus();
        }
        // ---- доски меняются местами ----
        readonly Border slot = new Border { Width = 4, Height = 32, CornerRadius = new CornerRadius(2), IsHitTestVisible = false }; Point? tug;
        void Unslot() { tabs.Children.Remove(slot); }
        void Pull(Button b, Flow f)
        {
            b.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { tug = e.GetPosition(this); }; b.PreviewMouseLeftButtonUp += delegate { tug = null; };
            b.PreviewMouseMove += delegate(object o, MouseEventArgs e)
            {
                if (tug == null) return; if (e.LeftButton != MouseButtonState.Pressed) { tug = null; return; } Vector v = e.GetPosition(this) - tug.Value; if (Math.Abs(v.X) < 6 && Math.Abs(v.Y) < 6) return; tug = null; e.Handled = true; b.ReleaseMouseCapture();
                double was = b.Opacity; b.Opacity = .4; try { DragDrop.DoDragDrop(b, new DataObject("NeoRing.Flow", f.Id), DragDropEffects.Move); } finally { b.Opacity = was; Unslot(); }
            };
        }
        void Slots()
        {
            tabs.Background = Brushes.Transparent; tabs.AllowDrop = true;
            tabs.DragOver += delegate(object o, DragEventArgs e) { bool ok = e.Data.GetDataPresent("NeoRing.Flow"); e.Effects = ok ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; if (ok) Slot(Next(e.GetPosition(tabs))); };
            tabs.DragLeave += delegate { Unslot(); };
            tabs.Drop += delegate(object o, DragEventArgs e) { Unslot(); string id = e.Data.GetData("NeoRing.Flow") as string; if (id == null) return; e.Handled = true; string to = Next(e.GetPosition(tabs)); Try(null, delegate { BoardStore.MoveFlow(id, to); }); };
        }
        // Перед какой доской окажется та, что держат в этой точке. Доски могут стоять в несколько рядов.
        string Next(Point p)
        {
            foreach (FrameworkElement e in tabs.Children.OfType<Button>()) { if (!(e.Tag is string)) continue; Point a = e.TranslatePoint(new Point(0, 0), tabs); if (p.Y < a.Y - 3 || p.Y < a.Y + e.ActualHeight + 3 && p.X < a.X + e.ActualWidth / 2) return (string)e.Tag; } return null;
        }
        // Черта между досками сама места не занимает, поэтому доски не прыгают.
        void Slot(string before)
        {
            Unslot(); var l = tabs.Children; int at = -1, end = 0; for (int i = 0; i < l.Count; i++) { string id = ((FrameworkElement)l[i]).Tag as string; if (id == null) continue; end = i + 1; if (at < 0 && id == before) at = i; }
            if (at < 0) at = end; slot.Background = Cy; slot.Margin = at == 0 ? new Thickness(-2, 0, -2, 6) : new Thickness(-6, 0, 2, 6); l.Insert(at, slot);
        }
        void Call(string id, string was) { calling = null; naming = id; name.Text = was; Fill(); name.Focus(); name.SelectAll(); status.Text = "Напишите название доски и нажмите Enter"; }
        ContextMenu TabMenu(Button at, Flow f)
        {
            var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; Action<string, Action> add = (s, a) => { var i = new MenuItem { Header = s }; i.Click += delegate { Try(null, a); }; m.Items.Add(i); };
            add("Переименовать", delegate { Call(f.Id, f.Name); }); var all = BoardStore.Flows().Select(x => x.Id).ToList(); int at1 = all.IndexOf(f.Id); if (at1 > 0) add("Левее", delegate { BoardStore.MoveFlow(f.Id, all[at1 - 1]); }); if (at1 >= 0 && at1 < all.Count - 1) add("Правее", delegate { BoardStore.MoveFlow(f.Id, at1 + 2 < all.Count ? all[at1 + 2] : null); });
            add("Удалить доску", delegate { int n = BoardStore.Load().Count(c => c.Flow == f.Id); if (!Confirm(this, "Удалить доску «" + f.Name + "»" + (n > 0 ? " и карточки на ней (" + n + ")" : "") + "? Вернуть их не получится. Записи в памяти останутся.", "Удалить")) return; BoardStore.DropFlow(f.Id); status.Text = "Доска удалена"; }); return m;
        }
        void Try(string done, Action a) { try { a(); if (done != null) status.Text = done; } catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; } }
        // Перед какой карточкой окажется та, что держат на высоте y.
        string Before(int n, double y, string id)
        {
            foreach (FrameworkElement e in cols[n].Children) { if (!(e.Tag is string)) continue; double top = e.TranslatePoint(new Point(0, 0), cols[n]).Y; if (y < top + e.ActualHeight / 2 && (string)e.Tag != id) return (string)e.Tag; } return null;
        }
        void Redraw()
        {
            List<Card> l; Dictionary<string, string> live; List<Flow> flows; try { l = BoardStore.Load(); flows = BoardStore.Flows(); live = l.Any(c => c.File.Length > 0) ? MemoryStore.Load().GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().FullName, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, string>(); } catch (Exception ex) { status.Text = ex.Message; return; }
            Tabs(flows, l); Flow own = flows.First(x => x.Id == flow); Projects(own, l); Shape(own); string only = Only; if (calling != null && title.Parent != null && !title.IsKeyboardFocused && IsActive) title.Focus(); AutoRow(); var rules = new List<AutoRule>(); try { rules = Auto.Rules(); } catch (Exception) { } picked.RemoveWhere(x => !l.Any(c => c.Id == x)); Count1();
            for (int i = 0; i < lane.Count; i++)
            {
                var mine = l.Where(c => c.Flow == flow && c.State == lane[i].Id && (only == null || c.Project == only)).ToList(); double sum = mine.Sum(c => c.Hours); heads[i].Text = lane[i].Name + "  " + mine.Count; times[i].Text = "Время: " + BoardStore.Time(sum); times[i].Visibility = sum > 0 ? Visibility.Visible : Visibility.Collapsed; cols[i].Children.Clear();
                foreach (Card c in mine) { string f = null; if (c.File.Length > 0) live.TryGetValue(c.File, out f); UIElement one = One(c, i, f); string sent = lane[i].Id == "doing" ? Auto.Mark(rules.FirstOrDefault(r => r.Flow == Auto.Key(flow, c.Project) && r.Sent.ContainsKey(c.Id)) ?? rules.FirstOrDefault(r => r.Flow == flow), c.Id) : ""; var hold = (one as Border) == null ? null : ((Border)one).Child as StackPanel; if (sent.Length > 0 && hold != null) hold.Children.Insert(hold.Children.Count - 1, new TextBlock { Text = sent, FontSize = 12, Foreground = Cy, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) }); cols[i].Children.Add(one); }
                if (mine.Count == 0) cols[i].Children.Add(new TextBlock { Text = lane[i].Id == "todo" ? "Напишите задачу сверху или перенесите запись из памяти" : "Перетащите карточку сюда", FontSize = 13, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 4, 4, 0) });
            }
        }
        static Button Small(string s) { return new Button { Content = s, Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 6, 6, 0), Focusable = false }; }
        // f: запись памяти, из которой сделана карточка; null: своя карточка или записи уже нет.
        UIElement One(Card c, int n, string f)
        {
            var p = new StackPanel(); bool gone = c.File.Length > 0 && f == null;
            {
                string t = f != null ? BoardStore.Title(f) : c.Text; string top = (t.Trim().Split('\n').FirstOrDefault() ?? "").Trim(); /* остальное видно в открытой задаче */ p.Children.Add(new TextBlock { Text = top.Length > 300 ? top.Substring(0, 300) + "…" : top, Foreground = Pale, TextWrapping = TextWrapping.Wrap, MaxHeight = 58, TextTrimming = TextTrimming.CharacterEllipsis });
                string project = "Проект: " + (c.Project.Length > 0 ? BoardStore.ProjectName(c.Project).Replace("_", "__") : "не выбран"); var part = Small(project + "  ▾"); part.HorizontalAlignment = HorizontalAlignment.Left; part.Foreground = c.Project.Length > 0 ? Cy : Dim; part.IsHitTestVisible = !picking; part.ToolTip = "Назначить проект"; AutomationProperties.SetName(part, project); if (BoardStore.HasProjects(c.Flow)) p.Children.Add(part);
                part.Click += delegate { Try(null, delegate { Flow at = BoardStore.Flows().FirstOrDefault(x => x.Id == c.Flow); if (at == null) return; ContextMenu m; var add = Items(part, out m); BoardStore.InProject(c, at, add); add("Новый проект…", delegate { CardWindow.Project(c.Id, this); }); m.IsOpen = true; }); };
                if (gone) p.Children.Add(new TextBlock { Text = "Записи в памяти уже нет", FontSize = 12, Foreground = Dim, Margin = new Thickness(0, 6, 0, 0) });
                if (picking)
                {
                    var on = new CheckBox { IsChecked = picked.Contains(c.Id), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }; AutomationProperties.SetName(on, "Отметить задачу " + (t.Length > 60 ? t.Substring(0, 60) : t)); on.Checked += delegate { picked.Add(c.Id); Count1(); }; on.Unchecked += delegate { picked.Remove(c.Id); Count1(); };
                    var line = new DockPanel(); DockPanel.SetDock(on, Dock.Left); line.Children.Add(on); line.Children.Add(p); var tick = new Border { Child = line, Tag = c.Id, Background = Calm, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 4, 8), Cursor = Cursors.Hand }; tick.MouseLeftButtonUp += delegate { on.IsChecked = on.IsChecked != true; }; return tick;
                }
                var row = new WrapPanel(); if (c.State != "done" && n < lane.Count - 1) { Part to = lane[n + 1]; string next = to.Id; var go = Small(to.Name.Replace("_", "__") + " →"); go.Foreground = Brushes.White; go.Background = Deep; go.ToolTip = "Перенести в «" + to.Name + "»"; go.Click += delegate { Try(null, delegate { BoardStore.SetState(c.Id, next); }); }; row.Children.Add(go); }
                var time = Small(c.Hours > 0 ? BoardStore.Time(c.Hours) : "Время"); if (c.Hours > 0) time.Foreground = Cy; time.ToolTip = c.Hours > 0 ? "Оценка времени. Щелчок: поменять" : "Оценить, сколько времени займёт задача"; AutomationProperties.SetName(time, "Оценка времени" + (c.Hours > 0 ? ", " + BoardStore.Time(c.Hours) : "")); time.Click += delegate { ContextMenu m; var set = Items(time, out m); foreach (double h in BoardStore.Spans) { double v = h; set((Math.Abs(v - c.Hours) < .001 ? "● " : "") + BoardStore.Time(v), delegate { BoardStore.SetHours(c.Id, v); }); } set("Другое…", delegate { CardWindow.Open(c.Id, this, true); }); if (c.Hours > 0) set("Убрать оценку", delegate { BoardStore.SetHours(c.Id, 0); }); m.IsOpen = true; }; row.Children.Add(time);
                var ai = Small("В сессию ИИ"); ai.Foreground = Brushes.White; ai.ToolTip = "Передать задачу в сессию Claude Code, Grok Build или Cursor"; AutomationProperties.SetName(ai, "Передать задачу в сессию ИИ"); ai.Click += delegate { Try(null, delegate { App.Handoff(new List<Card> { c }, s => status.Text = s); }); }; row.Children.Add(ai); var more = Small("⋯"); more.ToolTip = "Проект, другая колонка или убрать карточку"; AutomationProperties.SetName(more, "Что сделать с карточкой"); more.Click += delegate { Menu1(more, c, f); }; row.Children.Add(more); p.Children.Add(row);
            }
            var b = new Border { Child = p, Tag = c.Id, Background = Calm, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 4, 8), Cursor = Cursors.Hand, ToolTip = "Щёлкните, чтобы открыть карточку: текст, проект, время, описание, подзадачи и файлы", Opacity = c.State == "done" ? .8 : 1 };
            {
                b.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { held = c.Id; grab = e.GetPosition(this); }; b.MouseLeftButtonUp += delegate { bool tap = held == c.Id; held = null; if (tap) CardWindow.Open(c.Id, this); };
                b.MouseMove += delegate(object o, MouseEventArgs e) { if (held != c.Id) return; if (e.LeftButton != MouseButtonState.Pressed) { held = null; return; } Vector v = e.GetPosition(this) - grab; if (Math.Abs(v.X) < 6 && Math.Abs(v.Y) < 6) return; held = null; Drag(b, c.Id); };
            }
            return b;
        }
        void Menu1(Button at, Card c, string f)
        {
            if (f != null) { BoardStore.Menu(at, c, s => status.Text = s, false); return; }
            var m = new ContextMenu { PlacementTarget = at }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)]; Action<string, Action> add = (s, a) => { var i = new MenuItem { Header = s }; i.Click += delegate { Try(null, a); }; m.Items.Add(i); };
            BoardStore.Places(c, add);
            add("Передать в сессию…", delegate { App.Handoff(new List<Card> { c }, s => status.Text = s); });
            add("Удалить", delegate { if (Confirm(this, "Удалить эту задачу? Вернуть её не получится.", "Удалить")) { BoardStore.Drop(c.Id); status.Text = "Задача удалена"; } }); m.IsOpen = true;
        }
    }
}
