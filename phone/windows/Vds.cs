// Действия на сервере (VDS) через ssh.exe, встроенный в Windows.
// Данные для входа остаются на этом компьютере и зашифрованы под учётной записью Windows. Телефон их не получает.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NeoRingLink
{
    class Act { public string Id, Name, Cmd; public bool Ask; }

    static class Vds
    {
        public static string Host = "", User = "", KeyFile = ""; public static int Port = 22; static string secret = "";
        public static readonly List<Act> Acts = new List<Act>();
        static readonly object gate = new object();
        static readonly SemaphoreSlim one = new SemaphoreSlim(2);
        static string F(string ext) { return Path.Combine(Store.Home, "NeoRingLink." + ext); }
        static string Tool(string n) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH", n + ".exe"); }
        public static bool Ready { get { return Host.Length > 0; } }

        static Act A(string n, bool ask, string c) { return new Act { Id = Guid.NewGuid().ToString("N"), Name = n, Ask = ask, Cmd = c }; }
        public static void Load()
        {
            lock (gate)
            {
                if (File.Exists(F("server")))
                    try
                    {
                        string[] s = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(F("server")), null, DataProtectionScope.CurrentUser)).Split('\n');
                        Host = s[0]; Port = int.Parse(s[1]); User = s[2]; KeyFile = s[3]; secret = s[4];
                    }
                    catch (Exception) { Host = ""; } // файл с другого компьютера: нужно войти заново
                Acts.Clear();
                if (File.Exists(F("actions")))
                    foreach (string l in File.ReadAllLines(F("actions"), Encoding.UTF8))
                    {
                        string[] p = l.Split('\t');
                        if (p.Length == 4) Acts.Add(new Act { Id = p[0], Ask = p[1] == "1", Name = Un(p[2]), Cmd = Un(p[3]) });
                    }
                else
                    Acts.AddRange(new[] {
                        A("Состояние", false, "uptime\nfree -h\ndf -h /"),
                        A("Что нагружает", false, "ps aux --sort=-%cpu | head -n 12"),
                        A("Сбои служб", false, "systemctl --failed --no-pager"),
                        A("Последние ошибки", false, "journalctl -p err -n 30 --no-pager"),
                        A("Docker", false, "docker ps --format 'table {{.Names}}\\t{{.Status}}'"),
                        A("Перезагрузить", true, "if [ \"$(id -u)\" = 0 ]; then reboot; else sudo -n reboot; fi") });
            }
        }
        static string Esc(string s) { return s.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n").Replace("\t", "\\t"); }
        static string Un(string s) { return Regex.Replace(s, @"\\(.)", m => m.Groups[1].Value == "n" ? "\n" : m.Groups[1].Value == "t" ? "\t" : m.Groups[1].Value); }
        static void Write(string ext, byte[] d) { string f = F(ext), t = f + ".tmp"; File.WriteAllBytes(t, d); if (File.Exists(f)) File.Replace(t, f, null); else File.Move(t, f); }
        static void SaveActs() { Write("actions", Encoding.UTF8.GetBytes(string.Join("\r\n", Acts.Select(a => a.Id + "\t" + (a.Ask ? "1" : "0") + "\t" + Esc(a.Name) + "\t" + Esc(a.Cmd))))); }

        public static void Put(string id, string name, string cmd, bool ask)
        {
            name = name.Trim(); cmd = cmd.Replace("\r", "").Trim();
            if (name.Length == 0 || cmd.Length == 0) throw new Exception("Заполните название и команду");
            if (name.Length > 60 || cmd.Length > 4000) throw new Exception("Слишком длинное действие");
            lock (gate)
            {
                Act a = Acts.FirstOrDefault(x => x.Id == id);
                if (a == null) { if (Acts.Count >= 100) throw new Exception("Действий уже 100"); Acts.Add(a = new Act { Id = Guid.NewGuid().ToString("N") }); }
                a.Name = name; a.Cmd = cmd; a.Ask = ask; SaveActs();
            }
        }
        public static void Delete(string id) { lock (gate) { Acts.RemoveAll(x => x.Id == id); SaveActs(); } }
        public static List<Act> All() { lock (gate) return Acts.Select(a => new Act { Id = a.Id, Name = a.Name, Cmd = a.Cmd, Ask = a.Ask }).ToList(); }
        public static void Forget() { lock (gate) { Host = User = KeyFile = secret = ""; File.Delete(F("server")); } Tunnel.Restart(); }

        // ---- ssh ----
        // Программа ssh спрашивает пароль, запуская нас ещё раз с переменной NEORING_ASK. В ней он зашифрован DPAPI.
        public static bool AnswerSsh(string[] args)
        {
            string blob = Environment.GetEnvironmentVariable("NEORING_ASK");
            if (blob == null) return false;
            string q = string.Join(" ", args).ToLowerInvariant();
            if (q.Contains("password") || q.Contains("passphrase"))
            {
                byte[] b = ProtectedData.Unprotect(Convert.FromBase64String(blob), null, DataProtectionScope.CurrentUser);
                using (Stream o = Console.OpenStandardOutput()) { o.Write(b, 0, b.Length); o.WriteByte(10); }
            }
            else Environment.ExitCode = 1; // на другие вопросы не отвечаем
            return true;
        }
        static void Secret(ProcessStartInfo si, string pass)
        {
            if (pass == null) return;
            si.EnvironmentVariables["SSH_ASKPASS"] = Store.Exe; si.EnvironmentVariables["SSH_ASKPASS_REQUIRE"] = "force"; si.EnvironmentVariables["DISPLAY"] = "neoring";
            si.EnvironmentVariables["NEORING_ASK"] = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(pass), null, DataProtectionScope.CurrentUser));
        }
        static int Exec(string file, string args, string input, string pass, int seconds, out string output)
        {
            var si = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            Secret(si, pass);
            var sb = new StringBuilder(); object g = new object();
            DataReceivedEventHandler add = delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (g) if (sb.Length < 200000) sb.Append(e.Data).Append('\n'); };
            using (var p = new Process { StartInfo = si })
            {
                p.OutputDataReceived += add; p.ErrorDataReceived += add;
                p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                try { byte[] b = Encoding.UTF8.GetBytes(input ?? ""); p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.Close(); } catch (IOException) { }
                bool done = p.WaitForExit(seconds * 1000);
                if (done) p.WaitForExit(); else try { p.Kill(); } catch (InvalidOperationException) { }
                lock (g) output = Regex.Replace(sb.ToString(), "\x1B\\[[0-9;?]*[A-Za-z]", "").TrimEnd();
                if (!done) { output += "\n[Прошло " + seconds + " секунд, жду дальше не буду. На сервере команда могла продолжить работу.]"; return -1; }
                return p.ExitCode;
            }
        }
        static string Args(string host, int port, string user, string key)
        {
            return "-F none -T -p " + port + " -l " + user + " -o ConnectTimeout=10 -o StrictHostKeyChecking=yes -o UserKnownHostsFile=\"\\\"" + F("hosts").Replace('\\', '/') + "\\\"\" -o GlobalKnownHostsFile=none -o UpdateHostKeys=no"
                + " -o NumberOfPasswordPrompts=1 -o ServerAliveInterval=10 -o ForwardAgent=no"
                + (key.Length > 0 ? " -o IdentitiesOnly=yes -i \"" + key + "\"" : " -o PubkeyAuthentication=no");
        }
        // Долгое соединение для туннеля. null: на сервер не вошли.
        public static ProcessStartInfo Long(string options, string command)
        {
            string h, u, k, s; int port;
            lock (gate) { h = Host; u = User; k = KeyFile; s = secret; port = Port; }
            if (h.Length == 0) return null;
            var si = new ProcessStartInfo(Tool("ssh"), Args(h, port, u, k) + " " + options + " " + h + " \"" + command.Replace("\"", "\\\"") + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            Secret(si, s);
            return si;
        }
        static string Ssh(string host, int port, string user, string key, string pass, string script, int seconds, out int code)
        {
            string a = Args(host, port, user, key) + " -o ClearAllForwardings=yes " + host + " sh -s";
            string o; code = Exec(Tool("ssh"), a, script.Replace("\r", "") + "\n", pass, seconds, out o);
            return o;
        }
        public static void Check(string host, string port, string user, string key)
        {
            int n;
            if (!File.Exists(Tool("ssh"))) throw new Exception("В Windows не установлен клиент OpenSSH. Включите его: Параметры → Система → Дополнительные компоненты.");
            if (!Regex.IsMatch(host, @"^[A-Za-z0-9]([A-Za-z0-9.:-]{0,253})$")) throw new Exception("Проверьте адрес сервера.");
            if (!int.TryParse(port, out n) || n < 1 || n > 65535) throw new Exception("Порт — число от 1 до 65535, обычно 22.");
            if (!Regex.IsMatch(user, @"^[A-Za-z0-9_][A-Za-z0-9_.-]{0,63}$")) throw new Exception("Проверьте логин.");
            if (key.Length > 0 && (key.Contains("\"") || !File.Exists(key))) throw new Exception("Файл ключа не найден.");
        }
        // Ключ сервера до входа: его отпечаток подтверждает человек, иначе пароль можно отдать подставному серверу.
        public static string Scan(string host, int port, out string print)
        {
            // Не ssh-keyscan: версия из Windows не умеет договариваться с новыми серверами. Вход здесь не выполняется, ssh только запоминает ключ.
            string o, tmp = Path.Combine(Path.GetTempPath(), "neoring-" + Guid.NewGuid().ToString("N")), text = "";
            try
            {
                Exec(Tool("ssh"), "-F none -T -p " + port + " -l neoring -o ConnectTimeout=10 -o StrictHostKeyChecking=accept-new -o UserKnownHostsFile=\"\\\"" + tmp.Replace('\\', '/') + "\\\"\" -o GlobalKnownHostsFile=none -o UpdateHostKeys=no -o HashKnownHosts=no"
                    + " -o PreferredAuthentications=none -o PubkeyAuthentication=no -o BatchMode=yes " + host + " exit", null, null, 25, out o);
                if (File.Exists(tmp)) text = File.ReadAllText(tmp);
            }
            finally { File.Delete(tmp); }
            string[] keys = text.Replace("\r", "").Split('\n').Where(x => Regex.IsMatch(x, @"^\S+ (ssh|ecdsa)-\S+ [A-Za-z0-9+/=]+$")).ToArray();
            if (keys.Length == 0) throw new Exception("Сервер не отвечает по SSH. Проверьте адрес и порт.");
            print = string.Join("\n", keys.Select(k =>
            {
                string[] p = k.Split(' ');
                using (var h = SHA256.Create()) return p[1] + "  SHA256:" + Convert.ToBase64String(h.ComputeHash(Convert.FromBase64String(p[2]))).TrimEnd('=');
            }));
            return string.Join("\n", keys) + "\n";
        }
        public static bool Trusted(string scan)
        {
            if (!File.Exists(F("hosts"))) return false;
            var old = File.ReadAllLines(F("hosts")); return scan.Split('\n').Any(k => k.Length > 0 && old.Contains(k));
        }
        public static void Trust(string scan) { File.WriteAllText(F("hosts"), scan); }
        public static void Login(string host, int port, string user, string key, string pass)
        {
            int code; string o = Ssh(host, port, user, key, pass, "echo neoring-ok", 30, out code);
            if (code != 0 || !o.Contains("neoring-ok")) throw new Exception(Human(o));
            lock (gate)
            {
                Host = host; Port = port; User = user; KeyFile = key; secret = pass;
                Write("server", ProtectedData.Protect(Encoding.UTF8.GetBytes(string.Join("\n", host, port.ToString(), user, key, pass)), null, DataProtectionScope.CurrentUser));
            }
            Tunnel.Restart();
        }
        public static string Human(string o)
        {
            if (o.Contains("Permission denied")) return "Сервер не принял логин, пароль или ключ.";
            if (o.Contains("Host key verification failed") || o.Contains("HOST IDENTIFICATION")) return "Ключ сервера изменился. Войдите заново в NeoRingLink и сверьте отпечаток.";
            if (o.Contains("timed out") || o.Contains("refused") || o.Contains("resolve hostname") || o.Contains("unreachable")) return "Сервер не отвечает.";
            return "Не удалось войти: " + (o.Length > 300 ? o.Substring(0, 300) : o);
        }
        public static string Run(string id)
        {
            Act a; string h, u, k, s; int port, code;
            lock (gate) { a = Acts.FirstOrDefault(x => x.Id == id); h = Host; u = User; k = KeyFile; s = secret; port = Port; }
            if (a == null) throw new Exception("Действие удалено, обновите список");
            if (h.Length == 0) throw new Exception("Сначала войдите на сервер в NeoRingLink на компьютере");
            if (!one.Wait(0)) throw new Exception("Уже выполняются два действия, подождите");
            try
            {
                string o = Ssh(h, port, u, k, s, a.Cmd, 60, out code);
                if (code == 255) return o.Length == 0 || a.Ask ? "Связь с сервером закрылась.\n" + o : Human(o);
                if (o.Length > 60000) o = "[Показан конец вывода]\n" + o.Substring(o.Length - 60000);
                return (o.Length == 0 ? "Готово, сервер ничего не ответил." : o) + (code > 0 ? "\n[Код завершения: " + code + "]" : "");
            }
            finally { one.Release(); }
        }

        // Запрос с телефона: 1 список; 2 выполнить id; 3 сохранить id, название, команда, спрашивать; 4 удалить id. Строки: длина(2) и UTF-8.
        public static byte[] Phone(byte[] p)
        {
            int at = 1;
            Func<string> next = delegate { int n = p[at] << 8 | p[at + 1]; string s = Encoding.UTF8.GetString(p, at + 2, n); at += 2 + n; return s; };
            var m = new MemoryStream(); m.WriteByte(1);
            Action<string> str = delegate(string s) { byte[] b = Encoding.UTF8.GetBytes(s); m.WriteByte((byte)(b.Length >> 8)); m.WriteByte((byte)b.Length); m.Write(b, 0, b.Length); };
            if (p[0] == 2) { byte[] b = Encoding.UTF8.GetBytes(Run(next())); m.Write(b, 0, b.Length); return m.ToArray(); }
            if (p[0] == 3) { string id = next(), n = next(), c = next(); Put(id, n, c, p[at] != 0); }
            if (p[0] == 4) Delete(next());
            str(Ready ? User + "@" + Host : "");
            foreach (Act a in All()) { str(a.Id); str(a.Name); str(a.Cmd); m.WriteByte((byte)(a.Ask ? 1 : 0)); }
            return m.ToArray();
        }
    }

    class ServerWindow : Window
    {
        static Brush Br(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }
        static readonly Brush Cy = Br(0x22, 0xE6, 0xFF), Soft = Br(0xD8, 0xF6, 0xFF), Dim = Br(0x8F, 0xB4, 0xC8), Dark = Br(0x11, 0x1A, 0x2B), Mg = Br(0xFF, 0x3D, 0xA8);
        readonly TextBlock state = new TextBlock { Foreground = Cy, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        readonly TextBox host = Box(), port = Box(), user = Box(), key = Box(), name = Box(), cmd = Box(), output = Box();
        readonly PasswordBox pass = new PasswordBox { Background = Dark, Foreground = Brushes.White, BorderBrush = Dim, Padding = new Thickness(6), CaretBrush = Cy };
        readonly CheckBox ask = new CheckBox { Content = "Спрашивать перед запуском", Foreground = Soft, Margin = new Thickness(0, 8, 0, 0) };
        readonly ListBox list = new ListBox { Background = Dark, Foreground = Soft, BorderBrush = Dim, Height = 170 };

        static TextBox Box() { return new TextBox { Background = Dark, Foreground = Brushes.White, BorderBrush = Dim, CaretBrush = Cy, Padding = new Thickness(6) }; }
        static Button Btn(string s, Brush edge, Action a) { var b = new Button { Content = s, Foreground = Brushes.White, Background = Dark, BorderBrush = edge, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 10, 10, 0) }; b.Click += delegate { a(); }; return b; }
        static void Put(Panel p, string label, Control c) { p.Children.Add(new TextBlock { Text = label, Foreground = Dim, FontSize = 12, Margin = new Thickness(0, 8, 0, 3) }); System.Windows.Automation.AutomationProperties.SetName(c, label); p.Children.Add(c); }
        static StackPanel Line(params UIElement[] e) { var s = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in e) s.Children.Add(x); return s; }

        public ServerWindow()
        {
            Title = "NeoRing: сервер"; Background = Br(9, 13, 24); Width = 880; Height = 640; MinWidth = 700; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterScreen; FontFamily = new FontFamily("Bahnschrift, Segoe UI"); FontSize = 14;
            var left = new StackPanel { Width = 290, Margin = new Thickness(20) };
            left.Children.Add(new TextBlock { Text = "Вход на сервер", Foreground = Brushes.White, FontSize = 20 });
            Put(left, "Адрес (IP или домен)", host); Put(left, "Порт", port); Put(left, "Логин", user); Put(left, "Пароль (или фраза от ключа)", pass); Put(left, "Файл SSH-ключа, если входите по ключу", key);
            left.Children.Add(Line(Btn("Войти", Mg, SignIn), Btn("Выйти", Cy, SignOut)));
            left.Children.Add(state);
            left.Children.Add(new TextBlock { Text = "Пароль хранится только на этом компьютере в зашифрованном виде. На телефон он не передаётся.", Foreground = Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });

            cmd.AcceptsReturn = true; cmd.Height = 80; cmd.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; cmd.FontFamily = output.FontFamily = new FontFamily("Consolas");
            output.IsReadOnly = true; output.VerticalScrollBarVisibility = output.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto; output.MinHeight = 90; output.Margin = new Thickness(0, 10, 0, 0);
            var top = new StackPanel();
            top.Children.Add(new TextBlock { Text = "Действия", Foreground = Brushes.White, FontSize = 20, Margin = new Thickness(0, 0, 0, 8) });
            top.Children.Add(list); Put(top, "Название", name); Put(top, "Команда для сервера", cmd); top.Children.Add(ask);
            top.Children.Add(Line(Btn("Выполнить", Mg, Execute), Btn("Сохранить", Cy, delegate { Save(true); }), Btn("Добавить новое", Cy, delegate { Save(false); }), Btn("Удалить", Cy, Remove)));
            var right = new DockPanel { Margin = new Thickness(0, 20, 20, 20) }; DockPanel.SetDock(top, Dock.Top); right.Children.Add(top); right.Children.Add(output);
            var root = new DockPanel(); DockPanel.SetDock(left, Dock.Left); root.Children.Add(left); root.Children.Add(right); Content = root;

            host.Text = Vds.Host; port.Text = Vds.Port.ToString(); user.Text = Vds.User; key.Text = Vds.KeyFile;
            state.Text = Vds.Ready ? "Вход выполнен: " + Vds.User + "@" + Vds.Host : "Вход не выполнен.";
            list.SelectionChanged += delegate { var a = Sel(); if (a != null) { name.Text = a.Name; cmd.Text = a.Cmd; ask.IsChecked = a.Ask; } };
            Activated += delegate { Fill(); }; // список мог измениться с телефона
            Fill();
        }
        Act Sel() { var i = list.SelectedItem as ListBoxItem; return i == null ? null : (Act)i.Tag; }
        void Fill()
        {
            var a = Sel(); var all = Vds.All(); string was = a == null ? null : a.Id;
            if (list.Items.Count == all.Count && list.Items.Cast<ListBoxItem>().Select(x => (Act)x.Tag).Zip(all, (x, y) => x.Id == y.Id && x.Name == y.Name && x.Cmd == y.Cmd && x.Ask == y.Ask).All(x => x)) return;
            list.Items.Clear();
            foreach (Act x in all) list.Items.Add(new ListBoxItem { Content = x.Name, Tag = x, Padding = new Thickness(8, 5, 8, 5), IsSelected = x.Id == was });
        }
        async void SignIn()
        {
            string h = host.Text.Trim(), po = port.Text.Trim(), u = user.Text.Trim(), k = key.Text.Trim().Trim('"'), pw = pass.Password;
            try
            {
                Vds.Check(h, po, u, k); int n = int.Parse(po); string print = null;
                state.Text = "Подключаюсь…"; IsEnabled = false;
                string scan = await Task.Run(() => Vds.Scan(h, n, out print));
                if (!Vds.Trusted(scan))
                {
                    if (MessageBox.Show(this, "Отпечаток ключа сервера " + h + ":\n\n" + print + "\n\nСверьте его с панелью вашего хостинга, если он там указан. Доверять этому серверу?", "Первое подключение", MessageBoxButton.YesNo) != MessageBoxResult.Yes) { state.Text = "Вход отменён."; return; }
                    Vds.Trust(scan);
                }
                await Task.Run(() => Vds.Login(h, n, u, k, pw));
                pass.Clear(); state.Text = "Вход выполнен: " + u + "@" + h;
            }
            catch (Exception ex) { state.Text = ex.Message; }
            finally { IsEnabled = true; }
        }
        void SignOut() { try { Vds.Forget(); pass.Clear(); state.Text = "Данные для входа удалены с этого компьютера."; } catch (Exception ex) { state.Text = ex.Message; } }
        void Save(bool same)
        {
            try { var a = Sel(); Vds.Put(same && a != null ? a.Id : "", name.Text, cmd.Text, ask.IsChecked == true); Fill(); output.Text = "Действие сохранено, на телефоне оно тоже появится."; }
            catch (Exception ex) { output.Text = ex.Message; }
        }
        void Remove()
        {
            var a = Sel(); if (a == null) return;
            if (MessageBox.Show(this, "Удалить действие «" + a.Name + "»?", "NeoRing", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try { Vds.Delete(a.Id); Fill(); } catch (Exception ex) { output.Text = ex.Message; }
        }
        async void Execute()
        {
            var a = Sel(); if (a == null) { output.Text = "Выберите действие в списке."; return; }
            if (a.Ask && MessageBox.Show(this, "Выполнить «" + a.Name + "» на сервере " + Vds.Host + "?", "NeoRing", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            output.Text = "Выполняю «" + a.Name + "»…";
            try { output.Text = await Task.Run(() => Vds.Run(a.Id)); } catch (Exception ex) { output.Text = ex.Message; }
        }
    }
}
