// Общая память: картинки и промты в обычной папке, которую показывают NeoRing на компьютере и телефон.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media.Imaging;

namespace NeoRingLink
{
    static class Memory
    {
        static string dir; public static string Dir { get { return dir ?? NeoRing.MemoryStore.Dir; } set { dir = value; } }
        const int Shown = 200;
        static bool Known(FileInfo f) { return NeoRing.MemoryStore.Seen(f); }

        // Версия(1), затем для каждого файла: имя, размер(4), время в мс(8), начало текста. Строки: длина(2) и UTF-8.
        public static byte[] List()
        {
            var m = new MemoryStream(); m.WriteByte(1);
            if (Directory.Exists(Dir))
                foreach (FileInfo f in new DirectoryInfo(Dir).GetFiles().Where(x => Known(x) && x.Length < Server.MaxBody).OrderByDescending(x => x.LastWriteTimeUtc).ThenByDescending(x => x.Name).Take(Shown))
                {
                    string text = "";
                    if (f.Extension.ToLowerInvariant() == ".txt")
                        try { using (var r = new StreamReader(new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8)) { var c = new char[400]; text = new string(c, 0, r.ReadBlock(c, 0, c.Length)); } }
                        catch (IOException) { continue; }
                    Str(m, f.Name); Num(m, f.Length, 4); Num(m, (long)(f.LastWriteTimeUtc - new DateTime(1970, 1, 1)).TotalMilliseconds, 8); Str(m, text);
                }
            return m.ToArray();
        }
        static void Num(Stream m, long v, int n) { while (n-- > 0) m.WriteByte((byte)(v >> 8 * n)); }
        static void Str(Stream m, string s) { byte[] b = Encoding.UTF8.GetBytes(s); Num(m, b.Length, 2); m.Write(b, 0, b.Length); }

        // Отдаёт только файл прямо из папки памяти: путь или подпапка не подойдут.
        public static byte[] Get(bool small, string name)
        {
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name != Path.GetFileName(name)) throw new Exception("Недопустимое имя файла");
            var f = new FileInfo(Path.Combine(Dir, name));
            if (!f.Exists || !Known(f)) throw new Exception("Файл уже удалён");
            if (f.Length >= Server.MaxBody) throw new Exception("Файл слишком большой");
            if (small && NeoRing.MemoryStore.IsOther(name) || small && NeoRing.MemoryStore.IsSound(name)) throw new Exception("Для этого файла нет картинки");
            byte[] d;
            using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var m = new MemoryStream(); s.CopyTo(m); d = m.ToArray(); }
            if (!small || f.Extension.ToLowerInvariant() == ".txt") return d;
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 480; b.StreamSource = new MemoryStream(d); b.EndInit(); b.Freeze();
            var e = new JpegBitmapEncoder { QualityLevel = 80 }; e.Frames.Add(BitmapFrame.Create(b));
            var o = new MemoryStream(); e.Save(o); return o.ToArray();
        }
    }
}
