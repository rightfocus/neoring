// Рабочие области NeoRing на телефоне. Файл Workspaces.txt тот же, что у NeoRing: тексты областей лежат рядом, в папке Chats.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace NeoRingLink
{
    // Сама NeoRing на этом компьютере.
    static class Desk
    {
        public static string Folder; // задаётся только при проверке
        public static string Exe()
        {
            foreach (Process p in Process.GetProcessesByName("NeoRing")) try { return p.MainModule.FileName; } catch (Exception) { }
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {
                string s = k == null ? null : k.GetValue("NeoRing") as string;
                var m = Regex.Match(s ?? "", "^\\s*(?:\"([^\"]+)\"|(.+?\\.exe))", RegexOptions.IgnoreCase);
                s = m.Groups[1].Value + m.Groups[2].Value;
                if (s.Length > 0 && File.Exists(s)) return s;
            }
            string near = Path.Combine(Store.Home, "NeoRing.exe");
            return File.Exists(near) ? near : null;
        }
        static int busy;
        // Показывает кольцо: оно открывается удержанием колёсика. Если NeoRing закрыта, сначала запускает её.
        public static void ShowRing()
        {
            if (Interlocked.Exchange(ref busy, 1) != 0) return;
            new Thread(delegate()
            {
                try
                {
                    if (Input.LogFile == null && Process.GetProcessesByName("NeoRing").Length == 0)
                    {
                        string exe = Exe(); if (exe == null) return;
                        Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe) }).WaitForInputIdle(8000);
                        Thread.Sleep(1200);
                    }
                    Input.Button(2, true); Thread.Sleep(320); Input.Button(2, false);
                }
                catch (Exception) { }
                finally { busy = 0; }
            }) { IsBackground = true }.Start();
        }
    }

    static class Spaces
    {
        const int Max = 12;
        // Те же значки, что в настройках NeoRing.
        const string Glyphs = "\uE774\uE8B7\uEC4F\uE893\uE722\uE77F\uE767\uE70B\uE72E\uE7FC\uE715\uE8BD\uE8EF\uE943\uE713\uE80F\uE734\uE714\uE896\uE7F4\uE7E8\uE8EA\uE719\uE91B\uE721\uE716\uE70F\uE787\uEB51";
        static readonly object gate = new object();
        class Space { public string Glyph, Name, Tail = "", Id; public List<string> Links = new List<string>(); } // Tail: место круга и номер области, их ведёт NeoRing

        public static string FilePath()
        {
            string d = Desk.Folder; if (d == null) { string e = Desk.Exe(); if (e == null) throw new Exception("NeoRing на компьютере не найдена"); d = Path.GetDirectoryName(e); }
            return Path.Combine(d, "Workspaces.txt");
        }
        static List<Space> Parse(byte[] d)
        {
            var l = new List<Space>();
            foreach (string line in new StreamReader(new MemoryStream(d), Encoding.UTF8).ReadToEnd().Split('\n').Select(x => x.TrimEnd('\r')))
            {
                var m = Regex.Match(line, @"^\[([0-9A-F]{4})\|(.*?)((?:\|-?\d{1,5};-?\d{1,5})?(?:\|([0-9a-f]{32}))?)\]$");
                if (m.Success) l.Add(new Space { Glyph = ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber)).ToString(), Name = m.Groups[2].Value, Tail = m.Groups[3].Value, Id = m.Groups[4].Success ? m.Groups[4].Value : null });
                else if (l.Count > 0 && line.Trim().Length > 0) l[l.Count - 1].Links.Add(line.Trim());
            }
            return l;
        }
        static void Save(string file, List<Space> l)
        {
            var b = new StringBuilder();
            foreach (Space s in l) { b.AppendFormat("[{0:X4}|{1}{2}]\r\n", (int)s.Glyph[0], s.Name.Replace('|', '/'), s.Tail); foreach (string x in s.Links) b.Append(x).Append("\r\n"); }
            string tmp = file + ".phone.tmp";
            File.WriteAllText(tmp, b.ToString(), Encoding.UTF8);
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }
        // ---- Тексты области: обычные файлы, первая строка служит названием ----
        static string Room(string file, string id) { return Path.Combine(Path.GetDirectoryName(file), "Chats", id); }
        static FileInfo[] Pages(string file, Space s)
        {
            string d = s.Id == null ? null : Path.Combine(Room(file, s.Id), "Тексты");
            return d == null || !Directory.Exists(d) ? new FileInfo[0] : new DirectoryInfo(d).GetFiles("*.txt").OrderByDescending(f => f.LastWriteTimeUtc).Take(20).ToArray();
        }
        static string Free(string dir, string name)
        {
            string b = Path.GetFileNameWithoutExtension(name), e = Path.GetExtension(name), p = Path.Combine(dir, name);
            for (int i = 2; File.Exists(p) || Directory.Exists(p); i++) p = Path.Combine(dir, b + " (" + i + ")" + e);
            return p;
        }
        static void AddText(string file, Space s, List<string> lines)
        {
            if (s.Id == null) { s.Id = Guid.NewGuid().ToString("N"); s.Tail += "|" + s.Id; }
            string d = Path.Combine(Room(file, s.Id), "Тексты"); Directory.CreateDirectory(d);
            File.WriteAllText(Free(d, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".txt"), string.Join("\r\n", lines), Encoding.UTF8);
        }
        // Как в NeoRing: сайт, программа, папка или файл. Остальное считается текстом.
        static bool Opens(string s)
        {
            s = Environment.ExpandEnvironmentVariables(s.Trim()); if (s.Length == 0) return false;
            if (Url(s) != null || s[0] == '"' || Regex.IsMatch(s, @"^([A-Za-z]:\\|\\\\|[A-Za-z][A-Za-z0-9+.\-]+:\S+$)")) return true;
            if (Regex.IsMatch(s, @"^\S+\.(exe|lnk|bat|cmd|msc|url)(\s|$)", RegexOptions.IgnoreCase)) return true;
            if (s.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || s.Contains(" ") || s.Contains("*") || s.Contains("?")) return false;
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) try { if (File.Exists(Path.Combine(d.Trim().Trim('"'), s + ".exe"))) return true; } catch (ArgumentException) { }
            using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + s + ".exe")) return k != null;
        }
        static string Url(string s)
        {
            s = s.Trim();
            if (!s.Contains("://"))
            {
                if (!Regex.IsMatch(s, @"^[\w-]+(\.[\w-]+)+([/?#:].*)?$") || Regex.IsMatch(s, @"^[^/?#]+\.(exe|lnk|bat|cmd|msc|url|txt|docx?|xlsx?|pdf)$", RegexOptions.IgnoreCase)) return null;
                s = "https://" + s;
            }
            Uri u;
            return Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") ? u.AbsoluteUri : null;
        }

        // Запрос: действие(1), отпечаток списка(16), затем номер(1) и для записи: значок, название, строки через \n.
        // 0 список, 1 записать (номер 255: новая), 2 удалить, 3 открыть на компьютере. Ответ всегда свежий список или [2], если он не менялся.
        public static byte[] Phone(byte[] q)
        {
            lock (gate)
            {
                string file = FilePath();
                byte[] d = File.Exists(file) ? File.ReadAllBytes(file) : new byte[0], known = q.Skip(1).Take(16).ToArray();
                bool same = Hash(file, d).SequenceEqual(known);
                if (q[0] == 0) return same ? new byte[] { 2 } : All(file, d);
                if (q[0] >= 4) return Look(file, d, same, q);
                if (!Remote.Allowed) throw new Exception("Управление выключено на компьютере");
                if (!same) throw new Exception("Компьютер уже изменил список. Повторите ещё раз");
                var l = Parse(d); int i = q[17];
                if (i >= l.Count && !(q[0] == 1 && i == 255)) throw new Exception("Компьютер не нашёл эту область");
                // Открывать нечего: показываем кольцо, вокруг него видны все области.
                if (q[0] == 3) { if (l[i].Links.Count == 0) Desk.ShowRing(); else Open(l[i]); return new byte[] { 2 }; }
                string gone = null;
                if (q[0] == 2) { gone = l[i].Id; l.RemoveAt(i); }
                else
                {
                    int at = 18; string glyph = Str(q, ref at), name = Str(q, ref at).Trim(), text = Str(q, ref at);
                    var links = text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                    if (glyph.Length != 1 || name.Length == 0 || name.Length > 30 || name.Any(char.IsControl)) throw new Exception("Компьютер не принял название: нужно от 1 до 30 знаков");
                    string odd = links.FirstOrDefault(x => x.StartsWith("[") || x.Any(char.IsControl) || Regex.IsMatch(x, "^https?://", RegexOptions.IgnoreCase) && Url(x) == null);
                    if (odd != null) throw new Exception("Компьютер не понял адрес: " + odd);
                    if (i == 255 && l.Count >= Max) throw new Exception("Компьютер хранит не больше " + Max + " областей");
                    var s = new Space { Glyph = glyph, Name = name, Links = links.Where(Opens).ToList() };
                    if (i != 255) { s.Tail = l[i].Tail; s.Id = l[i].Id; l[i] = s; } else l.Add(s);
                    var words = links.Where(x => !Opens(x)).ToList(); if (words.Count > 0) AddText(file, s, words);
                }
                Save(file, l);
                // Чаты и тексты удалённой области не стираются, а переносятся, как это делает NeoRing.
                if (gone != null && Directory.Exists(Room(file, gone))) { string bin = Room(file, "Удалённые"); Directory.CreateDirectory(bin); Directory.Move(Room(file, gone), Free(bin, gone)); }
                return All(file, File.ReadAllBytes(file));
            }
        }
        // 4 что лежит в области, 5 чат или текст, 6 файл из чата или самой области, 7 положить файл, 8 дать области номер, 9 убрать файл, 10 добавить текст, 11 открыть на компьютере, 12 исправить текст или своё сообщение.
        // Сначала область узнаётся по месту в списке, дальше по своему номеру.
        static byte[] Look(string file, byte[] d, bool same, byte[] q)
        {
            int at = 18; string id = Str(q, ref at), name = Str(q, ref at), part = Str(q, ref at); bool chat = q[at] != 0, small = q[at + 1] != 0;
            bool write = q[0] >= 7; if (write && !Remote.Allowed) throw new Exception("Управление выключено на компьютере");
            if (id.Length == 0 && !same) throw new Exception("Список областей изменился. Вернитесь назад и откройте область ещё раз");
            var l = Parse(d); Space s = id.Length > 0 ? l.FirstOrDefault(x => x.Id == id) : q[17] < l.Count ? l[q[17]] : null;
            // Пока файл ждал отправки, область могли удалить. Кладём к её удалённым вещам, чтобы ничего не пропало.
            if (s == null && q[0] == 7 && Regex.IsMatch(id, "^[0-9a-f]{32}$")) { Rooms.Put(Path.Combine(Room(file, "Удалённые"), id), part, q, at + 2); return new byte[] { 3 }; }
            if (s == null) throw new Exception("Компьютер не нашёл эту область");
            if ((q[0] == 7 || q[0] == 8) && s.Id == null) { s.Id = Guid.NewGuid().ToString("N"); s.Tail += "|" + s.Id; Save(file, l); }
            if (q[0] == 10) { bool had = s.Id != null; if (part.Trim().Length == 0) throw new Exception("Компьютер получил пустой текст"); AddText(file, s, part.Split('\n').Select(x => x.TrimEnd('\r')).ToList()); if (!had) Save(file, l); }
            if (q[0] == 11) { if (s.Links.Count == 0) Desk.ShowRing(); else Open(s); return new byte[] { 3 }; }
            string room = s.Id == null ? null : Room(file, s.Id); var m = new MemoryStream(); m.WriteByte(3);
            if (q[0] == 4) { Put(m, s.Id ?? ""); Put(m, string.Join("\n", s.Links)); Rooms.List(m, room, chat); return m.ToArray(); }
            if (q[0] == 8 || q[0] == 10) { Put(m, s.Id); return m.ToArray(); }
            if (q[0] == 7) { Rooms.Put(room, part, q, at + 2); return m.ToArray(); }
            if (q[0] == 9 && room != null) { Rooms.Drop(room, part); return m.ToArray(); }
            if (q[0] == 12 && room != null)
            {
                int k = at + 2, n = BitConverter.ToInt32(new[] { q[k + 3], q[k + 2], q[k + 1], q[k] }, 0), size = BitConverter.ToInt32(new[] { q[k + 7], q[k + 6], q[k + 5], q[k + 4] }, 0);
                if (size < 0 || size > q.Length - k - 8) throw new Exception("Компьютер не понял просьбу");
                Rooms.Edit(room, chat, name, n, Encoding.UTF8.GetString(q, k + 8, size), Encoding.UTF8.GetString(q, k + 8 + size, q.Length - k - 8 - size)); return m.ToArray();
            }
            if (room == null || q[0] > 6) throw new Exception("Компьютер не понял просьбу");
            byte[] r = q[0] == 5 ? Rooms.Read(room, chat, name) : Rooms.FileOf(room, name, part, small);
            m.Write(r, 0, r.Length); return m.ToArray();
        }
        static byte[] Hash(string file, byte[] d) { return Hash(d.Concat(Encoding.UTF8.GetBytes(string.Concat(Parse(d).SelectMany(s => Pages(file, s)).Select(f => f.FullName + f.Length + "/" + f.LastWriteTimeUtc.Ticks)))).ToArray()); }
        static byte[] Hash(byte[] d) { using (var h = SHA256.Create()) return h.ComputeHash(d).Take(16).ToArray(); }
        static string Str(byte[] b, ref int at) { int n = b[at] << 8 | b[at + 1]; string s = Encoding.UTF8.GetString(b, at + 2, n); at += 2 + n; return s; }
        static void Put(Stream m, byte[] b) { m.WriteByte((byte)(b.Length >> 8)); m.WriteByte((byte)b.Length); m.Write(b, 0, b.Length); }
        static void Put(Stream m, string s) { Put(m, Encoding.UTF8.GetBytes(s)); }

        static byte[] All(string file, byte[] d)
        {
            var l = Parse(d).Take(Max).ToList(); var m = new MemoryStream();
            m.WriteByte(1); m.Write(Hash(file, d), 0, 16); m.WriteByte((byte)(Remote.Allowed ? 1 : 0)); m.WriteByte((byte)l.Count);
            foreach (Space s in l) { Put(m, s.Glyph); Put(m, s.Name); Put(m, string.Join("\n", s.Links)); }
            // Шрифта со значками Windows на телефоне нет, поэтому отправляем картинки.
            string g = new string((Glyphs + string.Concat(l.Select(s => s.Glyph))).Distinct().ToArray());
            m.WriteByte((byte)g.Length);
            foreach (char c in g) { Put(m, c.ToString()); Put(m, Icon(c)); }
            foreach (Space s in l)
            {
                var t = Pages(file, s); m.WriteByte((byte)t.Length);
                foreach (FileInfo f in t) { string x = File.ReadAllText(f.FullName, Encoding.UTF8).Trim(); Put(m, x.Length > 4000 ? x.Substring(0, 4000) + "…" : x); }
            }
            return m.ToArray();
        }
        static readonly Dictionary<char, byte[]> icons = new Dictionary<char, byte[]>();
        static byte[] Icon(char c)
        {
            byte[] r;
            if (icons.TryGetValue(c, out r)) return r;
            using (var b = new Bitmap(96, 96, PixelFormat.Format32bppArgb)) using (var g = Graphics.FromImage(b)) using (var f = new Font("Segoe MDL2 Assets", 76, GraphicsUnit.Pixel))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var c0 = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(c.ToString(), f, Brushes.White, new RectangleF(0, 0, 96, 96), c0);
                var m = new MemoryStream(); b.Save(m, ImageFormat.Png);
                return icons[c] = m.ToArray();
            }
        }

        static void Start(string file, string args) { if (Input.LogFile != null) { File.AppendAllText(Input.LogFile, "open " + file + " " + args + "\r\n"); return; } Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true }); }
        // Открывает так же, как NeoRing: сайты вместе в новом окне браузера, остальное по отдельности.
        static void Open(Space s)
        {
            var urls = s.Links.Select(Url).Where(x => x != null).ToList(); var bad = new List<string>();
            if (urls.Count > 0) try { Browse(urls); } catch (Exception) { bad.Add("сайты"); }
            foreach (string l in s.Links.Where(x => Url(x) == null))
                try
                {
                    string t = Environment.ExpandEnvironmentVariables(l); int e = t[0] == '"' ? t.IndexOf('"', 1) : -1, sp = t.IndexOf(' ');
                    if (e > 0) Start(t.Substring(1, e - 1), t.Substring(e + 1).Trim());
                    else if (sp < 0 || File.Exists(t) || Directory.Exists(t)) Start(t, "");
                    else Start(t.Substring(0, sp), t.Substring(sp + 1));
                }
                catch (Exception) { bad.Add(l); }
            if (bad.Count > 0) throw new Exception("Компьютер не открыл: " + string.Join(", ", bad));
        }
        static void Browse(List<string> urls)
        {
            string exe = null;
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice"))
            {
                string id = k == null ? null : k.GetValue("ProgId") as string;
                if (id != null) using (var c = Registry.ClassesRoot.OpenSubKey(id + @"\shell\open\command"))
                    { var m = Regex.Match(c == null ? "" : c.GetValue(null) as string ?? "", "^\"([^\"]+)\""); if (m.Success && File.Exists(m.Groups[1].Value)) exe = m.Groups[1].Value; }
            }
            string b = exe == null ? "" : Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            if (new[] { "chrome", "msedge", "brave", "vivaldi", "opera", "browser", "chromium" }.Contains(b)) Start(exe, "--new-window " + string.Join(" ", urls.Select(x => "\"" + x + "\"")));
            else foreach (string x in urls) Start(x, "");
        }
    }
}
