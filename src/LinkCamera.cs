// Камера телефона на компьютере. Включается только на телефоне и только по домашней сети.
// Кадр: длина(4) iv(16) AES-CBC(JPEG) подпись(32). Ответ: 1 «дальше» или 2 «выключи», подпись(16). Номер кадра входит в подпись.
// NeoRing на этом же компьютере берёт кадры из канала \\.\pipe\NeoRing.PhoneCamera: длина(4, младший байт первым) JPEG. Длина 0: камера выключена.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NeoRingLink
{
    static class PhoneCamera
    {
        const int Max = 8 << 20;
        static TcpClient current;
        static readonly object gate = new object();
        static byte[] last = new byte[0]; static long count; // последний кадр и его номер, пусто: камера выключена
        static int readers;
        static volatile bool stop;
        public static Action<bool> Changed = delegate { };
        public static Action Frame = delegate { };
        public static byte[] Last { get { lock (gate) return last; } }
        public static bool Taken { get { return readers > 0; } } // картинку уже показывает NeoRing
        public static void Stop() { stop = true; }

        static byte[] Key(byte[] key, string label, byte[] a, byte[] b) { using (var h = new HMACSHA256(key)) return h.ComputeHash(Encoding.ASCII.GetBytes(label).Concat(a).Concat(b).ToArray()); }
        static byte[] Num(ulong n) { var b = new byte[8]; for (int i = 0; i < 8; i++) b[i] = (byte)(n >> (56 - 8 * i)); return b; }
        static byte[] Exact(Stream s, int n) { var b = new byte[n]; for (int i = 0; i < n; ) { int k = s.Read(b, i, n - i); if (k <= 0) throw new EndOfStreamException(); i += k; } return b; }
        static void Put(byte[] jpeg) { lock (gate) { last = jpeg; count++; Monitor.PulseAll(gate); } }

        public static void Serve(TcpClient c, byte[] key, byte[] iv, byte[] nonce, bool web)
        {
            // Показываем одну камеру: новая вытесняет прежнюю.
            if (web) Webcam.Begin(c); else { TcpClient old = Interlocked.Exchange(ref current, c); if (old != null) old.Close(); stop = false; }
            c.NoDelay = true; c.ReceiveTimeout = c.SendTimeout = 8000; bool shown = false;
            var s = c.GetStream();
            try
            {
                using (var aes = Aes.Create()) using (var mac = new HMACSHA256(Key(key, "v-mac", iv, nonce))) using (var ack = new HMACSHA256(Key(key, "v-ack", iv, nonce)))
                {
                    aes.Key = Key(key, "v-enc", iv, nonce);
                    for (ulong n = 0; ; n++)
                    {
                        byte[] h = Exact(s, 4); int len = h[0] << 24 | h[1] << 16 | h[2] << 8 | h[3];
                        if (len < 16 || len > Max || len % 16 != 0) throw new IOException("bad frame");
                        byte[] v = Exact(s, 16), d = Exact(s, len), m = Exact(s, 32), num = Num(n);
                        mac.TransformBlock(num, 0, 8, null, 0); mac.TransformBlock(h, 0, 4, null, 0); mac.TransformBlock(v, 0, 16, null, 0); mac.TransformFinalBlock(d, 0, len);
                        int diff = 0; for (int i = 0; i < 32; i++) diff |= m[i] ^ mac.Hash[i];
                        mac.Initialize();
                        if (diff != 0) throw new IOException("bad mac");
                        byte[] jpeg; using (var t = aes.CreateDecryptor(aes.Key, v)) jpeg = t.TransformFinalBlock(d, 0, len);
                        if (jpeg.Length < 4 || !(jpeg[0] == 0xFF && jpeg[1] == 0xD8 || web && jpeg.Length > 12 && jpeg[0] == 0x48)) throw new IOException("not a picture");
                        if (web) Webcam.Put(c, jpeg);
                        else { Put(jpeg); if (!shown) { shown = true; Changed(true); } Frame(); }
                        byte op = (byte)((web ? !Webcam.Wanted : stop) ? 2 : 1);
                        byte[] a = new[] { op }.Concat(ack.ComputeHash(num.Concat(new[] { op }).ToArray()).Take(16)).ToArray();
                        s.Write(a, 0, a.Length);
                        if (op == 2) return;
                    }
                }
            }
            finally
            {
                if (web) Webcam.End(c);
                else if (Interlocked.CompareExchange(ref current, null, c) == c) { Put(new byte[0]); if (shown) Changed(false); }
            }
        }

        // Канал открыт только программам этого пользователя Windows, по сети он недоступен.
        public static void Share(string name)
        {
            var sec = new PipeSecurity();
            sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            sec.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            new Thread(delegate()
            {
                while (true)
                    try
                    {
                        var p = new NamedPipeServerStream(name, PipeDirection.Out, 4, PipeTransmissionMode.Byte, PipeOptions.None, 0, 1 << 20, sec);
                        p.WaitForConnection();
                        new Thread(delegate() { Feed(p); }) { IsBackground = true }.Start();
                    }
                    catch (IOException) { Thread.Sleep(1000); } catch (UnauthorizedAccessException) { Thread.Sleep(5000); }
            }) { IsBackground = true }.Start();
        }
        static void Feed(NamedPipeServerStream p)
        {
            Interlocked.Increment(ref readers);
            try
            {
                using (p)
                    for (long seen = -1; ; )
                    {
                        byte[] d;
                        // Раз в секунду повторяем «выключена», чтобы заметить закрытого читателя.
                        lock (gate) { if (count == seen) Monitor.Wait(gate, 1000); if (count == seen && last.Length > 0) continue; seen = count; d = last; }
                        p.Write(BitConverter.GetBytes(d.Length), 0, 4); p.Write(d, 0, d.Length); p.Flush();
                    }
            }
            catch (IOException) { } catch (ObjectDisposedException) { }
            finally { Interlocked.Decrement(ref readers); }
        }
    }

    // Окно с картинкой. Закрыли окно: камера на телефоне выключается.
    class CameraWindow : Window
    {
        static Brush Br(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
        static readonly Brush Cy = Br(0x22, 0xE6, 0xFF), Mg = Br(0xFF, 0x3D, 0xA8), Soft = Br(0xD8, 0xF6, 0xFF), Dark = Br(0x11, 0x1A, 0x2B);
        readonly Image view = new Image { Stretch = Stretch.Uniform, RenderTransformOrigin = new Point(.5, .5) };
        readonly TextBlock status = new TextBlock { Foreground = Soft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Text = "Камера телефона включена" };
        readonly CheckBox mirror = new CheckBox { Content = "Как в зеркале", Foreground = Soft, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) }; readonly NeoRing.Lean lean = new NeoRing.Lean("L"); BitmapSource shown;
        readonly Button memory; string file; int busy; bool live = true;
        static string Dir { get { return Desk.Folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "NeoRing"); } }
        static Button Btn(string s, Brush edge, RoutedEventHandler h) { var b = new Button { Content = s, Foreground = Brushes.White, Background = Dark, BorderBrush = edge, Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand }; b.Click += h; return b; }
        public CameraWindow()
        {
            Title = "Камера телефона"; Width = 780; Height = 620; MinWidth = 520; MinHeight = 380; Background = Br(9, 13, 24); FontFamily = new FontFamily("Bahnschrift, Segoe UI"); FontSize = 14;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(Btn("Сделать фото", Mg, delegate { Shoot(); }));
            memory = Btn("В память", Cy, delegate { Try(delegate { Directory.CreateDirectory(Memory.Dir); File.Copy(file, Path.Combine(Memory.Dir, "Телефон " + Path.GetFileName(file))); memory.IsEnabled = false; status.Text = "Фото в общей памяти"; }); }); memory.IsEnabled = false;
            row.Children.Add(memory);
            row.Children.Add(Btn("Папка", Cy, delegate { Try(delegate { Directory.CreateDirectory(Dir); Process.Start(Dir); }); }));
            mirror.Click += delegate { Lay(); }; lean.Changed = Lay; row.Children.Add(mirror); row.Children.Add(lean);
            var p = new DockPanel { Margin = new Thickness(16) };
            DockPanel.SetDock(row, Dock.Bottom); DockPanel.SetDock(status, Dock.Bottom); p.Children.Add(row); p.Children.Add(status);
            p.Children.Add(new Border { BorderBrush = Cy, BorderThickness = new Thickness(1), Background = Brushes.Black, Child = view }); Content = p;
            PhoneCamera.Frame += Next;
            Closed += delegate { live = false; PhoneCamera.Frame -= Next; PhoneCamera.Stop(); NeoRing.Lean.Keep(); };
        }
        void Try(Action a) { try { a(); } catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; } }
        // Вызывается из потока связи. Если окно не успевает, кадр пропускаем.
        void Next()
        {
            if (Interlocked.Exchange(ref busy, 1) != 0) return;
            byte[] d = PhoneCamera.Last;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, new Action(delegate
            {
                try { if (live && d.Length > 0) { shown = Picture(d); Lay(); } } catch (Exception) { } finally { busy = 0; }
            }));
        }
        void Lay() { if (shown != null) view.Source = new DrawingImage(NeoRing.Lean.Bent(shown, lean.Quad, lean.Tilt, mirror.IsChecked == true)); }
        static BitmapSource Picture(byte[] d) { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(d); b.EndInit(); b.Freeze(); return b; }
        public void Shoot()
        {
            byte[] d = PhoneCamera.Last; bool flip = mirror.IsChecked == true; if (d.Length == 0) { status.Text = "Камера телефона выключена"; return; }
            Try(delegate
            {
                Directory.CreateDirectory(Dir); string n = Path.Combine(Dir, "Фото " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")); file = n + ".jpg"; for (int i = 2; File.Exists(file); i++) file = n + " (" + i + ").jpg";
                if (lean.Quad == 0 && lean.Tilt == 0 && !flip) File.WriteAllBytes(file, d); else { var e = new JpegBitmapEncoder { QualityLevel = 95 }; e.Frames.Add(BitmapFrame.Create(NeoRing.Lean.Baked(Picture(d), lean.Quad, lean.Tilt, flip))); using (var f = File.Create(file)) e.Save(f); } memory.IsEnabled = true; status.Text = "Сохранено: " + file;
            });
        }
        // Камеру выключили на телефоне. Последнее фото ещё можно отправить в память, поэтому окно остаётся.
        public void Off() { shown = null; view.Source = null; status.Text = file == null ? "Камера на телефоне выключена" : "Камера на телефоне выключена. Фото: " + file; }
        public void On() { status.Text = "Камера телефона включена"; }
        public void Save(string png) { UpdateLayout(); var r = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32); r.Render((Visual)Content); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(png)) e.Save(f); }
    }
}
