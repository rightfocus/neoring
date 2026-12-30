// Доходы и расходы: сводит записи телефона с Money.json рядом с NeoRing. Формат общий с окном «Сбережения» в NeoRing.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRingLink
{
    static class Money
    {
        const long Max = 100000000000000;
        static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = 1 << 27 }; } }
        static string S(D d, string k) { object o; return d.TryGetValue(k, out o) ? o as string ?? "" : ""; }
        static long L(D d, string k) { object o; return d.TryGetValue(k, out o) && o != null ? Convert.ToInt64(o, CultureInfo.InvariantCulture) : 0; }
        static bool Gone(D d) { object o; return d.TryGetValue("deleted", out o) && o is bool && (bool)o; }
        static bool Good(D d)
        {
            try
            {
                string k = S(d, "kind"); long c = L(d, "cents"); DateTime t;
                return Regex.IsMatch(S(d, "id"), "^[0-9a-f]{32}$") && S(d, "text").Length <= 200 && L(d, "changed") > 0 && (k == "cur" || (k == "fix" ? Math.Abs(c) <= Max : (k == "in" || k == "out") && c > 0 && c <= Max)
                    && DateTime.TryParseExact(S(d, "day"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t));
            }
            catch (Exception) { return false; }
        }
        // Запрос: все записи телефона. Ответ: общий список после слияния.
        public static byte[] Phone(byte[] q)
        {
            var mine = Json.Deserialize<List<D>>(Encoding.UTF8.GetString(q));
            if (mine == null || mine.Any(x => x == null || !Good(x))) throw new Exception("Компьютер не понял запись с телефона");
            string file = Path.Combine(Path.GetDirectoryName(Spaces.FilePath()), "Money.json");
            using (var m = new Mutex(false, @"Local\NeoRing.Money"))
            {
                bool got; try { got = m.WaitOne(5000); } catch (AbandonedMutexException) { got = true; }
                if (!got) throw new Exception("Компьютер занят записями, попробуйте ещё раз");
                try
                {
                    // Если файл не читается, лучше ошибка, чем потерянные записи: поверх него ничего не пишем.
                    List<D> all; string was = "";
                    if (File.Exists(file)) { try { was = File.ReadAllText(file, Encoding.UTF8); all = Json.Deserialize<List<D>>(was); } catch (ArgumentException) { all = null; } if (all == null) throw new Exception("Компьютер не смог прочитать Money.json"); }
                    else all = new List<D>();
                    var at = new Dictionary<string, int>(); for (int i = 0; i < all.Count; i++) if (all[i] != null) at[S(all[i], "id")] = i;
                    bool dirty = false; int cut = 0;
                    foreach (D x in mine)
                    {
                        int i; if (!at.TryGetValue(S(x, "id"), out i)) { at[S(x, "id")] = all.Count; all.Add(x); dirty = true; continue; }
                        D y = all[i]; long a = L(x, "changed"), b = L(y, "changed");
                        if (a > b || a == b && Gone(x) && !Gone(y)) { foreach (var k in y) if (!x.ContainsKey(k.Key)) x[k.Key] = k.Value; if (Gone(x) && !Gone(y) && S(y, "kind") != "cur") cut++; all[i] = x; dirty = true; }
                    }
                    long old = (long)(DateTime.UtcNow.AddDays(-30) - new DateTime(1970, 1, 1)).TotalMilliseconds;
                    all.RemoveAll(x => x == null || Gone(x) && L(x, "changed") < old);
                    string now = Json.Serialize(all);
                    if (cut >= 3) { string b = Path.Combine(Path.GetDirectoryName(file), "Money до очистки " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")), copy = b + ".json"; for (int i = 2; File.Exists(copy); i++) copy = b + " (" + i + ").json"; File.WriteAllText(copy, was, new UTF8Encoding(false)); } // на телефоне нажали «Очистить»: прежние записи остаются копией
                    if (dirty) { string tmp = file + ".tmp"; File.WriteAllText(tmp, now, new UTF8Encoding(false)); if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file); }
                    return Encoding.UTF8.GetBytes(now);
                }
                finally { m.ReleaseMutex(); }
            }
        }
    }
}
