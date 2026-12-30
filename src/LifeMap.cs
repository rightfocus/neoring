// Карта жизни: самочувствие, сон, шаги, время в телефоне и траты по дням, рядом друг с другом, и честные выводы из этих цифр.
// Итоги дня зашифрованы учётной записью Windows и хранятся, пока человек их не удалит. Подробности по программам PhoneLog хранит 30 дней.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    // Итог одного дня. Steps и Sleep лежат по телефонам, чтобы два телефона не складывались.
    class DaySum
    {
        public long Phone, Night, NightFrom, NightTo; public int Times; public List<string[]> Top = new List<string[]>(); public Dictionary<string, int> Steps = new Dictionary<string, int>(); public Dictionary<string, List<long[]>> Sleep = new Dictionary<string, List<long[]>>();
        public int? Walked { get { return Steps.Count == 0 ? (int?)null : Steps.Values.Max(); } }
        public long? Slept { get { return Sleep.Count == 0 ? (long?)null : Sleep.Values.Max(l => l.Sum(x => x[1] - x[0])); } }
        // Самый длинный отрезок: когда уснули и когда проснулись.
        public long[] Main { get { var l = Sleep.Values.OrderByDescending(x => x.Sum(y => y[1] - y[0])).FirstOrDefault(); return l == null ? null : l.OrderByDescending(x => x[1] - x[0]).FirstOrDefault(); } }
    }

    static class LifeLog
    {
        static readonly string FilePath = Path.Combine(PhoneLog.Dir, "days.life"); static readonly byte[] Salt = Encoding.UTF8.GetBytes("NeoRing.Life.1"); static readonly object Gate = new object();
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; static Dictionary<string, DaySum> days; public static event Action Changed; // приходит из потока связи
        static string Key(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        static string S(D q, string k) { object v; return q.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
        static Exception No(string s) { return new InvalidOperationException(s); }
        static Dictionary<string, DaySum> Days
        {
            get
            {
                if (days != null) return days; if (!File.Exists(FilePath)) return days = new Dictionary<string, DaySum>();
                try { return days = Json.Deserialize<Dictionary<string, DaySum>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Salt, DataProtectionScope.CurrentUser))) ?? new Dictionary<string, DaySum>(); }
                catch (Exception ex) { throw No("Итоги дней не прочитались: " + ex.Message); } // не затираем историю, которую не смогли прочитать
            }
        }
        static void Change(DateTime day, Action<DaySum> a)
        {
            lock (Gate)
            {
                var all = Days; DaySum d; string k = Key(day); bool had = all.TryGetValue(k, out d); string was = had ? Json.Serialize(d) : ""; var n = had ? Json.Deserialize<DaySum>(was) : new DaySum(); a(n); if (Json.Serialize(n) == was) return; all[k] = n;
                try
                {
                    Directory.CreateDirectory(PhoneLog.Dir); string tmp = FilePath + ".tmp"; File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Serialize(all)), Salt, DataProtectionScope.CurrentUser)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                }
                catch (Exception) { days = null; throw; }
            }
            var c = Changed; if (c != null) c();
        }
        public static DaySum Day(DateTime day) { DaySum d; lock (Gate) return Days.TryGetValue(Key(day), out d) ? d : null; }
        public static bool Any { get { lock (Gate) return Days.Count > 0; } }
        public static DateTime? First { get { lock (Gate) return Days.Count == 0 ? (DateTime?)null : DateTime.ParseExact(Days.Keys.Min(), "yyyy-MM-dd", CultureInfo.InvariantCulture); } }
        public static void Forget() { lock (Gate) { File.Delete(FilePath); days = null; } var c = Changed; if (c != null) c(); }
        // Телефон прислал программы за день: пересчитать его итог.
        public static void Usage(DateTime day)
        {
            var l = PhoneLog.Day(day); if (l.Count == 0) return; Saver.DayFacts f = Saver.Facts(day);
            var top = l.GroupBy(x => x.App).Select(g => new { g.First().Name, Sum = g.Sum(x => x.Span) }).OrderByDescending(x => x.Sum).Take(3).Select(x => new[] { x.Name, x.Sum.ToString(CultureInfo.InvariantCulture) }).ToList();
            Change(day, d => { d.Phone = f.Total; d.Times = f.Times; d.Night = f.Night; d.NightFrom = f.Night > 0 ? Reminder.Ms(f.NightFrom.ToUniversalTime()) : 0; d.NightTo = f.Night > 0 ? Reminder.Ms(f.NightTo.ToUniversalTime()) : 0; d.Top = top; });
        }
        // Шаги и сон. Нет поля: телефон этого не знает, прежнее не трогаем.
        public static D Phone(string act, D q)
        {
            if (act != "put") throw No("Эта версия NeoRing так не умеет."); DateTime day; string id = S(q, "device"), key = S(q, "day"); if (!Regex.IsMatch(id, "^[0-9a-f]{8,32}$") || !DateTime.TryParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) throw No("Не поняла данные телефона.");
            if (day > DateTime.Now.Date.AddDays(1) || day < DateTime.Now.Date.AddYears(-10)) return null; int steps; bool walk = int.TryParse(S(q, "steps"), out steps) && steps >= 0 && steps <= 200000; object o; List<long[]> sleep = null; q.TryGetValue("sleep", out o); var items = o as System.Collections.IEnumerable;
            if (items != null && !(o is string))
            {
                var l = new List<long[]>(); foreach (object i in items) { var x = i as D; long a, b; if (x != null && long.TryParse(S(x, "from"), out a) && long.TryParse(S(x, "to"), out b) && a > 0 && b > a && b - a <= 86400000L && b < 4102444800000L && l.Count < 200) l.Add(new[] { a, b }); }
                sleep = new List<long[]>(); foreach (long[] x in l.OrderBy(x => x[0])) { long[] p = sleep.LastOrDefault(); if (p != null && x[0] <= p[1]) p[1] = Math.Max(p[1], x[1]); else sleep.Add(x); } // один сон могут записать и часы, и телефон
                if (sleep.Sum(x => x[1] - x[0]) > 86400000L) sleep = null;
            }
            if (walk || sleep != null) Change(day, d => { if (walk) d.Steps[id] = steps; if (sleep != null) { if (sleep.Count == 0) d.Sleep.Remove(id); else d.Sleep[id] = sleep; } }); return null;
        }
    }

    // Точка карты: день или месяц. null: данных нет, это не ноль.
    class LifePoint { public DateTime Date; public string Name; public double?[] V = new double?[5]; public bool Guess; public DaySum Sum; public List<Feeling> Notes = new List<Feeling>(); } // V: сон в часах, шаги, телефон в часах, траты, самочувствие от 1 до 5; Guess: вместо сна ночь без телефона

    static class LifeMap
    {
        public static readonly string[] Lanes = { "Сон", "Шаги", "Телефон", "Траты", "Самочувствие" };
        public static List<LifePoint> Days(int count)
        {
            DateTime now = DateTime.Now.Date; var r = new List<LifePoint>(); var felt = FeelStore.Load().GroupBy(x => x.Day).ToDictionary(g => g.Key, g => g.OrderBy(x => x.At).ToList()); var spent = new Dictionary<DateTime, long>(); DateTime? first = null;
            if (Config.Money) { List<Entry> l = MoneyStore.Load().Where(x => x.Live && x.Day.HasValue && x.Day.Value <= now).ToList(); foreach (Entry x in l) { if (first == null || x.Day.Value < first) first = x.Day.Value; if (x.Kind == "out") { long had; spent.TryGetValue(x.Day.Value, out had); spent[x.Day.Value] = had + x.Cents; } } }
            for (int i = count - 1; i >= 0; i--)
            {
                DateTime d = now.AddDays(-i); var p = new LifePoint { Date = d, Name = d.ToString("d MMMM, dddd", Saver.Ru), Sum = LifeLog.Day(d) }; r.Add(p); long m; if (first.HasValue && d >= first) p.V[3] = spent.TryGetValue(d, out m) ? m / 100.0 : 0; List<Feeling> f; if (felt.TryGetValue(d, out f)) { p.Notes = f; if (f.Any(x => x.Mood > 0)) p.V[4] = f.Where(x => x.Mood > 0).Average(x => x.Mood); } if (p.Sum == null) continue;
                if (p.Sum.Slept.HasValue) p.V[0] = p.Sum.Slept.Value / 3600000.0; else if (p.Sum.Night > 0) { p.V[0] = p.Sum.Night / 3600000.0; p.Guess = true; } if (p.Sum.Walked.HasValue) p.V[1] = p.Sum.Walked.Value; if (p.Sum.Phone > 0) p.V[2] = p.Sum.Phone / 3600000.0;
            }
            return r;
        }
        // Месяцы: в среднем за день, для трат сумма. Незаконченный сегодняшний день среднее не портит.
        public static List<LifePoint> Months(List<LifePoint> days)
        {
            DateTime now = DateTime.Now.Date; return days.GroupBy(x => new DateTime(x.Date.Year, x.Date.Month, 1)).OrderBy(g => g.Key).Select(g =>
            {
                var p = new LifePoint { Date = g.Key, Name = g.Key.ToString("MMMM yyyy", Saver.Ru) }; for (int k = 0; k < 5; k++) { int i = k; var v = g.Where(x => x.V[i].HasValue && (i > 2 || i == 0 && !x.Guess || i > 0 && x.Date < now)).Select(x => x.V[i].Value).ToList(); if (v.Count > 0) p.V[k] = k == 3 ? v.Sum() : v.Average(); } return p;
            }).Reverse().Take(12).Reverse().ToList();
        }
        public static string Say(int lane, double? v, string sign, bool month = false)
        {
            if (!v.HasValue) return "нет данных"; if (lane == 1) return Saver.Form((long)Math.Round(v.Value), "шаг", "шага", "шагов"); if (lane == 4) return (Math.Round(v.Value, 1) % 1 == 0 ? FeelStore.Moods[(int)Math.Round(v.Value) - 1].ToLowerInvariant() + ", " : "") + v.Value.ToString("0.#", Saver.Ru) + " из 5"; if (lane == 3) return MoneyStore.Say((long)Math.Round(v.Value * 100), sign); return Saver.Hm((long)(v.Value * 3600000));
        }
        // ---- выводы ----
        static double Mean(List<double> l) { return l.Average(); }
        static double Var(List<double> l) { double m = l.Average(); return l.Sum(x => (x - m) * (x - m)) / (l.Count - 1); }
        // Разница больше обычного разброса и заметна в жизни. Иначе молчим.
        public static bool Real(List<double> a, List<double> b) { if (a.Count < 6 || b.Count < 6) return false; double x = Mean(a), y = Mean(b), e = Math.Sqrt(Var(a) / a.Count + Var(b) / b.Count); return Math.Abs(x - y) >= .15 * Math.Max(Math.Abs(x), Math.Abs(y)) && Math.Abs(x - y) > 0 && (e == 0 || Math.Abs(x - y) / e >= 2.6); }
        class Pair { public int X, Y, Next; public string Low, High, What; }
        public static List<string> Findings(List<LifePoint> all, string sign)
        {
            var r = new List<string>(); DateTime now = DateTime.Now.Date; var days = all.Where(x => x.Date < now).OrderBy(x => x.Date).ToList(); Func<LifePoint, int, double?> val = (p, i) => i == 0 && p.Guess ? null : p.V[i];
            // Последние две недели против предыдущих двух.
            string[] what = { "Сон", "Шаги", "Время в телефоне", "Траты за день", "Самочувствие" };
            for (int i = 0; i < 5; i++)
            {
                int k = i; var a = days.Where(x => x.Date >= now.AddDays(-14)).Select(x => val(x, k)).Where(x => x.HasValue).Select(x => x.Value).ToList(); var b = days.Where(x => x.Date < now.AddDays(-14) && x.Date >= now.AddDays(-28)).Select(x => val(x, k)).Where(x => x.HasValue).Select(x => x.Value).ToList();
                if (Real(a, b)) r.Add(what[i] + ": за последние две недели в среднем " + Say(i, Mean(a), sign) + ", за две недели до этого " + Say(i, Mean(b), sign) + ".");
            }
            Pair[] pairs = {
                new Pair { X = 0, Y = 4, Low = "После короткого сна", High = "после долгого", What = "ваше самочувствие было в среднем" }, new Pair { X = 1, Y = 4, Low = "В дни, когда шагов было мало", High = "когда много", What = "ваше самочувствие было в среднем" }, new Pair { X = 2, Y = 4, Low = "Когда телефона было мало", High = "когда много", What = "ваше самочувствие было в среднем" }, new Pair { X = 4, Y = 3, Low = "Когда вам было хуже", High = "когда лучше", What = "вы тратили за день в среднем" }, new Pair { X = 4, Y = 0, Next = 1, Low = "После дня, когда вам было хуже", High = "когда лучше", What = "вы спали в среднем" },
                new Pair { X = 0, Y = 3, Low = "После короткого сна", High = "после долгого", What = "вы тратили за день в среднем" }, new Pair { X = 0, Y = 2, Low = "После короткого сна", High = "после долгого", What = "проводили в телефоне в среднем" }, new Pair { X = 0, Y = 1, Low = "После короткого сна", High = "после долгого", What = "проходили в среднем" },
                new Pair { X = 2, Y = 3, Low = "Когда телефона было мало", High = "когда много", What = "вы тратили за день в среднем" }, new Pair { X = 2, Y = 1, Low = "Когда телефона было мало", High = "когда много", What = "вы проходили в среднем" },
                new Pair { X = 2, Y = 0, Next = 1, Low = "После дня, когда телефона было мало", High = "когда много", What = "вы спали в среднем" }, new Pair { X = 1, Y = 0, Next = 1, Low = "После дня, когда шагов было мало", High = "когда много", What = "вы спали в среднем" } };
            foreach (Pair p in pairs)
            {
                var both = new List<double[]>(); foreach (LifePoint x in days) { LifePoint y = p.Next == 0 ? x : days.FirstOrDefault(z => z.Date == x.Date.AddDays(1)); if (y == null) continue; double? u = val(x, p.X), v = val(y, p.Y); if (u.HasValue && v.HasValue) both.Add(new[] { u.Value, v.Value }); }
                if (both.Count < 14) continue; both = both.OrderBy(x => x[0]).ToList(); int n = Math.Max(6, both.Count / 3); var lo = both.Take(n).ToList(); var hi = both.Skip(both.Count - n).ToList(); List<double> a = lo.Select(x => x[1]).ToList(), b = hi.Select(x => x[1]).ToList(); if (!Real(a, b) || lo.Last()[0] >= hi[0][0]) continue;
                r.Add(p.Low + " (" + Say(p.X, lo.Average(x => x[0]), sign) + ") " + p.What + " " + Say(p.Y, Mean(a), sign) + ", " + p.High + " (" + Say(p.X, hi.Average(x => x[0]), sign) + ") " + Say(p.Y, Mean(b), sign) + ". Сравнила по " + n + " дней.");
            }
            string[] rest = { "спите", "проходите", "проводите в телефоне", "тратите за день", "" };
            for (int i = 0; i < 5; i++)
            {
                int k = i; Func<LifePoint, bool> off = x => x.Date.DayOfWeek == DayOfWeek.Saturday || x.Date.DayOfWeek == DayOfWeek.Sunday; var a = days.Where(x => off(x) && val(x, k).HasValue).Select(x => val(x, k).Value).ToList(); var b = days.Where(x => !off(x) && val(x, k).HasValue).Select(x => val(x, k).Value).ToList();
                if (Real(a, b)) r.Add(i == 4 ? "Самочувствие в выходные в среднем " + Say(i, Mean(a), sign) + ", в будни " + Say(i, Mean(b), sign) + "." : "В выходные вы " + rest[i] + " в среднем " + Say(i, Mean(a), sign) + ", в будни " + Say(i, Mean(b), sign) + ".");
            }
            return r;
        }
        public const string Rules = "Ты честный и бережный помощник, который разбирает цифры и заметки о жизни человека: самочувствие, сон, шаги, время в телефоне и траты по дням. Говори прямо, как есть, без приукрашивания и без стыда. Отвечай на языке пользователя простыми словами, без разметки Markdown, списки начинай с тире. "
            + "Опирайся только на присланное, называй их и число дней. Совпадение не выдавай за причину. Если данных мало или вывод ненадёжный, так и скажи. Прочерк значит, что данных нет, это не ноль. Не ставь диагнозов, не угадывай пол человека, не советуй вложения и кредиты. "
            + "Ответ: что видно, что важнее всего изменить и почему, один посильный шаг на эту неделю и как через неделю понять, помогло ли. Если похоже на серьёзные трудности со сном, силами или деньгами, мягко предложи поговорить с врачом или близким человеком. Если в заметках есть мысли навредить себе, начни с поддержки и предложи обратиться за срочной помощью прямо сейчас.";
        public static string Story(List<LifePoint> days, string sign)
        {
            var b = new StringBuilder("Сегодня " + DateTime.Now.ToString("d MMMM yyyy, dddd", Saver.Ru) + ", этот день ещё не закончился.\nДень; сон; ночь без телефона, если сон не измерялся; шаги; время в телефоне; траты; самочувствие от 1 до 5\n");
            foreach (LifePoint x in days.Where(x => x.V.Any(v => v.HasValue))) b.Append(x.Date.ToString("dd.MM ddd", Saver.Ru)).Append("; ").Append(x.V[0].HasValue && !x.Guess ? Say(0, x.V[0], sign) : "-").Append("; ").Append(x.V[0].HasValue && x.Guess ? Say(0, x.V[0], sign) : "-").Append("; ").Append(x.V[1].HasValue ? ((long)x.V[1].Value).ToString() : "-").Append("; ").Append(x.V[2].HasValue ? Say(2, x.V[2], sign) : "-").Append("; ").Append(x.V[3].HasValue ? Say(3, x.V[3], sign) : "-").Append("; ").Append(x.V[4].HasValue ? x.V[4].Value.ToString("0.#", Saver.Ru) : "-").Append("\n");
            var notes = new List<string>(); int size = 0; foreach (Feeling n in days.SelectMany(x => x.Notes).Where(x => x.Text.Length > 0).OrderByDescending(x => x.At)) { string s = PhoneLog.At(n.At).ToString("dd.MM") + (n.Mood > 0 ? ", " + FeelStore.Moods[n.Mood - 1].ToLowerInvariant() : "") + (n.Tags.Count > 0 ? " [" + string.Join(", ", n.Tags) + "]" : "") + ": " + (n.Text.Length > 600 ? n.Text.Substring(0, 600) + "…" : n.Text); if ((size += s.Length) > 16000) break; notes.Insert(0, s); }
            if (notes.Count > 0) b.Append("\nЗаметки человека:\n").Append(string.Join("\n", notes)).Append("\n");
            var f = Findings(days, sign); if (f.Count > 0) b.Append("\nЧто посчитала программа:\n- ").Append(string.Join("\n- ", f)).Append("\n"); return b.ToString();
        }
    }

    // Пять дорожек с общей шкалой дней. У каждой своя мера, поэтому они не лежат на одной оси.
    class LifeChart : FrameworkElement
    {
        static readonly int[] Order = { 4, 0, 1, 2, 3 }; const double Head = 22, Lane = 50, Foot = 22; List<LifePoint> l = new List<LifePoint>(); string sign = "₴"; bool months; int hover = -1; public int Picked = -1; public event Action Chosen; readonly ToolTip tip = new ToolTip { Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse, HorizontalOffset = 14, VerticalOffset = 14 };
        public LifeChart() { Height = 5 * (Head + Lane) + Foot; Focusable = true; FocusVisualStyle = null; tip.PlacementTarget = this; Unloaded += delegate { tip.IsOpen = false; }; }
        public void Show(List<LifePoint> points, string s, bool byMonth) { l = points; sign = s; months = byMonth; Picked = l.Count - 1; hover = -1; InvalidateVisual(); }
        static FormattedText T(string s, double size, Brush b) { return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Bahnschrift, Segoe UI"), size, b, 1); }
        int At(Point p) { return l.Count == 0 || ActualWidth <= 0 ? -1 : Math.Max(0, Math.Min(l.Count - 1, (int)(p.X / (ActualWidth / l.Count)))); }
        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); if (l.Count == 0) return; Color cy = Hue.Rgb(0x22, 0xE6, 0xFF); Brush dim = new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); var line = new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0x8F, 0xB4, 0xC8)), 1); double w = ActualWidth / l.Count;
            foreach (int i in new[] { hover, Picked }) if (i >= 0 && i < l.Count) d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x22, cy.R, cy.G, cy.B)), null, new Rect(i * w, 0, Math.Max(3, w), ActualHeight - Foot), 4, 4);
            for (int at0 = 0; at0 < 5; at0++)
            {
                int k = Order[at0]; double y0 = at0 * (Head + Lane), bottom = y0 + Head + Lane - 4; int lane = k; var v = l.Where(x => x.V[lane].HasValue).ToList(); var name = T(LifeMap.Lanes[k], 14, Brushes.White); d.DrawText(name, new Point(2, y0 + 3)); d.DrawLine(line, new Point(0, bottom), new Point(ActualWidth, bottom));
                double top = v.Count == 0 ? 0 : k == 4 ? 5 : v.Max(x => x.V[lane].Value); string note = v.Count == 0 ? (k == 3 && !Config.Money ? "суммы скрыты в «Сбережениях»" : "данных пока нет") : months && k != 4 ? "больше всего: " + LifeMap.Say(k, top, sign) : "в среднем " + LifeMap.Say(k, v.Average(x => x.V[lane].Value), sign); var t = T(note, 12, dim); d.DrawText(t, new Point(ActualWidth - t.Width - 2, y0 + 5));
                for (int i = 0; i < l.Count; i++)
                {
                    double? q = l[i].V[k]; if (!q.HasValue) continue; double h = top <= 0 ? 0 : (Lane - 10) * q.Value / top, gap = w > 6 ? 2 : .5, bw = Math.Min(26, w - gap); var r = new Rect(i * w + (w - bw) / 2, bottom - Math.Max(1.5, h), bw, Math.Max(1.5, h)); double round = Math.Min(4, Math.Min(bw, r.Height) / 2);
                    bool guess = k == 0 && l[i].Guess; byte a = (byte)(i == Picked ? 0xFF : i == hover ? 0xE0 : 0x9C); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(guess ? (byte)(a / 3) : a, cy.R, cy.G, cy.B)), guess && bw > 5 ? new Pen(new SolidColorBrush(Color.FromArgb(0x90, cy.R, cy.G, cy.B)), 1) : null, r, round, round);
                }
            }
            double free = -1; for (int i = 0; i < l.Count; i++) { DateTime x = l[i].Date; if (!months && l.Count > 31 && x.Day != 1 && x.Day != 15) continue; var t = T(months ? x.ToString("MMM", Saver.Ru).TrimEnd('.') : x.Day == 1 || free < 0 ? x.ToString("d MMM", Saver.Ru).TrimEnd('.') : x.Day.ToString(), 11, i == Picked ? Brushes.White : dim); double at = Math.Max(0, Math.Min(ActualWidth - t.Width, (i + .5) * w - t.Width / 2)); if (at < free) continue; d.DrawText(t, new Point(at, ActualHeight - Foot + 5)); free = at + t.Width + 8; }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.GetPosition(this)); if (i == hover) return; hover = i; InvalidateVisual(); tip.IsOpen = false; if (i < 0) return; LifePoint p = l[i]; tip.Content = p.Name + "\n" + string.Join("\n", Order.Select(k => (k == 0 && p.Guess ? "Ночь без телефона" : LifeMap.Lanes[k]) + ": " + LifeMap.Say(k, p.V[k], sign))); tip.IsOpen = true;
        }
        protected override void OnMouseLeave(MouseEventArgs e) { hover = -1; tip.IsOpen = false; InvalidateVisual(); }
        void Pick(int i) { if (i < 0 || i >= l.Count) return; Picked = i; InvalidateVisual(); var c = Chosen; if (c != null) c(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); Pick(At(e.GetPosition(this))); e.Handled = true; }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.Key != Key.Left && e.Key != Key.Right) return; e.Handled = true; Pick(Picked + (e.Key == Key.Left ? -1 : 1)); }
        public LifePoint Now { get { return Picked >= 0 && Picked < l.Count ? l[Picked] : null; } }
    }

    class LifeMapWindow : NeoWindow
    {
        static Brush Cy { get { return new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)); } } static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static readonly int[] Spans = { 30, 90, 365 };
        readonly LifeChart chart = new LifeChart(); readonly StackPanel about = new StackPanel(), finds = new StackPanel(); readonly TextBlock answer = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 21, Foreground = Brushes.White }, status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap }), legend = Text("", 12, Dim, 6);
        readonly Button[] ways = new Button[3]; readonly Button ask = new Button { Content = "Честный разбор", Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), Height = 38, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) }; readonly Border reply; int way; string sign = "₴"; System.Diagnostics.Process running; bool busy, stopped;
        static Border Box(UIElement e) { return new Border { Background = Calm, CornerRadius = Round, Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 0, 0, 10), Child = e }; }
        static TextBlock Text(string s, double size, Brush b, double top) { return new TextBlock { Text = s, FontSize = size, Foreground = b, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) }; }
        public LifeMapWindow() : base("Карта жизни", true)
        {
            Width = 860; Height = 720; MinWidth = 460; MinHeight = 420; Growable(); AutomationProperties.SetName(chart, "Карта: самочувствие, сон, шаги, телефон и траты по дням"); var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; var tell = new Button { Content = "Записать самочувствие", Height = 32, FontSize = 13 }; tell.Click += delegate { App.ShowFeel(); }; string[] names = { "30 дней", "90 дней", "Год по месяцам" };
            for (int i = 0; i < 3; i++) { int k = i; ways[i] = new Button { Content = names[i], Height = 32, FontSize = 13, Margin = new Thickness(0, 0, 8, 0) }; ways[i].Click += delegate { way = k; Fill(); }; row.Children.Add(ways[i]); } row.Children.Add(tell);
            var c = new StackPanel(); c.Children.Add(chart); c.Children.Add(legend); reply = Box(answer); reply.Visibility = Visibility.Collapsed; var p = new StackPanel(); foreach (UIElement e in new UIElement[] { Box(c), Box(about), Box(finds), reply }) p.Children.Add(e);
            var body = new DockPanel(); DockPanel.SetDock(row, Dock.Top); DockPanel.SetDock(status, Dock.Bottom); body.Children.Add(row); body.Children.Add(status); body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p }); Body = body;
            chart.Chosen += About; ask.Click += delegate { if (busy) Stop(); else Ask(); }; Action fresh = delegate { Dispatcher.BeginInvoke(new Action(Fill)); }; LifeLog.Changed += fresh; FeelStore.Changed += fresh; Closed += delegate { LifeLog.Changed -= fresh; FeelStore.Changed -= fresh; Stop(); }; IsVisibleChanged += delegate { if (IsVisible) Fill(); }; Fill();
        }
        void Fill()
        {
            List<LifePoint> days, year; try { sign = MoneyStore.Sign(MoneyStore.Load()); year = LifeMap.Days(365); days = year.Skip(365 - Spans[way]).ToList(); } catch (Exception ex) { status.Text = ex.Message; return; }
            for (int i = 0; i < 3; i++) if (i == way) { ways[i].Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); ways[i].Foreground = Brushes.White; } else { ways[i].ClearValue(BackgroundProperty); ways[i].ClearValue(ForegroundProperty); }
            DateTime? keep = chart.Now == null ? (DateTime?)null : chart.Now.Date; var l = way == 2 ? LifeMap.Months(days) : days; chart.Show(l, sign, way == 2); int at = l.FindIndex(x => x.Date == keep); if (at >= 0) chart.Picked = at;
            legend.Text = way == 2 ? "Самочувствие, сон, шаги и телефон в среднем за день, траты суммой за месяц." : days.Any(x => x.Guess) ? "Бледный сон: он не измерялся, показана ночь без телефона." : ""; legend.Visibility = legend.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; About(); Finds(days.Count < 90 ? year.Skip(365 - 90).ToList() : days);
        }
        void About()
        {
            about.Children.Clear(); LifePoint p = chart.Now; if (p == null) return; string n = p.Name; about.Children.Add(Text(char.ToUpper(n[0]) + n.Substring(1), 16, Cy, 0)); DaySum s = p.Sum;
            foreach (int k in new[] { 4, 0, 1, 2, 3 }) about.Children.Add(Saver.Line(k == 0 && p.Guess ? "Ночь без телефона" : LifeMap.Lanes[k], LifeMap.Say(k, p.V[k], sign), 15, Brushes.White, p.V[k].HasValue ? Brushes.White : Dim, 7));
            foreach (Feeling f in p.Notes) { about.Children.Add(Text(PhoneLog.At(f.At).ToString("HH:mm") + (f.Tags.Count > 0 ? "  " + string.Join(", ", f.Tags) : ""), 12, Dim, 9)); if (f.Text.Length > 0) about.Children.Add(Text(f.Text, 14, Brushes.White, 2)); }
            if (s == null) return; long[] m = s.Main;
            if (m != null) about.Children.Add(Text("Сон с " + PhoneLog.At(m[0]).ToString("HH:mm") + " до " + PhoneLog.At(m[1]).ToString("HH:mm"), 13, Dim, 7)); else if (s.Night > 0) about.Children.Add(Text("Телефон лежал с " + PhoneLog.At(s.NightFrom).ToString("HH:mm") + " до " + PhoneLog.At(s.NightTo).ToString("HH:mm"), 13, Dim, 7));
            if (s.Times > 0) about.Children.Add(Text("Телефон брали " + Saver.Form(s.Times, "раз", "раза", "раз") + (s.Top.Count > 0 ? ". Дольше всего: " + string.Join(", ", s.Top.Select(x => x[0] + " " + Saver.Hm(long.Parse(x[1], CultureInfo.InvariantCulture)))) : ""), 13, Dim, 4));
        }
        void Finds(List<LifePoint> days)
        {
            finds.Children.Clear(); finds.Children.Add(Text("Что видно из цифр", 16, Cy, 0)); var f = LifeMap.Findings(days, sign); int n = days.Count(x => x.V[0].HasValue && !x.Guess || x.V[1].HasValue || x.V[2].HasValue || x.V[4].HasValue);
            foreach (string x in f) finds.Children.Add(Text("• " + x, 14, Brushes.White, 8)); if (f.Count > 0) finds.Children.Add(Text("Посчитано за " + days.Count + " дней. Совпадение ещё не значит, что одно вызывает другое.", 12, Dim, 10));
            else finds.Children.Add(Text(n == 0 ? "Данных пока нет. Записывайте самочувствие и включите показ в приложении NeoRing на телефоне: «Главное», раздел 7." : n < 14 ? "Пока мало дней для честных выводов: есть " + n + ", нужно хотя бы 14." : "Надёжных закономерностей в этих днях не видно. Это тоже честный ответ.", 14, Brushes.White, 8));
            finds.Children.Add(ask);
        }
        async void Ask()
        {
            if (busy) return; if (Ai.Exe() == null) { status.Text = "Программа " + Ai.Name + " на этом компьютере не найдена"; return; } string who = Ai.Name; List<LifePoint> days; try { days = LifeMap.Days(90); } catch (Exception ex) { status.Text = ex.Message; return; } if (!days.Any(x => x.V.Any(v => v.HasValue))) { status.Text = "Разбирать пока нечего: данных ещё нет"; return; }
            if (Saver.Set.Life != who) { if (!Confirm(this, "Чтобы ответить, " + who + " получит за 90 дней оценки самочувствия и тексты этих заметок, сон, шаги, время в телефоне и сумму трат. Названия программ и покупок не передаются.", "Отправить")) return; Saver.Set.Life = who; try { Saver.Save(); } catch (Exception ex) { status.Text = "Не сохранилось: " + ex.Message; } }
            busy = true; stopped = false; ask.Content = "Стоп"; reply.Visibility = Visibility.Visible; answer.Text = "Думаю…"; Ai.Result r; string full = LifeMap.Story(days, sign) + "\nПросьба человека: разбери мою жизнь по этим цифрам честно, как есть, и скажи, что улучшить в первую очередь.";
            try { r = await Task.Run(() => Ai.Ask(full, p => { running = p; if (stopped) p.Kill(); }, LifeMap.Rules)); } catch (Exception ex) { r = new Ai.Result { Text = "Не получилось: " + ex.Message }; }
            running = null; busy = false; ask.Content = "Честный разбор"; answer.Text = stopped ? "Остановлено." : r.NeedLogin ? "Сначала подключите " + who + " в окне «Улучшить жизнь»." : r.Text; reply.BringIntoView();
        }
        void Stop() { if (!busy) return; stopped = true; try { if (running != null) running.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
    }
}
