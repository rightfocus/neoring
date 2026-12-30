// Шаблоны действий: какие программы и папки открыть, что сделать с файлами, что напечатать и нажать. Запускаются одним нажатием.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace NeoRing
{
    class Template { public string Name = "", Target = "", Steps = ""; }

    static class TemplateStore
    {
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Templates.json");
        public static List<Template> Load() { return File.Exists(FilePath) ? new JavaScriptSerializer().Deserialize<List<Template>>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new List<Template>() : new List<Template>(); }
        public static void Save(List<Template> l)
        {
            string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(l), Encoding.UTF8);
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }
    }

    // Один шаг: «Нажать: Ctrl+S». Незнакомая строка — ошибка, о ней говорим до запуска.
    class Step
    {
        public string Kind, Text, To = ""; public byte[] Keys; public double Seconds;
        static readonly Dictionary<string, byte> Names = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase) {
            {"ctrl",0x11},{"контрол",0x11},{"shift",0x10},{"шифт",0x10},{"alt",0x12},{"альт",0x12},{"win",0x5B},{"enter",0x0D},{"энтер",0x0D},{"ввод",0x0D},{"tab",0x09},{"таб",0x09},{"esc",0x1B},{"escape",0x1B},{"space",0x20},{"пробел",0x20},
            {"backspace",0x08},{"delete",0x2E},{"del",0x2E},{"insert",0x2D},{"home",0x24},{"end",0x23},{"pageup",0x21},{"pagedown",0x22},{"вверх",0x26},{"up",0x26},{"вниз",0x28},{"down",0x28},{"влево",0x25},{"left",0x25},{"вправо",0x27},{"right",0x27} };
        public static byte[] Chord(string s)
        {
            var l = new List<byte>();
            foreach (string part in s.Split('+'))
            {
                string k = part.Trim(); byte v; int n;
                if (Names.TryGetValue(k, out v)) l.Add(v);
                else if (Regex.IsMatch(k, "^[A-Za-z0-9]$")) l.Add((byte)char.ToUpperInvariant(k[0]));
                else if (Regex.IsMatch(k, "^[Ff][0-9]{1,2}$") && (n = int.Parse(k.Substring(1))) >= 1 && n <= 12) l.Add((byte)(0x6F + n));
                else return null;
            }
            return l.Count > 0 && l.Count <= 4 ? l.ToArray() : null;
        }
        public static List<Step> Parse(string text, out string bad)
        {
            var l = new List<Step>(); bad = null; int row = 0;
            foreach (string raw in text.Split('\n'))
            {
                row++; string s = Regex.Replace(raw.Trim(), @"^\d+[.)]\s*", ""); if (s.Length == 0) continue;
                var m = Regex.Match(s, @"^(\w+(?: +\w+){0,2})\s*:\s?(.*)$"); string k = m.Groups[1].Value.ToLowerInvariant().Replace('ё', 'е'), v = m.Groups[2].Value; Step x = null; double sec;
                if (m.Success && v.Trim().Length > 0)
                {
                    if (Regex.IsMatch(k, "^(напечатать|напечатай|написать|напиши|ввести|введи)$")) x = new Step { Kind = "type", Text = v };
                    else if (Regex.IsMatch(k, "^(нажать|нажми)$") && Chord(v) != null) x = new Step { Kind = "keys", Text = v.Trim(), Keys = Chord(v) };
                    else if (Regex.IsMatch(k, "^(щелкнуть|щелкни|кликнуть|кликни)$")) x = new Step { Kind = "click", Text = v.Trim().Trim('«', '»', '"') };
                    else if (Regex.IsMatch(k, "^(подождать|подожди)$") && double.TryParse(Regex.Match(v, @"\d+([.,]\d+)?").Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sec) && sec <= 120) x = new Step { Kind = "wait", Text = v.Trim(), Seconds = sec };
                    else if (Regex.IsMatch(k, "^(в программе|на сайте|в браузере|в окне|поручить ии|попросить ии)$")) x = new Step { Kind = "ai", Text = v.Trim() };
                    else if (Regex.IsMatch(k, "^(открыть|открой|открыть сайт|открой сайт)$")) x = Opening(v);
                    else if (Regex.IsMatch(k, "^(запустить|запусти|открыть сразу)$")) x = new Step { Kind = "start", Text = v.Trim() };
                    else if (Regex.IsMatch(k, "^(открыть папку|открой папку|папка)$")) x = new Step { Kind = "folder", Text = v.Trim() };
                    else if (Regex.IsMatch(k, "^(создать папку|создай папку)$")) x = new Step { Kind = "mkdir", Text = v.Trim() };
                    else if (Regex.IsMatch(k, "^(удалить|удали|в корзину)$")) x = new Step { Kind = "trash", Text = v.Trim() };
                    else if (Regex.IsMatch(k, "^(скопировать|скопируй|копировать|переместить|перемести|переименовать|переименуй)$"))
                    {
                        string[] two = Regex.Split(v, @"\s*(?:=>|->|→)\s*"); if (two.Length == 2 && two[0].Trim().Length > 0 && two[1].Trim().Length > 0) x = new Step { Kind = k.StartsWith("переим") ? "rename" : k.StartsWith("перем") ? "move" : "copy", Text = two[0].Trim(), To = two[1].Trim() };
                    }
                }
                string gap = Gap(s); if (gap != null) { bad = "В строке " + row + " не хватает: " + gap; return null; }
                if (x == null && Free(s)) x = new Step { Kind = "ai", Text = s };
                if (x == null) { bad = "Не поняла строку " + row + ": «" + s + "»"; return null; }
                l.Add(x);
            }
            return l;
        }
        // Шаг обычными словами, без команды в начале: его выполнит ИИ в открытом окне.
        const string Known = "напечатать|напечатай|нажать|нажми|щелкнуть|щелкни|кликнуть|кликни|подождать|подожди|открыть|открой|открыть сайт|открой сайт|запустить|запусти|открыть сразу|открыть папку|открой папку|папка|создать папку|создай папку|удалить|удали|в корзину|скопировать|скопируй|копировать|переместить|перемести|переименовать|переименуй|в программе|на сайте|в браузере|в окне|поручить ии|попросить ии";
        static bool Free(string s) { string k = Regex.Match(s, @"^([^:]*):").Groups[1].Value.Trim().ToLowerInvariant().Replace('ё', 'е'); return s.Length > 3 && s.Contains(" ") && !Regex.IsMatch(k, "^(" + Known + ")$"); }
        // «<? какой файл>»: место, которое человек ещё не заполнил.
        public static string Gap(string s) { var m = Regex.Match(s, @"<\?\s*([^>]*)>"); return m.Success ? m.Groups[1].Value.Trim() : null; }
        // Чего не хватает шагам, по одному ответу на строку. null: шаг готов. Начинается с «?»: шаг понятен, но файла пока нет.
        public static List<string> Review(string target, IEnumerable<string> rows)
        {
            var l = new List<string>(); bool open = target.Trim().Length > 0 && Opening(target).Kind == "open", makes = false;
            foreach (string s in rows)
            {
                string bad, gap = Gap(s), why = null; var one = Parse(s, out bad); Step x = one == null || one.Count == 0 ? null : one[0];
                if (s.Trim().Length == 0) why = "Пустой шаг: впишите действие или удалите его"; else if (gap != null) why = "Впишите: " + gap;
                else if (x == null) why = Regex.IsMatch(s, @"^\s*[\w ]+:\s*$") ? "Впишите, что именно, после двоеточия" : "Не понимаю этот шаг. Напишите его подробнее, например «найди в Telegram чат Аня»";
                else if (x.Types && !open) why = "Перед этим шагом откройте одну программу или сайт";
                else if ((x.Kind == "copy" || x.Kind == "move" || x.Kind == "rename" || x.Kind == "trash") && !makes) { try { string p = FileWork.Full(x.Text), n = Path.GetFileName(p); if (n.IndexOfAny(new[] { '*', '?' }) >= 0 ? !Directory.Exists(Path.GetDirectoryName(p)) : !File.Exists(p) && !Directory.Exists(p)) why = "?Сейчас такого файла нет, к запуску он должен появиться"; } catch (Exception ex) { why = ex.Message; } }
                else if (x.Kind == "folder" && !makes) { try { if (!Directory.Exists(FileWork.Full(x.Text))) why = "?Сейчас такой папки нет, к запуску она должна появиться"; } catch (Exception ex) { why = ex.Message; } }
                if (x != null) { if (x.Kind == "open") open = true; if (x.Works || x.Kind == "ai") makes = true; } l.Add(why);
            }
            return l;
        }
        // Несколько программ через точку с запятой открываем разом, одну ждём: следующие шаги будут в ней.
        public static Step Opening(string v) { v = v.Trim(); return new Step { Kind = Space.Url(v) == null && Parts(v).Count > 1 ? "start" : "open", Text = v }; }
        public static List<string> Parts(string s) { return Regex.Split(s, ";(?=(?:[^\"]*\"[^\"]*\")*[^\"]*$)").Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); }
        public bool Works { get { return Kind == "mkdir" || Kind == "copy" || Kind == "move" || Kind == "rename" || Kind == "trash"; } }
        public bool Types { get { return Kind == "type" || Kind == "keys" || Kind == "click"; } }
        public string Say { get { return Kind == "ai" ? Text : Kind == "start" ? "открываю программы" : Kind == "folder" ? "открываю папку" : Kind == "mkdir" ? "создаю папку" : Kind == "copy" ? "копирую" : Kind == "move" ? "перемещаю" : Kind == "rename" ? "переименовываю" : Kind == "trash" ? "убираю в корзину" : Kind == "type" ? "печатаю текст" : Kind == "keys" ? "нажимаю " + Text : Kind == "click" ? "щёлкаю «" + Text + "»" : Kind == "wait" ? "жду" : "открываю " + Text; } }
    }

    // Выполняет шаги. Печатает только в ту программу, которую сам открыл: если впереди другое окно, останавливается.
    class Runner : Window
    {
        [StructLayout(LayoutKind.Sequential)] struct KEY { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEY key; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
        static readonly HashSet<byte> Far = new HashSet<byte> { 0x2E, 0x2D, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28, 0x5B };
        static INPUT Vk(byte k, bool up) { return new INPUT { type = 1, key = new KEY { vk = k, flags = (up ? 2u : 0) | (Far.Contains(k) ? 1u : 0) } }; }
        static INPUT Ch(char c, bool up) { return new INPUT { type = 1, key = new KEY { scan = c, flags = 4u | (up ? 2u : 0) } }; }
        static void Send(IEnumerable<INPUT> l) { INPUT[] a = l.ToArray(); if (SendInput((uint)a.Length, a, 40) != a.Length) throw new Exception("Windows не дала нажать клавиши. Возможно, программа запущена от имени администратора"); }

        public static Runner Now; public static string LastEnd;
        public static Doer Mind { get { return Now == null ? null : Now.mind; } } public static void Halt() { if (Now != null) Now.stop = true; } // для телефона
        readonly TextBlock text = NeoWindow.Plate(new TextBlock { FontSize = 15, MaxWidth = 380, TextWrapping = TextWrapping.Wrap }); readonly StackPanel rows = new StackPanel { Margin = new Thickness(8, 2, 8, 4) };
        // Ход последнего запуска: окно шаблонов показывает его на шагах. At: номер шага, на котором всё закончилось или идёт сейчас.
        public class Trace { public string Key, End; public int At, Count; public bool Running; }
        public static Trace Last; public static event Action Moved; static void Tell() { if (Moved != null) Moved(); }
        public static string KeyOf(Template t) { return t.Name.Trim() + "\n" + t.Target.Trim() + "\n" + t.Steps.Trim(); }
        Hands.Win near; string site = ""; Doer mind; DoWindow talk;
        readonly Template job; readonly List<Step> steps; bool stop; uint pid; IntPtr hwnd;

        // Возвращает причину, если запускать нельзя.
        public static string Run(Template t, bool agreed = false) // agreed: человек уже согласился на телефоне
        {
            string bad; List<Step> l = Step.Parse(t.Steps, out bad); if (l == null) return bad;
            if (t.Target.Trim().Length > 0) l.Insert(0, Step.Opening(t.Target));
            if (l.Count == 0) return "В шаблоне пока нечего выполнять";
            int press = l.FindIndex(x => x.Types), first = l.FindIndex(x => x.Kind == "open"); if (press >= 0 && (first < 0 || first > press)) return "Чтобы печатать и нажимать, сначала нужно открыть одну программу строкой «Открыть»";
            if (Now != null) return "Уже выполняется «" + Now.job.Name + "». Esc остановит его";
            if (Doer.Hand != null) return "Мышь и клавиатура сейчас заняты просьбой из «Выполнить действия». Дождитесь её или остановите";
            // Корзину показываем заранее. Файлы, которые создаст сам шаблон, здесь ещё не видны.
            var bin = l.Where(x => x.Kind == "trash").ToList(); if (bin.Count > 0)
            {
                var gone = bin.SelectMany(x => FileWork.Doomed(x.Text)).ToList(); string what = gone.Count > 0 ? string.Join("\n", gone.Take(8)) + (gone.Count > 8 ? "\nи ещё " + (gone.Count - 8) : "") : string.Join("\n", bin.Select(x => x.Text));
                if (!agreed && !NeoWindow.Confirm(null, "Шаблон «" + t.Name + "» уберёт в корзину" + (gone.Count > 1 ? ", всего " + gone.Count : "") + ":\n" + what, "Запустить")) return "Не запущено";
            }
            var think = l.Where(x => x.Kind == "ai").ToList(); if (think.Count > 0)
            {
                if (Ai.Exe() == null) return "Программа " + Ai.Name + " на этом компьютере не найдена, а без неё шаг «В программе» не выполнить";
                if (!agreed && !NeoWindow.Confirm(null, Ai.Name + " сам выполнит:\n" + string.Join("\n", think.Select(x => "• " + x.Text)) + "\n\nДля этого он прочитает окно, которое откроет шаблон, и будет в нём нажимать и печатать. Перед отправкой, публикацией, удалением и другими важными нажатиями спрошу отдельно. Пароли вводите сами.", "Запустить")) return "Не запущено";
            }
            App.CloseRing(); NeoWindow.HideAll(); Now = new Runner(t, l); Now.Show(); Now.Go(); return null;
        }
        Runner(Template t, List<Step> l)
        {
            job = t; steps = l; Title = "Шаблон выполняется"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            FontFamily = new FontFamily("Bahnschrift, Segoe UI"); SizeToContent = SizeToContent.WidthAndHeight; Content = new Border { Background = new SolidColorBrush(Hue.Argb(0xE6, 0x0A, 0x11, 0x1E)), Padding = new Thickness(10, 4, 10, 4), CornerRadius = NeoWindow.Round, Child = new StackPanel { Children = { text, rows } } };
            SizeChanged += delegate { Left = SystemParameters.WorkArea.Right - ActualWidth - 12; Top = SystemParameters.WorkArea.Top + 12; };
            SourceInitialized += delegate
            {
                hwnd = new WindowInteropHelper(this).Handle; Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x08000020); // не забирает ввод и пропускает щелчки
                HwndSource.FromHwnd(hwnd).AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr p, ref bool done) { if (m == 0x0312) { stop = true; done = true; } return IntPtr.Zero; }); Esc(true);
            };
        }
        void Esc(bool on) { if (on) Native.RegisterHotKey(hwnd, 7, 0x4000, 0x1B); else Native.UnregisterHotKey(hwnd, 7); }
        class Stopped : Exception { }
        // Список шагов: что сделано, что идёт, что впереди. Длинный шаблон показываем вокруг текущего шага.
        void Draw(int at, string live)
        {
            text.Text = job.Name + ": " + (at + 1) + " из " + steps.Count + ", " + (steps[at].Kind == "ai" ? "работает " + Ai.Name : steps[at].Say) + "   ·   Esc остановит"; rows.Children.Clear();
            int from = Math.Max(0, Math.Min(at - 3, steps.Count - 8)), to = Math.Min(steps.Count, from + 8); if (from > 0) rows.Children.Add(Line("… сделано ещё " + from, .6));
            for (int i = from; i < to; i++) { string s = steps[i].Say; rows.Children.Add(Line((i < at ? "✓  " : i == at ? "▶  " : "○  ") + char.ToUpper(s[0]) + s.Substring(1), i == at ? 1 : .65)); if (i == at && !string.IsNullOrEmpty(live)) rows.Children.Add(Line("     " + live, .85)); }
            if (to < steps.Count) rows.Children.Add(Line("… и ещё " + (steps.Count - to), .6)); Last.At = at; Tell();
        }
        static TextBlock Line(string s, double o) { return new TextBlock { Text = s, FontSize = 13, Opacity = o, MaxWidth = 370, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Left }; }
        // Шаг «В программе»: ИИ смотрит на открытое окно и делает по одному действию, пока не закончит.
        async Task<string> Think(string q, int at)
        {
            if (near != null) { IntPtr h = near.H; near = Hands.Windows().FirstOrDefault(x => x.H == h); if (near == null) throw new Exception("Окно, в котором нужно работать, уже закрыто"); }
            if (mind == null) { mind = new Doer { Who = Config.Ai }; talk = App.Acting(mind); Action show = delegate { if (Now == this && mind.Busy) Draw(Last.At, mind.Ask != null ? "жду вашего ответа" : mind.Now); }; mind.Changed += show; }
            Task<bool> t = mind.Work(q, near, site); while (!t.IsCompleted) { if (stop) mind.Stop(); await Task.Delay(80); } if (stop) throw new Stopped();
            string said = mind.Log.Count > 0 ? mind.Log[mind.Log.Count - 1].Value : ""; if (!t.Result) throw new Exception(said.Length > 0 ? said : "ИИ не справился с шагом " + (at + 1));
            if (near != null) { IntPtr h = near.H; var w = Hands.Windows().FirstOrDefault(x => x.H == h); if (w != null) await Hands.Front(w); } return said;
        }
        async Task Pause(double sec) { var t = Stopwatch.StartNew(); do { if (stop) throw new Stopped(); await Task.Delay(40); } while (t.Elapsed.TotalSeconds < sec); if (stop) throw new Stopped(); }

        async void Go()
        {
            Last = new Trace { Key = KeyOf(job), Count = steps.Count, Running = true }; string end = null; var notes = new List<string>(); var files = new FileWork { Stop = () => stop };
            try
            {
                for (int i = 0; i < steps.Count; i++)
                {
                    Step s = steps[i]; Draw(i, null);
                    // Соседние шаги для ИИ выполняются как одна просьба: так ему видно всё сразу, даже если порядок перепутан.
                    if (s.Kind == "ai") { int to = i; while (to + 1 < steps.Count && steps[to + 1].Kind == "ai") to++; string r = await Think(string.Join("\n", steps.Skip(i).Take(to - i + 1).Select(x => x.Text)), i); if (r.Length > 0) notes.Add(r.TrimEnd('.')); i = to; }
                    else if (s.Works) { string r = await Task.Run(() => files.Do(s.Kind, s.Text, s.To)); notes.Add(char.ToUpper(r[0]) + r.Substring(1)); if (stop) throw new Stopped(); }
                    else if (s.Kind == "start") foreach (string x in Step.Parts(s.Text)) { Launch(x); await Pause(.6); }
                    else if (s.Kind == "folder") { Folder(s.Text); await Pause(.6); }
                    else if (s.Kind == "open") await Open(s.Text);
                    else if (s.Kind == "wait") await Pause(s.Seconds);
                    else if (s.Kind == "click") await Click(s.Text);
                    else if (s.Kind == "type") foreach (char c in s.Text) { Check(); Send(new[] { Ch(c, false), Ch(c, true) }); await Pause(.004); }
                    else
                    {
                        Check(); bool esc = s.Keys.Contains((byte)0x1B); if (esc) Esc(false);
                        Send(s.Keys.Select(k => Vk(k, false)).Concat(s.Keys.Reverse().Select(k => Vk(k, true)))); await Pause(.35); if (esc) Esc(true);
                    }
                }
            }
            catch (Stopped) { end = "Остановлено"; }
            catch (Exception ex) { end = ex.Message; }
            Esc(false); LastEnd = end; Now = null; Last.Running = false; Last.End = end; if (end == null) Last.At = steps.Count; Tell(); Close();
            if (mind != null) { mind.Tied = false; mind.Near = IntPtr.Zero; mind.Quiet = false; if (end != "Остановлено") talk.Wake(); } // ответ ИИ остаётся на виду, его можно продолжить
            App.Notify(end == null ? "Готово: " + job.Name : "«" + job.Name + "» не закончен", string.Join(". ", notes.Concat(end == null ? new string[0] : new[] { end })));
        }
        static void Launch(string s) { string t = FileWork.Fill(s); if (Directory.Exists(t)) { Folder(t); return; } string url = Space.Url(t); Actions.Open(url ?? (t.Contains(" ") && File.Exists(t) ? "\"" + t + "\"" : s.StartsWith("\"") ? s : t)); }
        static void Folder(string s) { string d = FileWork.Full(s); if (!Directory.Exists(d)) throw new Exception("Нет папки " + d); Actions.Start(d, ""); }
        void Check()
        {
            if (stop) throw new Stopped(); uint now; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out now);
            if (now != pid) throw new Exception("Впереди оказалось другое окно, поэтому я остановилась, чтобы не напечатать лишнего");
        }
        static bool Fresh(uint id, DateTime since) { try { using (Process p = Process.GetProcessById((int)id)) return p.StartTime >= since; } catch (ArgumentException) { return false; } catch (InvalidOperationException) { return false; } catch (System.ComponentModel.Win32Exception) { return false; } }
        static string Exe(uint id) { try { using (Process p = Process.GetProcessById((int)id)) return p.ProcessName.ToLowerInvariant(); } catch (ArgumentException) { return ""; } catch (InvalidOperationException) { return ""; } }
        // Ждём, пока открытая программа выйдет вперёд и успокоится.
        async Task Open(string target)
        {
            string place = FileWork.Fill(target); if (Directory.Exists(place)) { pid = 0; near = null; Folder(place); await Pause(.6); return; }
            IntPtr before = Native.GetForegroundWindow(); string t = Environment.ExpandEnvironmentVariables(target).Trim(); string want = null; Match m = Regex.Match(t, @"([^\\/""]+)\.exe\b", RegexOptions.IgnoreCase); uint me = (uint)Process.GetCurrentProcess().Id;
            if (m.Success) want = m.Groups[1].Value.ToLowerInvariant(); else if (Regex.IsMatch(t, @"^[\w-]+$")) want = t.ToLowerInvariant();
            string url = Space.Url(t); near = null; site = url == null ? "" : new Uri(url).Host; if (url != null) want = null; DateTime since = DateTime.Now; Actions.Open(url ?? t); var clock = Stopwatch.StartNew(); IntPtr seen = IntPtr.Zero; int same = 0; pid = 0;
            while (clock.Elapsed.TotalSeconds < 25)
            {
                await Pause(.2); IntPtr h = Native.GetForegroundWindow(); uint id; if (h == IntPtr.Zero || Native.GetWindowThreadProcessId(h, out id) == 0 || id == me) { same = 0; continue; }
                bool fits = want != null && Exe(id) == want || h != before && (want == null || Fresh(id, since)) || want == null && clock.Elapsed.TotalSeconds > 5 && h == before && url != null;
                if (!fits) { same = 0; continue; }
                same = h == seen ? same + 1 : 0; seen = h; if (same >= 4) { pid = id; near = Hands.Windows().FirstOrDefault(x => x.H == h); return; }
            }
            throw new Exception("Не дождалась окна: " + target);
        }
        // Кнопка, пункт меню или вкладка с таким названием в открытом окне.
        async Task Click(string name)
        {
            var clock = Stopwatch.StartNew(); IntPtr h = IntPtr.Zero;
            while (clock.Elapsed.TotalSeconds < 12)
            {
                Check(); h = Native.GetForegroundWindow(); IntPtr at = h; Point? p = null; bool done = false;
                await Task.Run(delegate { try { done = Press(at, name, out p); } catch (ElementNotAvailableException) { } catch (COMException) { } catch (InvalidOperationException) { } });
                if (done) { await Pause(.5); return; }
                if (p.HasValue) { Check(); Native.SetCursorPos((int)p.Value.X, (int)p.Value.Y); Native.mouse_event(2, 0, 0, 0, UIntPtr.Zero); Native.mouse_event(4, 0, 0, 0, UIntPtr.Zero); await Pause(.5); return; }
                await Pause(.4);
            }
            throw new Exception("Не нашла в окне «" + name + "»");
        }
        // Для «Выполнить действия»: одно сочетание и один знак.
        // Esc, который нажимаем сами, не должен остановить шаблон.
        public static void Chord(byte[] keys) { if (Now != null && keys.Contains((byte)0x1B)) { Runner r = Now; r.Esc(false); Task.Delay(350).ContinueWith(delegate { r.Dispatcher.BeginInvoke(new Action(delegate { if (Now == r) r.Esc(true); })); }); } Send(keys.Select(k => Vk(k, false)).Concat(keys.Reverse().Select(k => Vk(k, true)))); }
        public static void Print(char c) { Send(new[] { Ch(c, false), Ch(c, true) }); }
        // Полное название того, что будет нажато, или null.
        public static string Seek(IntPtr h, string name) { AutomationElement e = Find(h, name); return e == null ? null : (e.Current.Name ?? "").Trim(); }
        static AutomationElement Find(IntPtr h, string name)
        {
            string n = name.ToLowerInvariant(); AutomationElement best = null; int rank = 9;
            foreach (AutomationElement e in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.IsEnabledProperty, true), new PropertyCondition(AutomationElement.IsOffscreenProperty, false))))
            {
                string s = (e.Current.Name ?? "").Trim().ToLowerInvariant(); int r = s == n ? 0 : s.StartsWith(n) ? 2 : 9; if (r == 9) continue;
                if (e.Current.ControlType == ControlType.Text || e.Current.ControlType == ControlType.Window) r++; if (r < rank) { rank = r; best = e; }
            }
            return best;
        }
        public static bool Press(IntPtr h, string name, out Point? at)
        {
            at = null; AutomationElement best = Find(h, name); if (best == null) return false; object o;
            try
            {
            if (best.TryGetCurrentPattern(InvokePattern.Pattern, out o)) { ((InvokePattern)o).Invoke(); return true; }
            if (best.TryGetCurrentPattern(TogglePattern.Pattern, out o)) { ((TogglePattern)o).Toggle(); return true; }
            if (best.TryGetCurrentPattern(SelectionItemPattern.Pattern, out o)) { ((SelectionItemPattern)o).Select(); return true; }
            if (best.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out o)) { ((ExpandCollapsePattern)o).Expand(); return true; }
            }
            catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } // не нажалась сама, щёлкнем мышью
            Point p; if (best.TryGetClickablePoint(out p)) at = p; return false;
        }
    }

    class TemplatesWindow : NeoWindow
    {
        const string Rules = "Ты превращаешь просьбу человека без опыта в короткий список шагов для программы на Windows, которая сама открывает программы и папки, работает с файлами, печатает и нажимает клавиши. "
            + "Ответь только строками такого вида, без пояснений и разметки:\nПРОГРАММА: что открыть первым (имя программы вроде notepad.exe, полный путь или адрес сайта)\nНАЗВАНИЕ: два-четыре слова\nОткрыть: программа или сайт\nНапечатать: текст в одну строку\nНажать: Ctrl+S\nЩёлкнуть: точное название кнопки или пункта меню\nПодождать: число секунд\nЗапустить: программа; файл; сайт (открыть несколько сразу, через точку с запятой)\nОткрыть папку: путь\nСоздать папку: путь\nСкопировать: что => папка\nПереместить: что => папка\nПереименовать: путь к файлу => новое имя\nУдалить: путь (уйдёт в корзину)\nВ программе: задача обычными словами, одной строкой\n"
            + "Пути пиши полные. Вместо начала пути можно писать Рабочий стол, Загрузки, Документы, Изображения, Музыка, Видео, например Загрузки\\*.pdf. Звездочка подходит только к файлам в самой папке. В путях и именах {дата} заменится на сегодняшний день, {время} на время. С файлами работай этими строками, а не клавишами и не командной строкой. Печатать, нажимать и щелкать можно только в программе, открытой строкой ПРОГРАММА или Открыть. Если нужны только папки, файлы или несколько программ, строку ПРОГРАММА не пиши. Если не хватает пути, адреса или имени, не выдумывай, а оставь на этом месте <? чего не хватает>, например Скопировать: <? какой файл> => Документы. "
            + "Строка В программе поручает задачу помощнику, который видит открытое окно и сам ищет, нажимает и печатает. Пиши её, когда нужно что-то сделать внутри сайта или программы и заранее неизвестно, что будет на экране: найти человека, открыть профиль, сохранить аватарку, прочитать значение. Перед ней должна быть строка ПРОГРАММА или Открыть с сайтом или программой, например facebook.com. Для Telegram тоже пиши В программе: найти чат и отправить туда сообщение, с точным названием чата и текстом. В задаче напиши всё нужное: кого найти, что сделать. Если папку для картинки не назвали, не спрашивай о ней, а пиши Изображения\\NeoRing. "
            + "Строки ПРОГРАММА и НАЗВАНИЕ пиши один раз в начале. Саму первую программу в шагах не повторяй. Клавиши называй по-английски: Ctrl, Shift, Alt, Win, Enter, Tab, Esc, Delete, F1-F12, стрелки пиши словами вверх, вниз, влево, вправо. Надежнее сочетания клавиш, чем щелчки. Перевод строки это отдельный шаг Нажать: Enter. "
            + "Если пользователь уже указал программу, оставь ее. Никогда не вписывай пароли. Не добавляй отправку, оплату, удаление или закрытие без сохранения, если об этом не просили прямо. Если просьбу так выполнить нельзя, ответь одной строкой, которая начинается с НЕЛЬЗЯ: и простым объяснением.";
        readonly ListBox list = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0) };
        readonly TextBox name = Field("Название", 60), target = Field("Программа, папка или сайт", 1000);
        readonly TextBox steps = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 15 };
        readonly TextBox wish = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 54, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), ToolTip = "Что нужно делать, обычными словами" };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, MaxHeight = 70, Margin = new Thickness(0, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Left });
        readonly Button run = Pink("Запустить"), make = Pink("Составить шаги"), del = new Button { Content = "Удалить", Height = 40, Margin = new Thickness(8, 0, 0, 0) };
        readonly Button more = new Button { Content = "＋ Действие ▾", Height = 40, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Добавить шаг: программы, сайты, папки, файлы" };
        readonly StackPanel cards = new StackPanel(); readonly ScrollViewer deck = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; readonly TextBlock tally = Plate(new TextBlock { FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }); readonly Grid meter = new Grid { Height = 6, Margin = new Thickness(0, 4, 0, 8) };
        readonly Button plain = new Button { Content = "Текстом", Height = 30, ToolTip = "Показать шаги одним текстом" }; List<string> lines = new List<string>(); bool mine;
        readonly DispatcherTimer later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        List<Template> all; Template cur; bool loading, busy, halted, closed, broken; Process ai;

        static TextBox Field(string s, int max) { var t = new TextBox { Height = 34, MaxLength = max, ToolTip = s }; AutomationProperties.SetName(t, s); return t; }
        static Button Pink(string s) { return new Button { Content = s, Height = 40, FontSize = 15, Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)) }; }
        static TextBlock Note(string s) { return Plate(new TextBlock { Text = s, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4), HorizontalAlignment = HorizontalAlignment.Left }); }
        static string Title1(Template t) { return t.Name.Trim().Length > 0 ? t.Name.Trim() : "Новый шаблон"; }

        public TemplatesWindow() : base("Шаблоны действий", true)
        {
            Width = 900; Height = 720; MinWidth = 760; MinHeight = 520;
            AutomationProperties.SetName(steps, "Шаги"); AutomationProperties.SetName(wish, "Что нужно делать"); AutomationProperties.SetName(list, "Шаблоны"); ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            var add = Pink("+ Новый шаблон"); add.Margin = new Thickness(0, 0, 0, 10); var left = new DockPanel { Width = 210, Margin = new Thickness(0, 0, 16, 0) }; DockPanel.SetDock(add, Dock.Top); left.Children.Add(add); left.Children.Add(list);
            var browse = new Button { Content = "Выбрать…", Height = 34, Margin = new Thickness(8, 0, 0, 0) }; var opened = new Button { Content = "Из открытых ▾", Height = 34, Margin = new Thickness(8, 0, 0, 0) };
            var where = new DockPanel(); DockPanel.SetDock(browse, Dock.Right); DockPanel.SetDock(opened, Dock.Right); where.Children.Add(browse); where.Children.Add(opened); where.Children.Add(target);
            var picker = Ai.Picker(this); picker.Height = 40; picker.Margin = new Thickness(8, 0, 0, 0); var ask = new DockPanel(); DockPanel.SetDock(make, Dock.Right); DockPanel.SetDock(picker, Dock.Right); make.Margin = new Thickness(8, 0, 0, 0); ask.Children.Add(make); ask.Children.Add(picker); ask.Children.Add(wish);
            var head = new DockPanel { Margin = new Thickness(0, 10, 0, 0) }; DockPanel.SetDock(plain, Dock.Right); head.Children.Add(plain); head.Children.Add(tally); deck.Content = cards; steps.Visibility = Visibility.Collapsed; AutomationProperties.SetName(deck, "Шаги по порядку");
            plain.Click += delegate { bool text = steps.Visibility != Visibility.Visible; steps.Visibility = text ? Visibility.Visible : Visibility.Collapsed; deck.Visibility = text ? Visibility.Collapsed : Visibility.Visible; plain.Content = text ? "Списком" : "Текстом"; Deal(); };
            var top = new StackPanel(); foreach (UIElement e in new UIElement[] { Note("Название"), name, Note("Что открыть: программу, папку или сайт. Для работы с файлами можно не заполнять"), where, Note("Что сделать, обычными словами. ИИ составит шаги, а вы их проверите"), ask, head, meter }) top.Children.Add(e);
            more.Click += delegate { More(more); }; var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(run); row.Children.Add(more); row.Children.Add(del);
            var right = new DockPanel(); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(row, Dock.Bottom); DockPanel.SetDock(status, Dock.Bottom); right.Children.Add(top); right.Children.Add(row); right.Children.Add(status); var both = new Grid(); both.Children.Add(deck); both.Children.Add(steps); right.Children.Add(both);
            var p = new DockPanel(); DockPanel.SetDock(left, Dock.Left); p.Children.Add(left); p.Children.Add(right); Body = p;

            try { all = TemplateStore.Load(); } catch (Exception ex) { all = new List<Template>(); broken = true; status.Text = "Шаблоны не прочитались, поэтому новые сохраняться не будут: " + ex.Message; } // чужой или повреждённый файл не затираем
            foreach (Template t in all) list.Items.Add(Row(t));
            list.SelectionChanged += delegate { var i = list.SelectedItem as ListBoxItem; if (i != null) Show((Template)i.Tag); };
            list.MouseDoubleClick += delegate { if (list.SelectedItem != null) Launch(); };
            TextChangedEventHandler typed = delegate { if (loading || cur == null) return; cur.Name = name.Text; cur.Target = target.Text; cur.Steps = steps.Text; foreach (ListBoxItem i in list.Items) if (i.Tag == cur) i.Content = Label(cur); later.Stop(); later.Start(); };
            name.TextChanged += typed; target.TextChanged += typed; steps.TextChanged += typed; steps.TextChanged += delegate { if (!mine) Deal(); }; target.TextChanged += delegate { Mark(); }; Action moved = delegate { if (!closed) Mark(); }; Runner.Moved += moved; Closed += delegate { Runner.Moved -= moved; }; later.Tick += delegate { Keep(); };
            add.Click += delegate { New(); }; run.Click += delegate { Launch(); }; make.Click += delegate { if (busy) Stop(); else Compose(); };
            del.Click += delegate { if (!Confirm(this, "Удалить шаблон «" + Title1(cur) + "»?", "Удалить")) return; all.Remove(cur); list.Items.Remove(list.SelectedItem); Keep(); if (list.Items.Count > 0) list.SelectedIndex = 0; else New(); };
            browse.Click += delegate { var d = new OpenFileDialog { Title = "Какую программу открывать?", Filter = "Программы и ярлыки|*.exe;*.lnk;*.url;*.bat|Все файлы|*.*", DereferenceLinks = false }; if (d.ShowDialog(this) == true) Pick(d.FileName, Path.GetFileNameWithoutExtension(d.FileName)); };
            opened.Click += delegate { Menu(opened, Pick); };
            wish.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; if (!busy) Compose(); } };
            Closed += delegate { closed = true; Stop(); Keep(); };
            Loaded += delegate { if (ShowActivated) (cur.Name.Length == 0 ? name : wish).Focus(); };
            if (list.Items.Count > 0) list.SelectedIndex = 0; else New();
        }
        static TextBlock Label(Template t) { return new TextBlock { Text = Title1(t), Foreground = System.Windows.Media.Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }; }
        static ListBoxItem Row(Template t) { return new ListBoxItem { Tag = t, Content = Label(t) }; }
        static bool Blank(Template t) { return (t.Name + t.Target + t.Steps).Trim().Length == 0; }
        void New()
        {
            var i = list.Items.Cast<ListBoxItem>().FirstOrDefault(x => Blank((Template)x.Tag)); if (i == null) { var t = new Template(); all.Add(t); i = Row(t); list.Items.Add(i); }
            list.SelectedItem = i; name.Focus();
        }
        void Show(Template t) { if (busy) Stop(); cur = t; loading = true; name.Text = t.Name; target.Text = t.Target; steps.Text = t.Steps; loading = false; Deal(); if (!broken) status.Text = ""; }
        void Keep() { later.Stop(); if (broken) return; try { TemplateStore.Save(all.Where(t => !Blank(t)).ToList()); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; } }
        void Pick(string path, string title) { target.Text = path.Contains(" ") ? "\"" + path + "\"" : path; if (name.Text.Length == 0) name.Text = title; }
        // ---- шаги списком ----
        class Card { public TextBlock Sign, Hint; public Border Disc; public TextBox Text; }
        readonly List<Card> dealt = new List<Card>(); static readonly Brush Warm = new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x6B)), Good = new SolidColorBrush(Color.FromRgb(0x6B, 0xF0, 0xB4));
        void Deal()
        {
            lines = steps.Text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); cards.Children.Clear(); dealt.Clear();
            if (lines.Count == 0) cards.Children.Add(new TextBlock { Text = "Шагов пока нет. Напишите выше, что сделать, или добавьте шаг кнопкой «＋ Действие». Шаг можно писать и обычными словами.", FontSize = 14, Opacity = .8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 6, 8, 6) });
            for (int n = 0; n < lines.Count; n++)
            {
                int i = n; var c = new Card { Sign = new TextBlock { FontSize = 14, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, Hint = new TextBlock { FontSize = 12.5, Foreground = Warm, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(9, 0, 4, 2) } };
                c.Disc = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Child = c.Sign, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }; c.Text = new TextBox { Text = lines[i], Height = double.NaN, MinHeight = 28, FontSize = 15, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, Padding = new Thickness(4, 3, 4, 3), ToolTip = "Нажмите, чтобы изменить" }; AutomationProperties.SetName(c.Text, "Шаг " + (i + 1));
                c.Text.TextChanged += delegate { lines[i] = c.Text.Text.Replace("\r", "").Replace("\n", " "); Put(); Mark(); };
                c.Text.GotKeyboardFocus += delegate { Match m = Regex.Match(c.Text.Text, @"<\?[^>]*>"); if (m.Success) Dispatcher.BeginInvoke(new Action(delegate { c.Text.Select(m.Index, m.Length); }), DispatcherPriority.Input); };
                var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; Action<string, string, bool, Action> tool = (s, tip, on, a) => { var b = new Button { Content = s, ToolTip = tip, Width = 30, Height = 28, Padding = new Thickness(0), Margin = new Thickness(4, 0, 0, 0), IsEnabled = on, Opacity = on ? 1 : .35 }; AutomationProperties.SetName(b, tip); b.Click += delegate { a(); Put(); Deal(); }; tools.Children.Add(b); };
                tool("↑", "Выше", i > 0, delegate { string s = lines[i]; lines[i] = lines[i - 1]; lines[i - 1] = s; }); tool("↓", "Ниже", i < lines.Count - 1, delegate { string s = lines[i]; lines[i] = lines[i + 1]; lines[i + 1] = s; }); tool("✕", "Убрать шаг", true, delegate { lines.RemoveAt(i); });
                var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; mid.Children.Add(c.Text); mid.Children.Add(c.Hint); var row = new DockPanel(); DockPanel.SetDock(c.Disc, Dock.Left); DockPanel.SetDock(tools, Dock.Right); row.Children.Add(c.Disc); row.Children.Add(tools); row.Children.Add(mid);
                cards.Children.Add(new Border { Child = row, Background = Calm, CornerRadius = new CornerRadius(14), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 8, 6) }); dealt.Add(c);
            }
            Mark();
        }
        void Put() { mine = true; steps.Text = string.Join("\r\n", lines); mine = false; }
        // Что уже заполнено, чего не хватает и чем закончился последний запуск.
        void Mark()
        {
            if (cur == null) return; var bad = Step.Review(target.Text, lines); bool first = target.Text.Trim().Length > 0; string gap = first ? Step.Gap(target.Text) : null; int all = lines.Count + (first ? 1 : 0), ready = bad.Count(x => x == null || x[0] == '?') + (first && gap == null ? 1 : 0), shift = first ? 1 : 0;
            Runner.Trace t = Runner.Last; if (t != null && t.Key != Runner.KeyOf(new Template { Name = Title1(cur), Target = target.Text, Steps = steps.Text })) t = null;
            for (int i = 0; i < dealt.Count && i < bad.Count; i++)
            {
                Card c = dealt[i]; string why = bad[i]; bool soft = why != null && why[0] == '?', ok = why == null || soft; int at = i + shift; string sign = ok ? "✓" : "!"; Brush ink = ok ? Cyan : Warm; string say = why == null ? "" : soft ? why.Substring(1) : why;
                if (t != null && at < t.At) { sign = "✓"; ink = Good; say = "Выполнено"; } else if (t != null && at == t.At && t.Running) { sign = "▶"; ink = Brushes.White; say = "Выполняется"; } else if (t != null && at == t.At && t.End != null) { sign = "!"; ink = Warm; say = t.End == "Остановлено" ? "Здесь остановлено" : "Остановилась здесь: " + t.End; } else if (t != null) { sign = (i + 1).ToString(); say = ""; }
                c.Sign.Text = sign; c.Sign.Foreground = ink; c.Disc.Background = ok ? Calm : Mine; c.Hint.Text = say; c.Hint.Foreground = say == "Выполнено" ? Good : soft || !ok || t != null ? Warm : Cyan; c.Hint.Visibility = say.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            int lack = bad.FindIndex(x => x != null && x[0] != '?'); tally.Text = t != null && t.Running ? "Выполняется: шаг " + (t.At + 1) + " из " + t.Count : t != null && t.End == null ? "Выполнено полностью: " + t.Count + " из " + t.Count : t != null ? "Выполнено " + t.At + " из " + t.Count : all == 0 ? "Шаблон пустой" : gap != null ? "Впишите, что открыть: " + gap : ready == all && lines.Count >= 0 ? "Готов к запуску, заполнено " + ready + " из " + all : "Заполнено " + ready + " из " + all + ", нужен шаг " + (lack + 1);
            double k = t != null ? t.Count == 0 ? 0 : (double)t.At / t.Count : all == 0 ? 0 : (double)ready / all; meter.Children.Clear(); meter.ColumnDefinitions.Clear(); meter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(k, GridUnitType.Star) }); meter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - k, GridUnitType.Star) });
            var back = new Border { Background = Calm, CornerRadius = new CornerRadius(3) }; Grid.SetColumnSpan(back, 2); meter.Children.Add(back); meter.Children.Add(new Border { Background = t != null && t.End == null && !t.Running ? Good : k >= 1 ? Cyan : Warm, CornerRadius = new CornerRadius(3) }); AutomationProperties.SetName(meter, tally.Text);
        }
        void Add(string line)
        {
            string t = steps.Text.TrimEnd(); steps.Text = (t.Length > 0 ? t + "\r\n" : "") + line;
            if (steps.Visibility == Visibility.Visible) { steps.CaretIndex = steps.Text.Length; steps.ScrollToEnd(); steps.Focus(); } else Dispatcher.BeginInvoke(new Action(delegate { deck.ScrollToEnd(); if (dealt.Count > 0) dealt[dealt.Count - 1].Text.Focus(); }), DispatcherPriority.Background);
        }
        static string Quote(string f) { return f.Contains(";") || f.Contains(" ") ? "\"" + f + "\"" : f; }
        string[] Ask(string title, string filter, bool many) { var d = new OpenFileDialog { Title = title, Filter = filter, Multiselect = many, DereferenceLinks = false }; return d.ShowDialog(this) == true ? d.FileNames : new string[0]; }
        string Where(string title) { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = title }) return d.ShowDialog(new Holder { Handle = new WindowInteropHelper(this).Handle }) == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null; }
        class Holder : System.Windows.Forms.IWin32Window { public IntPtr Handle { get; set; } }
        // Меню шагов: пути выбираются в обычных окнах Windows, писать их руками не нужно.
        void More(Button at)
        {
            var menu = new ContextMenu { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Top }; menu.Resources.MergedDictionaries.Add(Settings.Skin()); menu.Style = (Style)menu.Resources[typeof(ContextMenu)];
            Action<string, Action> item = (s, a) => { var i = new MenuItem { Header = s }; i.Click += delegate { a(); }; menu.Items.Add(i); };
            Action<string, string> carry = (word, title) => { string[] f = Ask(title, "Все файлы|*.*", true); if (f.Length == 0) return; string to = Where("В какую папку"); if (to != null) Add(string.Join("\r\n", f.Select(x => word + ": " + x + " => " + to))); };
            item("Шаг своими словами", delegate { Add("<? что сделать, например: найди чат Аня и напиши Привет>"); });
            item("Сделать что-то в программе или на сайте", delegate { Add("В программе: <? что сделать, например: найди Анну Петрову и сохрани её аватарку в Изображения>"); });
            item("Открыть сайт", delegate { Add("Открыть: <? адрес сайта, например facebook.com>"); });
            item("Напечатать текст", delegate { Add("Напечатать: <? какой текст>"); });
            item("Нажать клавиши", delegate { Add("Нажать: <? сочетание, например Ctrl+S>"); });
            item("Щёлкнуть кнопку", delegate { Add("Щёлкнуть: <? точная надпись на кнопке>"); });
            item("Открыть несколько программ или файлов", delegate { string[] f = Ask("Что открыть. Чтобы выбрать несколько, держите Ctrl", "Программы и ярлыки|*.exe;*.lnk;*.url;*.bat|Все файлы|*.*", true); if (f.Length > 0) Add("Запустить: " + string.Join("; ", f.Select(Quote))); });
            item("Открыть одну из запущенных программ ▸", delegate { Dispatcher.BeginInvoke(new Action(delegate { Menu(at, (f, d) => Add("Запустить: " + Quote(f))); })); });
            item("Открыть папку", delegate { string d = Where("Какую папку открыть"); if (d != null) Add("Открыть папку: " + d); });
            item("Создать папку", delegate { string d = Where("Где создать папку"); if (d != null) Add("Создать папку: " + d.TrimEnd('\\') + "\\Новая папка {дата}"); });
            item("Скопировать файлы", delegate { carry("Скопировать", "Какие файлы скопировать"); });
            item("Скопировать папку", delegate { string d = Where("Какую папку скопировать"); string to = d == null ? null : Where("В какую папку положить копию"); if (to != null) Add("Скопировать: " + d + " => " + to); });
            item("Переместить файлы", delegate { carry("Переместить", "Какие файлы переместить"); });
            item("Переименовать файл", delegate { string[] f = Ask("Какой файл переименовать", "Все файлы|*.*", false); if (f.Length > 0) Add("Переименовать: " + f[0] + " => " + Path.GetFileNameWithoutExtension(f[0]) + " {дата}" + Path.GetExtension(f[0])); });
            item("Убрать файлы в корзину", delegate { string[] f = Ask("Какие файлы убирать в корзину", "Все файлы|*.*", true); if (f.Length > 0) Add(string.Join("\r\n", f.Select(x => "Удалить: " + x))); });
            item("Подождать", delegate { Add("Подождать: 2"); });
            menu.IsOpen = true;
        }
        // Программы, окна которых сейчас открыты.
        void Menu(Button at, Action<string, string> pick)
        {
            var menu = new ContextMenu { PlacementTarget = at }; menu.Resources.MergedDictionaries.Add(Settings.Skin()); menu.Style = (Style)menu.Resources[typeof(ContextMenu)]; var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Process q in Process.GetProcesses())
                using (q) try
                    {
                        if (q.MainWindowHandle == IntPtr.Zero || q.MainWindowTitle.Length == 0) continue; string f = q.MainModule.FileName; if (f.Equals(Config.Exe, StringComparison.OrdinalIgnoreCase) || f.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0 && !Path.GetFileName(f).Equals("notepad.exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith("ApplicationFrameHost.exe") || !seen.Add(f)) continue;
                        if (f.EndsWith(@"\notepad.exe", StringComparison.OrdinalIgnoreCase)) f = "notepad.exe"; string d = q.MainModule.FileVersionInfo.FileDescription; if (string.IsNullOrWhiteSpace(d)) d = Path.GetFileNameWithoutExtension(f); var i = new MenuItem { Header = d.Replace("_", "__") }; i.Click += delegate { pick(f, d); }; menu.Items.Add(i);
                    }
                    catch (System.ComponentModel.Win32Exception) { } catch (InvalidOperationException) { } // программы администратора и уже закрытые
            if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "Открытых программ не нашлось", IsEnabled = false });
            menu.IsOpen = true;
        }
        void Launch() { Keep(); string bad = Runner.Run(new Template { Name = Title1(cur), Target = cur.Target, Steps = cur.Steps }); if (bad != null) status.Text = bad; }
        void Stop() { if (!busy) return; halted = true; try { if (ai != null) ai.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
        async void Compose()
        {
            string q = wish.Text.Trim(); if (q.Length == 0) { wish.Focus(); return; } if (Ai.Exe() == null) { status.Text = "Программа " + Ai.Name + " на этом компьютере не найдена"; return; }
            var t = cur; busy = true; halted = false; make.Content = "Стоп"; status.Text = Ai.Name + " составляет шаги…"; Ai.Result r;
            string prompt = "Программа: " + (t.Target.Trim().Length > 0 ? t.Target.Trim() : "[не выбрана]") + "\nНынешние шаги:\n" + (t.Steps.Trim().Length > 0 ? t.Steps.Trim() : "[нет]") + "\n\nПросьба: " + q;
            try { r = await Task.Run(() => Ai.Ask(prompt, x => { ai = x; if (halted) x.Kill(); }, Rules)); } catch (Exception ex) { r = new Ai.Result { Text = "Не получилось: " + ex.Message }; }
            busy = false; ai = null; if (closed) return; make.Content = "Составить шаги"; if (cur != t) return;
            if (halted) { status.Text = "Остановлено"; return; } if (!r.Ok) { status.Text = r.NeedLogin ? "Сначала подключите " + Ai.Name + " в окне «Улучшить жизнь»" : r.Text; return; }
            string why = Accept(r.Text); if (why == null) { status.Text = Step.Gap(target.Text + steps.Text) != null ? "Осталось вписать то, чего не хватает: такие шаги отмечены знаком «!»" : "Проверьте шаги и нажмите «Запустить». Если что-то не так, допишите просьбу"; wish.Clear(); } else status.Text = why;
        }
        string Accept(string answer)
        {
            var no = Regex.Match(answer, @"НЕЛЬЗЯ:\s*(.+)", RegexOptions.Singleline); if (no.Success) return no.Groups[1].Value.Trim();
            string to = null, called = null; var l = new List<string>();
            foreach (string s in answer.Replace("```", "").Split('\n').Select(x => x.TrimEnd('\r')).Where(x => x.Trim().Length > 0))
            {
                var m = Regex.Match(s.Trim(), @"^(ПРОГРАММА|НАЗВАНИЕ):\s*(.*)$"); if (!m.Success) { l.Add(s.TrimStart()); continue; }
                if (m.Groups[1].Value == "ПРОГРАММА") to = m.Groups[2].Value.Trim(); else called = m.Groups[2].Value.Trim();
            }
            string text = string.Join("\r\n", l), bad; if (Step.Parse(Regex.Replace(text, @"<\?[^>]*>", "1"), out bad) == null) return "ИИ ответил непонятно, попробуйте сказать иначе. " + bad;
            steps.Text = text; if (target.Text.Trim().Length == 0 && to != null) target.Text = to; if (name.Text.Trim().Length == 0 && called != null) name.Text = called; return null;
        }
    }
}
