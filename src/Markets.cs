// Биржи Binance и HTX: цены и балансы. Только чтение: ни одной просьбы купить, продать или вывести здесь нет.
// Ключ вводит сам человек. Он лежит в CryptoKeys.dat, зашифрован для этого пользователя Windows и уходит только на свою биржу.
// Ключ, которому разрешены сделки или вывод, программа не принимает.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    class Quote { public double Price; public double? Day; } // Day: изменение за сутки в процентах
    class Holding { public string Coin; public double Amount; public double? Worth; } // Worth: в USDT, null: цены нет

    class MarketKey { public string Key = "", Secret = ""; }

    static class MarketKeys
    {
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "CryptoKeys.dat"); static readonly byte[] Salt = Encoding.UTF8.GetBytes("NeoRing.Markets"); static readonly JavaScriptSerializer Json = new JavaScriptSerializer(); static readonly object Gate = new object(); static Dictionary<string, MarketKey> all;
        static Dictionary<string, MarketKey> Now
        {
            get
            {
                if (all != null) return all; if (!File.Exists(FilePath)) return all = new Dictionary<string, MarketKey>();
                try { return all = Json.Deserialize<Dictionary<string, MarketKey>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Salt, DataProtectionScope.CurrentUser))) ?? new Dictionary<string, MarketKey>(); }
                catch (CryptographicException) { return all = new Dictionary<string, MarketKey>(); } // файл с другого компьютера: ключ нужно ввести заново
            }
        }
        public static MarketKey Of(string id) { lock (Gate) { MarketKey k; return Now.TryGetValue(id, out k) ? k : null; } }
        public static void Set(string id, MarketKey k)
        {
            lock (Gate)
            {
                var b = new Dictionary<string, MarketKey>(Now); if (k == null) b.Remove(id); else b[id] = k; if (b.Count == 0) { if (File.Exists(FilePath)) File.Delete(FilePath); all = b; return; }
                string tmp = FilePath + ".tmp"; File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Serialize(b)), Salt, DataProtectionScope.CurrentUser)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); all = b;
            }
        }
    }

    abstract class Market
    {
        public static readonly Market[] All = { new BinanceMarket(), new HtxMarket() };
        public string Id, Title, Base, Site; protected static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 40000000 }; protected TimeSpan? drift; Dictionary<string, double> prices = new Dictionary<string, double>(); DateTime pricedAt;
        public bool On { get { return MarketKeys.Of(Id) != null; } }
        protected static Exception No(string s) { return new InvalidOperationException(s); }
        // Ответ сервера вместе с ошибочным: биржи объясняют отказ в теле.
        protected object Ask(string method, string url, string key, out int code)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var q = (HttpWebRequest)WebRequest.Create(url); q.Method = method; q.UserAgent = "NeoRing"; q.Accept = "application/json"; q.Timeout = q.ReadWriteTimeout = 15000; q.AllowAutoRedirect = false; q.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; if (key != null) q.Headers["X-MBX-APIKEY"] = key; if (method == "POST") q.ContentLength = 0;
            HttpWebResponse a; try { a = (HttpWebResponse)q.GetResponse(); } catch (WebException ex) { a = ex.Response as HttpWebResponse; if (a == null) throw No("Нет связи с " + Title); }
            using (a) using (var r = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) { code = (int)a.StatusCode; string s = r.ReadToEnd(); if (code == 429 || code == 418) throw No(Title + " просит подождать пару минут"); if (code == 451) throw No(Title + " не работает из этой страны"); try { return Json.DeserializeObject(s); } catch (ArgumentException) { if (code >= 400) return null; throw No(Title + " прислал непонятный ответ"); } }
        }
        protected object Open(string path) { int code; object o = Ask("GET", Base + path, null, out code); if (code >= 400 || o == null) throw No(Title + " ответил ошибкой " + code); return o; }
        protected static string Hmac(string secret, string text, bool hex) { using (var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret))) { byte[] b = h.ComputeHash(Encoding.UTF8.GetBytes(text)); return hex ? string.Concat(b.Select(x => x.ToString("x2"))) : Convert.ToBase64String(b); } }
        protected static double N(object o) { if (o == null) return 0; try { return o is string ? double.Parse((string)o, NumberStyles.Float, CultureInfo.InvariantCulture) : Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch (Exception) { return 0; } }
        protected static object V(object d, string k) { object v; var x = d as D; return x != null && x.TryGetValue(k, out v) ? v : null; }
        protected static IEnumerable<D> L(object o) { var a = o as object[]; return a == null ? new D[0] : a.OfType<D>(); }
        protected static DateTime Epoch(object ms) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(N(ms)); }
        public abstract List<RatePoint> History(string coin, RateSpan s); // от старых к новым
        public abstract Dictionary<long, double> Closes(string coin, RateSpan s); // начало отрезка в секундах и цена в его конце; отрезки без сделок пропущены: там цена старая
        protected abstract Dictionary<string, double> AllPrices(); // пара, например BTCUSDT, и цена
        public abstract Dictionary<string, Quote> Quotes(List<string> coins);
        protected abstract List<Holding> Purse(MarketKey k);
        public abstract void Check(MarketKey k); // бросает понятное объяснение, если ключ не подходит
        Dictionary<string, double> Prices(int seconds) { lock (this) { if ((DateTime.UtcNow - pricedAt).TotalSeconds > seconds) { prices = AllPrices(); pricedAt = DateTime.UtcNow; } return prices; } }
        public bool Knows(string coin) { return Prices(600).ContainsKey(coin + "USDT"); }
        double? Rate(Dictionary<string, double> p, string c)
        {
            double v; if (c == "USDT") return 1; if (p.TryGetValue(c + "USDT", out v)) return v; double btc; if (p.TryGetValue(c + "BTC", out v) && p.TryGetValue("BTCUSDT", out btc)) return v * btc; if (p.TryGetValue("USDT" + c, out v) && v > 0) return 1 / v; return null;
        }
        public List<Holding> Balance()
        {
            MarketKey k = MarketKeys.Of(Id); if (k == null) return new List<Holding>(); var l = Purse(k); var p = Prices(60);
            return l.GroupBy(x => x.Coin).Select(g => { double n = g.Sum(x => x.Amount); double? r = Rate(p, g.Key); return new Holding { Coin = g.Key, Amount = n, Worth = r * n }; }).Where(x => x.Amount > 0).OrderByDescending(x => x.Worth ?? -1).ToList();
        }
        protected static readonly string Trades = "Этому ключу разрешены не только просмотр, а ещё сделки или вывод. Создайте на сайте биржи ключ только для чтения: так деньги никто не тронет, даже если ключ украдут.";
    }

    class BinanceMarket : Market
    {
        public BinanceMarket() { Id = "binance"; Title = "Binance"; Base = "https://api.binance.com"; Site = "https://www.binance.com/en/my/settings/api-management"; }
        object Signed(string method, string path, string query, MarketKey k)
        {
            for (int turn = 0; ; turn++)
            {
                if (drift == null || turn > 0) drift = Epoch(V(Open("/api/v3/time"), "serverTime")) - DateTime.UtcNow;
                string q = query + (query.Length > 0 ? "&" : "") + "recvWindow=10000&timestamp=" + (long)(DateTime.UtcNow + drift.Value - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; int code; object o = Ask(method, Base + path + "?" + q + "&signature=" + Hmac(k.Secret, q, true), k.Key, out code); if (code < 400 && o != null) return o;
                int why = (int)N(V(o, "code")); if (why == -1021 && turn == 0) continue; // часы компьютера ушли
                throw No(why == -2008 || why == -2014 ? "Binance не узнал ключ. Проверьте, что скопировали его целиком" : why == -1022 ? "Секретный ключ не подходит к этому ключу Binance" : why == -2015 ? "Binance не пускает с этим ключом: он удалён, ему нельзя смотреть или он привязан к другому адресу интернета" : "Binance ответил ошибкой " + (why != 0 ? why : code));
            }
        }
        public override void Check(MarketKey k)
        {
            object r = Signed("GET", "/sapi/v1/account/apiRestrictions", "", k); var d = r as D; if (d == null || !(V(r, "enableReading") is bool)) throw No("Binance не сказал, что разрешено ключу");
            // Разрешено может быть только чтение: всё остальное, что начинается с enable или permits, должно быть выключено.
            if (d.Any(x => x.Key != "enableReading" && Regex.IsMatch(x.Key, "^(enable|permit)", RegexOptions.IgnoreCase) && x.Value is bool && (bool)x.Value)) throw No(Trades); if (!(bool)d["enableReading"]) throw No("Включите этому ключу чтение (Enable Reading)");
        }
        public override List<RatePoint> History(string coin, RateSpan s) { var a = Open("/api/v3/klines?symbol=" + coin + "USDT&interval=" + s.Binance + "&limit=" + (s.Count + 1)) as object[] ?? new object[0]; return a.OfType<object[]>().Where(x => x.Length > 6 && N(x[4]) > 0).Select(x => new RatePoint { At = Epoch(Math.Min(N(x[6]), (DateTime.UtcNow - Epoch(0)).TotalMilliseconds)).ToLocalTime(), Price = N(x[4]) }).OrderBy(x => x.At).ToList(); }
        public override Dictionary<long, double> Closes(string coin, RateSpan s)
        {
            var r = new Dictionary<long, double>(); int left = (int)(s.Long.TotalMinutes / s.Step) + 1; string till = ""; while (left > 0) // за раз отдают не больше тысячи; сутки на HTX начинаются по времени UTC+8, здесь просим такие же
            {
                var a = (Open("/api/v3/klines?symbol=" + coin + "USDT&interval=" + s.StepB + "&limit=" + Math.Min(1000, left) + (s.Step == 1440 ? "&timeZone=8" : "") + till) as object[] ?? new object[0]).OfType<object[]>().Where(x => x.Length > 8).ToList(); if (a.Count == 0) break;
                foreach (var x in a) if (N(x[4]) > 0 && N(x[8]) > 0) r[(long)(N(x[0]) / 1000)] = N(x[4]); if (a.Count < Math.Min(1000, left)) break; left -= a.Count; till = "&endTime=" + ((long)a.Min(x => N(x[0])) - 1);
            }
            return r;
        }
        protected override Dictionary<string, double> AllPrices() { return L(Open("/api/v3/ticker/price")).GroupBy(x => V(x, "symbol") as string ?? "").ToDictionary(g => g.Key, g => N(V(g.First(), "price"))); }
        public override Dictionary<string, Quote> Quotes(List<string> coins)
        {
            var r = new Dictionary<string, Quote>(); var l = coins.Where(Knows).ToList(); if (l.Count == 0) return r;
            foreach (D x in L(Open("/api/v3/ticker/24hr?type=MINI&symbols=" + Uri.EscapeDataString("[" + string.Join(",", l.Select(c => "\"" + c + "USDT\"")) + "]")))) { string s = V(x, "symbol") as string ?? ""; double a = N(V(x, "openPrice")), b = N(V(x, "lastPrice")); if (s.EndsWith("USDT") && b > 0) r[s.Substring(0, s.Length - 4)] = new Quote { Price = b, Day = a > 0 ? (b / a - 1) * 100 : (double?)null }; } return r;
        }
        protected override List<Holding> Purse(MarketKey k)
        {
            var l = new List<Holding>(); foreach (D x in L(V(Signed("GET", "/api/v3/account", "omitZeroBalances=true", k), "balances"))) { string c = V(x, "asset") as string ?? ""; if (c.Length > 4 && c.StartsWith("LD")) c = c.Substring(2); l.Add(new Holding { Coin = c, Amount = N(V(x, "free")) + N(V(x, "locked")) }); } // LD: монеты, которые лежат в Simple Earn
            foreach (D x in L(Signed("POST", "/sapi/v1/asset/get-funding-asset", "", k))) l.Add(new Holding { Coin = V(x, "asset") as string ?? "", Amount = N(V(x, "free")) + N(V(x, "locked")) + N(V(x, "freeze")) + N(V(x, "withdrawing")) }); return l;
        }
    }

    class HtxMarket : Market
    {
        public HtxMarket() { Id = "htx"; Title = "HTX"; Base = "https://api.huobi.pro"; Site = "https://www.htx.com/en-us/apikey/"; }
        object Signed(string path, MarketKey k, params string[] more)
        {
            if (drift == null) drift = Epoch(V(Open("/v1/common/timestamp"), "data")) - DateTime.UtcNow;
            var p = new SortedDictionary<string, string>(StringComparer.Ordinal) { { "AccessKeyId", k.Key }, { "SignatureMethod", "HmacSHA256" }, { "SignatureVersion", "2" }, { "Timestamp", (DateTime.UtcNow + drift.Value).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) } }; for (int i = 0; i + 1 < more.Length; i += 2) p[more[i]] = more[i + 1];
            string q = string.Join("&", p.Select(x => x.Key + "=" + Uri.EscapeDataString(x.Value))), sign = Hmac(k.Secret, "GET\n" + new Uri(Base).Authority + "\n" + path + "\n" + q, false); int code; object o = Ask("GET", Base + path + "?" + q + "&Signature=" + Uri.EscapeDataString(sign), null, out code);
            if (V(o, "status") as string == "ok" || N(V(o, "code")) == 200) return V(o, "data"); drift = null; string why = V(o, "err-code") as string ?? V(o, "message") as string ?? "";
            throw No(Regex.IsMatch(why, "signature|access.?key|login|2003|invalid", RegexOptions.IgnoreCase) ? "HTX не принял ключ. Проверьте, что оба значения скопированы целиком и срок ключа не вышел" : Regex.IsMatch(why, "ip|forbidden", RegexOptions.IgnoreCase) ? "HTX не пускает с этого адреса интернета. Проверьте адреса, указанные у ключа" : "HTX ответил ошибкой " + (why.Length > 0 && why.Length < 60 ? why : code.ToString()));
        }
        public override void Check(MarketKey k)
        {
            object uid = Signed("/v2/user/uid", k); var mine = L(Signed("/v2/user/api-key", k, "uid", Convert.ToString(uid, CultureInfo.InvariantCulture), "accessKey", k.Key)).FirstOrDefault(x => V(x, "accessKey") as string == k.Key); string can = (V(mine, "permission") as string ?? "").ToLowerInvariant();
            if (can.Length == 0) throw No("HTX не сказал, что разрешено ключу"); if (can.Split(',').Any(x => x.Trim() != "readonly")) throw No(Trades);
        }
        Dictionary<string, Quote> All1()
        {
            var r = new Dictionary<string, Quote>(); foreach (D x in L(V(Open("/market/tickers"), "data"))) { double a = N(V(x, "open")), b = N(V(x, "close")); string s = (V(x, "symbol") as string ?? "").ToUpperInvariant(); if (b > 0) r[s] = new Quote { Price = b, Day = a > 0 ? (b / a - 1) * 100 : (double?)null }; } return r;
        }
        public override List<RatePoint> History(string coin, RateSpan s)
        {
            double one = s.Long.TotalSeconds / s.Count * 1000, now = (DateTime.UtcNow - Epoch(0)).TotalMilliseconds; // цена закрытия стоит в конце своего отрезка
            return L(V(Open("/market/history/kline?symbol=" + coin.ToLowerInvariant() + "usdt&period=" + s.Htx + "&size=" + (s.Count + 1)), "data")).Where(x => N(V(x, "close")) > 0).Select(x => new RatePoint { At = Epoch(Math.Min(N(V(x, "id")) * 1000 + one, now)).ToLocalTime(), Price = N(V(x, "close")) }).OrderBy(x => x.At).ToList();
        }
        public override Dictionary<long, double> Closes(string coin, RateSpan s)
        {
            var r = new Dictionary<long, double>(); foreach (D x in L(V(Open("/market/history/kline?symbol=" + coin.ToLowerInvariant() + "usdt&period=" + s.StepH + "&size=" + Math.Min(2000, (int)(s.Long.TotalMinutes / s.Step) + 1)), "data"))) if (N(V(x, "close")) > 0 && N(V(x, "count")) > 0) r[(long)N(V(x, "id"))] = N(V(x, "close")); return r;
        }
        protected override Dictionary<string, double> AllPrices() { return All1().ToDictionary(x => x.Key, x => x.Value.Price); }
        public override Dictionary<string, Quote> Quotes(List<string> coins) { var a = All1(); return coins.Where(c => a.ContainsKey(c + "USDT")).ToDictionary(c => c, c => a[c + "USDT"]); }
        protected override List<Holding> Purse(MarketKey k)
        {
            var l = new List<Holding>(); foreach (D a in L(Signed("/v1/account/accounts", k)).Take(20)) { string id = Convert.ToString(V(a, "id"), CultureInfo.InvariantCulture); if (!Regex.IsMatch(id, @"^\d+$")) continue; foreach (D x in L(V(Signed("/v1/account/accounts/" + id + "/balance", k), "list"))) { string t = V(x, "type") as string ?? ""; if (t == "loan" || t == "interest") continue; double n = N(V(x, "balance")); if (n > 0) l.Add(new Holding { Coin = (V(x, "currency") as string ?? "").ToUpperInvariant(), Amount = n }); } } return l;
        }
    }
}
