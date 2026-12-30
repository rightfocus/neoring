// Игра прямо в редакторе: её окно без рамки лежит на месте карты и ездит вместе с редактором.
// Внутрь прозрачного окна NeoRing чужую картинку Windows не пускает, поэтому это два окна, которые держатся вместе.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NeoRing
{
    partial class EngineWindow
    {
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int how);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        const uint Quiet1 = 0x4010; // не ждать игру и не забирать у неё клавиши
        IntPtr stage; Game acting; bool seen1, topped; IntPtr front1; Rect laid; Border field, wingL, wingR; readonly DispatcherTimer hold = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
        internal bool Playing { get { return acting != null; } }

        void SceneSetup(Border mid, Border left, Border right)
        {
            field = mid; wingL = left; wingR = right; hold.Tick += delegate { Hold1(); }; LocationChanged += delegate { Lay1(false); }; mid.SizeChanged += delegate { Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { Lay1(false); })); };
            Activated += delegate { if (stage != IntPtr.Zero) Above(); }; Closed += delegate { Curtain(true); };
        }
        // Игра собралась: ждём её окно и ставим на сцену.
        void Stage(Game g) { acting = g; stage = IntPtr.Zero; seen1 = false; beat = shots1 = 0; front1 = IntPtr.Zero; laid = Rect.Empty; play.Content = "Стоп"; wingL.Visibility = wingR.Visibility = Visibility.Collapsed; hold.Start(); }
        // stop: закрыть и саму игру.
        void Curtain(bool stop)
        {
            Game g = acting; acting = null; stage = IntPtr.Zero; hold.Stop(); if (g == null) return; if (stop && Games.Runs(g)) Games.Stop(g); if (stop && !shut) Say(""); play.Content = "Играть"; if (!shut) Real(); if (!shut && !AtHome) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { map.Fit(); map.Focus(); }));
        }
        void Hold1()
        {
            Game g = acting; if (g == null) { hold.Stop(); return; }
            if (!Games.Runs(g) || stage != IntPtr.Zero && !IsWindow(stage)) { string bad = Games.Bad(g); Curtain(false); Say(bad.Length > 0 ? "Игра остановилась: " + (bad.Length > 500 ? bad.Substring(0, 500) + "…" : bad) : ""); return; }
            IntPtr me = new WindowInteropHelper(this).Handle, now = Native.GetForegroundWindow();
            if (stage == IntPtr.Zero)
            {
                IntPtr h = Games.Window(g); if (h == IntPtr.Zero) return; stage = h; Native.SetWindowLong(h, -16, Native.GetWindowLong(h, -16) & ~0x00CF0000 | unchecked((int)0x80000000)); Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) & ~0x00040000 | 0x80); seen1 = true; Lay1(true);
                if (now == me || now == h) SetForegroundWindow(h); since = DateTime.Now; Say("Игра идёт прямо здесь. «Стоп» её остановит"); return;
            }
            bool show = IsVisible && WindowState != WindowState.Minimized && !AtHome && cover.Visibility != Visibility.Visible; if (show != seen1) { seen1 = show; ShowWindowAsync(stage, show ? 8 : 0); if (show) Above(); } if (!show) return; if (++beat % 8 == 0) { if (!IsWindowVisible(stage)) ShowWindowAsync(stage, 8); if (!OnTop(me)) Above(); } if ((DateTime.Now - since).TotalSeconds > (shots1 < 3 ? 2 : 6)) Snap1(g);
            Lay1(false); if (topped != Topmost) Above(); if (now != front1) { front1 = now; if (now == stage) Native.SetWindowPos(me, stage, 0, 0, 0, 0, 0x13); else if (now == me) Above(); } // щёлкнули по игре: редактор поднимается следом за ней
        }
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint what); int beat, shots1; DateTime since; bool taking;
        // Игра лежит над редактором. Когда щёлкают по просьбе или закрепляют окно, Windows поднимает редактор, и он закрыл бы игру собой.
        bool OnTop(IntPtr me) { IntPtr h = me; for (int i = 0; i < 2000 && (h = GetWindow(h, 3)) != IntPtr.Zero; i++) if (h == stage) return true; return false; }

        // ---- настоящий вид игры ----
        // Если игра идёт не по карте, вместо неё показываем саму игру: последний её кадр. Он обновляется, пока игра идёт.
        static string LookOf(Game g) { return Path.Combine(g.Dir, ".look.jpg"); }
        async void Snap1(Game g)
        {
            since = DateTime.Now; if (taking) return; taking = true; IntPtr h = stage; try { await Task.Run(delegate { byte[] b = Seen.Shot(h); if (b != null && Alive(b)) { string f = LookOf(g), t = f + ".new"; File.WriteAllBytes(t, b); if (File.Exists(f)) File.Delete(f); File.Move(t, f); } }); shots1++; } catch (Exception) { /* кадра не будет, останется прежний */ } finally { taking = false; }
        }
        // Пустой кадр (одно окно без картинки) не запоминаем. Поля по краям не считаются: смотрим середину.
        internal static bool Alive(byte[] jpg)
        {
            using (var b = new System.Drawing.Bitmap(new MemoryStream(jpg))) { int lo = 765, hi = 0; for (int x = 1; x < 24; x++) for (int y = 1; y < 24; y++) { var c = b.GetPixel(b.Width / 4 + b.Width / 2 * x / 24, b.Height / 6 + b.Height * 2 / 3 * y / 24); int v = c.R + c.G + c.B; lo = Math.Min(lo, v); hi = Math.Max(hi, v); } return hi - lo > 40; }
        }
        internal static ImageSource LookPic(Game g) { try { string f = LookOf(g); if (g.Far || !File.Exists(f)) return null; var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(File.ReadAllBytes(f)); b.EndInit(); b.Freeze(); return b; } catch (Exception) { return null; } }
        readonly Grid real = new Grid { Visibility = Visibility.Collapsed };
        // Карта видна, только когда по ней играют.
        void Real()
        {
            bool on = G != null && book != null && !book.On; Visibility kit = on || Playing ? Visibility.Collapsed : Visibility.Visible; wingL.Visibility = wingR.Visibility = kit; foreach (UIElement e in mapKit) e.Visibility = on ? Visibility.Collapsed : Visibility.Visible; map.Visibility = on ? Visibility.Hidden : Visibility.Visible; real.Visibility = on ? Visibility.Visible : Visibility.Collapsed; real.Children.Clear(); if (!on) return;
            ImageSource s = LookPic(G); if (s != null) real.Children.Add(new Image { Source = s, Stretch = Stretch.Uniform }); else real.Children.Add(new NeonFloor(.5));
            var p = new StackPanel { VerticalAlignment = s == null ? VerticalAlignment.Center : VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(16) }; var go = Btn("Играть", "Запустить игру прямо здесь (F5)"); go.Height = 42; go.FontSize = 16; go.Padding = new Thickness(28, 0, 28, 0); go.Margin = new Thickness(0, 0, 0, 8); go.HorizontalAlignment = HorizontalAlignment.Center; go.Background = play.Background; go.Foreground = Brushes.White; go.Click += delegate { Play(); };
            var t = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD0, 7, 12, 22)), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 5, 14, 6), HorizontalAlignment = HorizontalAlignment.Center, Child = new TextBlock { Foreground = Brushes.White, Text = s == null ? "Нажмите «Играть», и здесь появится сама игра" : "Так игра выглядела в последний раз", FontSize = 14, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center } }; p.Children.Add(go); p.Children.Add(t); real.Children.Add(p);
        }
        void Above() { topped = Topmost; Native.SetWindowPos(stage, new IntPtr(-1), 0, 0, 0, 0, 0x3 | Quiet1); if (!Topmost) Native.SetWindowPos(stage, new IntPtr(-2), 0, 0, 0, 0, 0x3 | Quiet1); if (App.RingOpen) App.RaiseRing(); } // просто «наверх» Windows чужому окну не даёт
        void Lay1(bool first)
        {
            if (stage == IntPtr.Zero || field.ActualWidth < 40 || field.ActualHeight < 40 || PresentationSource.FromVisual(field) == null) return; Point a = field.PointToScreen(new Point(0, 0)), b = field.PointToScreen(new Point(field.ActualWidth, field.ActualHeight)); var r = new Rect(Math.Round(a.X), Math.Round(a.Y), Math.Round(b.X - a.X), Math.Round(b.Y - a.Y));
            if (r == laid) return; laid = r; Native.SetWindowPos(stage, IntPtr.Zero, (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height, Quiet1 | (first ? 0x20u : 0x4u));
        }
    }
}
