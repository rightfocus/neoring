// Счёт ФОП в ПриватБанке. В банк ходит только телефон, токен остаётся у него, как и с monobank. Компьютер получает готовые остатки и последние операции.
// {at: мс, denied, accs: [{id, name, code, cents}], ops: [{id, at, who, why, cur, cents, uah, in, own}]}. Доходы и расходы приходят отдельно, обычной сверкой записей.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    class PrivatAcc { public string Id = "", Name = ""; public int Code; public long Cents; }
    // Own: перевод себе же. Он виден в списке, но доходом и расходом не считается, иначе одни деньги посчитались бы дважды.
    class PrivatOp { public string Who = "", Why = "", Cur = ""; public DateTime At; public long Cents; public bool In, Own; }

    class Privat
    {
        public DateTime At; public bool Denied; public List<PrivatAcc> Accs = new List<PrivatAcc>(); public List<PrivatOp> Ops = new List<PrivatOp>();
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Privat.dat"); static readonly byte[] Salt = Encoding.UTF8.GetBytes("NeoRing.Privat"); static readonly object gate = new object(); static Privat now; static DateTime read; static string from;
        public static DateTime Stamp { get { return File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue; } }
        static long L(D d, string k) { object o; return d.TryGetValue(k, out o) && o != null ? Convert.ToInt64(o, CultureInfo.InvariantCulture) : 0; }
        static bool B(D d, string k) { object o; return d.TryGetValue(k, out o) && o is bool && (bool)o; }
        static string S(D d, string k, int most) { object o; string s = Regex.Replace(d.TryGetValue(k, out o) ? o as string ?? "" : "", @"[\s\p{Cc}]+", " ").Trim(); return s.Length > most ? s.Substring(0, most) : s; }
        static IEnumerable<D> List(D d, string k, int most) { object o; var l = d.TryGetValue(k, out o) ? o as IEnumerable : null; return l == null || l is string ? new D[0] : l.OfType<D>().Take(most); }
        static DateTime Time(long ms) { if (ms <= 0 || ms > 7258118400000L) throw new InvalidDataException("время непонятное"); return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime(); }
        static long Sum(long v) { if (v > MoneyStore.Max || v < -MoneyStore.Max) throw new InvalidDataException("сумма слишком большая"); return v; }
        static Privat Parse(D d)
        {
            var p = new Privat { At = Time(L(d, "at")), Denied = B(d, "denied") }; foreach (D x in List(d, "accs", 20)) { var a = new PrivatAcc { Id = S(x, "id", 40), Name = S(x, "name", 60), Code = (int)L(x, "code"), Cents = Sum(L(x, "cents")) }; if (a.Id.Length > 0 && !p.Accs.Any(y => y.Id == a.Id)) p.Accs.Add(a); } if (p.Accs.Count == 0) throw new InvalidDataException("счетов нет");
            foreach (D x in List(d, "ops", 60)) p.Ops.Add(new PrivatOp { At = Time(L(x, "at")), Who = S(x, "who", 120), Why = S(x, "why", 300), Cur = S(x, "cur", 5).ToUpperInvariant(), Cents = Math.Abs(Sum(L(x, "cents"))), In = B(x, "in"), Own = B(x, "own") }); p.Ops = p.Ops.OrderByDescending(x => x.At).ToList(); return p;
        }
        // null: счёт не подключён.
        public static Privat Now
        {
            get
            {
                lock (gate)
                {
                    DateTime s = Stamp; if (s == read && from == FilePath) return now; read = s; from = FilePath; now = null; if (s == DateTime.MinValue) return null;
                    try { now = Parse(new JavaScriptSerializer { MaxJsonLength = 1 << 22 }.Deserialize<D>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Salt, DataProtectionScope.CurrentUser)))); } catch (Exception) { } return now; // файл с другого компьютера или повреждён: телефон пришлёт новый
                }
            }
        }
        // Пришло с телефона. off: счёт там отключили.
        public static void Take(D d)
        {
            lock (gate)
            {
                if (B(d, "off")) { if (File.Exists(FilePath)) File.Delete(FilePath); return; } Privat p = Parse(d), was = Now; if (was != null && was.At > p.At) return;
                var keep = new D(); foreach (string k in new[] { "at", "denied", "accs", "ops" }) if (d.ContainsKey(k)) keep[k] = d[k]; string tmp = FilePath + ".tmp"; File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer { MaxJsonLength = 1 << 22 }.Serialize(keep)), Salt, DataProtectionScope.CurrentUser)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); read = DateTime.MaxValue;
            }
        }
        public static List<BankPurse.Part> Parts() { Privat b = Now; return b == null ? new List<BankPurse.Part>() : b.Accs.Select(a => new BankPurse.Part { Id = "privat|" + a.Id, Name = a.Name.Length > 0 ? a.Name : "Счёт ФОП", Code = a.Code, Cents = a.Cents, Biz = true }).ToList(); }
    }
}
