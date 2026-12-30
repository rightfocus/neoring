// Телефон: сессии ИИ, «Выполнить действия», промты для сервера, шаблоны, напоминания, заметки и кнопки кольца.
// Просьбы приносит NeoRing Link через GrokPipe (op = phone). Телефон только показывает и спрашивает, всю работу ведут те же части программы, что и на компьютере.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    static class Phone
    {
        internal class Row { public string K, T, By = ""; public bool Done = true; } // K: u человек, a ответ, t шаг, e ошибка
        internal class Quiz { public string Title, Detail; public bool No = true; }
        internal class View { public D More; public string Title = "", Place = "", Mode = "", Note = ""; public bool Busy, Open; public List<Row> Log = new List<Row>(); public Quiz Ask; }
        // Просьба «Выполнить действия» или вопрос ИИ, начатые с телефона. Живут до закрытия NeoRing.
        class Job { public string Id = Guid.NewGuid().ToString("N"), Title, Who, Mode = "ask"; public DateTime At = DateTime.Now; public Doer Do; public List<Row> Log; public bool Busy, Stopped; public System.Diagnostics.Process P; }

        const int Keep = 120, Big = 24000;
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static readonly List<Job> jobs = new List<Job>(); // только в потоке окон
        static readonly string[][] Hands3 = { new[] { "ask", "Спрашивать перед действиями" }, new[] { "free", "Обычные шаги без вопросов" } };
        static readonly string[][] Server3 = { new[] { "0", "Спрашивать перед изменениями" }, new[] { "1", "Спрашивать только про опасные шаги" }, new[] { "2", "Всегда соглашаться с ИИ" } };

        static T Ui<T>(Func<T> f) { return Application.Current.Dispatcher.Invoke(f, System.Windows.Threading.DispatcherPriority.Normal, CancellationToken.None, TimeSpan.FromSeconds(20)); }
        static void Ui(Action f) { Ui(delegate { f(); return 0; }); }
        static long Ms(DateTime t) { return t.Year < 1971 ? 0 : Reminder.Ms(t.ToUniversalTime()); }
        static string S(D q, string k) { object v; return q.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
        static Exception No(string s) { return new InvalidOperationException(s); }
        static string Tail(string s) { return s.Length <= Big ? s : "[начало убрано]\n" + s.Substring(s.Length - Big); }
        static string Short(string s) { s = Regex.Replace(s, @"\s+", " ").Trim(); return s.Length > 60 ? s.Substring(0, 60).Trim() + "…" : s; }
        static string Mark(string s) { ulong h = 14695981039346656037; foreach (char c in s) { h ^= c; h *= 1099511628211; } return ((h & 0xFFFFFFFFFFFFF) | 1).ToString(); }
        static List<D> Named(IEnumerable<string[]> l) { return l.Select(x => new D { { "id", x[0] }, { "name", x[1] } }).ToList(); }

        public static string Answer(D q)
        {
            string kit = S(q, "kit"), act = S(q, "act"); object r;
            if (kit == "usage") r = PhoneLog.Phone(act, q); // какие программы были открыты на телефоне
            else if (kit == "health") r = LifeLog.Phone(act, q); // шаги и сон
            else if (kit == "tags") r = TagStore.Phone(act, q);
            else if (kit == "feel") r = FeelStore.Phone(act, q);
            else if (kit == "meds") r = MedStore.Phone(act, q);
            else if (kit == "board") r = BoardStore.Phone(act, q); // таск трекер
            else if (kit == "games") r = Games.Phone(act, q); // список игр из «Создания игр»
            else if (kit == "text") r = TextLink.Phone(act, q); // текстовые документы
            else if (kit == "money") { if (act == "purse") { BankPurse.Take(q); } else if (act == "privat") { Privat.Take(q); } else if (act != "wipe") throw No("Эта версия NeoRing так не умеет."); if (act == "wipe") MoneyStore.Restart(S(q, "keep") == "1"); Ui(delegate { App.RefreshRing(); }); r = new D(); } // начать учёт сначала, копия прежних записей остаётся на компьютере
            else if (kit == "draw") r = SketchLink.Phone(act, q); // рисунки
            else if (kit == "tune") r = Tune.Phone(act, q);
            else if (kit == "food") r = Food.Phone(act, q); // траты на продукты
            else if (kit == "memo") r = MemoStore.Phone(act, q);
            else if (kit == "alerts") r = Alerts.Phone(act, q);
            else if (kit == "code") { if (act == "state") return State(kit, "code", S(q, "since"), S(q, "wait")); Ui(delegate { App.Coding().FromPhone(act, S(q, "text"), S(q, "mode")); }); r = new D(); }
            else if (kit == "pc") r = Pc(act, q);
            else if (kit == "studio") r = PadKit.Phone(act, q); // драм-пады, пуск и стоп «Студии»
            else if (kit == "surf") r = Ui(() => Surf.Phone(act, q)); // общая история страниц с браузером телефона
            else if (kit == "tokens") r = Tokens.Phone(act);
            else if (kit == "crypto") r = Crypto.Phone(act, q); // курсы, график, метки, монеты и подключение бирж
            else if (kit == "areas" && act == "list") r = Ui(() => new D { { "items", SpaceStore.Load().Select(s => new D { { "id", s.Id ?? "" }, { "name", s.Name }, { "from", Areas.Get(s.Id).From } }).ToList() } }); // какая область какой подчинена
            else if (act == "list") r = List(kit);
            else if (act == "state") return State(kit, S(q, "id"), S(q, "since"), S(q, "wait"));
            else r = Change(kit, act, q);
            var d = r as D ?? new D(); d["ok"] = true; return Json.Serialize(d);
        }

        static Kit Of(string kit) { return Kit.All.FirstOrDefault(k => k.Key == kit); }
        static Job Find(string id) { Job j = jobs.FirstOrDefault(x => x.Id == id); if (j == null) throw No("Этого разговора больше нет: NeoRing перезапускали."); return j; }
        static ServerJob Task1(string id) { ServerJob j = ServerJobs.All.FirstOrDefault(x => x.Id == id); if (j == null) throw No("Этой сессии больше нет."); return j; }

        // ---- Список ----
        static D Line(string id, string title, string place, DateTime at, bool busy, bool ask, bool open) { return new D { { "id", id }, { "title", title ?? "" }, { "cwd", place ?? "" }, { "time", Ms(at) }, { "busy", busy }, { "ask", ask }, { "open", open } }; }
        // Сессии с сайта Cursor загружаются, только когда их просят. На компьютере просит окно, а телефон приходит, когда окна может и не быть.
        const string SkyOk = "Сессии с сайта Cursor подключены.";
        public static bool Sky()
        {
            if (!CursorCloud.On) return false; CursorCloud.Watch(); for (int i = 0; i < 100 && CursorCloud.Status.StartsWith("Загружаю"); i++) Thread.Sleep(150); return true;
        }
        static D List(string kit)
        {
            Kit k = Of(kit);
            if (k != null)
            {
                bool sky = kit == "cursor" && Sky(); if (!sky && k != Kit.Mix && Ai.Exe(kit) == null) throw No("На компьютере не установлена программа " + k.Title + ".");
                var l = k.Shown().OrderByDescending(x => x.At).ToList(); if (sky && l.Count == 0 && CursorCloud.Status != SkyOk) throw No(CursorCloud.Status);
                var all = new D { { "sessions", l.Take(60).Select(x => { D d = Line(x.Id, x.Title, x.Cloud ? CursorCloud.Mark : x.Folder, x.At, x.State == "busy", x.State == "ask", x.State == "elsewhere"); d["link"] = x.Link; if (k == Kit.Mix) d["pile"] = Kit.Mix.PileCount(x.Id); return d; }).ToList() }, { "places", (k == Kit.Mix ? Kit.Mix.Places() : GrokBuild.Folders(l.Where(x => !x.Cloud).ToList())).Select(f => new D { { "id", f }, { "name", f } }).ToList() }, { "modes", Named(k.Modes) } }; if (k == Kit.Mix) { all["who"] = Named(Kit.Mix.Choices()); all["set"] = Kit.Mix.Options(); } return all;
            }
            if (kit == "server") return Ui(() =>
            {
                if (Machines.All.Count == 0) throw No("Сначала подключите сервер на компьютере: NeoRing → «Сервер».");
                return new D { { "sessions", ServerJobs.All.Take(60).Select(j => Line(j.Id, j.Title, Where(j), When(j.At), j.Busy && j.Ask.Length == 0, j.Ask.Length > 0, false)).ToList() }, { "places", Machines.All.Select(m => new D { { "id", m.Id }, { "name", m.Name } }).ToList() }, { "modes", Named(Server3) }, { "mode", Math.Min(1, Config.Agree).ToString() }, { "ai", Config.Ai } };
            });
            if (kit == "guide") return Ui(() => { Guide g = App.Desk(); return new D { { "sessions", g.Far.Take(60).Select(x => Line(x.Id, x.Title, x.App, new DateTime(x.At), g.Working(x), false, false)).ToList() }, { "places", Named(Guide.Aims()) }, { "modes", new object[0] }, { "ai", Config.Ai }, { "who", Minds() } }; });
            if (kit == "do" || kit == "ask") return Ui(() => new D { { "sessions", jobs.Where(j => (j.Do != null) == (kit == "do")).OrderByDescending(j => j.At).Take(40).Select(j => Line(j.Id, j.Title, Ai.NameOf(j.Who), j.At, Busy(j), j.Do != null && j.Do.Ask != null, false)).ToList() }, { "places", new object[0] }, { "modes", kit == "do" ? Named(Hands3) : new List<D>() }, { "ai", Config.Ai } });
            throw No("Эта версия NeoRing так не умеет.");
        }
        // Кто из ИИ установлен на компьютере: из них телефон даёт выбрать в «Что дальше?».
        static string[] Minds() { return new[] { "claude", "grok" }.Where(x => Ai.Exe(x) != null).ToArray(); }
        static D D1(object o) { return new D((Dictionary<string, object>)o); }
        static bool Busy(Job j) { return j.Do != null ? j.Do.Busy && j.Do.Ask == null : j.Busy; }
        static DateTime When(string s) { DateTime t; return DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.None, out t) ? t : DateTime.MinValue; }
        static string Where(ServerJob j) { Machine m = Machines.At(j.User, j.Host, j.Port); return m == null ? j.Host : m.Name; }

        // ---- Один разговор ----
        // Ждёт до wait секунд, пока что-нибудь изменится: телефон узнаёт новое сразу и не спрашивает зря.
        static string State(string kit, string id, string since, string wait)
        {
            double sec; double.TryParse(wait, out sec); DateTime end = DateTime.UtcNow.AddSeconds(Math.Min(10, sec));
            for (; ; )
            {
                View v = Of(kit) != null ? Session(Of(kit), id) : Ui(() => kit == "server" ? OnServer(Task1(id)) : kit == "tpl" ? Template1() : kit == "code" ? App.Coding().Shown() : kit == "guide" ? Next1(id) : Mine(Find(id)));
                int first = Math.Max(0, v.Log.Count - Keep);
                var d = new D { { "ok", true }, { "id", id }, { "title", v.Title }, { "cwd", v.Place }, { "busy", v.Busy }, { "open", v.Open }, { "mode", v.Mode }, { "note", v.Note }, { "auto", false }, { "first", first }, { "count", v.Log.Count },
                    { "log", v.Log.Skip(first).Select((x, n) => new D { { "n", first + n }, { "k", x.K }, { "t", Tail(x.T) }, { "d", x.Done }, { "by", x.By } }).ToList() },
                    { "ask", v.Ask == null ? new object[0] : new object[] { new D { { "id", Token(v) }, { "title", v.Ask.Title }, { "detail", v.Ask.Detail }, { "no", v.Ask.No } } } } };
                if (v.More != null) foreach (var x in v.More) d[x.Key] = x.Value;
                string rev = Mark(Json.Serialize(d)); if (rev != since || DateTime.UtcNow >= end) { d["rev"] = long.Parse(rev); return Json.Serialize(d); }
                Thread.Sleep(v.Busy ? 700 : 1500);
            }
        }
        // Ответ относится к тому вопросу, который человек видел: на следующий он не подойдёт.
        static string Token(View v) { return Mark(v.Ask.Title + "\n" + v.Ask.Detail + "\n" + v.Log.Count + "\n" + (v.Log.Count > 0 ? v.Log[v.Log.Count - 1].T.Length : 0)); }
        static View Session(Kit k, string id)
        {
            bool sky = CursorCloud.Is(id); if (sky) Sky(); GrokSession g = k.List().FirstOrDefault(x => x.Id == id); if (g == null) throw No("Этой сессии больше нет.");
            bool busy; string step, ask, error, mode; k.Now(id, out busy, out step, out ask, out error, out mode);
            var v = new View { Title = g.Title ?? "", Place = sky ? CursorCloud.Mark : g.Folder ?? "", Busy = busy, Open = g.State == "elsewhere", Mode = mode ?? "", Note = step ?? "", More = new D { { "link", g.Link }, { "queue", k.Queues }, { "later", k.Later(id, false) } } };
            var talk = k.Talk(id); for (int i = 0; sky && i < 60 && talk.Count == 1 && talk[0].Text == CursorCloud.Loading; i++) { Thread.Sleep(150); talk = k.Talk(id); }
            v.Log = talk.Select(x => new Row { K = x.Who == "me" ? "u" : x.Who == "step" ? "t" : "a", T = x.Text ?? "", By = x.By }).ToList(); if (k == Kit.Mix) { string c = k.Choice(id); v.More["ai"] = c.Length == 0 ? "turn" : Kit.Mix.Choices().Where(x => x[1] == c).Select(x => x[0]).FirstOrDefault() ?? "turn"; v.More["who"] = Named(Kit.Mix.Choices()); v.More["pile"] = Kit.Mix.PileCount(id); } if (!string.IsNullOrEmpty(error)) v.Log.Add(new Row { K = "e", T = error });
            if (!string.IsNullOrEmpty(ask)) v.Ask = new Quiz { Title = k.Asker(id) + " просит разрешение", Detail = ask + "\n\nЕсли разрешить, " + k.Asker(id) + " продолжит этот ответ без вопросов.", No = false };
            return v;
        }
        static View OnServer(ServerJob j)
        {
            var v = new View { Title = j.Title, Place = Where(j) + " · " + Ai.NameOf(j.Ai), Busy = j.Busy, Mode = j.Agree.ToString(), Note = j.Now };
            foreach (string part in Regex.Split(j.Log, @"(?:\A|\n\n)(?=▶ )")) if (part.Trim().Length > 0)
            {
                int cut = part.StartsWith("▶ ") ? part.IndexOf("\n\n", StringComparison.Ordinal) : 0; if (cut < 0) cut = part.Length;
                if (cut > 0) v.Log.Add(new Row { K = "u", T = part.Substring(2, cut - 2) }); string rest = part.Substring(cut).Trim(); if (rest.Length > 0) v.Log.Add(new Row { K = "a", T = rest });
            }
            if (j.Ask.Length > 0) v.Ask = new Quiz { Title = j.Take ? "Скачать файл на компьютер?" : j.Risky ? "Опасный шаг. Выполнить на сервере?" : "Выполнить на сервере?", Detail = j.Ask }; return v;
        }
        static Quiz Quiz1(Doer d)
        {
            if (d == null || d.Ask == null) return null; Act a = d.Ask; var s = new List<string>(); if (a.Say.Length > 0) s.Add(a.Say);
            if (a.Letters.Count > 0) s.AddRange(a.Letters.Select(x => "Кому: " + x.To + (x.Text.Length > 0 ? "\n" + x.Text : ""))); else if (a.Text.Trim().Length > 0) s.Add(a.Text);
            if (a.Do == "trash" || a.Do == "copy" || a.Do == "move" || a.Do == "rename") s.Add(string.Join("\n", a.Paths.Take(60)) + (a.Paths.Count > 60 ? "\nи ещё " + (a.Paths.Count - 60) : "") + (a.To.Trim().Length > 0 ? "\n→ " + a.To : "")); else if (a.Target.Trim().Length > 0) s.Add(a.Target);
            return new Quiz { Title = d.Question, Detail = string.Join("\n\n", s.Where((x, i) => !s.Take(i).Any(y => y.Contains(x)))) };
        }
        static IEnumerable<Row> Said(Doer d) { return d.Log.Select(x => new Row { K = x.Key == "me" ? "u" : x.Key == "ai" ? "a" : "t", T = x.Value }); }
        static View Next1(string id)
        {
            Guide g = App.Desk(); Question x = g.Find(id); return new View { More = new D { { "ai", x.Who ?? Config.Ai }, { "who", Minds() } }, Title = x.Title, Place = Guide.Looks(x), Busy = g.Working(x), Note = g.Working(x) ? "Смотрю на экран…" : "", Log = g.Lines(x).Select(l => new Row { K = l.Who, T = l.Text }).ToList() };
        }
        static byte[] Photo(string s)
        {
            if (s.Length == 0) return null; byte[] b; try { b = Convert.FromBase64String(s); } catch (FormatException) { throw No("Фото не прочиталось."); } if (b.Length < 100 || b[0] != 0xFF || b[1] != 0xD8) throw No("Фото не прочиталось."); return b;
        }
        static View Mine(Job j)
        {
            var v = new View { Title = j.Title, Place = Ai.NameOf(j.Who), Busy = j.Do != null ? j.Do.Busy : j.Busy, Mode = j.Mode }; if (j.Do == null) { v.Log = j.Log.ToList(); return v; }
            v.Log = Said(j.Do).ToList(); v.Note = j.Do.Now; v.Ask = Quiz1(j.Do); if (!j.Do.Busy && j.Do.Copy.Length > 0) v.Log.Add(new Row { K = "a", T = "Найдено: " + j.Do.Copy }); return v;
        }

        // Пакет задач. Любое действие возвращает пакет целиком.
        static D Pack(MixKit m, string act, string id, D q)
        {
            string part = S(q, "part"), text = S(q, "text"), place = S(q, "cwd"); int added = -1; string note = ""; var l = act == "pilenew" || act == "pileadd" ? PileCards.Of(TagStore.Names(q, "ids")) : null; if (l != null && l.Count == 0) throw No("Этих задач в трекере уже нет.");
            if (act == "pilenew") { if (place.Length > 0 && !m.Places().Contains(place, StringComparer.OrdinalIgnoreCase)) throw No("Компьютер не нашёл эту папку."); id = m.PileNew(S(q, "name"), place.Length > 0 ? place : m.Project(S(q, "name")), l); }
            if (act == "pilenew" || act == "pileadd") added = m.PilePut(id, l);
            else if (act == "pilemine") { if (!System.Text.RegularExpressions.Regex.IsMatch(part, @"\A[0-9a-f]{32}\z")) throw No("Не поняла номер"); if (text.Trim().Length == 0) throw No("Напишите, что сделать."); m.PilePut(id, new List<PilePart> { new PilePart { Id = part, Text = text.Trim() } }); }
            else if (act == "pileset") { if (part.Length == 0) m.PileIntro(id, text); else m.PileSet(id, part, text); }
            else if (act == "pilemove") { int to; if (!int.TryParse(S(q, "to"), out to)) throw No("Не поняла место"); m.PileMove(id, part, to); } else if (act == "piledrop") m.PileDrop(id, part);
            else if (act == "pilesend") { string who = S(q, "ai"), mode = S(q, "mode"); if (!m.Modes.Any(x => x[0] == mode)) throw No("Такого режима нет."); if (who.Length > 0 && !m.Choices().Any(c => c[0] == who)) throw No("Такого ИИ на компьютере нет."); note = m.PileSend(id, mode, who, S(q, "key"), S(q, "shift") == "1"); }
            else if (act != "pile") throw No("Эта версия NeoRing так не умеет.");
            Pile p = m.PileOf(id); return new D { { "id", p.Id }, { "title", p.Title }, { "intro", p.Intro }, { "mode", p.Mode }, { "ai", p.Who }, { "busy", p.Busy }, { "added", added }, { "note", note }, { "modes", Named(m.Modes) }, { "who", Named(m.Choices()) }, { "parts", p.Parts.Select(x => new D { { "id", x.Id }, { "card", x.Card }, { "text", x.Text } }).ToList() } };
        }

        // ---- Просьбы ----
        static D Change(string kit, string act, D q)
        {
            string id = S(q, "id"), text = S(q, "text").Trim(), mode = S(q, "mode"), place = S(q, "cwd"), who = S(q, "ai"); Kit k = Of(kit);
            if ((act == "new" || act == "send") && text.Length == 0 && S(q, "photo").Length == 0) throw No("Напишите, что нужно сделать.");
            if (kit == "mix")
            {
                MixKit m = Kit.Mix; if (act.StartsWith("pile")) return Pack(m, act, id, q);
                if (act == "dirs") return D1(MixKit.Folders(place)); if (act == "place") { m.Folder(place, S(q, "on") == "True"); return D1(m.Options()); }
                if (act == "team") { m.Teams(S(q, "team").Split(',').ToList()); return D1(m.Options()); }
                if (act == "choose") { m.Choose(id, who); return null; } if (act == "adopt") return new D { { "id", m.Adopt(S(q, "from"), id) } };
                if ((act == "new" || act == "send") && who.Length > 0 && !m.Choices().Any(c => c[0] == who)) throw No("Такого ИИ на компьютере нет.");
            }
            if (k != null)
            {
                if (mode.Length > 0 && !k.Modes.Any(m => m[0] == mode)) throw No("Такого режима нет."); if (mode.Length == 0) mode = k.Modes[0][0];
                if (act == "new")
                {
                    if (place.Length > 0 && !(k == Kit.Mix ? Kit.Mix.Places() : GrokBuild.Folders(k.List())).Contains(place, StringComparer.OrdinalIgnoreCase)) throw No("Компьютер не нашёл эту папку.");
                    return new D { { "id", k.New(place.Length > 0 ? place : k.Project(S(q, "name")), text, mode, k == Kit.Mix ? who : "", "") } };
                }
                bool sky = CursorCloud.Is(id); if (sky) { Sky(); mode = mode == "full" ? "agent" : "plan"; } // «Только смотрит» в облаке значит «только составляет план»
                if (act == "send") { if (k == Kit.Mix) Kit.Mix.Choose(id, who); k.Say(id, text, mode); return null; }
                if (act == "later") return new D { { "text", k.Later(id, true) } };
                if (act == "copy") { if (!k.Copies) throw No(k.Name + " не умеет копировать сессии."); return new D { { "id", k.Copy(id, text.Length > 0 ? text : "Продолжай.", mode, "") } }; }
                if (act == "stop") { k.Stop(id); return null; }
                if (act == "delete") { k.Delete(id); return null; }
                if (act == "rename") { k.Rename(id, text); return null; }
                if (act == "answer") { View v = Session(k, id); if (v.Ask == null || Token(v) != S(q, "ask")) throw No("Этот вопрос уже не нужен."); if (S(q, "yes") == "True") k.Allow(id); return null; }
                throw No("Эта версия NeoRing так не умеет.");
            }
            if (kit == "guide") return Ui(() =>
            {
                Guide g = App.Desk(); if (act == "new" || act == "send") return new D { { "id", g.AskFar(act == "new" ? "" : id, text, q.ContainsKey("cwd") || act == "new" ? place : null, Photo(S(q, "photo")), who) } };
                if (act == "stop") g.StopFar(g.Find(id)); else if (act == "delete") g.DropFar(g.Find(id)); else throw No("Эта версия NeoRing так не умеет."); return null;
            });
            if (who.Length > 0 && who != "claude" && who != "grok") throw No("Такого помощника нет.");
            return Ui(() =>
            {
                if (kit == "server") return ServerDo(act, q, id, text, mode, place, who);
                if (kit == "tpl") { if (act == "stop") Runner.Halt(); else if (act == "answer") Reply(Runner.Mind, Template1(), q); else throw No("Шаблон можно только остановить."); return null; }
                if (kit != "do" && kit != "ask") throw No("Эта версия NeoRing так не умеет.");
                Job j = act == "new" ? new Job { Title = Short(text), Who = who.Length > 0 ? who : Config.Ai } : Find(id); if (mode == "ask" || mode == "free") j.Mode = mode;
                if (act == "new") { if (kit == "do") j.Do = new Doer { Who = j.Who }; else j.Log = new List<Row>(); }
                if (act == "new" || act == "send")
                {
                    if (Ai.Exe(j.Who) == null) throw No("Программа " + Ai.NameOf(j.Who) + " на этом компьютере не найдена."); if (Busy(j) || j.Do != null && j.Do.Busy) throw No("Ещё идёт прошлая просьба. Дождитесь ответа или нажмите «Стоп».");
                    j.At = DateTime.Now; if (j.Do == null) Think(j, text); else { if (Runner.Now != null) throw No("На компьютере сейчас выполняется шаблон."); App.Acting(j.Do); j.Do.Quiet = false; j.Do.Trust = j.Mode == "free"; j.Do.Go(text); }
                    if (act == "new") jobs.Add(j); return new D { { "id", j.Id } };
                }
                if (act == "stop") { if (j.Do != null) j.Do.Stop(); else if (j.Busy) { j.Stopped = true; try { if (j.P != null) j.P.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } } return null; }
                if (act == "mode") { if (j.Do != null) j.Do.Trust = j.Mode == "free"; return null; }
                if (act == "answer") { Reply(j.Do, Mine(j), q); return null; }
                if (act == "delete") { if (Busy(j) || j.Do != null && j.Do.Busy) throw No("Сначала нажмите «Стоп»."); jobs.Remove(j); return null; }
                throw No("Эта версия NeoRing так не умеет.");
            });
        }
        static void Reply(Doer d, View v, D q) { if (d == null || v.Ask == null || Token(v) != S(q, "ask")) throw No("Этот вопрос уже не нужен."); d.Answer(S(q, "yes") == "True"); }
        static D ServerDo(string act, D q, string id, string text, string mode, string place, string who)
        {
            int agree; if (!int.TryParse(mode, out agree) || agree < 0 || agree > 2) agree = 0;
            if (act == "new")
            {
                Machine m = Machines.Get(place) ?? (place.Length == 0 && Machines.All.Count == 1 ? Machines.All[0] : null); if (m == null) throw No("Выберите сервер.");
                // Новая сессия берёт сервер и помощника из общих настроек: подставляем на миг и возвращаем, чтобы окно на компьютере ничего не заметило.
                string h = Server.Host, u = Server.User, p = Server.Port, ai = Config.Ai;
                try { Server.Host = m.Host; Server.User = m.User; Server.Port = m.Port; if (who.Length > 0) Config.Ai = who; return new D { { "id", ServerJobs.Send(null, text, agree).Id } }; }
                finally { Server.Host = h; Server.User = u; Server.Port = p; Config.Ai = ai; }
            }
            ServerJob j = Task1(id);
            if (act == "send") ServerJobs.Send(j, text, agree); else if (act == "stop") ServerJobs.Stop(j); else if (act == "delete") ServerJobs.Delete(j); else if (act == "mode") j.Agree = agree;
            else if (act == "answer") { View v = OnServer(j); if (v.Ask == null || Token(v) != S(q, "ask")) throw No("Этот вопрос уже не нужен."); ServerJobs.Answer(j, S(q, "yes") == "True"); }
            else throw No("Эта версия NeoRing так не умеет."); return null;
        }
        static async void Think(Job j, string text)
        {
            j.Log.Add(new Row { K = "u", T = text }); j.Busy = true; j.Stopped = false; int left = 60000;
            string story = string.Join("\n\n", j.Log.AsEnumerable().Reverse().Where(x => x.K != "e").TakeWhile(x => (left -= x.T.Length) > 0 || x.T == text).Reverse().Select(x => (x.K == "u" ? "Пользователь: " : "Ты: ") + x.T));
            try { Ai.Result r = await Task.Run(() => Ai.Ask(j.Log.Count == 1 ? text : story, p => { j.P = p; if (j.Stopped) p.Kill(); }, null, null, j.Who)); j.Log.Add(j.Stopped ? new Row { K = "e", T = "Остановлено" } : new Row { K = r.Ok ? "a" : "e", T = r.Text ?? "" }); }
            catch (Exception ex) { j.Log.Add(new Row { K = "e", T = "Не получилось: " + ex.Message }); }
            j.P = null; j.Busy = false; j.At = DateTime.Now;
        }

        // ---- Шаблон, запущенный с телефона или на компьютере ----
        static string ranName = ""; static List<string> ranSteps = new List<string>(); static Doer ranMind;
        static View Template1()
        {
            var t = Runner.Last; if (t == null) throw No("Шаблоны ещё не запускались."); if (Runner.Mind != null) ranMind = Runner.Mind;
            var v = new View { Title = ranName, Place = "Шаблон действий", Busy = t.Running, Note = t.Running ? "Шаг " + (t.At + 1) + " из " + t.Count : "" };
            for (int i = 0; i < ranSteps.Count; i++) v.Log.Add(new Row { K = "t", T = (i > t.At || i == t.At && !t.Running && t.End != null ? "○ " : "") + ranSteps[i], Done = i < t.At });
            if (ranMind != null) v.Log.AddRange(Said(ranMind)); if (!t.Running) v.Log.Add(t.End == null ? new Row { K = "a", T = "Готово" } : new Row { K = "e", T = t.End }); if (t.Running) v.Ask = Quiz1(ranMind); return v;
        }
        static string Key(Template t) { return Mark(Runner.KeyOf(t)); }
        // О чём нужно предупредить перед запуском. Пустая строка: запускать можно сразу.
        static string Warn(Template t, out string bad)
        {
            var l = Step.Parse(t.Steps, out bad); if (l == null) return ""; var s = new List<string>();
            var bin = l.Where(x => x.Kind == "trash").ToList(); if (bin.Count > 0) { List<string> gone; try { gone = bin.SelectMany(x => FileWork.Doomed(x.Text)).ToList(); } catch (Exception ex) { bad = ex.Message; return ""; } s.Add("Уберёт в корзину:\n" + (gone.Count > 0 ? string.Join("\n", gone.Take(8)) + (gone.Count > 8 ? "\nи ещё " + (gone.Count - 8) : "") : string.Join("\n", bin.Select(x => x.Text)))); }
            var ai = l.Where(x => x.Kind == "ai").ToList(); if (ai.Count > 0) s.Add(Ai.Name + " сам выполнит:\n" + string.Join("\n", ai.Select(x => "• " + x.Text)) + "\n\nОн прочитает окно, которое откроет шаблон, и будет в нём нажимать и печатать. Перед отправкой, удалением и другими важными нажатиями спросит отдельно."); return string.Join("\n\n", s);
        }

        // ---- Питание: только по кнопке в пульте, телефон перед этим переспрашивает ----
        static void Power(string how)
        {
            if (how != "lock" && how != "sleep" && how != "restart" && how != "off") throw No("Эта версия NeoRing так не умеет.");
            // Сначала ответ должен уйти на телефон. Ключа /f нет: программа с несохранённым файлом остановит выключение и спросит.
            Task.Delay(800).ContinueWith(x => PowerNow(how));
        }
        static void PowerNow(string how)
        {
            if (how == "lock") Native.LockWorkStation();
            else if (how == "sleep") System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false);
            else using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), (how == "off" ? "/s" : "/r") + " /t 0") { UseShellExecute = false, CreateNoWindow = true })) { }
        }

        // ---- Шаблоны, напоминания, заметки и кнопки кольца ----
        static D Pc(string act, D q)
        {
            string id = S(q, "id"), text = S(q, "text");
            return Ui(() =>
            {
                switch (act)
                {
                    case "templates": break;
                    case "trun":
                        Template t = One(id); string bad, w = Warn(t, out bad); if (bad != null) throw No(bad); if (w.Length > 0 && S(q, "agree") != Mark(w)) return new D { { "warn", w }, { "agree", Mark(w) } };
                        var all = new List<string>(); if (t.Target.Trim().Length > 0) all.Add("Открыть: " + t.Target.Trim()); all.AddRange(t.Steps.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0));
 if (Runner.Now != null) throw No("Другой шаблон ещё выполняется.");
                        ranMind = null; ranName = t.Name; ranSteps = all; string no = Runner.Run(t, true); if (no != null) throw No(no); return new D { { "id", "run" } };
                    case "tsave":
                        Free(); var l = TemplateStore.Load(); var n = new Template { Name = S(q, "name").Trim(), Target = S(q, "target").Trim(), Steps = text.Replace("\r\n", "\n").Trim() }; if (n.Name.Length == 0) throw No("Придумайте название."); string wrong; if (Step.Parse(n.Steps, out wrong) == null) throw No(wrong);
                        int at = id.Length == 0 ? -1 : l.FindIndex(x => Key(x) == id); if (id.Length > 0 && at < 0) throw No("Этот шаблон уже изменили на компьютере."); if (at < 0) l.Add(n); else l[at] = n; TemplateStore.Save(l); break;
                    case "tdel": Free(); var rest = TemplateStore.Load(); int gone = rest.FindIndex(x => Key(x) == id); if (gone >= 0) { rest.RemoveAt(gone); TemplateStore.Save(rest); } break;

                    case "power": Power(S(q, "how")); return new D();

                    case "reminders": return Reminders();
                    case "radd": Phrase p = Phrase.Parse(text, DateTime.Now); if (p.Text.Length == 0) throw No("Напишите, о чём напомнить."); if (!p.At.HasValue) throw No("Добавьте время, например «завтра в 10» или «через полчаса»."); ReminderStore.Add(p.Text, p.At.Value, p.Repeat); return Reminders();
                    case "rdone": ReminderStore.Edit(id, r => r.Done(DateTime.Now)); return Reminders();
                    case "rdel": ReminderStore.Edit(id, r => r.Delete()); return Reminders();

                    case "notes": return Notes();
                    case "nsave":
                        if (text.Trim().Length == 0) throw No("Заметка пустая."); if (id.Length == 0) { NoteStore.Save(new Note { Text = text }); return Notes(); }
                        Note e = Note1(id); if (Mark(e.Text) != S(q, "was")) throw No("Эту заметку уже изменили на компьютере. Обновите список."); e.Text = text; NoteStore.Save(e); return Notes();
                    case "ndel": NoteStore.Remove(Note1(id)); return Notes();

                    case "ring": var have = Config.Items.Where(x => x.Type != "none").ToList(); have.AddRange(Config.Types.Where(x => x[0] != "none" && x[0] != "run" && !have.Any(i => i.Type == x[0])).Select(x => new Item("", x[1], x[0], "")));
                        return new D { { "items", have.Select(x => new D { { "id", Mark(x.Type + "\n" + x.Name + "\n" + x.Target) }, { "name", x.Name } }).ToList() } };
                    case "press":
                        Item b = Config.Items.Concat(Config.Types.Where(x => x[0] != "none" && x[0] != "run").Select(x => new Item("", x[1], x[0], ""))).FirstOrDefault(x => Mark(x.Type + "\n" + x.Name + "\n" + x.Target) == id); if (b == null) throw No("Эту кнопку на компьютере уже изменили. Обновите список.");
                        Application.Current.Dispatcher.BeginInvoke(new Action(delegate { Actions.Run(b); })); return new D();
                    default: throw No("Эта версия NeoRing так не умеет.");
                }
                string x1; return new D { { "running", Runner.Now != null }, { "last", Runner.Last != null && ranSteps.Count > 0 }, { "items", TemplateStore.Load().Select(x => new D { { "id", Key(x) }, { "name", x.Name }, { "target", x.Target }, { "steps", x.Steps }, { "bad", Step.Parse(x.Steps, out x1) == null ? x1 : "" } }).ToList() } };
            });
        }
        static Template One(string id) { Template t = TemplateStore.Load().FirstOrDefault(x => Key(x) == id); if (t == null) throw No("Этот шаблон уже изменили на компьютере. Обновите список."); return t; }
        // Открытое окно шаблонов при сохранении записало бы поверх свой список.
        static void Free() { if (Application.Current.Windows.OfType<TemplatesWindow>().Any()) throw No("Закройте на компьютере окно «Шаблоны действий» и повторите."); }
        static D Reminders()
        {
            return new D { { "items", ReminderStore.Load().Where(r => r.Live).OrderBy(r => r.When).Select(r => new D { { "id", r.Id }, { "text", r.Text }, { "when", Phrase.Say(r.When.Value, DateTime.Now) + (r.Repeat.Length > 0 ? " · " + Phrase.SayRepeat(r.Repeat, r.At ?? r.When.Value) : "") }, { "late", r.When.Value < DateTime.Now }, { "at", Reminder.Ms(r.When.Value.ToUniversalTime()) } }).ToList() } };
        }
        static D Notes() { return new D { { "items", NoteStore.Load().Take(200).Select(n => new D { { "id", Path.GetFileName(n.File) }, { "title", n.Title }, { "text", n.Text }, { "was", Mark(n.Text) } }).ToList() } }; }
        static Note Note1(string id) { Note n = NoteStore.Load().FirstOrDefault(x => Path.GetFileName(x.File) == id); if (n == null) throw No("Этой заметки больше нет."); return n; }
    }
}
