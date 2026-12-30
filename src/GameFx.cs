// Вода, жидкость, частицы и ткань для игр. Сами части лежат в GameFxCode.cs, здесь: какие класть в игру и что о них знает ИИ.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NeoRing
{
    static class GameFx
    {
        // Опция, файл, код, для каких игр: 2 плоские, 3 объёмные, 0 любые.
        static readonly object[][] Parts = { new object[] { "water", "Water", GameFxCode.Water, 2 }, new object[] { "water", "Liquid", GameFxCode.Liquid, 2 }, new object[] { "water", "Sea", GameFxCode.Sea, 3 }, new object[] { "effects", "Particles", GameFxCode.Particles, 0 }, new object[] { "cloth", "Cloth", GameFxCode.Cloth, 0 } };
        const string Mark = "core/Particles.java";
        // Новая игра получает все части сразу: пример ссылается на них, даже когда опция выключена. Старой они приходят, когда опцию включили.
        public static void Lay(Game g, bool all = false)
        {
            string c = Path.Combine(g.Dir, "core"); bool put = false;
            foreach (object[] p in Parts) { int kind = (int)p[3]; if (kind != 0 && (kind == 3) != GameStart.Solid(g.Dim) || !all && !g.Opts.Contains((string)p[0])) continue; string f = Path.Combine(c, p[1] + ".java"); if (File.Exists(f)) continue; File.WriteAllText(f, (string)p[2], new UTF8Encoding(false)); put = true; }
            if (put && !all) foreach (string n in new[] { "AGENTS.md", "CLAUDE.md" }) { string f = Path.Combine(g.Dir, n); if (File.Exists(f) && !File.ReadAllText(f).Contains(Mark)) File.AppendAllText(f, "\n" + Rules, new UTF8Encoding(false)); }
        }
        // Опцию включили, а в игре она ещё не используется: подсказываем, что попросить у ИИ.
        public static string Hint(Game g, string key)
        {
            if (!Parts.Any(p => (string)p[0] == key)) return null; string f = Path.Combine(g.Dir, "core", "MyGame.java"); if (!File.Exists(f) || File.ReadAllText(f).Contains("Options." + key.ToUpperInvariant())) return null;
            return "Готовая часть добавлена в игру. Напишите ИИ, где она нужна, например: " + (key == "water" ? "«сделай пруд посередине»" : key == "effects" ? "«добавь огонь у факела и дождь»" : "«повесь флаг у старта»") + ".";
        }
        public const string Rules = @"- Вода, частицы и ткань уже готовы, свои не пиши: `core/Water.java` (бассейн 2D с волнами, `push(world)` держит тела Box2D на плаву), `core/Liquid.java` (жидкость 2D, которая льётся из крана и наполняет чашу), `core/Sea.java` (вода в 3D), `core/Particles.java` (огонь, дым, искры, брызги, пыль, снег, дождь, магия, взрыв, листья), `core/Cloth.java` (флаг, занавеска, плащ, верёвка в 2D и 3D). Что умеет часть, написано у её методов. Включены они или нет, говорят `Options.WATER`, `Options.EFFECTS`, `Options.CLOTH`. Порядок один: `create()` при старте, `step(dt)` каждый кадр, `draw(camera)` после непрозрачных предметов, `dispose()` в конце.
";
    }
}
