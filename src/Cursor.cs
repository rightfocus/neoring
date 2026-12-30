// Сессии Cursor: создать, продолжить, остановить, убрать. Работает программа cursor-agent, консольный Cursor.
// Свою переписку Cursor хранит в закрытой базе, поэтому NeoRing ведёт список сам и показывает только сессии, начатые отсюда. Сессии с сайта Cursor в Cloud.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace NeoRing
{
    class CursorKit : Kit
    {
        public class Line { public string Who { get; set; } public string Text { get; set; } }
        public class Item // то, что лежит в файле. Chat: номер, под которым эту переписку знает сам Cursor
        {
            public string Id { get; set; } public string Chat { get; set; } public string Title { get; set; } public string Folder { get; set; } public string Model { get; set; } public string Mode { get; set; } public string Error { get; set; } public long At { get; set; } public List<Line> Lines { get; set; }
        }
        class Run { public Process P; public IntPtr Job; public string Step = ""; public StringBuilder Text = new StringBuilder(); public int Steps; public bool Stopped; }
        public static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "cursor-agent");
        public static string Projects = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Cursor");
        public static string Store = Path.Combine(Path.GetDirectoryName(Config.Exe), "cursor.json");
        const int MaxRuns = 5; static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        readonly object gate = new object(); readonly Dictionary<string, Run> runs = new Dictionary<string, Run>(); public override bool Working { get { lock (gate) return runs.Count > 0; } } List<Item> items;
        // Без полного доступа консольный Cursor файлы не меняет, только отвечает, поэтому режима «Правит файлы в папке» здесь нет.
        static readonly string[][] modes = { new[] { "look", "Только смотрит" }, new[] { "full", "Делает всё без вопросов" } };

        public CursorKit() { Key = "cursor"; Name = "Cursor"; Title = "Cursor"; }
        public override string Gone { get { return "Она исчезнет из NeoRing, файлы проекта останутся."; } }
        public override string About { get { return "Здесь сессии Cursor, начатые из NeoRing. В режиме «Только смотрит» он читает папку и отвечает, а менять файлы может только в режиме «Делает всё без вопросов»: тогда у него полный доступ к компьютеру."; } }
        public override bool Copies { get { return false; } }
        public override string[][] Modes { get { return modes; } }

        // Имя agent не ищем: так же называется программа Grok.
        public static string Find()
        {
            foreach (string d in new[] { Home }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')))
                foreach (string n in new[] { "cursor-agent.exe", "cursor-agent.cmd" })
                    try { string p = Path.Combine(d.Trim().Trim('"'), n); if (File.Exists(p)) return p; } catch (ArgumentException) { }
            return null;
        }
        // Официальный установщик в обычном окне: видно, что происходит.
        public static Process Install() { App.CloseRing(); return Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"irm 'https://cursor.com/install?win32=true' | iex\"") { UseShellExecute = true, WorkingDirectory = Path.GetTempPath() }); }
        static string Ask(string args)
        {
            using (var p = Process.Start(Ai.Hidden(args, "cursor")))
            {
                p.StandardInput.Close(); var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(25000)) { try { p.Kill(); } catch (InvalidOperationException) { } return ""; }
                return Regex.Replace(o.Result + "\n" + e.Result, @"\x1B\[[0-9;?]*[A-Za-z]", "");
            }
        }
        public static bool LoggedIn() { string t = Ask("status"); return !Regex.IsMatch(t, "not logged in|not authenticated", RegexOptions.IgnoreCase) && Regex.IsMatch(t, "logged in|authenticated", RegexOptions.IgnoreCase); }
        public override List<string> Models() { return Regex.Matches(Ask("models"), @"(?m)^\s*([a-z0-9][\w.\-]{1,60})\s+-\s").Cast<Match>().Select(m => m.Groups[1].Value).Where(x => x != "auto").Distinct().Take(40).ToList(); }

        // ---- список ----
        static object Get(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        static string Str(object o, string k) { object v = Get(o, k); return v == null ? "" : v.ToString(); }
        static string Cut(string s, int n) { s = Regex.Replace(s ?? "", @"\s+", " ").Trim(); return s.Length <= n ? s : s.Substring(0, n).TrimEnd() + "…"; }
        List<Item> All1() { if (items == null) items = File.Exists(Store) ? Json.Deserialize<List<Item>>(File.ReadAllText(Store, Encoding.UTF8)) ?? new List<Item>() : new List<Item>(); return items; }
        void Save() { string t = Store + ".new"; File.WriteAllText(t, Json.Serialize(All1()), new UTF8Encoding(false)); if (File.Exists(Store)) File.Replace(t, Store, null); else File.Move(t, Store); }
        Item Of(string id) { Item i = All1().FirstOrDefault(x => x.Id == id); if (i == null) throw new InvalidOperationException("Этой сессии больше нет."); return i; }
        public override List<GrokSession> List()
        {
            var sky = CursorCloud.List(); lock (gate) return All1().OrderByDescending(i => i.At).Take(80).Select(i => { Run r; bool b = runs.TryGetValue(i.Id, out r); return new GrokSession { Id = i.Id, Title = i.Title, Folder = i.Folder, Model = i.Model, At = new DateTime(i.At), By = Name, State = b ? "busy" : (i.Error ?? "").Length > 0 ? "error" : "idle", Note = b ? r.Step : i.Error ?? "" }; }).Concat(sky).ToList();
        }
        public override List<GrokLine> Talk(string id)
        {
            if (CursorCloud.Is(id)) return CursorCloud.Talk(id);
            lock (gate)
            {
                var l = Of(id).Lines.Select(x => new GrokLine { Who = x.Who, Text = Areas.Untail(x.Text).Trim() }).ToList(); Run r; if (runs.TryGetValue(id, out r) && r.Text.Length > 0) l.Add(new GrokLine { Who = "grok", Text = r.Text.ToString().Trim() });
                return l.Skip(Math.Max(0, l.Count - 60)).ToList();
            }
        }
        public override void Now(string id, out bool busy, out string step, out string ask, out string error, out string mode)
        {
            if (CursorCloud.Is(id)) { ask = mode = ""; CursorCloud.Now(id, out busy, out step, out error); return; }
            lock (gate) { Run r; Item i = All1().FirstOrDefault(x => x.Id == id); busy = runs.TryGetValue(id, out r); step = busy ? r.Step : ""; ask = ""; error = busy || i == null ? "" : i.Error ?? ""; mode = i == null ? "" : i.Mode; }
        }

        // ---- что можно сделать; ошибки приходят исключением с понятным текстом ----
        static string Prompt(string t) { t = (t ?? "").Trim(); if (t.Length == 0) throw new InvalidOperationException("Напишите, что сделать."); if (t.Length > 100000) throw new InvalidOperationException("Слишком длинный текст."); return t; }
        static string Place(string f)
        {
            f = (f ?? "").Trim().Trim('"'); if (f.Length == 0) throw new InvalidOperationException("Выберите папку, в которой будет работать Cursor.");
            try { f = Path.GetFullPath(f); } catch (Exception) { throw new InvalidOperationException("Такой папки не бывает: " + f); }
            if (!Directory.Exists(f)) throw new InvalidOperationException("Папки нет: " + f); return f;
        }
        public override string Project(string name) { return GrokBuild.Project(name, Projects); }
        public override string New(string folder, string text, string mode, string model, string tail)
        {
            text = Prompt(text); if ((folder ?? "").StartsWith(CursorCloud.Mark)) return CursorCloud.New(folder, text, mode); var i = new Item { Id = Guid.NewGuid().ToString(), Chat = "", Title = Cut(text, 60), Folder = Place(folder), Lines = new List<Line>() }; Launch(i, text, tail ?? "", mode, model); return i.Id;
        }
        public override void Send(string id, string text, string mode, string model) { text = Prompt(text); if (CursorCloud.Is(id)) { CursorCloud.Send(id, text, mode); return; } Item i; lock (gate) i = Of(id); Place(i.Folder); Launch(i, text, "", mode, model); }
        public override string Copy(string id, string text, string mode, string model) { throw new InvalidOperationException("Cursor не умеет копировать сессии."); }
        public override void Allow(string id) { throw new InvalidOperationException("Разрешение уже не нужно."); }
        public override void Stop(string id) { if (CursorCloud.Is(id)) { CursorCloud.Stop(id); return; } lock (gate) { Run r; if (!runs.TryGetValue(id, out r)) return; r.Stopped = true; if (r.Job != IntPtr.Zero) Jobs.Kill(r.Job); else try { r.P.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } } }
        public override void Delete(string id) { if (CursorCloud.Is(id)) { CursorCloud.Archive(id); return; } lock (gate) { if (runs.ContainsKey(id)) throw new InvalidOperationException("Cursor ещё работает. Дождитесь ответа или нажмите «Стоп»."); All1().Remove(Of(id)); Save(); } }
        public override void Rename(string id, string title)
        {
            title = Cut(title, 90); if (title.Length == 0) throw new InvalidOperationException("Напишите имя сессии.");
            if (CursorCloud.Is(id)) throw new InvalidOperationException("Имя сессии на сайте Cursor меняется на сайте.");
            lock (gate) { Item i = Of(id); i.Title = title; Save(); }
        }
        public override void Terminal(string id)
        {
            if (CursorCloud.Is(id)) { Actions.Start(CursorCloud.Site(id), ""); return; }
            Item i; lock (gate) { i = Of(id); if (runs.ContainsKey(id)) throw new InvalidOperationException("Cursor ещё работает. Дождитесь ответа или нажмите «Стоп»."); }
            if (!Good(i.Chat)) throw new InvalidOperationException("Cursor ещё не начал эту переписку."); App.CloseRing(); using (Process.Start(new ProcessStartInfo(Exe(), "--resume " + i.Chat) { UseShellExecute = true, WorkingDirectory = Place(i.Folder) })) { }
        }

        // ---- запуск ----
        static bool Good(string chat) { return Regex.IsMatch(chat ?? "", @"\A[\w\-]{8,80}\z"); }
        static string Exe() { string e = Find(); if (e == null) throw new InvalidOperationException("На этом компьютере не установлен Cursor."); return e; }
        void Launch(Item i, string text, string tail, string mode, string model)
        {
            if (mode != "full") mode = "look"; if (!Regex.IsMatch(model ?? "", @"\A[\w.\-]{1,80}\z")) model = ""; Exe(); var r = new Run();
            lock (gate)
            {
                if (runs.ContainsKey(i.Id)) throw new InvalidOperationException("Cursor ещё работает в этой сессии."); if (runs.Count >= MaxRuns) throw new InvalidOperationException("Уже работают " + MaxRuns + " сессий. Дождитесь одной из них или остановите.");
                // Текст уходит через ввод программы, а не в команде: в команде его часть могла бы сработать сама по себе.
                var si = Ai.Hidden("-p --output-format stream-json --trust" + (mode == "full" ? " --force" : " --mode ask") + (model.Length > 0 ? " --model " + model : "") + (Good(i.Chat) ? " --resume " + i.Chat : ""), "cursor"); si.WorkingDirectory = i.Folder;
                try { r.P = Process.Start(si); r.Job = Jobs.Hold(r.P); } catch (Exception ex) { throw new InvalidOperationException("Cursor не запустился: " + ex.Message); }
                i.Mode = mode; i.Model = model; i.Error = ""; i.At = DateTime.Now.Ticks; i.Lines.Add(new Line { Who = "me", Text = text }); if (!All1().Contains(i)) All1().Add(i); runs[i.Id] = r;
                try { Save(); } catch (IOException) { } catch (UnauthorizedAccessException) { } // ответ всё равно будет виден, а сохраним ещё раз в конце
            }
            new Thread(delegate() { Follow(i, r, text + tail); }) { IsBackground = true }.Start();
        }
        void Flush(Item i, Run r)
        {
            if (r.Text.Length > 0) { i.Lines.Add(new Line { Who = "grok", Text = r.Text.ToString().Trim() }); r.Text.Clear(); } if (r.Steps > 0) { i.Lines.Add(new Line { Who = "step", Text = GrokBuild.Steps(r.Steps).Text }); r.Steps = 0; }
        }
        void Follow(Item i, Run r, string text)
        {
            bool ok = false; string fail = "", last = ""; var err = new StringBuilder();
            try
            {
                r.P.ErrorDataReceived += delegate(object o, DataReceivedEventArgs e) { if (e.Data != null) lock (err) if (err.Length < 20000) err.AppendLine(e.Data); }; r.P.BeginErrorReadLine();
                try { byte[] b = new UTF8Encoding(false).GetBytes(text); r.P.StandardInput.BaseStream.Write(b, 0, b.Length); r.P.StandardInput.BaseStream.Flush(); r.P.StandardInput.Close(); } catch (IOException) { } // программа завершилась раньше: причина будет в её выводе
                string line;
                while ((line = r.P.StandardOutput.ReadLine()) != null)
                {
                    object m; try { m = Json.DeserializeObject(line); } catch (ArgumentException) { m = null; } catch (InvalidOperationException) { m = null; }
                    if (!(m is Dictionary<string, object>)) { lock (err) if (line.Trim().Length > 0 && err.Length < 20000) err.AppendLine(line); continue; }
                    lock (gate)
                    {
                        string t = Str(m, "type"), chat = Str(m, "session_id"); if (Good(chat)) i.Chat = chat;
                        if (t == "thinking") r.Step = "Думает";
                        else if (t == "assistant")
                        {
                            string s = string.Join("", (Get(Get(m, "message"), "content") as object[] ?? new object[0]).Where(c => Str(c, "type") == "text").Select(c => Str(c, "text"))); if (s.Trim().Length == 0) continue;
                            if (r.Steps > 0) { string was = r.Text.ToString(); r.Text.Clear(); int n = r.Steps; r.Steps = 0; if (was.Trim().Length > 0) i.Lines.Add(new Line { Who = "grok", Text = was.Trim() }); i.Lines.Add(new Line { Who = "step", Text = GrokBuild.Steps(n).Text }); }
                            if (r.Text.Length > 0) r.Text.Append("\n\n"); r.Text.Append(s.Trim()); last = s.Trim(); r.Step = "Пишет ответ";
                        }
                        else if (t == "tool_call" && Str(m, "subtype") == "started") { r.Steps++; r.Step = Doing(Get(m, "tool_call")); }
                        else if (t == "result") { ok = Get(m, "is_error") as bool? != true; string s = Str(m, "result").Trim(); if (!ok) fail = s; else if (last.Length == 0 && s.Length > 0) { r.Text.Append(s); last = s; } }
                    }
                }
                r.P.WaitForExit();
            }
            catch (IOException) { } catch (InvalidOperationException) { }
            string log; lock (err) log = err.ToString();
            lock (gate)
            {
                Flush(i, r); Jobs.Release(r.Job); r.Job = IntPtr.Zero; i.At = DateTime.Now.Ticks; i.Error = r.Stopped ? "Остановлено." : ok ? "" : Explain(fail.Length > 0 ? fail : log); runs.Remove(i.Id); r.P.Dispose();
                try { Save(); } catch (Exception ex) { i.Error = (i.Error + " Переписка не сохранилась: " + ex.Message).Trim(); }
            }
            if (!r.Stopped) App.SessionDone(this, i.Id, i.Title, i.Error.Length > 0 ? i.Error : Cut(last, 160));
        }
        static string Doing(object call)
        {
            var d = call as Dictionary<string, object>; if (d == null || d.Count == 0) return "Работает"; string k = d.Keys.FirstOrDefault(x => x.EndsWith("ToolCall")) ?? d.Keys.First(); object a = Get(d[k], "args"); string f = Str(a, "path"); try { f = Path.GetFileName(f.TrimEnd('/', '\\')); } catch (ArgumentException) { }
            return k.StartsWith("shell") ? "Команда: " + Cut(Str(a, "command"), 80) : k.StartsWith("read") ? "Читает " + f : Regex.IsMatch(k, "^(write|edit)") ? "Правит " + f : k.StartsWith("delete") ? "Удаляет " + f : k.StartsWith("web") ? "Ищет в интернете" : Regex.IsMatch(k, "^(grep|glob|ls|semSearch)") ? "Смотрит файлы" : "Работает";
        }
        static string Explain(string t)
        {
            t = Regex.Replace(t, @"\x1B\[[0-9;?]*[A-Za-z]", ""); if (Regex.IsMatch(t, "not logged in|authentication required|unauthenticated|agent login|401", RegexOptions.IgnoreCase)) return "Нужно войти в аккаунт Cursor.";
            if (Regex.IsMatch(t, "usage limit|out of .*usage|limit reached", RegexOptions.IgnoreCase)) return "Лимит вашего тарифа Cursor исчерпан. " + Cut(t, 200);
            t = Cut(t, 400); return "Cursor не закончил работу." + (t.Length > 0 ? " " + t : " Попробуйте ещё раз.");
        }
    }
}
