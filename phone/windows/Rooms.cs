// Содержимое рабочей области для телефона: чаты, тексты и файлы из папки Chats рядом с NeoRing. Чаты и тексты только читаются.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

namespace NeoRingLink
{
    static class Rooms
    {
        // Те же имена, что в chat.json у NeoRing. Лишние поля пропускаются.
        class Message { public bool Mine { get; set; } public string Text { get; set; } public string At { get; set; } public List<string> Files { get; set; } }
        class Session { public string Title { get; set; } public string Who { get; set; } public List<Message> Messages { get; set; } }

        static byte[] Bytes(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); } }
        static string Text(string f) { return new StreamReader(new MemoryStream(Bytes(f)), Encoding.UTF8).ReadToEnd(); }
        static string Short(string s) { s = Regex.Replace(s ?? "", @"\s+", " ").Trim(); return s.Length > 120 ? s.Substring(0, 120) + "…" : s; }
        static void Put(Stream m, string s) { byte[] b = Encoding.UTF8.GetBytes(s); m.WriteByte((byte)(b.Length >> 8)); m.WriteByte((byte)b.Length); m.Write(b, 0, b.Length); }
        static void Put(Stream m, long v, int bytes) { for (int i = bytes - 1; i >= 0; i--) m.WriteByte((byte)(v >> i * 8)); }
        static long Ms(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1)).TotalMilliseconds; }
        // Телефон называет только имя: выйти за пределы папки области нельзя.
        static string Inside(string dir, string name)
        {
            if (name.Length == 0 || name != Path.GetFileName(name) || name.Trim('.').Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new Exception("Недопустимое имя");
            return Path.Combine(dir, name);
        }

        // Список: вид(1: 1 чат, 2 текст, 3 файл самой области, у него вместо числа сообщений размер), имя, название, кто отвечает, начало последнего сообщения, время(8), сообщений(4).
        public static void List(Stream m, string room, bool files)
        {
            var rows = new List<Action>();
            if (room != null && Directory.Exists(room))
            {
                foreach (FileInfo f in new DirectoryInfo(room).GetDirectories().Select(d => new FileInfo(Path.Combine(d.FullName, "chat.json"))).Where(f => f.Exists).OrderByDescending(f => f.LastWriteTimeUtc).Take(200))
                {
                    Session s; try { s = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Session>(Text(f.FullName)); } catch (Exception) { continue; } // NeoRing как раз пишет или файл повреждён
                    if (s == null || s.Messages == null || s.Messages.Count == 0) continue;
                    FileInfo file = f;
                    rows.Add(delegate { m.WriteByte(1); Put(m, file.Directory.Name); Put(m, Short(string.IsNullOrWhiteSpace(s.Title) ? s.Messages[0].Text : s.Title)); Put(m, Short(s.Who)); Put(m, Short(s.Messages.Last().Text)); Put(m, Ms(file.LastWriteTimeUtc), 8); Put(m, s.Messages.Count, 4); });
                }
                string pages = Path.Combine(room, "Тексты");
                if (Directory.Exists(pages)) foreach (FileInfo f in new DirectoryInfo(pages).GetFiles("*.txt").OrderByDescending(f => f.LastWriteTimeUtc).Take(300))
                {
                    string t; try { t = Text(f.FullName).Trim(); } catch (IOException) { continue; }
                    FileInfo file = f; string[] p = t.Split(new[] { '\n' }, 2);
                    rows.Add(delegate { m.WriteByte(2); Put(m, file.Name); Put(m, Short(p[0])); Put(m, ""); Put(m, p.Length > 1 ? Short(p[1]) : ""); Put(m, Ms(file.LastWriteTimeUtc), 8); Put(m, 0, 4); });
                }
            }
            string box = room == null ? null : Path.Combine(room, "Файлы");
            if (files && box != null && Directory.Exists(box)) foreach (FileInfo f in new DirectoryInfo(box).GetFiles().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !f.Name.EndsWith(".phone.tmp")).OrderByDescending(f => f.LastWriteTimeUtc).Take(300))
            {
                FileInfo file = f; rows.Add(delegate { m.WriteByte(3); Put(m, file.Name); Put(m, file.Name); Put(m, ""); Put(m, ""); Put(m, Ms(file.LastWriteTimeUtc), 8); Put(m, (int)Math.Min(int.MaxValue, file.Length), 4); });
            }
            Put(m, rows.Count, 2);
            foreach (Action a in rows) a();
        }
        // Чат целиком (как в chat.json) или текст.
        public static byte[] Read(string room, bool chat, string name)
        {
            string f = chat ? Path.Combine(Inside(room, name), "chat.json") : Inside(Path.Combine(room, "Тексты"), name);
            if (!File.Exists(f)) throw new Exception("Этого уже нет на компьютере");
            return Encoding.UTF8.GetBytes(Text(f));
        }
        static string Plain(string s) { return (s ?? "").Replace("\r\n", "\n").Trim(); }
        // Правка текста или своего сообщения в чате. Меняем, только если там до сих пор то, что видели на телефоне. Прежний вариант остаётся в «Удалённых».
        public static void Edit(string room, bool chat, string name, int n, string old, string now)
        {
            string f = chat ? Path.Combine(Inside(room, name), "chat.json") : Inside(Path.Combine(room, "Тексты"), name);
            if (!File.Exists(f)) throw new Exception("Этого уже нет на компьютере");
            if (Plain(now).Length == 0) throw new Exception("Компьютер получил пустой текст");
            string all = Text(f), was = all; Dictionary<string, object> o = null, m = null; var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            if (chat)
            {
                // Разбираем без своих классов: незнакомые поля NeoRing должны остаться.
                o = json.DeserializeObject(all) as Dictionary<string, object>; object v; var l = o != null && o.TryGetValue("Messages", out v) ? v as object[] : null;
                m = l != null && n >= 0 && n < l.Length ? l[n] as Dictionary<string, object> : null;
                if (m == null || !m.TryGetValue("Mine", out v) || !(v is bool) || !(bool)v) throw new Exception("Это сообщение изменить нельзя");
                was = m.TryGetValue("Text", out v) ? v as string ?? "" : "";
            }
            if (Plain(was) == Plain(now)) return; // ответ в прошлый раз потерялся или менять нечего
            if (Plain(was) != Plain(old)) throw new Exception("Текст уже изменился на компьютере. Откройте его ещё раз");
            now = Plain(now); if (!chat || was.Contains("\r\n")) now = now.Replace("\n", "\r\n");
            string bin = Path.Combine(room, "Удалённые"); Directory.CreateDirectory(bin); File.Copy(f, Free(bin, chat ? "Чат " + name + " до правки.json" : name));
            if (chat) { m["Text"] = now; now = json.Serialize(o); }
            string tmp = f + ".phone.tmp"; File.WriteAllText(tmp, now, Encoding.UTF8); File.Replace(tmp, f, null);
        }
        static string Free(string dir, string name)
        {
            string p = Path.Combine(dir, name); for (int i = 2; File.Exists(p) || Directory.Exists(p); i++) p = Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + " (" + i + ")" + Path.GetExtension(name)); return p;
        }
        // Файл с телефона. Если ответ в прошлый раз потерялся, телефон пришлёт то же самое снова: второй копии не будет.
        public static void Put(string room, string name, byte[] q, int from)
        {
            string dir = Path.Combine(room, "Файлы"), to = Inside(dir, name); int n = q.Length - from; Directory.CreateDirectory(dir);
            for (int i = 1; File.Exists(to); i++)
            {
                if (new FileInfo(to).Length == n) { byte[] old = Bytes(to); int k = 0; while (k < n && old[k] == q[from + k]) k++; if (k == n) return; }
                to = Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + " (" + (i + 1) + ")" + Path.GetExtension(name));
            }
            string tmp = to + ".phone.tmp"; using (var s = File.Create(tmp)) s.Write(q, from, n); File.Move(tmp, to);
        }
        // Как в NeoRing: удалённое не стирается, а переносится.
        public static void Drop(string room, string name)
        {
            string f = Inside(Path.Combine(room, "Файлы"), name), bin = Path.Combine(room, "Удалённые"); if (!File.Exists(f)) return;
            Directory.CreateDirectory(bin); File.Move(f, Free(bin, name));
        }
        public static byte[] FileOf(string room, string chat, string name, bool small)
        {
            var f = new FileInfo(Inside(Path.Combine(chat.Length == 0 ? room : Inside(room, chat), "Файлы"), name));
            if (!f.Exists) throw new Exception("Файл уже удалён");
            if (f.Length >= Server.MaxBody) throw new Exception("Файл слишком большой для телефона");
            byte[] d = Bytes(f.FullName);
            if (!small) return d;
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 720; b.StreamSource = new MemoryStream(d); b.EndInit(); b.Freeze();
            var e = new JpegBitmapEncoder { QualityLevel = 82 }; e.Frames.Add(BitmapFrame.Create(b));
            var o = new MemoryStream(); e.Save(o); return o.ToArray();
        }
    }
}
