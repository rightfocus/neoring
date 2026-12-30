// «Генерация звуков»: голоса, фразы и игровые эффекты.
// Голос: папка в Документы\NeoRing\Voices (voice.json и значок). Нейросеть: папка в Документы\NeoRing\Engines (engine.json и скрипт), её скрипт меняют сами или промтом. Правила скрипта в README.md рядом с ним.
// Эффекты NeoRing синтезирует сам. Готовое: Документы\NeoRing\Sounds или assets\voice и assets\sound игры.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace NeoRing
{
    class Voiced { public string File = "", Who = "", Voice = "", Text = ""; } // строка списка: что лежит рядом с файлом
    class VoiceMan
    {
        public string Name = "", About = "", Gender = "", Style = "", Engine = "", Lang = "Russian"; [ScriptIgnore] public string Dir = "";
        [ScriptIgnore] public Game Toy { get { return new Game { Dir = Dir, Name = Name, Voice = true }; } } // значок рисуют и хранят так же, как у игры
    }
    // Нейросеть: чем запускать (Exe), с чем (Args, {dir} это её папка) и какая сессия ИИ меняет её скрипт.
    class VoiceEngine { public string Name = "", Exe = "", Args = "", Kit = "", Session = ""; [ScriptIgnore] public string Dir = ""; [ScriptIgnore] public string Id { get { return Path.GetFileName(Dir); } } }

    static class Speech
    {
        static readonly string Docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NeoRing"); public static string Voices = Path.Combine(Docs, "Voices"), Engines = Path.Combine(Docs, "Engines"), Sounds = Path.Combine(Docs, "Sounds"); static readonly UTF8Encoding utf = new UTF8Encoding(false); static readonly object gate = new object();
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static void Write(string f, string s) { Directory.CreateDirectory(Path.GetDirectoryName(f)); string tmp = f + ".tmp"; File.WriteAllText(tmp, s, utf); if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f); }
        static List<T> Folders<T>(string root, string card, Action<T, string> put) where T : class { var l = new List<T>(); if (Directory.Exists(root)) foreach (string d in Directory.GetDirectories(root)) try { string f = Path.Combine(d, card); if (!File.Exists(f)) continue; T x = Json.Deserialize<T>(File.ReadAllText(f, Encoding.UTF8)); if (x == null) continue; put(x, d); l.Add(x); } catch (Exception) { } return l; }
        public static readonly string[][] Langs = { new[] { "Russian", "Русский" }, new[] { "English", "Английский" }, new[] { "German", "Немецкий" }, new[] { "French", "Французский" }, new[] { "Spanish", "Испанский" }, new[] { "Italian", "Итальянский" }, new[] { "Portuguese", "Португальский" }, new[] { "Japanese", "Японский" }, new[] { "Korean", "Корейский" }, new[] { "Chinese", "Китайский" } };
        // Ключ, как видит человек, и как сказать это нейросети.
        public static readonly string[][] Genders = { new[] { "", "Пол не важен", "" }, new[] { "male", "Мужской", "Male voice." }, new[] { "female", "Женский", "Female voice." }, new[] { "child", "Детский", "Child voice, high and light." } };
        public static readonly string[][] Styles = { new[] { "", "Обычный", "" }, new[] { "robot", "Роботизированный", "Robot, flat metallic monotone, even rhythm, no emotions." }, new[] { "scared", "Напуганный", "Terrified, trembling, out of breath, voice cracking with fear." }, new[] { "happy", "Радостный", "Joyful, excited, smiling." }, new[] { "angry", "Злой", "Furious, harsh and loud." }, new[] { "sad", "Грустный", "Sad, quiet, close to tears." }, new[] { "whisper", "Шёпот", "Whispering, very quiet and close." }, new[] { "shout", "Крик", "Shouting loudly, urgent." }, new[] { "tired", "Уставший", "Exhausted, slow, sighing." } };

        // ---- голоса ----
        static readonly string[][] Ready = { new[] { "Совёнок", "Маленький весёлый совёнок, высокий мягкий голос, дружелюбно и радостно", "child", "happy" }, new[] { "Робот", "Робот, низкий металлический голос, медленно", "male", "robot" }, new[] { "Герой", "Около тридцати лет, уверенный тёплый голос, бодро", "male", "" }, new[] { "Героиня", "Молодая, звонкий смелый голос, энергично", "female", "" }, new[] { "Злодей", "Очень низкий хриплый голос, медленно и угрожающе", "male", "" } };
        public static List<VoiceMan> Men()
        {
            if (!Directory.Exists(Voices)) foreach (string[] r in Ready) Keep(new VoiceMan { Name = r[0], About = r[1], Gender = r[2], Style = r[3] }); return Folders<VoiceMan>(Voices, "voice.json", (m, d) => { m.Dir = d; m.Name = m.Name ?? ""; m.About = m.About ?? ""; m.Gender = m.Gender ?? ""; m.Style = m.Style ?? ""; m.Engine = m.Engine ?? ""; }).OrderBy(m => Directory.GetCreationTimeUtc(m.Dir)).ThenBy(m => m.Name).ToList();
        }
        public static void Keep(VoiceMan m) { if (m.Dir.Length == 0) { Directory.CreateDirectory(Voices); m.Dir = GrokBuild.Project(m.Name, Voices); } Write(Path.Combine(m.Dir, "voice.json"), Json.Serialize(m)); }
        static string Tell(string[][] l, string key) { string[] r = l.FirstOrDefault(x => x[0] == key); return r == null ? "" : r[2]; }
        public static string Whole(VoiceMan m) { return string.Join(" ", new[] { m.About.Trim().TrimEnd('.') + (m.About.Trim().Length > 0 ? "." : ""), Tell(Genders, m.Gender), Tell(Styles, m.Style) }.Where(s => s.Length > 0)); }
        // Изменить голос словами. Ответ ИИ: новое описание, пол и стиль. Работает в фоне.
        public static VoiceMan Shape(VoiceMan m, string wish, string who)
        {
            const string rules = "Ты настраиваешь голос персонажа для нейросети, которая озвучивает текст по описанию голоса. Ответь одним объектом JSON без пояснений: {\"about\":\"описание голоса по-русски, до 400 знаков: возраст, высота, тембр, темп, характер\",\"gender\":\"male|female|child или пусто\",\"style\":\"одно из: пусто, robot, scared, happy, angry, sad, whisper, shout, tired\"}. Меняй только то, о чём просят. Голоса настоящих людей не копируй: опиши похожий характер своими словами.";
            var r = Ai.Ask("Голос сейчас: " + Json.Serialize(new { name = m.Name, about = m.About, gender = m.Gender, style = m.Style }) + "\nПросьба: " + wish, p => { }, rules, null, who); if (!r.Ok) throw new InvalidOperationException(r.NeedLogin ? "Нужно войти в аккаунт " + Ai.NameOf(who) : r.Text); int a = r.Text.IndexOf('{'), b = r.Text.LastIndexOf('}'); Dictionary<string, object> d = null; if (a >= 0 && b > a) try { d = Json.Deserialize<Dictionary<string, object>>(r.Text.Substring(a, b - a + 1)); } catch (ArgumentException) { } catch (InvalidOperationException) { }
            if (d == null) throw new InvalidOperationException("ИИ ответил непонятно, попробуйте ещё раз."); object v; Func<string, string, string> of = (k, old) => d.TryGetValue(k, out v) && v is string ? (string)v : old; string g = of("gender", m.Gender), s = of("style", m.Style), about = of("about", m.About).Trim();
            return new VoiceMan { Dir = m.Dir, Name = m.Name, Engine = m.Engine, Lang = m.Lang, About = about.Length == 0 ? m.About : about.Length > 1000 ? about.Substring(0, 1000) : about, Gender = Genders.Any(x => x[0] == g) ? g : m.Gender, Style = Styles.Any(x => x[0] == s) ? s : m.Style };
        }

        // ---- нейросети ---- Первая всегда есть: голос самой Windows. Он простой, зато сразу работает и служит образцом для новых.
        public static List<VoiceEngine> Nets()
        {
            if (!Directory.Exists(Engines)) Net("Голос Windows", "powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"{dir}\\speak.ps1\"", "speak.ps1", Simple); return Folders<VoiceEngine>(Engines, "engine.json", (e, d) => { e.Dir = d; e.Name = string.IsNullOrEmpty(e.Name) ? Path.GetFileName(d) : e.Name; e.Exe = e.Exe ?? ""; e.Args = e.Args ?? ""; e.Session = e.Session ?? ""; e.Kit = e.Kit ?? ""; }).OrderByDescending(e => Directory.GetCreationTimeUtc(e.Dir)).ToList();
        }
        public static VoiceEngine Of(VoiceMan m) { var l = Nets(); return l.FirstOrDefault(e => e.Id == m.Engine) ?? l.FirstOrDefault(); }
        static VoiceEngine Net(string name, string exe, string args, string file, string code)
        {
            Directory.CreateDirectory(Engines); var e = new VoiceEngine { Name = name, Exe = exe, Args = args, Dir = GrokBuild.Project(name, Engines) }; Directory.CreateDirectory(e.Dir); File.WriteAllText(Path.Combine(e.Dir, file), code, file.EndsWith(".ps1") ? new UTF8Encoding(true) : utf); foreach (string f in new[] { "README.md", "AGENTS.md", "CLAUDE.md" }) File.WriteAllText(Path.Combine(e.Dir, f), Rules, utf); Save(e); return e;
        }
        static void Save(VoiceEngine e) { Write(Path.Combine(e.Dir, "engine.json"), Json.Serialize(e)); }
        public static bool Fits(string d) { return !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "venv", "Scripts", "python.exe")) && File.Exists(Path.Combine(d, "model", "config.json")) && Directory.Exists(Path.Combine(d, "venv", "Lib", "site-packages", "qwen_tts")); }
        // Qwen3-TTS, которая уже стоит на компьютере. Её папку не меняем.
        public static VoiceEngine Qwen(string dir) { if (!Fits(dir)) throw new InvalidOperationException("Здесь нет Qwen3-TTS. Нужна папка, внутри которой лежат venv с qwen_tts и model."); return Net("Qwen3-TTS", Path.Combine(dir, "venv", "Scripts", "python.exe"), "-u \"{dir}\\speak.py\" \"" + Path.Combine(dir, "model") + "\"", "speak.py", Code); }
        // Ищем её на дисках сами: папка, внутри которой лежат venv с qwen_tts и model. Только чтение, не дольше полуминуты, системные папки не трогаем.
        public static Func<IEnumerable<string>> Roots = () => DriveInfo.GetDrives().Where(d => { try { return d.DriveType == DriveType.Fixed && d.IsReady; } catch (Exception) { return false; } }).Select(d => d.RootDirectory.FullName);
        static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "AppData", "node_modules", "site-packages", "Recovery", "PerfLogs", "steamapps", "WindowsApps" };
        public static string Seek()
        {
            var t = Stopwatch.StartNew(); var q = new Queue<KeyValuePair<string, int>>(); foreach (string r in Roots()) q.Enqueue(new KeyValuePair<string, int>(r, 0));
            while (q.Count > 0 && t.ElapsedMilliseconds < 30000)
            {
                var x = q.Dequeue(); DirectoryInfo[] l; try { if (Fits(x.Key)) return x.Key; if (x.Value >= 7) continue; l = new DirectoryInfo(x.Key).GetDirectories(); } catch (Exception) { continue; }
                foreach (DirectoryInfo d in l) if (!Skip.Contains(d.Name) && d.Name[0] != '.' && d.Name[0] != '$' && (d.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) == 0) q.Enqueue(new KeyValuePair<string, int>(d.FullName, x.Value + 1));
            }
            return null;
        }
        static bool Plain(VoiceEngine e) { return e.Name == "Голос Windows" && e.Kit.Length == 0; }
        // Живая ли подключённая: её папку могли перенести.
        public static bool HasQwen() { return Nets().Any(e => e.Name == "Qwen3-TTS" && File.Exists(e.Exe)); }
        // Подключить и отдать ей голоса, которые говорили простым голосом Windows. Ответ: сколько голосов перешло.
        public static int Join(string dir)
        {
            var old = Nets().Where(e => Plain(e) || e.Name == "Qwen3-TTS" && !File.Exists(e.Exe)).Select(e => e.Id).ToList(); var all = Nets().Select(e => e.Id).ToList(); var men = Men(); VoiceEngine q = Qwen(dir); int n = 0;
            foreach (VoiceMan m in men) if (old.Contains(m.Engine) || !all.Contains(m.Engine)) { m.Engine = q.Id; Keep(m); n++; } return n;
        }
        // Новая нейросеть начинается с работающего образца, дальше её пишет ИИ в своей сессии.
        public static VoiceEngine Fresh(string name, string wish, string kit) { VoiceEngine e = Net(name, "powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"{dir}\\speak.ps1\"", "speak.ps1", Simple); e.Kit = kit; Save(e); Teach(e, wish); return e; }
        public static void Teach(VoiceEngine e, string wish)
        {
            Kit k = Kit.All.FirstOrDefault(x => x.Key == e.Kit) ?? (Config.Ai == "grok" ? Kit.Grok : Kit.Claude); wish = wish.Trim(); if (wish.Length == 0) throw new InvalidOperationException("Напишите, что сделать."); if (e.Session.Length > 0 && k.List().Any(s => s.Id == e.Session)) { var got = Hand.Auto(k.Key, e.Session, true, wish, "edit"); if (!got.Ok) throw new InvalidOperationException("Не передалось: " + got.Why); return; }
            if (Ai.Exe(k.Key) == null) throw new InvalidOperationException(k.Title + " на этом компьютере не установлен."); e.Kit = k.Key; e.Session = k.New(e.Dir, "Генератор голоса «" + e.Name + "». Прочитай README.md в этой папке и сделай: " + wish, "edit", "", ""); Save(e);
        }

        // ---- работа нейросети ---- У каждой своя программа, просьбы стоят в очереди.
        class Wish { public Action<string> Step; public Action<string> End; public string File; public bool Robot; }
        class Live { public Process P; public readonly Dictionary<string, Wish> Wishes = new Dictionary<string, Wish>(); public readonly StringBuilder Tail = new StringBuilder(); }
        static readonly Dictionary<string, Live> live = new Dictionary<string, Live>();
        // step: что сейчас происходит, end: пусто или ошибка. Приходят из фонового потока.
        public static void Say(VoiceMan m, string text, int seed, string file, Action<string> step, Action<string> end)
        {
            VoiceEngine e = Of(m); if (e == null) throw new InvalidOperationException("Сначала подключите нейросеть."); string id = Guid.NewGuid().ToString("N");
            lock (gate)
            {
                Live r; if (!live.TryGetValue(e.Id, out r)) live[e.Id] = r = Start(e); r.Wishes[id] = new Wish { Step = step, End = end, File = file, Robot = m.Style == "robot" };
                byte[] b = utf.GetBytes(Json.Serialize(new { id = id, text = text, voice = Whole(m), about = m.About, gender = m.Gender, style = m.Style, lang = m.Lang, seed = seed, file = file.Replace('\\', '/') }) + "\n"); try { r.P.StandardInput.BaseStream.Write(b, 0, b.Length); r.P.StandardInput.BaseStream.Flush(); } catch (IOException) { r.Wishes.Remove(id); throw new InvalidOperationException("Нейросеть не отвечает, попробуйте ещё раз."); }
            }
        }
        static Live Start(VoiceEngine e)
        {
            var i = new ProcessStartInfo(e.Exe.Replace("{dir}", e.Dir), e.Args.Replace("{dir}", e.Dir)) { WorkingDirectory = e.Dir, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = utf, StandardErrorEncoding = utf };
            i.EnvironmentVariables["PYTHONUTF8"] = "1"; i.EnvironmentVariables["PYTHONDONTWRITEBYTECODE"] = "1"; var x = new Process { StartInfo = i, EnableRaisingEvents = true }; var r = new Live { P = x }; string key = e.Id;
            x.OutputDataReceived += (s, a) => { if (a.Data != null) Hear(r, a.Data); }; x.ErrorDataReceived += (s, a) => { if (a.Data != null) lock (gate) { r.Tail.AppendLine(a.Data); if (r.Tail.Length > 6000) r.Tail.Remove(0, 2000); } };
            x.Exited += delegate { x.WaitForExit(); string last; lock (gate) { Live now; if (live.TryGetValue(key, out now) && now == r) live.Remove(key); last = r.Tail.ToString().Split('\n').Select(s => s.Trim()).LastOrDefault(s => s.Length > 0) ?? ""; } foreach (Wish w in Take(r)) w.End("Нейросеть закрылась. " + last); };
            try { x.Start(); } catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException("Нейросеть «" + e.Name + "» не запустилась: не нашёлся файл " + i.FileName); } try { x.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { } x.BeginOutputReadLine(); x.BeginErrorReadLine(); return r;
        }
        static List<Wish> Take(Live r) { lock (gate) { var l = r.Wishes.Values.ToList(); r.Wishes.Clear(); return l; } }
        static void Hear(Live r, string line)
        {
            Dictionary<string, object> d; try { d = Json.Deserialize<Dictionary<string, object>>(line); } catch (Exception) { return; } if (d == null || !d.ContainsKey("state")) return; string state = d["state"] as string, id = (d.ContainsKey("id") ? d["id"] as string : "") ?? "", bad = d.ContainsKey("error") ? d["error"] as string : "";
            if (state == "done" || state == "bad") { Wish w; lock (gate) { if (!r.Wishes.TryGetValue(id, out w)) return; r.Wishes.Remove(id); } if (state == "done") try { if (!File.Exists(w.File) || new FileInfo(w.File).Length < 100) bad = "файл со звуком не появился"; else { bad = ""; if (w.Robot) Metal(w.File); } } catch (Exception ex) { bad = ex.Message; } else if (string.IsNullOrEmpty(bad)) bad = "нейросеть не объяснила почему"; w.End(bad); return; }
            if (state == "dead") { foreach (Wish w in Take(r)) w.End("Нейросеть не запустилась: " + bad); return; }
            List<Wish> all; lock (gate) all = state == "work" ? r.Wishes.Where(x => x.Key == id).Select(x => x.Value).ToList() : r.Wishes.Values.ToList(); foreach (Wish w in all) w.Step(state == "work" ? "Озвучиваю…" : "Нейросеть загружается…");
        }
        public static void Stop() { List<Live> l; lock (gate) { l = live.Values.ToList(); live.Clear(); } foreach (Live r in l) { var w = Take(r); try { if (!r.P.HasExited) r.P.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } foreach (Wish x in w) x.End("Остановлено"); } }
        // Металл поверх голоса: короткое эхо и дрожание 50 раз в секунду. Работает с любой нейросетью, если она дала обычный WAV.
        static void Metal(string f)
        {
            byte[] b = File.ReadAllBytes(f); if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF") return; int at = 12, rate = 0, from = 0, size = 0; bool plain = false; while (at + 8 <= b.Length) { string id = Encoding.ASCII.GetString(b, at, 4); int n = BitConverter.ToInt32(b, at + 4); if (n < 0) return; if (id == "fmt ") { plain = BitConverter.ToInt16(b, at + 8) == 1 && BitConverter.ToInt16(b, at + 10) == 1 && BitConverter.ToInt16(b, at + 22) == 16; rate = BitConverter.ToInt32(b, at + 12); } if (id == "data") { from = at + 8; size = Math.Min(n, b.Length - from); break; } at += 8 + n + (n & 1); } if (!plain || size < 4) return;
            int c = size / 2, lag = Math.Max(1, rate / 120); var x = new double[c]; double top = 1; for (int i = 0; i < c; i++) { double v = BitConverter.ToInt16(b, from + i * 2); x[i] = v * (.55 + .45 * Math.Sin(2 * Math.PI * 50 * i / rate)) + (i >= lag ? x[i - lag] * .55 : 0); top = Math.Max(top, Math.Abs(x[i])); } for (int i = 0; i < c; i++) { short s = (short)(x[i] / top * 30000); b[from + i * 2] = (byte)s; b[from + i * 2 + 1] = (byte)(s >> 8); } File.WriteAllBytes(f, b);
        }

        // ---- список готового ---- voices.json рядом с файлами: по нему и ИИ игры понимает, кто что говорит.
        public static string Folder(Game g, bool voice) { return g != null ? Path.Combine(g.Dir, "assets", voice ? "voice" : "sound") : Path.Combine(Sounds, voice ? "voice" : "sound"); }
        static string ListOf(string dir) { return Path.Combine(dir, "voices.json"); }
        public static List<Voiced> Load(string dir) { try { if (File.Exists(ListOf(dir))) return (new JavaScriptSerializer().Deserialize<List<Voiced>>(File.ReadAllText(ListOf(dir), Encoding.UTF8)) ?? new List<Voiced>()).Where(v => v != null && !string.IsNullOrEmpty(v.File) && File.Exists(Path.Combine(dir, v.File))).ToList(); } catch (Exception) { } return new List<Voiced>(); }
        public static void Keep(string dir, List<Voiced> l) { File.WriteAllText(ListOf(dir), new JavaScriptSerializer().Serialize(l), utf); }
        // Копия готового звука в игру, вместе со строкой о том, кто что говорит.
        public static string Give(string file, Voiced v, Game g) { string d = Folder(g, v != null); Directory.CreateDirectory(d); string n = Name(d, v != null ? v.Who : Regex.Replace(Path.GetFileNameWithoutExtension(file), @"_\d+$", "")); File.Copy(file, Path.Combine(d, n)); if (v != null) { var l = Load(d); l.Add(new Voiced { File = n, Who = v.Who, Voice = v.Voice, Text = v.Text }); Keep(d, l); } return n; }
        // Имя файла латиницей: так его без сюрпризов откроет и игра на телефоне.
        public static string Name(string dir, string who)
        {
            const string from = "абвгдеёзийклмнопрстуфхыэ", to = "abvgdeeziiklmnoprstufhye"; var more = new Dictionary<char, string> { { 'ж', "zh" }, { 'ц', "ts" }, { 'ч', "ch" }, { 'ш', "sh" }, { 'щ', "sch" }, { 'ъ', "" }, { 'ь', "" }, { 'ю', "yu" }, { 'я', "ya" } }; var b = new StringBuilder(); foreach (char c in (who ?? "").ToLowerInvariant()) { int i = from.IndexOf(c); b.Append(i >= 0 ? to[i].ToString() : more.ContainsKey(c) ? more[c] : c < 128 && char.IsLetterOrDigit(c) ? c.ToString() : "_"); }
            string n = Regex.Replace(b.ToString(), "_+", "_").Trim('_'); if (n.Length == 0) n = "sound"; if (n.Length > 24) n = n.Substring(0, 24); for (int i = 1; ; i++) if (!File.Exists(Path.Combine(dir, n + "_" + i + ".wav"))) return n + "_" + i + ".wav";
        }

        // ---- эффекты ---- Простой синтез: тон, шум и затухание, каждый раз чуть другой.
        public static readonly string[][] Effects = { new[] { "jump", "Прыжок" }, new[] { "coin", "Монета" }, new[] { "hit", "Удар" }, new[] { "boom", "Взрыв" }, new[] { "laser", "Лазер" }, new[] { "power", "Усиление" }, new[] { "step", "Шаг" }, new[] { "click", "Кнопка" }, new[] { "win", "Победа" }, new[] { "lose", "Проигрыш" }, new[] { "wind", "Ветер" }, new[] { "engine", "Мотор" } };
        public static void Effect(string kind, string file, int seed)
        {
            const int rate = 44100; var r = new Random(seed); double k = Math.Pow(2, (r.NextDouble() - .5) * .8), low = 0, ph = 0, len = .2; Func<double, double> tone = t => 440, vol = null; double noise = 0, cut = .5, square = 0; double[] notes = null;
            switch (kind)
            {
                case "jump": len = .22; tone = t => 260 + 2400 * t; square = .3; break;
                case "coin": len = .32; tone = t => t < .07 ? 988 : 1319; square = .4; break;
                case "hit": len = .25; tone = t => 200 * Math.Exp(-t * 9) + 50; noise = .6; cut = .35; break;
                case "boom": len = 1.4; tone = t => 70 * Math.Exp(-t * 2) + 26; noise = .8; cut = .06; vol = t => Math.Exp(-t * 3.2); break;
                case "laser": len = .3; tone = t => 2200 * Math.Exp(-t * 9) + 180; square = .6; break;
                case "power": len = .7; tone = t => 330 * Math.Pow(2, Math.Floor(t / .07) * 3 / 12); square = .4; break;
                case "step": len = .1; tone = t => 90; noise = .8; cut = .12; break;
                case "click": len = .05; tone = t => 900; square = .2; break;
                case "win": notes = new[] { 523.25, 659.25, 783.99, 1046.5 }; len = .9; square = .3; break;
                case "lose": notes = new[] { 392, 349.23, 311.13, 261.63 }; len = 1.1; square = .3; break;
                case "wind": len = 3; noise = 1; cut = .03; vol = t => Math.Sin(Math.PI * t / 3) * (.7 + .3 * Math.Sin(t * 5 * k)); break;
                case "engine": len = 2; tone = t => 55 + 6 * Math.Sin(2 * Math.PI * t); square = .8; noise = .15; cut = .1; vol = t => 1; break;
                default: throw new ArgumentException(kind);
            }
            int n = (int)(rate * len); var x = new double[n]; double top = 1e-6; for (int i = 0; i < n; i++)
            {
                double t = (double)i / rate, f = notes != null ? notes[Math.Min(3, (int)(t / len * 4 * 1.25))] : tone(t); ph += 2 * Math.PI * f * (kind == "engine" ? 1 : k) / rate; double s = Math.Sin(ph); s = s * (1 - square) + Math.Tanh(s * 6) * square; low += (r.NextDouble() * 2 - 1 - low) * cut;
                double v = s * (1 - noise) * (noise > 0 ? 1.6 : 1) + low / Math.Sqrt(cut) * noise, e = vol != null ? vol(t) : 1 - t / len; x[i] = v * e * Math.Min(1, Math.Min(t * 400, (len - t) * 200)); top = Math.Max(top, Math.Abs(x[i]));
            }
            string tmp = file + ".part"; using (var w = new BinaryWriter(File.Create(tmp))) { w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2); foreach (double v in x) w.Write((short)(v / top * 26000)); } if (File.Exists(file)) File.Delete(file); File.Move(tmp, file);
        }
        const string Rules = @"# Генератор голоса для NeoRing

NeoRing запускает программу из `engine.json` (`Exe` и `Args`, `{dir}` это эта папка) и держит её открытой, пока есть работа. Владелец не обязан разбираться в коде: отвечай по-русски, коротко и простыми словами.

Просьбы приходят в обычный ввод, одна строка UTF-8 это один JSON:
`{""id"",""text"",""voice"",""about"",""gender"",""style"",""lang"",""seed"",""file""}`
- `text`: что сказать. `voice`: полное описание голоса словами, вместе с полом и стилем.
- `about`, `gender` (male, female, child или пусто), `style` (robot, scared, happy, angry, sad, whisper, shout, tired или пусто): то же по частям, если нейросеть не понимает описаний.
- `lang`: Russian, English, German и так далее. `seed`: число, другое число даёт другое исполнение. `file`: куда записать WAV, 16 бит, моно.

Ответы пиши в обычный вывод, тоже по одному JSON в строке:
- `{""state"":""load""}` пока загружается, `{""state"":""ready""}` когда готова;
- `{""state"":""work"",""id""}` когда взялась за просьбу, `{""state"":""done"",""id""}` когда файл записан целиком;
- `{""state"":""bad"",""id"",""error""}` если не вышло, `{""state"":""dead"",""error""}` если работать не может совсем. Ошибки пиши по-русски и понятно.

Правила:
- Ввод закрылся: сразу выйти. Без дела 10 минут: выйти, чтобы отдать память.
- В обычный вывод ничего, кроме этих строк. Сообщения библиотек отправляй в поток ошибок.
- Python на Windows: читай ввод через копию (`os.dup(0)`), а сам ввод замени на `os.devnull` до загрузки библиотек, иначе загрузка зависнет.
- Прежде чем что-то скачать или установить, спроси владельца: что это, откуда и сколько весит. Ставь только в эту папку. Тексты и звуки не отправляй в сеть, если владелец прямо не попросил.
- Скрипт и `engine.json` можно менять. В `engine.json` поля `Kit` и `Session` ведёт NeoRing.
";
        const string Simple = @"# Голос самой Windows. Простой образец: так выглядит любой генератор голоса для NeoRing.
$ErrorActionPreference = 'Stop'; $utf = New-Object Text.UTF8Encoding($false)
$in = New-Object IO.StreamReader([Console]::OpenStandardInput(), $utf); $out = New-Object IO.StreamWriter([Console]::OpenStandardOutput(), $utf); $out.AutoFlush = $true
function Say($h) { $out.WriteLine((ConvertTo-Json $h -Compress)) }
Say @{state = 'load'}
try { Add-Type -AssemblyName System.Speech } catch { Say @{state = 'dead'; error = 'В этой Windows нет голосов'}; exit }
Say @{state = 'ready'}
$two = @{Russian = 'ru'; English = 'en'; German = 'de'; French = 'fr'; Spanish = 'es'; Italian = 'it'; Portuguese = 'pt'; Japanese = 'ja'; Korean = 'ko'; Chinese = 'zh'}
while ($true) {
    $task = $in.ReadLineAsync(); if (-not $task.Wait(600000)) { exit }; $line = $task.Result; if ($null -eq $line) { exit }; if (-not $line.Trim()) { continue }
    $q = ConvertFrom-Json $line; Say @{state = 'work'; id = $q.id}; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer
    try {
        $all = @($s.GetInstalledVoices() | ? { $_.Enabled -and $_.VoiceInfo.Culture.TwoLetterISOLanguageName -eq $two[$q.lang] } | % { $_.VoiceInfo })
        if ($all.Count -eq 0) { throw 'В Windows не установлен голос для этого языка. Выберите другую нейросеть или добавьте голос в параметрах Windows' }
        $v = @($all | ? { ""$($_.Gender)"" -eq $q.gender }); if ($v.Count -eq 0) { $v = $all }; $s.SelectVoice($v[0].Name)
        $rate = @{scared = '+35%'; happy = '+12%'; angry = '+15%'; sad = '-20%'; tired = '-30%'; robot = '-10%'; shout = '+10%'}[$q.style]; $high = @{scared = '+25%'; happy = '+12%'; sad = '-10%'; tired = '-12%'; robot = '-15%'}[$q.style]
        if (-not $rate) { $rate = '+0%' }; if ($q.gender -eq 'child') { $high = '+45%' } elseif (-not $high) { $high = '+0%' }
        $s.SetOutputToWaveFile($q.file, (New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, 'Sixteen', 'Mono')))
        $s.SpeakSsml('<speak version=""1.0"" xmlns=""http://www.w3.org/2001/10/synthesis"" xml:lang=""' + $v[0].Culture.Name + '""><prosody rate=""' + $rate + '"" pitch=""' + $high + '"">' + [Security.SecurityElement]::Escape($q.text) + '</prosody></speak>')
        $s.Dispose(); Say @{state = 'done'; id = $q.id}
    } catch { $s.Dispose(); $e = $_.Exception; while ($e.InnerException) { $e = $e.InnerException }; Say @{state = 'bad'; id = $q.id; error = $e.Message} }
}
";
        public const string Code = @"# Озвучка для NeoRing. Просьбы приходят строками JSON, ответы уходят так же. Модель загружается один раз, без дела 10 минут программа закрывается и отдаёт память.
import json, os, queue, sys, threading, time
os.environ['HF_HUB_OFFLINE'] = '1'
# Ввод читаем через копию: пока поток ждёт строку, Windows не даёт библиотекам загрузиться, если они трогают обычный ввод.
src = os.dup(0); null = os.open(os.devnull, os.O_RDONLY); os.dup2(null, 0)
out = os.fdopen(os.dup(1), 'w', encoding='utf-8', buffering=1); os.dup2(2, 1)
def say(**k): out.write(json.dumps(k, ensure_ascii=False) + '\n'); out.flush()
todo = queue.Queue()
def read():
    for line in os.fdopen(src, encoding='utf-8'):
        if line.strip(): todo.put(json.loads(line))
    os._exit(0)
threading.Thread(target=read, daemon=True).start()
try:
    say(state='load')
    import numpy as np, soundfile as sf, torch
    from qwen_tts import Qwen3TTSModel
    torch.set_num_threads(max(2, (os.cpu_count() or 4) * 2 // 3))
    model = Qwen3TTSModel.from_pretrained(sys.argv[1], device_map='cpu', dtype=torch.float32)
except BaseException as e:
    say(state='dead', error=str(e) or type(e).__name__); os._exit(1)
say(state='ready')
while True:
    try: q = todo.get(timeout=600)
    except queue.Empty: os._exit(0)
    try:
        t = time.time(); say(state='work', id=q['id']); torch.manual_seed(int(q.get('seed', 1)))
        wavs, sr = model.generate_voice_design(text=q['text'], language=q['lang'], instruct=q['voice'], max_new_tokens=min(1500, 60 + 6 * len(q['text'])))
        x = np.asarray(wavs[0], dtype='float32').squeeze(); peak = float(np.abs(x).max()) if x.size else 0
        if peak < 1e-4: raise RuntimeError('получилась тишина, попробуйте другой вариант')
        tmp = q['file'] + '.part'; sf.write(tmp, x / peak * .95, sr, subtype='PCM_16', format='WAV'); os.replace(tmp, q['file'])
        say(state='done', id=q['id'], seconds=round(len(x) / sr, 1), took=round(time.time() - t))
    except BaseException as e: say(state='bad', id=q['id'], error=str(e) or type(e).__name__)
";
    }

    // game == null: звуки сами по себе. Иначе всё сразу ложится в игру.
    class SpeechWindow : NeoWindow
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } } static Brush Cyan { get { return new SolidColorBrush(Hue.Rgb(0x35, 0xE7, 0xFF)); } }
        readonly Game game; readonly WrapPanel men = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) }; readonly StackPanel card = new StackPanel(), list = new StackPanel(); VoiceMan man; bool closed, filling; int wait;
        readonly TextBox name = One("Имя голоса", 40), about = Lines("Какой это голос", 64), wish = One("Что изменить в голосе", 500), text = Lines("Что сказать", 84); readonly ComboBox sex = Box("Пол", 150), style = Box("Стиль", 180), lang = Box("Язык", 150), net = Box("Нейросеть", 190), who = Box("Кто меняет", 104); readonly Button go = Btn("Озвучить", true), shape = Btn("Изменить голос", true); readonly CheckBox each = new CheckBox { Content = "Каждая строка: отдельная фраза", VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left }); static readonly System.Media.SoundPlayer player = new System.Media.SoundPlayer();
        static TextBox One(string n, int most) { var t = new TextBox { Height = 34, MaxLength = most, Margin = new Thickness(0, 4, 0, 0) }; AutomationProperties.SetName(t, n); return t; }
        static TextBox Lines(string n, double h) { var t = new TextBox { Height = h, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 4000, Padding = new Thickness(8), VerticalContentAlignment = VerticalAlignment.Stretch, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 4, 0, 0) }; AutomationProperties.SetName(t, n); return t; }
        static ComboBox Box(string n, double w) { var c = new ComboBox { Width = w, Height = 34, Margin = new Thickness(0, 0, 8, 6), ToolTip = n }; AutomationProperties.SetName(c, n); return c; }
        static Button Btn(string s, bool main) { var b = new Button { Content = s, Height = 34, Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 0, 8, 6) }; if (main) { b.Foreground = Brushes.White; b.Background = Deep; } return b; }
        static TextBlock Word(string s) { return new TextBlock { Text = s, FontSize = 13, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) }; }
        static WrapPanel Row(params UIElement[] l) { var r = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; foreach (UIElement e in l) r.Children.Add(e); return r; }
        public SpeechWindow(Game g) : base(g == null ? "Генерация звуков" : "Звуки игры", true)
        {
            game = g; Width = 660; Height = 760; MinWidth = 460; MinHeight = 420; foreach (string[] x in Speech.Genders) sex.Items.Add(x[1]); foreach (string[] x in Speech.Styles) style.Items.Add(x[1]); foreach (string[] x in Speech.Langs) lang.Items.Add(x[1]); who.Items.Add("Claude"); who.Items.Add("Grok"); who.SelectedIndex = Config.Ai == "grok" ? 1 : 0;
            var icon = Btn("Иконка", false); icon.Click += delegate { Try(delegate { if (man != null) App.ShowGameIcon(man.Toy); }); }; var gone = Btn("Удалить голос", false); gone.Click += delegate { Try(delegate { if (man == null || !Confirm(this, "Убрать голос «" + man.Name + "» в корзину? Готовые фразы останутся.", "Убрать")) return; FileWork.Bin(man.Dir); man = null; Men(); }); };
            foreach (UIElement e in new UIElement[] { Word("Имя"), name, Row(sex, style, lang, net), Word("Какой это голос"), about, Word("Или скажите словами, что изменить. Например: сделай старше и чуть хриплее"), wish, Row(who, shape, icon, gone) }) card.Children.Add(e);
            var stop = Btn("Остановить", false); stop.Click += delegate { Speech.Stop(); }; var p = new StackPanel(); if (g != null) p.Children.Add(Word("Игра «" + g.Name + "»: готовое сразу ложится в её папку assets")); p.Children.Add(Word("Голоса")); p.Children.Add(men); p.Children.Add(card); p.Children.Add(Word("Что сказать")); p.Children.Add(text); p.Children.Add(Row(go, stop, each));
            var fx = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; foreach (string[] e in Speech.Effects) { string[] x = e; var b = Btn(x[1], false); b.Click += delegate { Try(delegate { string d = Speech.Folder(game, false); Directory.CreateDirectory(d); string f = Path.Combine(d, Speech.Name(d, x[0])); Speech.Effect(x[0], f, Environment.TickCount); Play(f); Say("Готово: " + Path.GetFileName(f)); Fill(); }); }; fx.Children.Add(b); } p.Children.Add(Word("Эффекты: нажмите, и получится новый вариант")); p.Children.Add(fx);
            p.Children.Add(Word("Готовое")); p.Children.Add(list); p.Children.Add(Word("Нейросети. Можно подключить свою: её скрипт напишет и поправит ИИ")); var qwen = Btn("Подключить Qwen3-TTS…", false); qwen.ToolTip = "Папка, внутри которой лежат venv и model"; qwen.Click += delegate { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Папка Qwen3-TTS: внутри лежат venv и model" }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) Try(delegate { VoiceEngine e = Speech.Qwen(d.SelectedPath); Nets(); Use(e); Say("Qwen3-TTS подключена"); }); }; var find = Btn("Найти Qwen3-TTS", false); find.ToolTip = "Поискать на дисках компьютера и подключить самой"; find.Click += delegate { Seek(true); };
            var add = Btn("Новая нейросеть…", false); add.Click += delegate { Call(null); }; var fix = Btn("Изменить с ИИ…", false); fix.Click += delegate { VoiceEngine e = man == null ? null : Speech.Of(man); if (e != null) Call(e); }; var dir = Btn("Папка скрипта", false); dir.Click += delegate { Try(delegate { VoiceEngine e = man == null ? null : Speech.Of(man); if (e != null) Process.Start("explorer.exe", "\"" + e.Dir + "\""); }); }; p.Children.Add(Row(find, qwen, add, fix, dir)); p.Children.Add(call);
            var body = new DockPanel(); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(status); body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p, Focusable = false, Margin = new Thickness(0, 0, 0, 6) }); Body = body;
            name.LostFocus += delegate { Keep(); }; about.LostFocus += delegate { Keep(); }; foreach (ComboBox c in new[] { sex, style, lang, net }) c.SelectionChanged += delegate { Keep(); }; shape.Click += delegate { Shape(); }; go.Click += delegate { Try(Make); }; Closed += delegate { Keep(); closed = true; player.Stop(); }; Say(""); Again(); Seek(false);
        }
        public void Again() { Try(delegate { Nets(); Men(); Fill(); }); }
        // Нейросеть уже стоит на компьютере, но не подключена: находим её сами. Без просьбы ищем один раз за запуск и молчим, если её нет.
        static bool sought; bool seeking;
        async void Seek(bool asked)
        {
            if (seeking) return; bool have = true; Try(delegate { have = Speech.HasQwen(); }); if (have) { if (asked) Say("Qwen3-TTS уже подключена, выберите её у голоса в списке «Нейросеть»"); return; } if (!asked && sought) return; sought = seeking = true; Say("Ищу на компьютере нейросеть Qwen3-TTS…"); string bad = "", dir = null; int n = 0;
            try { dir = await System.Threading.Tasks.Task.Run(() => Speech.Seek()); if (closed) return; if (dir != null) { Keep(); n = Speech.Join(dir); } } catch (Exception ex) { bad = ex.Message; } seeking = false; if (closed) return;
            if (bad.Length > 0) Say(bad); else if (dir == null) Say(asked ? "На дисках Qwen3-TTS не нашлась. Если она установлена, укажите её папку кнопкой «Подключить Qwen3-TTS…»" : ""); else { man = man == null ? null : Speech.Men().FirstOrDefault(m => m.Dir == man.Dir); Again(); Say("Нашла и подключила Qwen3-TTS" + (n > 0 ? ", голосов перешло на неё: " + n : "") + ". Первая фраза готовится дольше: нейросеть загружается"); }
        }
        void Say(string s) { status.Text = s; status.Visibility = s.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
        void Try(Action a) { try { a(); } catch (Exception ex) { Say(ex.Message); } }

        // ---- голоса кругляшками ----
        void Men()
        {
            var l = Speech.Men(); man = man == null ? l.FirstOrDefault() : l.FirstOrDefault(m => m.Dir == man.Dir) ?? l.FirstOrDefault(); men.Children.Clear(); foreach (VoiceMan m in l) { VoiceMan x = m; men.Children.Add(Dot(x.Name, GameMenus.Picture(x.Toy), x == man, delegate { Keep(); man = Speech.Men().FirstOrDefault(z => z.Dir == x.Dir) ?? x; Men(); })); }
            men.Children.Add(Dot("Новый голос", null, false, delegate { Keep(); var m = new VoiceMan { Name = "Новый голос", Engine = man == null ? "" : man.Engine, Lang = man == null ? "Russian" : man.Lang }; Speech.Keep(m); man = m; Men(); name.Focus(); name.SelectAll(); })); Show1();
        }
        static UIElement Dot(string title, ImageSource pic, bool on, Action a)
        {
            bool plus = title == "Новый голос" && pic == null && !on; var face = new Grid { Width = 58, Height = 58 }; face.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Deep, Stroke = on ? Cyan : Dim, StrokeThickness = on ? 3 : 1.4 }); if (pic != null) face.Children.Add(new System.Windows.Shapes.Ellipse { Margin = new Thickness(5), Fill = new ImageBrush(pic) { Stretch = Stretch.UniformToFill } }); else face.Children.Add(new TextBlock { Text = plus ? "+" : title.Trim().Length > 0 ? title.Trim().Substring(0, 1).ToUpper() : "?", FontSize = plus ? 30 : 22, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var p = new StackPanel { Width = 82, Margin = new Thickness(0, 0, 4, 8), Background = Brushes.Transparent }; p.Children.Add(face); p.Children.Add(new TextBlock { Text = title, FontSize = 12, Foreground = on ? Brushes.White : Dim, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) });
            var b = new Button { Content = p, Height = double.NaN, Padding = new Thickness(0), Margin = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = title }; AutomationProperties.SetName(b, title + (on ? ", выбран" : "")); b.Click += delegate { a(); }; return b;
        }
        static int At(string[][] l, string key) { return Math.Max(0, Array.FindIndex(l, x => x[0] == key)); }
        List<VoiceEngine> nets = new List<VoiceEngine>();
        void Nets() { nets = Speech.Nets(); filling = true; net.Items.Clear(); foreach (VoiceEngine e in nets) net.Items.Add(e.Name); filling = false; }
        void Show1() { card.Visibility = man == null ? Visibility.Collapsed : Visibility.Visible; go.IsEnabled = man != null; if (man == null) return; filling = true; name.Text = man.Name; about.Text = man.About; sex.SelectedIndex = At(Speech.Genders, man.Gender); style.SelectedIndex = At(Speech.Styles, man.Style); lang.SelectedIndex = At(Speech.Langs, man.Lang); net.SelectedIndex = nets.Count == 0 ? -1 : Math.Max(0, nets.FindIndex(e => e.Id == man.Engine)); filling = false; }
        void Use(VoiceEngine e) { if (man == null) return; man.Engine = e.Id; Speech.Keep(man); Show1(); }
        void Keep()
        {
            if (filling || man == null || closed || !Directory.Exists(man.Dir)) return; string n = name.Text.Trim(); bool named = n.Length > 0 && n != man.Name; if (n.Length > 0) man.Name = n; man.About = about.Text.Trim(); man.Gender = Speech.Genders[Math.Max(0, sex.SelectedIndex)][0]; man.Style = Speech.Styles[Math.Max(0, style.SelectedIndex)][0]; man.Lang = Speech.Langs[Math.Max(0, lang.SelectedIndex)][0]; if (net.SelectedIndex >= 0 && net.SelectedIndex < nets.Count) man.Engine = nets[net.SelectedIndex].Id;
            Try(delegate { Speech.Keep(man); if (named) Dispatcher.BeginInvoke(new Action(delegate { if (!closed) Men(); })); });
        }
        async void Shape()
        {
            string w = wish.Text.Trim(), k = who.SelectedIndex == 1 ? "grok" : "claude"; if (man == null) return; if (w.Length == 0) { Say("Напишите, что изменить в голосе"); return; } Keep(); VoiceMan was = man, got = null; string bad = ""; shape.IsEnabled = false; Say(Ai.NameOf(k) + " настраивает голос…"); try { await System.Threading.Tasks.Task.Run(delegate { got = Speech.Shape(was, w, k); }); } catch (Exception ex) { bad = ex.Message; }
            if (bad.Length == 0) Try(delegate { Speech.Keep(got); }); if (closed) return; shape.IsEnabled = true; if (bad.Length > 0) { Say(bad); return; } wish.Clear(); if (man != null && man.Dir == got.Dir) { man = got; Show1(); } Say("Голос изменён, послушайте его кнопкой «Озвучить»");
        }
        // Своя нейросеть: имя и просьба к ИИ прямо в окне.
        readonly StackPanel call = new StackPanel();
        void Call(VoiceEngine e)
        {
            call.Children.Clear(); var n = One("Название нейросети", 40); var w = Lines("Что сделать", 84); if (e == null) { call.Children.Add(Word("Название новой нейросети")); call.Children.Add(n); } call.Children.Add(Word(e == null ? "Какую библиотеку подключить и что она должна уметь. Перед скачиванием ИИ спросит" : "Что изменить в «" + e.Name + "»")); call.Children.Add(w); var ok = Btn("Передать " + who.SelectedItem, true); var no = Btn("Отмена", false); no.Click += delegate { call.Children.Clear(); }; call.Children.Add(Row(ok, no));
            if (e != null && e.Session.Length > 0) { var open = Btn("Открыть сессию", false); open.Click += delegate { App.OpenSession(Kit.All.FirstOrDefault(x => x.Key == e.Kit) ?? Kit.Claude, null, e.Session); }; ((WrapPanel)call.Children[call.Children.Count - 1]).Children.Add(open); }
            ok.Click += async delegate
            {
                string t = w.Text.Trim(), nm = n.Text.Trim(), k = who.SelectedIndex == 1 ? "grok" : "claude", bad = ""; if (t.Length == 0 || (e == null && nm.Length == 0)) { Say(e == null ? "Напишите название и что подключить" : "Напишите, что изменить"); return; } ok.IsEnabled = false; Say("Передаю…"); try { await System.Threading.Tasks.Task.Run(delegate { if (e == null) Speech.Fresh(nm, t, k); else Speech.Teach(e, t); }); } catch (Exception ex) { bad = ex.Message; }
                if (closed) return; ok.IsEnabled = true; Nets(); Show1(); if (bad.Length > 0) { Say(bad); return; } call.Children.Clear(); Say("ИИ работает над нейросетью. Она уже в списке, выберите её у голоса, когда он закончит");
            }; w.BringIntoView(); (e == null ? n : w).Focus();
        }

        // ---- фразы ----
        static Action<string> Play = f => { player.Stop(); player.SoundLocation = f; player.Play(); }; // в проверках подменяется, чтобы не звучало
        void Make()
        {
            Keep(); string t = text.Text.Trim(); if (man == null) return; if (t.Length == 0) throw new InvalidOperationException("Напишите, что сказать."); var all = each.IsChecked == true ? t.Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).ToList() : new List<string> { t }; if (all.Any(s => s.Length > 1000)) throw new InvalidOperationException("Одна фраза длиннее 1000 знаков. Разделите её на строки и отметьте «Каждая строка: отдельная фраза»."); foreach (string s in all) One(man, s);
        }
        void One(VoiceMan m, string t)
        {
            string d = Speech.Folder(game, true), v = Speech.Whole(m), n = m.Name; Directory.CreateDirectory(d); string f = Path.Combine(d, Speech.Name(d, n)); File.WriteAllBytes(f, new byte[0]); wait++; Say("Готовлюсь…"); Action<Action> ui = a => Dispatcher.BeginInvoke(a); // пустой файл держит имя, пока идёт работа
            try { Speech.Say(m, t, Environment.TickCount & 0xFFFF, f, s => ui(delegate { if (!closed) Say(s + (wait > 1 ? " Осталось фраз: " + wait : "")); }), bad => ui(delegate { wait--; if (bad.Length > 0) { Try(delegate { File.Delete(f); }); if (!closed) Say("Не получилось: " + bad + (bad.StartsWith("В Windows не установлен голос") ? ". Ниже есть кнопка «Найти Qwen3-TTS»" : "")); return; } Try(delegate { var l = Speech.Load(d); l.Add(new Voiced { File = Path.GetFileName(f), Who = n, Voice = v, Text = t }); Speech.Keep(d, l); }); if (closed) return; Fill(); Say(wait > 0 ? "Готово, осталось фраз: " + wait : "Готово"); if (wait == 0) Try(delegate { Play(f); }); })); }
            catch (Exception) { wait--; File.Delete(f); throw; }
        }
        class Sounded { public string F, T; public Voiced V; }
        void Fill()
        {
            string dv = Speech.Folder(game, true), ds = Speech.Folder(game, false); list.Children.Clear(); var all = Speech.Load(dv).Select(v => new Sounded { F = Path.Combine(dv, v.File), T = v.Who + ": " + v.Text, V = v }).ToList(); if (Directory.Exists(ds)) all.AddRange(Directory.GetFiles(ds, "*.wav").Select(f => new Sounded { F = f, T = "Эффект: " + Path.GetFileName(f) })); all = all.OrderByDescending(x => File.GetLastWriteTimeUtc(x.F)).Take(60).ToList();
            if (all.Count == 0) { list.Children.Add(Word("Пока пусто")); return; } var dir = Btn("Папка", false); dir.Click += delegate { Try(delegate { Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(all[0].F) + "\""); }); }; var top = Row(dir); top.Margin = new Thickness(0, 6, 0, 0);
            if (game != null) { var ask = Btn("Вставить в игру с " + game.With.Name, true); ask.ToolTip = "Попросить ИИ этой игры включить новые звуки в нужных местах"; ask.Click += delegate { Ask(ask); }; top.Children.Add(ask); } list.Children.Add(top);
            foreach (Sounded s in all)
            {
                Sounded x = s; var r = new DockPanel { Margin = new Thickness(0, 0, 0, 4) }; Action<Button, Dock, Action> add = (b, side, a) => { b.Margin = side == Dock.Left ? new Thickness(0, 0, 8, 0) : new Thickness(8, 0, 0, 0); b.Click += delegate { Try(a); }; DockPanel.SetDock(b, side); r.Children.Add(b); }; add(Btn("Удалить", false), Dock.Right, delegate { player.Stop(); FileWork.Bin(x.F); if (x.V != null) Speech.Keep(dv, Speech.Load(dv)); Fill(); Say("Файл в корзине"); });
                if (game == null) { var to = Btn("В игру", false); add(to, Dock.Right, delegate { var l = Games.All(); if (l.Count == 0) { Say("Игр пока нет, создайте первую в «Создании игр»"); return; } var m = new ContextMenu { PlacementTarget = to }; foreach (Game g in l) { Game y = g; var i = new MenuItem { Header = y.Name.Replace("_", "__") }; i.Click += delegate { Try(delegate { Say("В игре «" + y.Name + "»: " + Speech.Give(x.F, x.V, y)); }); }; m.Items.Add(i); } m.IsOpen = true; }); }
                add(Btn("В память", false), Dock.Right, delegate { string f = MemoryStore.AddSound(x.V != null ? x.V.Who : "Эффект", x.F); TagStore.Set(f, new List<string>()); MemoStore.Set(f, x.T.Length > 300 ? x.T.Substring(0, 300) : x.T); Say("Сохранено в память"); });
                var play = Btn("▶", false); AutomationProperties.SetName(play, "Послушать"); add(play, Dock.Left, delegate { Play(x.F); }); r.Children.Add(new TextBlock { Text = x.T, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = x.T }); list.Children.Add(r);
            }
        }
        async void Ask(Button b)
        {
            b.IsEnabled = false; Say("Передаю " + game.With.Name + "…"); string bad = ""; try { await System.Threading.Tasks.Task.Run(delegate { Games.Ask(game, "В игру добавлены звуки. Голоса персонажей лежат в assets/voice, кто что говорит, написано в assets/voice/voices.json. Эффекты лежат в assets/sound, назначение видно по имени файла. Включи новые звуки там, где они подходят по смыслу, а то, что уже звучит, не ломай. Если звук выключен в настройках или меню игры, эти звуки тоже молчат."); }); } catch (Exception ex) { bad = ex.Message; }
            if (closed) return; b.IsEnabled = true; Say(bad.Length > 0 ? bad : game.With.Name + " вставляет звуки в игру");
        }
    }
}
