// Доступ с телефона через интернет. Компьютер сам подключается к серверу (VDS) по SSH, поэтому роутер настраивать не нужно.
// На сервере на время работы запускается маленькая пересылка: порт 47800 -> туннель -> этот компьютер. Сервер видит только шифрованные данные.
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace NeoRingLink
{
    static class Tunnel
    {
        public static int Port = 47800, LocalPort;
        public static volatile bool On; static volatile bool quit; static string testAddress;
        public static Action<string> Changed = delegate { };
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static readonly object gate = new object(); static Process ssh;
        static string Flag { get { return Path.Combine(Store.Home, "NeoRingLink.internet"); } }

        // Адрес, который телефон запоминает при связи дома.
        public static string Address { get { return !On || !Vds.Ready ? "" : testAddress ?? Vds.Host + ":" + Port; } }
        public static void Test(string address) { if (string.IsNullOrEmpty(address)) return; testAddress = address; Port = int.Parse(address.Split(':')[1]); }
        public static void Start() { On = File.Exists(Flag); new Thread(Loop) { IsBackground = true }.Start(); }
        public static void Set(bool on) { if (on) File.WriteAllText(Flag, ""); else File.Delete(Flag); On = on; Restart(); }
        public static void Restart() { On = File.Exists(Flag); Kill(); wake.Set(); }
        public static void Pause() { On = false; Kill(); }
        public static void Stop() { quit = true; Kill(); }
        static void Kill() { lock (gate) if (ssh != null) try { ssh.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }

        // Скрипт живёт, пока получает строку раз в 15 секунд: если компьютер пропал, порт на сервере закроется сам.
        // Правило брандмауэра временное и убирается при выходе. Уже открытый порт не трогаем.
        const string Py = @"
import asyncio,os,sys,threading,time
P,R=int(sys.argv[1]),int(sys.argv[2])
seen=time.time(); live=0
def beat():
    global seen
    while os.read(0,64): seen=time.time()
    seen=0
async def pipe(r,w):
    try:
        while True:
            d=await asyncio.wait_for(r.read(65536),120)
            if not d: break
            w.write(d); await w.drain()
    except Exception: pass
    try: w.write_eof()
    except Exception: pass
async def serve(r,w):
    global live
    if live>=12: w.close(); return
    live+=1; b=None
    try:
        a,b=await asyncio.wait_for(asyncio.open_connection('127.0.0.1',R),5)
        await asyncio.gather(pipe(r,b),pipe(a,w))
    except Exception: pass
    finally:
        live-=1; w.close()
        if b: b.close()
async def main():
    try: s=await asyncio.start_server(serve,'0.0.0.0',P)
    except OSError: print('NEORING-BUSY',flush=True); return
    threading.Thread(target=beat,daemon=True).start()
    print('NEORING-READY',flush=True)
    while time.time()-seen<45: await asyncio.sleep(1)
    os._exit(0)
asyncio.run(main())
";
        const string Sh = @"
P=@PORT; R=@REMOTE; F=
command -v python3 >/dev/null 2>&1 || { echo NEORING-NOPYTHON; exit 1; }
end() { [ -n ""$F"" ] && firewall-cmd -q --remove-port=$P/tcp; F=; }
trap end EXIT; trap 'end; exit 1' HUP TERM INT
if command -v firewall-cmd >/dev/null 2>&1 && firewall-cmd -q --state 2>/dev/null && ! firewall-cmd -q --query-port=$P/tcp; then
  firewall-cmd -q --add-port=$P/tcp && F=1 || echo NEORING-FIREWALL
fi
python3 -c ""$(echo @PY | base64 -d)"" $P $R
";
        static string B64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s.Replace("\r", "").Trim() + "\n")); }

        static void Loop()
        {
            while (!quit)
            {
                if (!On || !Vds.Ready) { Changed(On ? "Войдите на сервер, чтобы связь через интернет заработала." : ""); wake.WaitOne(); continue; }
                string why;
                try { why = Once(); } catch (Exception ex) { why = ex.Message; }
                if (quit) return;
                if (On && Vds.Ready) { Changed(why + " Повторю через 15 секунд."); wake.WaitOne(15000); }
            }
        }
        static string Once()
        {
            Changed("Подключаюсь к серверу " + Vds.Host + "…");
            var rnd = new byte[2]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(rnd);
            int remote = 20000 + (rnd[0] << 8 | rnd[1]) % 12000; // только внутри сервера, каждый раз новый: прежний мог ещё не освободиться
            string sh = Sh.Replace("@PORT", Port.ToString()).Replace("@REMOTE", remote.ToString()).Replace("@PY", B64(Py));
            var si = Vds.Long("-o ExitOnForwardFailure=yes -R 127.0.0.1:" + remote + ":127.0.0.1:" + LocalPort, "sh -c \"$(echo " + B64(sh) + " | base64 -d)\"");
            if (si == null) return "Сначала войдите на сервер.";
            string said = ""; bool firewall = false; var err = new StringBuilder();
            using (var p = new Process { StartInfo = si })
            {
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (err) if (err.Length < 2000) err.Append(e.Data).Append('\n'); };
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    if (e.Data == "NEORING-FIREWALL") firewall = true;
                    if (e.Data == "NEORING-BUSY") said = "Порт " + Port + " на сервере занят.";
                    if (e.Data == "NEORING-NOPYTHON") said = "На сервере нет программы python3, без неё связь не построить.";
                    if (e.Data == "NEORING-READY") ThreadPool.QueueUserWorkItem(delegate { Changed(Probe(firewall)); });
                };
                lock (gate) { if (quit || !On) return ""; p.Start(); ssh = p; }
                try
                {
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    while (!p.WaitForExit(15000))
                        try { p.StandardInput.Write("\n"); p.StandardInput.Flush(); } catch (IOException) { }
                    p.WaitForExit();
                }
                finally { lock (gate) ssh = null; }
            }
            string e2; lock (err) e2 = err.ToString();
            return said.Length > 0 ? said : e2.Contains("denied") || e2.Contains("verification") || e2.Contains("IDENTIFICATION") ? Vds.Human(e2) : "Связь с сервером прервалась.";
        }
        // Проверяем порт снаружи: у хостинга может быть свой брандмауэр.
        static string Probe(bool firewall)
        {
            string host = Vds.Host;
            try
            {
                using (var c = new TcpClient())
                    if (c.BeginConnect(host, Port, null, null).AsyncWaitHandle.WaitOne(6000) && c.Connected)
                        return "Работает через " + host + ". Теперь дома один раз нажмите «Подключить» на телефоне.";
            }
            catch (SocketException) { }
            return "Сервер подключён, но порт " + Port + " закрыт " + (firewall ? "брандмауэром сервера" : "снаружи, проверьте брандмауэр в панели хостинга") + ".";
        }
    }
}
