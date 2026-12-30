// Звуки игры из «Создания игр»: основная музыка, музыка меню и звуки объектов.
// Что выбрано, лежит в assets/sounds.json игры. Сама игра читает его классом GameSound.java.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace NeoRing
{
    class SoundUse { public string Id = "", Name = "", File = ""; public double Volume = .6; public bool Own; }
    class SoundPlan { public SoundUse Music = new SoundUse { Id = "music", Name = "Основной трек" }, Menu = new SoundUse { Id = "menu", Name = "Трек меню" }; public List<SoundUse> Objects = new List<SoundUse>(); }

    static partial class GameSounds
    {
        public const string Filter = "Звук и музыка|*.wav;*.mp3;*.ogg;*.m4a;*.flac;*.wma;*.aac"; static readonly UTF8Encoding utf = new UTF8Encoding(false);
        static string FileOf(Game g) { return Path.Combine(g.Dir, "assets", "sounds.json"); }
        public static string FullOf(Game g, string rel) { return Path.Combine(g.Dir, "assets", rel.Replace('/', '\\')); }
        // Что звучит в готовых играх. Свои звуки примера уже стоят, остальное пустое.
        static List<SoundUse> Usual(Game g)
        {
            Func<string, string, string, SoundUse> one = (id, name, file) => new SoundUse { Id = id, Name = name, File = file.Length > 0 && System.IO.File.Exists(FullOf(g, file)) ? file : "", Volume = .5 };
            var l = new List<SoundUse>(); if (g.Dim == "race") { l.Add(one("hit", "Удар", "hit.wav")); l.Add(one("lap", "Круг пройден", "")); } else { l.Add(one("star", g.Dim == "plat" ? "Монета" : "Звезда", "star.wav")); if (g.Dim != "2d" || g.Opts.Contains("physics")) l.Add(one("jump", "Прыжок", "jump.wav")); l.Add(one("hit", "Удар", "hit.wav")); l.Add(one("level", "Уровень пройден", "")); l.Add(one("over", "Игра окончена", "")); }
            l.Add(one("click", "Кнопка меню", "")); return l;
        }
        static readonly Regex plain = new Regex(@"\A[^\\:*?""<>|\x00-\x1f]{1,200}\z");
        static void Read(Dictionary<string, object> d, SoundUse u)
        {
            if (d == null) return; object o; if (d.TryGetValue("file", out o) && o is string) { string f = (string)o; u.File = f.Length > 0 && plain.IsMatch(f) && !f.StartsWith("/") && !f.Split('/').Contains("..") && File.Exists(FullOf(u, f)) ? f : ""; } if (d.TryGetValue("volume", out o) && o != null) try { double v = Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture); if (v >= 0 && v <= 1) u.Volume = v; } catch (Exception) { }
        }
        static string FullOf(SoundUse u, string f) { return Path.Combine(where, f.Replace('/', '\\')); }
        [ThreadStatic] static string where;
        public static SoundPlan Load(Game g)
        {
            var p = new SoundPlan { Objects = Usual(g) }; if (!File.Exists(FileOf(g))) return p; Dictionary<string, object> d; try { d = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(FileOf(g), Encoding.UTF8)) as Dictionary<string, object>; } catch (Exception) { return p; } if (d == null) return p;
            where = Path.Combine(g.Dir, "assets"); object o; if (d.TryGetValue("music", out o)) Read(o as Dictionary<string, object>, p.Music); if (d.TryGetValue("menu", out o)) Read(o as Dictionary<string, object>, p.Menu); if (!d.TryGetValue("objects", out o) || !(o is object[])) return p;
            foreach (var x in ((object[])o).OfType<Dictionary<string, object>>()) { object id, n; if (!x.TryGetValue("id", out id) || !(id is string) || !Regex.IsMatch((string)id, @"\A[a-z0-9_]{1,40}\z")) continue; SoundUse u = p.Objects.FirstOrDefault(y => y.Id == (string)id); if (u == null) { if (p.Objects.Count >= 60) break; x.TryGetValue("name", out n); u = new SoundUse { Id = (string)id, Name = n as string ?? (string)id, Own = true }; p.Objects.Add(u); } Read(x, u); } return p;
        }
        static Dictionary<string, object> Pack(SoundUse u, bool named) { var d = new Dictionary<string, object>(); if (named) { d["id"] = u.Id; d["name"] = u.Name; } d["file"] = u.File ?? ""; d["volume"] = Math.Round(u.Volume, 3); return d; }
        public static void Save(Game g, SoundPlan p)
        {
            Lay(g); Usual1(g); string f = FileOf(g), tmp = f + ".tmp"; File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "music", Pack(p.Music, false) }, { "menu", Pack(p.Menu, false) }, { "objects", p.Objects.Select(u => Pack(u, true)).ToList() } }), utf); if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
        }
        // Файлы, которые ведёт NeoRing. Игру могли создать раньше, чем появились звуки.
        public static void Lay(Game g) { foreach (var x in new[] { new[] { "GameSound.java", Code }, new[] { "GameMenu.java", GameMenus.Code } }) { string f = Path.Combine(g.Dir, "core", x[0]); if (!File.Exists(f) || File.ReadAllText(f, Encoding.UTF8) != x[1]) File.WriteAllText(f, x[1], utf); } }
        // В игре прежней версии звуки примера включались напрямую. Меняем, только если эту строку никто не трогал.
        static void Usual1(Game g)
        {
            string f = Path.Combine(g.Dir, "core", "Kit.java"); if (!File.Exists(f)) return; string s = File.ReadAllText(f, Encoding.UTF8); const string was = "void play(Sound s) { if (s != null && GameMenu.sound) s.play(.5f); }"; if (s.Contains("GameSound.") || !s.Contains(was)) return;
            File.WriteAllText(f, s.Replace(was, "void play(Sound s) { if (s != null && GameMenu.sound && !GameSound.play(s == star ? \"star\" : s == hit ? \"hit\" : \"jump\")) s.play(.5f); }\n    void play(String id) { if (Options.SOUND) GameSound.play(id); }"), utf);
        }
        public static List<string> Ready(Game g)
        {
            string a = Path.Combine(g.Dir, "assets"); var l = new List<string>(); foreach (string d in new[] { "sound", "voice", "" }) { string p = Path.Combine(a, d); if (Directory.Exists(p)) l.AddRange(new DirectoryInfo(p).GetFiles().Where(f => Native.Contains(f.Extension.ToLowerInvariant())).OrderByDescending(f => f.LastWriteTimeUtc).Select(f => (d.Length > 0 ? d + "/" : "") + f.Name)); } return l;
        }
        static readonly string[] Native = { ".wav", ".mp3", ".ogg" };
        public static string NewId(SoundPlan p, string name) { string b = Regex.Replace(Speech.Name(Path.GetTempPath(), name), @"_\d+\.wav$", ""), id = b; for (int i = 2; p.Objects.Any(x => x.Id == id) || id == "music" || id == "menu"; i++) id = b + "_" + i; return id; }
        // Копия звука в папке игры. Движок понимает wav на 16 бит, mp3 и ogg, остальное переводим сами.
        public static string Take(Game g, string file)
        {
            string dir = Path.Combine(g.Dir, "assets", "sound"), a = Path.GetFullPath(Path.Combine(g.Dir, "assets")).TrimEnd('\\') + "\\", full = Path.GetFullPath(Path.IsPathRooted(file) ? file : FullOf(g, file)), ext = Path.GetExtension(file).ToLowerInvariant(); if (!File.Exists(full)) throw new InvalidOperationException("Этого файла уже нет."); bool keep = Native.Contains(ext) && Good(full, ext);
            if (keep && full.StartsWith(a, StringComparison.OrdinalIgnoreCase)) return full.Substring(a.Length).Replace('\\', '/'); if (ext == ".ogg" && !keep) throw new InvalidOperationException("Этот файл ogg не похож на музыку."); if (new FileInfo(full).Length > 300L << 20) throw new InvalidOperationException("Файл больше 300 МБ, для игры это слишком много.");
            Directory.CreateDirectory(dir); if (keep) { string to = Free(dir, file, ext); File.Copy(full, to); File.SetAttributes(to, FileAttributes.Normal); return "sound/" + Path.GetFileName(to); }
            int rate; float[][] x = Media.Read(full, out rate); int n = x[0].Length; if (n == 0) throw new InvalidOperationException("В этом файле нет звука."); float[] l = x[0], r = x.Length > 1 ? x[1] : x[0];
            if (n > rate * 30L && (rate == 44100 || rate == 48000 || rate == 32000)) { string m = Free(dir, file, ".mp3"); try { int at = 0; Media.Mp3(m, rate, b => { int k = 0; while (k + 1 < b.Length && at < n) { b[k++] = l[at]; b[k++] = r[at++]; } return k; }); return "sound/" + Path.GetFileName(m); } catch (Exception) { try { File.Delete(m); } catch (IOException) { } } }
            string w = Free(dir, file, ".wav"); int ch = x.Length > 1 ? 2 : 1; using (var o = new BinaryWriter(new BufferedStream(File.Create(w), 1 << 16)))
            {
                int size = n * ch * 2; o.Write(Encoding.ASCII.GetBytes("RIFF")); o.Write(36 + size); o.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); o.Write(16); o.Write((short)1); o.Write((short)ch); o.Write(rate); o.Write(rate * ch * 2); o.Write((short)(ch * 2)); o.Write((short)16); o.Write(Encoding.ASCII.GetBytes("data")); o.Write(size);
                for (int i = 0; i < n; i++) for (int c = 0; c < ch; c++) o.Write((short)Math.Round(Math.Max(-1, Math.Min(1, x[c][i])) * 32767));
            }
            return "sound/" + Path.GetFileName(w);
        }
        static string Free(string dir, string file, string ext) { string b = Regex.Replace(Speech.Name(Path.GetTempPath(), Path.GetFileNameWithoutExtension(file)), @"_\d+\.wav$", ""), f = Path.Combine(dir, b + ext); for (int i = 2; File.Exists(f); i++) f = Path.Combine(dir, b + "_" + i + ext); return f; }
        static bool Good(string f, string ext)
        {
            using (var s = File.OpenRead(f)) using (var r = new BinaryReader(s))
            {
                byte[] h = r.ReadBytes(12); if (h.Length < 12) return false; string t = Encoding.ASCII.GetString(h); if (ext == ".ogg") return t.StartsWith("OggS"); if (ext == ".mp3") return t.StartsWith("ID3") || h[0] == 0xFF && (h[1] & 0xE6) == 0xE2; if (!t.StartsWith("RIFF") || !t.EndsWith("WAVE")) return false;
                while (s.Position + 8 <= s.Length) { string id = Encoding.ASCII.GetString(r.ReadBytes(4)); long n = r.ReadUInt32(), at = s.Position; if (id == "fmt " && n >= 16) { int kind = r.ReadInt16(), ch = r.ReadInt16(); s.Position += 10; return kind == 1 && ch >= 1 && ch <= 2 && r.ReadInt16() == 16; } s.Position = Math.Min(s.Length, at + n + (n & 1)); } return false;
            }
        }
        public static void Ask(Game g)
        {
            var l = Load(g).Objects.Where(u => u.File.Length > 0).ToList(); if (l.Count == 0) throw new InvalidOperationException("Сначала выберите звук хотя бы одному объекту.");
            Games.Ask(g, "В окне «Звуки игры» выбраны звуки для объектов:\n" + string.Join("\n", l.Select(u => "- " + u.Id + ": " + u.Name)) + "\nПроверь, что каждый из них звучит в игре в нужный момент, и добавь недостающие вызовы kit.play(\"id\") там, где это подходит по смыслу названия. Файлы GameSound.java, GameMenu.java и sounds.json не меняй: громкость и файлы владелец выбирает в окне. Музыка играет сама. То, что уже звучит, второй раз не включай.");
        }
        public const string Code = @"// Музыка игры, музыка меню и звуки объектов из assets/sounds.json. Файл ведёт NeoRing, меняют звуки в окне «Звуки игры».
import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.audio.Music;
import com.badlogic.gdx.audio.Sound;
import com.badlogic.gdx.files.FileHandle;
import com.badlogic.gdx.utils.JsonReader;
import com.badlogic.gdx.utils.JsonValue;

import java.util.HashMap;
import java.util.Map;

/**
 * Музыка и звуки объектов.
 * Все методы вызывать из потока рисования.
 */
public class GameSound {

    private enum Mode {
        NONE, GAME, MENU
    }

    /** Путь файла объекта → один Sound на все такие объекты. */
    private static final Map<String, Sound> files = new HashMap<String, Sound>();
    private static final Map<String, Obj> objects = new HashMap<String, Obj>();

    private static Music gameMusic;
    private static Music menuMusic;
    private static float gameVolume = 1f;
    private static float menuVolume = 1f;
    private static Mode mode = Mode.NONE;
    /** Эффекты на паузе после hush(), пока tick() их не снимет. */
    private static boolean effectsHeld;

    private static final class Obj {
        final Sound sound;
        final float volume;

        Obj(Sound sound, float volume) {
            this.sound = sound;
            this.volume = volume;
        }
    }

    private GameSound() {
    }

    /** Повторный вызов сначала освобождает старое. Нет файла или он битый — тишина. */
    public static void load() {
        dispose();
        JsonValue root = readRoot();
        if (root == null) {
            return;
        }
        try {
            readMusic(root.get(""music""), true);
        } catch (Exception ignored) {
            // битый блок music не роняет остальное
        }
        try {
            readMusic(root.get(""menu""), false);
        } catch (Exception ignored) {
        }
        try {
            readObjects(root.get(""objects""));
        } catch (Exception ignored) {
        }
    }

    /** Объекту назначен звук, и файл открылся. */
    public static boolean has(String id) {
        Obj obj = find(id);
        return obj != null && obj.sound != null;
    }

    /**
     * Играет звук объекта один раз с его громкостью.
     * true, если запись в objects есть: даже при выключенном звуке или закрытом файле.
     */
    public static boolean play(String id) {
        Obj obj = find(id);
        if (obj == null) {
            return false;
        }
        if (GameMenu.sound && obj.sound != null) {
            try {
                obj.sound.play(obj.volume);
            } catch (Exception ignored) {
            }
        }
        return true;
    }

    /** Основной трек. Тот же режим не сначала; из меню — с места паузы. */
    public static void game() {
        if (mode == Mode.GAME) {
            return;
        }
        pause(menuMusic);
        mode = Mode.GAME;
        if (GameMenu.sound) {
            start(gameMusic, gameVolume);
        }
    }

    /** Трек меню каждый раз сначала. Нет трека — основной играет дальше. */
    public static void menu() {
        if (menuMusic == null) {
            return;
        }
        if (mode == Mode.MENU) {
            return;
        }
        pause(gameMusic);
        mode = Mode.MENU;
        try {
            menuMusic.stop();
        } catch (Exception ignored) {
        }
        if (GameMenu.sound) {
            start(menuMusic, menuVolume);
        }
    }

    /** Музыка и эффекты сразу на паузу. */
    public static void hush() {
        pause(gameMusic);
        pause(menuMusic);
        for (Sound sound : files.values()) {
            if (sound == null) {
                continue;
            }
            try {
                sound.pause();
                effectsHeld = true;
            } catch (Exception ignored) {
            }
        }
    }

    /** Кадр: звук выключен — музыка на паузе; включен — нужный трек играет дальше. */
    public static void tick() {
        if (!GameMenu.sound) {
            pause(gameMusic);
            pause(menuMusic);
            return;
        }
        if (effectsHeld) {
            for (Sound sound : files.values()) {
                if (sound == null) {
                    continue;
                }
                try {
                    sound.resume();
                } catch (Exception ignored) {
                }
            }
            effectsHeld = false;
        }
        if (mode == Mode.MENU && menuMusic != null) {
            pause(gameMusic);
            start(menuMusic, menuVolume);
            return;
        }
        if (mode == Mode.GAME && gameMusic != null) {
            pause(menuMusic);
            start(gameMusic, gameVolume);
        }
    }

    /** Освобождает всё. После этого можно снова вызвать load(). */
    public static void dispose() {
        gameMusic = disposeMusic(gameMusic);
        menuMusic = disposeMusic(menuMusic);
        for (Sound sound : files.values()) {
            if (sound == null) {
                continue;
            }
            try {
                sound.dispose();
            } catch (Exception ignored) {
            }
        }
        files.clear();
        objects.clear();
        mode = Mode.NONE;
        effectsHeld = false;
        gameVolume = 1f;
        menuVolume = 1f;
    }

    private static JsonValue readRoot() {
        try {
            FileHandle file = Gdx.files.internal(""sounds.json"");
            if (!file.exists()) {
                return null;
            }
            return new JsonReader().parse(file);
        } catch (Exception ignored) {
            return null;
        }
    }

    private static void readMusic(JsonValue node, boolean main) {
        if (node == null || !node.isObject()) {
            return;
        }
        String path = text(node.getString(""file"", """"));
        float volume = volume(node);
        if (path.isEmpty()) {
            return;
        }
        Music music = openMusic(path);
        if (main) {
            gameMusic = music;
            gameVolume = volume;
        } else {
            menuMusic = music;
            menuVolume = volume;
        }
        if (music != null) {
            music.setLooping(true);
            music.setVolume(volume);
        }
    }

    private static void readObjects(JsonValue list) {
        if (list == null || !list.isArray()) {
            return;
        }
        for (JsonValue item = list.child; item != null; item = item.next) {
            try {
                readObject(item);
            } catch (Exception ignored) {
                // одна кривая запись не мешает остальным
            }
        }
    }

    private static void readObject(JsonValue item) {
        if (item == null || !item.isObject()) {
            return;
        }
        String id = item.getString(""id"", """");
        if (id == null || id.isEmpty()) {
            return;
        }
        String path = text(item.getString(""file"", """"));
        Sound sound = path.isEmpty() ? null : openSound(path);
        objects.put(id, new Obj(sound, volume(item)));
    }

    /** Одинаковый файл открывается и освобождается один раз. */
    private static Sound openSound(String path) {
        if (files.containsKey(path)) {
            return files.get(path);
        }
        Sound sound = null;
        try {
            sound = Gdx.audio.newSound(Gdx.files.internal(path));
        } catch (Exception e) {
            Gdx.app.error(""sound"", path, e);
        }
        files.put(path, sound);
        return sound;
    }

    private static Music openMusic(String path) {
        try {
            Music music = Gdx.audio.newMusic(Gdx.files.internal(path));
            music.setLooping(true);
            return music;
        } catch (Exception e) {
            Gdx.app.error(""sound"", path, e);
            return null;
        }
    }

    private static void start(Music music, float volume) {
        if (music == null || music.isPlaying()) {
            return;
        }
        try {
            music.setVolume(volume);
            music.play();
        } catch (Exception e) {
            // испорченный файл узнаётся только при игре: больше его не трогаем
            Gdx.app.error(""sound"", ""music"", e);
            if (music == gameMusic) {
                gameMusic = disposeMusic(gameMusic);
            } else {
                menuMusic = disposeMusic(menuMusic);
            }
        }
    }

    private static void pause(Music music) {
        if (music == null || !music.isPlaying()) {
            return;
        }
        music.pause();
    }

    private static Music disposeMusic(Music music) {
        if (music != null) {
            try {
                music.dispose();
            } catch (Exception ignored) {
            }
        }
        return null;
    }

    private static Obj find(String id) {
        if (id == null) {
            return null;
        }
        return objects.get(id);
    }

    private static float volume(JsonValue node) {
        if (node == null || !node.has(""volume"")) {
            return 1f;
        }
        try {
            float value = node.getFloat(""volume"");
            if (Float.isNaN(value) || value < 0f) {
                return 0f;
            }
            if (value > 1f) {
                return 1f;
            }
            return value;
        } catch (Exception ignored) {
            return 1f;
        }
    }

    private static String text(String value) {
        if (value == null) {
            return """";
        }
        return value.trim();
    }
}
";
    }
}
