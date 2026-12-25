// Телефон как веб-камера по кнопке в NeoRing. Канал \\.\pipe\NeoRing.PhoneWebcam: пока окно подключено, просим телефон показать камеру, отключилось: выключаем.
// NeoRing -> сюда: 'F' передняя, 'B' задняя. Отсюда: int32, младший байт первым. Больше нуля: длина и JPEG. -1 телефона нет, -2 ждём телефон, -3 отказ, -4 ошибка камеры.
// Телефон держит соединение типа 13. Ему: 0 проверка связи, 1 передняя, 2 задняя, 3 выключить. От него: 0 на связи, 1 и код 2, 3 или 4.
using System;
using System.IO;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace NeoRingLink
{
    static class Webcam
    {
        static readonly object gate = new object();
        static Channel phone; static TcpClient wire, stream;
        static byte want; static int status = -1; static long turn, frames; static byte[] frame;
        public static bool Wanted { get { lock (gate) return want != 0; } }
        static void Set(int s) { lock (gate) { status = s; turn++; Monitor.PulseAll(gate); } }
        static bool Send(Channel ch, byte op) { try { lock (ch) ch.Write(new[] { op }); return true; } catch (IOException) { } catch (ObjectDisposedException) { } return false; }

        public static void Wait(TcpClient c, Channel ch)
        {
            TcpClient old; byte now;
            lock (gate) { old = wire; wire = c; phone = ch; now = want; }
            if (old != null) old.Close();
            c.NoDelay = true; c.ReceiveTimeout = 90000; var end = new ManualResetEvent(false);
            new Thread(delegate() { while (!end.WaitOne(55000)) if (!Send(ch, 0)) { c.Close(); return; } }) { IsBackground = true }.Start();
            try
            {
                if (now != 0) Send(ch, now);
                while (true) { byte[] d = ch.Read(); if (d[0] == 1 && d.Length == 2 && d[1] >= 2 && d[1] <= 4 && Wanted) Set(-d[1]); }
            }
            finally
            {
                end.Set(); c.Close();
                lock (gate) if (wire == c) { wire = null; phone = null; if (stream == null) Set(-1); }
            }
        }
        public static void Stop() { lock (gate) { if (wire != null) wire.Close(); if (stream != null) stream.Close(); } }

        // Кадры приходят обычным соединением камеры, но только пока NeoRing их просит.
        public static void Begin(TcpClient c) { TcpClient old; lock (gate) { old = stream; stream = c; } if (old != null) old.Close(); }
        public static void Put(TcpClient c, byte[] jpeg) { lock (gate) if (stream == c && want != 0) { frame = jpeg; frames++; status = 0; Monitor.PulseAll(gate); } }
        public static void End(TcpClient c) { lock (gate) if (stream == c) { stream = null; if (status == 0) Set(phone == null ? -1 : -2); } }

        static void Want(byte w)
        {
            Channel ch;
            lock (gate) { if (want == w) return; ch = phone; Set(want == 0 || ch == null ? -1 : -2); want = w; frame = null; }
            if (ch != null) Send(ch, w == 0 ? (byte)3 : w);
        }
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
                        using (var p = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 1 << 20, sec)) { p.WaitForConnection(); Feed(p); }
                    }
                    catch (IOException) { Thread.Sleep(300); } catch (UnauthorizedAccessException) { Thread.Sleep(5000); }
            }) { IsBackground = true }.Start();
        }
        static void Feed(NamedPipeServerStream p)
        {
            bool open = true;
            var read = new Thread(delegate()
            {
                var b = new byte[1];
                try { while (p.Read(b, 0, 1) == 1) if (b[0] == 'F') Want(1); else if (b[0] == 'B') Want(2); }
                catch (IOException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
                lock (gate) { open = false; Monitor.PulseAll(gate); }
                try { p.Disconnect(); } catch (InvalidOperationException) { } catch (IOException) { } // освобождает и зависшую отправку
            }) { IsBackground = true };
            read.Start();
            try
            {
                long seen = frames, told = -1; int last = Environment.TickCount - 5000;
                while (true)
                {
                    byte[] d = null; int s;
                    lock (gate)
                    {
                        while (open && (frames == seen || frame == null) && (want == 0 || (status == 0 || turn == told) && Environment.TickCount - last < 2000)) Monitor.Wait(gate, 500);
                        if (!open) return;
                        if (frames != seen && frame != null) { seen = frames; d = frame; }
                        s = status == 0 ? -2 : status; told = turn;
                    }
                    p.Write(BitConverter.GetBytes(d == null ? s : d.Length), 0, 4); if (d != null) p.Write(d, 0, d.Length);
                    last = Environment.TickCount;
                }
            }
            catch (IOException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
            finally { Want(0); }
        }
    }
}
