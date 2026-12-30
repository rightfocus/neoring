// Токены Claude и Grok: сколько ушло сегодня и за каждое окно лимита, сколько процентов потрачено и когда сброс.
// Токены считаются по записям на этом компьютере: читаются только время и счётчики, тексты разговоров никуда не попадают.
// Проценты и время сброса программы claude и grok сообщают сами, на свой вопрос об остатке: токенов он не тратит. Файлы входа NeoRing не открывает.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    static class Tokens
    {
        public class Sum { public bool Known; /* программа на этом компьютере есть */ public long New, Cached; } // New: прочитано и написано заново, Cached: повторно взято из кэша, стоит намного дешевле
        class Read1 { public long At; public DateTime Day; } // докуда файл уже прочитан
        static readonly object Gate = new object(); static readonly Dictionary<string, Read1> files = new Dictionary<string, Read1>(); static readonly HashSet<string> had = new HashSet<string>();
        // Окно лимита: пять часов, неделя.
        public class Limit { public string Name; public DateTime From, Till; public double Spent; public long Used; }
        class Pack { public bool Known; public long New, Cached; }
        static readonly SortedDictionary<long, Pack> hours = new SortedDictionary<long, Pack>(); static SortedDictionary<long, Pack> turns = new SortedDictionary<long, Pack>(), helped = new SortedDictionary<long, Pack>(); // по минутам: Claude, Grok и та часть Grok, которую ему поручил Claude
        static bool hasC, hasG; static volatile List<Limit> limC = new List<Limit>(), limG = new List<Limit>(); static int busy, asking; static DateTime asked, askedLimits;
        public static event Action Changed; // приходит из фонового потока
        public static Sum Claude { get { return Today(hours, hasC); } }
        public static Sum Grok { get { return Today(turns, hasG); } }
        public static List<Limit> ClaudeLimits { get { return Fill(limC, () => hours); } }
        public static List<Limit> GrokLimits { get { return Fill(limG, () => turns); } }
        // Задания, которые Claude передал Grok. Узнаём по рабочей папке: временная папка Claude или папка grok-tasks.
        public static bool FromClaude(string folder) { return Regex.IsMatch(folder, @"[\\/]Temp[\\/]claude[\\/]|[\\/]grok-tasks([\\/]|\z)", RegexOptions.IgnoreCase); }
        // «сегодня 412 тыс., за неделю 3,1 млн токенов». Пусто, если заданий не было. Счёт тот же, что в строке «потрачено».
        public static string TaskLine()
        {
            Limit w = GrokLimits.FirstOrDefault(); DateTime from = w != null ? w.From : DateTime.Now.AddDays(-7); long day = 0, all = 0; lock (Data) foreach (var x in helped) { long n = x.Value.New + x.Value.Cached; if (x.Key >= Minute(from)) all += n; if (x.Key >= Minute(DateTime.Now.Date)) day += n; }
            return all + day == 0 ? "" : "сегодня " + Big(day) + ", за " + (w != null && w.Name == "Месяц" ? "месяц " : "неделю ") + Big(Math.Max(all, day)) + " токенов";
        }
        static readonly object Data = new object(); // отдельно от Gate: первый подсчёт долгий, и кольцо его не ждёт
        static long Minute(DateTime t) { return t.Ticks / TimeSpan.TicksPerMinute; }
        static Sum Today(SortedDictionary<long, Pack> l, bool known) { lock (Data) { var r = new Sum { Known = known }; long from = Minute(DateTime.Now.Date); foreach (var x in l) if (x.Key >= from) { r.New += x.Value.New; r.Cached += x.Value.Cached; } return r; } }
        static List<Limit> Fill(List<Limit> what, Func<SortedDictionary<long, Pack>> from) // после сброса прежние проценты уже неверны
        {
            lock (Data) { var l = from(); return what.Where(x => x.Till > DateTime.Now).Select(x => new Limit { Name = x.Name, From = x.From, Till = x.Till, Spent = x.Spent, Used = l.Where(m => m.Key >= Minute(x.From)).Sum(m => m.Value.New + m.Value.Cached) }).ToList(); }
        }
        static void Put(SortedDictionary<long, Pack> l, DateTime t, long fresh, long cached) { lock (Data) { Pack p; long m = Minute(t); if (!l.TryGetValue(m, out p)) l[m] = p = new Pack(); p.New += fresh; p.Cached += cached; } }

        // Зовут, когда открывается кольцо. Считает в фоне и не чаще раза в 20 секунд.
        public static void Refresh()
        {
            Ask();
            if ((DateTime.UtcNow - asked).TotalSeconds < 20 || Interlocked.Exchange(ref busy, 1) == 1) return; asked = DateTime.UtcNow;
            var t = new Thread(delegate()
            {
                try { string was = Mark(); Count(ClaudeCode.Home, GrokBuild.Home); if (was != Mark()) { var c = Changed; if (c != null) c(); } }
                catch (Exception) { } // прежние числа остаются
                finally { Interlocked.Exchange(ref busy, 0); }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; t.Start();
        }
        // Для кольца на телефоне. Считает сразу: на обычном дне это доли секунды.
        public static D Phone(string act)
        {
            if (act != "list") throw new InvalidOperationException("Эта версия NeoRing так не умеет."); Ask();
            if ((DateTime.UtcNow - asked).TotalSeconds >= 5) { asked = DateTime.UtcNow; string was = Mark(); Count(ClaudeCode.Home, GrokBuild.Home); if (was != Mark()) { var c = Changed; if (c != null) c(); } }
            var l = new List<D>(); Action<string, Sum> add = (n, s) => { if (s.Known) l.Add(new D { { "name", n }, { "text", Say(s.New) }, { "count", s.New }, { "cached", s.Cached }, { "tasks", n == "Grok" ? TaskLine() : "" }, { "limits", (n == "Grok" ? GrokLimits : ClaudeLimits).Select(x => (object)new D { { "title", Title(x) }, { "spent", SpentLine(x, n) }, { "left", LeftLine(x) }, { "percent", x.Spent } }).ToArray() } }); }; add("Claude", Claude); add("Grok", Grok);
            return new D { { "items", l } };
        }
        static string Mark() { Sum a = Claude, b = Grok; return a.Known + "," + a.New + "," + b.Known + "," + b.New + "," + TaskLine(); }
        const int Keep = 9; // дней: недельное окно с запасом
        public static void Count(string claudeHome, string grokHome)
        {
            lock (Gate)
            {
                DateTime since = DateTime.Now.Date.AddDays(-Keep); lock (Data) foreach (long old in hours.Keys.TakeWhile(m => m < Minute(since)).ToList()) hours.Remove(old);
                try { CountClaude(Path.Combine(claudeHome, "projects"), since); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                try { CountGrok(Path.Combine(grokHome, "sessions"), since); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 500 }; } }
        static long N(D d, string k) { object v; if (d == null || !d.TryGetValue(k, out v) || v == null) return 0; try { return Math.Max(0, Convert.ToInt64(v, CultureInfo.InvariantCulture)); } catch (Exception) { return 0; } }
        static D Of(D d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v as D : null; }
        static string S(D d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v as string ?? "" : ""; }
        // Grok пишет девять знаков после запятой, .NET понимает семь.
        static DateTime? When(string s) { DateTimeOffset t; return DateTimeOffset.TryParse(Regex.Replace(s, @"(\.\d{7})\d+", "$1"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out t) ? t.LocalDateTime : (DateTime?)null; }

        // ---- Claude: строка на каждый ответ, один ответ бывает разбит на несколько строк с одинаковым номером ----
        static void CountClaude(string root, DateTime today)
        {
            if (!Directory.Exists(root)) return; hasC = true;
            foreach (string f in Directory.EnumerateFiles(@"\\?\" + Path.GetFullPath(root), "*.jsonl", SearchOption.AllDirectories))
                try { var i = new FileInfo(f); if (i.LastWriteTime >= today) Follow(f, i.Length, today); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static void Follow(string f, long size, DateTime today)
        {
            Read1 r; if (!files.TryGetValue(f, out r) || r.At > size) files[f] = r = new Read1 { At = Start(f, size, today) }; if (r.At == size) return;
            using (var s = Open(f)) { s.Position = r.At; r.At = Lines(s, line => { One(line, today); return true; }); }
        }
        static FileStream Open(string f) { return new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan); }
        // Переписки растут до сотен мегабайт. Сегодняшнее всегда в конце, поэтому идём назад, пока не встретим вчерашнее.
        const int Step = 4 << 20;
        static long Start(string f, long size, DateTime today)
        {
            using (var s = Open(f)) for (long at = size - Step; at > 0; at -= Step)
            {
                s.Position = at; DateTime? first = null; bool head = true;
                Lines(s, line => { if (head) { head = false; return true; } Match m = Stamp.Match(line); if (m.Success) first = When(m.Groups[1].Value); return first == null; });
                if (first != null && first < today) return at;
            }
            return 0;
        }
        static readonly Regex Stamp = new Regex("\"timestamp\":\"([0-9T:.Z+-]{19,40})\"");
        // Отдаёт строки, пока их просят. Возвращает место после последней целой строки: недописанную прочитаем в следующий раз.
        static long Lines(Stream s, Func<string, bool> take)
        {
            long done = s.Position; var b = new byte[1 << 16]; var m = new MemoryStream(); int n;
            while ((n = s.Read(b, 0, b.Length)) > 0)
                for (int from = 0; from < n;)
                {
                    int i = Array.IndexOf(b, (byte)10, from, n - from), len = (i < 0 ? n : i) - from; m.Write(b, from, len); from += len + 1; if (i < 0) break;
                    done += m.Length + 1; string line = Encoding.UTF8.GetString(m.GetBuffer(), 0, (int)m.Length); if (m.Capacity > 8 << 20) m = new MemoryStream(); else m.SetLength(0); if (!take(line)) return done;
                }
            return done;
        }
        static void One(string line, DateTime today)
        {
            if (line.IndexOf("\"usage\":{", StringComparison.Ordinal) < 0 || line.IndexOf("\"assistant\"", StringComparison.Ordinal) < 0) return;
            D o; try { o = Json.DeserializeObject(line) as D; } catch (ArgumentException) { return; } catch (InvalidOperationException) { return; }
            D m = Of(o, "message"), u = Of(m, "usage"); DateTime? t = When(S(o, "timestamp")); if (u == null || t == null || t < today) return;
            string id = S(m, "id"); if (id.Length == 0) id = S(o, "uuid"); if (!had.Add(id)) return; // та же запись бывает и в продолжении сессии
            Put(hours, t.Value, N(u, "input_tokens") + N(u, "cache_creation_input_tokens") + N(u, "output_tokens"), N(u, "cache_read_input_tokens"));
        }

        // ---- Grok: итоги каждого законченного ответа лежат рядом с сессией ----
        static void CountGrok(string root, DateTime today)
        {
            if (!Directory.Exists(root)) return; var r = new SortedDictionary<long, Pack>(); var h = new SortedDictionary<long, Pack>(); hasG = true; int cut = (@"\\?\" + Path.GetFullPath(root)).TrimEnd('\\').Length + 1;
            foreach (string f in Directory.EnumerateFiles(@"\\?\" + Path.GetFullPath(root), "usage.json", SearchOption.AllDirectories))
                try
                {
                    if (File.GetLastWriteTime(f) < today) continue; D o; using (var s = new StreamReader(Open(f), Encoding.UTF8)) o = Json.DeserializeObject(s.ReadToEnd()) as D; object l; if (o == null || !o.TryGetValue("turns", out l) || !(l is object[])) continue;
                    bool mine = FromClaude(Uri.UnescapeDataString(f.Substring(cut).Split('\\')[0])); foreach (D t in ((object[])l).OfType<D>()) { DateTime? at = When(S(t, "endedAt")); if (at == null || at < today) continue; long old = N(t, "cachedReadTokens"); Put(r, at.Value, Math.Max(0, N(t, "inputTokens") + N(t, "outputTokens") - old), old); if (mine) Put(h, at.Value, Math.Max(0, N(t, "inputTokens") + N(t, "outputTokens") - old), old); }
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { } catch (InvalidOperationException) { } // Grok как раз пишет
            lock (Data) { turns = r; helped = h; }
        }

        // ---- лимиты: спрашиваем сами программы, не чаще раза в три минуты ----
        static void Ask()
        {
            if ((DateTime.UtcNow - askedLimits).TotalMinutes < 3 || Interlocked.Exchange(ref asking, 1) == 1) return; askedLimits = DateTime.UtcNow;
            new Thread(delegate()
            {
                try
                {
                    var ways = new[] { new Thread(delegate() { var l = Quiet(AskClaude); if (l != null) limC = l; }), new Thread(delegate() { var l = Quiet(AskGrok); if (l != null) limG = l; }) }; foreach (var w in ways) { w.IsBackground = true; w.Start(); } foreach (var w in ways) w.Join();
                    var c = Changed; if (c != null) c();
                }
                finally { Interlocked.Exchange(ref asking, 0); }
            }) { IsBackground = true }.Start();
        }
        static List<Limit> Quiet(Func<List<Limit>> f) { try { return f(); } catch (Exception) { return null; } } // не ответили: остаётся прежнее, пока не пройдёт сброс
        static string Talk(string who, string args, string first, Func<string, Action<string>, bool> line)
        {
            string exe = Ai.Exe(who); if (exe == null) return null; var all = new StringBuilder(); ProcessStartInfo si = Ai.Hidden(args, who); si.RedirectStandardInput = si.RedirectStandardOutput = si.RedirectStandardError = true; si.UseShellExecute = false; si.StandardOutputEncoding = new UTF8Encoding(false); si.WorkingDirectory = Path.GetTempPath();
            using (var p = Process.Start(si)) using (new Timer(delegate { try { p.Kill(); } catch (Exception) { } }, null, 25000, Timeout.Infinite))
            {
                p.ErrorDataReceived += delegate { }; p.BeginErrorReadLine(); Action<string> send = x => { byte[] b = new UTF8Encoding(false).GetBytes(x + "\n"); p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Flush(); }; send(first); if (line == null) p.StandardInput.Close();
                string s; while ((s = p.StandardOutput.ReadLine()) != null) { if (line != null && !line(s, send)) { all.Append(s); break; } if (line == null) all.Append(s).Append('\n'); } try { if (line != null) p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } return all.ToString();
            }
        }
        static List<Limit> AskClaude() { string s = Talk("claude", "-p --output-format json --no-session-persistence --strict-mcp-config", "/usage", null); if (s == null) return null; D d = Json.DeserializeObject(s) as D; return ReadClaude(S(d, "result"), DateTime.Now); }
        static List<Limit> AskGrok()
        {
            string s = Talk("grok", "agent --no-leader stdio", "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":1,\"clientCapabilities\":{\"fs\":{\"readTextFile\":false,\"writeTextFile\":false},\"terminal\":false}}}", (x, send) => { string id = Id(x); if (id == "1") send("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"_x.ai/billing\",\"params\":{}}"); return id != "2"; }); return string.IsNullOrEmpty(s) ? null : ReadGrok(s);
        }
        static string Id(string x) { try { D d = Json.DeserializeObject(x) as D; object v; return d != null && !d.ContainsKey("method") && d.TryGetValue("id", out v) && v != null ? v.ToString() : ""; } catch (ArgumentException) { return ""; } }
        // «Current session: 13% used · … · resets Dec 27, 5:50am (Europe/Kyiv)». Время там местное.
        public static List<Limit> ReadClaude(string text, DateTime now)
        {
            var l = new List<Limit>(); foreach (Match m in Regex.Matches(text ?? "", @"Current (session|week \(all models\)): ([\d.]+)% used[^\n]*?resets ([^\n(]+)"))
            {
                DateTime t; string w = m.Groups[3].Value.Trim(); double pc; bool day = Regex.IsMatch(w, "^[A-Z][a-z]{2} "); if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out pc) || !DateTime.TryParseExact(day ? now.Year + " " + w : now.ToString("yyyy MMM d, ", CultureInfo.InvariantCulture) + w, new[] { "yyyy MMM d, h:mmtt", "yyyy MMM d, htt" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                if (day && t < now.AddDays(-30)) t = t.AddYears(1); if (!day && t < now) t = t.AddDays(1); bool five = m.Groups[1].Value == "session"; l.Add(new Limit { Name = five ? "5 часов" : "7 дней", Till = t, From = five ? t.AddHours(-5) : t.AddDays(-7), Spent = pc });
            }
            return l.Count == 0 ? null : l;
        }
        public static List<Limit> ReadGrok(string line)
        {
            D c = Of(Of(Json.DeserializeObject(line) as D, "result"), "config"), p = Of(c, "currentPeriod"); object v; if (p == null || !c.TryGetValue("creditUsagePercent", out v) || v == null) return null; DateTime? a = When(S(p, "start")), z = When(S(p, "end")); if (a == null || z == null) return null; double days = (z.Value - a.Value).TotalDays;
            return new List<Limit> { new Limit { Name = Math.Abs(days - 7) < .1 ? "Неделя" : days > 27 && days < 32 ? "Месяц" : Math.Round(days) + " дн.", From = a.Value, Till = z.Value, Spent = Convert.ToDouble(v, CultureInfo.InvariantCulture) } };
        }
        static string Span(TimeSpan t) { return t.TotalDays >= 1 ? (int)t.TotalDays + " д " + t.Hours + " ч" : t.TotalHours >= 1 ? t.Hours + " ч " + t.Minutes + " мин" : Math.Max(1, t.Minutes) + " мин"; }
        static string Pc(double v) { return v.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")) + "%"; }
        public static string Title(Limit x) { return x.Name + ", сброс через " + Span(x.Till - DateTime.Now) + " (" + x.Till.ToString("dd.MM HH:mm") + ")"; }
        public static string SpentLine(Limit x, string who) { return "потрачено " + Pc(x.Spent) + ", в " + (who == "Grok" ? "CLI " : "Claude Code ") + Big(x.Used) + " токенов"; }
        // Сколько это в токенах, видно только по уже потраченному. Пока не набрался процент, гадать не на чём.
        public static string LeftLine(Limit x) { double left = Math.Max(0, 100 - x.Spent); return "осталось " + Pc(left) + (x.Spent >= 1 && x.Used > 0 ? ", примерно " + Big((long)(x.Used / x.Spent * left)) + " токенов" : ""); }
        // Три значащие цифры: 1,42 млн, 44,5 млн, 697 млн, 8,72 млрд.
        public static string Big(long n) { var ru = CultureInfo.GetCultureInfo("ru-RU"); if (n < 1000) return n.ToString(ru); double v = n; int k = 0; while (v >= 999.5 && k < 3) { v /= 1000; k++; } return v.ToString(v < 9.995 ? "0.##" : v < 99.95 ? "0.#" : "0", ru) + new[] { "", " тыс.", " млн", " млрд" }[k]; }

        public static string Say(long n)
        {
            var ru = CultureInfo.GetCultureInfo("ru-RU"); if (n < 1000) return n.ToString(ru); if (n < 999500) return (n / 1000.0).ToString(n < 9950 ? "0.#" : "0", ru) + " тыс."; return (n / 1000000.0).ToString(n < 99500000 ? "0.#" : "0", ru) + " млн";
        }
    }
}
