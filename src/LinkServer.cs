// Приём с телефона по Wi-Fi: голосовые сообщения, память, управление. Запускает и останавливает его Link.cs.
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


namespace NeoRingLink
{
    static class Store
    {
        public static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        public static string Home = IOPath.GetDirectoryName(Exe);
        static string voice; public static string Voice { get { return voice ?? NeoRing.MemoryStore.Voices; } set { voice = value; } }
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // 32 знака, без похожих I, O, 0, 1
        static readonly object gate = new object();
        static HashSet<string> seen;

        static string CodeFile { get { return IOPath.Combine(Home, "NeoRingLink.key"); } }
        static string SeenFile { get { return IOPath.Combine(Home, "NeoRingLink.received"); } }

        public static bool HasCode { get { return File.Exists(CodeFile); } }
        // Код хранится зашифрованным под учётной записью Windows.
        // Новый код появляется, только когда кода ещё нет. Нечитаемый файл не заменяем: иначе телефон отвязался бы молча.
        public static string LoadCode() { string c = SavedCode(); if (c == null && HasCode) throw new InvalidDataException("код телефона не прочитался. Нажмите «Новый код» и подключите телефон заново"); return c ?? NewCode(); }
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
                name = NeoRing.MemoryStore.Plain(name); foreach (char c in IOPath.GetInvalidFileNameChars()) name = name.Replace(c, '-');
                name = name.TrimEnd(' ', '.'); string ext = IOPath.GetExtension(name), dir = memory ? Memory.Dir : Voice;
                if (!memory) ext = ".m4a"; else if (ext.Length > 20) ext = ext.Substring(0, 20).TrimEnd(' ', '.'); if (string.Equals(ext, NeoRing.MemoryStore.Half, StringComparison.OrdinalIgnoreCase)) ext = ".tmp";
                name = IOPath.GetFileNameWithoutExtension(name).Trim(' ', '.');
                if (name.Length == 0) name = "Запись";
                if (name.Length > 80) name = name.Substring(0, 80);
                Directory.CreateDirectory(dir);
                string b = IOPath.Combine(dir, (memory ? "Телефон " : "Голос ") + name), p = b + ext;
                for (int i = 2; File.Exists(p); i++) p = b + " (" + i + ")" + ext;
                string tmp = p + NeoRing.MemoryStore.Half;
                using (var f = File.Create(tmp)) { f.Write(data, from, data.Length - from); f.Flush(true); }
                File.Move(tmp, p);
                File.AppendAllText(SeenFile, id + "\r\n");
                seen.Add(id);
                return p;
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
        TcpListener tcp, wan; UdpClient udp; volatile bool quit;
        public void Stop() { quit = true; try { if (tcp != null) tcp.Stop(); if (wan != null) wan.Stop(); if (udp != null) udp.Close(); } catch (SocketException) { } }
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
            while (!quit)
            {
                slots.Wait();
                TcpClient c;
                try { c = on.AcceptTcpClient(); Own(c.Client); if (!Local(((IPEndPoint)c.Client.RemoteEndPoint).Address)) { c.Close(); slots.Release(); continue; } } catch (SocketException) { slots.Release(); Thread.Sleep(200); continue; } catch (InvalidOperationException) { slots.Release(); if (quit) return; Thread.Sleep(200); continue; }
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
            while (!quit)
                try
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] q = udp.Receive(ref from);
                    if (q.Length != 20 || !Local(from.Address) || Encoding.ASCII.GetString(q, 0, 4) != "NRLQ") continue;
                    byte[] head = { (byte)'N', (byte)'R', (byte)'L', (byte)'A' };
                    byte[] a = Join(head, Mac(keys.Mac, head, q.Skip(4).ToArray()));
                    udp.Send(a, a.Length, from);
                }
                catch (SocketException) { Thread.Sleep(50); } catch (ObjectDisposedException) { return; }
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
}
