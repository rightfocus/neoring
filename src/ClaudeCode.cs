// Сессии Claude Code: создать, продолжить, остановить, убрать. Всё делает установленная программа claude.exe своими командами.
// Kit описывает, что умеет помощник с сессиями; окно сессий одно и то же для Claude Code, Grok Build и Cursor.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace NeoRing
{
    abstract class Kit
    {
        public string Key, Name, Title; // Key: claude, grok или cursor; Name: кто работает; Title: как называется программа
        public static readonly Kit Claude = new ClaudeCode(), Grok = new GrokKit(), Cursor = new CursorKit();
        public static readonly Kit[] All = { Claude, Grok, Cursor };
        public abstract string Gone { get; } // что будет с удалённой сессией
        public virtual string About { get { return null; } } // чем отличается от остальных, если есть чем
        public virtual bool Copies { get { return true; } }
        public abstract string[][] Modes { get; }
        public abstract List<GrokSession> List();
        public abstract List<GrokLine> Talk(string id);
        public abstract List<string> Models();
        public abstract string Project(string name);
        public abstract string New(string folder, string text, string mode, string model, string tail);
        public abstract void Send(string id, string text, string mode, string model);
        public abstract string Copy(string id, string text, string mode, string model);
        public abstract void Allow(string id);
        public abstract void Stop(string id);
        public abstract void Delete(string id);
        public abstract void Terminal(string id);
        public abstract void Now(string id, out bool busy, out string step, out string ask, out string error, out string mode);
    }

    class GrokKit : Kit
    {
        public GrokKit() { Key = "grok"; Name = "Grok"; Title = "Grok Build"; }
        public override string Gone { get { return "Переписка исчезнет насовсем, файлы проекта останутся."; } }
        public override string[][] Modes { get { return GrokBuild.Modes; } }
        public override List<GrokSession> List() { return GrokBuild.List(); }
        public override List<GrokLine> Talk(string id) { return GrokBuild.Talk(id); }
        public override List<string> Models() { return GrokBuild.Models(); }
        public override string Project(string name) { return GrokBuild.Project(name); }
        public override string New(string folder, string text, string mode, string model, string tail) { return GrokBuild.New(folder, text, mode, model, tail); }
        public override void Send(string id, string text, string mode, string model) { GrokBuild.Send(id, text, mode, model); }
        public override string Copy(string id, string text, string mode, string model) { return GrokBuild.Copy(id, text, mode, model); }
        public override void Allow(string id) { GrokBuild.Allow(id); }
        public override void Stop(string id) { GrokBuild.Stop(id); }
        public override void Delete(string id) { GrokBuild.Delete(id); }
        public override void Terminal(string id) { GrokBuild.Terminal(id); }
        public override void Now(string id, out bool busy, out string step, out string ask, out string error, out string mode) { GrokBuild.Now(id, out busy, out step, out ask, out error, out mode); }
    }

    class ClaudeCode : Kit
    {
        class Run
        {
            public string Id, Folder, Title, Mode, Model, Step = "", Ask = "", Error = ""; public StringBuilder Text = new StringBuilder();
            public List<GrokLine> Before; public Process P; public IntPtr Job; public bool Busy = true, Stopped; public DateTime At = DateTime.Now;
        }
        public static string Home = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? "", ".claude");
        public static string Projects = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Claude");
        public static string Bin = Path.Combine(Path.GetDirectoryName(Config.Exe), "Удалённые сессии Claude");
        const int MaxRuns = 5;
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        readonly object gate = new object();
        readonly Dictionary<string, Run> runs = new Dictionary<string, Run>();
        readonly Dictionary<string, KeyValuePair<long, GrokSession>> cache = new Dictionary<string, KeyValuePair<long, GrokSession>>();
        static readonly string[][] modes = { new[] { "edit", "Правит файлы в папке" }, new[] { "look", "Только смотрит" }, new[] { "full", "Делает всё без вопросов" } };

        public ClaudeCode() { Key = "claude"; Name = "Claude"; Title = "Claude Code"; }
        public override string Gone { get { return "Переписка переместится в папку «Удалённые сессии Claude» рядом с NeoRing, файлы проекта останутся."; } }
        public override string[][] Modes { get { return modes; } }
        public override List<string> Models() { return new List<string> { "opus", "sonnet", "haiku", "fable" }; }

        // У папок с длинными именами путь выходит длиннее обычного предела Windows. Начало \\?\ его снимает (см. Main).
        static string Root { get { return @"\\?\" + Path.Combine(Home, "projects"); } }
        static object Get(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        static string Str(object o, string k) { object v = Get(o, k); return v == null ? "" : v.ToString(); }
        static bool Yes(object o, string k) { return Get(o, k) as bool? == true; }
        static bool Good(string id) { return Regex.IsMatch(id ?? "", @"\A[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}\z"); }
        static string Cut(string s, int n) { s = Regex.Replace(s ?? "", @"\s+", " ").Trim(); return s.Length <= n ? s : s.Substring(0, n).TrimEnd() + "…"; }
        static object Parse(string line) { try { return Json.DeserializeObject(line); } catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; } }
        static FileStream Look(string f) { return new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
        Run Of(string id) { Run r; lock (gate) return id != null && runs.TryGetValue(id, out r) ? r : null; }
        static string FileOf(string id) { return !Good(id) || !Directory.Exists(Root) ? null : Directory.GetDirectories(Root).Select(d => Path.Combine(d, id + ".jsonl")).FirstOrDefault(File.Exists); }

        // ---- что есть ----
        public override List<GrokSession> List()
        {
            var l = new List<GrokSession>(); var away = Elsewhere();
            if (Directory.Exists(Root))
                foreach (FileInfo f in Directory.GetDirectories(Root).SelectMany(d => new DirectoryInfo(d).GetFiles("*.jsonl")).Where(f => Good(Path.GetFileNameWithoutExtension(f.Name))).OrderByDescending(f => f.LastWriteTimeUtc).Take(120))
                {
                    GrokSession s = null; long mark = f.LastWriteTimeUtc.Ticks ^ f.Length; KeyValuePair<long, GrokSession> had;
                    lock (cache) if (cache.TryGetValue(f.FullName, out had) && had.Key == mark) s = had.Value;
                    try { if (s == null) { s = Read(f); lock (cache) cache[f.FullName] = new KeyValuePair<long, GrokSession>(mark, s); } }
                    catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
                    if (s.Id != null) l.Add(new GrokSession { Id = s.Id, Title = s.Title, Folder = s.Folder, Model = "", At = s.At, By = Name });
                }
            lock (gate)
            {
                foreach (Run r in runs.Values) if (!l.Any(s => s.Id == r.Id)) l.Add(new GrokSession { Id = r.Id, Title = r.Title, Folder = r.Folder, Model = r.Model, At = r.At, By = Name });
                foreach (GrokSession s in l)
                {
                    Run r; if (runs.TryGetValue(s.Id, out r)) { s.State = r.Busy ? "busy" : r.Ask.Length > 0 ? "ask" : r.Error.Length > 0 ? "error" : "idle"; s.Note = r.Busy ? r.Step : r.Ask.Length > 0 ? r.Ask : r.Error; if (r.At > s.At) s.At = r.At; }
                    string how; if (s.State != "busy" && away.TryGetValue(s.Id, out how)) { s.State = "elsewhere"; s.Note = how; }
                }
            }
            return l.OrderByDescending(s => s.At).Take(80).ToList();
        }
        // Имя, папка и время лежат в начале и в конце файла сессии. Целиком его не читаем: он бывает в сотни мегабайт.
        static GrokSession Read(FileInfo f)
        {
            string dir = "", first = "", title = "", auto = "", last = ""; DateTime at = DateTime.MinValue; const int Part = 256 << 10;
            using (var s = Look(f.FullName))
            {
                foreach (string line in Lines(s, 0, Part))
                {
                    if (line.IndexOf("\"cwd\"", StringComparison.Ordinal) < 0) continue; object o = Parse(line); if (o == null) continue;
                    if (dir.Length == 0) dir = Str(o, "cwd"); if (first.Length == 0 && Str(o, "type") == "user") first = Said(o); if (first.Length > 0) break;
                }
                foreach (string line in Lines(s, Math.Max(0, s.Length - 2 * Part), 2 * Part))
                {
                    var t = Regex.Matches(line, "\"timestamp\":\"([^\"]{10,40})\""); DateTime when; if (t.Count > 0 && DateTime.TryParse(t[t.Count - 1].Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out when) && when > at) at = when;
                    if (line.Length > 20000 || !Regex.IsMatch(line, "\"type\":\"(custom-title|ai-title|agent-name|last-prompt)\"")) continue;
                    object o = Parse(line); string k = Str(o, "type"); if (k == "custom-title") title = Str(o, "customTitle"); else if (k == "ai-title") auto = Str(o, "aiTitle"); else if (k == "agent-name") { if (auto.Length == 0) auto = Str(o, "agentName"); } else if (k == "last-prompt") last = Str(o, "lastPrompt");
                }
            }
            // Вопросы, которые NeoRing задаёт сам, в список не идут.
            string leaf = Path.GetFileName(dir.TrimEnd('\\', '/')); if (dir.Length == 0 || first.Length + last.Length + title.Length == 0 || leaf.StartsWith("NeoRing-") || string.Equals(dir.TrimEnd('\\'), Path.GetTempPath().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return new GrokSession();
            string name = new[] { title, auto, Areas.Untail(first), last }.FirstOrDefault(x => x.Trim().Length > 0); return new GrokSession { Id = Path.GetFileNameWithoutExtension(f.Name), Folder = dir, Title = Cut(name, 90), At = at == DateTime.MinValue ? f.LastWriteTime : at };
        }
        // Целые строки из куска файла; обрезанные края пропускаем.
        static IEnumerable<string> Lines(FileStream s, long from, int size)
        {
            s.Position = from; var b = new byte[(int)Math.Min(size, s.Length - from)]; int n = 0, k; while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k;
            var l = Encoding.UTF8.GetString(b, 0, n).Split('\n').ToList(); if (from > 0 && l.Count > 0) l.RemoveAt(0); if (from + n < s.Length && l.Count > 0) l.RemoveAt(l.Count - 1); return l.Where(x => x.Length > 1);
        }
        // Что человек написал сам. Служебные вставки программы и ответы инструментов сюда не попадают.
        static string Said(object o)
        {
            if (Yes(o, "isMeta") || Yes(o, "isSidechain") || Yes(o, "isCompactSummary") || Yes(o, "isVisibleInTranscriptOnly") || Get(o, "toolUseResult") != null) return "";
            object c = Get(Get(o, "message"), "content"); string t = c as string ?? string.Join("\n", (c as object[] ?? new object[0]).Where(x => Str(x, "type") == "text").Select(x => Str(x, "text")));
            t = Regex.Replace(t, @"<(system-reminder|ide_\w+)>.*?</\1>", "", RegexOptions.Singleline).Trim(); return Regex.IsMatch(t, @"\A<[a-z][a-z_-]*[\s>]") || t.StartsWith("[Request interrupted") ? "" : t;
        }
        // Сессии, открытые сейчас в приложении Claude или в терминале: вмешиваться в них нельзя.
        Dictionary<string, string> Elsewhere()
        {
            var l = new Dictionary<string, string>(); string dir = Path.Combine(Home, "sessions"); if (!Directory.Exists(dir)) return l;
            foreach (string f in Directory.GetFiles(dir, "*.json"))
                try
                {
                    object o; using (var r = new StreamReader(Look(f), Encoding.UTF8)) o = Parse(r.ReadToEnd()); int pid; string id = Str(o, "sessionId"); if (!Good(id) || !int.TryParse(Str(o, "pid"), out pid)) continue;
                    Run mine = Of(id); if (mine != null && mine.Busy) continue;
                    using (var p = Process.GetProcessById(pid)) if (Regex.IsMatch(p.ProcessName, "claude|node", RegexOptions.IgnoreCase)) l[id] = (Str(o, "entrypoint").Contains("desktop") ? "открыта в приложении Claude" : "открыта в другом окне") + (Str(o, "status") == "busy" ? ", работает" : Str(o, "status") == "waiting" ? ", ждёт ответа" : "");
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { } catch (InvalidOperationException) { }
            return l;
        }
        public override List<GrokLine> Talk(string id)
        {
            Run r = Of(id); if (r == null || !r.Busy) return History(id);
            var l = r.Before.ToList(); lock (gate) if (r.Text.Length > 0) l.Add(new GrokLine { Who = "grok", Text = r.Text.ToString().Trim() }); return l;
        }
        static List<GrokLine> History(string id)
        {
            var l = new List<GrokLine>(); string f = FileOf(id); if (f == null) return l; int steps = 0; const long Tail = 12 << 20;
            using (var s = Look(f))
            {
                bool part = s.Length > Tail; if (part) s.Position = s.Length - Tail;
                using (var rd = new StreamReader(s, Encoding.UTF8))
                {
                    if (part) rd.ReadLine(); string line;
                    while ((line = rd.ReadLine()) != null)
                    {
                        bool me = line.Contains("\"type\":\"user\""), it = line.Contains("\"type\":\"assistant\""); if (!me && !it) continue;
                        object o = Parse(line); string kind = Str(o, "type");
                        if (kind == "user") { string t = Said(o); if (t.Length > 0) Put(l, ref steps, "me", t); }
                        else if (kind == "assistant" && !Yes(o, "isSidechain"))
                            foreach (object c in Get(Get(o, "message"), "content") as object[] ?? new object[0]) { string k = Str(c, "type"), t = Str(c, "text").Trim(); if (k == "tool_use") steps++; else if (k == "text" && t.Length > 0) Put(l, ref steps, "grok", t); }
                    }
                }
            }
            if (steps > 0) l.Add(GrokBuild.Steps(steps));
            foreach (GrokLine x in l) { x.Text = Areas.Untail(x.Text).Trim(); if (x.Text.Length > 20000) x.Text = x.Text.Substring(0, 20000) + "\n[…дальше обрезано, целиком в терминале…]"; }
            return l.Skip(Math.Max(0, l.Count - 60)).ToList();
        }
        static void Put(List<GrokLine> l, ref int steps, string who, string t)
        {
            if (steps > 0) { l.Add(GrokBuild.Steps(steps)); steps = 0; }
            if (l.Count > 0 && l[l.Count - 1].Who == who) l[l.Count - 1].Text += "\n\n" + t; else l.Add(new GrokLine { Who = who, Text = t });
        }

        // ---- что можно сделать; ошибки приходят исключением с понятным текстом ----
        static string Prompt(string t) { t = (t ?? "").Trim(); if (t.Length == 0) throw new InvalidOperationException("Напишите, что сделать."); if (t.Length > 100000) throw new InvalidOperationException("Слишком длинный текст."); return t; }
        static string Folder(string f)
        {
            f = (f ?? "").Trim().Trim('"'); if (f.Length == 0) throw new InvalidOperationException("Выберите папку, в которой будет работать Claude.");
            try { f = Path.GetFullPath(f); } catch (Exception) { throw new InvalidOperationException("Такой папки не бывает: " + f); }
            if (!Directory.Exists(f)) throw new InvalidOperationException("Папки нет: " + f); return f;
        }
        public override string Project(string name) { return GrokBuild.Project(name, Projects); }
        public override string New(string folder, string text, string mode, string model, string tail)
        {
            text = Prompt(text); string id = Guid.NewGuid().ToString();
            Launch(new Run { Id = id, Folder = Folder(folder), Title = Cut(text, 60), Mode = mode, Model = model, Before = new List<GrokLine> { new GrokLine { Who = "me", Text = text } } }, "--session-id " + id, text + tail); return id;
        }
        GrokSession Free(string id)
        {
            GrokSession s = Good(id) ? List().FirstOrDefault(x => x.Id == id) : null; if (s == null) throw new InvalidOperationException("Этой сессии больше нет.");
            if (s.State == "busy") throw new InvalidOperationException("Claude ещё работает. Дождитесь ответа или нажмите «Стоп»."); return s;
        }
        GrokSession Closed(string id) { GrokSession s = Free(id); if (s.State == "elsewhere") throw new InvalidOperationException("Эта сессия " + s.Note + ". Закройте её там или сделайте копию."); return s; }
        public override void Send(string id, string text, string mode, string model)
        {
            text = Prompt(text); GrokSession s = Closed(id); var before = History(id); before.Add(new GrokLine { Who = "me", Text = text });
            Launch(new Run { Id = id, Folder = Folder(s.Folder), Title = s.Title, Mode = mode, Model = model, Before = before }, "--resume " + id, text);
        }
        public override void Allow(string id)
        {
            Run r = Of(id); if (r == null || r.Busy || r.Ask.Length == 0) throw new InvalidOperationException("Разрешение уже не нужно.");
            Send(id, "Разрешаю: " + r.Ask + ". Продолжай с того места, где остановился.", "full", r.Model);
        }
        public override string Copy(string id, string text, string mode, string model)
        {
            text = Prompt(text); GrokSession s = Free(id); string to = Guid.NewGuid().ToString(); var before = History(id); before.Add(new GrokLine { Who = "me", Text = text });
            Launch(new Run { Id = to, Folder = Folder(s.Folder), Title = s.Title + " (копия)", Mode = mode, Model = model, Before = before }, "--resume " + id + " --fork-session --session-id " + to, text); return to;
        }
        public override void Stop(string id) { Run r = Of(id); if (r == null || !r.Busy) return; r.Stopped = true; lock (gate) { if (r.Job != IntPtr.Zero) Jobs.Kill(r.Job); else try { r.P.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } } }
        // Своей команды удаления у программы нет, поэтому переписка переезжает в отдельную папку и её можно вернуть.
        public override void Delete(string id)
        {
            Closed(id); string f = FileOf(id);
            if (f != null)
            {
                string to = @"\\?\" + Path.Combine(Bin, Path.GetFileName(Path.GetDirectoryName(f))); Directory.CreateDirectory(to); to = Path.Combine(to, id + ".jsonl"); if (File.Exists(to)) File.Move(to, to + "." + DateTime.Now.ToString("yyyyMMddHHmmss"));
                File.Copy(f, to); File.Delete(f);
            }
            lock (gate) runs.Remove(id); lock (cache) cache.Clear();
        }
        public override void Terminal(string id) { GrokSession s = Closed(id); App.CloseRing(); using (Process.Start(new ProcessStartInfo(Exe(), "--resume " + id) { UseShellExecute = true, WorkingDirectory = Folder(s.Folder) })) { } }
        public override void Now(string id, out bool busy, out string step, out string ask, out string error, out string mode) { Run r = Of(id); lock (gate) { busy = r != null && r.Busy; step = r == null ? "" : r.Step; ask = r == null || r.Busy ? "" : r.Ask; error = r == null || r.Busy ? "" : r.Error; mode = r == null ? "" : r.Mode; } }

        // ---- запуск claude.exe ----
        static string Exe() { string e = Ai.Exe("claude"); if (e == null) throw new InvalidOperationException("На этом компьютере не установлена программа Claude Code."); return e; }
        // На вопросы о разрешении в таком запуске отвечать некому: всё, что их требует, не выполняется, а NeoRing потом спрашивает человека.
        public static string Rights(string mode) { return mode == "full" ? "--permission-mode bypassPermissions" : mode == "look" ? "--permission-mode manual --permission-prompts none --disallowedTools \"Edit,Write,NotebookEdit,Bash,PowerShell\"" : "--permission-mode acceptEdits --permission-prompts none"; }
        void Launch(Run r, string which, string text)
        {
            if (!modes.Any(m => m[0] == r.Mode)) r.Mode = "edit"; if (!Regex.IsMatch(r.Model ?? "", @"\A[\w.\-:]{1,80}\z")) r.Model = "";
            Exe(); lock (gate) { Run was; if (runs.TryGetValue(r.Id, out was) && was.Busy) throw new InvalidOperationException("Claude ещё работает в этой сессии."); if (runs.Values.Count(x => x.Busy) >= MaxRuns) throw new InvalidOperationException("Уже работают " + MaxRuns + " сессий. Дождитесь одной из них или остановите."); runs[r.Id] = r; }
            try
            {
                var si = Ai.Hidden("-p --output-format stream-json --verbose --include-partial-messages " + which + " " + Rights(r.Mode) + (r.Model.Length > 0 ? " --model " + r.Model : ""), "claude"); si.WorkingDirectory = r.Folder;
                r.P = Process.Start(si); r.Job = Jobs.Hold(r.P);
            }
            catch (Exception ex) { lock (gate) runs.Remove(r.Id); throw new InvalidOperationException("Claude не запустился: " + ex.Message); }
            new Thread(delegate() { Follow(r, text); }) { IsBackground = true }.Start();
        }
        void Follow(Run r, string text)
        {
            bool ok = false; string fail = ""; var no = new List<string>(); var err = new StringBuilder();
            try
            {
                r.P.ErrorDataReceived += delegate(object o, DataReceivedEventArgs e) { if (e.Data != null) lock (err) if (err.Length < 20000) err.AppendLine(e.Data); }; r.P.BeginErrorReadLine();
                try { byte[] b = new UTF8Encoding(false).GetBytes(text); r.P.StandardInput.BaseStream.Write(b, 0, b.Length); r.P.StandardInput.BaseStream.Flush(); r.P.StandardInput.Close(); } catch (IOException) { } // программа завершилась раньше: причина будет в её выводе
                string line; bool gap = false;
                while ((line = r.P.StandardOutput.ReadLine()) != null)
                {
                    object m = Parse(line); string t = Str(m, "type"); if (Str(m, "parent_tool_use_id").Length > 0) continue; // помощники внутри сессии
                    lock (gate)
                    {
                        if (t == "stream_event")
                        {
                            object e = Get(m, "event"), d = Get(e, "delta"), c = Get(e, "content_block"); string kind = Str(c, "type");
                            if (kind == "thinking") r.Step = "Думает"; else if (kind == "text") { gap = true; r.Step = "Пишет ответ"; }
                            if (Str(d, "type") == "text_delta") { if (gap && r.Text.Length > 0) r.Text.Append("\n\n"); gap = false; r.Text.Append(Str(d, "text")); }
                        }
                        else if (t == "assistant") { foreach (object c in Get(Get(m, "message"), "content") as object[] ?? new object[0]) if (Str(c, "type") == "tool_use") r.Step = Doing(Str(c, "name"), Get(c, "input")); }
                        else if (t == "result")
                        {
                            ok = !Yes(m, "is_error"); if (!ok) fail = Str(m, "result").Length > 0 ? Str(m, "result") : string.Join(" ", (Get(m, "errors") as object[] ?? new object[0]).Select(x => x.ToString()));
                            foreach (object x in Get(m, "permission_denials") as object[] ?? new object[0]) { if (Regex.IsMatch(Str(x, "tool_name"), "^(AskUserQuestion|ExitPlanMode)$")) continue; /* вопрос он задаст текстом */ string w = Want(Str(x, "tool_name"), Get(x, "tool_input")); if (!no.Contains(w)) no.Add(w); }
                        }
                    }
                }
                r.P.WaitForExit();
            }
            catch (IOException) { } catch (InvalidOperationException) { }
            string log; lock (err) log = err.ToString();
            lock (gate)
            {
                r.At = DateTime.Now; r.Step = ""; Jobs.Release(r.Job); r.Job = IntPtr.Zero;
                if (r.Stopped) r.Error = "Остановлено."; else if (!ok) r.Error = Explain(fail.Length > 0 ? fail : log); else if (no.Count > 0) r.Ask = Cut(string.Join("; ", no), 600);
                r.Busy = false; r.P.Dispose();
            }
            if (!r.Stopped) App.SessionDone(this, r.Id, r.Title, r.Ask.Length > 0 ? "Нужно ваше разрешение: " + r.Ask : r.Error.Length > 0 ? r.Error : Cut(r.Text.ToString(), 160));
        }
        static string Leaf(object a) { string f = new[] { "file_path", "notebook_path", "path" }.Select(k => Str(a, k)).FirstOrDefault(x => x.Length > 0) ?? ""; try { return Path.GetFileName(f.TrimEnd('/', '\\')); } catch (ArgumentException) { return f; } }
        static string Want(string tool, object a) { return tool == "Bash" || tool == "PowerShell" ? "выполнить команду " + Str(a, "command") : tool == "Write" || tool == "Edit" || tool == "NotebookEdit" ? "изменить файл " + (Str(a, "file_path").Length > 0 ? Str(a, "file_path") : Leaf(a)) : tool == "Read" ? "прочитать " + Str(a, "file_path") : tool == "WebFetch" ? "открыть страницу " + Str(a, "url") : tool == "WebSearch" ? "искать в интернете: " + Str(a, "query") : "использовать инструмент " + tool; }
        static string Doing(string n, object a) { return n == "Bash" || n == "PowerShell" ? "Команда: " + Cut(Str(a, "command"), 80) : n == "Edit" || n == "Write" || n == "NotebookEdit" ? "Правит " + Leaf(a) : n == "Read" ? "Читает " + Leaf(a) : n.StartsWith("Web") ? "Ищет в интернете" : n == "Grep" || n == "Glob" ? "Смотрит файлы" : "Работает"; }
        static string Explain(string t)
        {
            if (Regex.IsMatch(t, "not logged in|/login|invalid api key|authentication|unauthorized|OAuth token|401", RegexOptions.IgnoreCase)) return "Нужно войти в аккаунт Claude.";
            if (Regex.IsMatch(t, "(usage|session|weekly|5-hour) limit|limit reached|hit your .*limit", RegexOptions.IgnoreCase)) return "Лимит вашего тарифа Claude исчерпан. " + Cut(t, 200);
            t = Cut(t, 400); return "Claude не закончил работу." + (t.Length > 0 ? " " + t : " Попробуйте ещё раз.");
        }
    }
}
