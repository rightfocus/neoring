// Связь с телефоном. Раньше это была отдельная программа NeoRingLink, теперь она живёт внутри NeoRing: один значок и одна установка.
// Приём, шифрование и формат связи лежат в файлах Link*.cs и не изменились, поэтому подключённый телефон остаётся подключённым.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using L = NeoRingLink;

namespace NeoRing
{
    static class Link
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Old = "NeoRingLink"; static L.Server server; static bool test; static EventWaitHandle show, desk; static L.ServerWindow vds; static L.CameraWindow cam; static DispatcherTimer again; static int tries;
        public static string Said = "", Net = ""; public static event Action Changed; static Dispatcher ui;
        static string OffFile { get { return Path.Combine(L.Store.Home, "NeoRingLink.off"); } }
        public static bool On { get { return server != null; } } public static bool Paired { get { return L.Store.HasCode; } } public static bool Off { get { return File.Exists(OffFile); } }
        public static bool OldRuns { get { if (test) return false; Process[] l = Process.GetProcessesByName(Old); foreach (var p in l) p.Dispose(); if (server != null || l.Length == 0) return false; try { return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == L.Server.Port); } catch (NetworkInformationException) { return true; } } } // одного имени мало: мешает только та, что держит порт
        // Одним словом для кнопки и заголовка: включена ли связь прямо сейчас. Seen: когда телефон отвечал в последний раз.
        public static DateTime? Seen; public static string State { get { return !On && OldRuns ? "старая программа" : !Paired ? "не подключён" : Off ? "выключен" : On ? "включён" : again != null && again.IsEnabled ? "подключаюсь" : "не включился"; } }
        static void Say(string s) { Said = s; Tell(); } static void Tell() { if (ui != null) ui.BeginInvoke(new Action(delegate { var c = Changed; if (c != null) c(); })); }

        // При запуске NeoRing. Без подключённого телефона ничего не слушаем и порт не открываем.
        public static void Begin(Dispatcher d)
        {
            ui = d; L.Store.LoadAllowed(); if (!test) Adopt(); L.Vds.Load(); if (!Paired || Off) return;
            if (OldRuns) { Said = "Работает старая программа NeoRingLink"; App.Notify("Телефон подключён через старую программу", "Откройте «Телефон» в меню NeoRing: там её можно закрыть, она больше не нужна."); return; } Start();
        }
        // Код телефона и прочие настройки прежней программы. Копии: старая папка остаётся нетронутой.
        static void Adopt()
        {
            if (Paired) return; var dirs = new List<string>();
            try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) { string s = k == null ? null : k.GetValue(Old) as string; if (s != null) { s = s.Trim(); s = s.StartsWith("\"") ? s.Split('"')[1] : s.Split(new[] { " --" }, StringSplitOptions.None)[0]; dirs.Add(Path.GetDirectoryName(s)); } } } catch (Exception) { }
            foreach (Process p in Process.GetProcessesByName(Old)) using (p) try { dirs.Add(Path.GetDirectoryName(p.MainModule.FileName)); } catch (Exception) { }
            Adopt(dirs);
        }
        public static bool Adopt(IEnumerable<string> dirs)
        {
            string from = dirs.FirstOrDefault(x => !string.IsNullOrEmpty(x) && File.Exists(Path.Combine(x, "NeoRingLink.key"))); if (from == null) return false;
            foreach (string n in new[] { "received", "nomouse", "internet", "server", "actions", "hosts", "key" }) { string a = Path.Combine(from, "NeoRingLink." + n), b = Path.Combine(L.Store.Home, "NeoRingLink." + n); if (File.Exists(a) && !File.Exists(b)) File.Copy(a, b); } // код последним: пока его нет, перенос не закончен
            L.Store.LoadAllowed(); return true;
        }
        static void Start()
        {
            if (server != null) return; var s = new L.Server();
            try { s.SetCode(L.Store.LoadCode()); s.Start(test ? IPAddress.Loopback : IPAddress.Any); }
            catch (SocketException) { s.Stop(); if (tries++ < 15) { if (again == null) { again = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, delegate { again.Stop(); if (server == null && Paired && !Off) Start(); }, ui); } again.Stop(); again.Start(); Say("Подключаюсь…"); } else Say("Связь с телефоном не включилась: её порт занят другой программой"); return; } // прежняя копия могла ещё не закрыться
            catch (Exception ex) { s.Stop(); Say("Связь с телефоном не включилась: " + ex.Message); return; }
            tries = 0; server = s;
            s.Contact = delegate { Seen = DateTime.Now; Retire(); Say("Телефон на связи, " + DateTime.Now.ToString("HH:mm")); };
            s.Received = f => { bool mem = !f.EndsWith(".m4a"); Say((mem ? "В памяти: " : "Получена запись: ") + Path.GetFileName(f)); if (!test) App.Notify(mem ? "Добавлено в общую память" : "Новое голосовое сообщение", Path.GetFileName(f)); };
            if (show == null)
            {
                L.PhoneCamera.Changed = on => ui.BeginInvoke(new Action(delegate { if (!on) { if (cam != null) cam.Off(); return; } if (cam != null) { cam.On(); return; } if (L.PhoneCamera.Taken || test) return; cam = new L.CameraWindow(); cam.Closed += delegate { cam = null; }; cam.Show(); cam.Activate(); }));
                L.Webcam.Share(test ? "NeoRing.PhoneWebcam.Test" : "NeoRing.PhoneWebcam"); L.PhoneCamera.Share(test ? "NeoRing.PhoneCamera.Test" : "NeoRing.PhoneCamera"); L.Tunnel.Changed = t => { Net = t; Tell(); }; L.Tunnel.Start();
                // Если кто-то по привычке запустит старую программу, она увидит эти имена, откроет окно здесь и закроется.
                bool x; show = new EventWaitHandle(false, EventResetMode.AutoReset, test ? "NeoRingLink.Test" : "NeoRingLink.Show", out x); desk = new EventWaitHandle(false, EventResetMode.AutoReset, test ? "NeoRingLink.TestServer" : "NeoRingLink.Server", out x);
                ThreadPool.RegisterWaitForSingleObject(show, delegate { ui.BeginInvoke(new Action(App.ShowPhone)); }, null, -1, false); ThreadPool.RegisterWaitForSingleObject(desk, delegate { ui.BeginInvoke(new Action(ShowServer)); }, null, -1, false);
            }
            Say("Жду телефон…");
        }
        // Телефон ответил уже здесь, значит старая программа при включении компьютера больше не нужна.
        static bool retired;
        static void Retire() { if (test || retired) return; retired = true; try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue(Old, false); } catch (Exception) { } }
        public static void Switch(bool on)
        {
            if (on) { File.Delete(OffFile); tries = 0; Start(); if (server != null) L.Tunnel.Restart(); return; } File.WriteAllText(OffFile, ""); Halt(); Say("Связь с телефоном выключена");
        }
        static void Halt() { L.Server s = server; server = null; if (s != null) s.Stop(); L.Tunnel.Pause(); Drop(); } static void Drop() { L.Remote.Stop(); L.PhoneCamera.Stop(); L.Webcam.Stop(); }
        public static void NewCode() { string c = L.Store.NewCode(); if (server != null) server.SetCode(c); else if (!Off) { tries = 0; Start(); } Drop(); Say("Код изменён. Подключите телефон заново"); }
        // Человек нажал кнопку: закрыть прежнюю программу и продолжить здесь.
        public static void Replace()
        {
            foreach (Process p in Process.GetProcessesByName(Old)) using (p) { p.Kill(); p.WaitForExit(5000); } Adopt(); Switch(true);
        }
        public static void End() { if (server != null) server.Stop(); L.Tunnel.Stop(); L.Grok.Kill(); if (show != null) show.Dispose(); if (desk != null) desk.Dispose(); }
        public static void ShowServer() { if (vds == null) { vds = new L.ServerWindow(); vds.Closed += delegate { vds = null; }; vds.Show(); } if (vds.WindowState == WindowState.Minimized) vds.WindowState = WindowState.Normal; vds.Activate(); }

        // NR1/код/адрес дома/адрес для интернета. Телефон получает всё сразу, вводить ничего не нужно.
        public static string Pairing(string code) { string home = Address().FirstOrDefault() ?? ""; return "NR1/" + code + "/" + (home.Length > 0 && L.Server.Port != 47800 ? home + ":" + L.Server.Port : home) + "/"; }
        public static string[] Address() // адаптеры со шлюзом: без виртуальных сетей
        {
            return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()).ToArray();
        }
        // --pair <adb.exe> <телефон>: передаёт код телефону, подключённому по отладке. Код идёт через ввод, а не в командной строке: она попадает в журналы.
        public static int Pair(string adb, string serial)
        {
            if (serial.Contains("\"")) return 2; string code = L.Store.LoadCode();
            using (var a = Process.Start(new ProcessStartInfo(adb, "-s \"" + serial + "\" shell") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true }))
            {
                byte[] b = Encoding.ASCII.GetBytes("am start -n com.neoring.phone/.Pair --es pair '" + Pairing(code) + "' >/dev/null 2>&1; exit $?\n"); a.StandardInput.BaseStream.Write(b, 0, b.Length); a.StandardInput.BaseStream.Flush(); a.StandardInput.Close();
                if (!a.WaitForExit(30000)) { a.Kill(); return 4; } return a.ExitCode == 0 ? 0 : 5;
            }
        }
        // --link-test <папка> <код>: только для проверки. Слушает лишь этот компьютер, настоящих настроек, записей и мыши не трогает.
        public static void Test(string dir, string code, string channel)
        {
            test = true; L.Grok.Channel = channel ?? "NeoRing.PhoneTest"; L.Store.Home = L.Desk.Folder = dir; L.Store.Voice = Path.Combine(dir, "voice"); L.Memory.Dir = Path.Combine(dir, "memory"); L.Input.LogFile = Path.Combine(dir, "input.log"); File.WriteAllText(L.Input.LogFile, "selftest " + L.Input.SelfTest() + "\r\n");
            string port = Environment.GetEnvironmentVariable("NEORING_TEST_PORT"); if (port != null) L.Server.Port = int.Parse(port); L.Tunnel.Test(Environment.GetEnvironmentVariable("NEORING_TEST_WAN"));
            File.WriteAllBytes(Path.Combine(dir, "NeoRingLink.key"), ProtectedData.Protect(Encoding.ASCII.GetBytes(code), null, DataProtectionScope.CurrentUser));
        }
    }

    class PhoneWindow : NeoWindow
    {
        public static Brush Lit { get { return new SolidColorBrush(Hue.Rgb(0x22, 0xE6, 0xFF)); } } public static Brush Warm { get { return new SolidColorBrush(Hue.Rgb(0xFF, 0x8F, 0xC8)); } } public static Brush Wine { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } } static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } readonly StackPanel p = new StackPanel(), code = new StackPanel(); readonly TextBlock say = Plate(new TextBlock { TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) }), net = T("", 12); readonly CheckBox on = new CheckBox { Content = "Связь с телефоном" }, mouse = new CheckBox { Content = "Управлять компьютером с телефона", ToolTip = "Мышь, клавиатура, рабочие области и Grok Build" }, far = new CheckBox { Content = "Подключаться и через интернет (ваш сервер VDS)" }; readonly TextBlock state = new TextBlock { FontSize = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) }; readonly Button old = Btn("Закрыть старую программу и подключить здесь"), first = Btn("Подключить телефон"); string shown;
        static TextBlock T(string s, double size) { return new TextBlock { Text = s, FontSize = size, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }; } static Button Btn(string s) { return new Button { Content = s, Margin = new Thickness(0, 0, 8, 8), Focusable = false }; }
        public PhoneWindow() : base("Телефон", false)
        {
            Width = 500; SizeToContent = SizeToContent.Height; foreach (Button b in new[] { old, first }) { b.Background = Wine; b.Foreground = Brushes.White; b.HorizontalAlignment = HorizontalAlignment.Left; }
            Action<Action> safe = a => { try { a(); } catch (Exception ex) { say.Text = ex.Message; return; } Fill(); }; old.Click += delegate { safe(Link.Replace); }; first.Click += delegate { safe(delegate { Link.Switch(true); }); };
            on.Click += delegate { bool v = on.IsChecked == true; safe(delegate { Link.Switch(v); }); }; mouse.Click += delegate { L.Remote.Allowed = mouse.IsChecked == true; if (!L.Remote.Allowed) L.Remote.Stop(); safe(L.Store.SaveAllowed); };
            far.Click += delegate
            {
                bool v = far.IsChecked == true; if (v && !L.Vds.Ready) { far.IsChecked = false; say.Text = "Сначала войдите на свой сервер: кнопка «Сервер для связи»"; Link.ShowServer(); return; }
                if (v && !Confirm(this, "Телефон сможет подключаться к этому компьютеру из любой сети через сервер " + L.Vds.Host + ". Пока NeoRing запущена, на сервере будет открыт порт " + L.Tunnel.Port + ". Данные зашифрованы кодом для телефона, сервер их прочитать не может.", "Включить")) { far.IsChecked = false; return; } shown = null; safe(delegate { L.Tunnel.Set(v); });
            };
            System.Windows.Automation.AutomationProperties.SetLiveSetting(state, System.Windows.Automation.AutomationLiveSetting.Polite); p.Children.Add(state); p.Children.Add(say); p.Children.Add(old); p.Children.Add(first); p.Children.Add(code); p.Children.Add(on); p.Children.Add(mouse); p.Children.Add(far); net.Margin = new Thickness(48, 0, 0, 4); p.Children.Add(net);
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; Action<string, Action> go = (s, a) => { var b = Btn(s); b.Click += delegate { safe(a); }; row.Children.Add(b); };
            go("Папка с записями", delegate { Directory.CreateDirectory(L.Store.Voice); Process.Start(L.Store.Voice); }); go("Сервер для связи", Link.ShowServer); go("Новый код", delegate { if (L.Store.HasCode && Confirm(this, "Телефон отключится, пока вы не подключите его заново. Сменить код?", "Сменить")) Link.NewCode(); }); p.Children.Add(row);
            Body = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height - 120) }; Action again = Fill; Link.Changed += again; Closed += delegate { Link.Changed -= again; }; Activated += delegate { Fill(); }; Fill();
        }
        void Fill()
        {
            bool runs = !Link.On && Link.OldRuns, paired = Link.Paired; Func<bool, Visibility> v = x => x ? Visibility.Visible : Visibility.Collapsed; old.Visibility = v(runs); first.Visibility = v(!runs && !paired); code.Visibility = v(!runs && paired && !Link.Off); on.Visibility = mouse.Visibility = far.Visibility = v(paired && !runs); on.IsChecked = !Link.Off; mouse.IsChecked = L.Remote.Allowed; far.IsChecked = L.Tunnel.On;
            // Состояние видно словами и цветом, а не только положением переключателя.
            bool live = Link.On; state.Text = (live ? "● " : "○ ") + (runs ? "Телефон подключён через старую программу" : !paired ? "Телефон не подключён" : Link.Off ? "Связь с телефоном выключена" : live ? "Связь с телефоном включена" : "Связь с телефоном: " + Link.State); state.Foreground = live ? Lit : runs || !paired || Link.Off ? Dim : Warm;
            Action<CheckBox, string, bool, string, string> word = (b, s, v1, yes, no) => { b.Content = s + ": " + (v1 ? yes : no); b.Foreground = v1 ? Brushes.White : Dim; }; word(on, "Связь с телефоном", !Link.Off, "включена", "выключена"); word(mouse, "Управление компьютером с телефона", L.Remote.Allowed, "включено", "выключено"); word(far, "Связь через интернет", L.Tunnel.On, "включена", "выключена"); far.ToolTip = "Через ваш сервер VDS, когда телефон не дома"; if (Link.Off) mouse.Visibility = far.Visibility = Visibility.Collapsed; // без связи они ничего не делают
            say.Text = runs ? "Телефон сейчас держит старая программа NeoRingLink. Она больше не нужна: всё, что она умела, теперь внутри NeoRing. Подключать телефон заново не придётся." : !paired ? "Телефон ещё не подключён." : Link.Said; net.Text = Link.Net; net.Visibility = v(Link.Net.Length > 0 && paired && !runs); if (code.Visibility == Visibility.Visible) Draw();
        }
        void Draw()
        {
            string c = L.Store.SavedCode(); if (c == null || c.Length != 12) return; string s = Link.Pairing(c), full = s + L.Tunnel.Address; if (full == shown) return; shown = full; code.Children.Clear();
            var qr = new Image { Width = 160, Height = 160, SnapsToDevicePixels = true, Source = L.Qr.Picture(full) ?? L.Qr.Picture(s) }; AutomationProperties.SetName(qr, "QR-код для подключения телефона"); var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) }; DockPanel.SetDock(qr, Dock.Left); row.Children.Add(qr);
            var side = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; side.Children.Add(T("Откройте NeoRing на телефоне, нажмите «Сканировать QR-код» и наведите камеру сюда. Никому не показывайте этот код: он даёт доступ к компьютеру.", 13)); string text = c.Substring(0, 4) + "-" + c.Substring(4, 4) + "-" + c.Substring(8, 4);
            side.Children.Add(new TextBlock { Text = text, FontFamily = new FontFamily("Consolas"), FontSize = 20, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 8) }); var copy = Btn("Скопировать код"); copy.HorizontalAlignment = HorizontalAlignment.Left; copy.Click += delegate { try { Clipboard.SetDataObject(text, true); say.Text = "Код скопирован. Вставьте его в приложении на телефоне"; } catch (Exception) { say.Text = "Буфер обмена занят. Попробуйте ещё раз"; } }; side.Children.Add(copy); row.Children.Add(side); code.Children.Add(row);
            string[] a = Link.Address(); code.Children.Add(T("Первый раз телефон и компьютер должны быть в одной сети Wi-Fi. Если телефон не находит компьютер сам, адрес: " + (a.Length == 0 ? "сеть не найдена" : string.Join(" или ", a)), 12));
        }
    }
}
