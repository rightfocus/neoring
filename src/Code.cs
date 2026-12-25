// Окно «Изменить NeoRing»: Claude меняет код самой программы по просьбе, написанной обычными словами.
// Код берётся с GitHub в отдельную папку Code\neoring, а если там он старее, то из самой программы: она носит свой код в себе. Claude умеет там только читать и править файлы;
// собирает, пробует и отправляет на GitHub сама программа, и только по кнопке.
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
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    class CodeState
    {
        public string Session = "", Summary = "", Draft = "";
        public string Who = "claude", Grok = ""; // кто меняет код и какую сессию продолжает Grok
        public bool Ready; // изменённый код собрался и запустился на проверке
        public bool Tried; // сейчас работает пробная версия, прежняя лежит рядом
        public List<ChatMessage> Log = new List<ChatMessage>();
    }

    static class Repo
    {
        public static string Url = "https://github.com/rightfocus/neoring";
        static readonly string Home = Path.GetDirectoryName(Config.Exe), Base = Path.Combine(Home, "Code"), StateFile = Path.Combine(Base, "state.json");
        public static readonly string Copy = Path.Combine(Base, "neoring"); // своя копия с GitHub: только пока человек не указал папку с кодом
        public static bool Linked { get { return Config.Code.Length > 0; } }
        public static string Dir { get { return Linked ? Config.Code : Copy; } }
        public static string Built { get { return Path.Combine(Dir, "NeoRing.exe"); } }
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        const string Rules = "Ты меняешь программу NeoRing по просьбе ее владельца. Это не программист: отвечай по-русски, коротко и простыми словами, что теперь изменится в программе, без имен файлов, кода и разметки Markdown. Не угадывай пол человека. "
            + "Сначала прочитай нужный код в папке src и делай изменения в его стиле. Меняй только то, о чем просят. Если просьба неясна и ее можно понять по-разному, ничего не меняй и задай один вопрос. "
            + "Код: C# 5 и WPF на .NET Framework 4.8, старый компилятор: нельзя строки с долларом, оператор ?., nameof, свойства со стрелкой, out var. Новый файл .cs обязательно впиши в список в src/build.ps1. Новых библиотек и скачиваний не добавляй. Тексты в программе на русском. "
            + "Настройки и личные файлы пользователя должны читаться и после изменения. Не вписывай в код пароли, ключи, имена и другие личные данные: репозиторий открыт всем. "
            + "Команды запускать нельзя, и не нужно: сборку, проверку и отправку на GitHub делает сама программа после тебя. Не говори, что уже собрано, проверено или отправлено. Если изменились возможности, поправь и README.md. "
            + "Папка phone это версия для телефона, она здесь не собирается: если правишь ее, предупреди об этом. "
            + "Если ты что-то изменил, последней строкой напиши ИТОГ: и до 70 знаков описания всех еще не отправленных изменений.";

        // ---- состояние окна ----
        public static CodeState Load()
        {
            try { if (File.Exists(StateFile)) { var s = Json.Deserialize<CodeState>(File.ReadAllText(StateFile, Encoding.UTF8)); if (s != null) { s.Log = s.Log ?? new List<ChatMessage>(); return s; } } }
            catch (Exception) { } // испорченный журнал не мешает работать: сам код хранит git
            return new CodeState();
        }
        public static void Save(CodeState s)
        {
            Directory.CreateDirectory(Base); if (s.Log.Count > 200) s.Log.RemoveRange(0, s.Log.Count - 200);
            string tmp = StateFile + ".tmp"; File.WriteAllText(tmp, Json.Serialize(s), Encoding.UTF8);
            if (File.Exists(StateFile)) File.Replace(tmp, StateFile, null); else File.Move(tmp, StateFile);
        }

        // ---- запуск программ ----
        static string Find(string exe, params string[] more)
        {
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Concat(more))
                try { string p = Path.Combine(d.Trim().Trim('"'), exe); if (File.Exists(p)) return p; } catch (ArgumentException) { }
            return null;
        }
        static readonly string Files = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        public static string GitExe() { return Find("git.exe", Path.Combine(Files, @"Git\cmd")); }
        static int Run(string exe, string args, string dir, string input, Encoding enc, int ms, out string text, out string err, string index = null)
        {
            var si = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = enc, StandardErrorEncoding = enc };
            if (index != null) si.EnvironmentVariables["GIT_INDEX_FILE"] = index; si.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0"; // спрашивать пароль в невидимом окне бессмысленно
            using (var p = Process.Start(si))
            {
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (input != null) { byte[] b = new UTF8Encoding(false).GetBytes(input); p.StandardInput.BaseStream.Write(b, 0, b.Length); }
                p.StandardInput.Close();
                if (!p.WaitForExit(ms)) { p.Kill(); throw new Exception("не дождалась ответа от " + Path.GetFileName(exe)); }
                text = o.Result; err = e.Result; return p.ExitCode;
            }
        }
        static string Git(string args, string input = null, string dir = null, string index = null)
        {
            string exe = GitExe(); if (exe == null) throw new Exception("на компьютере нет программы Git, без неё код не взять. Скачайте её с git-scm.com");
            string o, e; if (Run(exe, "-c core.quotepath=false " + args, dir ?? Dir, input, new UTF8Encoding(false), 300000, out o, out e, index) == 0) return o;
            e = e.Trim(); throw new Exception(e.Length > 500 ? "…" + e.Substring(e.Length - 500) : e);
        }

        // ---- код ----
        public static bool Here { get { return Directory.Exists(Path.Combine(Dir, ".git")) || Linked && File.Exists(Path.Combine(Dir, ".git")); } }
        // ---- работа прямо в папке с кодом ----
        // Рядом с просьбами к ИИ код могут менять и другие, поэтому запоминаем, каким он был до работы ИИ (start) и после неё (end).
        // Снимки лежат внутри .git и ни файлов, ни истории не трогают.
        const string Mark = "refs/neoring/";
        static T WithIndex<T>(Func<string, T> a) { string f = Path.Combine(Path.GetTempPath(), "NeoRing-" + Guid.NewGuid().ToString("N") + ".index"); try { return a(f); } finally { File.Delete(f); File.Delete(f + ".lock"); } }
        static string Snap()
        {
            return WithIndex(f =>
            {
                string now = Path.Combine(Git("rev-parse --absolute-git-dir").Trim(), "index"); if (File.Exists(now)) File.Copy(now, f);
                Git("add -A", null, null, f); return Git("write-tree", null, null, f).Trim();
            });
        }
        static void Keep(string name, string tree) { Git("update-ref " + Mark + name + " " + Git(Me + "commit-tree " + tree + " -m NeoRing").Trim()); }
        static string Kept(string name) { string s = Git("for-each-ref --format=%(tree) " + Mark + name).Trim(); return s.Length == 0 ? null : s; }
        static List<string> Between(string a, string b) { return a == null || b == null || a == b ? new List<string>() : Git("diff --no-renames --name-only -z " + a + " " + b).Split('\0').Where(x => x.Length > 0).ToList(); }
        // Что изменил ИИ и ещё не отправлено.
        static List<string> Touched() { return Between(Kept("start"), Kept("end")); }
        public static void Settle() { if (Linked && Here) Keep("end", Snap()); }
        static void Forget1() { string s = Snap(); Keep("start", s); Keep("end", s); }
        static void Ready1()
        {
            if (!Directory.Exists(Dir)) throw new Exception("папки с кодом больше нет: " + Dir + ". Укажите её снова кнопкой «Папка с кодом»");
            if (!Here || !File.Exists(Path.Combine(Dir, @"src\Code.cs"))) throw new Exception("в папке " + Dir + " нет кода NeoRing. Укажите другую кнопкой «Папка с кодом»");
            string s = Kept("start"), e = Kept("end"), now = Snap(); if (s == null || e == null || s == e) { Keep("start", now); Keep("end", now); return; }
            if (now == e) return;
            // Код меняли и без ИИ. Эти правки становятся исходными, «Убрать изменения» их не коснётся.
            string start = WithIndex(f =>
            {
                Git("read-tree " + now, null, null, f);
                foreach (string x in Between(s, e))
                {
                    var m = Regex.Match(Git("ls-tree -z " + s + " -- \"" + x + "\""), @"\A(\d+) blob ([0-9a-f]+)\t");
                    if (m.Success) Git("update-index --add --cacheinfo " + m.Groups[1].Value + "," + m.Groups[2].Value + ",\"" + x + "\"", null, null, f); else Git("update-index --force-remove -- \"" + x + "\"", null, null, f);
                }
                return Git("write-tree", null, null, f).Trim();
            });
            Keep("start", start); Keep("end", now);
        }
        // Возвращает только то, что менял ИИ. Файлы, которые потом правил кто-то ещё, остаются как есть.
        static string Undo()
        {
            string s = Kept("start"), now = Snap(); Keep("ubrano-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), now); var other = Between(Kept("end"), now); var mine = Touched(); var left = mine.Where(other.Contains).ToList();
            WithIndex(f =>
            {
                Git("read-tree " + s, null, null, f); var had = new HashSet<string>(Git("ls-files -z", null, null, f).Split('\0'));
                foreach (string x in mine.Except(left)) if (had.Contains(x)) Git("-c core.autocrlf=false checkout-index -f -- \"" + x + "\"", null, null, f); else { string p = Path.Combine(Dir, x.Replace('/', '\\')); if (File.Exists(p)) File.Delete(p); }
                return 0;
            });
            Forget1(); return left.Count == 0 ? "" : " Не тронула файлы, которые после ИИ менял кто-то ещё: " + string.Join(", ", left) + ".";
        }
        // Сколько всего файлов уйдёт на GitHub, кроме изменённых ИИ.
        public static int Others() { return !Linked || !Here ? 0 : Git("-c core.quotepath=false status --porcelain -z -uall --no-renames").Split('\0').Where(x => x.Length > 3).Select(x => x.Substring(3)).Except(Touched()).Count(); }
        public static void Choose(string d)
        {
            d = Path.GetFullPath(d).TrimEnd('\\'); if (!File.Exists(Path.Combine(d, @"src\Code.cs")) || !File.Exists(Path.Combine(d, @"src\build.ps1"))) throw new Exception("в этой папке нет кода NeoRing, нужна та, внутри которой лежит src");
            if (!Directory.Exists(Path.Combine(d, ".git")) && !File.Exists(Path.Combine(d, ".git"))) throw new Exception("в этой папке нет истории изменений Git, а без неё правки нельзя будет убрать");
            if (string.Equals(d, Home.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) throw new Exception("из этой папки NeoRing сейчас запущена, собрать в ней новую версию не получится");
            string was = Config.Code; Config.Code = d; try { Config.Save(); } catch (Exception) { Config.Code = was; throw; }
        }

        // ---- код ----
        public static List<string> Changed() { return Linked ? Here ? Touched() : new List<string>() : !Here ? new List<string>() : Git("status --porcelain -uall").Split('\n').Where(x => x.Length > 3).Select(x => x.Substring(3).Trim().Trim('"')).ToList(); }
        // Метка OwnTag стоит на коде самой программы, если на GitHub он старее. От неё и считаются изменения.
        const string OwnTag = "neoring-own"; const string Me = "-c user.name=NeoRing -c user.email=neoring@users.noreply.github.com ";
        public static bool Own { get { return !Linked && Here && Git("tag -l " + OwnTag).Trim().Length > 0; } }
        static string Start { get { return Own ? OwnTag : "origin/main"; } }
        static bool Waiting() { return Git("rev-list --count " + Start + "..HEAD").Trim() != "0"; } // записано, но ещё не ушло на GitHub
        public static bool Pending() { return Here && (Linked ? Touched().Count > 0 : Changed().Count > 0 || Waiting()); }
        // Свежий код с GitHub. Начатые изменения не трогаем.
        public static void Sync()
        {
            if (Linked) { Ready1(); return; }
            if (!Here) { Directory.CreateDirectory(Base); Git("clone --branch main \"" + Url + "\" \"" + Dir + "\"", null, Base); }
            else if (Pending()) return;
            else
            {
                try { Git("fetch origin main"); } catch (Exception) { if (!Own) throw; return; } // без интернета хватит того, что уже есть
                if (Own && Load().Tried) return; // пробная версия новее той, с которой начинали
                Git("reset --hard origin/main"); if (Own) Git("tag -d " + OwnTag);
            }
            Overlay();
            if (!File.Exists(Path.Combine(Dir, @"src\Code.cs"))) throw new Exception("код программы не нашёлся ни в ней самой, ни на GitHub");
        }
        // Кладёт код самой программы поверх старого с GitHub. Если на GitHub появилось что-то новее, остаётся он.
        static void Overlay()
        {
            using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("NeoRing.Source"))
            {
                if (s == null) return; string src = Path.Combine(Dir, "src");
                using (var zip = new System.IO.Compression.ZipArchive(s))
                {
                    string made; using (var r = new StreamReader(zip.GetEntry(".base").Open())) made = r.ReadToEnd().Trim();
                    if (File.Exists(Path.Combine(src, "Code.cs")))
                    {
                        if (!Regex.IsMatch(made, @"\A[0-9a-f]{40}\z")) return;
                        try { if (Git("diff --name-only " + made + " origin/main -- src").Trim().Length > 0) return; } catch (Exception) { return; }
                    }
                    if (Directory.Exists(src)) Directory.Delete(src, true);
                    foreach (var e in zip.Entries)
                    {
                        if (e.FullName == ".base" || e.FullName.EndsWith("/")) continue; string to = Path.GetFullPath(Path.Combine(src, e.FullName)); if (!to.StartsWith(src + "\\")) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(to)); using (Stream from = e.Open()) using (var f = File.Create(to)) from.CopyTo(f);
                    }
                }
            }
            if (Changed().Count == 0) return;
            Git("add -A"); Git(Me + "commit -F -", "NeoRing: current version of the program\n"); Git("tag " + OwnTag);
        }
        // Возвращает текст ошибки или null.
        public static string Build()
        {
            string o, e; int code = Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File src\\build.ps1", Dir, null, Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage), 180000, out o, out e);
            string all = (o + "\n" + e).Trim(); return code == 0 ? null : all.Length > 4000 ? all.Substring(0, 4000) : all;
        }
        // Новая версия сама рисует своё окно настроек за краем экрана. Если она падает при запуске, это видно здесь.
        public static string Check()
        {
            Directory.CreateDirectory(Base); string png = Path.Combine(Base, "check.png"), o, e; if (File.Exists(png)) File.Delete(png);
            int code = Run(Built, "--shot \"" + png + "\"", Dir, null, Encoding.UTF8, 30000, out o, out e); bool ok = code == 0 && File.Exists(png);
            if (File.Exists(png)) File.Delete(png);
            return ok ? null : "Программа собралась, но падает при запуске (код " + code + ").";
        }
        public static string Diff() { if (Linked) return Git("diff " + Kept("start") + " " + Kept("end")); Git("add -A -N"); return Git("diff " + Start); }
        // Отложенные изменения git хранит у себя, их можно вернуть.
        public static string Drop() { if (Linked) return Undo(); if (Changed().Count > 0) Git("-c user.name=NeoRing -c user.email=neoring@localhost stash push -u -m \"NeoRing " + DateTime.Now.ToString("yyyy-MM-dd HH-mm") + "\""); if (Waiting()) { Git("branch otlozheno-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")); Git("reset --hard " + Start); } return ""; }
        // Подпись изменений: имя на GitHub и его служебный адрес, настоящая почта в открытый репозиторий не попадает.
        static string Author()
        {
            string gh = Find("gh.exe", Path.Combine(Files, "GitHub CLI")), o, e;
            try
            {
                if (gh != null && Run(gh, "api user --jq .id,.login", Base, null, Encoding.UTF8, 30000, out o, out e) == 0)
                {
                    var m = Regex.Match(o.Trim(), @"\A(\d+)\s+([A-Za-z0-9-]+)\z"); if (m.Success) return "-c user.name=" + m.Groups[2].Value + " -c user.email=" + m.Groups[1].Value + "+" + m.Groups[2].Value + "@users.noreply.github.com ";
                }
            }
            catch (Exception) { }
            return "-c user.name=NeoRing -c user.email=neoring@users.noreply.github.com ";
        }
        public static void Publish(string about, string ai = "claude")
        {
            if (Linked)
            {
                string to = Git("remote get-url origin").Trim(), on = Git("rev-parse --abbrev-ref HEAD").Trim(); Func<string, string> bare = x => Regex.Replace(x.TrimEnd('/'), @"\.git$", "");
                if (!string.Equals(bare(to), bare(Url), StringComparison.OrdinalIgnoreCase)) throw new Exception("папка с кодом связана с другим адресом: " + to); if (on != "main") throw new Exception("в папке с кодом открыта ветка " + on + ", а отправлять можно только main");
            }
            Directory.CreateDirectory(Base); string who = Author();
            if (Linked ? Git("status --porcelain").Trim().Length > 0 : Changed().Count > 0) { Git("add -A"); Git(who + "commit -F -", about.Trim() + (ai == "grok" ? "\n" : "\n\nCo-Authored-By: Claude <noreply@anthropic.com>\n")); }
            Git("fetch origin main");
            if (Git("rev-list --count HEAD..origin/main").Trim() != "0")
            {
                // Пока мы работали, на GitHub появилось что-то новое: ставим своё поверх и проверяем ещё раз.
                try { Git(who + "rebase origin/main"); } catch (Exception) { try { Git("rebase --abort"); } catch (Exception) { } throw new Exception("на GitHub за это время изменили те же места. Попросите ИИ сделать это заново: сначала уберите изменения, потом повторите просьбу"); }
                string bad = Build() ?? Check(); if (bad != null) throw new Exception("вместе с новым кодом с GitHub программа не собирается: " + bad);
            }
            Git("push origin HEAD:main"); if (Own) Git("tag -d " + OwnTag); if (Linked) Forget1();
        }

        // ---- Claude ----
        static string Str(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
        static object Get(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        public static string NameOf(string who) { return who == "grok" ? "Grok Build" : "Claude Code"; }
        // Правки ИИ отмечаем, даже если он остановился на полпути: иначе их нельзя было бы убрать.
        public static Ai.Result Ask(string prompt, List<Ai.Part> parts, CodeState s, Action<string> say, Action<Process> started) { try { return s.Who == "grok" ? AskGrok(prompt, s, say, started) : AskClaude(prompt, parts, s, say, started); } finally { Settle(); } }
        // Grok Build с теми же правами: читать и править файлы этой папки. Команд, интернета и помощников у него нет.
        static Ai.Result AskGrok(string prompt, CodeState s, Action<string> say, Action<Process> started)
        {
            string file = Path.Combine(Path.GetTempPath(), "NeoRing-" + Guid.NewGuid().ToString("N") + ".txt"), id = Regex.IsMatch(s.Grok ?? "", @"\A[0-9a-fA-F-]{36}\z") ? s.Grok : ""; bool old = id.Length > 0, late = false; if (!old) id = Guid.NewGuid().ToString();
            string root = Regex.Replace(Dir.Replace('\\', '/').TrimEnd('/'), @"[\[\]{}()!,*$~]", "?"), text, stop = "", fail = ""; var said = new StringBuilder(); File.WriteAllText(file, prompt, new UTF8Encoding(false));
            string args = "--prompt-file \"" + file + "\" " + (old ? "-r " : "-s ") + id + " --tools \"read_file,grep,list_dir,search_replace,write\" --disallowed-tools \"run_terminal_cmd,web_search,web_fetch,Agent\" --disable-web-search --no-subagents --no-memory --no-plan --deny Bash --deny MCPTool --deny \"Edit(" + root + "/.git/**)\" --deny \"Write(" + root + "/.git/**)\" "
                + GrokBuild.Rights("edit", Dir) + " --rules \"" + Rules + "\" --output-format streaming-json --no-auto-update";
            var si = Ai.Hidden(args, "grok"); si.WorkingDirectory = Dir;
            try
            {
                using (var p = Process.Start(si))
                {
                    started(p); p.StandardInput.Close(); var log = p.StandardError.ReadToEndAsync(); bool gap = false;
                    using (new Timer(delegate { late = true; try { p.Kill(); } catch (InvalidOperationException) { } }, null, 30 * 60000, Timeout.Infinite))
                    {
                        string line;
                        while ((line = p.StandardOutput.ReadLine()) != null)
                        {
                            object m; try { m = Json.DeserializeObject(line); } catch (ArgumentException) { continue; }
                            string type = Str(m, "type");
                            if (type == "text") { if (gap && said.Length > 0) said.Append("\n\n"); gap = false; said.Append(Str(m, "data")); }
                            else if (type == "tool_call") { gap = true; say(GrokBuild.Doing(m)); }
                            else if (type == "end") { stop = Str(m, "stopReason"); fail = Str(m, "error"); }
                            else if (type == "error") { stop = "error"; fail = Str(m, "message"); }
                        }
                        p.WaitForExit();
                    }
                    if (late) return new Ai.Result { Text = "За полчаса Grok не закончил, и я его остановила. Попробуйте разбить просьбу на части." };
                    text = said.ToString().Trim(); string all = (fail + "\n" + log.Result).Trim();
                    if (old && stop.Length == 0 && text.Length == 0 && Regex.IsMatch(all, "session.*not found|no session|not find", RegexOptions.IgnoreCase | RegexOptions.Singleline)) { s.Grok = ""; return AskGrok(prompt, s, say, started); }
                    if (stop.Length > 0) s.Grok = id;
                    if (stop == "end_turn" && text.Length > 0) return new Ai.Result { Ok = true, Text = text };
                    bool login = Regex.IsMatch(all, "not logged in|not signed in|sign in|log ?in|unauthorized|401", RegexOptions.IgnoreCase); if (all.Length > 400) all = all.Substring(0, 400) + "…";
                    return new Ai.Result { NeedLogin = login, Text = login ? "Нужно войти в аккаунт Grok: откройте «Улучшить жизнь», выберите Grok, там есть кнопка входа." : "Grok не смог закончить. " + all };
                }
            }
            finally { try { File.Delete(file); } catch (IOException) { } }
        }
        static Ai.Result AskClaude(string prompt, List<Ai.Part> parts, CodeState s, Action<string> say, Action<Process> started)
        {
            // Из инструментов только чтение и правка файлов внутри этой папки: ни команд, ни интернета.
            string args = "-p --model opus --effort high --restricted --safe-mode --strict-mcp-config --tools \"Read,Edit,Write,Glob,Grep\" --permission-mode acceptEdits --input-format stream-json --output-format stream-json --verbose"
                + (Regex.IsMatch(s.Session, @"\A[0-9a-fA-F-]{36}\z") ? " --resume " + s.Session : "") + " --append-system-prompt \"" + Rules + "\"";
            var si = Ai.Hidden(args, "claude"); si.WorkingDirectory = Dir; bool late = false, ok = false; string text = "", session = "";
            using (var p = Process.Start(si))
            {
                started(p); var log = p.StandardError.ReadToEndAsync();
                using (new Timer(delegate { late = true; try { p.Kill(); } catch (InvalidOperationException) { } }, null, 30 * 60000, Timeout.Infinite))
                {
                    try { byte[] b = new UTF8Encoding(false).GetBytes(Ai.Pack(prompt, parts)); p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Flush(); p.StandardInput.Close(); }
                    catch (IOException) { } // программа завершилась раньше: причина будет в её выводе
                    string line;
                    while ((line = p.StandardOutput.ReadLine()) != null)
                    {
                        object m; try { m = Json.DeserializeObject(line); } catch (ArgumentException) { continue; }
                        string type = Str(m, "type"), id = Str(m, "session_id"); if (id.Length > 0) session = id;
                        if (type == "result") { ok = Str(m, "is_error") != "True"; text = Str(m, "result").Trim(); }
                        if (type != "assistant") continue;
                        foreach (object c in Get(Get(m, "message"), "content") as object[] ?? new object[0])
                        {
                            if (Str(c, "type") != "tool_use") continue;
                            string tool = Str(c, "name"), f = Path.GetFileName(Str(Get(c, "input"), "file_path"));
                            say(tool == "Read" ? "Читаю " + f : tool == "Edit" || tool == "Write" ? "Меняю " + f : "Ищу нужное место в коде");
                        }
                    }
                    p.WaitForExit();
                }
                if (late) return new Ai.Result { Text = "За полчаса Claude не закончил, и я его остановила. Попробуйте разбить просьбу на части." };
                string all = (text + "\n" + log.Result).Trim();
                if (!ok && s.Session.Length > 0 && Regex.IsMatch(all, "no conversation found", RegexOptions.IgnoreCase)) { s.Session = ""; return AskClaude(prompt, parts, s, say, started); }
                if (session.Length > 0) s.Session = session;
                if (ok && text.Length > 0) return new Ai.Result { Ok = true, Text = text };
                bool login = Regex.IsMatch(all, "not logged in|/login|authenticat|401", RegexOptions.IgnoreCase); if (all.Length > 400) all = all.Substring(0, 400) + "…";
                return new Ai.Result { NeedLogin = login, Text = login ? "Нужно войти в аккаунт Claude: откройте «Улучшить жизнь», там есть кнопка «Подключить Claude»." : "Claude не смог закончить. " + all };
            }
        }

        // ---- замена работающей программы ----
        static string Side(string name) { return Path.Combine(Home, name); }
        public static bool CanReturn { get { return File.Exists(Side("NeoRing.old.exe")); } }
        // Вызывается, когда кольцо уже остановлено. Если новая версия сразу упала, возвращаем ту, что работала.
        public static void Swap(bool back) { Swap(Config.Exe, back ? Side("NeoRing.old.exe") : Built, back, 6000); }
        static void Swap(string exe, string from, bool back, int wait)
        {
            string prev = Path.Combine(Path.GetDirectoryName(exe), "NeoRing.prev.exe"), old = Path.Combine(Path.GetDirectoryName(exe), "NeoRing.old.exe"), fresh = exe + ".new";
            var s = Load(); bool tried = s.Tried, moved = false; string why = null;
            try
            {
                File.Copy(from, fresh, true); if (File.Exists(prev)) File.Delete(prev);
                File.Move(exe, prev); moved = true; File.Move(fresh, exe); // работающий файл Windows даёт переименовать, но не стереть
                s.Tried = !back; Save(s);
                using (var p = Process.Start(new ProcessStartInfo(exe, "--code") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) }))
                    if (p.WaitForExit(wait)) why = "закрылась сразу после запуска";
                // Прежней считается версия, которая была до всех проб.
                if (why == null && !back && !tried) { if (File.Exists(old)) File.Delete(old); File.Move(prev, old); }
            }
            catch (Exception ex) { why = ex.Message; }
            if (why == null) return;
            if (moved && File.Exists(prev)) { if (File.Exists(exe)) File.Delete(exe); File.Move(prev, exe); }
            s = Load(); s.Tried = tried; s.Log.Add(new ChatMessage { Text = "Новая версия не запустилась (" + why + "), поэтому я вернула ту, что работала. Напишите, что исправить, или уберите изменения." }); if (!back) s.Ready = false;
            Save(s); using (Process.Start(new ProcessStartInfo(exe, "--code") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) })) { }
        }
    }

    class CodeWindow : NeoWindow
    {
        static readonly Color Mg = Hue.Rgb(0xFF, 0x3D, 0xA8), Wine = Hue.Rgb(0x5C, 0x1E, 0x46);
        readonly TextBox ask = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 84, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly TextBox about = new TextBox { MaxLength = 100, Margin = new Thickness(0, 8, 0, 8), ToolTip = "Это описание увидят все на GitHub" };
        readonly StackPanel chat = new StackPanel();
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 10) };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 8, 0) });
        readonly TextBlock ready = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
        readonly Button go = Btn("Сделать"), images = Btn(""), test = Btn("Попробовать"), push = Btn("Отправить на GitHub"), diff = Btn("Что изменилось"), drop = Btn("Убрать изменения"), back = Btn("Вернуть прежнюю версию"), site = Btn("Код на GitHub"), place = Btn("Папка с кодом ▾");
        readonly ComboBox who = new ComboBox { Width = 132, ToolTip = "Кто меняет код программы", VerticalAlignment = VerticalAlignment.Center };
        readonly Border panel; readonly DispatcherTimer autosave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        readonly CodeState state = Repo.Load(); readonly List<Ai.Part> shots = new List<Ai.Part>();
        bool busy, stopped, closed, asking; Process running; TextBox live;

        static Button Btn(string s) { return new Button { Content = s, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 8) }; }
        static void Pink(Button b) { b.Foreground = Brushes.White; b.Background = new SolidColorBrush(Wine); b.BorderBrush = new SolidColorBrush(Mg); }
        static void Dock(DockPanel p, UIElement e, Dock d) { DockPanel.SetDock(e, d); p.Children.Add(e); }
        public CodeWindow() : base("Изменить NeoRing", true)
        {
            Width = 720; Height = 650; MinWidth = 440; MinHeight = 480;
            System.Windows.Automation.AutomationProperties.SetName(ask, "Что изменить в программе"); System.Windows.Automation.AutomationProperties.SetName(about, "Описание для GitHub");
            Pink(go); Pink(test); go.Margin = images.Margin = new Thickness(8, 0, 0, 0); images.ToolTip = "Убрать снимки";
            var row = new WrapPanel(); foreach (Button b in new[] { test, push, diff, drop }) row.Children.Add(b);
            var inside = new StackPanel(); inside.Children.Add(ready); inside.Children.Add(about); inside.Children.Add(row);
            panel = new Border { Child = inside, Background = Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 10, 12, 2), Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
            var bar = new DockPanel { Margin = new Thickness(0, 8, 0, 0) }; Dock(bar, go, System.Windows.Controls.Dock.Right); Dock(bar, images, System.Windows.Controls.Dock.Right); Dock(bar, who, System.Windows.Controls.Dock.Left); status.Margin = new Thickness(8, 0, 8, 0); bar.Children.Add(status);
            who.Items.Add("Claude Code"); who.Items.Add("Grok Build"); who.SelectedIndex = state.Who == "grok" ? 1 : 0; System.Windows.Automation.AutomationProperties.SetName(who, "Кто меняет код"); who.SelectionChanged += delegate { state.Who = who.SelectedIndex == 1 ? "grok" : "claude"; status.Text = ""; Keep(); };
            var top = new WrapPanel(); top.Children.Add(place); top.Children.Add(site); top.Children.Add(back);
            var p = new DockPanel(); Dock(p, top, System.Windows.Controls.Dock.Top); Dock(p, bar, System.Windows.Controls.Dock.Bottom); Dock(p, ask, System.Windows.Controls.Dock.Bottom); Dock(p, panel, System.Windows.Controls.Dock.Bottom);
            scroll.Content = chat; p.Children.Add(scroll); Body = p;

            Bubble("Напишите обычными словами, что поменять в самой программе, например: «сделай кольцо крупнее» или «добавь кнопку с погодой». Claude Code или Grok Build изменит код, а я соберу новую версию и проверю, что она запускается. Дальше решаете вы: попробовать, отправить на GitHub или убрать.\n\nЭто занимает от пары минут и расходует лимит выбранного аккаунта. Claude Code можно показать снимок экрана, вставьте его через Ctrl+V.", false);
            foreach (ChatMessage m in state.Log) Bubble(m.Text, m.Mine);
            ask.Text = state.Draft; ask.CaretIndex = ask.Text.Length; about.Text = state.Summary;
            ask.TextChanged += delegate { if (asking) return; state.Draft = ask.Text; autosave.Stop(); autosave.Start(); };
            about.TextChanged += delegate { state.Summary = about.Text; autosave.Stop(); autosave.Start(); };
            autosave.Tick += delegate { Keep(); };

            go.Click += delegate { if (busy) Stop(); else Work(); };
            images.Click += delegate { shots.Clear(); Buttons(); };
            place.Click += delegate { Places(); };
            site.Click += delegate { Try(delegate { Actions.Start(Repo.Url, ""); }); };
            diff.Click += async delegate
            {
                string f = Path.Combine(Path.GetTempPath(), "NeoRing изменения.txt");
                if (await Quietly("Собираю список изменений…", delegate { File.WriteAllText(f, Repo.Diff(), Encoding.UTF8); })) Try(delegate { Actions.Start("notepad.exe", "\"" + f + "\""); });
            };
            drop.Click += async delegate
            {
                if (!Confirm(this, "Убрать все изменения, которые ещё не отправлены на GitHub?" + (state.Tried ? " Пробная версия продолжит работать, пока вы не вернёте прежнюю." : ""), "Убрать")) return;
                string kept = ""; if (await Quietly("Убираю изменения…", delegate { kept = Repo.Drop(); })) { state.Session = state.Grok = state.Summary = about.Text = ""; state.Ready = false; Say(kept.Length > 0 ? "Изменения убраны." + kept : "Изменения убраны, код снова такой, каким был до них."); }
                Refresh();
            };
            push.Click += async delegate
            {
                string what = about.Text.Trim(); if (what.Length == 0) { status.Text = "Напишите коротко, что изменилось"; about.Focus(); return; }
                int more = 0; if (!await Quietly("Смотрю, что уйдёт…", delegate { more = Repo.Others(); })) return;
                if (!Confirm(this, "Отправить изменения на GitHub? Код и описание «" + what + "» увидят все." + (more > 0 ? " Вместе с ними уйдут и остальные неотправленные правки из папки с кодом, файлов: " + more + "." : "") + (Repo.Own ? " Сейчас там старая версия, поэтому вместе с изменениями уйдёт и весь нынешний код программы. Ваши настройки, чаты и заметки туда не попадают." : ""), "Отправить")) return;
                if (await Quietly("Отправляю на GitHub…", delegate { Repo.Publish(what, state.Who); })) { state.Session = state.Grok = state.Summary = about.Text = ""; state.Tried = false; Say("Отправлено на GitHub: " + what + ". Файл для скачивания на странице проекта при этом не меняется, там прежний выпуск."); }
                Refresh();
            };
            test.Click += async delegate
            {
                if (!Confirm(this, "NeoRing перезапустится уже с изменениями. Открытые окна программы закроются. Если новая версия не запустится, вернётся нынешняя.", "Попробовать")) return;
                string bad = null; if (!await Quietly("Собираю новую версию…", delegate { bad = Repo.Build() ?? Repo.Check(); })) return;
                if (bad != null) { state.Ready = false; Say("Эту версию запускать нельзя: " + bad); Refresh(); return; }
                state.Ready = true; if (!state.Tried) Log("Новая версия запущена. Если всё нравится, отправьте её на GitHub. Если нет, напишите, что поправить, или верните прежнюю.");
                Keep(); App.Restart(false);
            };
            back.Click += delegate { if (Confirm(this, "Вернуть версию, которая была до проб? NeoRing перезапустится, а изменения в коде останутся.", "Вернуть")) { Log("Прежняя версия снова работает."); Keep(); App.Restart(true); } };
            ask.PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; if (!busy) Work(); }
                else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && !busy)
                    try
                    {
                        IDataObject d = Clipboard.GetDataObject(); if (d == null || d.GetDataPresent(DataFormats.UnicodeText) || !Shot.Has(d)) return;
                        e.Handled = true; string f = Path.Combine(Path.GetTempPath(), "NeoRing-" + Guid.NewGuid().ToString("N") + ".png");
                        try { Shot.Write(d, f); shots.Add(new Ai.Part { Type = "image/jpeg", Data = MemoryWindow.Jpeg(f) }); } finally { if (File.Exists(f)) File.Delete(f); }
                        Buttons();
                    }
                    catch (Exception ex) { status.Text = "Снимок не вставился: " + ex.Message; }
            };
            Closing += delegate { Keep(); closed = true; Stop(); };
            Loaded += delegate { if (ShowActivated) ask.Focus(); Dispatcher.BeginInvoke(new Action(Refresh)); };
            Buttons();
        }

        class Holder : System.Windows.Forms.IWin32Window { public IntPtr Handle { get; set; } }
        // Где лежит код программы: окно работает прямо в этой папке.
        void Places()
        {
            var m = new ContextMenu { PlacementTarget = place }; m.Resources.MergedDictionaries.Add(Settings.Skin()); m.Style = (Style)m.Resources[typeof(ContextMenu)];
            Action<string, bool, Action> add = delegate(string s, bool on, Action a) { var i = new MenuItem { Header = s.Replace("_", "__"), IsEnabled = on }; i.Click += delegate { Try(a); }; m.Items.Add(i); };
            string now = Repo.Dir.Length > 60 ? "…" + Repo.Dir.Substring(Repo.Dir.Length - 59) : Repo.Dir; add(Repo.Linked ? "Работаю в папке: " + now : "Папка не указана, поэтому код берётся с GitHub", false, delegate { });
            if (Directory.Exists(Repo.Dir)) add("Открыть папку", true, delegate { Actions.Start(Repo.Dir, ""); });
            add(Repo.Linked ? "Выбрать другую…" : "Указать папку…", true, delegate
            {
                using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Папка с кодом NeoRing: та, внутри которой лежит src", SelectedPath = Repo.Linked ? Repo.Dir : "" })
                {
                    if (d.ShowDialog(new Holder { Handle = new System.Windows.Interop.WindowInteropHelper(this).Handle }) != System.Windows.Forms.DialogResult.OK) return;
                    string old = Repo.Dir; bool left = !Repo.Linked && Repo.Pending(); Repo.Choose(d.SelectedPath); state.Session = state.Grok = state.Summary = about.Text = ""; state.Ready = false;
                    Say("Теперь меняю код прямо в папке " + Repo.Dir + "." + (left ? " В прежней копии остались неотправленные изменения, она лежит в " + old + "." : "")); Refresh();
                }
            });
            m.IsOpen = true;
        }
        void Try(Action a) { try { a(); } catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; } }
        bool Keep() { autosave.Stop(); try { Repo.Save(state); return true; } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; return false; } }
        TextBox Bubble(string text, bool mine)
        {
            var t = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, BorderThickness = new Thickness(0), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Padding = new Thickness(0) };
            chat.Children.Add(new Border { Child = t, Background = mine ? NeoWindow.Mine : NeoWindow.Calm, CornerRadius = NeoWindow.Round, Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(mine ? 40 : 0, 0, mine ? 6 : 40, 10) });
            scroll.ScrollToEnd(); return t;
        }
        void Log(string text, bool mine = false) { state.Log.Add(new ChatMessage { Text = text, Mine = mine, At = DateTime.Now.ToString("s") }); }
        void Say(string text, bool mine = false) { Log(text, mine); Bubble(text, mine); Keep(); }
        void Buttons()
        {
            go.Content = asking ? "Стоп" : "Сделать"; go.IsEnabled = asking || !busy; ask.IsReadOnly = busy;
            foreach (Button b in new[] { test, push, diff, drop, back, place }) b.IsEnabled = !busy; who.IsEnabled = !busy;
            test.IsEnabled &= state.Ready; push.IsEnabled &= state.Ready;
            back.Visibility = state.Tried && Repo.CanReturn ? Visibility.Visible : Visibility.Collapsed;
            images.Content = "Снимков: " + shots.Count + "  ×"; images.Visibility = shots.Count > 0 && !busy ? Visibility.Visible : Visibility.Collapsed;
        }
        // Медленное действие в стороне от окна. false: не получилось, причина уже показана.
        async Task<bool> Quietly(string say, Action a)
        {
            if (busy) return false;
            busy = true; status.Text = say; Buttons(); string bad = null;
            try { await Task.Run(a); } catch (Exception ex) { bad = ex.Message; }
            busy = false; if (closed) return false;
            status.Text = ""; Buttons(); if (bad != null) Say("Не получилось: " + bad); return bad == null;
        }
        // Есть ли неотправленные изменения.
        async void Refresh()
        {
            List<string> files = null; bool any = false;
            try { any = await Task.Run(() => { files = Repo.Changed(); return Repo.Pending(); }); } catch (Exception ex) { status.Text = "Код не прочитался: " + ex.Message; }
            if (closed) return;
            panel.Visibility = any && !asking ? Visibility.Visible : Visibility.Collapsed;
            if (any) ready.Text = (state.Ready ? state.Tried ? "Пробная версия работает. " : "Новая версия собрана и запускается. " : "Код изменён, но программа из него пока не собирается. ") + (files.Count > 0 ? "Изменено: " + string.Join(", ", files.Select(Path.GetFileName).Take(6)) + (files.Count > 6 ? " и ещё " + (files.Count - 6) : "") + "." : "Изменения записаны и ждут отправки.");
            Buttons(); scroll.ScrollToEnd();
        }
        async void Work()
        {
            string q = ask.Text.Trim(); if (busy) return; if (q.Length == 0) { ask.Focus(); return; }
            string ai = Repo.NameOf(state.Who); if (Ai.Exe(state.Who) == null) { status.Text = "Программа " + ai + " на этом компьютере не найдена"; return; }
            if (state.Who == "grok" && shots.Count > 0) { status.Text = "Снимки смотрит только Claude Code"; return; }
            busy = asking = true; stopped = false; state.Draft = q; panel.Visibility = Visibility.Collapsed; ask.Clear(); Buttons();
            var parts = shots.ToList(); shots.Clear(); Say(q, true); live = Bubble("Готовлю код программы…", false);
            Action<string> say = x => Dispatcher.BeginInvoke(new Action(delegate { if (live != null) live.Text = x + "…"; }));
            Ai.Result r; string bad = null; bool changed = false;
            try
            {
                r = await Task.Run(() =>
                {
                    Repo.Sync(); if (stopped) return new Ai.Result { Text = "" };
                    say(ai + " думает"); Action<Process> on = p => { running = p; if (stopped) p.Kill(); };
                    var a = Repo.Ask(q, parts, state, say, on); changed = Repo.Changed().Count > 0;
                    for (int i = 0; a.Ok && changed; i++)
                    {
                        if (stopped) break; say("Собираю новую версию"); bad = Repo.Build();
                        if (bad == null) { say("Проверяю, что она запускается"); bad = Repo.Check(); }
                        if (bad == null || i == 2 || stopped) break;
                        say("Исправляю ошибку сборки"); var fix = Repo.Ask("Программа после твоих изменений не работает. Исправь. Ответ пользователю напиши заново целиком, про эту ошибку не рассказывай.\n\n" + bad, new List<Ai.Part>(), state, say, on);
                        if (!fix.Ok) return fix; a = fix;
                    }
                    return a;
                });
            }
            catch (Exception ex) { r = new Ai.Result { Text = "Не получилось: " + ex.Message }; }
            running = null; busy = asking = false;
            if (r.Ok || changed) state.Ready = r.Ok && changed && bad == null && !stopped;
            var m = Regex.Matches(r.Text, @"(?m)^[\s*]*ИТОГ:\s*(.+?)[\s*.]*$"); string text = r.Text;
            if (m.Count > 0) { state.Summary = m[m.Count - 1].Groups[1].Value; text = text.Remove(m[m.Count - 1].Index).Trim(); }
            if (stopped) text = "Остановлено."; else if (r.Ok && bad != null) text += "\n\nНо программа из этого кода пока не собирается. Напишите «исправь» или уберите изменения.";
            if (r.Ok && !stopped) state.Draft = "";
            if (closed) { if (!stopped) Log(text); Keep(); return; }
            chat.Children.Remove((UIElement)live.Parent); live = null;
            if (!r.Ok || stopped) { ask.Text = q; shots.AddRange(parts); }
            about.Text = state.Summary; status.Text = ""; Say(text); Refresh();
        }
        void Stop()
        {
            if (!asking) return;
            stopped = true; try { if (running != null) running.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
