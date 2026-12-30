// Наш пульт с телефона в играх. Плавные значения (руль, газ, тормоз, джойстик) NeoRing передаёт запущенной игре, остальные кнопки приходят обычными клавишами.
// Как пульт выглядит для этой игры, лежит в assets/pad.json: телефон получает его вместе со списком игр.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace NeoRing
{
    class PadKey { public string T = ""; public int Vk; }
    class PadPlan { public string Mode = ""; public List<PadKey> Keys = new List<PadKey>(); } // Mode: stick, wheel или пусто, тогда пульт обычный

    static class GamePad
    {
        public const int Most = 8;
        public static readonly string[][] Modes = { new[] { "", "Обычный пульт" }, new[] { "stick", "Джойстик" }, new[] { "wheel", "Руль и педали" } };
        // Клавиши, которые можно поставить на кнопку пульта.
        public static readonly List<KeyValuePair<string, int>> Keys = Make();
        static List<KeyValuePair<string, int>> Make()
        {
            var l = new List<KeyValuePair<string, int>>(); Action<string, int> a = (s, v) => l.Add(new KeyValuePair<string, int>(s, v)); a("Пробел", 0x20); a("Enter", 0x0D); a("Esc", 0x1B); a("Shift", 0x10); a("Ctrl", 0x11); a("Tab", 9); a("Влево", 0x25); a("Вверх", 0x26); a("Вправо", 0x27); a("Вниз", 0x28);
            for (char c = 'A'; c <= 'Z'; c++) a(c.ToString(), c); for (char c = '0'; c <= '9'; c++) a(c.ToString(), c); for (int i = 1; i <= 12; i++) a("F" + i, 0x6F + i); return l;
        }
        static string FileOf(Game g) { return Path.Combine(g.Own, "assets", "pad.json"); }
        static PadPlan Plan(string mode, params object[] k) { var p = new PadPlan { Mode = mode }; for (int i = 0; i < k.Length; i += 2) p.Keys.Add(new PadKey { T = (string)k[i], Vk = (int)k[i + 1] }); return p; }
        public static PadPlan Usual(Game g) { return g.Far ? new PadPlan() : g.Dim == "plat" ? Plan("stick", "Прыжок", 0x20, "Меню", 0x1B) : g.Dim == "race" ? Plan("wheel", "Ручник", 0x20, "Камера", 0x43, "Меню", 0x1B) : g.Dim == "3d" ? Plan("stick", "Прыжок", 0x20, "Камера", 0x43, "Меню", 0x1B) : Plan("stick", "Прыжок", 0x20, "Меню", 0x1B); }
        public static PadPlan Load(Game g)
        {
            try { if (File.Exists(FileOf(g))) { var p = new JavaScriptSerializer().Deserialize<PadPlan>(File.ReadAllText(FileOf(g), Encoding.UTF8)); if (p != null) return Tidy(p); } } catch (Exception) { } return Usual(g);
        }
        static PadPlan Tidy(PadPlan p) { p.Mode = Modes.Any(m => m[0] == p.Mode) ? p.Mode : ""; p.Keys = (p.Keys ?? new List<PadKey>()).Where(k => k != null && Keys.Any(x => x.Value == k.Vk)).Take(Most).ToList(); foreach (PadKey k in p.Keys) { k.T = (k.T ?? "").Trim(); if (k.T.Length == 0) k.T = Keys.First(x => x.Value == k.Vk).Key; if (k.T.Length > 16) k.T = k.T.Substring(0, 16); } return p; }
        public static void Save(Game g, PadPlan p) { Directory.CreateDirectory(Path.GetDirectoryName(FileOf(g))); File.WriteAllText(FileOf(g), new JavaScriptSerializer().Serialize(Tidy(p)), new UTF8Encoding(false)); }
        public static Dictionary<string, object> Phone(Game g) { PadPlan p = Load(g); return new Dictionary<string, object> { { "mode", p.Mode }, { "keys", p.Keys.Select(k => new Dictionary<string, object> { { "t", k.T }, { "vk", k.Vk } }).ToList() } }; }

        // Кадр с телефона, 16 байт: 12, режим(1 джойстик, 2 руль, 0 выключен), левый стик x y, правый стик x y (short, вправо и вниз плюс), левый и правый курок(0..255), кнопки(int, пока не нужны: они приходят клавишами).
        // Короткий кадр, 10 байт: 12, включён, руль(short), газ, тормоз, x, y (short, вправо и вверх плюс, до 1000).
        // У руля x левого стика это угол, правый курок газ, левый тормоз. Возвращает, читает ли кадр игра, в окне которой сейчас работают.
        public static bool Frame(byte[] d)
        {
            if (d.Length < 10 || d[1] == 0) return Games.Pad("0 0 0 0 0 0 0 0"); if (d.Length < 16) { Func<int, int> k = i => Math.Max(-1000, Math.Min(1000, (int)(short)(d[i] << 8 | d[i + 1]))); return Games.Pad("1 " + k(2) + " " + d[4] + " " + d[5] + " " + k(6) + " " + k(8) + " 0 0"); } Func<int, int> s = i => Math.Max(-1000, Math.Min(1000, (int)Math.Round((short)(d[i] << 8 | d[i + 1]) / 32.767))); bool wheel = d[1] == 2;
            return Games.Pad("1 " + (wheel ? s(2) : 0) + " " + d[11] + " " + d[10] + " " + (wheel ? 0 : s(2)) + " " + (wheel ? 0 : -s(4)) + " " + s(6) + " " + -s(8));
        }
        public const string Code = @"import java.io.BufferedReader;
import java.io.InputStream;
import java.io.InputStreamReader;

/** Пульт NeoRing с телефона: руль, педали и джойстик. Значения обновляет NeoRing, игра их только читает. Кнопки пульта приходят обычными клавишами. */
public class Pad {
    public static volatile boolean on;          // пульт подключён к игре
    public static volatile float steer;         // руль: -1 влево, 1 вправо
    public static volatile float gas, brake;    // педали: 0..1
    public static volatile float x, y;          // левый джойстик: -1..1, y вверх
    public static volatile float rx, ry;        // правый джойстик: взгляд

    /** Вызывает запуск на компьютере: значения приходят строками от NeoRing. */
    public static void listen(InputStream in) {
        Thread t = new Thread(() -> { try (BufferedReader r = new BufferedReader(new InputStreamReader(in))) { for (String s; (s = r.readLine()) != null; ) read(s); } catch (Exception e) { } read(""0 0 0 0 0 0 0 0""); }, ""pad""); t.setDaemon(true); t.start();
    }
    static void read(String s) { String[] p = s.trim().split("" ""); if (p.length < 8) return; steer = Integer.parseInt(p[1]) / 1000f; gas = Integer.parseInt(p[2]) / 255f; brake = Integer.parseInt(p[3]) / 255f; x = Integer.parseInt(p[4]) / 1000f; y = Integer.parseInt(p[5]) / 1000f; rx = Integer.parseInt(p[6]) / 1000f; ry = Integer.parseInt(p[7]) / 1000f; on = p[0].equals(""1""); }
}
";
    }

    class GamePadWindow : NeoWindow
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } }
        readonly Game g; readonly PadPlan plan; readonly ComboBox mode = new ComboBox { Height = 34, HorizontalAlignment = HorizontalAlignment.Left, Width = 220 }; readonly StackPanel rows = new StackPanel(); readonly TextBlock say = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left });
        static TextBlock Word(string s) { return new TextBlock { Text = s, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) }; }
        public GamePadWindow(Game game) : base("Пульт игры", true)
        {
            g = game; plan = GamePad.Load(g); Width = 480; Height = 560; MinWidth = 400; MinHeight = 360; foreach (string[] m in GamePad.Modes) mode.Items.Add(m[1]); mode.SelectedIndex = Array.FindIndex(GamePad.Modes, m => m[0] == plan.Mode); AutomationProperties.SetName(mode, "Вид пульта");
            var add = new Button { Content = "+ Кнопка", Height = 32, Margin = new Thickness(0, 6, 8, 0) }; add.Click += delegate { if (plan.Keys.Count >= GamePad.Most) { say.Text = "Больше " + GamePad.Most + " кнопок на пульте не поместится"; return; } plan.Keys.Add(new PadKey { T = "Кнопка", Vk = 0x20 }); Fill(); Save(); };
            var usual = new Button { Content = "Как было", Height = 32, Margin = new Thickness(0, 6, 0, 0) }; usual.Click += delegate { PadPlan u = GamePad.Usual(g); plan.Keys = u.Keys; mode.SelectedIndex = Array.FindIndex(GamePad.Modes, m => m[0] == u.Mode); Fill(); Save(); };
            var foot = new WrapPanel(); foot.Children.Add(add); foot.Children.Add(usual); var p = new StackPanel(); foreach (UIElement e in new UIElement[] { Word("Пульт на телефоне для игры «" + g.Name + "»"), mode, Word("Кнопки: надпись и клавиша, которую они нажимают"), rows, foot }) p.Children.Add(e);
            var body = new DockPanel(); DockPanel.SetDock(say, Dock.Bottom); body.Children.Add(say); body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p, Focusable = false }); Body = body; mode.SelectionChanged += delegate { if (mode.SelectedIndex >= 0) { plan.Mode = GamePad.Modes[mode.SelectedIndex][0]; Save(); } }; Fill(); say.Text = "Сохраняется сразу. Телефон возьмёт пульт при следующем открытии игры";
        }
        void Save() { try { GamePad.Save(g, new PadPlan { Mode = plan.Mode, Keys = plan.Keys.Select(k => new PadKey { T = k.T, Vk = k.Vk }).ToList() }); say.Text = "Сохранено"; } catch (Exception ex) { say.Text = "Не сохранилось: " + ex.Message; } }
        void Fill()
        {
            rows.Children.Clear(); foreach (PadKey x in plan.Keys)
            {
                PadKey k = x; var r = new DockPanel { Margin = new Thickness(0, 0, 0, 6) }; var no = new Button { Content = "Убрать", Height = 32, Margin = new Thickness(8, 0, 0, 0) }; no.Click += delegate { plan.Keys.Remove(k); Fill(); Save(); }; DockPanel.SetDock(no, Dock.Right); r.Children.Add(no);
                var key = new ComboBox { Width = 110, Height = 32, Margin = new Thickness(8, 0, 0, 0) }; foreach (var n in GamePad.Keys) key.Items.Add(n.Key); key.SelectedIndex = GamePad.Keys.FindIndex(n => n.Value == k.Vk); AutomationProperties.SetName(key, "Клавиша"); key.SelectionChanged += delegate { if (key.SelectedIndex >= 0) { k.Vk = GamePad.Keys[key.SelectedIndex].Value; Save(); } }; DockPanel.SetDock(key, Dock.Right); r.Children.Add(key);
                var t = new TextBox { Text = k.T, Height = 32, MaxLength = 16 }; AutomationProperties.SetName(t, "Надпись"); t.TextChanged += delegate { k.T = t.Text; Save(); }; r.Children.Add(t); rows.Children.Add(r);
            }
        }
    }
}
