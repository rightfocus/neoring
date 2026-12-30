// Память и настройки браузера внутри NeoRing: закреплённые окошки, история, загрузки, прокси, защита.
// Настройки и окошки лежат в BrowserSettings.json, история в BrowserHistory.json рядом с программой.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace NeoRing
{
    class SurfPin { public string Url = "", Name = ""; public double X, Y, W, H, Near = 1; public bool Film; } // закреплённое окошко: что открыто и где стоит
    class SurfSet { public string Proxy = "system", Server = "", Search = "google", Guard = "balanced"; public bool Ads = true, Past = true; public List<SurfPin> Pins = new List<SurfPin>(); }
    class SurfPast { public string Url = "", Name = "", From = ""; public DateTime At; public int Sec, Len; } // Sec, Len: место в ролике и его длина в секундах; From: phone, если страницу открывали в телефоне
    class SurfLoad { public string Name = "", Path = "", State = "run"; public long Got, All; public CoreWebView2DownloadOperation Op; public BrowserWindow By; } // State: run, done, stop

    static class Surf
    {
        static string Beside(string f) { return Path.Combine(Path.GetDirectoryName(Config.Exe), f); }
        static string SetPath { get { return Beside("BrowserSettings.json"); } } static string PastPath { get { return Beside("BrowserHistory.json"); } }
        static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = 50000000 }; } }
        public static readonly string[][] Engines = { new[] { "google", "Google", "https://www.google.com/search?q=" }, new[] { "yandex", "Яндекс", "https://yandex.ru/search/?text=" }, new[] { "duck", "DuckDuckGo", "https://duckduckgo.com/?q=" }, new[] { "bing", "Bing", "https://www.bing.com/search?q=" } };
        public static readonly string[][] Guards = { new[] { "balanced", "Обычная" }, new[] { "strict", "Строгая" }, new[] { "none", "Выключена" } };
        public static readonly string[][] Proxies = { new[] { "system", "Как в Windows" }, new[] { "none", "Без прокси" }, new[] { "own", "Свой адрес" } };

        static SurfSet set; static bool broken;
        public static SurfSet Now
        {
            get
            {
                if (set != null) return set; set = new SurfSet(); if (!File.Exists(SetPath)) return set;
                try
                {
                    var s = Json.Deserialize<SurfSet>(File.ReadAllText(SetPath, Encoding.UTF8)); if (s == null) throw new InvalidOperationException("файл пустой");
                    if (!Engines.Any(x => x[0] == s.Search)) s.Search = "google"; if (!Guards.Any(x => x[0] == s.Guard)) s.Guard = "balanced"; if (!Proxies.Any(x => x[0] == s.Proxy) || s.Proxy == "own" && Proxy(s.Server) == null) s.Proxy = "system"; s.Pins = (s.Pins ?? new List<SurfPin>()).Where(p => p != null && SiteMarks.Good(p.Url)).ToList(); set = s;
                }
                catch (Exception ex) { broken = true; App.Notify("Настройки браузера не прочитались", ex.Message); } // такой файл не затираем
                return set;
            }
        }
        static void Write(string path, object o) { string tmp = path + ".tmp"; File.WriteAllText(tmp, Json.Serialize(o), new UTF8Encoding(false)); if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path); }
        public static void Save() { SurfSet s = Now; if (broken) throw new InvalidOperationException("Файл BrowserSettings.json повреждён, поэтому настройки браузера не сохраняются"); Write(SetPath, s); }
        public static void Pins(List<SurfPin> l) { if (Json.Serialize(l) == Json.Serialize(Now.Pins)) return; Now.Pins = l; if (broken) return; try { Save(); } catch (Exception ex) { App.Notify("Окошки не сохранились", ex.Message); } }

        public static string Find(string s) { return Engines.First(x => x[0] == Now.Search)[2] + Uri.EscapeDataString(s); }
        // Адрес прокси: только сервер и порт. Имя и пароль, если они нужны, браузер спросит сам.
        public static string Proxy(string s) { s = (s ?? "").Trim().TrimEnd('/'); Match m = Regex.Match(s, @"\A(?:(https?|socks[45])://)?([A-Za-z0-9](?:[A-Za-z0-9.\-]*[A-Za-z0-9])?):(\d{1,5})\z", RegexOptions.IgnoreCase); int port; return m.Success && int.TryParse(m.Groups[3].Value, out port) && port > 0 && port < 65536 ? s.ToLowerInvariant() : null; }
        public static string Args { get { SurfSet s = Now; string p = Proxy(s.Server); return s.Proxy == "none" ? "--no-proxy-server" : s.Proxy == "own" && p != null ? "--proxy-server=\"" + p + "\" --proxy-bypass-list=\"<local>;10.0.0.0/8;172.16.0.0/12;192.168.0.0/16\"" : null; } }
        public static CoreWebView2TrackingPreventionLevel Level { get { return Now.Guard == "strict" ? CoreWebView2TrackingPreventionLevel.Strict : Now.Guard == "none" ? CoreWebView2TrackingPreventionLevel.None : CoreWebView2TrackingPreventionLevel.Balanced; } }

        // Одна и та же страница бывает с разными хвостами в адресе: метки рекламы, время в ролике, список.
        static readonly Regex Tail = new Regex(@"\A(utm_\w+|fbclid|gclid|yclid|si|pp|feature|ref_src)\z", RegexOptions.IgnoreCase);
        public static string Key(string url)
        {
            Uri u; if (!SiteMarks.Good(url) || !Uri.TryCreate(url, UriKind.Absolute, out u)) return ""; string host = Regex.Replace(u.Host.ToLowerInvariant(), @"\A(www|m)\.", ""), path = u.AbsolutePath.TrimEnd('/');
            var q = u.Query.TrimStart('?').Split('&').Where(x => x.Length > 0 && !Tail.IsMatch(x.Split('=')[0])).ToList();
            if (host == "youtu.be" && path.Length > 1) { host = "youtube.com"; q = new List<string> { "v=" + path.Substring(1) }; path = "/watch"; } else if (host == "youtube.com" && path == "/watch") q.RemoveAll(x => !x.StartsWith("v="));
            q.Sort(StringComparer.Ordinal); return host + (u.IsDefaultPort ? "" : ":" + u.Port) + path + "?" + string.Join("&", q) + (u.Fragment.Contains("/") ? u.Fragment : "");
        }

        // ---- история ----
        static List<SurfPast> past; static bool lost; static DispatcherTimer later; public static event Action Changed; static void Tell() { var c = Changed; if (c != null) c(); }
        public static List<SurfPast> Past
        {
            get
            {
                if (past != null) return past; past = new List<SurfPast>(); if (!File.Exists(PastPath)) return past;
                try { var l = Json.Deserialize<List<SurfPast>>(File.ReadAllText(PastPath, Encoding.UTF8)); if (l == null) throw new InvalidOperationException("файл пустой"); past = l.Where(x => x != null && SiteMarks.Good(x.Url)).ToList(); foreach (SurfPast x in past) { x.Name = x.Name ?? ""; x.From = x.From ?? ""; x.At = x.At.ToLocalTime(); } }
                catch (Exception) { lost = true; } return past;
            }
        }
        public static bool Lost { get { return Past != null && lost; } }
        public static void Went(string url, string name)
        {
            if (!Now.Past || !SiteMarks.Good(url) || Lost) return; string k = Key(url); SurfPast was = Past.FirstOrDefault(x => Key(x.Url) == k); Past.RemoveAll(x => Key(x.Url) == k); Past.Insert(0, new SurfPast { Url = url, Name = SiteMarks.Tidy(name, url), At = DateTime.Now, Sec = was == null ? 0 : was.Sec, Len = was == null ? 0 : was.Len }); if (Past.Count > 2000) Past.RemoveRange(2000, Past.Count - 2000); Later(); Tell();
        }
        static void Later() { if (later == null) { later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; later.Tick += delegate { later.Stop(); try { Write(PastPath, Past); } catch (Exception ex) { App.Notify("История не сохранилась", ex.Message); } }; } later.Stop(); later.Start(); }
        public static void Drop(SurfPast x) { Past.Remove(x); if (!lost) Later(); Tell(); }
        public static void Clear() { if (later != null) later.Stop(); past = new List<SurfPast>(); lost = false; File.Delete(PastPath); Tell(); }

        // ---- место в ролике ----
        // Возвращает «секунда длина адрес» самого заметного ролика. want больше нуля: сначала перейти к этой секунде. Рекламу и прямые эфиры пропускает.
        public static string Seat(int want)
        {
            return "(function(w){if(document.querySelector('.ad-showing'))return '';var b=null,n=0;document.querySelectorAll('video').forEach(function(v){var r=v.getBoundingClientRect(),a=r.width*r.height;if(!v.paused)a=a*4+1;if(a>n&&isFinite(v.duration)&&v.duration>=45){n=a;b=v}});if(!b)return '';if(w>0&&w<b.duration&&(b.currentTime<w-3||b.currentTime>w+30))b.currentTime=w;return Math.floor(b.currentTime)+' '+Math.floor(b.duration)+' '+location.href})(" + want + ")";
        }
        class Spot { public int Sec; public DateTime Till; } static readonly Dictionary<string, Spot> wants = new Dictionary<string, Spot>(); // какие ролики ждут перемотки: закреплённых окошек бывает несколько
        public static bool Unfinished(SurfPast x) { return x.Sec >= 10 && x.Len > 0 && x.Sec < x.Len - 15; }
        public static string Clock(int s) { return s >= 3600 ? s / 3600 + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00") : s / 60 + ":" + (s % 60).ToString("00"); }
        // Следующее открытие этого адреса продолжит ролик с сохранённого места.
        public static void Resume(string url, int sec) { string k = Key(url); wants.Remove(k); if (sec > 0 && k.Length > 0) wants[k] = new Spot { Sec = sec, Till = DateTime.Now.AddSeconds(90) }; }
        // Ролик открыли обычным путём, не из истории: начатый продолжается сам. Время в ссылке важнее, а песни в YouTube Music играют с начала.
        public static void Back(string url, bool ours = false) // ours: своё окошко после перезапуска, время в его адресе уже старое
        {
            string k = Key(url); if (k.Length == 0 || !Now.Past || Lost || k.StartsWith("music.youtube.com") || !ours && Regex.IsMatch(url, @"[?&#](t|start|time_continue)=\d") || Want(url) > 0) return;
            SurfPast x = Past.FirstOrDefault(y => Key(y.Url) == k); if (x != null && Unfinished(x)) Resume(url, x.Sec);
        }
        public static void Wait(string url) { Spot w; if (Want(url) > 0 && wants.TryGetValue(Key(url), out w)) w.Till = DateTime.Now.AddSeconds(90); } // реклама или медленная загрузка: сохранённое место не теряем
        public static int Want(string url) { Spot w; return wants.Count > 0 && wants.TryGetValue(Key(url), out w) && DateTime.Now < w.Till ? w.Sec : 0; }
        public static void Arrived(string url) { wants.Remove(Key(url)); }
        public static void Seated(string url, int sec, int len)
        {
            if (!Now.Past || Lost || sec < 5 || len < 45) return; string k = Key(url); if (k.Length == 0) return; SurfPast x = Past.FirstOrDefault(y => Key(y.Url) == k); if (x == null || x.Sec == sec) return; x.Sec = Math.Min(sec, len); x.Len = len; x.At = DateTime.Now; x.From = ""; if (Past[0] != x) { Past.Remove(x); Past.Insert(0, x); Tell(); } if (later == null || !later.IsEnabled) Later();
        }

        // ---- браузер в телефоне ----
        static string S(Dictionary<string, object> q, string k) { object v; return q.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : ""; }
        static int N(Dictionary<string, object> q, string k) { int n; return int.TryParse(S(q, k), out n) ? Math.Max(0, Math.Min(1000000, n)) : 0; }
        // sync: телефон прислал свои страницы (items) и убранные (gone), в ответ получает общий список. open: открыть страницу на компьютере. Только в потоке окон.
        public static Dictionary<string, object> Phone(string act, Dictionary<string, object> q)
        {
            if (act == "open")
            {
                string to = S(q, "url"); if (!SiteMarks.Good(to)) throw new InvalidOperationException("Это не адрес сайта"); Resume(to, N(q, "sec")); App.NewBrowser(to); return new Dictionary<string, object>();
            }
            if (act != "sync") throw new InvalidOperationException("Эта версия NeoRing так не умеет");
            bool on = Now.Past && !Lost, hit = false; object v; var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            if (on)
            {
                if (q.TryGetValue("gone", out v) && v is System.Collections.IEnumerable && !(v is string)) foreach (object o in (System.Collections.IEnumerable)v)
                {
                    var g = o as Dictionary<string, object>; if (g == null) continue; string k = Key(S(g, "url")); double at; double.TryParse(S(g, "at"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out at); at = Math.Max(0, Math.Min(4e12, at));
                    if (k.Length > 0 && Past.RemoveAll(x => Key(x.Url) == k && x.At <= epoch.AddMilliseconds(at).ToLocalTime()) > 0) hit = true; // открытое позже того, как убрали, остаётся
                }
                if (q.TryGetValue("items", out v) && v is System.Collections.IEnumerable && !(v is string)) foreach (object o in (System.Collections.IEnumerable)v)
                {
                    var i = o as Dictionary<string, object>; if (i == null) continue; string url = S(i, "url"), k = Key(url); double ms; if (k.Length == 0 || !double.TryParse(S(i, "at"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ms)) continue;
                    DateTime at = epoch.AddMilliseconds(Math.Max(0, Math.Min(4e12, ms))).ToLocalTime(); if (at > DateTime.Now) at = DateTime.Now; SurfPast was = Past.FirstOrDefault(x => Key(x.Url) == k); if (was != null && was.At >= at) continue; // на компьютере смотрели позже
                    int sec = N(i, "sec"), len = N(i, "len"); if (len == 0 && was != null) { sec = was.Sec; len = was.Len; } Past.RemoveAll(x => Key(x.Url) == k); int to = Past.FindIndex(x => x.At <= at); Past.Insert(to < 0 ? Past.Count : to, new SurfPast { Url = url, Name = SiteMarks.Tidy(S(i, "name"), url), At = at, Sec = Math.Min(sec, len), Len = len, From = "phone" }); hit = true;
                }
                if (Past.Count > 2000) Past.RemoveRange(2000, Past.Count - 2000); if (hit) { Later(); Tell(); }
            }
            return new Dictionary<string, object> { { "on", on }, { "items", Past.Where(x => x.Url.Length <= 2000).OrderByDescending(x => x.At).Take(300).Select(x => new Dictionary<string, object> { { "url", x.Url }, { "name", x.Name }, { "at", (long)(x.At.ToUniversalTime() - epoch).TotalMilliseconds }, { "sec", x.Sec }, { "len", x.Len }, { "from", x.From } }).ToList() } };
        }

        // Подсказки под адресом: сначала закладки, потом история. Набранное никуда не отправляется.
        public static List<string[]> Hints(string q)
        {
            string[] w = q.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); var l = new List<string[]>(); var seen = new HashSet<string>(); Func<string, string, bool> fit = (n, u) => w.All(x => (n + " " + u).IndexOf(x, StringComparison.CurrentCultureIgnoreCase) >= 0);
            try { foreach (SiteMark m in SiteMarks.Load()) if (l.Count < 6 && fit(m.Name, m.Url) && seen.Add(Key(m.Url))) l.Add(new[] { "\uE735", m.Name, m.Url }); } catch (Exception) { } // причину покажет окно закладок
            foreach (SurfPast p in Past) { if (l.Count >= 6) break; if (fit(p.Name, p.Url) && seen.Add(Key(p.Url))) l.Add(new[] { "\uE81C", p.Name, p.Url }); } return l;
        }

        // ---- загрузки ----
        public static readonly List<SurfLoad> Loads = new List<SurfLoad>();
        public static void Load(CoreWebView2DownloadOperation op, string path, BrowserWindow by, Action end)
        {
            var d = new SurfLoad { Op = op, Path = path, Name = Path.GetFileName(path), By = by, All = (long)(op.TotalBytesToReceive ?? 0) }; Loads.Insert(0, d); DateTime told = DateTime.MinValue; Tell();
            op.BytesReceivedChanged += delegate { try { d.Got = op.BytesReceived; } catch (Exception) { return; } if ((DateTime.UtcNow - told).TotalMilliseconds < 400) return; told = DateTime.UtcNow; Tell(); };
            op.StateChanged += delegate
            {
                try { d.State = op.State == CoreWebView2DownloadState.Completed ? "done" : op.State == CoreWebView2DownloadState.Interrupted ? "stop" : "run"; d.Got = op.BytesReceived; d.Path = op.ResultFilePath; d.Name = Path.GetFileName(d.Path); } catch (Exception) { d.State = "stop"; }
                if (d.State == "done") App.Notify("Скачано", d.Name); else if (d.State == "stop") App.Notify("Не скачалось", d.Name); if (d.State != "run") end(); Tell();
            };
        }
        public static string Size(long b) { return b < 1024 * 1024 ? Math.Max(1, b / 1024) + " КБ" : b < 1024L * 1024 * 1024 ? (b / 1048576.0).ToString("0.#") + " МБ" : (b / 1073741824.0).ToString("0.##") + " ГБ"; }

        // Профиль браузера: из открытой страницы или, если её нет, на минуту создаём невидимую.
        public static async Task Profile(Func<CoreWebView2Profile, Task> a)
        {
            CoreWebView2 c = BrowserWindow.Live; if (c != null) { await a(c.Profile); return; } CoreWebView2Environment env = await Web.Env(); CoreWebView2Controller v = await env.CreateCoreWebView2ControllerAsync(new IntPtr(-3)); try { await a(v.CoreWebView2.Profile); } finally { v.Close(); }
        }
        // Есть ли связь и быстро ли отвечает сайт. Проверяем только по нажатию.
        public static string Check(string host, int port)
        {
            if (!NetworkInterface.GetIsNetworkAvailable()) return "Компьютер не подключён к сети."; var up = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count > 0);
            string by = up == null ? "" : up.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Подключение: Wi-Fi. " : up.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? "Подключение: кабель. " : ""; var t = Stopwatch.StartNew();
            try { var ips = System.Net.Dns.GetHostAddresses(host); long dns = t.ElapsedMilliseconds; if (ips.Length == 0) return by + "Адрес " + host + " не нашёлся."; t.Restart(); using (var c = new TcpClient()) { if (!c.ConnectAsync(host, port).Wait(6000)) return by + host + " не ответил за 6 секунд."; } return by + host + " отвечает за " + Math.Max(1, t.ElapsedMilliseconds) + " мс, адрес нашёлся за " + Math.Max(1, dns) + " мс."; }
            catch (Exception) { return by + host + " не отвечает. Проверьте интернет или прокси."; }
        }
    }

    // Одно окно на всё, что не нужно каждый день: история, загрузки, настройки.
    class SurfWindow : NeoWindow
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } }
        readonly StackPanel list = new StackPanel(); readonly Dictionary<string, Button> tabs = new Dictionary<string, Button>(); string tab = "past"; bool closed, busy; Border sites;
        readonly TextBox find = new TextBox { Height = 34, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 4, 0, 6), VerticalContentAlignment = VerticalAlignment.Center }, server = new TextBox { Height = 34, Width = 230, MaxLength = 300, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center }; readonly TextBlock empty = new TextBlock { Text = "Найти в истории", Foreground = Brushes.White, Opacity = .5 }; readonly Grid top = new Grid();
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 6) }); public BrowserWindow From;

        public SurfWindow() : base("Браузер", true)
        {
            Width = 500; Height = 600; MinWidth = 400; MinHeight = 300; AutomationProperties.SetName(find, "Найти в истории"); AutomationProperties.SetName(server, "Адрес прокси"); top.Children.Add(find); top.Children.Add(empty); Hint.Follow(empty, find);
            var chips = new WrapPanel(); foreach (string[] k in new[] { new[] { "past", "История" }, new[] { "load", "Загрузки" }, new[] { "set", "Настройки" } }) { string id = k[0]; var b = tabs[id] = new Button { Content = k[1], Height = 34, FontSize = 13, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 6) }; b.Click += delegate { Tab(id); }; chips.Children.Add(b); }
            var p = new DockPanel(); foreach (UIElement x in new UIElement[] { chips, top }) { DockPanel.SetDock(x, Dock.Top); p.Children.Add(x); } DockPanel.SetDock(status, Dock.Bottom); p.Children.Add(status); p.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); Body = p;
            find.TextChanged += delegate { Fill(); }; Action fresh = delegate { Dispatcher.BeginInvoke(new Action(delegate { if (!closed && tab != "set") Fill(); })); }; Surf.Changed += fresh; Closed += delegate { closed = true; Surf.Changed -= fresh; }; Fill();
        }
        public void Tab(string id) { tab = id; status.Text = ""; Fill(); }
        static Button Small(string s) { return new Button { Content = s, Height = 26, FontSize = 12, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 6, 6, 0), Focusable = false }; }
        static TextBlock Words(string s, double size, Brush b) { return new TextBlock { Text = s, FontSize = size, Foreground = b, TextTrimming = TextTrimming.CharacterEllipsis }; }
        static TextBlock Note(string s) { return new TextBlock { Text = s, Foreground = Dim, TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(4) }; }
        static Border Box(UIElement x) { return new Border { Child = x, Background = Calm, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 0, 4, 8) }; }
        void Fill()
        {
            foreach (var b in tabs) if (b.Key == tab) { b.Value.Background = Deep; b.Value.Foreground = Brushes.White; } else { b.Value.ClearValue(BackgroundProperty); b.Value.ClearValue(ForegroundProperty); }
            top.Visibility = tab == "past" ? Visibility.Visible : Visibility.Collapsed; var was = server.Parent as Panel; if (was != null) was.Children.Remove(server); list.Children.Clear(); sites = null; if (tab == "past") Past(); else if (tab == "load") Loads(); else Options();
        }
        void Past()
        {
            string q = find.Text.Trim(); var see = Surf.Past.Where(x => q.Length == 0 || (x.Name + " " + x.Url).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList(); if (see.Count == 0) list.Children.Add(Note(Surf.Lost ? "Файл истории повреждён, поэтому новые страницы не записываются. Очистите историю в настройках." : q.Length > 0 ? "Ничего не нашлось" : Surf.Now.Past ? "Здесь появятся открытые страницы" : "История выключена в настройках"));
            foreach (SurfPast y in see.Take(200))
            {
                SurfPast x = y; var row = new DockPanel(); var del = new Button { Content = "\uE711", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Width = 28, Height = 28, Padding = new Thickness(0), Background = Brushes.Transparent, Focusable = false, ToolTip = "Убрать из истории" }; AutomationProperties.SetName(del, "Убрать из истории: " + x.Name); DockPanel.SetDock(del, Dock.Right); del.Click += delegate { Surf.Drop(x); }; row.Children.Add(del);
                var t = new StackPanel(); t.Children.Add(Words(x.Name, 14, Brushes.White)); t.Children.Add(Words((Surf.Unfinished(x) ? "продолжить с " + Surf.Clock(x.Sec) + " · " : "") + SiteMarks.Host(x.Url) + " · " + Space.Ago(x.At) + (x.From == "phone" ? " · с телефона" : ""), 12, Dim)); row.Children.Add(t); var box = Box(row); box.Cursor = Cursors.Hand; box.MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { if (del.IsMouseOver) return; Surf.Resume(x.Url, Surf.Unfinished(x) ? x.Sec : 0); BrowserWindow.Visit(x.Url, From, this); }; list.Children.Add(box);
            }
        }
        void Loads()
        {
            if (Surf.Loads.Count == 0) list.Children.Add(Note("Скачанные файлы появятся здесь. Сами они лежат в папке «Загрузки»."));
            foreach (SurfLoad y in Surf.Loads.Take(100))
            {
                SurfLoad d = y; var p = new StackPanel(); p.Children.Add(Words(d.Name, 14, Brushes.White)); p.Children.Add(Words(d.State == "done" ? "Скачано, " + Surf.Size(d.Got) : d.State == "stop" ? "Остановлено" : d.All > 0 ? Surf.Size(d.Got) + " из " + Surf.Size(d.All) : Surf.Size(d.Got), 12, Dim)); var row = new WrapPanel(); Action<string, Action> add = delegate(string s, Action a) { var b = Small(s); AutomationProperties.SetName(b, s + ": " + d.Name); b.Click += delegate { Try(null, a); }; row.Children.Add(b); };
                if (d.State == "run" && d.All > 0) p.Children.Add(new ProgressBar { Height = 4, Maximum = 1, Value = Math.Min(1, d.Got / (double)d.All), Margin = new Thickness(0, 7, 0, 0), BorderThickness = new Thickness(0), Background = Calm, Foreground = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)) });
                if (d.State == "run") add("Отменить", delegate { d.Op.Cancel(); }); else if (d.State == "done") { add("Открыть", delegate { Actions.Start(d.Path, ""); }); add("Показать в папке", delegate { Actions.Start("explorer.exe", "/select,\"" + d.Path + "\""); }); } Off(d, row); p.Children.Add(row); list.Children.Add(Box(p));
            }
        }
        void Off(SurfLoad d, WrapPanel row) { if (d.State == "run") return; var b = Small("Убрать из списка"); AutomationProperties.SetName(b, "Убрать из списка: " + d.Name); b.Click += delegate { Surf.Loads.Remove(d); Fill(); }; row.Children.Add(b); }
        void Try(string done, Action a) { try { a(); if (done != null) status.Text = done; } catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; } }
        async void Slow(string wait, string done, Func<Task> a) { if (busy) return; busy = true; status.Text = wait; try { await a(); if (!closed) status.Text = done ?? status.Text; } catch (Exception ex) { if (!closed) status.Text = "Не получилось: " + ex.Message; } finally { busy = false; } }
        ComboBox Pick(string name, string[][] all, string now, Action<string> a)
        {
            var c = new ComboBox { Width = 190, Height = 34, HorizontalAlignment = HorizontalAlignment.Right }; foreach (string[] x in all) c.Items.Add(x[1]); c.SelectedIndex = Math.Max(0, Array.FindIndex(all, x => x[0] == now)); AutomationProperties.SetName(c, name); c.SelectionChanged += delegate { if (c.SelectedIndex >= 0) a(all[c.SelectedIndex][0]); }; return c;
        }
        void Line(string name, FrameworkElement what) { var g = new DockPanel(); what.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(what, Dock.Right); g.Children.Add(what); g.Children.Add(new TextBlock { Text = name, Foreground = Brushes.White, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }); list.Children.Add(Box(g)); }
        CheckBox Flip(string name, bool on, Action<bool> a) { var c = new CheckBox { IsChecked = on }; AutomationProperties.SetName(c, name); c.Click += delegate { Try("Сохранено", delegate { a(c.IsChecked == true); Surf.Save(); }); }; return c; }
        void Options()
        {
            SurfSet s = Surf.Now; server.Text = s.Server; var own = new WrapPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = s.Proxy == "own" ? Visibility.Visible : Visibility.Collapsed }; server.ToolTip = "Например 10.0.0.5:3128 или socks5://proxy.example.com:1080"; own.Children.Add(server); var use = Small("Применить"); use.Height = 34; use.Margin = new Thickness(8, 0, 0, 0); own.Children.Add(use);
            var net = new StackPanel(); var line = new DockPanel(); var pick = Pick("Прокси", Surf.Proxies, s.Proxy, delegate(string k) { own.Visibility = k == "own" ? Visibility.Visible : Visibility.Collapsed; if (k != "own") Route(k, s.Server); else status.Text = "Напишите адрес и порт прокси и нажмите «Применить»"; }); DockPanel.SetDock(pick, Dock.Right); line.Children.Add(pick); line.Children.Add(new TextBlock { Text = "Прокси", Foreground = Brushes.White, FontSize = 14, VerticalAlignment = VerticalAlignment.Center }); net.Children.Add(line); net.Children.Add(own);
            use.Click += delegate { string p = Surf.Proxy(server.Text); if (p == null) status.Text = "Нужен адрес с портом, например 10.0.0.5:3128. Имя и пароль сюда писать не надо: если они нужны, браузер спросит сам."; else Route("own", p); };
            var test = Small("Проверить связь"); test.HorizontalAlignment = HorizontalAlignment.Left; test.Click += delegate { string host = null; int port = 443; string at = From != null && From.Alive ? From.Page : null; Uri u = new Uri(s.Proxy == "own" ? (s.Server.Contains("://") ? "" : "http://") + s.Server : at ?? Surf.Find("")); host = u.Host; port = u.Port > 0 ? u.Port : 1080; string got = ""; Slow("Проверяю…", null, async delegate { got = await Task.Run(() => Surf.Check(host, port)); if (!closed) status.Text = got; }); }; net.Children.Add(test); list.Children.Add(Box(net));
            Line("Искать через", Pick("Искать через", Surf.Engines, s.Search, delegate(string k) { Try("Сохранено", delegate { s.Search = k; Surf.Save(); }); }));
            Line("Скрывать рекламу", Flip("Скрывать рекламу", s.Ads, on => s.Ads = on));
            Line("Защита от слежки", Pick("Защита от слежки", Surf.Guards, s.Guard, delegate(string k) { Try("Сохранено", delegate { s.Guard = k; Surf.Save(); if (BrowserWindow.Live != null) BrowserWindow.Live.Profile.PreferredTrackingPreventionLevel = Surf.Level; }); }));
            Line("Запоминать историю", Flip("Запоминать историю", s.Past, on => s.Past = on));
            var clean = new StackPanel(); clean.Children.Add(Words("Очистить", 14, Brushes.White)); var row = new WrapPanel(); clean.Children.Add(row);
            Action<string, string, Action> add = delegate(string name, string ask, Action a) { var b = Small(name); b.Click += delegate { if (Confirm(this, ask, "Очистить")) a(); }; row.Children.Add(b); };
            add("Историю", "Удалить всю историю браузера? Закладки останутся. Вернуть историю будет нельзя.", delegate { Slow("Удаляю…", "История удалена", async delegate { Surf.Clear(); await Surf.Profile(p => p.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.BrowsingHistory | CoreWebView2BrowsingDataKinds.DownloadHistory)); }); });
            add("Временные файлы", "Удалить временные файлы сайтов? Входы и закладки останутся.", delegate { Slow("Удаляю…", "Временные файлы удалены", () => Surf.Profile(p => p.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage))); });
            add("Входы на сайты", "Выйти со всех сайтов в браузере NeoRing? Придётся входить заново.", delegate { Slow("Удаляю…", "Готово: вы вышли со всех сайтов", () => Surf.Profile(p => p.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.AllSite))); }); list.Children.Add(Box(clean));
            if (BrowserWindow.Live != null) Rights();
        }
        // Что сайтам уже разрешили или запретили: камера, микрофон, место и другое.
        static readonly Dictionary<string, string> Kinds = new Dictionary<string, string> { { "Camera", "камера" }, { "Microphone", "микрофон" }, { "Geolocation", "местоположение" }, { "Notifications", "уведомления" }, { "ClipboardRead", "буфер обмена" }, { "MultipleAutomaticDownloads", "несколько загрузок сразу" }, { "Autoplay", "автозапуск видео" } };
        async void Rights()
        {
            try
            {
                CoreWebView2Profile p = BrowserWindow.Live.Profile; var l = await p.GetNonDefaultPermissionSettingsAsync(); if (closed || tab != "set" || sites != null || l.Count == 0) return; var s = new StackPanel(); s.Children.Add(Words("Разрешения сайтов", 14, Brushes.White));
                foreach (CoreWebView2PermissionSetting y in l) { CoreWebView2PermissionSetting x = y; string kind; if (!Kinds.TryGetValue(x.PermissionKind.ToString(), out kind)) kind = "другое"; string name = SiteMarks.Host(x.PermissionOrigin) + ": " + kind + (x.PermissionState == CoreWebView2PermissionState.Allow ? ", можно" : ", нельзя"); var row = new DockPanel(); var b = Small("Забыть"); AutomationProperties.SetName(b, "Забыть: " + name); DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); var t = Words(name, 13, Dim); t.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(t); b.Click += delegate { Slow("", "Сайт спросит снова", async delegate { await p.SetPermissionStateAsync(x.PermissionKind, x.PermissionOrigin, CoreWebView2PermissionState.Default); s.Children.Remove(row); }); }; s.Children.Add(row); }
                sites = Box(s); list.Children.Add(sites);
            }
            catch (Exception) { } // список разрешений не главное: остальные настройки уже показаны
        }
        // Прокси браузер читает только при запуске, поэтому страницы откроются заново.
        void Route(string kind, string at)
        {
            SurfSet s = Surf.Now; if (s.Proxy == kind && s.Server == at) { status.Text = "Уже так"; return; } if (Surf.Loads.Any(d => d.State == "run") && !Confirm(this, "Сейчас что-то скачивается, и загрузка прервётся. Продолжить?", "Продолжить")) { Fill(); return; } string k0 = s.Proxy, a0 = s.Server;
            Slow("Перезапускаю страницы…", "Готово. Открытые страницы загрузились заново", async delegate { s.Proxy = kind; s.Server = at; try { Surf.Save(); await BrowserWindow.Renew(); } catch (Exception) { s.Proxy = k0; s.Server = a0; try { Surf.Save(); } catch (Exception) { } if (!closed) Fill(); throw; } });
        }
    }

    // Такая страница уже открыта: перейти к ней или открыть ещё одну.
    class TwinWindow : NeoWindow
    {
        public string Said = ""; public static Func<string, string> Test; // Test: ответ в проверках
        TwinWindow(string name, Window owner) : base("Страница уже открыта", false)
        {
            Owner = owner; WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner; Topmost = owner == null || owner.Topmost; SizeToContent = SizeToContent.WidthAndHeight; ShowInTaskbar = false;
            var go = new Button { Content = "Перейти к ней", IsDefault = true, Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), Margin = new Thickness(0, 0, 8, 0) }; var more = new Button { Content = "Открыть ещё одну" }; go.Click += delegate { Said = "go"; DialogResult = true; }; more.Click += delegate { Said = "more"; DialogResult = true; }; PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) }; row.Children.Add(go); row.Children.Add(more); var p = new StackPanel { Width = 340 }; p.Children.Add(Plate(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, MaxHeight = 70, TextTrimming = TextTrimming.CharacterEllipsis })); p.Children.Add(row); Body = p;
        }
        public static string Ask(string name, Window owner) { if (Test != null) return Test(name); var w = new TwinWindow(name, owner != null && owner.IsVisible ? owner : null); w.ShowDialog(); return w.Said; }
    }
}
