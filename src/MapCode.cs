// Как карта из редактора попадает в игру: раскладывает части на Java и включает их в запуск. Сами части лежат в GameMapCode.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NeoRing
{
    static class MapCode
    {
        static readonly UTF8Encoding utf = new UTF8Encoding(false); const string Mark = "assets/map.json";
        static string Sum(string s) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s.Replace("\r\n", "\n")))).Replace("-", "").Substring(0, 24); }
        // Новая версия части заменяет прежнюю, только если её не менял ИИ. Что мы положили, помнит файл .map.
        public static void Lay(Game g)
        {
            if (g.Far) return; string c = Path.Combine(g.Dir, "core"), memo = Path.Combine(g.Dir, ".map"); Directory.CreateDirectory(c); var had = new Dictionary<string, string>(); if (File.Exists(memo)) foreach (string x in File.ReadAllLines(memo)) { int i = x.IndexOf(' '); if (i > 0) had[x.Substring(0, i)] = x.Substring(i + 1); }
            var parts = new Dictionary<string, string> { { "GameMap.java", GameMapCode.GameMap }, { "MapGame.java", GameMapCode.MapGame }, { "MapFlat.java", GameMapCode.MapFlat }, { "MapSolid.java", GameMapCode.MapSolid }, { "MapKit.java", MapKit }, { "MapEye.java", Own(GameStart.EyeCode) }, { "NeoLook.java", GameMapCode.NeoLook } };
            // Части зависят друг от друга: если хоть одну переписал ИИ, остальные тоже остаются прежними.
            Func<string, bool> ours = n => { string f = Path.Combine(c, n), old; if (!File.Exists(f)) return true; string is1 = Sum(File.ReadAllText(f)); return is1 == Sum(parts[n]) || had.TryGetValue(n, out old) && old == is1; };
            if (parts.Keys.All(ours)) { foreach (var p in parts) { string f = Path.Combine(c, p.Key); if (!File.Exists(f) || Sum(File.ReadAllText(f)) != Sum(p.Value)) File.WriteAllText(f, p.Value, utf); } File.WriteAllLines(memo, parts.Select(p => p.Key + " " + Sum(p.Value)), utf); }
            Miss(c, "Pad.java", GamePad.Code); Miss(c, "Kit.java", GameStart.KitCode); Miss(c, "Eye.java", GameStart.EyeCode); Miss(c, "Particles.java", GameFxCode.Particles); Miss(c, "GameMenu.java", GameMenus.Code); if (!File.Exists(Path.Combine(c, "GameSound.java"))) GameSounds.Lay(g);
            string o = Path.Combine(c, "Options.java"); if (!File.Exists(o) || !File.ReadAllText(o).Contains(" EFFECTS") || !File.ReadAllText(o).Contains(" VIEW")) GameStart.Set(g);
            string kit = Path.Combine(c, "Kit.java"), k = File.ReadAllText(kit); if (Voiced(k) != k) File.WriteAllText(kit, Voiced(k), utf);
            string m = Path.Combine(g.Dir, "desktop", "Main.java"); if (File.Exists(m)) { string s = File.ReadAllText(m); if (!s.Contains("GameMap.game(") && s.Contains("new GameMenu(MyGame::new)")) File.WriteAllText(m, s.Replace("new GameMenu(MyGame::new)", "new GameMenu(() -> GameMap.game(MyGame::new))"), utf); }
            foreach (string n in new[] { "AGENTS.md", "CLAUDE.md" }) { string f = Path.Combine(g.Dir, n); if (File.Exists(f) && !File.ReadAllText(f).Contains(Mark)) File.AppendAllText(f, "\n" + Rules, utf); }
        }
        // Счёт, звуки и камера у карты свои: Kit и Eye игры ИИ меняет под неё, и карта переставала собираться.
        static string Own(string s) { return Regex.Replace(Regex.Replace(s, @"\bKit\b", "MapKit"), @"\bEye\b", "MapEye"); }
        static string MapKit { get { return Own(Voiced(GameStart.KitCode)); } }
        static string Voiced(string k) { int i = k.LastIndexOf('}'); return k.Contains("play(String") || i < 0 ? k : k.Substring(0, i) + "    /** Звук из окна «Звуки игры» по его id. */\n    void play(String id) { if (GameMenu.sound) GameSound.play(id); }\n}\n"; }
        static void Miss(string c, string n, string code) { string f = Path.Combine(c, n); if (!File.Exists(f)) File.WriteAllText(f, code, utf); }
        // Запустится ли карта: ИИ мог переписать запуск по-своему.
        public static bool Wired(Game g) { string m = Path.Combine(g.Dir, "desktop", "Main.java"); return File.Exists(m) && File.ReadAllText(m).Contains("GameMap.game("); }
        public const string Rules = @"- У игры есть карта из редактора NeoRing: `assets/map.json`. Когда в ней `""on"": true`, игра запускает не `MyGame`, а `MapGame`: плоские уровни ведёт `MapFlat.java`, объёмные `MapSolid.java`. Просят поменять карту: меняй `map.json`, сохраняй у фигур их `i` и не трогай лишнего. Просят новое поведение на карте: меняй `MapFlat.java` или `MapSolid.java`. `GameMap.java`, `MapGame.java`, `MapKit.java` и `MapEye.java` не меняй.
- Весь вид, небо, сетка и светящиеся края, лежит в `core/NeoLook.java`. Держи правила игры отдельно от рисования: просят новую механику, пробуй её на простых фигурах, просят другую графику, меняй только рисование.
- `map.json`: `maps[]` это уровни по порядку: `name`, `view` (side сбоку, top сверху, 3d), `w` и `h` в метрах, `gravity`, `sky`, `ground`, `hero` {kind: ball, man, owl, car; cam: third, first, free; x, y, a} и `items[]`. Фигура: `i` номер, `s` вид (box, tri, wedge, ball, hex, star, ramp), `role` (wall стоит, fall падает, move ездит на dx, dy со скоростью sp, jump подбрасывает, ice, water, coin, foe враг, hurt ранит, goal выход, decor), `x`, `y` середина, `w`, `h` размер, `a` поворот в градусах против часовой стрелки, `c` цвет, `z` и `t` низ и высота в 3D. Начало координат слева внизу, y вверх.
- В просьбе может быть путь к снимку из папки `shots`: открой его и посмотри. Жёлтым обведено место, о котором речь.
";
    }
}
