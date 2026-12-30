// Плеер: что сейчас играет на компьютере (YouTube, YouTube Music, Spotify и другие) и управление этим.
// Сведения даёт сама Windows, те же, что в её окошке громкости. NeoRing ничего не записывает и никуда не отправляет.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NeoRing
{
    class NowSong { public string App = "", Title = "", Artist = "", Source = ""; public bool Playing, Seek, Prev, Next; public double At, Length; public byte[] Cover; public object Key; }

    // Системные сеансы воспроизведения. Классы Windows берутся по имени: старому компилятору их описания не нужны.
    static class NowPlaying
    {
        const string Tail = ", ContentType=WindowsRuntime", Space = "Windows.Media.Control.GlobalSystemMediaTransportControlsSession"; static object manager; static MethodInfo task, stream;
        static Type T(string name, string file) { return Type.GetType(name + ", " + file + Tail, true); }
        static object P(object o, string name) { return o == null ? null : o.GetType().GetProperty(name).GetValue(o, null); }
        static object Wait(object op, Type result)
        {
            if (task == null) task = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089").GetType("System.WindowsRuntimeSystemExtensions").GetMethods().First(m => m.Name == "AsTask" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1");
            var t = (Task)task.MakeGenericMethod(result).Invoke(null, new[] { op }); if (!t.Wait(4000)) throw new TimeoutException("Windows не ответила вовремя"); return t.GetType().GetProperty("Result").GetValue(t, null);
        }
        static object Manager() { Type t = T(Space + "Manager", "Windows.Media"); return manager ?? (manager = Wait(t.GetMethod("RequestAsync").Invoke(null, null), t)); }
        public static List<object> Sessions()
        {
            try { object m = Manager(); return ((IEnumerable)m.GetType().GetMethod("GetSessions").Invoke(m, null)).Cast<object>().ToList(); }
            catch (Exception) { manager = null; throw; }
        }
        public static object Current() { object m = Manager(); return m.GetType().GetMethod("GetCurrentSession").Invoke(m, null); }
        public static string Id(object s) { return P(s, "SourceAppUserModelId") as string ?? ""; }
        public static bool Playing(object s) { return Convert.ToInt32(P(s.GetType().GetMethod("GetPlaybackInfo").Invoke(s, null), "PlaybackStatus")) == 4; }
        // cover: читать ли обложку. Она тяжёлая, поэтому берётся только при смене песни.
        public static NowSong Read(object s, Func<string, bool> cover)
        {
            Type me = s.GetType(); var r = new NowSong { Key = s, App = Id(s) }; r.Source = Name(r.App);
            object info = me.GetMethod("GetPlaybackInfo").Invoke(s, null), can = P(info, "Controls"), line = me.GetMethod("GetTimelineProperties").Invoke(s, null); r.Playing = Convert.ToInt32(P(info, "PlaybackStatus")) == 4; r.Prev = (bool)P(can, "IsPreviousEnabled"); r.Next = (bool)P(can, "IsNextEnabled"); r.Seek = (bool)P(can, "IsPlaybackPositionEnabled");
            TimeSpan from = (TimeSpan)P(line, "StartTime"), to = (TimeSpan)P(line, "EndTime"), at = (TimeSpan)P(line, "Position"); var when = (DateTimeOffset)P(line, "LastUpdatedTime"); r.Length = Math.Max(0, (to - from).TotalSeconds); r.At = (at - from).TotalSeconds;
            object rate = P(info, "PlaybackRate"); double gone = (DateTimeOffset.Now - when).TotalSeconds; if (r.Playing && gone > 0 && gone < 86400) r.At += gone * (rate == null ? 1 : Convert.ToDouble(rate)); r.At = Math.Max(0, r.Length > 0 ? Math.Min(r.Length, r.At) : r.At);
            object words = Wait(me.GetMethod("TryGetMediaPropertiesAsync").Invoke(s, null), T(Space + "MediaProperties", "Windows.Media")); r.Title = P(words, "Title") as string ?? ""; r.Artist = P(words, "Artist") as string ?? "";
            if (cover(r.App + "\n" + r.Title + "\n" + r.Artist)) try { r.Cover = Picture(P(words, "Thumbnail")); } catch (Exception) { r.Cover = null; } // без обложки плеер работает так же
            return r;
        }
        static byte[] Picture(object from)
        {
            if (from == null) return null; object open = Wait(T("Windows.Storage.Streams.IRandomAccessStreamReference", "Windows.Storage").GetMethod("OpenReadAsync").Invoke(from, null), T("Windows.Storage.Streams.IRandomAccessStreamWithContentType", "Windows.Storage"));
            if (stream == null) stream = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089").GetType("System.IO.WindowsRuntimeStreamExtensions").GetMethods().First(m => m.Name == "AsStreamForRead" && m.GetParameters().Length == 1);
            using (var s = (Stream)stream.Invoke(null, new[] { open })) using (var to = new MemoryStream()) { var part = new byte[32768]; int n; while ((n = s.Read(part, 0, part.Length)) > 0) { to.Write(part, 0, n); if (to.Length > 12 << 20) return null; } return to.Length == 0 ? null : to.ToArray(); }
        }
        public static bool Do(object s, string method) { return (bool)Wait(s.GetType().GetMethod(method).Invoke(s, null), typeof(bool)); }
        public static bool Seek(object s, double at) { object line = s.GetType().GetMethod("GetTimelineProperties").Invoke(s, null); long ticks = ((TimeSpan)P(line, "StartTime")).Ticks + TimeSpan.FromSeconds(at).Ticks; return (bool)Wait(s.GetType().GetMethod("TryChangePlaybackPositionAsync").Invoke(s, new object[] { ticks }), typeof(bool)); }
        // Windows называет программу кодом, а человеку нужно имя.
        public static string Name(string id)
        {
            string s = (id ?? "").ToLowerInvariant(); string[][] known = { new[] { "neoring", "NeoRing" }, new[] { "webview", "NeoRing" }, new[] { "chrome", "Google Chrome" }, new[] { "msedge", "Microsoft Edge" }, new[] { "edge", "Microsoft Edge" }, new[] { "firefox", "Firefox" }, new[] { "308046b0af4a39cb", "Firefox" }, new[] { "opera", "Opera" }, new[] { "brave", "Brave" }, new[] { "yandex", "Яндекс Браузер" }, new[] { "spotify", "Spotify" }, new[] { "vlc", "VLC" }, new[] { "zune", "Проигрыватель Windows" }, new[] { "telegram", "Telegram" } };
            foreach (string[] k in known) if (s.Contains(k[0])) return k[1]; string t = Path.GetFileName(id ?? ""); int at = t.IndexOf('!'); if (at > 0) t = t.Substring(0, at); at = t.IndexOf('_'); if (at > 0) t = t.Substring(0, at); return t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? t.Substring(0, t.Length - 4) : t;
        }
    }

    // Громкость того, что звучит прямо сейчас: только одно число, сам звук не читается.
    class Loud
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevices { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr l); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice { [PreserveSig] int Activate(ref Guid id, int how, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IMeter { [PreserveSig] int GetPeakValue(out float v); }
        IMeter meter; int asked = Environment.TickCount - 60000;
        public double Now()
        {
            if (Environment.TickCount - asked > 5000) { asked = Environment.TickCount; meter = Find(); } // колонки могли смениться на наушники
            float v; if (meter == null || meter.GetPeakValue(out v) != 0 || float.IsNaN(v)) { meter = null; return 0; } return Math.Max(0, Math.Min(1, v));
        }
        static IMeter Find() { try { IDevice d; if (((IDevices)new Devices()).GetDefaultAudioEndpoint(0, 1, out d) != 0 || d == null) return null; Guid g = typeof(IMeter).GUID; object o; return d.Activate(ref g, 23, IntPtr.Zero, out o) == 0 ? o as IMeter : null; } catch (Exception) { return null; } }
    }

    class PlayerWindow : NeoWindow
    {
        const string Empty = "Сейчас ничего не играет. Включите музыку или видео в любой программе";
        static readonly string[][] Places = { new[] { "YouTube Music", "https://music.youtube.com/", "https://music.youtube.com/search?q=" }, new[] { "YouTube", "https://www.youtube.com/", "https://www.youtube.com/results?search_query=" } };
        readonly PlayerView view = new PlayerView { Focusable = true }; readonly WrapPanel from = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; readonly TextBox find = new TextBox { Height = 34, MinWidth = 150, MaxLength = 200, Margin = new Thickness(0, 0, 0, 6) };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center }); readonly Loud loud = new Loud(); readonly DispatcherTimer beat = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        readonly AutoResetEvent now = new AutoResetEvent(false); volatile bool closed, shown; volatile string chosen; volatile object live; volatile string aimFor; double aim; int aimed = Environment.TickCount - 60000; string row = "", coverOf; ImageSource cover;
        // Громкость компьютера: та же, что в кольце. told: значение пришло от Windows, а не от человека.
        readonly Slider sound = new Slider { Minimum = 0, Maximum = 1, SmallChange = .02, LargeChange = .1, IsMoveToPointEnabled = true, Focusable = false, VerticalAlignment = VerticalAlignment.Center }; readonly Button hush = new Button { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, Width = 40, Height = 34, Padding = new Thickness(0), Focusable = false }; readonly TextBlock much = new TextBlock { FontSize = 13, Width = 48, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; readonly DockPanel volume = new DockPanel { Margin = new Thickness(0, 4, 8, 4), MaxWidth = 420, Background = Brushes.Transparent, Visibility = Visibility.Collapsed }; bool told, silent; int turned = Environment.TickCount - 60000;
        public static Func<List<NowSong>> Fake; // проверка без настоящей музыки

        public PlayerWindow() : base("Плеер", true)
        {
            Width = 460; Height = 680; MinWidth = 320; MinHeight = 470; AutomationProperties.SetName(find, "Что включить"); find.ToolTip = "Песня, исполнитель или видео. Откроется в браузере NeoRing"; status.Visibility = Visibility.Collapsed;
            var bar = new StackPanel { Margin = new Thickness(0, 6, 0, 0) }; /* поле во всю ширину: рядом с кнопками слова в нём не помещались */ var go = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; foreach (string[] p in Places) { string[] x = p; var b = new Button { Content = x[0], Height = 34, Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(4, 0, 4, 6), ToolTip = "Найти на " + x[0] + ". Без слов откроется главная страница" }; b.Click += delegate { Open(x); }; go.Children.Add(b); }
            var tip = new TextBlock { Text = "Песня или видео", FontSize = 13, Foreground = new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)), TextTrimming = TextTrimming.CharacterEllipsis }; Hint.Follow(tip, find); var spot = new Grid(); spot.Children.Add(find); spot.Children.Add(tip); bar.Children.Add(spot); bar.Children.Add(go); find.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; Open(Places[0]); } };
            AutomationProperties.SetName(sound, "Громкость"); sound.ToolTip = "Громкость компьютера. Можно крутить колёсико над плеером"; DockPanel.SetDock(hush, Dock.Left); DockPanel.SetDock(much, Dock.Right); volume.Children.Add(hush); volume.Children.Add(much); volume.Children.Add(sound);
            sound.ValueChanged += delegate { if (!told) Turn(sound.Value); }; hush.Click += delegate { if (Volume.Mute(!silent)) { turned = Environment.TickCount; Heard(sound.Value, !silent); } };
            MouseWheel += delegate(object o, MouseWheelEventArgs e) { if (e.Handled || Keyboard.Modifiers != ModifierKeys.None || volume.Visibility != Visibility.Visible) return; e.Handled = true; Turn(Math.Round(sound.Value * 100 + e.Delta / 40.0) / 100); };
            var body = new DockPanel(); DockPanel.SetDock(bar, Dock.Bottom); DockPanel.SetDock(volume, Dock.Bottom); DockPanel.SetDock(status, Dock.Bottom); DockPanel.SetDock(from, Dock.Top); body.Children.Add(bar); body.Children.Add(status); body.Children.Add(volume); body.Children.Add(from); body.Children.Add(view); body.Background = Brushes.Transparent; Body = body;
            // Окно двигают за любое свободное место, не только за строку с названием.
            body.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (!e.Handled && view.Bare(e.GetPosition(view))) { e.Handled = true; Carry(e); } };
            view.None(Empty); view.Toggle += delegate { Act("TryTogglePlayPauseAsync"); }; view.Prev += delegate { Act("TrySkipPreviousAsync"); }; view.Next += delegate { Act("TrySkipNextAsync"); }; view.Seek += delegate(double at) { aim = at; aimFor = coverOf; aimed = Environment.TickCount; Run(s => NowPlaying.Seek(s, at)); };
            beat.Tick += delegate { view.Level = loud.Now(); }; IsVisibleChanged += delegate { shown = IsVisible; if (shown) { beat.Start(); now.Set(); } else { beat.Stop(); view.Level = 0; } }; Closed += delegate { closed = true; beat.Stop(); now.Set(); };
            Loaded += delegate { new Thread(Watch) { IsBackground = true, Name = "Плеер" }.Start(); view.Focus(); };
        }
        void Open(string[] place) { string q = find.Text.Trim(); try { Actions.OpenBrowser(new List<string> { q.Length == 0 ? place[1] : place[2] + Uri.EscapeDataString(q) }); Say(""); } catch (Exception ex) { Say(ex.Message); } }
        void Turn(double v) { v = Math.Max(0, Math.Min(1, v)); turned = Environment.TickCount; if (Volume.Set(v)) Heard(v, false); }
        void Heard(double v, bool mute)
        {
            silent = mute; told = true; try { sound.Value = v; } finally { told = false; } int n = (int)Math.Round(v * 100); much.Text = mute ? "Тихо" : n + "%"; hush.Content = mute || n == 0 ? "\uE74F" : n < 34 ? "\uE993" : n < 67 ? "\uE994" : "\uE995"; sound.Opacity = mute ? .45 : 1; string s = mute ? "Включить звук" : "Выключить звук"; if (!s.Equals(hush.ToolTip)) { hush.ToolTip = s; AutomationProperties.SetName(hush, s); }
        }
        void Say(string s) { status.Text = s; status.Visibility = s.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
        void Act(string method) { Run(s => NowPlaying.Do(s, method)); }
        async void Run(Func<object, bool> what)
        {
            object s = live; if (s == null) return; string bad = ""; try { if (!await Task.Run(() => what(s))) bad = "Программа не приняла команду"; } catch (Exception ex) { bad = (ex.GetBaseException() ?? ex).Message; } if (closed) return; Say(bad); now.Set();
        }
        // Окно спрятано: спрашивать Windows незачем, поток просто ждёт.
        void Watch()
        {
            string had = null; string last = null; bool asked = false;
            while (!closed)
            {
                if (!shown) { now.WaitOne(); continue; }
                NowSong song = null; var names = new List<string[]>(); string bad = null;
                try
                {
                    if (Fake != null) { var l = Fake(); song = l.FirstOrDefault(x => x.App == chosen) ?? l.FirstOrDefault(x => x.Playing) ?? l.FirstOrDefault(); foreach (NowSong x in l) names.Add(new[] { x.App, x.Source }); }
                    else
                    {
                        List<object> all = NowPlaying.Sessions(); foreach (object s in all) { string id = NowPlaying.Id(s); if (!names.Any(n => n[0] == id)) names.Add(new[] { id, NowPlaying.Name(id) }); }
                        // Выбранная программа, потом та, что играет, потом та, которую Windows считает главной.
                        object pick = all.FirstOrDefault(s => NowPlaying.Id(s) == chosen); if (pick == null) { object main = NowPlaying.Current(); pick = main != null && NowPlaying.Playing(main) ? main : all.FirstOrDefault(NowPlaying.Playing) ?? main ?? all.FirstOrDefault(); }
                        // Обложка иногда приходит на секунду позже названия: пока её нет, спрашиваем снова.
                        if (pick != null) song = NowPlaying.Read(pick, k => { bool fresh = k != last; last = k; asked = fresh || had == null; return asked; }); if (song != null) { if (asked) had = song.Cover == null ? null : last; } else { last = had = null; }
                    }
                }
                catch (Exception ex) { bad = (ex.GetBaseException() ?? ex).Message; }
                // После перемотки Windows ещё пару секунд помнит прежнее место: показываем то, куда перемотали.
                int ago = unchecked(Environment.TickCount - aimed); if (song != null && ago >= 0 && ago < 4000 && aimFor == song.App + "\n" + song.Title + "\n" + song.Artist) { double to = aim + (song.Playing ? ago / 1000.0 : 0); if (Math.Abs(song.At - to) > 1.5) song.At = song.Length > 0 ? Math.Min(song.Length, to) : to; }
                if (closed) return; double lv; bool lm, lk = Volume.Read(out lv, out lm); int when = Environment.TickCount; Dispatcher.BeginInvoke(new Action(delegate { if (closed) return; volume.Visibility = lk ? Visibility.Visible : Visibility.Collapsed; if (lk && unchecked(when - turned) > 400 && !sound.IsMouseCaptureWithin) Heard(lv, lm); })); live = song == null ? null : song.Key; NowSong got = song; bool wrong = bad != null; if (!wrong || got == null) Dispatcher.BeginInvoke(new Action(delegate { if (!closed) Show1(got, names, wrong); }));
                now.WaitOne(900);
            }
        }
        void Show1(NowSong s, List<string[]> names, bool wrong)
        {
            Names(names, s == null ? null : s.App); if (s == null) { cover = null; coverOf = null; view.None(wrong ? "Windows пока не отвечает, что играет. Плеер спросит снова" : Empty); return; }
            string key = s.App + "\n" + s.Title + "\n" + s.Artist; if (key != coverOf) { coverOf = key; cover = null; } if (s.Cover != null) cover = Decode(s.Cover) ?? cover;
            view.Set(s.Title.Length > 0 ? s.Title : "Без названия", s.Artist, s.Source, cover, s.Playing, s.At, s.Length, s.Seek, s.Prev, s.Next);
        }
        static ImageSource Decode(byte[] b) { try { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelHeight = 480; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze(); return i; } catch (Exception) { return null; } }
        // Играют сразу две программы и больше: сверху видно, какая показана, и можно выбрать другую.
        void Names(List<string[]> l, string on)
        {
            string key = on + "|" + string.Join("|", l.Select(x => x[0])); if (key == row) return; row = key; from.Children.Clear(); if (l.Count < 2) return;
            foreach (string[] x in l) { string id = x[0]; var b = new Button { Content = x[1], Height = 30, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(4, 0, 4, 6) }; if (id == on) { b.Foreground = Brushes.White; b.Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } b.Click += delegate { chosen = id; now.Set(); }; from.Children.Add(b); }
        }
    }
}
