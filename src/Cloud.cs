// Облачные сессии Cursor: те, что видны на cursor.com. Список, ответы, новые сообщения, остановка и архив через официальный доступ Cursor (Cloud Agents API).
// Ключ хранится рядом с программой в зашифрованном виде: прочитать его может только этот пользователь Windows. Уходит он только на api.cursor.com.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace NeoRing
{
    static class CursorCloud
    {
        class Agent { public string Id, Title, Url, Run; public bool Active; public DateTime At, Born; }
        class Turn { public string Id, Status = "", Result, Pr = "", Branch = ""; public DateTime At; public List<GrokLine> Lines; public bool Full; public bool Over { get { return Regex.IsMatch(Status, "^(FINISHED|ERROR|CANCELLED|EXPIRED)$"); } } } // Full: ответ уже получен целиком
        class Live { public string Step = "Работает в облаке"; public StringBuilder Text = new StringBuilder(); public List<GrokLine> Lines = new List<GrokLine>(); public int Steps; public bool Mine, Stopped; }
        class Talked { public List<Turn> Turns = new List<Turn>(); public DateTime Next, Seen; public bool Busy, Ready, More, Known; public string Bad = ""; }
        class Fault : Exception { public readonly int Code; public readonly string Kind; public readonly int Wait; public Fault(int code, string kind, string text, int wait) : base(text) { Code = code; Kind = kind; Wait = wait; } }

        public const string Mark = "В облаке", None = Mark + ", без репозитория", Other = Mark + ": другой адрес…";
        public const string Loading = "Загружаю переписку…", KeyPage = "https://grok.com/dashboard/api-keys";
        public static readonly string[][] Modes = { new[] { "agent", "Делает работу" }, new[] { "plan", "Только составляет план" } };
        public static string Base = "https://api.cursor.com";
        static readonly string Dir = Path.GetDirectoryName(Config.Exe);
        public static string KeyFile = Path.Combine(Dir, "cursor.key"), Store = Path.Combine(Dir, "cursor-cloud.json");
        static readonly byte[] Salt = Encoding.UTF8.GetBytes("NeoRing Cursor");
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static readonly object gate = new object();
        static readonly Dictionary<string, Talked> talks = new Dictionary<string, Talked>(); static readonly Dictionary<string, Live> lives = new Dictionary<string, Live>(); // lives: по номеру ответа
        static readonly Dictionary<string, string> states = new Dictionary<string, string>(); // чем кончился ответ с этим номером
        static readonly HashSet<string> gone = new HashSet<string>(), repos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static List<Agent> agents = new List<Agent>(); static Dictionary<string, string> said; static string key, bad = ""; static bool keyRead, busy, ready; static DateTime next, reposAt; static int era; // era растёт при смене ключа: ответы на старый ключ уже не нужны

        public static bool Is(string id) { return Regex.IsMatch(id ?? "", @"\Abc-[\w\-]{8,80}\z"); }
        static bool IsRun(string id) { return Regex.IsMatch(id ?? "", @"\Arun-[\w\-]{8,80}\z"); }
        static object Get(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        static string Str(object o, string k) { object v = Get(o, k); return v == null ? "" : v.ToString(); }
        static object[] Arr(object o, string k) { return Get(o, k) as object[] ?? new object[0]; }
        static string Cut(string s, int n) { s = Regex.Replace(s ?? "", @"\s+", " ").Trim(); return s.Length <= n ? s : s.Substring(0, n).TrimEnd() + "…"; }
        static DateTime When(object o, string k) { DateTime t; return DateTime.TryParse(Str(o, k), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t.ToLocalTime() : DateTime.Now; }

        // ---- ключ ----
        static string Key()
        {
            lock (gate)
            {
                if (keyRead) return key; keyRead = true;
                try { if (File.Exists(KeyFile)) key = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), Salt, DataProtectionScope.CurrentUser)); }
                catch (CryptographicException) { bad = "Сохранённый ключ Cursor не открылся. Вставьте его ещё раз."; } catch (IOException) { keyRead = false; } catch (UnauthorizedAccessException) { keyRead = false; }
                return key;
            }
        }
        public static bool On { get { return Key() != null; } }
        const string Masked = "Это сокращённая запись ключа из таблицы, по ней войти нельзя. Целиком ключ виден только один раз, сразу после создания. Создайте новый и скопируйте его кнопкой копирования.";
        // Сайт отвечает одинаково на любой неверный ключ. По виду ключа можно сказать, что именно не так; сам ключ не показываем.
        public static string Why(string k)
        {
            const int Whole = 69; // crsr_ и 64 знака
            if (k.StartsWith("xai-")) return "Это ключ типа Grok API (xai-…), он только для моделей. Создайте новый на той же странице, но в поле Type выберите Grok Build.";
            if (k.StartsWith("grok_")) return "Сайт не принял этот ключ. Создайте новый: тип Grok Build, без Team key, в разрешениях отметьте Run agents.";
            if (!k.StartsWith("crsr_")) return "Сайт не принял этот ключ. Он не похож на ключ Grok Build: возможно, скопировалось его название или другой ключ.";
            if (k.Length != Whole) return "Сайт не принял ключ. Похоже, он скопировался не целиком: в нём " + k.Length + " знаков, а обычно " + Whole + ".";
            return "Ключ скопирован целиком, но сайт его не принял. Проверьте, что он не удалён на странице ключей, или создайте новый.";
        }
        // Сначала проверяем ключ, потом сохраняем.
        public static void Connect(string k)
        {
            k = Regex.Replace(k ?? "", @"[\s\u200B-\u200D\u2060\uFEFF""']+", ""); if (Regex.IsMatch(k, @"…|\.\.|\*\*|•")) throw new InvalidOperationException(Masked); if (!Regex.IsMatch(k, @"\A[\x21-\x7E]{16,500}\z")) throw new InvalidOperationException("Это не похоже на ключ. Скопируйте его целиком на странице API Keys.");
            try { Call("GET", "/v1/agents?limit=1", null, k); } catch (Fault f) { if (f.Code == 401) throw new InvalidOperationException(Why(k)); throw; }
            File.WriteAllBytes(KeyFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(k), Salt, DataProtectionScope.CurrentUser));
            lock (gate) { Forget(); key = k; keyRead = true; } Watch();
        }
        public static void Disconnect() { File.Delete(KeyFile); lock (gate) { Forget(); key = null; keyRead = true; } }
        static void Forget() { era++; agents = new List<Agent>(); talks.Clear(); lives.Clear(); states.Clear(); gone.Clear(); repos.Clear(); reposAt = next = DateTime.MinValue; busy = ready = false; bad = ""; }
        public static string Status { get { lock (gate) return bad.Length > 0 ? bad : Key() == null ? "" : ready ? "Сессии с сайта Cursor подключены." : "Загружаю сессии с сайта Cursor…"; } }

        // ---- запросы ----
        static HttpWebRequest Ask(string method, string path, string k)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var q = (HttpWebRequest)WebRequest.Create(Base + path); q.Method = method; q.Headers["Authorization"] = "Bearer " + k; q.UserAgent = "NeoRing"; q.Accept = "application/json";
            q.AllowAutoRedirect = false; q.Timeout = q.ReadWriteTimeout = method == "GET" ? 30000 : 60000; q.ServicePoint.ConnectionLimit = 16; return q; // ключ не должен уйти по чужому адресу
        }
        static object Call(string method, string path, object body, string k = null)
        {
            if ((k = k ?? Key()) == null) throw new InvalidOperationException("Сначала подключите сессии с сайта Cursor."); HttpWebRequest q = Ask(method, path, k);
            try
            {
                if (body != null) { byte[] b = new UTF8Encoding(false).GetBytes(Json.Serialize(body)); q.ContentType = "application/json"; q.ContentLength = b.Length; using (Stream s = q.GetRequestStream()) s.Write(b, 0, b.Length); } else if (method == "POST") q.ContentLength = 0;
                using (var a = (HttpWebResponse)q.GetResponse()) using (var r = new StreamReader(a.GetResponseStream(), Encoding.UTF8))
                {
                    if ((int)a.StatusCode >= 300) throw new Fault((int)a.StatusCode, "", "Cursor перенёс этот адрес. Нужна новая версия NeoRing.", 600); string t = r.ReadToEnd(); return t.Trim().Length == 0 ? null : Json.DeserializeObject(t);
                }
            }
            catch (WebException ex) { throw Explain(ex, method); }
            catch (IOException) { throw new Fault(0, "", Lost(method), 20); }
            catch (ArgumentException) { throw new Fault(0, "", "Cursor прислал непонятный ответ. Попробуйте позже.", 60); }
        }
        static string Lost(string method) { return method == "GET" ? "Нет связи с Cursor. Проверьте интернет." : "Cursor не ответил вовремя. Сообщение могло дойти: посмотрите на сессию через минуту, прежде чем отправлять ещё раз."; }
        static Fault Explain(WebException ex, string method)
        {
            var a = ex.Response as HttpWebResponse; if (a == null) return new Fault(0, "", ex.Status == WebExceptionStatus.NameResolutionFailure || ex.Status == WebExceptionStatus.ConnectFailure ? "Нет связи с Cursor. Проверьте интернет." : Lost(method), 20);
            using (a)
            {
                string t = ""; try { using (var r = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) t = r.ReadToEnd(); } catch (IOException) { } catch (WebException) { }
                object o = null; try { o = Json.DeserializeObject(t); } catch (ArgumentException) { } catch (InvalidOperationException) { } if (Get(o, "error") is Dictionary<string, object>) o = Get(o, "error"); string kind = Str(o, "code"), said1 = Cut(Str(o, "message"), 240); int c = (int)a.StatusCode, w; if (!int.TryParse(a.Headers["Retry-After"], out w)) w = 60; w = Math.Max(5, Math.Min(w, 3600));
                return new Fault(c, kind, c == 401 ? "Ключ Cursor не подошёл или истёк. Создайте новый и вставьте его." : c == 429 ? "Слишком много запросов к Cursor. Подождите около " + Math.Max(1, (w + 59) / 60) + " мин." : c == 404 ? "Этой сессии больше нет на сайте Cursor." : kind == "agent_busy" ? "Cursor ещё работает в этой сессии. Дождитесь ответа или нажмите «Стоп»." : kind == "agent_archived" ? "Эта сессия в архиве. Вернуть её можно на сайте Cursor."
                    : c == 403 ? "Cursor не разрешил это." + (said1.Length > 0 ? " Его ответ: " + said1 : " Проверьте, что у ключа есть доступ к облачным агентам.") : c >= 500 ? "У Cursor сейчас неполадки. Попробуйте позже." : "Cursor не принял запрос." + (said1.Length > 0 ? " Его ответ: " + said1 : ""), c == 429 ? w : c == 401 || c == 403 ? 300 : 60);
            }
        }
        static void Go(ThreadStart a) { new Thread(a) { IsBackground = true }.Start(); }

        // ---- список ----
        // Зовут, пока окно сессий перед глазами. Сам запрос идёт в стороне и не чаще раза в полминуты.
        public static void Watch()
        {
            string k = Key(); if (k == null) return; int e; lock (gate) { if (busy || DateTime.Now < next) return; busy = true; e = era; }
            Go(delegate
            {
                var l = new List<Agent>(); string wrong = ""; int wait = 30; DateTime from = DateTime.Now;
                try
                {
                    string cur = "";
                    for (int page = 0; page < 2; page++)
                    {
                        object o = Call("GET", "/v1/agents?limit=100&includeArchived=false" + (cur.Length > 0 ? "&cursor=" + Uri.EscapeDataString(cur) : ""), null, k); foreach (object a in Arr(o, "items")) if (Is(Str(a, "id")) && Str(a, "status") != "ARCHIVED") l.Add(Read(a));
                        cur = Str(o, "nextCursor"); if (cur.Length == 0) break;
                    }
                    // «Активна» ещё не значит «работает»: точно знает только последний ответ. Спрашиваем про несколько самых свежих.
                    int n = 0; foreach (Agent a in l.Where(x => x.Active && IsRun(x.Run)))
                    {
                        lock (gate) { string s; if (states.TryGetValue(a.Run, out s) || lives.ContainsKey(a.Run)) continue; } if (++n > 6) break;
                        object r = Call("GET", "/v1/agents/" + a.Id + "/runs/" + a.Run, null, k); Turn t = Parse(r); lock (gate) if (e == era && t.Over) states[a.Run] = t.Status;
                    }
                }
                catch (Fault f) { wrong = f.Message; wait = f.Wait; } catch (InvalidOperationException f) { wrong = f.Message; }
                lock (gate)
                {
                    if (e != era) return; busy = false; next = DateTime.Now.AddSeconds(wait); bad = wrong; if (wrong.Length > 0 && l.Count == 0) return;
                    if (wrong.Length > 0) l.AddRange(agents.Where(a => l.All(x => x.Id != a.Id))); else l.AddRange(agents.Where(a => a.Born > from.AddSeconds(-60) && l.All(x => x.Id != a.Id))); // только что созданной в списке может ещё не быть
                    foreach (Agent a in l) { Agent was = agents.FirstOrDefault(x => x.Id == a.Id); if (was != null && was.Born > from) { a.Run = was.Run; a.Active = was.Active; a.Born = was.Born; } } agents = l.Where(a => !gone.Contains(a.Id)).ToList(); ready = true;
                }
            });
        }
        static Agent Read(object a) { string t = Cut(Str(a, "name"), 100); return new Agent { Id = Str(a, "id"), Title = t.Length > 0 ? t : "Без названия", Url = Str(a, "url"), Run = Str(a, "latestRunId"), Active = Str(a, "status") == "ACTIVE", At = When(a, Str(a, "updatedAt").Length > 0 ? "updatedAt" : "createdAt") }; }
        static Turn Parse(object r)
        {
            object b = Arr(Get(r, "git"), "branches").FirstOrDefault(); return new Turn { Id = Str(r, "id"), Status = Str(r, "status"), Result = Get(r, "result") as string, At = When(r, "createdAt"), Branch = Str(b, "branch"), Pr = Str(b, "prUrl") };
        }
        static string State(Agent a) { string s; return lives.ContainsKey(a.Run) ? "busy" : states.TryGetValue(a.Run, out s) ? s == "ERROR" ? "error" : "idle" : a.Active ? "busy" : "idle"; }
        public static List<GrokSession> List()
        {
            if (Key() == null) return new List<GrokSession>();
            lock (gate) return agents.OrderByDescending(a => a.At).Select(a => { Live v; string s = State(a); return new GrokSession { Id = a.Id, Title = a.Title, Folder = "", Model = "", By = "Cursor", Cloud = true, At = a.At, State = s, Note = s == "busy" ? lives.TryGetValue(a.Run, out v) ? v.Step : "" : s == "error" ? "Cursor не закончил работу." : "" }; }).ToList();
        }
        static Agent Of(string id) { Agent a = agents.FirstOrDefault(x => x.Id == id); if (a == null) throw new InvalidOperationException("Этой сессии нет в списке. Подождите немного или откройте её на сайте Cursor."); return a; }
        public static void Now(string id, out bool working, out string step, out string error)
        {
            lock (gate) { Agent a = agents.FirstOrDefault(x => x.Id == id); Live v; string s = a == null ? "" : State(a); working = s == "busy"; step = !working ? "" : lives.TryGetValue(a.Run, out v) ? v.Step : "Работает в облаке"; Talked t; error = s == "error" ? "Cursor не закончил работу." : talks.TryGetValue(id, out t) && t.Ready ? t.Bad : ""; }
        }

        // ---- переписка ----
        static Dictionary<string, string> Said() { if (said == null) try { said = File.Exists(Store) ? Json.Deserialize<Dictionary<string, string>>(File.ReadAllText(Store, Encoding.UTF8)) : null; } catch (ArgumentException) { } catch (InvalidOperationException) { } return said ?? (said = new Dictionary<string, string>()); }
        // Чужие для NeoRing сообщения Cursor не отдаёт, поэтому свои запоминаем сами.
        static void Remember(string run, string text)
        {
            var d = Said(); d[run] = text; while (d.Count > 500) d.Remove(d.Keys.First()); string t = Store + ".new";
            try { File.WriteAllText(t, Json.Serialize(d), new UTF8Encoding(false)); if (File.Exists(Store)) File.Replace(t, Store, null); else File.Move(t, Store); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static Talked Room(string id) { Talked t; if (!talks.TryGetValue(id, out t)) talks[id] = t = new Talked(); return t; }
        static GrokLine Step(string s) { return new GrokLine { Who = "step", Text = s }; }
        public static List<GrokLine> Talk(string id)
        {
            string k = Key(); if (k == null || !Is(id)) return new List<GrokLine>(); bool go = false; int e; var l = new List<GrokLine>();
            lock (gate)
            {
                e = era; Talked t = Room(id); t.Seen = DateTime.Now; if (!t.Busy && DateTime.Now >= t.Next) go = t.Busy = true;
                if (!t.Ready) l.Add(Step(t.Bad.Length > 0 ? t.Bad : Loading));
                else
                {
                    if (t.More) l.Add(Step("Показаны последние ответы. Вся переписка есть на сайте.")); if (t.Turns.Any(x => !Said().ContainsKey(x.Id))) l.Add(Step("Сообщения, написанные на сайте, Cursor не передаёт: здесь видны ответы на них."));
                    foreach (Turn x in t.Turns)
                    {
                        string me; Live v; if (Said().TryGetValue(x.Id, out me)) l.Add(new GrokLine { Who = "me", Text = me });
                        if (lives.TryGetValue(x.Id, out v)) { l.AddRange(v.Lines); if (v.Text.ToString().Trim().Length > 0) l.Add(new GrokLine { Who = "grok", Text = v.Text.ToString().Trim() }); }
                        else if (x.Lines != null) l.AddRange(x.Lines); else if ((x.Result ?? "").Trim().Length > 0) l.Add(new GrokLine { Who = "grok", Text = x.Result.Trim() });
                        if (x.Status == "CANCELLED") l.Add(Step("Остановлено.")); else if (x.Status == "ERROR") l.Add(Step("Cursor не закончил этот ответ.")); else if (x.Status == "EXPIRED") l.Add(Step("Время этого ответа вышло."));
                    }
                    Turn z = t.Turns.LastOrDefault(); if (z != null && z.Pr.Length > 0) l.Add(Step("Изменения: " + z.Pr)); else if (z != null && z.Branch.Length > 0) l.Add(Step("Изменения в ветке " + z.Branch));
                    if (l.Count == 0) l.Add(Step("Ответов пока нет."));
                }
            }
            if (go) Go(delegate { Fetch(id, k, e); }); return l;
        }
        static void Fetch(string id, string k, int e)
        {
            string wrong = ""; int wait = 20; List<Turn> l = null; bool more = false, known;
            try
            {
                lock (gate) known = Room(id).Known; if (!known) { object a = Call("GET", "/v1/agents/" + id, null, k); lock (gate) if (e == era) { foreach (object r in Arr(a, "repos")) Know(Str(r, "url")); Room(id).Known = true; } }
                object o = Call("GET", "/v1/agents/" + id + "/runs?limit=30", null, k); l = Arr(o, "items").Select(Parse).Where(t => IsRun(t.Id)).OrderBy(t => t.At).ToList(); more = Str(o, "nextCursor").Length > 0;
                foreach (Turn t in l.Where(x => x.Over && x.Result == null).Reverse())
                {
                    Turn was; lock (gate) was = e == era ? Room(id).Turns.FirstOrDefault(x => x.Id == t.Id && x.Full) : null; if (was != null) { t.Result = was.Result; t.Full = true; continue; }
                    t.Result = Parse(Call("GET", "/v1/agents/" + id + "/runs/" + t.Id, null, k)).Result; t.Full = true;
                }
            }
            catch (Fault f) { wrong = f.Message; wait = f.Wait; } catch (InvalidOperationException f) { wrong = f.Message; }
            Turn run = null;
            lock (gate)
            {
                if (e != era) return; Talked t = Room(id); t.Busy = false; t.Next = DateTime.Now.AddSeconds(wait); t.Bad = wrong; if (l == null) return;
                foreach (Turn x in l) { Turn was = t.Turns.FirstOrDefault(y => y.Id == x.Id); if (was != null) { x.Lines = was.Lines; if (was.Over && !x.Over) { x.Status = was.Status; x.Result = was.Result; } } if (x.Over) states[x.Id] = x.Status; }
                l.AddRange(t.Turns.Where(y => y.At > DateTime.Now.AddSeconds(-60) && l.All(x => x.Id != y.Id))); // отправленное только что могло ещё не попасть в ответ
                t.Turns = l; t.More = more; t.Ready = true; run = l.LastOrDefault(); Agent a = agents.FirstOrDefault(x => x.Id == id); if (a != null && run != null) { a.Run = run.Id; if (!run.Over) a.Active = true; }
            }
            if (run != null && !run.Over) Follow(id, run.Id, false, k, e);
        }
        static void Know(string url) { if (Regex.IsMatch(url ?? "", @"\Ahttps://[\w.\-]+(:\d+)?/[\w.\-/~%]+\z")) repos.Add(url); }

        // Читаем ответ, пока Cursor его пишет. Чужой ответ читаем, только пока на него смотрят, а свой до конца: о нём надо сказать.
        static void Follow(string id, string run, bool mine, string k, int e)
        {
            Live v; lock (gate) { if (e != era) return; if (lives.TryGetValue(run, out v)) { v.Mine |= mine; return; } if (!mine && lives.Count >= 8) return; lives[run] = v = new Live { Mine = mine }; }
            Go(delegate
            {
                Turn end = null; bool left = false; try { left = !Stream(id, run, v, k, e); } catch (WebException) { } catch (IOException) { } catch (ObjectDisposedException) { }
                DateTime till = DateTime.Now.AddHours(12); string why = "";
                while (!left && DateTime.Now < till)
                {
                    int w = 6; try { end = Parse(Call("GET", "/v1/agents/" + id + "/runs/" + run, null, k)); if (end.Over) break; end = null; } catch (Fault f) { w = Math.Max(6, f.Wait); if (f.Code == 401 || f.Code == 403 || f.Code == 404) { why = f.Message; break; } } catch (InvalidOperationException) { }
                    Thread.Sleep(w * 1000); lock (gate) left = e != era || !Needed(id, v);
                }
                string title, last; bool tell;
                lock (gate)
                {
                    if (e != era) return; lives.Remove(run); if (left || end == null) { if (why.Length > 0) Room(id).Bad = why; Room(id).Next = DateTime.MinValue; if (!v.Mine) return; }
                    if (end != null)
                    {
                        Flush(v); string res = (end.Result ?? "").Trim(); if (res.Length > 0 && !v.Lines.Any(x => x.Who == "grok" && x.Text.Contains(res))) v.Lines.Add(new GrokLine { Who = "grok", Text = res });
                        states[run] = end.Status; end.Lines = v.Lines; end.Full = true; Talked t = Room(id); int i = t.Turns.FindIndex(x => x.Id == run); if (i >= 0) t.Turns[i] = end; else t.Turns.Add(end);
                    }
                    Agent a = agents.FirstOrDefault(x => x.Id == id); if (a != null) { a.At = DateTime.Now; if (a.Run == run) a.Active = false; } title = a == null ? "сессия на сайте" : a.Title; tell = v.Mine && !v.Stopped; GrokLine z = v.Lines.LastOrDefault(x => x.Who == "grok");
                    last = why.Length > 0 ? why : end == null || end.Status == "ERROR" ? "Cursor не закончил работу." : end.Status == "FINISHED" ? z == null ? "Готово." : Cut(z.Text, 160) : "Работа остановлена.";
                }
                if (tell) App.SessionDone(Kit.Cursor, id, title, last);
            });
        }
        static bool Needed(string id, Live v) { return v.Mine || Room(id).Seen > DateTime.Now.AddSeconds(-60); }
        static void Flush(Live v) { string t = v.Text.ToString().Trim(); v.Text.Clear(); if (t.Length > 0) v.Lines.Add(new GrokLine { Who = "grok", Text = t }); if (v.Steps > 0) v.Lines.Add(GrokBuild.Steps(v.Steps)); v.Steps = 0; }
        // false: смотреть перестали.
        static bool Stream(string id, string run, Live v, string k, int e)
        {
            HttpWebRequest q = Ask("GET", "/v1/agents/" + id + "/runs/" + run + "/stream", k); q.Accept = "text/event-stream"; q.ReadWriteTimeout = 180000; var calls = new HashSet<string>();
            using (var a = (HttpWebResponse)q.GetResponse())
            {
                if (a.StatusCode != HttpStatusCode.OK) return true;
                try
                {
                    using (var r = new StreamReader(a.GetResponseStream(), Encoding.UTF8))
                    {
                        string line, ev = ""; var data = new StringBuilder();
                        while ((line = r.ReadLine()) != null)
                        {
                            if (line.StartsWith("event:")) { ev = line.Substring(6).Trim(); continue; } if (line.StartsWith("data:")) { if (data.Length > 0) data.Append('\n'); data.Append(line.Substring(5).TrimStart()); continue; } if (line.Length > 0) continue;
                            object o = null; try { o = Json.DeserializeObject(data.ToString()); } catch (ArgumentException) { } catch (InvalidOperationException) { } string was = ev; ev = ""; data.Clear();
                            lock (gate)
                            {
                                if (e != era || !Needed(id, v)) return false;
                                if (was == "thinking") v.Step = "Думает";
                                else if (was == "assistant") { string s = Str(o, "text"); if (s.Length > 0) { if (v.Steps > 0) Flush(v); v.Text.Append(s); v.Step = "Пишет ответ"; } }
                                else if (was == "tool_call" && Str(o, "status") == "running") { if (calls.Add(Str(o, "callId"))) v.Steps++; v.Step = Doing(Str(o, "name"), Get(o, "args")); }
                                else if (was == "result" || was == "error" || was == "done") return true;
                            }
                        }
                    }
                }
                finally { q.Abort(); } // иначе закрытие ждало бы конца ответа
            }
            return true;
        }
        static string Doing(string n, object a)
        {
            string f = Str(a, "path"); f = f.Substring(f.LastIndexOfAny(new[] { '/', '\\' }) + 1); n = n.ToLowerInvariant();
            return n.Contains("terminal") || n.StartsWith("shell") ? "Команда: " + Cut(Str(a, "command"), 80) : n.StartsWith("read") ? "Читает " + f : n.StartsWith("edit") || n.StartsWith("write") || n.StartsWith("search_replace") ? "Правит " + f : n.StartsWith("delete") ? "Удаляет " + f : n.StartsWith("web") ? "Ищет в интернете" : n.StartsWith("grep") || n.StartsWith("glob") || n.StartsWith("list") || n.Contains("search") ? "Смотрит файлы" : "Работает";
        }

        // ---- что можно сделать ----
        // Репозитории для новой сессии. Cursor просит спрашивать о них редко, поэтому раз в час.
        public static List<string> Repos()
        {
            string k = Key(); if (k == null) return new List<string>(); bool go; int e; lock (gate) { e = era; go = DateTime.Now > reposAt; if (go) reposAt = DateTime.Now.AddHours(1); }
            if (go) try { object o = Call("GET", "/v1/repositories", null, k); lock (gate) if (e == era) foreach (object r in Arr(o, "items")) Know(Str(r, "url")); } catch (Fault) { lock (gate) if (e == era) reposAt = DateTime.Now.AddMinutes(5); }
            lock (gate) return repos.OrderBy(x => x).Take(60).ToList();
        }
        static object Body(string text, string mode, string repo)
        {
            var d = new Dictionary<string, object> { { "prompt", new Dictionary<string, object> { { "text", text } } }, { "mode", mode == "plan" ? "plan" : "agent" } }; if (repo != null) d["repos"] = new object[] { new Dictionary<string, object> { { "url", repo } } }; return d;
        }
        static void Started(string id, object run, string text, string k, int e)
        {
            Turn t = Parse(run); if (!IsRun(t.Id)) return; lock (gate) { if (e != era) return; Remember(t.Id, text); Talked r = Room(id); if (r.Turns.All(x => x.Id != t.Id)) r.Turns.Add(t); t.At = DateTime.Now; r.Bad = ""; Agent a = agents.FirstOrDefault(x => x.Id == id); if (a != null) { a.Run = t.Id; a.Active = true; a.At = a.Born = DateTime.Now; } }
            Follow(id, t.Id, true, k, e);
        }
        public static string New(string where, string text, string mode)
        {
            string repo = null; if (where != None)
            {
                repo = where.StartsWith(Mark + ": ") ? where.Substring(Mark.Length + 2).Trim() : ""; if (repo.Length > 0 && !repo.Contains("://")) repo = "https://" + repo;
                if (!Regex.IsMatch(repo, @"\Ahttps://[\w.\-]+(:\d+)?/[\w.\-/~%]+\z")) throw new InvalidOperationException("Впишите адрес репозитория, например https://github.com/имя/проект.");
            }
            string k = Key(); int e; lock (gate) e = era; object o = Call("POST", "/v1/agents", Body(text, mode, repo), k), a = Get(o, "agent"); string id = Str(a, "id"); if (!Is(id)) throw new InvalidOperationException("Cursor прислал непонятный ответ. Посмотрите на сайте, началась ли сессия.");
            lock (gate) { if (e != era) return id; Agent n = Read(a); n.Born = DateTime.Now; if (Str(a, "name").Length == 0) n.Title = Cut(text, 60); agents.RemoveAll(x => x.Id == id); agents.Add(n); if (repo != null) Know(repo); Room(id).Ready = true; }
            Started(id, Get(o, "run"), text, k, e); return id;
        }
        public static void Send(string id, string text, string mode)
        {
            string k = Key(); int e; lock (gate) { e = era; if (State(Of(id)) == "busy") throw new InvalidOperationException("Cursor ещё работает в этой сессии. Дождитесь ответа или нажмите «Стоп»."); } Started(id, Get(Call("POST", "/v1/agents/" + id + "/runs", Body(text, mode, null), k), "run"), text, k, e);
        }
        public static void Stop(string id)
        {
            string run; lock (gate) { run = Of(id).Run; Live v; if (lives.TryGetValue(run, out v)) v.Stopped = true; } if (!IsRun(run)) return;
            try { Call("POST", "/v1/agents/" + id + "/runs/" + run + "/cancel", null); } catch (Fault f) { if (f.Kind != "run_not_cancellable") { lock (gate) { Live v; if (lives.TryGetValue(run, out v)) v.Stopped = false; } throw; } }
            lock (gate) { next = DateTime.MinValue; Room(id).Next = DateTime.MinValue; }
        }
        // Не удаляем, а убираем в архив: оттуда сессию можно вернуть.
        public static void Archive(string id) { Call("POST", "/v1/agents/" + id + "/archive", null); lock (gate) { gone.Add(id); agents.RemoveAll(a => a.Id == id); } }
        public static string Site(string id) { string u; lock (gate) { Agent a = agents.FirstOrDefault(x => x.Id == id); u = a == null ? "" : a.Url; } return Regex.IsMatch(u ?? "", @"\Ahttps://([\w\-]+\.)*(cursor|grok)\.com/[\w\-/?=&.%]*\z") ? u : "https://cursor.com/agents/" + id; }
    }
}
