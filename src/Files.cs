// Действия с файлами и папками для шаблонов: создать папку, скопировать, переместить, переименовать, убрать в корзину.
// Чужое не затирается: если имя занято, новый файл получает номер. Удаление это всегда корзина.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace NeoRing
{
    class FileWork
    {
        public Func<bool> Stop = () => false;
        static string Special(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
        static readonly string Home = Special(Environment.SpecialFolder.UserProfile);
        static readonly Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            {"рабочий стол", Special(Environment.SpecialFolder.DesktopDirectory)}, {"загрузки", Path.Combine(Home, "Downloads")}, {"документы", Special(Environment.SpecialFolder.MyDocuments)},
            {"изображения", Special(Environment.SpecialFolder.MyPictures)}, {"музыка", Special(Environment.SpecialFolder.MyMusic)}, {"видео", Special(Environment.SpecialFolder.MyVideos)} };

        // «Рабочий стол\Отчёты {дата}» → полный путь.
        public static string Fill(string s)
        {
            s = Environment.ExpandEnvironmentVariables(s.Trim().Trim('"', '«', '»').Trim()).Replace("{дата}", DateTime.Now.ToString("yyyy-MM-dd")).Replace("{время}", DateTime.Now.ToString("HH-mm"));
            foreach (var w in Words) if (s.StartsWith(w.Key, StringComparison.OrdinalIgnoreCase) && (s.Length == w.Key.Length || s[w.Key.Length] == '\\' || s[w.Key.Length] == '/')) return w.Value + s.Substring(w.Key.Length).Replace('/', '\\');
            return s;
        }
        public static string Full(string s)
        {
            string p = Fill(s); if (!Regex.IsMatch(p, @"\A([A-Za-z]:\\|\\\\[^\\])") || Regex.IsMatch(p.Substring(2), "[<>:\"|\\x00-\\x1F]")) throw new Exception("Нужен полный путь, например «Рабочий стол\\Папка» или C:\\Папка, а написано «" + s + "»");
            string name = p.Substring(p.LastIndexOf('\\') + 1), dir = p.Substring(0, p.Length - name.Length); bool mask = Mask(name); if (Mask(dir)) throw new Exception("Звёздочку можно ставить только в имени файла: «" + s + "»");
            return mask ? Path.Combine(Path.GetFullPath(dir), name) : Trim(Path.GetFullPath(p));
        }
        static bool Mask(string s) { return s.IndexOfAny(new[] { '*', '?' }) >= 0; }
        static string Trim(string p) { return p.Length > 3 ? p.TrimEnd('\\') : p; }
        static bool Under(string p, string root) { return root.Length > 0 && (p.Equals(root, StringComparison.OrdinalIgnoreCase) || p.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)); }
        // Системные папки и сами личные папки целиком не трогаем.
        static void Guard(string p)
        {
            var system = new[] { Special(Environment.SpecialFolder.Windows), Special(Environment.SpecialFolder.ProgramFiles), Special(Environment.SpecialFolder.ProgramFilesX86), Special(Environment.SpecialFolder.CommonApplicationData) };
            var whole = system.Concat(Words.Values).Concat(new[] { Home, Special(Environment.SpecialFolder.ApplicationData), Special(Environment.SpecialFolder.LocalApplicationData), Path.GetDirectoryName(Config.Exe) });
            if (p.Length <= 3 || system.Any(s => Under(p, s)) || whole.Any(w => w.Length > 0 && Under(w, p))) throw new Exception("Эту папку шаблон не трогает: " + p);
        }
        // Что подходит под путь: один файл, одна папка или несколько файлов по образцу *.pdf.
        static List<string> Find(string path, bool change)
        {
            string p = Full(path), name = Path.GetFileName(p); List<string> l;
            if (Mask(name)) { string d = Path.GetDirectoryName(p); if (!Directory.Exists(d)) throw new Exception("Нет папки " + d); l = Directory.GetFiles(d, name).Where(f => (File.GetAttributes(f) & (FileAttributes.Hidden | FileAttributes.System)) == 0).ToList(); }
            else if (File.Exists(p) || Directory.Exists(p)) l = new List<string> { p }; else throw new Exception("Не нашла «" + p + "»");
            if (change) foreach (string x in l) Guard(x); return l;
        }
        // Есть расширение, источник один файл и такой папки нет: это имя нового файла, иначе папка.
        static string Target(string from, string to, bool one)
        {
            string p = Full(to); if (Mask(Path.GetFileName(p))) throw new Exception("Куда положить, нужно написать без звёздочки: «" + to + "»");
            bool file = one && File.Exists(from) && !to.TrimEnd().EndsWith("\\") && Path.GetExtension(p).Length > 1 && !Directory.Exists(p); string dir = file ? Path.GetDirectoryName(p) : p;
            if (Directory.Exists(from) && Under(dir, from)) throw new Exception("Нельзя положить папку саму в себя: " + from);
            Directory.CreateDirectory(dir); return ChatStore.Free(dir, file ? Path.GetFileName(p) : Path.GetFileName(from));
        }
        void Copy(string from, string to)
        {
            if (Stop()) return; if (File.Exists(from)) { File.Copy(from, to); return; }
            Directory.CreateDirectory(to); foreach (string f in Directory.GetFileSystemEntries(from)) { if (Stop()) return; if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0) Copy(f, Path.Combine(to, Path.GetFileName(f))); }
        }
        // Возвращает, что получилось. Исключение: дальше шаблон не идёт.
        public string Do(string kind, string a, string b)
        {
            if (kind == "mkdir") { string d = Full(a); if (File.Exists(d)) throw new Exception("Такое имя уже занято файлом: " + d); Directory.CreateDirectory(d); return "папка готова"; }
            if (kind == "rename")
            {
                var one = Find(a, true); if (one.Count != 1 || Mask(Path.GetFileName(Full(a)))) throw new Exception("Переименовать можно только один файл или одну папку");
                string n = b.Trim().Trim('"', '«', '»').Replace("{дата}", DateTime.Now.ToString("yyyy-MM-dd")).Replace("{время}", DateTime.Now.ToString("HH-mm")); if (n.Trim('.', ' ').Length == 0 || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new Exception("Такое имя не подойдёт: «" + b + "»");
                bool file = File.Exists(one[0]); if (file && Path.GetExtension(n) != Path.GetExtension(one[0]) && !Regex.IsMatch(n, @"\.[A-Za-z0-9]{1,5}\z")) n += Path.GetExtension(one[0]); string dir = Path.GetDirectoryName(one[0]);
                if (Path.GetFileName(one[0]) == n) return "имя уже такое"; string to = Path.GetFileName(one[0]).Equals(n, StringComparison.OrdinalIgnoreCase) ? Path.Combine(dir, n) : ChatStore.Free(dir, n); if (file) File.Move(one[0], to); else Directory.Move(one[0], to); return "переименовано в «" + Path.GetFileName(to) + "»";
            }
            var l = Find(a, kind != "copy"); if (l.Count == 0) return "ничего не нашлось: " + a.Trim(); int done = 0;
            foreach (string x in l)
            {
                if (Stop()) break;
                if (kind == "trash") Bin(x);
                else
                {
                    if (kind == "move" && !Mask(Path.GetFileName(Full(a))) && Path.GetDirectoryName(x).Equals(Full(b), StringComparison.OrdinalIgnoreCase)) return "уже на месте";
                    string to = Target(x, b, l.Count == 1 && !Mask(Path.GetFileName(Full(a))));
                    if (kind == "copy") Copy(x, to);
                    else if (File.Exists(x)) File.Move(x, to);
                    else if (Path.GetPathRoot(x).Equals(Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase)) Directory.Move(x, to);
                    else { Copy(x, to); if (!Stop()) Bin(x); } // на другой диск папку переносим копией, прежняя уходит в корзину
                }
                done++;
            }
            return (kind == "copy" ? "скопировано: " : kind == "move" ? "перемещено: " : "в корзине: ") + done;
        }
        // Что уйдёт в корзину: показываем перед запуском.
        public static List<string> Doomed(string a) { try { return Find(a, true); } catch (Exception) { return new List<string>(); } }

        // Для «Выполнить действия»: что лежит в папке и что именно затронет шаг. Ошибка: такого нет или эту папку не трогаем.
        public static List<string> Touch(string a, bool change) { return Find(a, change); }
        public static string Inside(string a)
        {
            string d = Full(a); if (!Directory.Exists(d)) throw new Exception("нет папки " + d); Func<string, bool> plain = f => (File.GetAttributes(f) & (FileAttributes.Hidden | FileAttributes.System)) == 0;
            var l = Directory.GetDirectories(d).Where(plain).Select(x => "[папка] " + Path.GetFileName(x)).Concat(Directory.GetFiles(d).Where(plain).Select(x => "[файл] " + Path.GetFileName(x))).ToList();
            return l.Count == 0 ? "папка пустая" : string.Join("\n", l.Take(500)) + (l.Count > 500 ? "\n…и ещё " + (l.Count - 500) : "");
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct OP { public IntPtr w; public uint func; public string from, to; public ushort flags; [MarshalAs(UnmanagedType.Bool)] public bool aborted; public IntPtr map; public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref OP o);
        public static void Bin(string p)
        {
            Guard(p); if (p.StartsWith("\\\\") || new DriveInfo(Path.GetPathRoot(p)).DriveType != DriveType.Fixed) throw new Exception("На этом диске нет корзины, поэтому я не удаляю: " + p);
            var o = new OP { func = 3, from = p + "\0\0", flags = 0x4 | 0x10 | 0x40 | 0x400 | 0x4000 }; // тихо, без вопросов, в корзину; если в неё не помещается, Windows спросит
            int r = SHFileOperation(ref o); if (r != 0 || o.aborted || File.Exists(p) || Directory.Exists(p)) throw new Exception("Не получилось убрать в корзину: " + p);
        }
    }
}
