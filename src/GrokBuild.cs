// Сессии Grok Build: создать, продолжить, остановить, удалить. Всё делает установленная программа grok.exe своими командами.
// Те же действия доступны телефону через канал \\.\pipe\NeoRing.Grok (см. GrokPipe).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    class GrokSession { public string Id, Title, Folder, Model, State = "idle", Note = "", By = "Grok", Link = "", Peer = ""; public DateTime At; public bool Cloud; } // State: idle, busy, ask (ждёт разрешения), error, elsewhere (открыта в другом окне Grok)
    class GrokLine { public string Who, Text, By = ""; } // Who: me, grok, step

    static class GrokBuild
    {
        // Чем кончилась или как идёт последняя команда этой сессии.
        class Run
        {
            public string Id, Folder, Title, Mode, Model, Step = "", Ask = "", Error = ""; public StringBuilder Text = new StringBuilder();
            public List<GrokLine> Before; public Process P; public IntPtr Job; public bool Busy = true, Stopped, Fork; public DateTime At = DateTime.Now;
        }
        public static readonly string[][] Modes = { new[] { "edit", "Правит файлы в папке" }, new[] { "look", "Только смотрит" }, new[] { "full", "Делает всё без вопросов" } };
        public static string Home = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? "", ".grok");
        public static string Projects = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Grok");
        // Имена папок с русскими буквами Grok записывает кодами, и путь выходит длиннее обычного предела Windows. Начало \\?\ его снимает (см. Main).
        static string Sessions { get { return @"\\?\" + Path.Combine(Home, "sessions"); } }
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static readonly object gate = new object();
        static readonly Dictionary<string, Run> runs = new Dictionary<string, Run>();
        static readonly Dictionary<string, KeyValuePair<DateTime, GrokSession>> cache = new Dictionary<string, KeyValuePair<DateTime, GrokSession>>();
        const int MaxRuns = 5;
        public static bool Working { get { lock (gate) return runs.Values.Any(r => r.Busy); } }

        static Dictionary<string, object> Map(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        static string Str(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
        static bool Good(string id) { return Regex.IsMatch(id ?? "", @"\A[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}\z"); }
        static string Slurp(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd(); }
        static string Cut(string s, int n) { s = Regex.Replace(s ?? "", @"\s+", " ").Trim(); return s.Length <= n ? s : s.Substring(0, n).TrimEnd() + "…"; }
        static Run Of(string id) { Run r; lock (gate) return runs.TryGetValue(id, out r) ? r : null; }

        // ---- что есть ----
        public static List<GrokSession> List()
        {
            var l = new List<GrokSession>(); string root = Sessions; var busy = Elsewhere();
            if (Directory.Exists(root))
                foreach (string g in Directory.GetDirectories(root)) foreach (string d in Directory.GetDirectories(g))
                {
                    string f = Path.Combine(d, "summary.json"); GrokSession s = null;
                    try
                    {
                        if (!File.Exists(f)) continue;
                        DateTime at = File.GetLastWriteTimeUtc(f); KeyValuePair<DateTime, GrokSession> had;
                        lock (cache) if (cache.TryGetValue(f, out had) && had.Key == at) s = had.Value;
                        if (s == null) { s = Read(Slurp(f)); lock (cache) cache[f] = new KeyValuePair<DateTime, GrokSession>(at, s); }
                    }
                    catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } catch (ArgumentException) { continue; }
                    if (s.Id != null)
                    {
                        string title = s.Title, own = Path.Combine(d, "neoring-title.txt");
                        try { if (File.Exists(own)) { string n; using (var rd = new StreamReader(new FileStream(own, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8)) n = rd.ReadToEnd(); n = Cut(n, 90); if (n.Length > 0) title = n; } }
                        catch (IOException) { } catch (UnauthorizedAccessException) { }
                        l.Add(new GrokSession { Id = s.Id, Title = title, Folder = s.Folder, Model = s.Model, At = s.At });
                    }
                }
            lock (gate)
            {
                foreach (Run r in runs.Values) if (!l.Any(s => s.Id == r.Id)) l.Add(new GrokSession { Id = r.Id, Title = r.Title, Folder = r.Folder, Model = r.Model, At = r.At });
                foreach (GrokSession s in l) { Run r; if (runs.TryGetValue(s.Id, out r)) { s.State = r.Busy ? "busy" : r.Ask.Length > 0 ? "ask" : r.Error.Length > 0 ? "error" : "idle"; s.Note = r.Busy ? r.Step : r.Ask.Length > 0 ? r.Ask : r.Error; if (r.At > s.At) s.At = r.At; } if (s.State != "busy" && busy.Contains(s.Id)) s.State = "elsewhere"; }
            }
            return l.OrderByDescending(s => s.At).Take(80).ToList();
        }
        static GrokSession Read(string text)
        {
            object o = Json.DeserializeObject(text); string id = Str(Map(o, "info"), "id"), dir = Str(Map(o, "info"), "cwd"); DateTime at; int n; int.TryParse(Str(o, "num_messages"), out n);
            // Пустые сессии, помощники внутри сессий и вопросы из самого NeoRing в список не идут.
            if (!Good(id) || n == 0 || Str(o, "session_kind").Contains("subagent") || Path.GetFileName(dir.TrimEnd('\\', '/')).StartsWith("NeoRing-")) return new GrokSession();
            if (!DateTime.TryParse(Str(o, "last_active_at").Length > 0 ? Str(o, "last_active_at") : Str(o, "updated_at"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out at)) at = DateTime.MinValue;
            string t = Str(o, "generated_title"); if (t.Length == 0) t = Str(o, "session_summary");
            return new GrokSession { Id = id, Folder = dir, Model = Str(o, "current_model_id"), At = at, Title = t.Length > 0 ? Cut(t, 90) : "Без названия" };
        }
        // Сессии, которые сейчас открыты в других окнах Grok: вмешиваться в них нельзя.
        static HashSet<string> Elsewhere()
        {
            var l = new HashSet<string>(); string f = Path.Combine(Home, "active_sessions.json");
            try
            {
                if (!File.Exists(f)) return l; var a = Json.DeserializeObject(Slurp(f)) as object[]; if (a == null) return l;
                foreach (object o in a)
                {
                    int pid; string id = Str(o, "session_id"); if (!int.TryParse(Str(o, "pid"), out pid)) continue;
                    Run r = Of(id); if (r != null && r.P != null && r.Busy) continue;
                    try { using (var p = Process.GetProcessById(pid)) if (Regex.IsMatch(p.ProcessName, "grok|agent|gork", RegexOptions.IgnoreCase)) l.Add(id); } catch (ArgumentException) { } catch (InvalidOperationException) { }
                }
            }
            catch (IOException) { } catch (ArgumentException) { } catch (UnauthorizedAccessException) { }
            return l;
        }
        public static GrokSession Get(string id) { return List().FirstOrDefault(s => s.Id == id); }
        public static List<string> Folders(IEnumerable<GrokSession> l) { return l.Select(s => s.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).Take(15).ToList(); }
        static List<string> models;
        // Первая модель та, что Grok берёт сам.
        public static List<string> Models()
        {
            if (models != null) return models;
            int code; var m = Regex.Matches(Command("models", 20000, out code), @"(?m)^\s+([*-])\s+(\S+)"); var l = m.Cast<Match>().OrderBy(x => x.Groups[1].Value == "*" ? 0 : 1).Select(x => x.Groups[2].Value).ToList();
            if (l.Count > 0) models = l; return l;
        }
        // Переписка: последние сообщения из файла сессии и то, что Grok пишет прямо сейчас.
        public static List<GrokLine> Talk(string id)
        {
            Run r = Of(id); if (r == null || !r.Busy) return History(id);
            var l = r.Before.ToList(); lock (gate) if (r.Text.Length > 0) l.Add(new GrokLine { Who = "grok", Text = r.Text.ToString().Trim() }); return l;
        }
        static List<GrokLine> History(string id)
        {
            var l = new List<GrokLine>(); string root = Sessions; if (!Good(id) || !Directory.Exists(root)) return l;
            string f = Directory.GetDirectories(root).Select(g => Path.Combine(g, id, "updates.jsonl")).FirstOrDefault(File.Exists); if (f == null) return l;
            int steps = 0; const long Tail = 12 << 20; // у долгих сессий файл бывает больше ста мегабайт
            using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bool part = s.Length > Tail; if (part) s.Position = s.Length - Tail;
                using (var rd = new StreamReader(s, Encoding.UTF8))
                {
                    if (part) rd.ReadLine(); string line;
                    while ((line = rd.ReadLine()) != null)
                    {
                        bool me = line.Contains("\"user_message_chunk\""), it = line.Contains("\"agent_message_chunk\""), act = line.Contains("\"sessionUpdate\":\"tool_call\""); if (!me && !it && !act) continue;
                        Dictionary<string, object> u; try { u = Map(Map(Json.DeserializeObject(line), "params"), "update"); } catch (ArgumentException) { continue; }
                        string kind = Str(u, "sessionUpdate"); if (kind == "tool_call") { steps++; continue; }
                        if (kind != "user_message_chunk" && kind != "agent_message_chunk") continue;
                        string who = kind[0] == 'u' ? "me" : "grok", t = Str(Map(u, "content"), "text");
                        if (who == "me") { var q = Regex.Match(t, @"<user_query>\s*(.*?)\s*</user_query>", RegexOptions.Singleline); if (q.Success) t = q.Groups[1].Value; else if (Regex.IsMatch(t, @"^\s*<[a-z_-]+>")) continue; }
                        if (t.Length == 0) continue;
                        if (steps > 0) { l.Add(Steps(steps)); steps = 0; }
                        if (l.Count > 0 && l[l.Count - 1].Who == who) l[l.Count - 1].Text += t; else l.Add(new GrokLine { Who = who, Text = t });
                    }
                }
            }
            if (steps > 0) l.Add(Steps(steps));
            foreach (GrokLine x in l) { x.Text = Areas.Untail(x.Text).Trim(); if (x.Text.Length > 20000) x.Text = x.Text.Substring(0, 20000) + "\n[…дальше обрезано, целиком в терминале…]"; }
            return l.Skip(Math.Max(0, l.Count - 60)).ToList();
        }
        public static GrokLine Steps(int n) { int a = n % 10, b = n % 100; return new GrokLine { Who = "step", Text = n + (a == 1 && b != 11 ? " действие" : a >= 2 && a <= 4 && (b < 12 || b > 14) ? " действия" : " действий") + " с файлами и командами" }; }

        // ---- что можно сделать; ошибки приходят исключением с понятным текстом ----
        static string Folder(string f)
        {
            f = (f ?? "").Trim().Trim('"'); if (f.Length == 0) throw new InvalidOperationException("Выберите папку, в которой будет работать Grok.");
            try { f = Path.GetFullPath(f); } catch (Exception) { throw new InvalidOperationException("Такой папки не бывает: " + f); }
            if (!Directory.Exists(f)) throw new InvalidOperationException("Папки нет: " + f); return f;
        }
        // Новый проект: пустая папка в «Документы\Grok».
        public static string Project(string name, string root = null)
        {
            name = Regex.Replace(name ?? "", "[\\\\/:*?\"<>|\\x00-\\x1f]+", " ").Trim().TrimEnd('.'); if (name.Length > 60) name = name.Substring(0, 60).Trim();
            if (name.Length == 0) name = "Проект " + DateTime.Now.ToString("yyyy-MM-dd HH-mm");
            root = root ?? Projects; string f = Path.Combine(root, name); for (int i = 2; Directory.Exists(f) || File.Exists(f); i++) f = Path.Combine(root, name + " " + i);
            Directory.CreateDirectory(f); return f;
        }
        static string Prompt(string t) { t = (t ?? "").Trim(); if (t.Length == 0) throw new InvalidOperationException("Напишите, что сделать."); if (t.Length > 100000) throw new InvalidOperationException("Слишком длинный текст."); return t; }
        public static string New(string folder, string text, string mode, string model, string tail = "")
        {
            text = Prompt(text); string id = Guid.NewGuid().ToString();
            Launch(new Run { Id = id, Folder = Folder(folder), Title = Cut(text, 60), Mode = mode, Model = model, Before = new List<GrokLine> { new GrokLine { Who = "me", Text = text } } }, "-s " + id, text + tail); return id;
        }
        static GrokSession Free(string id)
        {
            GrokSession s = Good(id) ? Get(id) : null; if (s == null) throw new InvalidOperationException("Этой сессии больше нет.");
            if (s.State == "busy") throw new InvalidOperationException("Grok ещё работает. Дождитесь ответа или нажмите «Стоп»."); return s;
        }
        public static void Send(string id, string text, string mode, string model)
        {
            text = Prompt(text); GrokSession s = Free(id); if (s.State == "elsewhere") throw new InvalidOperationException("Эта сессия открыта в другом окне Grok. Закройте её там или сделайте копию.");
            var before = History(id); before.Add(new GrokLine { Who = "me", Text = text });
            Launch(new Run { Id = id, Folder = Folder(s.Folder), Title = s.Title, Mode = mode, Model = model, Before = before }, "-r " + id, text);
        }
        // Разрешить то, на чём Grok остановился: до конца этого ответа он работает без вопросов.
        public static void Allow(string id)
        {
            Run r = Of(id); if (r == null || r.Busy || r.Ask.Length == 0) throw new InvalidOperationException("Разрешение уже не нужно.");
            Send(id, "Разрешаю: " + r.Ask + ". Продолжай с того места, где остановился.", "full", r.Model);
        }
        // Копия с той же историей, прежняя сессия остаётся как была.
        public static string Copy(string id, string text, string mode, string model)
        {
            text = Prompt(text); GrokSession s = Free(id); string to = Guid.NewGuid().ToString(); var before = History(id); before.Add(new GrokLine { Who = "me", Text = text });
            Launch(new Run { Id = to, Folder = Folder(s.Folder), Title = s.Title + " (копия)", Mode = mode, Model = model, Before = before, Fork = true }, "-r " + id + " --fork-session -s " + to, text); return to;
        }
        public static void Stop(string id) { Run r = Of(id); if (r == null || !r.Busy) return; r.Stopped = true; Kill(r); }
        public static void Delete(string id)
        {
            GrokSession s = Free(id); if (s.State == "elsewhere") throw new InvalidOperationException("Эта сессия открыта в другом окне Grok. Сначала закройте её там.");
            int code; string o = Command("sessions delete " + id, 30000, out code); if (code != 0) throw new InvalidOperationException("Grok не удалил сессию. " + Cut(o, 300));
            lock (gate) runs.Remove(id); lock (cache) cache.Clear();
        }
        // Своё имя лежит рядом с summary.json: сам Grok generated_title потом переписывает, этот файл он не трогает.
        public static void Rename(string id, string title)
        {
            title = Cut(title, 90); if (title.Length == 0) throw new InvalidOperationException("Напишите имя сессии.");
            string root = Sessions, dir = null;
            if (Good(id) && Directory.Exists(root)) dir = Directory.GetDirectories(root).Select(g => Path.Combine(g, id)).FirstOrDefault(Directory.Exists);
            Run r = Of(id); if (dir == null && r == null) throw new InvalidOperationException("Этой сессии больше нет.");
            if (dir != null)
            {
                string path = Path.Combine(dir, "neoring-title.txt"), tmp = path + ".new";
                File.WriteAllText(tmp, title, new UTF8Encoding(false)); if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                lock (cache) cache.Clear();
            }
            if (r != null) r.Title = title;
        }
        public static void Terminal(string id) { GrokSession s = Free(id); App.CloseRing(); using (Process.Start(new ProcessStartInfo(Exe(), "-r " + id) { UseShellExecute = true, WorkingDirectory = Folder(s.Folder) })) { } }
        // Для телефона: как идёт последняя команда. Для окна: что показать под перепиской.
        public static void Now(string id, out bool busy, out string step, out string ask, out string error, out string mode) { Run r = Of(id); lock (gate) { busy = r != null && r.Busy; step = r == null ? "" : r.Step; ask = r == null || r.Busy ? "" : r.Ask; error = r == null || r.Busy ? "" : r.Error; mode = r == null ? "" : r.Mode; } }

        // ---- запуск grok.exe ----
        static string Exe() { string e = Grok.Exe(); if (e == null) throw new InvalidOperationException("На этом компьютере не установлена программа Grok."); return e; }
        static string Command(string args, int ms, out int code)
        {
            Exe();
            using (var p = Process.Start(Ai.Hidden(args, "grok")))
            {
                p.StandardInput.Close(); var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(ms)) { try { p.Kill(); } catch (InvalidOperationException) { } code = -1; return "Программа Grok не ответила вовремя."; }
                Task.WaitAll(new Task[] { o, e }, 3000); code = p.ExitCode; return (o.IsCompleted ? o.Result : "") + (e.IsCompleted ? e.Result : "");
            }
        }
        // Путь папки для правила «править только здесь». Знаки, которые правило поняло бы по-своему, заменяются на «любой один знак».
        public static string Rights(string mode, string folder)
        {
            if (mode == "full") return "--always-approve";
            if (mode != "edit") return "--permission-mode default";
            string p = Regex.Replace(folder.Replace('\\', '/').TrimEnd('/'), @"[\[\]{}()!,*$~]", "?") + "/**"; return "--permission-mode default --allow \"Edit(" + p + ")\" --allow \"Write(" + p + ")\"";
        }
        static void Launch(Run r, string which, string text)
        {
            if (!Modes.Any(m => m[0] == r.Mode)) r.Mode = "edit"; if (!Regex.IsMatch(r.Model ?? "", @"\A[\w.\-:/]{1,80}\z")) r.Model = "";
            Exe(); lock (gate) { Run was; if (runs.TryGetValue(r.Id, out was) && was.Busy) throw new InvalidOperationException("Grok ещё работает в этой сессии."); if (runs.Values.Count(x => x.Busy) >= MaxRuns) throw new InvalidOperationException("Уже работают " + MaxRuns + " сессий. Дождитесь одной из них или остановите."); runs[r.Id] = r; }
            string ask = Path.Combine(Path.GetTempPath(), "NeoRing-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(ask, text, new UTF8Encoding(false));
                var si = Ai.Hidden("--prompt-file \"" + ask + "\" " + which + " " + Rights(r.Mode, r.Folder) + (r.Model.Length > 0 ? " -m " + r.Model : "") + " --output-format streaming-json --no-auto-update", "grok"); si.WorkingDirectory = r.Folder;
                r.P = Process.Start(si); r.Job = Jobs.Hold(r.P); r.P.StandardInput.Close();
            }
            catch (Exception ex) { lock (gate) runs.Remove(r.Id); try { File.Delete(ask); } catch (IOException) { } throw new InvalidOperationException("Grok не запустился: " + ex.Message); }
            new Thread(delegate() { Follow(r, ask); }) { IsBackground = true }.Start();
        }
        static void Follow(Run r, string ask)
        {
            string stop = "", fail = ""; var err = new StringBuilder();
            try
            {
                r.P.ErrorDataReceived += delegate(object o, DataReceivedEventArgs e) { if (e.Data != null) lock (err) if (err.Length < 20000) err.AppendLine(e.Data); }; r.P.BeginErrorReadLine();
                string line; bool gap = false;
                while ((line = r.P.StandardOutput.ReadLine()) != null)
                {
                    object m; try { m = Json.DeserializeObject(line); } catch (ArgumentException) { continue; }
                    string t = Str(m, "type");
                    lock (gate)
                    {
                        if (t == "text") { if (gap && r.Text.Length > 0) r.Text.Append("\n\n"); gap = false; r.Text.Append(Str(m, "data")); r.Step = "Пишет ответ"; }
                        else if (t == "thought") r.Step = "Думает";
                        else if (t == "tool_call") { gap = true; r.Step = Doing(m); }
                        else if (t == "end") { stop = Str(m, "stopReason"); fail = Str(m, "error"); }
                        else if (t == "error") { stop = "error"; fail = Str(m, "message"); }
                    }
                }
                r.P.WaitForExit();
            }
            catch (IOException) { } catch (InvalidOperationException) { }
            try { File.Delete(ask); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            string log; lock (err) log = err.ToString(); var no = Regex.Match(log, @"permission required: (.+?) was not run", RegexOptions.Singleline);
            lock (gate)
            {
                r.At = DateTime.Now; r.Step = ""; Jobs.Release(r.Job); r.Job = IntPtr.Zero;
                if (r.Stopped) r.Error = "Остановлено.";
                else if (no.Success && stop != "end_turn") r.Ask = Cut(Words(no.Groups[1].Value), 600);
                else if (stop == "refusal") r.Error = "Grok отказался это делать.";
                else if (stop != "end_turn") r.Error = Explain(fail.Length > 0 ? fail : log);
                r.Busy = false; r.P.Dispose();
            }
            if (!r.Stopped) App.SessionDone(Kit.Grok, r.Id, r.Title, r.Ask.Length > 0 ? "Нужно ваше разрешение: " + r.Ask : r.Error.Length > 0 ? r.Error : Cut(r.Text.ToString(), 160));
        }
        static string Words(string s) { return Regex.Replace(Regex.Replace(s, "^Execute ", "выполнить команду "), "^(Edit|Write|Delete) ", m => m.Groups[1].Value == "Delete" ? "удалить " : "изменить файл "); }
        public static string Doing(object m)
        {
            object a = Map(m, "rawInput"); string k = Str(m, "kind"), n = Str(m, "toolName"), f = new[] { "file_path", "target_file", "path", "target_directory" }.Select(x => Str(a, x)).FirstOrDefault(x => x.Length > 0) ?? ""; try { f = Path.GetFileName(f.TrimEnd('/', '\\')); } catch (ArgumentException) { }
            return n.Contains("terminal") ? "Команда: " + Cut(Str(a, "command"), 80) : k == "edit" || n == "write" ? "Правит " + f : k == "read" || n.StartsWith("read") ? "Читает " + f : n.StartsWith("web") ? "Ищет в интернете" : n == "grep" || n == "list_dir" ? "Смотрит файлы" : "Работает";
        }
        static string Explain(string t)
        {
            if (Regex.IsMatch(t, "not logged in|not signed in|sign in|log ?in|unauthorized|401", RegexOptions.IgnoreCase)) return "Нужно войти в аккаунт Grok.";
            if (Regex.IsMatch(t, "--trust|not trusted|folder trust", RegexOptions.IgnoreCase)) return "В этой папке есть свои настройки Grok. Откройте сессию в терминале и подтвердите, что доверяете папке.";
            t = Cut(t, 400); return "Grok не закончил работу." + (t.Length > 0 ? " " + t : " Попробуйте ещё раз.");
        }
        static void Kill(Run r) { lock (gate) { if (r.Job != IntPtr.Zero) Jobs.Kill(r.Job); else try { r.P.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } } }
    }

    // Grok и всё, что он запустил, держатся вместе: «Стоп» и выход из NeoRing останавливают их разом.
    static class Jobs
    {
        [StructLayout(LayoutKind.Sequential)] struct LIMIT { public long a, b; public uint flags; public UIntPtr c, d; public uint e; public UIntPtr f; public uint g, h; public ulong i1, i2, i3, i4, i5, i6; public UIntPtr j, k, l, m; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr sec, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int kind, ref LIMIT l, int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr p);
        [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr job, uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        static void Limit(IntPtr j, uint f) { var l = new LIMIT { flags = f }; SetInformationJobObject(j, 9, ref l, Marshal.SizeOf(typeof(LIMIT))); }
        public static IntPtr Hold(Process p)
        {
            IntPtr j = CreateJobObject(IntPtr.Zero, null); if (j == IntPtr.Zero) return j; Limit(j, 0x2000);
            if (AssignProcessToJobObject(j, p.Handle)) return j; CloseHandle(j); return IntPtr.Zero;
        }
        // Работа закончена: программы, которые Grok открыл для человека, остаются жить.
        public static void Release(IntPtr j) { if (j == IntPtr.Zero) return; Limit(j, 0); CloseHandle(j); }
        public static void Kill(IntPtr j) { TerminateJobObject(j, 1); }
    }

    // Канал для NeoRing Link, через который приходит телефон. Одно подключение: строка JSON с просьбой, строка JSON с ответом.
    // Подключиться может только тот же пользователь Windows и только с этого компьютера; телефон проверяет сам Link.
    static class GrokPipe
    {
        public static string Channel = "NeoRing.Grok"; const int Max = 16 << 20, Places = 8; // Max: длинный документ с телефона приходит целиком. Экран телефона держит одно место, пока ждёт новостей
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public static void Serve() { for (int i = 0; i < Places; i++) new Thread(Loop) { IsBackground = true }.Start(); }
        static void Loop()
        {
            var sec = new PipeSecurity(); sec.SetAccessRuleProtection(true, false);
            sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            sec.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            for (; ; )
                try
                {
                    using (var p = new NamedPipeServerStream(Channel, PipeDirection.InOut, Places, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, sec))
                    {
                        p.WaitForConnection();
                        using (new Timer(delegate { try { p.Dispose(); } catch (Exception) { } }, null, 60000, Timeout.Infinite)) // зависший собеседник не занимает место
                        {
                            string q = Line(p); if (q == null) continue; byte[] a = new UTF8Encoding(false).GetBytes(Answer(q) + "\n"); p.Write(a, 0, a.Length); p.Flush(); p.WaitForPipeDrain();
                        }
                    }
                }
                catch (IOException) { Thread.Sleep(200); } catch (ObjectDisposedException) { } catch (InvalidOperationException) { } catch (UnauthorizedAccessException) { Thread.Sleep(5000); }
        }
        static string Line(Stream s)
        {
            var m = new MemoryStream(); var b = new byte[8192]; int n;
            while (m.Length < Max && (n = s.Read(b, 0, b.Length)) > 0) { int i = Array.IndexOf(b, (byte)10, 0, n); m.Write(b, 0, i < 0 ? n : i); if (i >= 0) return Encoding.UTF8.GetString(m.ToArray()); }
            return null;
        }
        static long Unix(DateTime t) { return t.Year < 1971 ? 0 : (long)(t.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
        public static string Answer(string line)
        {
            try
            {
                var q = Json.DeserializeObject(line) as Dictionary<string, object>; if (q == null) throw new InvalidOperationException("Непонятная просьба.");
                Func<string, string> s = k => { object v; return q.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }; string id = s("id");
                switch (s("op"))
                {
                    case "list": var l = Kit.Grok.Shown(); return Json.Serialize(new { ok = true, sessions = l.Select(x => new { id = x.Id, title = x.Title, folder = x.Folder, model = x.Model, at = Unix(x.At), state = x.State, note = x.Note }), folders = GrokBuild.Folders(l), modes = GrokBuild.Modes.Select(m => new { id = m[0], name = m[1] }) });
                    case "phone": return Phone.Answer(q);
                    case "models": return Json.Serialize(new { ok = true, models = GrokBuild.Models() });
                    case "read":
                        GrokSession g = GrokBuild.Get(id); if (g == null) throw new InvalidOperationException("Этой сессии больше нет.");
                        bool busy; string step, ask, error, mode; GrokBuild.Now(id, out busy, out step, out ask, out error, out mode);
                        return Json.Serialize(new { ok = true, id = id, title = g.Title, folder = g.Folder, state = g.State, step = step, ask = ask, error = error, mode = mode, messages = GrokBuild.Talk(id).Select(x => new { who = x.Who, text = x.Text }) });
                    case "new": string f = s("folder"); id = GrokBuild.New(f.Length > 0 ? f : s("text").Trim().Length == 0 ? "" : GrokBuild.Project(s("name")), s("text"), s("mode"), s("model")); break;
                    case "send": GrokBuild.Send(id, s("text"), s("mode"), s("model")); break;
                    case "copy": id = GrokBuild.Copy(id, s("text"), s("mode"), s("model")); break;
                    case "allow": GrokBuild.Allow(id); break;
                    case "stop": GrokBuild.Stop(id); break;
                    case "delete": GrokBuild.Delete(id); break;
                    default: throw new InvalidOperationException("Эта версия NeoRing так не умеет.");
                }
                return Json.Serialize(new { ok = true, id = id });
            }
            catch (Exception ex) { return Json.Serialize(new { ok = false, error = ex is InvalidOperationException ? ex.Message : "Не получилось: " + ex.Message }); }
        }
    }

    class GrokWindow : NeoWindow
    {
        protected override bool Keeps(NeoWindow w) { return w is Room; }
        protected override double Need { get { return 440; } }
        static Color Mg { get { return Hue.Rgb(0xFF, 0x3D, 0xA8); } }
        static Color Wine { get { return Hue.Rgb(0x5C, 0x1E, 0x46); } }
        static Color Line { get { return Hue.Rgb(0x2B, 0x5C, 0x74); } }
        const string Fresh = "Новый проект";
        readonly DockPanel listPage = new DockPanel(), talkPage = new DockPanel { Visibility = Visibility.Collapsed };
        readonly StackPanel list = new StackPanel(), chat = new StackPanel();
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 8, 0, 8) };
        readonly TextBlock info = Plate(new TextBlock { TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) }), title = Plate(new TextBlock { FontSize = 16, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0) });
        readonly TextBlock status = Plate(new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) }), want = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        readonly TextBox ask = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 76, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 100000 };
        readonly TextBox name = new TextBox { Width = 190, MaxLength = 60, Margin = new Thickness(0, 0, 8, 8), ToolTip = "Название проекта, можно не писать" };
        readonly ComboBox folder = new ComboBox { Width = 250, Margin = new Thickness(0, 0, 8, 8), ToolTip = "Где работать" }, mode = new ComboBox { Width = 224, Margin = new Thickness(0, 8, 8, 0), ToolTip = "Что можно делать без вопросов" }, model = new ComboBox { Width = 170, Margin = new Thickness(0, 8, 8, 0), ToolTip = "Модель" };
        readonly Button go = Btn("Начать"), login = Btn("Войти"), copy = Btn("Копия"), term = Btn("Терминал"), dir = Btn("Папка"), del = Btn("Удалить"), pile = Btn("Пакет задач"), browse = Btn("Выбрать папку…");
        readonly WrapPanel where = new WrapPanel(), tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; readonly Border panel;
        bool Mixed { get { return kit == Kit.Mix; } }
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        readonly List<GrokLine> shown = new List<GrokLine>(); List<GrokSession> all = new List<GrokSession>(); readonly Dictionary<string, string> drafts = new Dictionary<string, string>();
        string id, sign; bool closed, loading, acting, asCopy; int beat; GrokSession now;

        static Button Btn(string s) { return new Button { Content = s, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0) }; }
        static void Pink(Button b) { b.Foreground = Brushes.White; b.Background = new SolidColorBrush(Wine); b.BorderBrush = new SolidColorBrush(Mg); }
        static T Put<T>(DockPanel p, T e, Dock d) where T : UIElement { DockPanel.SetDock(e, d); p.Children.Add(e); return e; }

        Kit kit = Kit.Claude; readonly Dictionary<Kit, Button> tabs = new Dictionary<Kit, Button>(), pick = new Dictionary<Kit, Button>(); // pick: выбор помощника прямо в новой сессии
        readonly WrapPanel who = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        // Другой помощник для той же новой сессии: область, папка и написанный текст остаются.
        void Swap(Kit k)
        {
            if (k == kit || id != null) return; Space from = area; string text = ask.Text, called = name.Text, place = folder.SelectedItem as string ?? Fresh, old = Slot;
            Use(k); drafts.Remove(old); if (from != null) Begin(from); else Open(null);
            if (!place.StartsWith(CursorCloud.Mark)) { if (place == Fresh) folder.SelectedItem = Fresh; else Pick(place); name.Text = called; } ask.Text = text; ask.CaretIndex = text.Length; ask.Focus();
        }
        public void Use(Kit k)
        {
            if (k != kit) { drafts[Slot] = ask.Text; kit = k; all = new List<GrokSession>(); fullOk = false; info.Text = ""; login.Visibility = Visibility.Collapsed; model.Items.Clear(); model.Items.Add(kit.First); model.SelectedIndex = 0; string label = Mixed ? "Кто отвечает" : "Модель"; model.ToolTip = label; AutomationProperties.SetName(model, label); Rights(); listPage.Visibility = Visibility.Visible; ask.Clear(); list.Children.Clear(); Tabs(); cloudBad = ""; secret.Clear(); keyBox.Visibility = Visibility.Collapsed; Cloud(); Open("list"); Check(); }
        }
        string[][] rights; Kit rightsOf; bool rightsSky;
        // Открыта облачная сессия Cursor или для новой выбрано облако.
        bool Sky { get { return kit == Kit.Cursor && (id != null ? CursorCloud.Is(id) : (folder.SelectedItem as string ?? "").StartsWith(CursorCloud.Mark)); } }
        void Rights()
        {
            bool sky = Sky; if (rightsOf != kit || rightsSky != sky) { rightsOf = kit; rightsSky = sky; rights = sky ? CursorCloud.Modes : kit.Modes; mode.Items.Clear(); foreach (string[] m in rights) mode.Items.Add(m[1]); mode.SelectedIndex = 0; }
            del.Visibility = host == null ? Visibility.Visible : Visibility.Collapsed; copy.Visibility = kit.Copies && host == null ? Visibility.Visible : Visibility.Collapsed; pile.Visibility = Mixed ? Visibility.Visible : Visibility.Collapsed; model.Visibility = dir.Visibility = sky ? Visibility.Collapsed : Visibility.Visible; term.Visibility = Mixed ? Visibility.Collapsed : Visibility.Visible; term.Content = sky ? "На сайте" : "Терминал"; del.Content = sky ? "В архив" : "Удалить"; term.ToolTip = sky ? "Открыть эту сессию на сайте Cursor" : "Открыть эту сессию в самой программе, в чёрном окне с текстом";
        }
        // Подключение сессий с сайта Cursor: одна строка и поле для ключа.
        readonly StackPanel cloud = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 4) }, keyBox = new StackPanel { Visibility = Visibility.Collapsed };
        readonly TextBlock cloudInfo = Plate(new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) });
        readonly Button cloudGo = Btn("Показать сессии с сайта Cursor"), keySave = Btn("Подключить"); string cloudBad = "";
        readonly PasswordBox secret = new PasswordBox { Height = 36, MaxLength = 500, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, Background = NeoWindow.Calm, Foreground = Brushes.White, CaretBrush = Brushes.White, BorderBrush = new SolidColorBrush(Line) };
        void CloudPart()
        {
            AutomationProperties.SetName(secret, "Ключ Cursor"); cloudGo.HorizontalAlignment = HorizontalAlignment.Left; cloudGo.Margin = new Thickness(0, 0, 0, 8);
            keyBox.Children.Add(Plate(new TextBlock { TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8), Text = "1. Откройте страницу ключей. Она теперь на сайте grok.com. Войдите в тот аккаунт, с которым работаете в Cursor, и создайте ключ: в поле Type выберите Grok Build, в разрешениях отметьте Run agents.\n2. Скопируйте его сразу и целиком. Потом в таблице видно только его часть, она не подойдёт.\n3. Вставьте сюда. NeoRing сохранит его в зашифрованном виде на этом компьютере." }));
            keyBox.Children.Add(secret); var p = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; Button site = Btn("Страница ключей"); Pink(keySave); p.Children.Add(site); p.Children.Add(keySave); keyBox.Children.Add(p);
            foreach (UIElement x in new UIElement[] { cloudInfo, cloudGo, keyBox }) cloud.Children.Add(x); Put(listPage, cloud, Dock.Top);
            site.Click += delegate { try { Actions.Start(CursorCloud.KeyPage, ""); } catch (Exception ex) { cloudBad = ex.Message; Cloud(); } };
            secret.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Connect(); } }; keySave.Click += delegate { Connect(); };
            cloudGo.Click += delegate
            {
                cloudBad = ""; if (!CursorCloud.On) { keyBox.Visibility = keyBox.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; if (keyBox.Visibility == Visibility.Visible) secret.Focus(); else secret.Clear(); Cloud(); return; }
                if (!Confirm(this, "Отключить сессии с сайта Cursor? NeoRing забудет ключ. Сами сессии останутся на сайте.", "Отключить")) return; try { CursorCloud.Disconnect(); } catch (Exception ex) { cloudBad = "Ключ не удалился: " + ex.Message; } sign = null; Cloud(); Load();
            };
        }
        async void Connect()
        {
            if (!keySave.IsEnabled) return; string k = secret.Password; keySave.IsEnabled = false; cloudBad = "Проверяю ключ…"; Cloud(); string wrong = ""; try { await Task.Run(() => CursorCloud.Connect(k)); } catch (Exception ex) { wrong = ex.Message; }
            keySave.IsEnabled = true; if (closed) return; cloudBad = wrong; if (wrong.Length == 0) { secret.Clear(); keyBox.Visibility = Visibility.Collapsed; } Cloud(); Load();
        }
        void Cloud()
        {
            cloud.Visibility = kit == Kit.Cursor ? Visibility.Visible : Visibility.Collapsed; if (kit != Kit.Cursor) return; bool on = CursorCloud.On, open = keyBox.Visibility == Visibility.Visible;
            string t = cloudBad.Length > 0 ? cloudBad : CursorCloud.Status; if (cloudInfo.Text != t) cloudInfo.Text = t; cloudInfo.Visibility = t.Length > 0 ? Visibility.Visible : Visibility.Collapsed; cloudGo.Content = on ? "Отключить сайт Cursor" : open ? "Не сейчас" : "Показать сессии с сайта Cursor";
        }
        void Tabs() { foreach (var t in tabs.Concat(pick)) if (t.Key == kit) Pink(t.Value); else foreach (var p in new[] { Control.ForegroundProperty, Control.BackgroundProperty, Control.BorderBrushProperty }) t.Value.ClearValue(p); }
        // Та же переписка внутри рабочей области: без списка сессий, своего окна у неё нет.
        readonly NeoWindow host; NeoWindow Near { get { return host ?? this; } }
        public FrameworkElement Page; public TextBox Said { get { return ask; } } string extra = "";
        public void Extra(Button b) { b.Margin = new Thickness(0, 8, 8, 0); opts.Children.Add(b); }
        public void Show1(string to) { if (id != to) Open(to); tick.Start(); }
        public void Say(string s) { extra = s; status.Text = s; }
        public void Write(string s) { ask.Text = ask.Text.TrimEnd() + (ask.Text.Trim().Length > 0 ? "\n" : "") + s + "\n"; ask.CaretIndex = ask.Text.Length; }
        public void Leave() { closed = true; tick.Stop(); Close(); }
        readonly WrapPanel opts = new WrapPanel();
        public GrokWindow(NeoWindow into = null) : base("Сессии", true)
        {
            host = into;
            Width = 740; Height = 650; MinWidth = 390; MinHeight = 480;
            foreach (var x in new Dictionary<Control, string> { { ask, "Что сделать" }, { name, "Название проекта" }, { folder, "Папка" }, { mode, "Что можно делать без вопросов" }, { model, "Модель" } }) AutomationProperties.SetName(x.Key, x.Value);
            // Список
            var bar1 = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) }; foreach (Kit x in Kit.All) { Kit k = x; Button t = tabs[k] = Btn(k.Title); t.Click += delegate { Use(k); }; bar1.Children.Add(t); Button u = pick[k] = Btn(k.Title); u.Margin = new Thickness(0, 0, 8, 6); u.ToolTip = "Кто будет работать в этой сессии"; u.Click += delegate { Swap(k); }; who.Children.Add(u); } Tabs(); Put(listPage, bar1, Dock.Top);
            var fresh = Btn("＋ Новая сессия"); Pink(fresh); fresh.Height = 44; fresh.FontSize = 16; fresh.HorizontalAlignment = HorizontalAlignment.Left; fresh.Margin = new Thickness(0, 0, 0, 10); fresh.Click += delegate { Open(null); };
            Put(listPage, fresh, Dock.Top); Put(listPage, info, Dock.Top); login.HorizontalAlignment = HorizontalAlignment.Left; login.Margin = new Thickness(0, 0, 0, 8); login.Visibility = Visibility.Collapsed; Put(listPage, login, Dock.Top); CloudPart();
            listPage.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
            // Разговор
            var head = new DockPanel(); var back = Put(head, Btn("← Сессии"), Dock.Left); back.Margin = new Thickness(0); back.Click += delegate { Open("list"); }; head.Children.Add(title); Put(talkPage, head, Dock.Top); Put(talkPage, who, Dock.Top);
            foreach (Button b in new[] { pile, dir, term, copy, del }) tools.Children.Add(b); Put(talkPage, tools, Dock.Top);
            copy.ToolTip = "Продолжить в копии, а эту сессию не трогать";
            var low = new StackPanel(); Put(talkPage, low, Dock.Bottom);
            Button yes = Btn("Разрешить и продолжить"); Pink(yes); yes.HorizontalAlignment = HorizontalAlignment.Left; var ask1 = new StackPanel(); ask1.Children.Add(want); ask1.Children.Add(yes);
            panel = new Border { Child = ask1, Background = Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
            foreach (UIElement e in new UIElement[] { folder, name, browse }) where.Children.Add(e); browse.Margin = new Thickness(0, 0, 0, 8);
            var bar = new DockPanel(); Pink(go); go.Margin = new Thickness(0, 8, 0, 0); go.VerticalAlignment = VerticalAlignment.Top; Put(bar, go, Dock.Right); opts.Children.Add(mode); opts.Children.Add(model); bar.Children.Add(opts);
            foreach (UIElement e in new UIElement[] { panel, where, status, ask, bar }) low.Children.Add(e);
            scroll.Content = chat; talkPage.Children.Add(scroll);
            var g = new Grid(); g.Children.Add(listPage); g.Children.Add(talkPage); if (host == null) Body = g; else { Page = g; back.Visibility = title.Visibility = Visibility.Collapsed; tools.Margin = new Thickness(0); }

            Rights(); model.Items.Add("Модель: обычная"); model.SelectedIndex = 0;
            folder.SelectionChanged += delegate { bool other = Equals(folder.SelectedItem, CursorCloud.Other); name.Visibility = other || Equals(folder.SelectedItem, Fresh) ? Visibility.Visible : Visibility.Collapsed; name.MaxLength = other ? 300 : 60; name.ToolTip = other ? "Адрес репозитория" : "Название проекта, можно не писать"; AutomationProperties.SetName(name, other ? "Адрес репозитория" : "Название проекта"); Rights(); };
            browse.Click += delegate { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Папка, в которой будет работать " + kit.Name }) if (d.ShowDialog(new Win(Near)) == System.Windows.Forms.DialogResult.OK) Pick(d.SelectedPath); };
            go.Click += delegate { if (now != null && now.State == "busy") { string k = now.Id; Kit with = kit; Do(delegate { with.Stop(k); return null; }, null); } else Send(); };
            ask.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; if (now == null || now.State != "busy") Send(); } };
            yes.Click += delegate { string k = id; Kit with = kit; Do(delegate { with.Allow(k); return k; }, null); };
            dir.Click += delegate { if (now != null) Safe(delegate { Actions.Start("explorer.exe", "\"" + now.Folder + "\""); }); };
            term.Click += delegate { string k = id; Safe(delegate { kit.Terminal(k); }); };
            pile.ToolTip = "Собрать несколько задач и отправить одним сообщением"; pile.Click += delegate { string k = id; if (k == null) return; Safe(delegate { new PileWindow(k) { Owner = Near }.ShowDialog(); }); Load(); };
            copy.Click += delegate { asCopy = !asCopy; Look(); ask.Focus(); };
            del.Click += delegate { string k = id; if (now != null && (Sky ? Confirm(this, "Убрать сессию «" + now.Title + "» в архив Cursor? Из списка она исчезнет, вернуть её можно на сайте.", "В архив") : Confirm(this, "Удалить сессию «" + now.Title + "»? " + kit.Gone, "Удалить"))) { Kit with = kit; Do(delegate { with.Delete(k); return "list"; }, null); } };
            login.Click += async delegate { Kit with = kit; if (Ai.Exe(with.Key) == null) { Install(with); return; } login.IsEnabled = false; info.Text = "Войдите в открывшемся браузере…"; try { await Task.Run(() => { using (var p = Ai.Login(with.Key)) p.WaitForExit(300000); }); } catch (Exception ex) { info.Text = "Вход не открылся: " + ex.Message; } login.IsEnabled = true; if (!closed) Check(); };
            tick.Tick += delegate { if (host != null ? Page.IsVisible && host.WindowState != WindowState.Minimized : WindowState != WindowState.Minimized) Load(); }; Closed += delegate { closed = true; tick.Stop(); };
            Loaded += delegate { tick.Start(); Load(); Check(); }; if (host != null) Use(Kit.Mix);
        }
        class Win : System.Windows.Forms.IWin32Window { readonly IntPtr h; public Win(Window w) { h = new System.Windows.Interop.WindowInteropHelper(w).Handle; } public IntPtr Handle { get { return h; } } }
        void Safe(Action a) { try { a(); } catch (Exception ex) { status.Text = ex.Message; } }
        // Установлен ли Grok и выполнен ли вход. Заодно узнаём модели.
        async void Install(Kit with)
        {
            if (!Confirm(this, "Скачать консольный Cursor с официального сайта cursor.com и установить его? Откроется окно установки.", "Установить")) return; login.IsEnabled = false; info.Text = "Идёт установка Cursor. Она закончится, когда закроется чёрное окно.";
            try { await Task.Run(() => { using (var p = CursorKit.Install()) p.WaitForExit(900000); }); } catch (Exception ex) { info.Text = "Установка не открылась: " + ex.Message; } login.IsEnabled = true; if (!closed && kit == with) Check();
        }
        async void Check()
        {
            Kit with = kit; if (Mixed) { login.Visibility = Visibility.Collapsed; info.Text = "Здесь в одной переписке отвечают разные ИИ. Папки и участники настраиваются в телефоне: «Сессии ИИ» → «NeoRing»."; if (model.Items.Count == 1) foreach (string s in with.Models()) model.Items.Add(s); Chosen(); return; }
            bool none = Ai.Exe(with.Key) == null; login.Content = none ? "Установить " + with.Title : "Войти"; if (none) { login.Visibility = with == Kit.Cursor ? Visibility.Visible : Visibility.Collapsed; info.Text = "На этом компьютере не установлена программа " + with.Title + ". Без неё сессии на этом компьютере не работают."; Warn(); return; }
            bool ok = false; List<string> m = new List<string>(); try { await Task.Run(() => { ok = Ai.LoggedIn(with.Key); if (ok) m = with.Models(); }); } catch (Exception) { }
            if (closed || with != kit) return; login.Visibility = ok ? Visibility.Collapsed : Visibility.Visible; info.Text = ok ? "Каждая сессия работает в своей папке. Окно можно закрыть, " + with.Name + " продолжит, а когда закончит, NeoRing скажет." : "Нужно войти в аккаунт " + with.Name + "."; if (!ok) Warn();
            if (model.Items.Count == 1) foreach (string s in m) model.Items.Add(s);
        }
        void Warn() { if (talkPage.Visibility == Visibility.Visible && id == null) status.Text = info.Text + " Это можно сделать по кнопке «← Сессии»."; }
        void Chosen() { string c = id == null ? null : kit.Choice(id); if (c == null) return; int n = c.Length == 0 ? 0 : model.Items.IndexOf(c); if (n >= 0) model.SelectedIndex = n; }
        void Pick(string path) { if (!folder.Items.Contains(path)) folder.Items.Insert(1, path); folder.SelectedItem = path; }

        // to: "list" — список, null — новая сессия, иначе номер сессии.
        public void Open(string to)
        {
            area = null; drafts[Slot] = ask.Text; bool talk = to != "list"; id = talk ? to : null; now = to == null ? null : all.FirstOrDefault(s => s.Id == to); asCopy = false; sign = null; status.Text = "";
            listPage.Visibility = talk ? Visibility.Collapsed : Visibility.Visible; talkPage.Visibility = talk ? Visibility.Visible : Visibility.Collapsed; who.Visibility = id == null ? Visibility.Visible : Visibility.Collapsed;
            chat.Children.Clear(); shown.Clear(); string d; ask.Text = talk && drafts.TryGetValue(Slot, out d) ? d : ""; ask.CaretIndex = ask.Text.Length;
            if (talk && id == null)
            {
                object was = folder.SelectedItem; folder.Items.Clear(); folder.Items.Add(Fresh); foreach (string f in Mixed ? Kit.Mix.Places() : GrokBuild.Folders(all)) folder.Items.Add(f); if (was != null && !folder.Items.Contains(was) && !((string)was).StartsWith(CursorCloud.Mark)) folder.Items.Add(was); if (kit == Kit.Cursor && CursorCloud.On) { folder.Items.Add(CursorCloud.None); folder.Items.Add(CursorCloud.Other); CloudRepos(); } if (was != null && !folder.Items.Contains(was)) was = null; folder.SelectedItem = was ?? Fresh;
                Add(new GrokLine { Who = "grok", Text = "Напишите, что сделать, например: «сделай страницу-визитку с моими контактами».\n\n«Новый проект» создаст пустую папку в «Документы\\" + (Mixed ? Path.GetFileName(MixKit.Projects) : kit.Name) + "». Можно выбрать и готовую папку.\n\n" + (kit == Kit.Cursor && CursorCloud.On ? "«В облаке» запустит сессию на сайте Cursor: она работает, даже когда компьютер выключен, и складывает изменения в отдельную ветку репозитория.\n\n" : "") + (kit.About ?? "В режиме «Правит файлы в папке» " + kit.Name + " сам меняет файлы только там, а перед командами спросит вас. «Делает всё без вопросов» даёт ему полный доступ к компьютеру.") });
            }
            Rights(); Chosen(); Look(); Load(); if (talk && host == null && ShowActivated) ask.Focus();
        }
        async void CloudRepos()
        {
            List<string> l; try { l = await Task.Run(() => CursorCloud.Repos()); } catch (Exception) { return; } if (closed || kit != Kit.Cursor || id != null || area != null || !folder.Items.Contains(CursorCloud.Other)) return;
            foreach (string r in l) { string s = CursorCloud.Mark + ": " + r; if (!folder.Items.Contains(s)) folder.Items.Insert(folder.Items.IndexOf(CursorCloud.Other), s); }
        }
        Space area; // новая сессия запускается из этой рабочей области
        public void Begin(Space s)
        {
            Open(null); area = s; string f = null; try { f = Areas.Folder(s); } catch (Exception) { }
            if (f != null) Pick(f); else { folder.SelectedItem = Fresh; name.Text = s.Name; }
            foreach (string y in folder.Items.Cast<string>().Where(q => q.StartsWith(CursorCloud.Mark)).ToList()) folder.Items.Remove(y); // заметки области лежат на этом компьютере, из облака их не прочитать
            chat.Children.Clear(); shown.Clear(); Add(new GrokLine { Who = "grok", Text = "Сессия рабочей области «" + s.Name + "». Напишите, что сделать.\n\n" + kit.Name + " сможет прочитать заметки этой области и тех, что с ней соединены. Сессия появится в её обзоре." }); Look();
        }
        string Slot { get { return kit.Key + (listPage.Visibility == Visibility.Visible ? "list" : id ?? "new"); } }

        async void Load()
        {
            if (loading) return; loading = true; if (kit == Kit.Cursor) { CursorCloud.Watch(); if (listPage.Visibility == Visibility.Visible) Cloud(); } string k = id; Kit with = kit; bool talk = talkPage.Visibility == Visibility.Visible; List<GrokSession> l = null; List<GrokLine> t = null; string bad = null;
            // Чужую сессию перечитываем реже: её файл бывает большим.
            bool read = talk && k != null && (shown.Count == 0 || shown.Count == 1 && shown[0].Text == CursorCloud.Loading || beat % 6 == 0 || now == null || now.State == "busy" || now.State != Last); beat++;
            try { await Task.Run(() => { l = with.Shown(); if (read) t = with.Talk(k); }); } catch (Exception ex) { bad = ex.Message; }
            loading = false; if (closed) return; if (with != kit) { Load(); return; } if (bad != null) { info.Text = "Сессии не прочитались: " + bad; return; }
            all = l; if (listPage.Visibility == Visibility.Visible) { Fill(); return; }
            if (k != id || !talk) { if (id != null) Load(); return; }
            if (id != null) { now = all.FirstOrDefault(s => s.Id == id); if (t != null) { Last = now == null ? "" : now.State; Show(t); } Look(); }
        }
        string Last = "";
        static string When(DateTime t) { int d = (DateTime.Now.Date - t.Date).Days; return d == 0 ? t.ToString("HH:mm") : d == 1 ? "вчера" : t.ToString(t.Year == DateTime.Now.Year ? "d MMMM" : "d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")); }
        static string State(GrokSession s) { return s.State == "busy" ? "работает" + (s.Note.Length > 0 ? ": " + s.Note : "") : s.State == "ask" ? "ждёт разрешения" : s.State == "elsewhere" ? s.Note.Length > 0 ? s.Note : "открыта в терминале" : s.State == "error" ? s.Note == "Остановлено." ? "остановлена" : "ошибка" : ""; }
        void Fill()
        {
            string z = string.Join("\n", all.Select(s => s.Id + s.Title + s.State + s.Note + When(s.At))); if (z == sign) return; sign = z; list.Children.Clear();
            if (all.Count == 0) list.Children.Add(Plate(new TextBlock { Text = "Сессий пока нет.", HorizontalAlignment = HorizontalAlignment.Left }));
            bool? sky = all.Any(q => q.Cloud) ? (bool?)null : false;
            foreach (GrokSession x in all)
            {
                if (x.Cloud != sky && (x.Cloud || sky == null)) list.Children.Add(Plate(new TextBlock { Text = x.Cloud ? "На сайте Cursor" : "На этом компьютере", FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, sky == null ? 0 : 8, 0, 8) })); sky = x.Cloud;
                GrokSession s = x; string st = State(s); var p = new StackPanel(); p.Children.Add(new TextBlock { Text = s.Title, FontSize = 15, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
                p.Children.Add(new TextBlock { Text = When(s.At) + (s.Folder.Length > 0 ? " · " + s.Folder : ""), FontSize = 12, Opacity = .8, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) });
                if (st.Length > 0) p.Children.Add(new TextBlock { Text = st, FontSize = 12, Foreground = new SolidColorBrush(s.State == "busy" ? Hue.Rgb(0x22, 0xE6, 0xFF) : Hue.Rgb(0xFF, 0x8A, 0xCB)), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) });
                var b = new Button { Content = p, Height = double.NaN, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 8, 8) }; AutomationProperties.SetName(b, s.Title); b.Click += delegate { Open(s.Id); }; list.Children.Add(b);
            }
        }
        void Add(GrokLine m)
        {
            bool me = m.Who == "me"; shown.Add(m);
            if (m.Who == "step") { chat.Children.Add(Plate(new TextBlock { Text = m.Text, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) })); return; }
            var by = new TextBlock { Text = m.By, FontSize = 12, Foreground = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), Margin = new Thickness(0, 0, 0, 4), Visibility = m.By.Length > 0 ? Visibility.Visible : Visibility.Collapsed }; var box = new StackPanel();
            var t = new TextBox { Text = me && host != null ? Areas.Short(m.Text) : m.Text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, BorderThickness = new Thickness(0), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Padding = new Thickness(0) };
            box.Children.Add(by); box.Children.Add(t); chat.Children.Add(new Border { Tag = t, Child = box, Background = me ? NeoWindow.Mine : NeoWindow.Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(me ? 40 : 0, 0, me ? 6 : 40, 10) });
        }
        // Меняем только то, что изменилось: выделенный текст и прокрутка не сбиваются.
        void Show(List<GrokLine> t)
        {
            if (host != null && t.Count == 0) t = new List<GrokLine> { new GrokLine { Who = "grok", Text = "Это переписка области «" + host.Title + "». Здесь отвечают разные ИИ: выберите внизу, кто ответит, или пусть чередуются.\n\nОни видят заметки, ссылки и файлы этой области и тех, что с ней соединены, а сделанное складывают в её файлы. Несколько задач сразу удобно отправить кнопкой «Пакет задач»." } };
            bool end = scroll.VerticalOffset >= scroll.ScrollableHeight - 30 || shown.Count == 0; int i = 0; while (i < t.Count && i < shown.Count && t[i].Who == shown[i].Who && t[i].Text == shown[i].Text && t[i].By == shown[i].By) i++;
            if (i == t.Count && i == shown.Count) return;
            if (i == t.Count - 1 && i == shown.Count - 1 && t[i].Who == "grok" && shown[i].Who == "grok" && t[i].By == shown[i].By) { ((TextBox)((Border)chat.Children[i]).Tag).Text = t[i].Text; shown[i] = t[i]; }
            else { chat.Children.RemoveRange(i, chat.Children.Count - i); shown.RemoveRange(i, shown.Count - i); foreach (GrokLine m in t.Skip(i)) Add(m); }
            if (end) { scroll.UpdateLayout(); scroll.ScrollToEnd(); }
        }
        void Look()
        {
            bool fresh = id == null, busy = now != null && now.State == "busy", out1 = now != null && now.State == "elsewhere"; bool b; string step = "", need = "", error = "", m;
            if (!fresh) kit.Now(id, out b, out step, out need, out error, out m);
            title.Text = fresh ? "Новая сессия" + (area != null ? " · " + area.Name : "") : now != null ? now.Title : "Сессия"; title.ToolTip = now == null || now.Folder.Length == 0 ? null : now.Folder; where.Visibility = fresh ? Visibility.Visible : Visibility.Collapsed; tools.Visibility = fresh ? Visibility.Collapsed : Visibility.Visible;
            go.Content = busy ? "Стоп" : fresh ? "Начать" : asCopy ? "Отправить в копию" : "Отправить"; go.IsEnabled = !acting && (busy || !out1 || asCopy); copy.Content = asCopy ? "Не копировать" : "Копия";
            term.IsEnabled = Sky || !busy && !out1; copy.IsEnabled = !busy; del.IsEnabled = !busy && !out1; ask.IsReadOnly = busy || acting; mode.IsEnabled = model.IsEnabled = !busy;
            panel.Visibility = need.Length > 0 && !out1 ? Visibility.Visible : Visibility.Collapsed; want.Text = (fresh ? kit.Name : kit.Asker(id)) + " просит разрешения " + need + ". Если разрешить, до конца этого ответа он сможет делать всё без вопросов.";
            if (fresh || acting) return;
            status.Text = busy ? (step.Length > 0 ? step : "Запускается") + "…" : out1 && !asCopy ? "Сессия " + (now.Note.Length > 0 ? now.Note : "открыта в другом окне Grok") + ". Закройте её там или нажмите «Копия»." : asCopy ? "Сообщение уйдёт в копию этой сессии, сама она не изменится." : extra.Length > 0 ? extra : error;
        }
        // Действие в стороне от окна; вернувшийся номер сессии открываем.
        async void Do(Func<string> a, Action after)
        {
            if (acting) return; acting = true; Look(); string bad = null, to = null; string from = id;
            try { to = await Task.Run(a); } catch (Exception ex) { bad = ex.Message; }
            acting = false; if (closed) return; if (bad == null && after != null) after(); if (from == id && to != null && to != id) Open(to); else { Last = ""; Load(); }
            Look(); if (bad != null) { status.Text = bad; }
        }
        void Send()
        {
            string text = ask.Text.Trim(), k = id, md = rights[mode.SelectedIndex][0], ml = model.SelectedIndex > 0 ? (string)model.SelectedItem : Mixed ? "turn" : ""; if (text.Length == 0) { ask.Focus(); return; } if (acting) return; extra = "";
            if (md == "full" && !fullOk && !Confirm(Near, "В этом режиме " + kit.Name + " сам выполняет любые команды на компьютере и ни о чём не спрашивает. Включить его до закрытия окна?", "Включить")) return; if (md == "full") fullOk = true;
            string f = folder.SelectedItem as string, n = name.Text; if (f == CursorCloud.Other) f = CursorCloud.Mark + ": " + n.Trim(); bool cp = asCopy; Space room = area; Kit with = kit; status.Text = "Запускаю " + kit.Name + "…";
            Do(delegate { return k == null ? Made(with, room, f == Fresh || f == null ? with.Project(n) : f, text, md, ml) : cp ? with.Copy(k, text, md, ml) : Sent(with, k, text, md, ml); }, delegate { if (id == k) ask.Clear(); asCopy = false; name.Clear(); });
        }
        bool fullOk;
        static string Made(Kit kit, Space room, string f, string text, string md, string ml)
        {
            string made = kit.New(f, text, md, ml, room == null ? "" : Areas.Tail(room)); if (room != null) Areas.Change(room.Id, a => { a.Folder = f; (kit == Kit.Claude ? a.Claude : a.Grok).Insert(0, made); }); return made;
        }
        static string Sent(Kit kit, string k, string text, string md, string ml) { kit.Send(k, text, md, ml); return k; }
    }
}
