// Сессии Grok Build для телефона. Историю читаем из файлов Grok, работу ведёт «grok agent stdio» (JSON-RPC построчно).
// Каждое изменение файла и каждая команда ждут ответа человека на телефоне, даже если в самом Grok вопросы выключены.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRingLink
{
    static class Grok
    {
        class Entry { public string Kind, Text, Tool; public bool Done; public long Rev; }
        class Question { public object Id; public string Title, Detail; public List<D> Options; }
        class Session
        {
            public string Key, Id, Cwd, Title, Dir; public bool Named; public List<Entry> Log = new List<Entry>(); public List<Question> Ask = new List<Question>();
            public long Rev = 1, Offset = -1; public bool Busy, Auto, Stop, Mute; public int Attached; // номер запуска агента, к которому сессия подключена
        }
        const int Tail = 12 << 20, Keep = 300;
        static readonly object gate = new object();
        static readonly Dictionary<string, Session> all = new Dictionary<string, Session>();
        static readonly Dictionary<int, Action<D>> waits = new Dictionary<int, Action<D>>();
        static Process agent; static int run, next; static DateTime used = DateTime.UtcNow; static Timer idle;

        static string HomeDir { get { return Environment.GetEnvironmentVariable("GROK_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".grok"); } }
        static string Exe { get { return Path.Combine(HomeDir, "bin", "grok.exe"); } }
        static string Projects { get { return Path.Combine(Desk.Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NeoRing Проекты"); } }
        static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 500 }; } }
        static string S(object o, string k) { var d = o as D; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v as string ?? "" : ""; }
        static D M(object o, string k) { var d = o as D; object v; return d != null && d.TryGetValue(k, out v) ? v as D : null; }
        static string Cut(string s, int n) { return s.Length > n ? s.Substring(0, n) + "\n… (дальше обрезано)" : s; }

        public static byte[] Phone(byte[] p)
        {
            var q = Json.Deserialize<D>(Encoding.UTF8.GetString(p)); string op = S(q, "op"), id = S(q, "id"), text = S(q, "text").Trim();
            if (!Remote.Allowed) throw new Exception("Управление выключено на компьютере");
            if (text.Length > (S(q, "kit") == "text" ? 2000000 : 20000)) throw new Exception("Слишком длинное сообщение");
            if (S(q, "kit").Length > 0) return Ring(q);
            if (!File.Exists(Exe)) throw new Exception("Компьютер не нашёл Grok Build. Установите его и войдите в свой аккаунт");
            lock (gate) used = DateTime.UtcNow;
            object r;
            if (op == "list") r = List();
            else if (op == "new") r = New(S(q, "name").Trim(), S(q, "cwd"), text);
            else
            {
                Session s = Find(id);
                if (op == "state") r = State(s, Convert.ToInt64(q["since"]), Math.Min(10, Convert.ToInt32(q["wait"])));
                else if (op == "send") { Send(s, text); r = new D(); }
                else if (op == "stop") { Stop(s); r = new D(); }
                else if (op == "auto") { SetAuto(s, (bool)q["on"]); r = new D(); }
                else if (op == "answer") { Answer(s, S(q, "ask"), (bool)q["yes"]); r = new D(); }
                else if (op == "rename") { Name(s, text); r = new D(); }
                else throw new Exception("Компьютер не понял просьбу");
            }
            return Encoding.UTF8.GetBytes(Json.Serialize(r));
        }

        // Всё, кроме Grok, ведёт сама NeoRing: просьба уходит ей по каналу, доступному только этому пользователю Windows.
        public static string Channel = "NeoRing.Grok";
        static byte[] Ring(D q)
        {
            q["act"] = S(q, "op"); q["op"] = "phone"; string a;
            using (var p = new NamedPipeClientStream(".", Channel, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                try { p.Connect(1500); } catch (TimeoutException) { throw new Exception("Запустите на компьютере новую версию NeoRing"); }
                using (new Timer(delegate { try { p.Dispose(); } catch (Exception) { } }, null, 40000, Timeout.Infinite))
                    try
                    {
                        byte[] b = new UTF8Encoding(false).GetBytes(Json.Serialize(q) + "\n"); p.Write(b, 0, b.Length); p.Flush();
                        a = new StreamReader(p, new UTF8Encoding(false)).ReadLine();
                    }
                    catch (ObjectDisposedException) { a = null; } catch (IOException) { a = null; }
            }
            var r = a == null ? null : Json.Deserialize<D>(a); if (r == null) throw new Exception("NeoRing на компьютере не ответила. Повторите ещё раз");
            object ok; if (!r.TryGetValue("ok", out ok) || !Equals(ok, true)) { string why = S(r, "error").TrimEnd('.'); throw new Exception(why == "Эта версия NeoRing так не умеет" ? "Обновите NeoRing на компьютере" : why); }
            return Encoding.UTF8.GetBytes(a);
        }

        // ---- Список и история из файлов Grok ----
        static HashSet<string> Elsewhere() // сессии, открытые сейчас в окне Grok на компьютере
        {
            var r = new HashSet<string>();
            try
            {
                int mine; lock (gate) mine = agent == null ? 0 : agent.Id;
                foreach (D a in Json.Deserialize<List<D>>(Shared(Path.Combine(HomeDir, "active_sessions.json"))))
                {
                    int pid = Convert.ToInt32(a["pid"]);
                    if (pid != mine) try { using (Process.GetProcessById(pid)) r.Add(S(a, "session_id")); } catch (ArgumentException) { }
                }
            }
            catch (Exception) { }
            return r;
        }
        static string Shared(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return new StreamReader(s, Encoding.UTF8).ReadToEnd(); }
        static List<Session> Known()
        {
            var l = new List<Tuple<DateTime, Session>>(); string root = @"\\?\" + Path.Combine(HomeDir, "sessions");
            if (Directory.Exists(root)) foreach (var d in new DirectoryInfo(root).GetDirectories().SelectMany(x => x.GetDirectories()))
                try
                {
                    var f = new FileInfo(Path.Combine(d.FullName, "summary.json")); if (!f.Exists) continue;
                    var j = Json.Deserialize<D>(Shared(f.FullName)); if (S(j, "session_kind").Length > 0) continue; // разовые запросы программ сюда не нужны
                    string t = S(j, "generated_title"); if (t.Length == 0) t = S(j, "session_summary");
                    string own = Path.Combine(d.FullName, "neoring-title.txt"); if (File.Exists(own)) { string n = Shared(own).Trim(); if (n.Length > 0) t = n.Length > 90 ? n.Substring(0, 90).TrimEnd() + "…" : n; }
                    DateTime at; if (!DateTime.TryParse(S(j, "last_active_at"), null, System.Globalization.DateTimeStyles.AdjustToUniversal, out at)) at = f.LastWriteTimeUtc;
                    l.Add(Tuple.Create(at, new Session { Id = S(M(j, "info"), "id"), Key = S(M(j, "info"), "id"), Cwd = S(M(j, "info"), "cwd"), Title = t, Dir = d.FullName, Offset = (long)(at - new DateTime(1970, 1, 1)).TotalMilliseconds }));
                }
                catch (Exception) { } // файл как раз пишется
            return l.OrderByDescending(x => x.Item1).Select(x => x.Item2).ToList();
        }
        static object List()
        {
            var open = Elsewhere(); var known = Known(); var rows = new List<D>();
            lock (gate)
            {
                foreach (Session s in all.Values.Where(x => x.Busy && !known.Any(k => k.Id == x.Id))) rows.Add(Row(s, s, false, 0));
                foreach (Session k in known.Take(60)) { Session s; all.TryGetValue(k.Id, out s); rows.Add(Row(k, s, open.Contains(k.Id), k.Offset)); }
            }
            return new D { { "sessions", rows }, { "folders", known.Select(k => k.Cwd).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).Take(40).ToList() }, { "projects", Projects } };
        }
        static D Row(Session k, Session live, bool open, long time) { return new D { { "id", k.Key }, { "title", k.Title ?? "" }, { "cwd", k.Cwd }, { "time", time }, { "busy", live != null && live.Busy }, { "ask", live != null && live.Ask.Count > 0 }, { "open", open } }; }
        static Session Find(string id)
        {
            lock (gate) { Session s; if (all.TryGetValue(id, out s)) return s; }
            Session k = Known().FirstOrDefault(x => x.Id == id);
            if (k == null) throw new Exception("Компьютер не нашёл эту сессию");
            k.Offset = -1;
            lock (gate) { Session s; if (all.TryGetValue(id, out s)) return s; all[id] = k; return k; }
        }
        // Дочитывает то, что появилось в файле истории. Файлы бывают больше ста мегабайт, поэтому сначала берётся только конец.
        static void Pull(Session s)
        {
            if (s.Busy || s.Dir == null) return;
            string f = Path.Combine(s.Dir, "updates.jsonl"); if (!File.Exists(f)) return;
            using (var r = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bool cut = s.Offset < 0 && r.Length > Tail; if (s.Offset < 0) s.Offset = cut ? r.Length - Tail : 0;
                if (r.Length <= s.Offset) { s.Offset = Math.Min(s.Offset, r.Length); return; }
                r.Position = s.Offset; var b = new byte[(int)Math.Min(r.Length - s.Offset, Tail)]; int n = 0, k; while (n < b.Length && (k = r.Read(b, n, b.Length - n)) > 0) n += k;
                int from = cut ? Array.IndexOf(b, (byte)10, 0, n) + 1 : 0, last = Array.LastIndexOf(b, (byte)10, n - 1, n) + 1;
                if (last <= from) { if (n == Tail) s.Offset += n; return; }
                s.Offset += last;
                foreach (string line in Encoding.UTF8.GetString(b, from, last - from).Split('\n'))
                    if (line.Contains("\"session/update\"") && (line.Contains("_message_chunk\"") || line.Contains("\"tool_call")))
                        try { Update(s, M(M(Json.Deserialize<D>(line), "params"), "update"), true); } catch (Exception) { }
            }
        }

        // ---- Журнал ----
        static void Touch(Session s, Entry e) { e.Rev = ++s.Rev; Monitor.PulseAll(gate); }
        static void Add(Session s, string kind, string text, string tool = null) { var e = new Entry { Kind = kind, Text = text, Tool = tool }; s.Log.Add(e); Touch(s, e); }
        static void Update(Session s, D u, bool file)
        {
            string k = S(u, "sessionUpdate");
            if (k == "agent_message_chunk" || k == "user_message_chunk")
            {
                if (k[0] == 'u' && !file) return; // своё сообщение уже показано
                string t = S(M(u, "content"), "text"), kind = k[0] == 'u' ? "u" : "a"; if (t.Length == 0) return;
                Entry e = s.Log.LastOrDefault(); if (e != null && e.Kind == kind) { if (e.Text.Length < 60000) { e.Text += t; Touch(s, e); } } else Add(s, kind, t);
            }
            else if (k == "tool_call" || k == "tool_call_update")
            {
                string id = S(u, "toolCallId"), text = Tool(u, s.Cwd), st = S(u, "status"); Entry e = s.Log.LastOrDefault(x => x.Tool == id);
                if (e == null) { Add(s, "t", text, id); e = s.Log.Last(); }
                else if (k == "tool_call_update" && u.ContainsKey("rawInput") && text != e.Text) { e.Text = text; Touch(s, e); }
                if (st == "failed" && !e.Done) { e.Done = true; e.Text += " (не получилось)"; Touch(s, e); }
                else if (st == "completed" && !e.Done) { e.Done = true; Touch(s, e); }
            }
        }
        static string Tool(D u, string cwd)
        {
            D i = M(u, "rawInput"); string t = S(u, "title"), f = S(i, "file_path"), c = S(i, "command"); if (f.Length == 0) f = S(i, "path"); if (f.Length == 0) f = S(i, "target_file"); if (f.Length == 0) f = S(i, "target_directory");
            string name = c.Length > 0 ? "Команда: " + c : f.Length > 0 ? (S(u, "kind") == "read" || t.StartsWith("read", StringComparison.OrdinalIgnoreCase) || t.StartsWith("list", StringComparison.OrdinalIgnoreCase) ? "Смотрю: " : "Файл: ") + f : t;
            if (name == t && (t.StartsWith("Read `") || t.StartsWith("List `"))) name = "Смотрю: " + t.Substring(6).TrimEnd('`');
            cwd = cwd.Replace("/", "\\"); name = name.Replace(cwd + "\\", "").Replace(cwd, "папку проекта"); // полный путь на телефоне занимает три строки
            return name.Length > 300 ? name.Substring(0, 300) + "…" : name;
        }
        static object State(Session s, long since, int wait)
        {
            bool open = Elsewhere().Contains(s.Id ?? ""); var end = DateTime.UtcNow.AddSeconds(wait);
            lock (gate)
                while (true)
                {
                    try { Pull(s); } catch (IOException) { }
                    int left = (int)(end - DateTime.UtcNow).TotalMilliseconds;
                    if (s.Rev > since || left <= 0)
                    {
                        int first = Math.Max(0, s.Log.Count - Keep);
                        return new D { { "id", s.Key }, { "rev", s.Rev }, { "title", s.Title ?? "" }, { "cwd", s.Cwd }, { "busy", s.Busy }, { "auto", s.Auto }, { "open", open && !s.Busy }, { "first", first },
                            { "log", s.Log.Select((e, n) => new { e, n }).Where(x => x.n >= first && x.e.Rev > since).Select(x => new D { { "n", x.n }, { "k", x.e.Kind }, { "t", Cut(x.e.Text, 30000) }, { "d", x.e.Done } }).ToList() },
                            { "ask", s.Ask.Select(a => new D { { "id", Json.Serialize(a.Id) }, { "title", a.Title }, { "detail", a.Detail } }).ToList() } };
                    }
                    Monitor.Wait(gate, Math.Min(left, 1000)); // раз в секунду смотрим и в файл: на компьютере могли продолжить
                }
        }

        // ---- Работа ----
        static object New(string name, string cwd, string text)
        {
            if (text.Length == 0) throw new Exception("Напишите, что нужно сделать");
            if (cwd.Length > 0) { if (!Directory.Exists(cwd) || !Known().Any(k => string.Equals(k.Cwd, cwd, StringComparison.OrdinalIgnoreCase))) throw new Exception("Компьютер не нашёл эту папку"); }
            else
            {
                name = name.TrimEnd('.', ' ');
                if (name.Length == 0 || name.Length > 60 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new Exception("Название проекта: от 1 до 60 знаков, без знаков \\ / : * ? \" < > |");
                cwd = Path.Combine(Projects, name); Directory.CreateDirectory(cwd);
            }
            var s = new Session { Key = "new-" + Guid.NewGuid().ToString("N"), Cwd = cwd, Title = text.Length > 60 ? text.Substring(0, 60) + "…" : text };
            lock (gate) all[s.Key] = s;
            Send(s, text);
            return new D { { "id", s.Key } };
        }
        static void Send(Session s, string text)
        {
            if (text.Length == 0) throw new Exception("Напишите, что нужно сделать");
            if (s.Id != null && Elsewhere().Contains(s.Id)) throw new Exception("Эта сессия открыта в окне Grok на компьютере. Закройте её там, и можно будет продолжить с телефона");
            lock (gate)
            {
                if (s.Busy) throw new Exception("Grok ещё работает. Дождитесь ответа или нажмите «Стоп»");
                try { Pull(s); } catch (IOException) { }
                s.Busy = true; s.Stop = false; Add(s, "u", text);
            }
            new Thread(delegate() { Work(s, text); }) { IsBackground = true }.Start();
        }
        static void Work(Session s, string text)
        {
            string error = null;
            try
            {
                int at = Start();
                if (s.Attached != at)
                {
                    var o = new D { { "cwd", s.Cwd }, { "mcpServers", new object[0] }, { "_meta", new D { { "yoloMode", false }, { "autoMode", false } } } };
                    if (s.Id != null) { o["sessionId"] = s.Id; s.Mute = true; try { Call("session/resume", o, 180); } finally { s.Mute = false; } }
                    else { string id = S(Call("session/new", o, 90), "sessionId"); lock (gate) { s.Id = id; s.Key = id; all[id] = s; } }
                    s.Attached = at;
                }
                bool stop; lock (gate) stop = s.Stop;
                if (!stop)
                {
                    string why = S(Call("session/prompt", new D { { "sessionId", s.Id }, { "prompt", new[] { new D { { "type", "text" }, { "text", text } } } } }, 0), "stopReason");
                    if (why == "cancelled") error = "Остановлено"; else if (why != "end_turn") error = "Grok остановился: " + why;
                }
                else error = "Остановлено";
            }
            catch (Exception ex) { error = "Не получилось: " + ex.Message; }
            Thread.Sleep(700); // Grok дописывает историю на диск
            if (s.Dir == null && s.Id != null) { Session k = Known().FirstOrDefault(x => x.Id == s.Id); if (k != null) { s.Dir = k.Dir; if (!s.Named && k.Title.Length > 0) s.Title = k.Title; } }
            if (s.Named && s.Dir != null) { string path = Path.Combine(s.Dir, "neoring-title.txt"), tmp = path + ".new"; try { File.WriteAllText(tmp, s.Title ?? "", new UTF8Encoding(false)); if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            lock (gate)
            {
                if (error != null) Add(s, "e", error);
                try { if (s.Dir != null) s.Offset = new FileInfo(Path.Combine(s.Dir, "updates.jsonl")).Length; } catch (IOException) { }
                s.Busy = false; s.Ask.Clear(); s.Rev++; used = DateTime.UtcNow; Monitor.PulseAll(gate);
            }
        }
        static void Name(Session s, string title)
        {
            title = string.Join(" ", (title ?? "").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            if (title.Length == 0) throw new Exception("Напишите имя сессии."); if (title.Length > 90) title = title.Substring(0, 90).TrimEnd() + "…";
            string dir = s.Dir; if (dir == null && s.Id != null) { Session k = Known().FirstOrDefault(x => x.Id == s.Id); if (k != null) dir = s.Dir = k.Dir; }
            if (dir != null) { string path = Path.Combine(dir, "neoring-title.txt"), tmp = path + ".new"; File.WriteAllText(tmp, title, new UTF8Encoding(false)); if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path); }
            lock (gate) { s.Named = true; s.Title = title; s.Rev++; Monitor.PulseAll(gate); }
        }
        static void Stop(Session s)
        {
            List<Question> ask; lock (gate) { if (!s.Busy) return; s.Stop = true; ask = s.Ask.ToList(); s.Ask.Clear(); s.Rev++; Monitor.PulseAll(gate); }
            foreach (Question a in ask) Reply(a.Id, new D { { "outcome", new D { { "outcome", "cancelled" } } } });
            if (s.Id != null) Write(new D { { "jsonrpc", "2.0" }, { "method", "session/cancel" }, { "params", new D { { "sessionId", s.Id } } } });
        }
        static void SetAuto(Session s, bool on)
        {
            List<Question> ask; lock (gate) { s.Auto = on; ask = on ? s.Ask.ToList() : new List<Question>(); if (on) s.Ask.Clear(); s.Rev++; Monitor.PulseAll(gate); }
            foreach (Question a in ask) Choose(a, true);
        }
        static void Answer(Session s, string id, bool yes)
        {
            Question a; lock (gate) { a = s.Ask.FirstOrDefault(x => Json.Serialize(x.Id) == id); if (a == null) return; s.Ask.Remove(a); s.Rev++; Monitor.PulseAll(gate); }
            Choose(a, yes);
        }
        // Только разовый ответ: «разрешать всегда» Grok запоминает и для работы за компьютером.
        static void Choose(Question a, bool yes)
        {
            D o = a.Options.FirstOrDefault(x => S(x, "kind") == (yes ? "allow_once" : "reject_once"));
            Reply(a.Id, new D { { "outcome", o == null ? new D { { "outcome", "cancelled" } } : new D { { "outcome", "selected" }, { "optionId", S(o, "optionId") } } } });
        }

        // ---- Агент ----
        static int Start()
        {
            lock (waits)
            {
                lock (gate) if (agent != null && !agent.HasExited) return run;
                var p = Process.Start(new ProcessStartInfo(Exe, "agent stdio") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = new UTF8Encoding(false), WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
                p.ErrorDataReceived += delegate { }; p.BeginErrorReadLine();
                lock (gate) { agent = p; run++; used = DateTime.UtcNow; if (idle == null) idle = new Timer(delegate { Rest(); }, null, 60000, 60000); }
                new Thread(delegate() { Listen(p); }) { IsBackground = true }.Start();
            }
            Call("initialize", new D { { "protocolVersion", 1 }, { "clientCapabilities", new D() } }, 60);
            return run;
        }
        static void Rest() { lock (gate) if (agent != null && !all.Values.Any(s => s.Busy) && (DateTime.UtcNow - used).TotalMinutes > 10) Kill(); }
        public static void Kill() { Process p; lock (gate) { p = agent; agent = null; } if (p != null) try { p.Kill(); } catch (Exception) { } }
        static void Write(D m)
        {
            Process p; lock (gate) p = agent; if (p == null) throw new Exception("Grok не запущен");
            byte[] b = Encoding.UTF8.GetBytes(Json.Serialize(m) + "\n"); lock (p) { p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Flush(); }
        }
        static void Reply(object id, D result) { try { Write(new D { { "jsonrpc", "2.0" }, { "id", id }, { "result", result } }); } catch (Exception) { } }
        static D Call(string method, D args, int seconds)
        {
            D got = null; int id; using (var done = new ManualResetEvent(false))
            {
                Action<D> on = delegate(D d) { got = d; done.Set(); };
                lock (gate) { id = ++next; waits[id] = on; }
                try { Write(new D { { "jsonrpc", "2.0" }, { "id", id }, { "method", method }, { "params", args } }); if (!done.WaitOne(seconds == 0 ? -1 : seconds * 1000)) throw new Exception("Grok долго не отвечает"); }
                finally { lock (gate) waits.Remove(id); }
            }
            if (got == null) throw new Exception("Grok закрылся");
            D e = M(got, "error"); if (e != null) throw new Exception(Cut(S(e, "message"), 300));
            return M(got, "result") ?? new D();
        }
        static void Listen(Process p)
        {
            try { string line; while ((line = p.StandardOutput.ReadLine()) != null) if (line.Length > 0) try { Take(Json.Deserialize<D>(line)); } catch (ArgumentException) { } catch (InvalidOperationException) { } }
            catch (Exception) { }
            Action<D>[] left; lock (gate) { left = waits.Values.ToArray(); waits.Clear(); if (agent == p) agent = null; }
            foreach (var a in left) a(null);
        }
        static void Take(D m)
        {
            object id; bool has = m.TryGetValue("id", out id) && id != null; string method = S(m, "method"); D a = M(m, "params");
            if (method.Length == 0) { Action<D> on = null; lock (gate) if (id is int) waits.TryGetValue((int)id, out on); if (on != null) on(m); return; }
            if (method == "session/update") { lock (gate) { Session s = all.Values.FirstOrDefault(x => x.Id != null && x.Id == S(a, "sessionId")); if (s != null && s.Busy && !s.Mute) Update(s, M(a, "update"), false); } return; }
            if (!has) return;
            if (method != "session/request_permission") { Write(new D { { "jsonrpc", "2.0" }, { "id", id }, { "error", new D { { "code", -32601 }, { "message", "Method not found" } } } }); return; }
            D c = M(a, "toolCall"), input = M(c, "rawInput"); var detail = new StringBuilder(S(input, "command"));
            if (detail.Length == 0)
            {
                object l; if (c != null && c.TryGetValue("content", out l) && l is IEnumerable && !(l is string)) foreach (object x in (IEnumerable)l) if (S(x, "type") == "diff") detail.Append(S(x, "path") + "\n" + (S(x, "oldText").Length > 0 ? "Было:\n" + Cut(S(x, "oldText"), 1500) + "\n\nСтанет:\n" : "") + Cut(S(x, "newText"), 3000) + "\n");
                string f = S(input, "file_path"), was = S(input, "old_string"), now = S(input, "content") + S(input, "new_string");
                if (detail.Length == 0 && f.Length > 0) detail.Append(f + "\n" + (was.Length > 0 ? "Было:\n" + Cut(was, 1500) + "\n\nСтанет:\n" : "") + Cut(now, 3000));
                if (detail.Length == 0 && input != null) detail.Append(Json.Serialize(input));
            }
            object os; var q = new Question { Id = id, Title = S(input, "command").Length > 0 ? "Выполнить команду на компьютере?" : S(c, "kind") == "edit" ? "Изменить файл?" : S(c, "title"), Detail = Cut(detail.ToString().Trim(), 6000), Options = a.TryGetValue("options", out os) ? ((IEnumerable)os).OfType<D>().ToList() : new List<D>() };
            bool auto; lock (gate)
            {
                Session s = all.Values.FirstOrDefault(x => x.Id == S(a, "sessionId")) ?? all.Values.FirstOrDefault(x => x.Busy); // помощник Grok спрашивает от своего имени
                if (s == null) { ThreadPool.QueueUserWorkItem(delegate { Choose(q, false); }); return; }
                auto = s.Auto; if (!auto) { s.Ask.Add(q); s.Rev++; Monitor.PulseAll(gate); }
            }
            if (auto) Choose(q, true);
        }
    }
}
