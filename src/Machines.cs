// Серверы вокруг кольца: каждый показан кругом, а рядом с ним кружки поменьше, то, что на нём работает.
// Пароли и ключи здесь не хранятся, только адрес, имя, место круга и найденные сервисы.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace NeoRing
{
    class Service { public string Type = "", Name = "", Kind = "other"; public bool On; public int X, Y; public bool Placed; } // Type: unit, docker, pm2, site; Kind: bot, site, base, other; X, Y: место относительно круга сервера
    class Machine
    {
        public string Id = Guid.NewGuid().ToString("N"), Name = "", User = "root", Host = "", Port = "22"; public int X, Y; public bool Placed, Seen; public List<Service> Services = new List<Service>(); public int Memory = -1, Disk = -1; public long At; // память и диск в процентах, At: когда узнали. Seen: сервисы уже искали
        [ScriptIgnore] public string Bad = ""; [ScriptIgnore] public bool Busy; [ScriptIgnore] public DateTime Tried;
        public Space Node() { return new Space { Id = Id, Kind = "server", Name = Name, Glyph = "\uE968", X = X, Y = Y, Placed = Placed }; }
    }

    static class Machines
    {
        static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Servers.json");
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        static List<Machine> all;
        public static event Action Changed;
        public static List<Machine> All
        {
            get
            {
                if (all != null) return all; var l = new List<Machine>();
                if (File.Exists(FilePath))
                {
                    foreach (Machine m in Json.Deserialize<List<Machine>>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? l)
                    {
                        if (m == null || !Regex.IsMatch(m.Id ?? "", @"\A[0-9a-f]{32}\z") || Server.Check(m.Host ?? "", m.User ?? "", m.Port ?? "") != null) continue;
                        m.Services = (m.Services ?? new List<Service>()).Where(s => s != null && Good(s.Name)).ToList(); if (string.IsNullOrWhiteSpace(m.Name)) m.Name = m.Host; l.Add(m);
                    }
                    return all = l;
                }
                // Сервер, подключённый в прежней версии.
                Server.Load(); all = l; if (Server.Host.Length > 0) { l.Add(new Machine { Name = Server.Host, User = Server.User, Host = Server.Host, Port = Server.Port }); Save(); }
                return l;
            }
        }
        static bool Good(string n) { return Regex.IsMatch(n ?? "", @"\A[A-Za-z0-9_][A-Za-z0-9_.@\-]{0,99}\z"); }
        static void Save()
        {
            string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, Json.Serialize(All), Encoding.UTF8);
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }
        static void Keep() { Save(); if (Changed != null) Changed(); }
        public static Machine Get(string id) { return All.FirstOrDefault(m => m.Id == id); }
        public static Machine At(string user, string host, string port) { return All.FirstOrDefault(m => m.User == user && m.Port == port && string.Equals(m.Host, host, StringComparison.OrdinalIgnoreCase)); }
        // Тот же адрес второй раз не добавляется, у него только меняется имя.
        public static Machine Add(string name, string user, string host, string port)
        {
            Machine m = At(user, host, port); if (m == null) All.Add(m = new Machine { User = user, Host = host, Port = port, Name = host });
            if (name.Trim().Length > 0) m.Name = name.Trim(); Keep(); return m;
        }
        // Исправили имя или адрес. По новому адресу другой сервер, поэтому его сервисы ищем заново.
        public static Machine Change(string id, string name, string user, string host, string port)
        {
            Machine m = Get(id); if (m == null) return Add(name, user, host, port); bool other = m.Host != host || m.Port != port; m.Host = host; m.Port = port; m.User = user; m.Name = name.Trim().Length > 0 ? name.Trim() : host;
            if (other) { m.Services = new List<Service>(); m.Seen = false; m.Memory = m.Disk = -1; m.Bad = ""; m.Tried = DateTime.MinValue; } Keep(); return m;
        }
        public static void Unplace(string id) { Machine m = Get(id); if (m == null || !m.Placed) return; m.X = m.Y = 0; m.Placed = false; Save(); }
        public static void Move(string id, int x, int y) { Machine m = Get(id); if (m == null) return; m.X = x; m.Y = y; m.Placed = true; Save(); }
        // Передвинули один сервис: остальные остаются там, где их видно сейчас. at: место каждого относительно сервера.
        public static void Arrange(string id, Dictionary<Service, System.Windows.Vector> at)
        {
            Machine m = Get(id); if (m == null) return;
            foreach (var p in at) { Service s = m.Services.FirstOrDefault(x => x.Type == p.Key.Type && x.Name == p.Key.Name); if (s == null) continue; s.X = (int)Math.Round(p.Value.X); s.Y = (int)Math.Round(p.Value.Y); s.Placed = true; }
            Save();
        }
        public static void Remove(string id) { All.RemoveAll(m => m.Id == id); Keep(); Areas.Remove(id); }

        // Только смотрит. Строки запуска остаются на сервере: в них бывают ключи, сюда приходят лишь имя, вид и состояние.
        const string Script = @"look() { case ""$(printf %s ""$1"" | tr 'A-Z' 'a-z')"" in *telegram*|*bot*|tg[-_]*|*[-_]tg*) echo bot;; *postgres*|*mysql*|*maria*|*redis*|*mongo*) echo base;; *nginx*|*apache*|*httpd*|*caddy*|*site*|*web*|*next*|*wordpress*) echo site;; *) echo other;; esac; }
T=$(printf '\t')
if command -v systemctl >/dev/null 2>&1; then
for f in /etc/systemd/system/*.service; do [ -f ""$f"" ] && [ ! -L ""$f"" ] || continue; u=$(basename ""$f"" .service); case ""$u"" in *@) continue;; esac
echo ""unit$T$u$T$(look ""$u $(systemctl show -p Description -p ExecStart -p WorkingDirectory ""$u"" 2>/dev/null)"")$T$(systemctl is-active ""$u"" 2>/dev/null)""; done
for u in nginx apache2 httpd caddy postgresql mysql mariadb redis-server mongod; do [ -f ""/etc/systemd/system/$u.service"" ] && continue; systemctl is-active --quiet ""$u"" 2>/dev/null && echo ""unit$T$u$T$(look ""$u"")${T}active""; done
fi
docker ps -a --format '{{.Names}} {{.Image}} {{.State}}' 2>/dev/null | while read -r n i s; do echo ""docker$T$n$T$(look ""$n $i"")$T$s""; done
command -v pm2 >/dev/null 2>&1 && pm2 ls -m 2>/dev/null | awk '/^\+---/{n=$2} /^status/{print n"" ""$3}' | while read -r n s; do echo ""pm2$T$n$T$(look ""$n"")$T$s""; done
{ cat /etc/nginx/sites-enabled/* /etc/nginx/conf.d/*.conf 2>/dev/null | sed 's/#.*//' | grep -oE 'server_name[^;]+' | cut -c12- | tr ' ' '\n'; grep -oE '^[A-Za-z0-9.-]+' /etc/caddy/Caddyfile 2>/dev/null; } | grep -E '^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}$' | grep -v '^www\.' | sort -u | while read -r d; do echo ""site$T$d${T}site${T}active""; done
echo ""health$T$(awk '/^MemTotal/{t=$2} /^MemAvailable/{a=$2} END{if(t&&a)printf ""%d"",(t-a)*100/t}' /proc/meminfo 2>/dev/null)$T$(df -P / 2>/dev/null | awk 'NR==2{print int($5)}')$T-""
echo neoring-end";
        public static List<Service> Parse(string text)
        {
            var l = new List<Service>();
            foreach (string line in text.Split('\n'))
            {
                string[] p = line.TrimEnd('\r').Split('\t'); if (p.Length != 4 || !new[] { "unit", "docker", "pm2", "site" }.Contains(p[0]) || !Good(p[1]) || l.Any(s => s.Type == p[0] && s.Name == p[1])) continue;
                l.Add(new Service { Type = p[0], Name = p[1], Kind = new[] { "bot", "site", "base" }.Contains(p[2]) ? p[2] : "other", On = Regex.IsMatch(p[3], "^(active|running|online)$") });
            }
            // Сначала то, ради чего сервер держат: боты и сайты.
            return l.OrderBy(s => s.Kind == "bot" ? 0 : s.Type == "site" ? 1 : s.Kind == "site" ? 2 : s.Kind == "base" ? 4 : 3).ThenByDescending(s => s.On).Take(12).ToList();
        }
        // Возвращает причину, если сервисы не прочитались.
        // quiet: круги перерисовываются, только если на сервере что-то поменялось.
        public static async Task<string> Scan(Machine m, bool quiet = false) { m.Busy = true; m.Tried = DateTime.UtcNow; string bad = null; try { return bad = await Read(m, quiet); } finally { m.Busy = false; m.Bad = bad ?? ""; } }
        static int Part(string s) { int n; return int.TryParse(s, out n) && n >= 0 && n <= 100 ? n : -1; }
        // Что показать у кольца, когда мышь на круге сервера. Если сведениям больше минуты, узнаём свежие.
        public static string[] Info(Machine m, bool ask)
        {
            if (ask && !m.Busy && DateTime.UtcNow - m.Tried > TimeSpan.FromMinutes(1)) { var t = Scan(m, true); }
            int on = m.Services.Count(s => s.On); var off = m.Services.Where(s => !s.On).Select(s => s.Name).ToList(); string a, b = m.User + "@" + m.Host;
            if (m.Bad.Length > 0) a = "Нет связи: " + m.Bad; else if (!m.Seen) a = "Узнаю, что на нём работает…"; else if (m.Services.Count == 0) a = "Своих сервисов не нашлось"; else a = off.Count > 0 ? "Работает " + on + " из " + m.Services.Count + ", стоит: " + string.Join(", ", off) : "Работает: " + string.Join(", ", m.Services.Select(s => s.Name));
            if (m.Seen && m.Memory >= 0 && m.Disk >= 0) b = "Память " + m.Memory + "%, диск " + m.Disk + "% · " + When(m);
            return new[] { m.Name, a, b };
        }
        public static string When(Machine m) { return m.Busy ? "обновляю…" : m.At == 0 ? "" : Space.Ago(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(m.At).ToLocalTime()); }
        static async Task<string> Read(Machine m, bool quiet)
        {
            Server.Result r; try { r = await Task.Run(() => Server.Run(m.Host, m.User, m.Port, Script, delegate { })); } catch (Exception ex) { return ex.Message; }
            if (!r.Text.Contains("neoring-end")) return r.Text.Split('\n')[0]; if (Get(m.Id) == null) return null;
            var l = Parse(r.Text); Func<List<Service>, string> sum = x => string.Join("|", x.Select(s => s.Type + s.Name + s.Kind + s.On)); bool same = m.Seen && sum(l) == sum(m.Services);
            string[] h = (r.Text.Split('\n').FirstOrDefault(x => x.StartsWith("health\t")) ?? "").Split('\t'); m.Memory = h.Length > 2 ? Part(h[1]) : -1; m.Disk = h.Length > 2 ? Part(h[2]) : -1; m.At = Reminder.Ms(DateTime.UtcNow);
            foreach (Service s in l) { Service was = m.Services.FirstOrDefault(x => x.Type == s.Type && x.Name == s.Name); if (was != null) { s.X = was.X; s.Y = was.Y; s.Placed = was.Placed; } }
            m.Services = l; m.Seen = true; try { if (quiet && same) Save(); else Keep(); } catch (Exception ex) { return ex.Message; } return null;
        }
        public static string Glyph(Service s) { return s.Kind == "bot" ? "\uE99A" : s.Kind == "site" ? "\uE774" : s.Kind == "base" ? "\uE8F1" : "\uE713"; }
        public static string Say(Service s) { return s.Kind == "bot" ? "Телеграм-бот или другой бот" : s.Kind == "site" ? "Сайт" : s.Kind == "base" ? "База данных" : "Сервис"; }
        // Состояние и последние записи: ничего не меняет.
        public static string Look(Service s)
        {
            return s.Type == "unit" ? "systemctl status " + s.Name + " --no-pager -n 0\necho\njournalctl -u " + s.Name + " -n 40 --no-pager" : s.Type == "docker" ? "docker ps -a --filter name=" + s.Name + "\necho\ndocker logs --tail 40 " + s.Name : "pm2 ls -m\npm2 logs " + s.Name + " --lines 40 --nostream";
        }
    }
}
