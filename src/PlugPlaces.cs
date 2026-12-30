// Папки, где студия ищет плагины: обычные папки Windows и те, что добавил человек.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace NeoRing
{
    static class PlugPlaces
    {
        public class Box { public List<string> Added = new List<string>(), Removed = new List<string>(); }
        public static string FilePath = Path.Combine(Path.GetDirectoryName(Config.Exe), "PluginFolders.json"); static readonly object gate = new object();
        static string Of(Environment.SpecialFolder f, params string[] sub) { string d = Environment.GetFolderPath(f); return d.Length == 0 ? "" : Path.Combine(new[] { d }.Concat(sub).ToArray()); }
        // Сначала общая папка VST3: если плагин лежит в двух местах, берём его оттуда.
        public static Func<string[]> Usual = delegate
        {
            const Environment.SpecialFolder P = Environment.SpecialFolder.ProgramFiles, X = Environment.SpecialFolder.ProgramFilesX86, C = Environment.SpecialFolder.CommonProgramFiles, D = Environment.SpecialFolder.CommonProgramFilesX86;
            var l = new List<string> { Of(C, "VST3"), Of(Environment.SpecialFolder.LocalApplicationData, "Programs", "Common", "VST3"), Of(D, "VST3"), Of(C, "VST2"), Of(P, "VstPlugins"), Of(X, "VstPlugins"), Of(P, "Steinberg", "VstPlugins"), Of(P, "Waves"), Of(X, "Waves") };
            foreach (string line in new[] { Of(P, "Image-Line"), Of(X, "Image-Line") }) try { if (Directory.Exists(line)) l.AddRange(Directory.GetDirectories(line, "FL Studio*").Select(d => Path.Combine(d, "Plugins", "VST"))); } catch (Exception) { }
            return l.Where(d => d.Length > 0).ToArray();
        };
        static Box Read() { try { if (File.Exists(FilePath)) { var b = new JavaScriptSerializer().Deserialize<Box>(File.ReadAllText(FilePath, Encoding.UTF8)); if (b != null) { b.Added = b.Added ?? new List<string>(); b.Removed = b.Removed ?? new List<string>(); return b; } } } catch (Exception) { } return new Box(); }
        static bool Same(string a, string b) { return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        public static string[] All() { lock (gate) { Box b = Read(); return Usual().Where(Directory.Exists).Concat(b.Added).Where(d => !string.IsNullOrWhiteSpace(d) && !b.Removed.Any(r => Same(r, d))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); } }
        public static void Add(string dir)
        {
            dir = Path.GetFullPath(dir); if (dir.StartsWith(@"\\")) throw new InvalidOperationException("Папка в сети не подойдёт, нужна папка на этом компьютере"); if (Path.GetPathRoot(dir).TrimEnd('\\') == dir.TrimEnd('\\')) throw new InvalidOperationException("Это весь диск. Выберите папку с плагинами");
            lock (gate) { Box b = Read(); b.Removed.RemoveAll(r => Same(r, dir)); if (!Usual().Any(d => Same(d, dir)) && !b.Added.Any(d => Same(d, dir))) b.Added.Add(dir); SongStore.Write(FilePath, new JavaScriptSerializer().Serialize(b)); }
        }
        public static void Drop(string dir) { lock (gate) { Box b = Read(); b.Added.RemoveAll(d => Same(d, dir)); if (!b.Removed.Any(r => Same(r, dir))) b.Removed.Add(dir); SongStore.Write(FilePath, new JavaScriptSerializer().Serialize(b)); } }
        // 32-битный плагин в 64-битную программу не загрузить.
        public static bool Fits(string file)
        {
            try { using (var r = new BinaryReader(File.OpenRead(file))) { if (r.ReadUInt16() != 0x5A4D) return false; r.BaseStream.Position = 0x3C; r.BaseStream.Position = r.ReadInt32(); return r.ReadUInt32() == 0x4550 && r.ReadUInt16() == 0x8664; } } catch (Exception) { return false; }
        }
    }
}
