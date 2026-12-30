// Уведомления с телефона: неоновые карточки в правом нижнем углу. Приходят только от приложений, которые человек отметил на телефоне.
// Не звучат, не забирают фокус и исчезают сами. Все за последние сутки видны у кольца под «Информацией про вашу жизнь». Список лежит в Alerts.dat, его открывает только эта учётная запись Windows, а то, что старше суток, стирается.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    class Alert { public string Id = "", App = "", Title = "", Text = ""; public DateTime Time; }

    static class Alerts
    {
        public const string Name = "Уведомления с телефона"; public const int Many1 = 500; static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Alerts.dat"); static readonly byte[] Salt = Encoding.UTF8.GetBytes("NeoRing.Alerts"); static readonly System.Web.Script.Serialization.JavaScriptSerializer Json = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 1 << 26 };
        public static readonly List<Alert> All = Load(); public static event Action Changed; // All: новые сверху, только в потоке окон
        static bool Old(Alert a) { return (DateTime.UtcNow - a.Time).TotalHours > 24; }
        static List<Alert> Load()
        {
            try { if (File.Exists(FilePath)) return (Json.Deserialize<List<Alert>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Salt, DataProtectionScope.CurrentUser))) ?? new List<Alert>()).Where(a => a != null && a.Id != null && a.App != null && a.Title != null && a.Text != null).Select(a => { a.Time = a.Time.ToUniversalTime(); return a; }).Where(a => !Old(a)).OrderByDescending(a => a.Time).ToList(); } catch (Exception) { } // файл повреждён: начинаем заново
            return new List<Alert>();
        }
        static void Save() { try { if (All.Count == 0) { File.Delete(FilePath); return; } string tmp = FilePath + ".tmp"; File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Serialize(All)), Salt, DataProtectionScope.CurrentUser)); if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); } catch (IOException) { } catch (UnauthorizedAccessException) { } } // не записалось сейчас, запишется со следующим
        // То же самое уведомление обновилось (дописался текст, сдвинулись проценты) или это новое сообщение с тем же номером: такие остаются в списке отдельно.
        static string Bare(string s) { return Regex.Replace(s, @"[\d\W]+", " ").Trim(); }
        static bool Same(Alert a, Alert b) { return a.Id == b.Id && (Math.Abs((a.Time - b.Time).TotalSeconds) < 1 || a.Title == b.Title && (Bare(a.Text) == Bare(b.Text) || a.Text.Contains(b.Text)) || a.Text == b.Text && Bare(a.Title) == Bare(b.Title)); }
        static void Add(Alert a) { All.RemoveAll(b => Same(a, b)); int i = All.FindIndex(b => b.Time <= a.Time); All.Insert(i < 0 ? All.Count : i, a); }
        static void Tell() { All.RemoveAll(Old); while (All.Count > Many1) All.RemoveAt(All.Count - 1); Save(); var c = Changed; if (c != null) c(); }
        public static void Clear() { All.Clear(); if (cards != null) cards.Close(); Tell(); }
        static Brush Cy { get { return new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)); } } static Brush Soft { get { return new SolidColorBrush(Hue.Rgb(0xD8, 0xF6, 0xFF)); } } static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } }
        static string When(Alert a) { DateTime t = a.Time.ToLocalTime(); return (t.Date == DateTime.Now.Date ? "" : "вчера ") + t.ToString("HH:mm"); }
        public static StackPanel Row(Alert a, double text)
        {
            var p = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; p.Children.Add(Saver.Line(a.App.Length > 0 ? a.App : "Телефон", When(a), 12, Cy, Dim, 0)); if (a.Title.Length > 0) p.Children.Add(new TextBlock { Text = a.Title, FontSize = 14, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            if (a.Text.Length > 0) p.Children.Add(new TextBlock { Text = a.Text, FontSize = 13, Foreground = Soft, TextWrapping = TextWrapping.Wrap, MaxHeight = text, TextTrimming = TextTrimming.CharacterEllipsis }); return p;
        }
        // Панелька у кольца: сколько последних уведомлений помещается в эту высоту.
        public static FrameworkElement Panel(double w, double h)
        {
            var p = new StackPanel { Width = w }; p.Children.Add(Saver.Head(Name)); Func<double> tall = delegate { p.Measure(new Size(w, double.PositiveInfinity)); return p.DesiredSize.Height; };
            if (All.Count == 0) { p.Children.Add(new TextBlock { Text = "За сутки ничего не приходило", FontSize = 13, Foreground = Soft, Margin = new Thickness(0, 6, 0, 0) }); if (h > 90) p.Children.Add(new TextBlock { Text = "Чьи уведомления сюда приходят, выбирают в NeoRing на телефоне", FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) }); return p; }
            int n = 0; bool brief = h < 130; foreach (Alert a in All) { FrameworkElement r = brief ? Saver.Line(string.Join(": ", new[] { a.Title.Length > 0 ? a.Title : a.App, a.Text.Replace('\n', ' ') }.Where(x => x.Length > 0)), When(a), 13, Soft, Dim, 4) : (FrameworkElement)Row(a, 35); p.Children.Add(r); if (tall() > h - (n + 1 < All.Count ? 18 : 0)) { p.Children.Remove(r); break; } n++; }
            if (n < All.Count) p.Children.Add(new TextBlock { Text = (n > 0 ? "Ещё " : "Всего ") + (All.Count - n), FontSize = 12, Foreground = Dim, Margin = new Thickness(0, 4, 0, 0) }); return p;
        }
        public static double Stay = 10; public const int Most = 4; static AlertCards cards;
        static string S(D q, string k, int max) { object v; string s = q.TryGetValue(k, out v) ? v as string ?? "" : ""; s = Regex.Replace(s, @"[\p{Cc}\p{Cf}-[\n\u200D]]+", " ").Trim(); return s.Length > max ? s.Substring(0, max).TrimEnd() + "…" : s; }
        static List<object> Many(D q, string k) { object v; q.TryGetValue(k, out v); var l = v as IEnumerable; if (l == null || v is string || v is D) throw new InvalidOperationException("Не поняла уведомления."); return l.Cast<object>().Take(20).ToList(); }
        public static D Phone(string act, D q)
        {
            if (act == "gone") { // прочитали или смахнули на телефоне: карточка гаснет, а в списке за день остаётся
                var ids = Many(q, "ids").OfType<string>().ToList(); Do(delegate { if (cards != null) foreach (string id in ids) cards.Drop(id); }); return new D(); }
            if (act != "show") throw new InvalidOperationException("Эта версия NeoRing так не умеет.");
            var l = new List<Alert>(); foreach (D x in Many(q, "items").OfType<D>())
            {
                object t; double ms = 0; if (x.TryGetValue("time", out t) && t != null) try { ms = Convert.ToDouble(t, CultureInfo.InvariantCulture); } catch (Exception) { } if (!(ms > 0 && ms < 4e12)) continue;
                var a = new Alert { Id = S(x, "id", 200), App = S(x, "app", 60), Title = S(x, "title", 200), Text = S(x, "text", 1000), Time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms) }; double old = (DateTime.UtcNow - a.Time).TotalMinutes;
                if (a.Id.Length > 0 && a.Title.Length + a.Text.Length > 0 && old < 1440 && old > -10) l.Add(a);
            }
            if (l.Count > 0) Do(delegate { if (cards == null && l.Any(Fresh)) { cards = new AlertCards(); cards.Closed += delegate { cards = null; }; } foreach (Alert a in l.OrderBy(a => a.Time)) { if (Fresh(a)) cards.Put(a); Add(a); } Tell(); }); return new D();
        }
        static bool Fresh(Alert a) { return (DateTime.UtcNow - a.Time).TotalMinutes < 10; } // пропущенные раньше сразу идут в список, без карточки
        static void Do(Action a) { Application.Current.Dispatcher.BeginInvoke(a); }
    }

    class AlertsWindow : NeoWindow
    {
        readonly StackPanel list = new StackPanel();
        public AlertsWindow() : base(Alerts.Name, true)
        {
            Width = 520; Height = 600; MinWidth = 360; MinHeight = 300; var clear = new Button { Content = "Очистить", HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "На телефоне уведомления останутся" }; clear.Click += delegate { Alerts.Clear(); };
            var p = new DockPanel(); DockPanel.SetDock(clear, Dock.Bottom); p.Children.Add(clear); p.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 10) }); Body = p; Action fresh = Fill; Alerts.Changed += fresh; Closed += delegate { Alerts.Changed -= fresh; }; Fill();
        }
        void Fill()
        {
            list.Children.Clear(); if (Alerts.All.Count == 0) list.Children.Add(new TextBlock { Text = "За последние сутки уведомлений не было. Чьи уведомления сюда приходят, выбирают в NeoRing на телефоне.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4, 8, 0) });
            foreach (Alert a in Alerts.All) { var r = Alerts.Row(a, 400); r.Margin = new Thickness(0); list.Children.Add(new Border { Child = r, Background = Calm, CornerRadius = Round, Padding = new Thickness(14, 9, 14, 11), Margin = new Thickness(0, 0, 0, 8) }); }
        }
    }

    class AlertCards : Window
    {
        class Card { public string Id; public Border Box; public DateTime Till; }
        readonly StackPanel list = new StackPanel(); readonly List<Card> all = new List<Card>(); readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        public AlertCards()
        {
            Title = "Уведомления с телефона"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height; Width = 372;
            FontFamily = new FontFamily("Bahnschrift, Segoe UI"); Resources.MergedDictionaries.Add((ResourceDictionary)Hue.Parse(Settings.Theme)); Content = list; SizeChanged += delegate { Place(); };
            SourceInitialized += delegate { IntPtr h = new WindowInteropHelper(this).Handle; Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000); };
            tick.Tick += delegate { if (IsMouseOver) { foreach (Card c in all) if (c.Till < DateTime.UtcNow.AddSeconds(3)) c.Till = DateTime.UtcNow.AddSeconds(3); return; } foreach (Card c in all.Where(c => c.Till <= DateTime.UtcNow).ToList()) Off(c); }; Closed += delegate { tick.Stop(); };
        }
        void Place() { Rect a = SystemParameters.WorkArea; Left = a.Right - Width - 12; Top = Math.Max(a.Top, a.Bottom - ActualHeight - 4); }
        public void Drop(string id) { Card c = all.FirstOrDefault(x => x.Id == id); if (c != null) Off(c); }
        void Off(Card c) { all.Remove(c); list.Children.Remove(c.Box); if (all.Count == 0) Close(); }
        public void Put(Alert a)
        {
            var top = new DockPanel(); var x = new Button { Content = "✕", Width = 24, Height = 22, FontSize = 10, Padding = new Thickness(0), Focusable = false, ToolTip = "Убрать" }; AutomationProperties.SetName(x, "Убрать уведомление"); DockPanel.SetDock(x, Dock.Right); top.Children.Add(x);
            top.Children.Add(new TextBlock { Text = (a.App.Length > 0 ? a.App + " · " : "") + a.Time.ToLocalTime().ToString("HH:mm"), FontSize = 12, Foreground = new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            var p = new StackPanel(); p.Children.Add(top); if (a.Title.Length > 0) p.Children.Add(new TextBlock { Text = a.Title, FontSize = 16, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxHeight = 42, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) });
            if (a.Text.Length > 0) p.Children.Add(new TextBlock { Text = a.Text, FontSize = 13, Foreground = new SolidColorBrush(Hue.Rgb(0xD8, 0xF6, 0xFF)), TextWrapping = TextWrapping.Wrap, MaxHeight = 86, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) });
            var line = new DockPanel(); var mark = new Border { Width = 3, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)), Margin = new Thickness(0, 2, 12, 2) }; DockPanel.SetDock(mark, Dock.Left); line.Children.Add(mark); line.Children.Add(p);
            Card c = all.FirstOrDefault(y => y.Id == a.Id); bool fresh = c == null;
            if (fresh)
            {
                c = new Card { Id = a.Id, Box = new Border { Background = new SolidColorBrush(Hue.Argb(0xF5, 0x0D, 0x14, 0x24)), CornerRadius = NeoWindow.Round, Padding = new Thickness(14, 10, 10, 12), Margin = new Thickness(0, 0, 0, 8) } };
                all.Add(c); list.Children.Add(c.Box); while (all.Count > Alerts.Most) { Card old = all[0]; all.RemoveAt(0); list.Children.Remove(old.Box); }
            }
            Card me = c; x.Click += delegate { Off(me); }; c.Box.Child = line; c.Till = DateTime.UtcNow.AddSeconds(Alerts.Stay + Math.Min(8, a.Text.Length / 60.0));
            if (!IsVisible) { Show(); Place(); } tick.Start(); IntPtr h = new WindowInteropHelper(this).Handle; Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13); if (fresh) c.Box.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        }
    }
}
