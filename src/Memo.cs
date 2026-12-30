// Подписи к снимкам, голосовым и мелодиям в общей памяти. Лежат в Memos.json рядом с программой, общие с телефоном.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace NeoRing
{
    static class MemoStore
    {
        public const int Most = 4000; public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "Memos.json");
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; static readonly object Gate = new object(); static Dictionary<string, string> all;
        public static event Action Changed; // приходит и из потока связи с телефоном
        static Exception No(string s) { return new InvalidOperationException(s); }
        static Dictionary<string, string> Now
        {
            get
            {
                if (all != null) return all; if (!File.Exists(FilePath)) return all = new Dictionary<string, string>();
                try { return all = Json.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new Dictionary<string, string>(); } catch (Exception ex) { throw No("Подписи не прочитались: " + ex.Message); } // не затираем файл, который не поняли
            }
        }
        public static string Of(string file) { string s; lock (Gate) return Now.TryGetValue(Path.GetFileName(file), out s) ? s ?? "" : ""; }
        public static void Set(string file, string text)
        {
            string f = Path.GetFileName(file ?? ""), t = (text ?? "").Trim(); if (f.Length == 0 || f.Length > 255) throw No("Не поняла, к какой записи подпись"); if (t.Length > Most) throw No("Подпись слишком длинная, не больше " + Most + " знаков"); if (Of(f) == t) return;
            lock (Gate)
            {
                var b = new Dictionary<string, string>(Now); if (t.Length == 0) b.Remove(f); else b[f] = t; string tmp = FilePath + ".tmp"; File.WriteAllText(tmp, Json.Serialize(b), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath); all = b;
            }
            var c = Changed; if (c != null) c();
        }
        public static D Phone(string act, D q)
        {
            var live = MemoryStore.Load().Select(x => x.Name).Distinct().ToList();
            object g; string rec = q.TryGetValue("file", out g) ? g as string ?? "" : "", part = q.TryGetValue("name", out g) ? g as string ?? "" : "";
            if (act == "group" || act == "part" || act == "join") // записи из нескольких файлов: список, один файл, добавить файл
            {
                FileInfo at = MemoryStore.Load().FirstOrDefault(x => x.Name == rec); if (at == null) throw No("Этой записи в памяти уже нет."); if (act == "join")
                {
                    string n = MemoryStore.Plain(Path.GetFileName(part)); if (n.Length == 0 || n != part || n.Length > 200 || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw No("У файла неподходящее имя."); byte[] b; try { b = Convert.FromBase64String(q.TryGetValue("data", out g) ? g as string ?? "" : ""); } catch (FormatException) { throw No("Файл пришёл повреждённым."); }
                    if (b.Length == 0 || b.Length > BoardStore.BigFile) throw No("Файл пустой или больше 8 МБ."); if (NoteFiles.List(at.FullName).Count + 1 >= MemoryStore.MostGroup) throw No("В записи уже " + MemoryStore.MostGroup + " файлов."); string to = NoteFiles.Place(at.FullName, n), tmp = to + ".tmp"; try { File.WriteAllBytes(tmp, b); File.Move(tmp, to); } finally { if (File.Exists(tmp)) File.Delete(tmp); } var c = Changed; if (c != null) c(); return new D { { "name", Path.GetFileName(to) } };
                }
                if (act == "group") return new D { { "files", NoteFiles.List(at.FullName).Select(f => new D { { "name", Path.GetFileName(f) }, { "size", new FileInfo(f).Length } }).ToList() } };
                string one = NoteFiles.List(at.FullName).FirstOrDefault(f => Path.GetFileName(f) == part); if (one == null) throw No("Этого файла у записи уже нет."); bool small = q.TryGetValue("small", out g) && MemoryStore.IsImage(one); if (!small && new FileInfo(one).Length > BoardStore.BigFile) throw No("Файл больше 8 МБ, откройте его на компьютере.");
                return new D { { "name", part }, { "size", new FileInfo(one).Length }, { "data", Convert.ToBase64String(small ? MemoryWindow.Jpeg(one, 480) : File.ReadAllBytes(one)) } };
            }
            if (act == "list") return new D { { "groups", MemoryStore.Load().Select(f => new { F = f.Name, N = NoteFiles.List(f.FullName).Count }).Where(x => x.N > 0).Select(x => new D { { "file", x.F }, { "more", x.N } }).ToList() }, { "notes", live.Where(f => Of(f).Length > 0).Select(f => new D { { "file", f }, { "text", Of(f) } }).ToList() } };
            if (act == "drop" || act == "back") // удалить несколько записей и вернуть их. Чего уже нет, того просто нет в ответе
            {
                var l = TagStore.Names(q, "files").Distinct().ToList(); if (l.Count > 200) throw No("За один раз можно до 200 записей."); var done = new List<D>(); var names = new List<string>(); var failed = new List<string>(); var now = act == "drop" ? MemoryStore.Load() : null;
                foreach (string n in l) try { if (now != null) { FileInfo f = now.FirstOrDefault(x => x.Name == n); if (f != null) done.Add(new D { { "file", n }, { "back", MemoryStore.Remove(f.FullName) } }); } else { string to = MemoryStore.Back(n); if (to != null) names.Add(Path.GetFileName(to)); } } catch (IOException) { failed.Add(n); } catch (UnauthorizedAccessException) { failed.Add(n); }
                var c = Changed; if (c != null) c(); return now != null ? new D { { "ok", true }, { "dropped", done }, { "failed", failed } } : new D { { "ok", true }, { "files", names }, { "failed", failed } };
            }
            if (act == "edit") // правка самого текста: was — каким он был на телефоне, чтобы не затереть изменённое здесь
            {
                object x; string name = q.TryGetValue("file", out x) ? x as string ?? "" : "", was = q.TryGetValue("was", out x) ? x as string ?? "" : "", now = q.TryGetValue("text", out x) ? (x as string ?? "").Trim() : "";
                FileInfo f = MemoryStore.Load().FirstOrDefault(i => i.Name == name && i.Extension.ToLowerInvariant() == ".txt"); if (f == null) throw No("Этой записи в памяти уже нет."); if (now.Length == 0) throw No("Текст пустой."); if (now.Length > 100000) throw No("Слишком длинный текст.");
                Func<string, string> flat = s => s.Replace("\r\n", "\n").Trim(); if (flat(File.ReadAllText(f.FullName, Encoding.UTF8)) != flat(was)) throw No("этот текст там уже изменили. Обновите список и попробуйте ещё раз");
                MemoryStore.SetText(f.FullName, now); var c = Changed; if (c != null) c(); return new D();
            }
            if (act != "set") throw No("Эта версия NeoRing так не умеет.");
            object o; string file = q.TryGetValue("file", out o) ? o as string ?? "" : "", text = q.TryGetValue("text", out o) ? o as string ?? "" : ""; if (!live.Contains(file)) throw No("Этой записи в памяти уже нет."); Set(file, text); return new D();
        }
    }
}
