// «Создание игр»: у каждой игры своя папка с кодом на Java (LibGDX) и своя сессия Claude или Grok, просьбы об этой игре идут только в неё.
// NeoRing сам собирает и запускает игру, но только по нажатию. Игра работает отдельной программой: если она упадёт, кольцо не пострадает.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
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
    class Game
    {
        public string Name = "", Kit = "claude", Session = "", Made = "", Dim = "2d", View = "third"; public List<string> Opts = GameStart.All; // Session: сессия ИИ этой игры
        [ScriptIgnore] public string Dir; [ScriptIgnore] public bool Far; // Far: готовый проект на Gradle в своей папке, NeoRing хранит только ссылку на него
        [ScriptIgnore] public string Id { get { return Far ? "far-" + Games.Hash(Dir) : Path.GetFileName(Dir); } }
        [ScriptIgnore] public bool Voice; // это не игра, а голос из «Генерации звуков»: у него такой же значок
        [ScriptIgnore] public string Own { get { return Far ? Path.Combine(Games.Ties, Id) : Dir; } } // куда NeoRing кладёт значок: в чужой проект он ничего не пишет
        [ScriptIgnore] public Kit With { get { return NeoRing.Kit.All.FirstOrDefault(k => k.Key == Kit) ?? NeoRing.Kit.Claude; } }
    }

    static class Games
    {
        public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NeoRing", "Games");
        public static string Lib { get { return Path.Combine(Root, "libgdx"); } }
        // Версия движка из имени его файла: обновили библиотеку, и номер сменился сам.
        public static string Engine { get { try { foreach (string f in Directory.Exists(Lib) ? Directory.GetFiles(Lib, "gdx-*.jar") : new string[0]) { var m = System.Text.RegularExpressions.Regex.Match(Path.GetFileName(f), @"^gdx-(\d+(\.\d+)+)\.jar$"); if (m.Success) return "LibGDX " + m.Groups[1].Value; } } catch (Exception) { } return ""; } }
        const string Card = "game.json"; static readonly UTF8Encoding utf = new UTF8Encoding(false); static readonly object gate = new object();
        class Live { public Process P; public readonly StringBuilder Out = new StringBuilder(); public string Bad = ""; public bool Stopped, Pads; public string Pad; public readonly System.Threading.AutoResetEvent Fresh = new System.Threading.AutoResetEvent(false); }
        static readonly Dictionary<string, Live> live = new Dictionary<string, Live>(StringComparer.OrdinalIgnoreCase);

        public static List<Game> All()
        {
            var l = new List<Game>(); if (!Directory.Exists(Root)) return l;
            foreach (string d in Directory.GetDirectories(Root)) { Game g = Read(d); if (g != null) l.Add(g); }
            foreach (Tie t in Tied()) if (Directory.Exists(t.Dir)) l.Add(new Game { Name = t.Name, Kit = t.Kit, Session = t.Session ?? "", Made = t.Made ?? "", Dir = t.Dir, Far = true });
            return l.OrderByDescending(g => g.Made, StringComparer.Ordinal).ToList();
        }
        // ---- готовые проекты ----
        public class Tie { public string Dir = "", Name = "", Kit = "claude", Session = "", Made = ""; }
        public static string Ties { get { return Path.Combine(Root, "linked"); } }
        static string TieFile { get { return Path.Combine(Ties, "games.json"); } }
        public static string Hash(string dir) { uint h = 2166136261; unchecked { foreach (char c in dir.ToLowerInvariant()) h = (h ^ c) * 16777619; } return h.ToString("x8"); }
        static List<Tie> Tied() { if (!File.Exists(TieFile)) return new List<Tie>(); return (new JavaScriptSerializer().Deserialize<List<Tie>>(File.ReadAllText(TieFile, Encoding.UTF8)) ?? new List<Tie>()).Where(t => t != null && !string.IsNullOrEmpty(t.Dir)).ToList(); }
        static void Write(string f, string s) { Directory.CreateDirectory(Path.GetDirectoryName(f)); string tmp = f + ".tmp"; File.WriteAllText(tmp, s, utf); if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f); }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static string Desk(string dir) { return new[] { "lwjgl3", "desktop" }.FirstOrDefault(m => File.Exists(Path.Combine(dir, m, "build.gradle")) || File.Exists(Path.Combine(dir, m, "build.gradle.kts"))); }
        public static Game Link(string dir, string name, string kit)
        {
            dir = Path.GetFullPath(dir).TrimEnd('\\'); if (Same(dir, Root) || dir.StartsWith(Root + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Эта игра и так в списке.");
            if (!File.Exists(Path.Combine(dir, "gradlew.bat")) || Desk(dir) == null) throw new InvalidOperationException("Это не похоже на проект LibGDX: внутри папки должны быть gradlew.bat и папка lwjgl3 или desktop.");
            name = (name ?? "").Trim(); var l = Tied(); if (l.Any(t => Same(t.Dir, dir))) throw new InvalidOperationException("Этот проект уже подключён."); l.Add(new Tie { Dir = dir, Name = name.Length > 0 ? name : Path.GetFileName(dir), Kit = kit, Made = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") }); Write(TieFile, new JavaScriptSerializer().Serialize(l)); Game made = All().First(g => g.Far && Same(g.Dir, dir)); Board(made); return made;
        }
        // ---- сессия игры и доска «Игры» ---- Проект доски: «game-» и Id игры. Его новые задачи сами уходят в сессию этой игры.
        public static string Flow() { var l = BoardStore.Flows(); Flow f = l.FirstOrDefault(x => x.Id == "games") ?? l.FirstOrDefault(x => x.Name == "Игры"); return f == null ? "games" : f.Id; }
        public static string Key(Game g) { return Auto.Key(Flow(), "game-" + g.Id); }
        public static Game By(string key) { int i = key.IndexOf("/game-", StringComparison.Ordinal); if (i < 0) return null; string id = key.Substring(i + 6); return All().FirstOrDefault(g => g.Id == id); }
        public static bool Inside(string folder, string dir) { if (string.IsNullOrEmpty(folder)) return false; folder = folder.Replace('/', '\\').TrimEnd('\\'); return Same(folder, dir) || folder.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase); }
        // Доска не главное: не вышло с ней, игра всё равно создаётся.
        static void Board(Game g)
        {
            try { string f = Flow(); if (!BoardStore.Flows().Any(x => x.Id == f)) f = BoardStore.AddFlow("Игры", "games"); BoardStore.AddProject(f, Called(f, g), "game-" + g.Id); } catch (InvalidOperationException) { } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static string Called(string flow, Game g)
        {
            var l = BoardStore.Flows().Where(f => f.Id == flow).SelectMany(f => f.Projects).Where(p => p.Id != "game-" + g.Id).Select(p => p.Name).ToList(); string n = g.Name.Length > 36 ? g.Name.Substring(0, 36).Trim() : g.Name, s = n; for (int i = 2; l.Any(x => string.Equals(x, s, StringComparison.CurrentCultureIgnoreCase)); i++) s = n + " " + i; return s;
        }
        static bool OnBoard(Game g) { return BoardStore.Flows().Any(f => f.Projects.Any(p => p.Id == "game-" + g.Id)); }
        public static void Took(Game g, string kit, string session) { g.Kit = kit; g.Session = session; Save(g); }
        // Сессия игры сменилась: туда же идут задачи с доски. Выключенную человеком автоотправку не включаем.
        public static void Aim(Game g, string kit, string session, string title)
        {
            Took(g, kit, session); string key = Key(g); AutoRule was = Auto.Of(key); Auto.Set(key, kit, session, title, Right(g.With), true); if (was != null && !was.On) Auto.Turn(key, false);
        }
        static string Right(Kit k) { return k.Modes.Any(m => m[0] == "edit") ? "edit" : k.Modes[0][0]; }
        // Последняя сессия, которая работала в папке игры. Ответ: её название или пусто.
        public static string Near(Game g)
        {
            Hand.Row r = Hand.All(new List<string>()).FirstOrDefault(x => x.Kit != Kit.Mix && !x.S.Cloud && Inside(x.S.Folder, g.Dir)); if (r == null) return ""; Aim(g, r.Kit.Key, r.S.Id, r.S.Title); return r.S.Title;
        }
        public static string Title(Game g) { if (g.Session.Length == 0) return ""; try { AutoRule r = Auto.Of(Key(g)); return r != null && r.Session == g.Session ? r.Title : ""; } catch (InvalidOperationException) { return ""; } }
        public static void Turn(Game g, string key, bool on) { g.Opts.RemoveAll(k => k == key); if (on) g.Opts.Add(key); GameStart.Set(g); Save(g); }
        public static void Look(Game g, string view) { g.View = view; GameStart.Set(g); Save(g); }
        public static void Rename(Game g, string name) { name = (name ?? "").Trim(); if (name.Length == 0 || name == g.Name) return; g.Name = name; Save(g); try { if (OnBoard(g)) BoardStore.RenameProject("game-" + g.Id, Called(Flow(), g)); } catch (InvalidOperationException) { } }
        static Game Read(string dir)
        {
            string f = Path.Combine(dir, Card); if (!File.Exists(f)) return null; Game g = null; try { g = new JavaScriptSerializer().Deserialize<Game>(File.ReadAllText(f, Encoding.UTF8)); } catch (Exception) { } // карточка испорчена: игра всё равно видна, по имени папки
            g = g ?? new Game(); g.Dir = dir; if (string.IsNullOrEmpty(g.Name)) g.Name = Path.GetFileName(dir); g.Session = g.Session ?? ""; g.Made = g.Made ?? ""; g.Dim = g.Dim ?? "2d"; g.Opts = g.Opts ?? new List<string>(); return g;
        }
        static void Save(Game g)
        {
            if (!g.Far) { Write(Path.Combine(g.Dir, Card), new JavaScriptSerializer().Serialize(g)); return; }
            var l = Tied(); Tie t = l.FirstOrDefault(x => Same(x.Dir, g.Dir)); if (t == null) return; t.Name = g.Name; t.Kit = g.Kit; t.Session = g.Session; Write(TieFile, new JavaScriptSerializer().Serialize(l));
        }

        // Новая игра сразу работает: в ней уже есть маленький пример, от которого отталкивается ИИ.
        public static Game Create(string name, string kit, string dim = "2d", List<string> opts = null, string view = "third")
        {
            name = (name ?? "").Trim(); if (name.Length == 0) name = "Моя игра"; Directory.CreateDirectory(Root); var g = new Game { View = view, Dim = GameStart.Kinds.Any(k => k[0] == dim) ? dim : "2d", Opts = opts ?? GameStart.All, Name = name, Kit = kit, Made = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"), Dir = GrokBuild.Project(name, Root) };
            foreach (string d in new[] { "core", "desktop", "assets" }) Directory.CreateDirectory(Path.Combine(g.Dir, d));
            GameStart.Lay(g); File.WriteAllText(Path.Combine(g.Dir, "desktop", "Main.java"), Start1, utf);
            foreach (string f in new[] { "AGENTS.md", "CLAUDE.md" }) File.WriteAllText(Path.Combine(g.Dir, f), Rules, utf); Save(g); Board(g); return g;
        }
        // Просьба к ИИ этой игры. Сессии ещё нет или её удалили: начинаем новую.
        public static void Ask(Game g, string text)
        {
            text = (text ?? "").Trim(); if (text.Length == 0) throw new InvalidOperationException("Напишите, что сделать в игре."); Kit k = g.With; if (g.Session.Length > 0 && k.List().Any(s => s.Id == g.Session)) { var got = Hand.Auto(k.Key, g.Session, true, text, Right(k)); if (!got.Ok) throw new InvalidOperationException("Не передалось: " + got.Why); return; } if (k == Kit.Mix || k == Kit.Cursor) throw new InvalidOperationException("Этой сессии больше нет. Выберите другую кнопкой «Сессия»."); if (Ai.Exe(k.Key) == null) throw new InvalidOperationException(k.Title + " на этом компьютере не установлен.");
            Aim(g, k.Key, k.New(g.Dir, "Игра «" + g.Name + "». " + text, "edit", "", ""), "Игра " + g.Name);
        }
        // Подключённый проект только уходит из списка, его папка остаётся.
        public static void Delete(Game g) { if (Runs(g)) throw new InvalidOperationException("Сначала закройте игру."); string part = OnBoard(g) ? "game-" + g.Id : null; if (g.Far) Write(TieFile, new JavaScriptSerializer().Serialize(Tied().Where(t => !Same(t.Dir, g.Dir)))); else FileWork.Bin(g.Dir); lock (gate) live.Remove(g.Dir); if (part != null) try { BoardStore.DropProject(part); } catch (InvalidOperationException) { } }

        // ---- сборка и запуск ----
        static string java;
        public static string Java()
        {
            if (java != null && File.Exists(java)) return java; string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); var l = new List<string> { Environment.GetEnvironmentVariable("JAVA_HOME") ?? "", Path.Combine(pf, @"Android\Android Studio\jbr") };
            foreach (string d in new[] { "Java", "Eclipse Adoptium", "Microsoft", "Zulu", "Amazon Corretto", "BellSoft" }) try { string r = Path.Combine(pf, d); if (Directory.Exists(r)) l.AddRange(Directory.GetDirectories(r).OrderByDescending(x => x)); } catch (Exception) { }
            foreach (string h in l) if (h.Length > 0) try { string b = Path.Combine(h.Trim().Trim('"'), "bin"); if (File.Exists(Path.Combine(b, "javac.exe")) && File.Exists(Path.Combine(b, "java.exe"))) return java = b; } catch (ArgumentException) { }
            return null;
        }
        // Чего не хватает, чтобы собрать игру. Пустая строка: всё есть.
        public static string Lacks(bool far = false)
        {
            if (far && Java() != null) return "";
            if (Java() == null) return "Чтобы собирать игры, нужна Java для разработки (JDK 17 или новее). Подойдёт и та, что ставится вместе с Android Studio.";
            return !Directory.Exists(Lib) || Directory.GetFiles(Lib, "gdx-1*.jar").Length == 0 ? "Не хватает библиотеки LibGDX. Её файлы .jar должны лежать в папке " + Lib : "";
        }
        static ProcessStartInfo Tool(string exe, string args, string dir) { return new ProcessStartInfo(Path.Combine(Java(), exe), args) { WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = utf, StandardErrorEncoding = utf }; }
        static List<string> Code(Game g) { var l = new List<string>(); foreach (string d in new[] { "core", "desktop" }) { string p = Path.Combine(g.Dir, d); if (Directory.Exists(p)) l.AddRange(Directory.GetFiles(p, "*.java", SearchOption.AllDirectories)); } return l; }
        // Ошибки сборки. Пустая строка: собралось. Пути берём от папки игры: русские буквы в её названии Java не мешают.
        public static string Build(Game g)
        {
            string no = Lacks(g.Far); if (no.Length > 0) throw new InvalidOperationException(no); if (g.Far) return ""; var src = Code(g); if (src.Count == 0) return "В папке игры нет кода на Java."; string dir = Path.Combine(g.Dir, ".build"), done = Path.Combine(dir, "ok");
            if (File.Exists(done) && src.All(f => File.GetLastWriteTimeUtc(f) < File.GetLastWriteTimeUtc(done)) && File.ReadAllText(done) == src.Count.ToString()) return "";
            if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); DateTime from = DateTime.UtcNow;
            string list = Path.Combine(dir, "files.txt"); File.WriteAllLines(list, src.Select(f => "\"" + f.Substring(g.Dir.Length + 1).Replace('\\', '/') + "\""), utf);
            using (var p = Process.Start(Tool("javac.exe", "-J-Dstdout.encoding=UTF-8 -J-Dstderr.encoding=UTF-8 -J-Dfile.encoding=UTF-8 -J-Duser.language=en --release 17 -encoding UTF-8 -nowarn -cp \"..\\libgdx\\*\" -d .build @.build/files.txt", g.Dir)))
            {
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync(); if (!p.WaitForExit(120000)) { try { p.Kill(); } catch (Exception) { } return "Сборка шла дольше двух минут, остановила её."; }
                string s = (e.Result + o.Result).Trim(); if (p.ExitCode != 0) return s.Length > 0 ? Cut(s) : "Java не собрала игру.";
            }
            File.WriteAllText(done, src.Count.ToString()); File.SetLastWriteTimeUtc(done, from); return "";
        }
        static string Cut(string s) { return s.Length > 4000 ? s.Substring(0, 4000) + "\n…" : s; }
        public static bool Runs(Game g) { lock (gate) { Live r; return live.TryGetValue(g.Dir, out r) && r.P != null; } }
        public static IntPtr Window(Game g) { Process p; lock (gate) { Live r; if (!live.TryGetValue(g.Dir, out r) || r.P == null) return IntPtr.Zero; p = r.P; } try { p.Refresh(); return p.MainWindowHandle; } catch (InvalidOperationException) { return IntPtr.Zero; } }
        public static string Bad(Game g) { lock (gate) { Live r; return live.TryGetValue(g.Dir, out r) ? r.Bad : ""; } }
        // Собрать и запустить. Ошибка сборки остаётся в Bad, её можно отдать ИИ одной кнопкой.
        public static void Play(Game g, Action changed)
        {
            if (Runs(g)) return; if (MapBook.Has(g)) MapCode.Lay(g); string bad = Build(g); var r = new Live { Bad = bad }; lock (gate) live[g.Dir] = r; if (bad.Length > 0) return;
            if (g.Far) { Start(g, r, Gradle(g, Desk(g.Dir) + ":run"), changed); return; }
            string dir = Path.Combine(g.Dir, "assets"); Directory.CreateDirectory(dir); Start(g, r, Tool("java.exe", "-Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8 -Dfile.encoding=UTF-8 --enable-native-access=ALL-UNNAMED -cp \"..\\.build;..\\..\\libgdx\\*\" Main", dir), changed);
        }
        // Готовый проект собирает его собственный Gradle. Первый раз он может докачать свои библиотеки, как и при обычной сборке.
        static ProcessStartInfo Gradle(Game g, string task)
        {
            string home = Path.GetDirectoryName(Java()); var s = Tool("java.exe", "", g.Dir); s.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"); s.Arguments = "/d /c \".\\gradlew.bat --no-daemon --console=plain " + task + "\""; s.EnvironmentVariables["JAVA_HOME"] = home; s.EnvironmentVariables["JAVA_OPTS"] = "-Dstdout.encoding=UTF-8 -Dstderr.encoding=UTF-8"; return s;
        }
        public static bool CanApk(Game g) { return g.Far && (File.Exists(Path.Combine(g.Dir, "android", "build.gradle")) || File.Exists(Path.Combine(g.Dir, "android", "build.gradle.kts"))); }
        // Файл APK для проверки на телефоне: подписан ключом разработчика этого компьютера. Возвращает путь или null, тогда ошибка лежит в Bad.
        public static string Apk(Game g)
        {
            if (Runs(g)) throw new InvalidOperationException("Сначала закройте игру."); string no = Lacks(true); if (no.Length > 0) throw new InvalidOperationException(no); var r = new Live(); lock (gate) live[g.Dir] = r; DateTime from = DateTime.UtcNow.AddSeconds(-2);
            using (var end = new System.Threading.ManualResetEvent(false)) { Start(g, r, Gradle(g, "android:assembleDebug"), delegate { end.Set(); }); if (!end.WaitOne(900000)) { Stop(g); end.WaitOne(20000); throw new InvalidOperationException("Сборка APK шла дольше 15 минут, остановила её."); } }
            if (r.Bad.Length > 0) return null; if (r.Stopped) throw new InvalidOperationException("Сборка APK остановлена."); string o = Path.Combine(g.Dir, "android", "build", "outputs", "apk"); var f = Directory.Exists(o) ? new DirectoryInfo(o).GetFiles("*.apk", SearchOption.AllDirectories).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault() : null;
            if (f == null) throw new InvalidOperationException("Gradle закончил, но файла APK нет."); string dir = Path.Combine(g.Own, "apk"); Directory.CreateDirectory(dir); string name = string.Join("_", g.Name.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.'), to = Path.Combine(dir, (name.Length > 0 ? name : "game") + ".apk"); File.Copy(f.FullName, to, true); return to;
        }
        static void Start(Game g, Live r, ProcessStartInfo info, Action changed)
        {
            var p = new Process { StartInfo = info, EnableRaisingEvents = true };
            DataReceivedEventHandler add = (s, e) => { if (e.Data != null) lock (r.Out) { r.Out.Append(e.Data).Append('\n'); if (r.Out.Length > 20000) r.Out.Remove(0, r.Out.Length - 12000); } }; p.OutputDataReceived += add; p.ErrorDataReceived += add;
            p.Exited += delegate
            {
                int code = 0; try { p.WaitForExit(); code = p.ExitCode; } catch (Exception) { } string s; lock (r.Out) s = r.Out.ToString();
                int i = s.IndexOf("error:"); if (i < 0) i = s.IndexOf("Exception"); if (i < 0) i = s.IndexOf("* What went wrong"); lock (gate) { r.P = null; if (code != 0 && !r.Stopped) r.Bad = Cut(i < 0 ? s.Trim() : s.Substring(s.LastIndexOf('\n', i) + 1).Trim()); if (code != 0 && !r.Stopped && r.Bad.Length == 0) r.Bad = "Игра закрылась с ошибкой " + code + "."; } p.Dispose(); if (changed != null) changed();
            };
            r.Pads = !g.Far; info.RedirectStandardInput = r.Pads; lock (gate) r.P = p; try { p.Start(); } catch (Exception) { lock (gate) r.P = null; throw; } if (r.Pads) Feed(p.StandardInput.BaseStream, r); p.BeginOutputReadLine(); p.BeginErrorReadLine();
        }
        // Полсекунды тишины: пульт отпущен или связь пропала, всё в ноль. Значения пульта идут игре строками. Отдельный поток: даже если игра зависла, пульт и телефон не ждут. Устаревшие значения пропускаем.
        static void Feed(Stream to, Live r)
        {
            new System.Threading.Thread(delegate()
            {
                try { using (to) { bool held = false; while (true) { bool any = r.Fresh.WaitOne(500); lock (gate) if (r.P == null) return; string s = System.Threading.Interlocked.Exchange(ref r.Pad, null); if (s == null) { if (any || !held) continue; s = "0 0 0 0 0 0 0 0"; } held = s[0] == '1'; byte[] b = Encoding.ASCII.GetBytes(s + "\n"); to.Write(b, 0, b.Length); to.Flush(); } } }
                catch (IOException) { } catch (ObjectDisposedException) { }
            }) { IsBackground = true, Name = "pad" }.Start();
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        static Func<uint> front = delegate { uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); return pid; };
        static bool Front(Live r, uint pid) { try { return r.P.Id == pid; } catch (InvalidOperationException) { return false; } }
        public static bool Pad(string s) { bool any = false; uint pid = front(); lock (gate) foreach (Live r in live.Values) if (r.P != null && r.Pads && Front(r, pid)) { any = true; System.Threading.Interlocked.Exchange(ref r.Pad, s); r.Fresh.Set(); } return any; }
        public static void Stop(Game g) { Process p; lock (gate) { Live r; if (!live.TryGetValue(g.Dir, out r) || r.P == null) return; r.Stopped = true; p = r.P; } if (g.Far) { Tree(p); return; } try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }

        // Игра из Gradle запущена через несколько программ подряд: закрываем всю цепочку, которую начали сами.
        static void Tree(Process p)
        {
            int id; try { id = p.Id; } catch (InvalidOperationException) { return; } using (var k = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/PID " + id + " /T /F") { UseShellExecute = false, CreateNoWindow = true })) k.WaitForExit(10000);
        }

        // Телефон видит список игр внутри своего меню «Создание игр». Сами игры остаются на компьютере, а разговор с ИИ он открывает по kit и session.
        static readonly List<string> did = new List<string>();
        public static Dictionary<string, object> Phone(string act, Dictionary<string, object> q)
        {
            // icon {id, icon}: значок с телефона, PNG в base64, пустая строка убирает его.
            // kit в запросе занят маршрутом, поэтому помощник приходит в поле ai. n: метка просьбы, с той же меткой второй раз не выполняем.
            // make {name, ai, dim, text}: новая игра. ask {id, text}: просьба к уже созданной, в её же сессию. Ответ такой же, как у list.
            Func<string, string> of = k => { object o; return q.TryGetValue(k, out o) ? o as string ?? "" : ""; }; string note = "", mine = "";
            if (MapPhone.Can(act)) return MapPhone.Answer(act, q); // карта игры, «играть» и «закрыть»
            string once = of("n"); if (once.Length > 0 && (act == "make" || act == "ask")) lock (did) { if (did.Contains(once)) act = "list"; else { did.Add(once); if (did.Count > 200) did.RemoveAt(0); } }
            if (act == "make" || act == "ask")
            {
                Game g; string text = of("text").Trim(); if (text.Length > 20000) throw new InvalidOperationException("Просьба слишком длинная.");
                if (act == "make") { string n = of("name").Trim(); g = Create(n.Length > 60 ? n.Substring(0, 60) : n, of("ai") == "grok" ? "grok" : "claude", of("dim")); if (text.Length > 0) try { Ask(g, text); } catch (Exception ex) { note = "Игра создана, но просьба ИИ не ушла: " + ex.Message; } }
                else { string id = of("id"); g = All().FirstOrDefault(x => x.Id == id); if (g == null) throw new InvalidOperationException("Этой игры на компьютере уже нет."); Ask(g, text); }
                mine = g.Id;
            }
            else if (act == "aim") { string id = of("id"), sid = of("session"), kk = of("ai"); Game g = All().FirstOrDefault(x => x.Id == id); if (g == null) throw new InvalidOperationException("Этой игры на компьютере уже нет."); Kit k = Kit.All.FirstOrDefault(x => x.Key == kk); GrokSession s = k == null ? null : k.List().FirstOrDefault(x => x.Id == sid); if (s == null) throw new InvalidOperationException("Этой сессии больше нет."); Aim(g, kk, sid, s.Title); } // сессия для промтов и задач игры
            else if (act == "icon")
            {
                string id = of("id"), pic = of("icon"); Game g = All().FirstOrDefault(x => x.Id == id); if (g == null) throw new InvalidOperationException("Этой игры на компьютере уже нет."); GameMenus.Face(g, pic); mine = g.Id;
            }
            else if (act != "list") throw new InvalidOperationException("Эта версия NeoRing так не умеет.");
            return new Dictionary<string, object> { { "items", All().Select(g => { string at; bool busy, ask; State(g, out at, out busy, out ask); DateTime t; long ms = DateTime.TryParse(g.Made, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out t) ? Reminder.Ms(t) : 0; return new Dictionary<string, object> { { "id", g.Id }, { "name", g.Name }, { "kit", g.Kit }, { "dim", g.Far ? "" : g.Dim }, { "pad", GamePad.Phone(g) }, { "session", g.Session }, { "title", Title(g) }, { "made", ms }, { "runs", Runs(g) }, { "map", !g.Far }, { "busy", busy }, { "ask", ask }, { "icon", Icon(g) } }; }).ToList() }, { "lacks", Lacks() }, { "engine", Engine }, { "id", mine }, { "note", note } };
        }
        // Значок: нарисованный в NeoRing, а у готового проекта ещё и тот, что в нём уже есть.
        public static string Face(Game g) { string f = Path.Combine(g.Own, "assets", "icon.png"); if (File.Exists(f)) return f; if (g.Far) foreach (string d in new[] { "xxxhdpi", "xxhdpi", "xhdpi" }) foreach (string k in new[] { "drawable-", "mipmap-" }) { f = Path.Combine(g.Dir, "android", "res", k + d, "ic_launcher.png"); if (File.Exists(f)) return f; } return null; }
        static string Icon(Game g) { try { return GameMenus.Small(g); } catch (Exception) { return ""; } }
        public static void State(Game g, out string step, out bool busy, out bool ask)
        {
            step = ""; busy = ask = false; if (g.Session.Length == 0) return; string want, error, mode; g.With.Now(g.Session, out busy, out step, out want, out error, out mode); ask = !busy && (want ?? "").Length > 0; if (ask) step = want; else if (!busy) step = error ?? "";
        }

        const string Rules = @"# Игра на LibGDX

Это игра на Java 17 и LibGDX. 2D она или 3D, видно по `core/MyGame.java`. Её владелец не обязан разбираться в коде: отвечай по-русски, коротко и простыми словами.

- `core/`: вся игра. Здесь нельзя использовать классы для Windows (`backends.lwjgl3`, AWT, Swing): потом из этого же кода соберут версию для Android.
- `desktop/Main.java`: только запуск на компьютере, размер и название окна.
- `core/Options.java`: что включено в игре (физика, касание, камера, уровни, счёт, звуки, сохранение). Файл ведёт NeoRing, владелец переключает опции в окне. Не меняй его, а в коде проверяй эти флаги.
- `core/Kit.java`: счёт, жизни, уровни, звуки, сохранение и надписи. Его можно менять.
- `core/Eye.java` (только 3D): камера от третьего лица, от первого и свободная, клавиша C. Новые виды добавляй сюда.
- `core/Pad.java`: наш пульт с телефона (руль, педали, джойстик). Если `Pad.on`, бери движение оттуда. Кнопки пульта приходят обычными клавишами, их список в `assets/pad.json` ведёт NeoRing.
- `core/GameMenu.java`, `assets/menu.json`, `assets/menu/`, `assets/icon.png`: меню и значок. Их делает NeoRing, не меняй. Меню само показывается перед игрой и по Esc, поэтому Esc в игре не занимай. Если у меню есть своя кнопка, MyGame реализует `GameMenu.Actions`. Перед звуком проверяй `GameMenu.sound`.
- `core/GameSound.java`, `assets/sounds.json`: музыка игры, музыка меню и звуки объектов. Их ведёт NeoRing: владелец выбирает звуки в окне «Звуки игры». Не меняй их. Музыка играет сама. Звук объекта включай так: `kit.play(""id"")`, где id взят из списка objects.
" + GameFx.Rules + @"- `assets/`: картинки, звуки, уровни. Открывай их так: `Gdx.files.internal(""имя"")`.
- `.build/` и `game.json` не трогай, их ведёт NeoRing.

Правила:
- Классы без package. Главный класс игры `MyGame`, запуск `Main`.
- Только LibGDX и Box2D (для 2D). Bullet нет, в 3D столкновения считаются в самой игре. Библиотеки лежат в `../libgdx`. Gradle и другие библиотеки не добавляй. FreeType нет.
- Во встроенном шрифте BitmapFont нет русских букв. Пиши на экране цифрами, значками или по-английски, либо рисуй буквы сам.
- Управление и клавишами, и касанием. Размер мира не зависит от размера окна: используй Viewport.
- Освобождай ресурсы в dispose. Не меняй тела Box2D внутри обработчика столкновений.
- Собирает и запускает игру сам NeoRing по кнопке «Играть», ошибки он пришлёт сюда. Сам игру не запускай.
- Работай только в папке этой игры. Не добавляй сеть, рекламу и сбор данных, если об этом прямо не просили.
";
        const string Start1 = @"import com.badlogic.gdx.backends.lwjgl3.Lwjgl3Application;
import com.badlogic.gdx.backends.lwjgl3.Lwjgl3ApplicationConfiguration;

public class Main {
    public static void main(String[] args) {
        Lwjgl3ApplicationConfiguration c = new Lwjgl3ApplicationConfiguration();
        c.setBackBufferConfig(8, 8, 8, 8, 24, 0, 4); // точная глубина и сглаженные края
        c.setTitle(""NeoRing"");
        c.setWindowedMode(1120, 630);
        c.useVsync(true);
        c.setForegroundFPS(60);
        if (new java.io.File(""icon.png"").exists()) c.setWindowIcon(""icon.png"");
        Pad.listen(System.in); // пульт с телефона
        new Lwjgl3Application(new GameMenu(MyGame::new), c);
    }
}
";
    }

    class GamesWindow : NeoWindow
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } } static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x90));
        readonly TextBox name = new TextBox { Height = 34, MaxLength = 60 }, idea = Lines(74); readonly ComboBox who = new ComboBox { Width = 170, Height = 34, ToolTip = "Чья сессия будет у этой игры" }; readonly Button make = Btn("Создать игру", true);
        readonly TextBlock engine = new TextBlock { FontSize = 13, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 6) };
        readonly StackPanel mine = new StackPanel(); readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left });
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; readonly Dictionary<string, string> drafts = new Dictionary<string, string>(); string open, sign; bool closed; readonly HashSet<string> busy = new HashSet<string>(); // open: развёрнутая игра, busy: собирается или отправляет просьбу
        readonly ComboBox dim = new ComboBox { Width = 140, Height = 34, ToolTip = "С какой готовой сцены начать" }; readonly List<string> picked = GameStart.All; string view = "third";
        static ComboBox Views(string now, Action<string> set) { var c = new ComboBox { Width = 190, Height = 32, Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "С какого вида начинать. В игре его меняет клавиша C" }; foreach (string[] v in GameStart.Views) c.Items.Add(v[1]); c.SelectedIndex = Math.Max(0, Array.FindIndex(GameStart.Views, v => v[0] == now)); AutomationProperties.SetName(c, "Вид камеры"); c.SelectionChanged += delegate { if (c.SelectedIndex >= 0) set(GameStart.Views[c.SelectedIndex][0]); }; return c; }
        // В 3D вместо «Камера за игроком» выбирают вид.
        static WrapPanel Flags(List<string> now, bool solid, Action<string, bool> set) { var p = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; foreach (string[] o in GameStart.Options.Where(x => !solid || x[0] != "camera")) { string k = o[0]; var c = new CheckBox { Content = o[1], ToolTip = o[2], IsChecked = now.Contains(k), Margin = new Thickness(0, 0, 16, 8) }; c.Click += delegate { set(k, c.IsChecked == true); }; p.Children.Add(c); } return p; }
        static TextBox Lines(double h) { return new TextBox { Height = h, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 20000, Padding = new Thickness(8), VerticalContentAlignment = VerticalAlignment.Stretch, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; }
        static Button Btn(string s, bool main) { var b = new Button { Content = s, Height = 32, Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 0, 8, 6) }; if (main) { b.Foreground = Brushes.White; b.Background = Deep; } return b; }
        static TextBlock Text(string s, double size, Brush b, double top) { return new TextBlock { Text = s, FontSize = size, Foreground = b, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) }; }
        static Border Box(UIElement e) { return new Border { Background = Neon.Pane, CornerRadius = Round, Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 10), Child = e }; }

        public GamesWindow() : base("Настройки игр", true)
        {
            Width = 660; Height = 640; MinWidth = 460; MinHeight = 420; AutomationProperties.SetName(name, "Название игры"); AutomationProperties.SetName(idea, "Какой должна быть игра"); AutomationProperties.SetName(who, "Чья сессия");
            foreach (Kit k in new[] { NeoRing.Kit.Claude, NeoRing.Kit.Grok }) who.Items.Add(k.Title); who.SelectedIndex = Config.Ai == "grok" ? 1 : 0;
            var form = new StackPanel(); form.Children.Add(Text("Название", 13, Dim, 0)); name.Margin = new Thickness(0, 4, 0, 0); form.Children.Add(name); form.Children.Add(Text("Какой она должна быть? Можно не писать: получится пример, который потом меняют словами", 13, Dim, 10)); idea.Margin = new Thickness(0, 4, 0, 0); form.Children.Add(idea);
            foreach (string[] k in GameStart.Kinds) dim.Items.Add(k[1]); dim.SelectedIndex = 0; AutomationProperties.SetName(dim, "2D или 3D"); form.Children.Add(Text("Что в ней будет сразу. Потом это можно переключить", 13, Dim, 10)); var pick = new StackPanel(); Action flags = delegate { pick.Children.Clear(); bool solid = GameStart.Solid(GameStart.Kinds[Math.Max(0, dim.SelectedIndex)][0]); pick.Children.Add(Flags(picked, solid, delegate(string k, bool on) { picked.RemoveAll(x => x == k); if (on) picked.Add(k); })); if (solid) pick.Children.Add(Views(view, delegate(string v) { view = v; })); }; dim.SelectionChanged += delegate { flags(); }; flags(); form.Children.Add(pick);
            var foot = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; dim.Margin = new Thickness(0, 0, 8, 6); foot.Children.Add(dim); who.Margin = new Thickness(0, 0, 8, 6); foot.Children.Add(who); foot.Children.Add(make); var tie = Btn("Подключить готовый проект…", false); tie.ToolTip = "Проект LibGDX останется в своей папке"; tie.Click += delegate { Tie(); }; foot.Children.Add(tie); foot.Children.Add(engine); form.Children.Add(foot);
            var p = new StackPanel(); p.Children.Add(Box(form)); p.Children.Add(mine); var body = new DockPanel(); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status); body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p, Margin = new Thickness(0, 0, 0, 6) }); var hall = new Grid(); hall.Children.Add(new Border { CornerRadius = new CornerRadius(20), ClipToBounds = true, Margin = new Thickness(-12, -4, -12, -8), Child = new NeonFloor(.3) }); hall.Children.Add(body); Body = hall;
            make.Click += delegate { Make(); }; tick.Tick += delegate { if (IsVisible) Fill(false); }; tick.Start(); Closed += delegate { closed = true; tick.Stop(); }; IsVisibleChanged += delegate { if (IsVisible) { Say(Games.Lacks()); Fill(true); } }; Say(Games.Lacks()); Fill(true);
        }
        void Say(string s) { status.Text = s; status.Visibility = s.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
        class Holder : System.Windows.Forms.IWin32Window { public IntPtr Handle { get; set; } }
        void Tie()
        {
            using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Папка проекта LibGDX: та, внутри которой лежит gradlew.bat" })
            {
                if (d.ShowDialog(new Holder { Handle = new System.Windows.Interop.WindowInteropHelper(this).Handle }) != System.Windows.Forms.DialogResult.OK) return;
                Game g = null; try { g = Games.Link(d.SelectedPath, name.Text, who.SelectedIndex == 1 ? "grok" : "claude"); open = g.Dir; name.Clear(); } catch (Exception ex) { Say(ex.Message); } Fill(true);
                if (g != null) { string got = ""; Do(g, "Ищу сессию, которая работала в этой папке…", delegate { got = Games.Near(g); }, () => got.Length > 0 ? "Проект подключён. Промты и задачи пойдут в сессию «" + got + "»" : "Проект подключён, он остался в своей папке. Сессий в ней не нашлось, выберите свою кнопкой «Сессия»"); }
            }
        }
        void Apk(Game g) { string f = null; Do(g, "Собираю APK, это может занять несколько минут…", delegate { f = Games.Apk(g); }, () => { if (f == null) return "APK не собрался. Ошибку можно отдать ИИ"; try { Process.Start("explorer.exe", "/select,\"" + f + "\""); } catch (Exception) { } return "APK готов: " + f; }); }
        async void Make()
        {
            string n = name.Text, text = idea.Text.Trim(), kit = who.SelectedIndex == 1 ? "grok" : "claude", d3 = GameStart.Kinds[Math.Max(0, dim.SelectedIndex)][0], bad = "", v3; v3 = view; var opts = picked.ToList(); make.IsEnabled = false; Say("Создаю игру…"); Game g = null;
            try { await Task.Run(delegate { g = Games.Create(n, kit, d3, opts, v3); if (text.Length > 0) Games.Ask(g, text); }); } catch (Exception ex) { bad = ex.Message; }
            if (closed) return; make.IsEnabled = true; if (g != null) { open = g.Dir; name.Clear(); if (bad.Length == 0) idea.Clear(); else drafts[g.Dir] = text; }
            Say(bad.Length > 0 ? (g == null ? "Игра не создалась: " : "Игра создана, но просьба ИИ не ушла: ") + bad : text.Length > 0 ? g.With.Name + " делает игру. Уже сейчас можно нажать «Играть» и посмотреть пример" : "Готово, можно играть"); Fill(true); if (g != null && bad.Length == 0) App.ShowEngine(g);
        }
        // Долгое дело с одной игрой: её кнопки ждут, остальные работают.
        async void Do(Game g, string now, Action job, Func<string> after)
        {
            if (!busy.Add(g.Dir)) return; Say(now); Fill(true); string bad = null; try { await Task.Run(job); } catch (Exception ex) { bad = ex.Message; } busy.Remove(g.Dir); if (closed) return; Say(bad == null ? after() : bad); Fill(true);
        }
        void Play(Game g) { Do(g, "Собираю «" + g.Name + "»…", delegate { Games.Play(g, delegate { Dispatcher.BeginInvoke(new Action(delegate { if (!closed) Fill(true); })); }); }, () => Games.Bad(g).Length > 0 ? "Игра не собралась. Ошибку можно отдать ИИ" : g.Far ? "Gradle собирает и запускает игру, окно появится само" : "Игра запущена в своём окне"); }
        void Ask(Game g, string text, string draft) { Do(g, "Передаю " + g.With.Name + "…", delegate { Games.Ask(g, text); }, () => { if (draft != null) drafts.Remove(g.Dir); return g.With.Name + " работает над игрой. Когда закончит, нажмите «Играть»"; }); }

        public void Again() { Fill(true); } public void Pick(Game g) { open = g.Dir; Fill(true); Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { foreach (FrameworkElement e in mine.Children) if ((e.Tag as string) == g.Dir) e.BringIntoView(); })); }
        void Fill(bool force)
        {
            if (force) { string v = Games.Engine; engine.Text = v.Length > 0 ? "Движок: " + v : "Движок LibGDX не найден"; }
            List<Game> l; try { l = Games.All(); } catch (Exception ex) { Say("Список игр не прочитался: " + ex.Message); return; }
            var seen = l.Select(g => { string step; bool on, ask; Games.State(g, out step, out on, out ask); return new { G = g, Step = step ?? "", On = on, Ask = ask, Runs = Games.Runs(g), Bad = Games.Bad(g), Wait = busy.Contains(g.Dir) }; }).ToList();
            string now = open + "|" + string.Join("|", seen.Select(x => x.G.Dir + x.G.Name + x.G.Kit + x.G.Session + x.Step + x.On + x.Ask + x.Runs + x.Bad.Length + x.Wait)); if (!force && now == sign) return; sign = now;
            var was = Keyboard.FocusedElement as TextBox; int caret = was != null && was.Tag as string == open ? was.CaretIndex : -1; mine.Children.Clear(); if (l.Count == 0) { mine.Children.Add(Text("Здесь появятся ваши игры", 14, Dim, 4)); return; }
            foreach (var x in seen)
            {
                Game g = x.G; var p = new StackPanel(); var top = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand }; string say = x.Wait ? "минутку…" : x.Runs ? g.Far ? "собирается или запущена" : "игра запущена" : x.On ? g.With.Name + " работает" + (x.Step.Length > 0 ? ": " + x.Step : "") : x.Ask ? g.With.Name + " ждёт разрешения" : x.Bad.Length > 0 ? "есть ошибка" : g.With.Name;
                var play = Btn(x.Runs ? "Закрыть игру" : "Играть", !x.Runs); play.Margin = new Thickness(10, 0, 0, 0); play.IsEnabled = !x.Wait; play.Click += delegate { if (x.Runs) Games.Stop(g); else Play(g); }; AutomationProperties.SetName(play, (x.Runs ? "Закрыть игру " : "Играть: ") + g.Name); DockPanel.SetDock(play, Dock.Right); top.Children.Add(play);
                ImageSource pic = GameMenus.Picture(g); if (pic != null) { var im = new Image { Source = pic, Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0) }; DockPanel.SetDock(im, Dock.Left); top.Children.Add(im); }
                var t = new StackPanel(); t.Children.Add(new TextBlock { Text = g.Name, FontSize = 16, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }); t.Children.Add(new TextBlock { Text = say, FontSize = 12, Foreground = x.Bad.Length > 0 && !x.On && !x.Wait && !x.Runs ? Red : Dim, TextTrimming = TextTrimming.CharacterEllipsis }); top.Children.Add(t);
                top.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (play.IsMouseOver) return; e.Handled = true; open = open == g.Dir ? null : g.Dir; Fill(true); }; p.Children.Add(top);
                if (open == g.Dir)
                {
                    if (!g.Far) { var ed = Btn("Открыть редактор", true); ed.ToolTip = "Карта, игрок и наборы фигур"; ed.Margin = new Thickness(0, 12, 0, 0); ed.HorizontalAlignment = HorizontalAlignment.Left; ed.Click += delegate { App.ShowEngine(g); }; p.Children.Add(ed); }
                    if (x.Bad.Length > 0 && !x.Runs) { p.Children.Add(new TextBox { Text = x.Bad, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 12, Height = 110, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), Margin = new Thickness(0, 10, 0, 6), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); var fix = Btn("Исправить с " + g.With.Name, true); fix.HorizontalAlignment = HorizontalAlignment.Left; fix.IsEnabled = !x.Wait && !x.On; string bad = x.Bad; fix.Click += delegate { Ask(g, "Игра не работает, исправь. Ошибка:\n" + bad, null); }; p.Children.Add(fix); }
                    p.Children.Add(Text("Название", 13, Dim, 10)); var call = new TextBox { Height = 32, MaxLength = 60, Text = g.Name, Margin = new Thickness(0, 4, 0, 0) }; AutomationProperties.SetName(call, "Название игры"); Action keep = delegate { string was2 = g.Name; try { Games.Rename(g, call.Text); } catch (Exception ex) { Say(ex.Message); } if (g.Name != was2) Dispatcher.BeginInvoke(new Action(delegate { Fill(true); })); }; call.LostKeyboardFocus += delegate { keep(); }; call.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; keep(); } }; p.Children.Add(call); if (GameStart.Has(g) && GameStart.Solid(g.Dim)) { var see = Views(g.View, delegate(string v) { try { Games.Look(g, v); Say("Готово. Увидите при следующем запуске игры"); } catch (Exception ex) { Say(ex.Message); } }); see.Margin = new Thickness(0, 10, 0, 0); p.Children.Add(see); } if (GameStart.Has(g)) p.Children.Add(Flags(g.Opts, GameStart.Solid(g.Dim), delegate(string k, bool on) { try { Games.Turn(g, k, on); Say((on ? GameFx.Hint(g, k) : null) ?? "Готово. Увидите при следующем запуске игры"); } catch (Exception ex) { Say(ex.Message); } })); p.Children.Add(Text("Что изменить или добавить?", 13, Dim, 10)); var ask = Lines(70); ask.Margin = new Thickness(0, 4, 0, 8); ask.Tag = g.Dir; AutomationProperties.SetName(ask, "Просьба об игре " + g.Name); string d; if (drafts.TryGetValue(g.Dir, out d)) ask.Text = d; ask.TextChanged += delegate { drafts[g.Dir] = ask.Text; }; p.Children.Add(ask); if (caret >= 0) { ask.Loaded += delegate { ask.Focus(); ask.CaretIndex = Math.Min(caret, ask.Text.Length); }; }
                    string aimed = Games.Title(g); if (aimed.Length > 0) p.Children.Add(Text("Сессия: " + g.With.Name + ", «" + aimed + "»", 13, Dim, 0));
                    var row = new WrapPanel(); var send = Btn("Передать " + g.With.Name, true); send.IsEnabled = !x.Wait; send.Click += delegate { Ask(g, ask.Text, ask.Text); }; row.Children.Add(send); var talk = Btn("Открыть сессию", false); talk.IsEnabled = g.Session.Length > 0; talk.Click += delegate { App.OpenSession(g.With, null, g.Session); }; row.Children.Add(talk); var to = Btn("Сессия", false); to.ToolTip = "Куда уходят промты и задачи этой игры"; to.Click += delegate { try { var w = new HandoffWindow(new List<Card>(), Games.Key(g)) { Owner = this }; w.ShowDialog(); if (w.Done != null) Say(w.Done); } catch (Exception ex) { Say(ex.Message); } Fill(true); }; row.Children.Add(to);
                    var face = Btn("Иконка", false); face.Click += delegate { App.ShowGameIcon(g); }; row.Children.Add(face); if (!g.Far) { var menu = Btn("Меню", false); menu.Click += delegate { App.ShowGameMenu(g); }; row.Children.Add(menu); }
                    var tones = Btn("Озвучка", false); tones.ToolTip = "Голоса персонажей и эффекты"; tones.Click += delegate { App.ShowGameSpeech(g); }; row.Children.Add(tones); if (GameStart.Has(g)) { var songs = Btn("Звуки", false); songs.ToolTip = "Музыка игры, музыка меню и звуки объектов"; songs.Click += delegate { App.ShowGameSounds(g); }; row.Children.Add(songs); } var pads = Btn("Пульт", false); pads.Click += delegate { App.ShowGamePad(g); }; row.Children.Add(pads);
                    if (Games.CanApk(g)) { var apk = Btn("Собрать APK", false); apk.IsEnabled = !x.Wait && !x.Runs; apk.Click += delegate { Apk(g); }; row.Children.Add(apk); }
                    var dir = Btn("Папка", false); dir.Click += delegate { try { Actions.Start(g.Dir, ""); } catch (Exception ex) { Say(ex.Message); } }; row.Children.Add(dir); var del = Btn(g.Far ? "Убрать из списка" : "Удалить", false); del.IsEnabled = !x.Wait && !x.Runs && !x.On; del.Click += delegate { if (g.Far) { Do(g, "Убираю…", delegate { Games.Delete(g); }, () => "Проект убран из списка, его папка осталась на месте"); return; } if (!Confirm(this, "Убрать игру «" + g.Name + "» в корзину? Сессия " + g.With.Name + " останется.", "Убрать")) return; Do(g, "Убираю…", delegate { Games.Delete(g); }, () => "Игра в корзине"); }; row.Children.Add(del); p.Children.Add(row);
                }
                var box = Box(p); box.Tag = g.Dir; mine.Children.Add(box);
            }
        }
    }
}
