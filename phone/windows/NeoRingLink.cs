// NeoRing Link: принимает голосовые сообщения с телефона по Wi-Fi и сохраняет их на компьютере.
// Код рассчитан на компилятор C# 5, встроенный в Windows (см. build.ps1).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using IOPath = System.IO.Path;
using Path = System.Windows.Shapes.Path;

[assembly: AssemblyTitle("NeoRing Link")]
[assembly: AssemblyProduct("NeoRing Link")]
[assembly: AssemblyVersion("1.13.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace NeoRingLink
{
    static class Store
    {
        public static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        public static string Home = IOPath.GetDirectoryName(Exe);
        public static string Voice = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NeoRing Голосовые");
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // 32 знака, без похожих I, O, 0, 1
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static readonly object gate = new object();
        static HashSet<string> seen;

        static string CodeFile { get { return IOPath.Combine(Home, "NeoRingLink.key"); } }
        static string SeenFile { get { return IOPath.Combine(Home, "NeoRingLink.received"); } }

        // Код хранится зашифрованным под учётной записью Windows.
        public static string LoadCode() { return SavedCode() ?? NewCode(); }
        public static string SavedCode()
        {
            if (File.Exists(CodeFile))
                try { return Encoding.ASCII.GetString(ProtectedData.Unprotect(File.ReadAllBytes(CodeFile), null, DataProtectionScope.CurrentUser)); }
                catch (CryptographicException) { }
            return null;
        }
        public static string NewCode()
        {
            var b = new byte[12];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            string code = new string(b.Select(x => Alphabet[x & 31]).ToArray());
            File.WriteAllBytes(CodeFile, ProtectedData.Protect(Encoding.ASCII.GetBytes(code), null, DataProtectionScope.CurrentUser));
            return code;
        }

        static string OffFile { get { return IOPath.Combine(Home, "NeoRingLink.nomouse"); } }
        public static void LoadAllowed() { Remote.Allowed = !File.Exists(OffFile); }
        public static void SaveAllowed() { if (Remote.Allowed) File.Delete(OffFile); else File.WriteAllText(OffFile, ""); }

        // Возвращает путь нового файла или null, если эта запись уже была принята раньше.
        public static string Save(string id, string name, byte[] data, int from, bool memory)
        {
            lock (gate)
            {
                if (seen == null) seen = new HashSet<string>(File.Exists(SeenFile) ? File.ReadAllLines(SeenFile) : new string[0]);
                if (seen.Contains(id)) return null;
                foreach (char c in IOPath.GetInvalidFileNameChars()) name = name.Replace(c, '-');
                string ext = IOPath.GetExtension(name).ToLowerInvariant(), dir = memory ? Memory.Dir : Voice;
                if (!memory) ext = ".m4a"; else if (!Memory.Types.Contains(ext)) throw new Exception("такой тип файла память не принимает");
                name = IOPath.GetFileNameWithoutExtension(name).Trim(' ', '.');
                if (name.Length == 0) name = "Запись";
                if (name.Length > 80) name = name.Substring(0, 80);
                Directory.CreateDirectory(dir);
                string b = IOPath.Combine(dir, (memory ? "Телефон " : "Голос ") + name), p = b + ext;
                for (int i = 2; File.Exists(p); i++) p = b + " (" + i + ")" + ext;
                string tmp = p + ".tmp";
                using (var f = File.Create(tmp)) { f.Write(data, from, data.Length - from); f.Flush(true); }
                File.Move(tmp, p);
                File.AppendAllText(SeenFile, id + "\r\n");
                seen.Add(id);
                return p;
            }
        }
        public static bool AutoStart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("NeoRingLink") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue("NeoRingLink", "\"" + Exe + "\" --tray"); else k.DeleteValue("NeoRingLink", false);
            }
        }
    }

    // Протокол описан в phone/src/com/neoring/phone/Proto.java, обе стороны должны совпадать.
    class Server
    {
        public static int Port = 47800;
        public const int MaxBody = 64 * 1024 * 1024;
        class Keys { public byte[] Enc, Mac; }
        volatile Keys keys;
        TcpListener tcp, wan; UdpClient udp;
        public Action<string> Received = delegate { };
        public Action Contact = delegate { };

        public void SetCode(string code)
        {
            using (var k = new Rfc2898DeriveBytes(Encoding.ASCII.GetBytes(code), Encoding.ASCII.GetBytes("NeoRingLink"), 100000, HashAlgorithmName.SHA256))
                keys = new Keys { Enc = k.GetBytes(32), Mac = k.GetBytes(32) };
        }
        public void Start(IPAddress on)
        {
            tcp = new TcpListener(on, Port); tcp.Server.ExclusiveAddressUse = true; Own(tcp.Server); tcp.Start();
            udp = new UdpClient(new IPEndPoint(on, Port));
            Own(udp.Client); udp.Client.IOControl(-1744830452, new byte[4], null); // не падать, если телефон уже закрыл порт
            Run(delegate { AcceptLoop(tcp, false, new SemaphoreSlim(8)); }); Run(FindLoop);
            // Отдельный вход для туннеля: правила строже, и чужие подключения из интернета не занимают места домашней сети.
            wan = new TcpListener(IPAddress.Loopback, 0); Own(wan.Server); wan.Start();
            Tunnel.LocalPort = ((IPEndPoint)wan.LocalEndpoint).Port;
            Run(delegate { AcceptLoop(wan, true, new SemaphoreSlim(6)); });
        }
        // Иначе запущенный отсюда Grok держал бы порт ещё несколько секунд после закрытия программы, и новая не смогла бы начать приём.
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr h, int mask, int flags);
        static void Own(Socket s) { SetHandleInformation(s.Handle, 1, 0); }
        static void Run(ThreadStart a) { new Thread(a) { IsBackground = true }.Start(); }
        // Напрямую обслуживаем только домашнюю сеть. Из интернета можно попасть лишь через туннель, если его включили.
        public static bool Local(IPAddress a)
        {
            byte[] b = a.MapToIPv4().GetAddressBytes();
            return b[0] == 10 || b[0] == 127 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 169 && b[1] == 254;
        }
        void AcceptLoop(TcpListener on, bool far, SemaphoreSlim slots)
        {
            while (true)
            {
                slots.Wait();
                TcpClient c;
                try { c = on.AcceptTcpClient(); Own(c.Client); if (!Local(((IPEndPoint)c.Client.RemoteEndPoint).Address)) { c.Close(); slots.Release(); continue; } } catch (SocketException) { slots.Release(); Thread.Sleep(200); continue; }
                Run(delegate
                {
                    try { using (c) Serve(c, far); }
                    catch (IOException) { } catch (SocketException) { } catch (ObjectDisposedException) { }
                    catch (Exception ex) { Debug.WriteLine(ex); }
                    finally { slots.Release(); }
                });
            }
        }
        void FindLoop()
        {
            while (true)
                try
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] q = udp.Receive(ref from);
                    if (q.Length != 20 || !Local(from.Address) || Encoding.ASCII.GetString(q, 0, 4) != "NRLQ") continue;
                    byte[] head = { (byte)'N', (byte)'R', (byte)'L', (byte)'A' };
                    byte[] a = Join(head, Mac(keys.Mac, head, q.Skip(4).ToArray()));
                    udp.Send(a, a.Length, from);
                }
                catch (SocketException) { Thread.Sleep(50); }
        }

        static byte[] Join(params byte[][] p) { var m = new MemoryStream(); foreach (var x in p) m.Write(x, 0, x.Length); return m.ToArray(); }
        static byte[] Mac(byte[] key, params byte[][] parts)
        {
            using (var h = new HMACSHA256(key))
            {
                foreach (var p in parts) h.TransformBlock(p, 0, p.Length, null, 0);
                h.TransformFinalBlock(new byte[0], 0, 0);
                return h.Hash;
            }
        }
        static bool Same(byte[] a, byte[] b) { int d = a.Length ^ b.Length; for (int i = 0; i < a.Length && i < b.Length; i++) d |= a[i] ^ b[i]; return d == 0; }
        static byte[] Read(Stream s, int n, Stopwatch t)
        {
            // Память растёт по мере прихода данных, а не по обещанию из заголовка.
            var m = new MemoryStream(Math.Min(n, 65536)); var buf = new byte[65536];
            while (n > 0)
            {
                if (t.Elapsed.TotalMinutes > 5) throw new IOException("timeout");
                int k = s.Read(buf, 0, Math.Min(n, buf.Length));
                if (k <= 0) throw new EndOfStreamException();
                m.Write(buf, 0, k); n -= k;
            }
            return m.ToArray();
        }
        static byte[] Crypt(ICryptoTransform t, byte[] d) { using (t) return t.TransformFinalBlock(d, 0, d.Length); }

        static byte[] Random16() { var b = new byte[16]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(b); return b; }
        static void Reply(Stream s, Keys k, byte type, byte[] iv, byte[] answer)
        {
            using (var aes = Aes.Create())
            {
                aes.Key = k.Enc; aes.GenerateIV();
                byte[] e = Crypt(aes.CreateEncryptor(), answer);
                byte[] h = Join(new byte[] { (byte)'N', (byte)'R', (byte)'L', (byte)'1', (byte)(type | 0x80) }, aes.IV, new byte[] { (byte)(e.Length >> 24), (byte)(e.Length >> 16), (byte)(e.Length >> 8), (byte)e.Length });
                byte[] all = Join(h, e, Mac(k.Mac, iv, h, e));
                s.Write(all, 0, all.Length);
            }
        }
        // Новый телефон сначала просит одноразовое число (тип 8), и подпись запроса включает его: перехваченный запрос нельзя повторить.
        void Serve(TcpClient c, bool far)
        {
            c.ReceiveTimeout = c.SendTimeout = 15000; c.NoDelay = true;
            Keys k = keys; var s = c.GetStream(); var time = Stopwatch.StartNew(); var once = new byte[0];
            while (true)
            {
                byte[] head = Read(s, 25, time); // NRL1, тип, iv, длина
                if (Encoding.ASCII.GetString(head, 0, 4) != "NRL1") return;
                byte type = head[4];
                int len = head[21] << 24 | head[22] << 16 | head[23] << 8 | head[24];
                if (len < 16 || len > MaxBody || len % 16 != 0) return;
                if (once.Length == 0 && (far || type == 8) && (type != 8 || len > 32)) return; // незнакомцу из интернета больших данных не доверяем
                byte[] body = Read(s, len, time), mac = Read(s, 32, time), iv = head.Skip(5).Take(16).ToArray();
                if (!Same(mac, Mac(k.Mac, once, head, body))) { byte[] no = Encoding.ASCII.GetBytes("NRLX"); s.Write(no, 0, 4); return; }
                byte[] p, answer = Encoding.ASCII.GetBytes("OK"), nonce = null;
                using (var aes = Aes.Create()) { aes.Key = k.Enc; aes.IV = iv; p = Crypt(aes.CreateDecryptor(), body); body = null; }
                if (type == 8)
                {
                    if (once.Length > 0) return;
                    once = Random16();
                    Reply(s, k, type, iv, Join(answer, once, Encoding.UTF8.GetBytes(Tunnel.Address)));
                    continue;
                }
                Contact();
                if (type == 1) answer = Join(answer, Encoding.UTF8.GetBytes(Desk.Folder == null ? Environment.MachineName : IOPath.GetFileName(Desk.Folder))); // имя для списка «Девайсы»
                if (type == 3)
                {
                    if (Remote.Allowed) { nonce = Random16(); answer = Join(answer, nonce); }
                    else answer = Encoding.UTF8.GetBytes("ERR Управление выключено на компьютере");
                }
                if (type == 10 || type == 13)
                {
                    if (!far && once.Length > 0) { nonce = Random16(); answer = Join(answer, nonce); }
                    else answer = Encoding.UTF8.GetBytes("ERR камера работает только в домашней сети");
                }
                if (type == 2 || type == 5)
                    try
                    {
                        string id = BitConverter.ToString(p, 0, 16).Replace("-", "");
                        int n = p[16] << 8 | p[17];
                        string file = Store.Save(id, Encoding.UTF8.GetString(p, 18, n), p, 18 + n, type == 5);
                        if (type == 5) answer = Encoding.ASCII.GetBytes("OKM"); // старая версия программы ответила бы просто OK
                        if (file != null) Received(file);
                    }
                    catch (Exception ex) { answer = Encoding.UTF8.GetBytes("ERR " + ex.Message); }
                if (type == 4 || type == 6 || type == 7 || type == 9 || type == 11 || type == 12)
                    try
                    {
                        if ((type == 7 || type == 9 || type == 11 || type == 12) && once.Length == 0) throw new Exception("обновите NeoRing на телефоне до версии 1.3");
                        answer = type == 12 ? Join(answer, Money.Phone(p)) : type == 11 ? Join(answer, Grok.Phone(p)) : type == 9 ? Join(answer, Spaces.Phone(p)) : Join(answer, type == 7 ? Vds.Phone(p) : type == 4 ? Memory.List() : Memory.Get(p[0] != 0, Encoding.UTF8.GetString(p, 1, p.Length - 1)));
                    }
                    catch (Exception ex) { answer = Encoding.UTF8.GetBytes("ERR " + ex.Message); }
                Reply(s, k, type, iv, answer);
                if (nonce != null && type == 10) PhoneCamera.Serve(c, k.Mac, iv, nonce, p.Length > 0 && p[0] == 2);
                else if (nonce != null && type == 13) Webcam.Wait(c, new Channel(s, k.Mac, iv, nonce));
                else if (nonce != null) Remote.Serve(c, new Channel(s, k.Mac, iv, nonce));
                return;
            }
        }
    }

    class LinkWindow : Window
    {
        static readonly Brush Cy = Br(0x22, 0xE6, 0xFF), Mg = Br(0xFF, 0x3D, 0xA8), Soft = Br(0xD8, 0xF6, 0xFF), Dim = Br(0x8F, 0xB4, 0xC8), Dark = Br(0x11, 0x1A, 0x2B);
        readonly TextBlock code = new TextBlock { FontSize = 34, Foreground = Brushes.White, FontFamily = new FontFamily("Consolas"), HorizontalAlignment = HorizontalAlignment.Center };
        readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Cy, Margin = new Thickness(0, 8, 0, 0) };
        public bool Quit;
        readonly Image qr = new Image { Width = 150, Height = 150, SnapsToDevicePixels = true, HorizontalAlignment = HorizontalAlignment.Left };
        string plain;
        // NR1/код/адрес дома/адрес для интернета. Телефон получает всё сразу, вводить ничего не нужно.
        public static string Pairing(string code)
        {
            string home = Address().FirstOrDefault() ?? "";
            return "NR1/" + code + "/" + (home.Length > 0 && Server.Port != 47800 ? home + ":" + Server.Port : home) + "/";
        }
        void DrawQr()
        {
            string s = Pairing(plain);
            qr.Source = Qr.Picture(s + Tunnel.Address) ?? Qr.Picture(s);
        }

        static Brush Br(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
        static TextBlock Text(string s, Brush b, double size, double top) { return new TextBlock { Text = s, Foreground = b, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) }; }
        static Button Btn(string s, RoutedEventHandler h)
        {
            var b = new Button { Content = s, Foreground = Cy, Background = Dark, BorderBrush = Cy, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand };
            b.Click += h; return b;
        }
        public LinkWindow(string first, Func<string> renew)
        {
            Title = "NeoRing Link"; Width = 430; MaxHeight = SystemParameters.WorkArea.Height; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanMinimize; WindowStartupLocation = WindowStartupLocation.CenterScreen; FontFamily = new FontFamily("Bahnschrift, Segoe UI"); FontSize = 13;
            var frame = new Path { Fill = Br(9, 13, 24), Stroke = Cy, StrokeThickness = 1.5, Effect = new DropShadowEffect { Color = Color.FromRgb(0x22, 0xE6, 0xFF), BlurRadius = 16, ShadowDepth = 0 } };
            SizeChanged += delegate
            {
                double w = ActualWidth - 14, h = ActualHeight - 14, l = 14, c = 22;
                var f = new PathFigure { StartPoint = new Point(l + c, l), IsClosed = true };
                f.Segments.Add(new PolyLineSegment(new[] { new Point(w, l), new Point(w, h - c), new Point(w - c, h), new Point(l, h), new Point(l, l + c) }, true));
                frame.Data = new PathGeometry(new[] { f });
                // Если открыли «Подробнее», окно не должно уходить за край экрана.
                var area = SystemParameters.WorkArea; if (IsLoaded && Top + ActualHeight > area.Bottom) Top = Math.Max(area.Top, area.Bottom - ActualHeight);
            };
            var close = Btn("✕", delegate { Close(); }); close.Margin = new Thickness(0); close.Padding = new Thickness(9, 3, 9, 3); close.ToolTip = "Свернуть в трей";
            System.Windows.Automation.AutomationProperties.SetName(close, "Свернуть в трей");
            DockPanel.SetDock(close, Dock.Right);
            var bar = new DockPanel { Background = Brushes.Transparent };
            bar.Children.Add(close); bar.Children.Add(Text("NeoRing Link", Brushes.White, 17, 0));
            bar.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

            ShowCode(first);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            buttons.Children.Add(Btn("Записи", delegate { try { Directory.CreateDirectory(Store.Voice); Process.Start(Store.Voice); } catch (Exception ex) { Say(ex.Message); } }));
            buttons.Children.Add(Btn("Сервер", delegate { ShowServer(); }));
            buttons.Children.Add(Btn("Новый код", delegate
            {
                if (MessageBox.Show(this, "Телефон отключится, пока вы не введёте на нём новый код. Сменить?", "NeoRing Link", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                try { ShowCode(renew()); Say("Код изменён. Введите его на телефоне."); } catch (Exception ex) { Say(ex.Message); }
            }));
            var auto = new CheckBox { Content = "Запускать вместе с Windows", Foreground = Soft, Margin = new Thickness(0, 12, 0, 0), IsChecked = Store.AutoStart };
            auto.Click += delegate { try { Store.AutoStart = auto.IsChecked == true; } catch (Exception ex) { Say(ex.Message); } };

            var mouse = new CheckBox { Content = "Управлять компьютером с телефона", ToolTip = "Мышь, клавиатура, рабочие области и Grok Build", Foreground = Soft, Margin = new Thickness(0, 7, 0, 0), IsChecked = Remote.Allowed };
            mouse.Click += delegate { Remote.Allowed = mouse.IsChecked == true; if (!Remote.Allowed) Remote.Stop(); try { Store.SaveAllowed(); } catch (Exception ex) { Say(ex.Message); } };

            var p = new StackPanel { Margin = new Thickness(32, 24, 32, 30) };
            p.Children.Add(bar);
            p.Children.Add(Text("Код для телефона", Dim, 12, 8));
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var copy = Btn("Скопировать", delegate { try { Clipboard.SetDataObject(code.Text, true); Say("Код скопирован. Вставьте его в приложении на телефоне. Другим его не пересылайте."); } catch (Exception) { Say("Не удалось скопировать: буфер обмена занят. Попробуйте ещё раз."); } });
            copy.Margin = new Thickness(10, 0, 0, 0); copy.ToolTip = "Скопировать код для телефона";
            DockPanel.SetDock(copy, Dock.Right); row.Children.Add(copy); code.FontSize = 22;
            row.Children.Add(new Border { BorderBrush = Mg, BorderThickness = new Thickness(1), Background = Dark, Padding = new Thickness(8, 5, 8, 5), Child = code });
            p.Children.Add(row);
            var scan = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(qr, "QR-код для подключения телефона");
            DockPanel.SetDock(qr, Dock.Left); scan.Children.Add(qr);
            var how = Text("Откройте NeoRing на телефоне, нажмите «Сканировать QR-код» и наведите камеру сюда.\n\nНикому не показывайте этот код: он даёт доступ к компьютеру.", Soft, 13, 0); how.Margin = new Thickness(14, 0, 0, 0); how.VerticalAlignment = VerticalAlignment.Center;
            scan.Children.Add(how); p.Children.Add(scan); Activated += delegate { DrawQr(); };
            var more = new StackPanel { Visibility = Visibility.Collapsed };
            more.Children.Add(Text("Код можно ввести и вручную: на телефоне вкладка «Девайсы». При первом подключении телефон и компьютер должны быть в одной сети Wi-Fi.", Soft, 12, 10));
            more.Children.Add(Text("Если телефон не находит компьютер сам, укажите адрес: " + Addresses(), Dim, 12, 6));
            more.Children.Add(Text("Записи: " + Store.Voice, Dim, 12, 6));
            more.Children.Add(Text("Общая память: " + Memory.Dir, Dim, 12, 6));
            Button info = null;
            info = Btn("Подробнее", delegate { bool open = more.Visibility != Visibility.Visible; more.Visibility = open ? Visibility.Visible : Visibility.Collapsed; info.Content = open ? "Скрыть" : "Подробнее"; });
            info.Margin = new Thickness(0); buttons.Children.Add(info);
            if (Environment.GetEnvironmentVariable("NEORING_TEST_MORE") == "1") info.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            p.Children.Add(status); p.Children.Add(buttons); p.Children.Add(auto); p.Children.Add(mouse);
            var net = new CheckBox { Content = "Подключаться и через интернет (ваш сервер VDS)", Foreground = Soft, Margin = new Thickness(0, 7, 0, 0), IsChecked = Tunnel.On };
            var netState = Text("", Dim, 12, 4); netState.Margin = new Thickness(20, 4, 0, 0);
            net.Click += delegate
            {
                try
                {
                    if (net.IsChecked == true && !Vds.Ready) { net.IsChecked = false; Say("Сначала войдите на свой сервер: кнопка «Сервер»."); ShowServer(); return; }
                    if (net.IsChecked == true && MessageBox.Show(this, "Телефон сможет подключаться к этому компьютеру из любой сети через сервер " + Vds.Host + ".\n\nПока программа запущена, на сервере будет открыт порт " + Tunnel.Port + ". Данные зашифрованы кодом для телефона: любой, кто его узнает, получит доступ к памяти, мыши и действиям на сервере.\n\nВключить?", "Доступ через интернет", MessageBoxButton.YesNo) != MessageBoxResult.Yes) { net.IsChecked = false; return; }
                    Tunnel.Set(net.IsChecked == true); DrawQr();
                }
                catch (Exception ex) { Say(ex.Message); }
            };
            Tunnel.Changed = delegate(string t) { Dispatcher.BeginInvoke(new Action(delegate { netState.Text = t; netState.Visibility = t.Length == 0 ? Visibility.Collapsed : Visibility.Visible; })); };
            netState.Visibility = Visibility.Collapsed;
            p.Children.Add(net); p.Children.Add(netState); p.Children.Add(more);
            var root = new Grid(); root.Children.Add(frame); root.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); Content = root;
            Closing += delegate(object o, System.ComponentModel.CancelEventArgs e) { if (!Quit) { e.Cancel = true; Hide(); } };
        }
        ServerWindow server;
        public void ShowServer() { if (server == null) { server = new ServerWindow(); server.Closed += delegate { server = null; }; server.Show(); } if (server.WindowState == WindowState.Minimized) server.WindowState = WindowState.Normal; server.Activate(); }
        void ShowCode(string c) { plain = c; DrawQr(); code.Text = c.Substring(0, 4) + "-" + c.Substring(4, 4) + "-" + c.Substring(8, 4); }
        public void Say(string s) { status.Text = s; }
        static string Addresses() { string[] l = Address(); return l.Length == 0 ? "сеть не найдена" : string.Join(" или ", l); }
        static string[] Address()
        {
            // Адаптеры со шлюзом: без виртуальных сетей.
            return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.ToString()).ToArray();
        }
    }

    static class App
    {
        // --pair <adb.exe> <телефон>: передаёт код телефону, подключённому по отладке. Код идёт через ввод, а не в командной строке: она попадает в журналы.
        static int Pair(string adb, string serial)
        {
            if (serial.Contains("\"")) return 2;
            // Код лежит рядом с той программой, которая сейчас работает. Если не работает ни одна, запускаем эту.
            int me = Process.GetCurrentProcess().Id;
            var run = Process.GetProcessesByName("NeoRingLink").FirstOrDefault(x => x.Id != me);
            if (run != null) Store.Home = IOPath.GetDirectoryName(run.MainModule.FileName);
            string code = run != null ? Store.SavedCode() : Store.LoadCode(); if (code == null) return 3;
            if (run == null) Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location, "--tray");
            using (var a = Process.Start(new ProcessStartInfo(adb, "-s \"" + serial + "\" shell") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true }))
            {
                byte[] b = Encoding.ASCII.GetBytes("am start -n com.neoring.phone/.Pair --es pair '" + LinkWindow.Pairing(code) + "' >/dev/null 2>&1; exit $?\n");
                a.StandardInput.BaseStream.Write(b, 0, b.Length); a.StandardInput.BaseStream.Flush(); a.StandardInput.Close();
                if (!a.WaitForExit(30000)) { a.Kill(); return 4; }
                return a.ExitCode == 0 ? 0 : 5;
            }
        }
        [STAThread]
        static void Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false); AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false); // папки Grok с русскими именами длиннее 260 знаков
            if (Vds.AnswerSsh(args)) return;
            if (args.Length == 3 && args[0] == "--pair") { Environment.ExitCode = Pair(args[1], args[2]); return; }
            // --test <папка> <код>: только для проверки, слушает лишь этот компьютер и ничего не меняет в настройках.
            bool test = args.Length >= 3 && args[0] == "--test", mine;
            string testPort = test ? Environment.GetEnvironmentVariable("NEORING_TEST_PORT") : null; // рядом может работать настоящая программа
            if (testPort != null) Server.Port = int.Parse(testPort);
            if (test) { Store.Home = Desk.Folder = args[1]; Store.Voice = IOPath.Combine(args[1], "voice"); Memory.Dir = IOPath.Combine(args[1], "memory"); Input.LogFile = IOPath.Combine(args[1], "input.log"); File.WriteAllText(Input.LogFile, "selftest " + Input.SelfTest() + "\r\n"); }
            bool x; string sn = test ? "NeoRingLink.TestServer" : "NeoRingLink.Server";
            using (var serverSignal = new EventWaitHandle(false, EventResetMode.AutoReset, sn, out x))
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, test ? "NeoRingLink.Test" : "NeoRingLink.Show", out mine))
            {
                if (!mine) { if (args.Contains("--server")) serverSignal.Set(); else signal.Set(); return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Store.LoadAllowed(); Vds.Load();
                var server = new Server(); string code;
                try
                {
                    code = test ? args[2] : Store.LoadCode();
                    server.SetCode(code);
                    server.Start(test ? IPAddress.Loopback : IPAddress.Any);
                }
                catch (Exception ex) { MessageBox.Show("Не удалось запустить приём записей: " + ex.Message, "NeoRing Link"); return; }
                var win = new LinkWindow(code, delegate { string c = Store.NewCode(); server.SetCode(c); Remote.Stop(); PhoneCamera.Stop(); Webcam.Stop(); return c; });
                win.Say("Жду телефон…");
                if (test) Tunnel.Test(Environment.GetEnvironmentVariable("NEORING_TEST_WAN"));
                Tunnel.Start(); app.Exit += delegate { Tunnel.Stop(); Grok.Kill(); };
                if (test && args.Length == 4)
                {
                    win.Show();
                    var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    tm.Tick += delegate
                    {
                        tm.Stop();
                        var bmp = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32); bmp.Render(win);
                        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                        using (var f = File.Create(args[3])) enc.Save(f);
                        app.Shutdown();
                    };
                    tm.Start(); win.Quit = true; app.Run(); return;
                }
                var tray = new WF.NotifyIcon { Text = "NeoRing Link: приём записей с телефона", Icon = System.Drawing.Icon.ExtractAssociatedIcon(Store.Exe), Visible = !test };
                Action show = delegate { win.Show(); win.WindowState = WindowState.Normal; win.Activate(); };
                var menu = new WF.ContextMenuStrip();
                menu.Items.Add("Код и настройки", null, delegate { show(); });
                menu.Items.Add("Папка с записями", null, delegate { try { Directory.CreateDirectory(Store.Voice); Process.Start(Store.Voice); } catch (Exception ex) { win.Say(ex.Message); show(); } });
                menu.Items.Add("Сервер", null, delegate { win.ShowServer(); });
                menu.Items.Add("Общая память", null, delegate { try { Directory.CreateDirectory(Memory.Dir); Process.Start(Memory.Dir); } catch (Exception ex) { win.Say(ex.Message); show(); } });
                menu.Items.Add("Выход", null, delegate { win.Quit = true; app.Shutdown(); });
                tray.ContextMenuStrip = menu; tray.DoubleClick += delegate { show(); };
                server.Contact = delegate { app.Dispatcher.BeginInvoke(new Action(delegate { win.Say("Телефон подключён, " + DateTime.Now.ToString("HH:mm")); })); };
                server.Received = delegate(string f)
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate { bool mem = !f.EndsWith(".m4a"); win.Say((mem ? "В памяти: " : "Получена запись: ") + IOPath.GetFileName(f)); if (!test) tray.ShowBalloonTip(4000, mem ? "Добавлено в общую память" : "Новое голосовое сообщение", IOPath.GetFileName(f), WF.ToolTipIcon.None); }));
                };
                CameraWindow cam = null;
                PhoneCamera.Changed = delegate(bool on)
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!on) { if (cam != null) cam.Off(); return; }
                        if (cam != null) { cam.On(); return; }
                        if (PhoneCamera.Taken && !test) return; // картинку показывает сама NeoRing
                        cam = new CameraWindow(); cam.Closed += delegate { cam = null; };
                        if (test) { cam.ShowActivated = cam.ShowInTaskbar = false; cam.WindowStartupLocation = WindowStartupLocation.Manual; cam.Left = -4000; }
                        cam.Show();
                        if (!test) { cam.Activate(); return; }
                        var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; // при проверке: фото, снимок окна, закрытие по файлу
                        tm.Tick += delegate { if (cam == null) { tm.Stop(); return; } if (File.Exists(IOPath.Combine(Store.Home, "close"))) { cam.Close(); return; } cam.Shoot(); cam.Save(IOPath.Combine(Store.Home, "cam.png")); };
                        tm.Start();
                    }));
                };
                Webcam.Share(test ? "NeoRing.PhoneWebcam.Test" : "NeoRing.PhoneWebcam");
                PhoneCamera.Share(test ? "NeoRing.PhoneCamera.Test" : "NeoRing.PhoneCamera");
                ThreadPool.RegisterWaitForSingleObject(signal, delegate { app.Dispatcher.BeginInvoke(show); }, null, -1, false);
                ThreadPool.RegisterWaitForSingleObject(serverSignal, delegate { app.Dispatcher.BeginInvoke(new Action(win.ShowServer)); }, null, -1, false);
                if (args.Contains("--server")) win.ShowServer(); else if (!test && !args.Contains("--tray")) show();
                app.Run();
                tray.Visible = false; tray.Dispose();
            }
        }
    }
}
