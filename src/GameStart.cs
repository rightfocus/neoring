// С чего начинается новая игра: рабочий пример 2D или 3D и набор опций, которые включают и выключают в окне. Опции лежат в Options.java, их уважает и пример, и ИИ.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NeoRing
{
    static class GameStart
    {
        // Ключ, название, пояснение.
        public static readonly string[][] Options = { new[] { "physics", "Физика", "Тяжесть, прыжки и столкновения" }, new[] { "touch", "Касание", "Управление пальцем и мышью, клавиши работают всегда" }, new[] { "camera", "Камера за игроком", "Мир может быть больше экрана" }, new[] { "levels", "Уровни", "Каждые пять звёзд новый уровень" }, new[] { "score", "Счёт и жизни", "Три жизни, потом игра сначала" }, new[] { "sound", "Звуки", "Звезда, прыжок, столкновение" }, new[] { "save", "Сохранение", "Помнит рекорд и уровень" }, new[] { "water", "Вода и жидкости", "Водоёмы с волнами, предметы плавают, жидкость льётся" }, new[] { "effects", "Частицы", "Огонь, дым, искры, брызги, снег и дождь" }, new[] { "cloth", "Ткань", "Флаги, занавески, плащи и верёвки" } };
        public static readonly string[][] Kinds = { new[] { "2d", "2D" }, new[] { "plat", "Платформер" }, new[] { "3d", "3D" }, new[] { "race", "Гонка 3D" } };
        // Код игры ещё такой, каким его положил NeoRing.
        public static bool Stock(Game g) { string f = Path.Combine(g.Dir, "core", "MyGame.java"); return File.Exists(f) && File.ReadAllText(f).Replace("\r\n", "\n") == (g.Dim == "3d" ? Three : g.Dim == "race" ? GameRace.Code : g.Dim == "plat" ? GamePlat.Code : Two).Replace("\r\n", "\n"); }
        internal static string KitCode { get { return Kit; } } internal static string EyeCode { get { return Eyes; } }
        public static bool Solid(string dim) { return dim == "3d" || dim == "race"; }
        public static List<string> All { get { return Options.Select(o => o[0]).ToList(); } }
        public static readonly string[][] Views = { new[] { "third", "От третьего лица" }, new[] { "first", "От первого лица" }, new[] { "free", "Свободная камера" } };
        static readonly UTF8Encoding utf = new UTF8Encoding(false);
        public static void Lay(Game g)
        {
            string c = Path.Combine(g.Dir, "core"); File.WriteAllText(Path.Combine(c, "MyGame.java"), g.Dim == "3d" ? Three : g.Dim == "race" ? GameRace.Code : g.Dim == "plat" ? GamePlat.Code : Two, utf); File.WriteAllText(Path.Combine(c, "Pad.java"), GamePad.Code, utf); if (Solid(g.Dim)) File.WriteAllText(Path.Combine(c, "Eye.java"), Eyes, utf); File.WriteAllText(Path.Combine(c, "Kit.java"), Kit, utf); File.WriteAllText(Path.Combine(c, "GameMenu.java"), GameMenus.Code, utf); File.WriteAllText(Path.Combine(c, "GameSound.java"), GameSounds.Code, utf); GameFx.Lay(g, true); File.WriteAllText(Path.Combine(c, "NeoLook.java"), GameMapCode.NeoLook, utf); Set(g);
            string a = Path.Combine(g.Dir, "assets"); Wav(Path.Combine(a, "star.wav"), .22, t => t < .08 ? 880 : 1320); Wav(Path.Combine(a, "jump.wav"), .16, t => 320 + t * 2200); Wav(Path.Combine(a, "hit.wav"), .28, t => 220 - t * 420);
        }
        public static bool Has(Game g) { return !g.Far && File.Exists(Path.Combine(g.Dir, "core", "Options.java")); }
        public static void Set(Game g)
        {
            GameFx.Lay(g);
            File.WriteAllText(Path.Combine(g.Dir, "core", "Options.java"), "/** Что включено в игре. Файл ведёт NeoRing: опции переключают в окне «Создание игр». */\npublic class Options {\n    public static final String NAME = \"neoring-" + Games.Hash(g.Dir) + "\"; // под этим именем лежат сохранения\n" + string.Join("", Options.Select(o => "    public static final boolean " + o[0].ToUpperInvariant() + " = " + (g.Opts.Contains(o[0]) ? "true" : "false") + "; // " + o[1] + "\n")) + (Solid(g.Dim) || File.Exists(Path.Combine(g.Dir, "core", "Eye.java")) ? "    public static final String VIEW = \"" + (Views.Any(v => v[0] == g.View) ? g.View : "third") + "\"; // вид камеры в начале: third, first или free\n" : "") + "}\n", utf);
        }
        // Простой звук: тон с затуханием, 16 бит, 22050 Гц.
        static void Wav(string f, double sec, Func<double, double> tone)
        {
            const int rate = 22050; int n = (int)(rate * sec); double p = 0; using (var w = new BinaryWriter(File.Create(f)))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
                for (int i = 0; i < n; i++) { double t = (double)i / rate; p += 2 * Math.PI * tone(t) / rate; w.Write((short)(Math.Sin(p) * 9000 * Math.Min(1, t * 200) * (1 - t / sec))); }
            }
        }

        const string Kit = @"import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Preferences;
import com.badlogic.gdx.audio.Sound;
import com.badlogic.gdx.graphics.Color;
import com.badlogic.gdx.graphics.g2d.BitmapFont;
import com.badlogic.gdx.graphics.g2d.SpriteBatch;
import com.badlogic.gdx.utils.viewport.ExtendViewport;

/** Общее для игры: счёт, жизни, уровни, звуки, сохранение и надписи. Что из этого включено, решает Options. */
public class Kit {
    static final int NEXT = 5; // столько звёзд до следующего уровня
    int score, best, lives = 3, level = 1; float over; Preferences memory; Sound star, hit, jump; SpriteBatch batch; BitmapFont font; ExtendViewport view;

    void create() {
        batch = new SpriteBatch(); font = new BitmapFont(); font.getData().setScale(1.7f); font.setUseIntegerPositions(false); view = new ExtendViewport(1120, 630);
        if (Options.SOUND) { star = sound(""star""); hit = sound(""hit""); jump = sound(""jump""); }
        if (Options.SAVE) { memory = Gdx.app.getPreferences(Options.NAME); best = memory.getInteger(""best"", 0); if (Options.LEVELS) level = Math.max(1, memory.getInteger(""level"", 1)); }
    }
    Sound sound(String n) { return Gdx.files.internal(n + "".wav"").exists() ? Gdx.audio.newSound(Gdx.files.internal(n + "".wav"")) : null; }
    void play(Sound s) { if (s != null && GameMenu.sound && !GameSound.play(s == star ? ""star"" : s == hit ? ""hit"" : ""jump"")) s.play(.5f); }
    /** Звук из окна «Звуки игры» по его id. */
    void play(String id) { if (Options.SOUND) GameSound.play(id); }
    void save() { if (memory == null) return; memory.putInteger(""best"", best); memory.putInteger(""level"", level); memory.flush(); }
    /** Звезда собрана. true: пора строить следующий уровень. */
    boolean got() { score++; best = Math.max(best, score); play(star); boolean next = Options.LEVELS && score % NEXT == 0; if (next) { level++; play(""level""); } save(); return next; }
    /** Игрока задели. true: жизни кончились, игра начинается с первого уровня. */
    boolean hurt() { play(hit); if (!Options.SCORE || --lives > 0) return false; lives = 3; score = 0; level = 1; over = 2; play(""over""); save(); return true; }

    void draw(float dt) {
        over -= dt; String s = Options.LEVELS ? ""Level "" + level + ""   "" : """"; if (Options.SCORE) s += ""Score "" + score + ""   Lives "" + lives; if (Options.SAVE && best > 0) s += ""   Best "" + best;
        view.apply(true); batch.setProjectionMatrix(view.getCamera().combined); batch.begin(); font.setColor(Color.WHITE); font.draw(batch, s, 24, view.getWorldHeight() - 20); noted -= dt; if (noted > 0) font.draw(batch, note, 24, 40); if (over > 0) { font.setColor(Color.GOLD); font.draw(batch, ""GAME OVER"", view.getWorldWidth() / 2 - 80, view.getWorldHeight() / 2 + 60); } batch.end();
    }
    String note = """"; float noted; void say(String s) { note = s; noted = 2; }
    void resize(int w, int h) { view.update(w, h, true); }
    void dispose() { batch.dispose(); font.dispose(); for (Sound s : new Sound[]{star, hit, jump}) if (s != null) s.dispose(); }
}
";
        const string Two = @"import com.badlogic.gdx.ApplicationAdapter;
import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Input;
import com.badlogic.gdx.graphics.Color;
import com.badlogic.gdx.graphics.glutils.ShapeRenderer;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.RandomXS128;
import com.badlogic.gdx.math.Vector2;
import com.badlogic.gdx.math.Vector3;
import com.badlogic.gdx.physics.box2d.*;
import com.badlogic.gdx.utils.Array;
import com.badlogic.gdx.utils.ScreenUtils;
import com.badlogic.gdx.utils.viewport.ExtendViewport;

/** Пример 2D: мячик собирает звёзды и убегает от красного врага. Стрелки или WASD двигают, пробел подбрасывает, можно играть касанием. */
public class MyGame extends ApplicationAdapter {
    static final float W = 16, H = 9, R = .45f;
    final float wide = Options.CAMERA ? W * 2.5f : W; // камера следит за игроком, значит, мир может быть длиннее экрана
    World world; ExtendViewport view; ShapeRenderer pen; Body ball; final Kit kit = new Kit(); final Vector2 star = new Vector2(), enemy = new Vector2(); final Vector3 touch = new Vector3(); final Array<float[]> walls = new Array<>(); float time, rest, safe, way = 1;
    Water water; Liquid liquid; Cloth flag; Particles fx; int tap = -1, spark = -1; // вода, частицы и ткань: см. Options, части лежат рядом

    @Override public void create() { Box2D.init(); view = new ExtendViewport(W, H); pen = new ShapeRenderer(); kit.create(); if (Options.EFFECTS) { fx = new Particles(); fx.create(); fx.floor = .5f; } if (Options.CLOTH) { flag = Cloth.flag(1, 4.4f, 0, 1.8f, 1.1f); flag.flat = true; flag.windX = 6; flag.colors(1, .24f, .66f, .1f, .8f, .9f); flag.create(); } build(); }
    void build() {
        if (world != null) world.dispose(); walls.clear(); world = new World(new Vector2(0, Options.PHYSICS ? -14 : 0), true); RandomXS128 r = new RandomXS128(kit.level);
        wall(wide / 2, .25f, wide / 2, .25f); wall(-.25f, H / 2, .25f, H); wall(wide + .25f, H / 2, .25f, H); wall(wide / 2, H + .25f, wide / 2, .25f);
        for (float x = 4; x < wide - 2; x += 5) wall(x + r.nextFloat() * 2, 2.2f + r.nextFloat() * 2.8f, 1 + r.nextFloat() * .8f, .15f);
        BodyDef d = new BodyDef(); d.type = BodyDef.BodyType.DynamicBody; d.position.set(2, 1.2f); ball = world.createBody(d); CircleShape c = new CircleShape(); c.setRadius(R); Fixture f = ball.createFixture(c, 1); f.setRestitution(Options.PHYSICS ? .5f : 0); f.setFriction(.4f); c.dispose();
        enemy.set(wide - 2, .9f); safe = 1.5f; star();
        if (Options.WATER) { // бассейн с волнами и чаша, в которую льётся вода
            float px = wide * .42f; if (water != null) water.dispose(); if (liquid != null) liquid.dispose(); wall(px, .95f, .08f, .45f); wall(px + 4, .95f, .08f, .45f); water = new Water(px + .08f, .5f, 3.84f, .8f, Water.WATER); water.create(); water.onSplash = (x, y, power) -> { if (fx != null) fx.burst(Particles.SPLASH, x, y, 0, 6 + (int) (power * 24), .6f + power * .5f); };
            float cx = Options.CAMERA ? px + 7 : px - 2.2f; wall(cx - .9f, .95f, .06f, .45f); wall(cx + .9f, .95f, .06f, .45f); liquid = new Liquid(400, .1f); liquid.create(); liquid.bounds(-1, -1, wide + 1, H + 1); for (float[] w : walls) liquid.wall(w[0], w[1], w[2], w[3]); tap = liquid.tap(cx, 2.6f, 0, -1, 30, Liquid.WATER);
        }
    }
    void wall(float x, float y, float w, float h) { BodyDef d = new BodyDef(); d.position.set(x, y); PolygonShape p = new PolygonShape(); p.setAsBox(w, h); world.createBody(d).createFixture(p, 0); p.dispose(); walls.add(new float[]{x - w, y - h, 2 * w, 2 * h}); }
    void star() { boolean bad; do { star.set(MathUtils.random(1f, wide - 1), MathUtils.random(1.2f, H - 1.8f)); bad = false; for (float[] w : walls) if (star.x > w[0] - .5f && star.x < w[0] + w[2] + .5f && star.y > w[1] - .5f && star.y < w[1] + w[3] + .5f) bad = true; } while (bad); }
    static boolean key(int a, int b) { return Gdx.input.isKeyPressed(a) || Gdx.input.isKeyPressed(b); }

    @Override public void render() {
        float dt = Math.min(Gdx.graphics.getDeltaTime(), .1f); time += dt; safe -= dt; update(dt); draw(); kit.draw(dt);
    }
    void update(float dt) {
        Vector2 at = ball.getPosition(), v = ball.getLinearVelocity(); float x = 0, y = 0; boolean up = Gdx.input.isKeyJustPressed(Input.Keys.SPACE) || Gdx.input.isKeyJustPressed(Input.Keys.UP) || Gdx.input.isKeyJustPressed(Input.Keys.W);
        if (key(Input.Keys.LEFT, Input.Keys.A)) x--; if (key(Input.Keys.RIGHT, Input.Keys.D)) x++; if (key(Input.Keys.DOWN, Input.Keys.S)) y--; if (key(Input.Keys.UP, Input.Keys.W)) y++;
        if (Options.TOUCH && Gdx.input.isTouched()) { view.apply(); view.unproject(touch.set(Gdx.input.getX(), Gdx.input.getY(), 0)); x = MathUtils.clamp(touch.x - at.x, -1, 1); y = MathUtils.clamp(touch.y - at.y, -1, 1); if (Gdx.input.justTouched() && touch.y > at.y + 1) up = true; }
        if (Pad.on && Math.abs(Pad.x) + Math.abs(Pad.y) > .05f) { x = Pad.x; y = Pad.y; }
        if (Options.PHYSICS) { if (Math.abs(v.x) < 7 || v.x * x < 0) ball.applyForceToCenter(x * 9, 0, true); if (up) { ball.setLinearVelocity(v.x, 8); kit.play(kit.jump); if (fx != null) fx.burst(Particles.DUST, at.x, at.y - R, 0, 8, .6f); } } else ball.setLinearVelocity(x * 6, y * 6);
        for (rest += dt; rest >= 1 / 60f; rest -= 1 / 60f) { if (water != null) water.push(world); world.step(1 / 60f, 6, 2); }
        if (water != null) water.step(dt); if (liquid != null) { liquid.ball(0, at.x, at.y, R); liquid.step(dt); if (tap >= 0 && liquid.alive() > 36) { liquid.close(tap); tap = -1; } } if (flag != null) flag.step(dt); if (fx != null) fx.step(dt);
        enemy.x += way * (1.5f + kit.level * .4f) * dt; if (enemy.x < 1) way = 1; if (enemy.x > wide - 1) way = -1; enemy.y = .9f + Math.abs(MathUtils.sin(time * 2)) * 1.2f;
        if (safe < 0 && at.dst(enemy) < R + .4f) { safe = 1.5f; if (fx != null) fx.burst(Particles.BOOM, at.x, at.y, 0, 40, .6f); if (kit.hurt()) { build(); return; } ball.setLinearVelocity(way * 5, Options.PHYSICS ? 7 : 0); }
        if (at.dst(star) < R + .35f) { if (fx != null) fx.burst(Particles.MAGIC, star.x, star.y, 0, 30, 1); if (kit.got()) build(); else star(); }
    }
    void draw() {
        Vector2 p = ball.getPosition(); ScreenUtils.clear(.016f, .027f, .063f, 1); view.apply(!Options.CAMERA); if (Options.CAMERA) { float half = view.getWorldWidth() / 2; view.getCamera().position.set(half * 2 >= wide ? wide / 2 : MathUtils.clamp(p.x, half, wide - half), H / 2, 0); view.getCamera().update(); }
        pen.setProjectionMatrix(view.getCamera().combined); pen.begin(ShapeRenderer.ShapeType.Filled);
        float vw = view.getWorldWidth(), vh = view.getWorldHeight(), cx = view.getCamera().position.x; NeoLook.sky(pen, cx - vw / 2, view.getCamera().position.y - vh / 2, vw, vh, cx * .35f, null); for (float[] w : walls) NeoLook.slab(pen, w[0], w[1], w[2], w[3], .1f, .75f, .8f); // весь вид в NeoLook
        pen.setColor(Color.GOLD); float s = .3f + .05f * MathUtils.sin(time * 5); for (int i = 0; i < 5; i++) { float a = i * 72 + time * 40; pen.triangle(star.x + s * MathUtils.cosDeg(a), star.y + s * MathUtils.sinDeg(a), star.x + s * .6f * MathUtils.cosDeg(a + 110), star.y + s * .6f * MathUtils.sinDeg(a + 110), star.x + s * .6f * MathUtils.cosDeg(a - 110), star.y + s * .6f * MathUtils.sinDeg(a - 110)); }
        pen.setColor(1, .3f, .25f, 1); pen.rect(enemy.x - .4f, enemy.y - .4f, .4f, .4f, .8f, .8f, 1, 1, time * 90); if (safe < 0 || (int) (time * 10) % 2 == 0) { NeoLook.orb(pen, p.x, p.y, R, 1, .24f, .66f); float t = ball.getAngle(); pen.setColor(1, .8f, .92f, 1); pen.circle(p.x + .22f * MathUtils.cos(t), p.y + .22f * MathUtils.sin(t), .09f, 16); }
        if (flag != null) { pen.setColor(.7f, .75f, .8f, 1); pen.rect(.94f, .5f, .07f, 4); } pen.end();
        if (flag != null) flag.draw(view.getCamera()); if (water != null) water.draw(view.getCamera()); if (liquid != null) liquid.draw(view.getCamera()); if (fx != null) fx.draw(view.getCamera());
    }
    @Override public void resize(int w, int h) { view.update(w, h, !Options.CAMERA); kit.resize(w, h); }
    @Override public void dispose() { world.dispose(); pen.dispose(); if (water != null) water.dispose(); if (liquid != null) liquid.dispose(); if (flag != null) flag.dispose(); if (fx != null) fx.dispose(); kit.dispose(); }
}
";
        const string Eyes = @"import com.badlogic.gdx.Application;
import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Input;
import com.badlogic.gdx.graphics.PerspectiveCamera;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.Vector3;

/** Камера 3D с тремя видами: от третьего лица, от первого и свободная. С какого начать, решает Options.VIEW, в игре вид меняет клавиша C. */
public class Eye {
    static final int THIRD = 0, FIRST = 1, FREE = 2; static final String[] NAMES = {""third"", ""first"", ""free""};
    int view = THIRD; float yaw, pitch = -25, back = 9; final Vector3 fly = new Vector3(), way = new Vector3(); private boolean caught, ready; private int stick = -1; private float sx, sy;
    Eye() { for (int i = 0; i < 3; i++) if (NAMES[i].equals(Options.VIEW)) view = i; }
    static boolean desk() { return Gdx.app.getType() == Application.ApplicationType.Desktop; }

    void reset(Vector3 at) { yaw = 0; pitch = view == FIRST ? 0 : -25; fly.set(at.x, at.y + 6, at.z + 12); hold(true); }
    /** Мышь спрятана и крутит камеру: от первого лица и в свободном виде. В меню и на паузе отпускаем. */
    void hold(boolean on) { if (!desk() || Boolean.getBoolean(""neoring.free"")) return; boolean want = on && view != THIRD; if (want != caught || !on) Gdx.input.setCursorCatched(want); caught = want; ready = false; }
    void set(int v, Kit kit) { if (v == FREE) fly.set(way); view = v; if (v == FIRST) pitch = 0; if (v == THIRD) pitch = -25; hold(true); if (kit != null) kit.say(""Camera: "" + NAMES[v] + (desk() ? ""   (C)"" : """")); }

    void look(Kit kit) {
        if (Gdx.input.isKeyJustPressed(Input.Keys.C)) set((view + 1) % 3, kit); float dx = 0, dy = 0;
        if (desk()) { if (caught || Gdx.input.isButtonPressed(Input.Buttons.RIGHT)) { if (ready) { dx = Gdx.input.getDeltaX(); dy = Gdx.input.getDeltaY(); } ready = true; } else ready = false; }
        else if (Options.TOUCH) for (int i = 0; i < 4; i++) if (i != stick && Gdx.input.isTouched(i) && Gdx.input.getX(i) > Gdx.graphics.getWidth() / 2) { dx = Gdx.input.getDeltaX(i); dy = Gdx.input.getDeltaY(i); }
        yaw = (yaw + dx * .2f) % 360; pitch = MathUtils.clamp(pitch - dy * .2f, -85, view == THIRD ? -5 : 85);
    }
    /** Движение пальцем: на телефоне слева как джойстик, на компьютере левая кнопка тянет игрока к мыши. */
    boolean hand(Vector3 out) {
        if (!Options.TOUCH) return false; if (desk()) { if (view != THIRD || !Gdx.input.isButtonPressed(Input.Buttons.LEFT)) return false; out.set((Gdx.input.getX() - Gdx.graphics.getWidth() / 2f) / 150, 0, (Gdx.input.getY() - Gdx.graphics.getHeight() / 2f) / 150).limit(1); return true; }
        if (stick >= 0 && !Gdx.input.isTouched(stick)) stick = -1; if (stick < 0) for (int i = 0; i < 4; i++) if (Gdx.input.isTouched(i) && Gdx.input.getX(i) <= Gdx.graphics.getWidth() / 2) { stick = i; sx = Gdx.input.getX(i); sy = Gdx.input.getY(i); break; } if (stick < 0) return false;
        out.set((Gdx.input.getX(stick) - sx) / 90, 0, (Gdx.input.getY(stick) - sy) / 90).limit(1); return true;
    }
    boolean tap() { return Options.TOUCH && !desk() && stick >= 0 && Gdx.input.justTouched() && (Gdx.input.isTouched(0) && Gdx.input.isTouched(1)); }

    void place(PerspectiveCamera c, Vector3 at, float dt) {
        float cp = MathUtils.cosDeg(pitch), dx = MathUtils.sinDeg(yaw) * cp, dy = MathUtils.sinDeg(pitch), dz = -MathUtils.cosDeg(yaw) * cp; // куда смотрим
        if (view == FREE) { Vector3 m = new Vector3(); if (Options.TOUCH && !desk()) hand(m); if (key(Input.Keys.LEFT, Input.Keys.A)) m.x--; if (key(Input.Keys.RIGHT, Input.Keys.D)) m.x++; if (key(Input.Keys.UP, Input.Keys.W)) m.z--; if (key(Input.Keys.DOWN, Input.Keys.S)) m.z++; float up = (Gdx.input.isKeyPressed(Input.Keys.SPACE) ? 1 : 0) - (Gdx.input.isKeyPressed(Input.Keys.SHIFT_LEFT) ? 1 : 0), v = 8 * dt; fly.add((-m.z * dx + m.x * MathUtils.cosDeg(yaw)) * v, (-m.z * dy + up) * v, (-m.z * dz + m.x * MathUtils.sinDeg(yaw)) * v); way.set(fly); }
        else if (view == FIRST) way.set(at.x, at.y + .35f, at.z); else { way.set(at.x - dx * back, Math.max(.4f, at.y + .5f - dy * back), at.z - dz * back); }
        c.position.set(way); c.direction.set(dx, dy, dz); c.up.set(Vector3.Y); c.update();
    }
    static boolean key(int a, int b) { return Gdx.input.isKeyPressed(a) || Gdx.input.isKeyPressed(b); }
}
";
        const string Three = @"import com.badlogic.gdx.ApplicationAdapter;
import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Input;
import com.badlogic.gdx.graphics.*;
import com.badlogic.gdx.graphics.g3d.*;
import com.badlogic.gdx.graphics.g3d.attributes.ColorAttribute;
import com.badlogic.gdx.graphics.g3d.environment.DirectionalLight;
import com.badlogic.gdx.graphics.g3d.utils.ModelBuilder;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.RandomXS128;
import com.badlogic.gdx.math.Vector3;
import com.badlogic.gdx.utils.Array;

/** Пример 3D: шар бегает и прыгает по площадкам, собирает звёзды и убегает от красного куба.
 * Стрелки или WASD, пробел: прыжок. Клавиша C меняет вид: от третьего лица, от первого, свободная камера. Осматриваться: мышью, от третьего лица с зажатой правой кнопкой.
 * На телефоне левая половина экрана двигает, правая поворачивает камеру, касание вторым пальцем: прыжок. */
public class MyGame extends ApplicationAdapter {
    static final float R = .5f, SIZE = 9; // SIZE: половина стороны поля
    static class Box { float x, y, z, w, h, d; ModelInstance look; } // середина и размеры
    PerspectiveCamera camera; ModelBatch batch; Environment light; Model ballLook, starLook, enemyLook; ModelInstance ball, star, enemy; final Array<Box> boxes = new Array<>(); final Array<Model> made = new Array<>(); final Kit kit = new Kit(); final Eye eye = new Eye();
    final Vector3 at = new Vector3(), speed = new Vector3(), goal = new Vector3(), foe = new Vector3(), tmp = new Vector3(); float time, safe; boolean ground;
    Sea sea; Cloth flag; Particles fx; int fire = -1; Model crateLook, poleLook; ModelInstance pole; final ModelInstance[] crate = new ModelInstance[4]; final Vector3[] crateAt = new Vector3[4], crateGo = new Vector3[4]; // вода, частицы и ткань: см. Options

    @Override public void create() {
        batch = new ModelBatch(); light = new Environment(); light.set(new ColorAttribute(ColorAttribute.AmbientLight, .45f, .5f, .6f, 1)); light.add(new DirectionalLight().set(.9f, .85f, .8f, -.5f, -1, -.4f)); camera = new PerspectiveCamera(60, 1120, 630); camera.near = .1f; camera.far = 120; kit.create();
        ModelBuilder m = new ModelBuilder(); long use = VertexAttributes.Usage.Position | VertexAttributes.Usage.Normal; ballLook = m.createSphere(2 * R, 2 * R, 2 * R, 28, 20, paint(1, .24f, .66f), use); starLook = m.createCone(.7f, .7f, .7f, 5, paint(1, .82f, .2f), use); enemyLook = NeoLook.box(.9f, .9f, .9f, 1, .3f, .25f); ball = new ModelInstance(ballLook); star = new ModelInstance(starLook); enemy = new ModelInstance(enemyLook);
        if (Options.EFFECTS) { fx = new Particles(); fx.create(); fire = fx.source(Particles.FIRE, 1 - SIZE, .1f, 1 - SIZE, 40, 1); }
        if (Options.CLOTH) { poleLook = m.createCylinder(.1f, 4, .1f, 10, paint(.7f, .75f, .8f), use); pole = new ModelInstance(poleLook, SIZE - .6f, 2, 1 - SIZE); flag = Cloth.flag(SIZE - .55f, 4, 1 - SIZE, 2.2f, 1.4f); flag.windX = 3; flag.windZ = 5; flag.colors(1, .24f, .66f, .1f, .8f, .9f); flag.create(); }
        if (Options.WATER) { // море вокруг площадки, в нём качаются ящики
            sea = new Sea(0, -.55f, 0, 70, 70, Sea.WATER); sea.create(); sea.onSplash = (x, y, z, power) -> { if (fx != null) fx.burst(Particles.SPLASH, x, y, z, 10 + (int) (power * 30), 1); }; crateLook = NeoLook.box(1, 1, 1, .8f, .52f, .24f);
            for (int i = 0; i < 4; i++) { crate[i] = new ModelInstance(crateLook); float a = i * 90 + 40; crateAt[i] = new Vector3((SIZE + 5) * MathUtils.cosDeg(a), 5 + i * 2, (SIZE + 5) * MathUtils.sinDeg(a)); crateGo[i] = new Vector3(); }
        }
        build();
    }
    static Material paint(float r, float g, float b) { return NeoLook.glow(r, g, b); }
    void build() {
        for (Model m : made) m.dispose(); made.clear(); boxes.clear(); RandomXS128 r = new RandomXS128(kit.level); box(0, -.5f, 0, 2 * SIZE, 1, 2 * SIZE, .04f, .3f, .33f);
        for (int i = 0; i < 6; i++) { float a = i * 60 + r.nextFloat() * 30, far = 4 + r.nextFloat() * 3, h = Options.PHYSICS ? .8f + r.nextFloat() * 1.6f : .1f; box(far * MathUtils.cosDeg(a), h / 2, far * MathUtils.sinDeg(a), 2.4f, h, 2.4f, .08f, .45f, .55f); }
        at.set(0, R, 0); speed.setZero(); foe.set(SIZE - 1, .45f, SIZE - 1); safe = 1.5f; star(); eye.reset(at);
    }
    void box(float x, float y, float z, float w, float h, float d, float r, float g, float b) { r *= 1.5f; g *= 1.5f; b *= 1.5f; Box q = new Box(); q.x = x; q.y = y; q.z = z; q.w = w; q.h = h; q.d = d; Model m = NeoLook.box(w, h, d, r, g, b); made.add(m); q.look = new ModelInstance(m, x, y, z); boxes.add(q); }
    void star() { goal.set(MathUtils.random(1 - SIZE, SIZE - 1), 0, MathUtils.random(1 - SIZE, SIZE - 1)); goal.y = floor(goal.x, goal.z, 99) + .6f; }
    /** Высота опоры под точкой: самая высокая площадка не выше limit. */
    float floor(float x, float z, float limit) { float y = -99; for (Box b : boxes) { float top = b.y + b.h / 2; if (Math.abs(x - b.x) <= b.w / 2 && Math.abs(z - b.z) <= b.d / 2 && top <= limit) y = Math.max(y, top); } return y; }
    static boolean key(int a, int b) { return Gdx.input.isKeyPressed(a) || Gdx.input.isKeyPressed(b); }

    @Override public void render() { float dt = Math.min(Gdx.graphics.getDeltaTime(), .05f); time += dt; safe -= dt; eye.look(kit); if (eye.view != Eye.FREE) update(dt); live(dt); draw(dt); kit.draw(dt); }
    void live(float dt) {
        if (sea != null) { for (int i = 0; i < 4; i++) { crateGo[i].y -= 10 * dt; sea.push(crateAt[i], crateGo[i], .5f, .5f, 10, dt); crateAt[i].mulAdd(crateGo[i], dt); } sea.step(dt); }
        if (flag != null) { flag.ball(0, at.x, at.y, at.z, R); flag.step(dt); } if (fx != null) fx.step(dt);
    }
    void update(float dt) {
        float x = 0, z = 0; boolean up = Gdx.input.isKeyJustPressed(Input.Keys.SPACE); if (key(Input.Keys.LEFT, Input.Keys.A)) x--; if (key(Input.Keys.RIGHT, Input.Keys.D)) x++; if (key(Input.Keys.UP, Input.Keys.W)) z--; if (key(Input.Keys.DOWN, Input.Keys.S)) z++;
        if (eye.hand(tmp)) { x = tmp.x; z = tmp.z; } if (Pad.on && Math.abs(Pad.x) + Math.abs(Pad.y) > .05f) { x = Pad.x; z = -Pad.y; } up |= eye.tap(); float c = MathUtils.cosDeg(eye.yaw), s = MathUtils.sinDeg(eye.yaw), wx = x * c - z * s; z = x * s + z * c; x = wx; // вперёд: туда, куда смотрит камера
        float k = Math.min(1, dt * 8); speed.x += (x * 6 - speed.x) * k; speed.z += (z * 6 - speed.z) * k; if (Options.PHYSICS && up && ground) { speed.y = 8.5f; ground = false; kit.play(kit.jump); if (fx != null) fx.burst(Particles.DUST, at.x, at.y - R, at.z, 12, .8f); }
        step(speed.x * dt, 0); step(0, speed.z * dt); if (Options.PHYSICS) speed.y -= 20 * dt; else speed.y = 0; float low = floor(at.x, at.z, at.y - R + .3f) + R, y = at.y + speed.y * dt; ground = y <= low; if (ground) { y = low; speed.y = 0; } at.y = y;
        tmp.set(at).sub(foe); tmp.y = 0; if (tmp.len() > .1f) foe.mulAdd(tmp.nor(), (1.2f + kit.level * .3f) * dt); foe.y = floor(foe.x, foe.z, 99) + .45f;
        if (safe < 0 && at.dst(foe) < R + .5f) { safe = 1.5f; if (fx != null) fx.burst(Particles.BOOM, at.x, at.y, at.z, 60, .8f); if (kit.hurt()) { build(); return; } speed.set(tmp.x * 9, Options.PHYSICS ? 5 : 0, tmp.z * 9); }
        if (at.dst(goal) < R + .6f) { if (fx != null) fx.burst(Particles.MAGIC, goal.x, goal.y, goal.z, 40, 1); if (kit.got()) build(); else star(); }
    }
    /** Шаг в сторону: стена выше ступеньки не пускает, за край поля не выйти. */
    void step(float x, float z) { float nx = MathUtils.clamp(at.x + x, R - SIZE, SIZE - R), nz = MathUtils.clamp(at.z + z, R - SIZE, SIZE - R); if (floor(nx, nz, 99) > at.y - R + .3f) return; at.x = nx; at.z = nz; }
    void draw(float dt) {
        eye.place(camera, at, dt);
        Gdx.gl.glClearColor(.016f, .027f, .063f, 1); Gdx.gl.glClear(GL20.GL_COLOR_BUFFER_BIT | GL20.GL_DEPTH_BUFFER_BIT); NeoLook.sky(camera, -1.2f, null); ball.transform.setToTranslation(at); star.transform.setToTranslation(goal).rotate(Vector3.Y, time * 120); enemy.transform.setToTranslation(foe).rotate(Vector3.Y, time * 90);
        batch.begin(camera); for (Box b : boxes) batch.render(b.look, light); batch.render(star, light); batch.render(enemy, light); if (eye.view != Eye.FIRST && (safe < 0 || (int) (time * 10) % 2 == 0)) batch.render(ball, light);
        if (pole != null) batch.render(pole, light); if (sea != null) for (int i = 0; i < 4; i++) { crate[i].transform.setToTranslation(crateAt[i]).rotate(Vector3.X, 6 * MathUtils.sin(time * 1.3f + i)).rotate(Vector3.Z, 6 * MathUtils.cos(time + i)); batch.render(crate[i], light); } batch.end(); NeoLook.grid(camera, -SIZE, -SIZE, SIZE, SIZE, .02f, 1);
        if (flag != null) flag.draw(camera); if (sea != null) sea.draw(camera); if (fx != null) fx.draw(camera); // прозрачное рисуем последним
    }
    @Override public void pause() { eye.hold(false); }
    @Override public void resume() { eye.hold(true); }
    @Override public void resize(int w, int h) { camera.viewportWidth = w; camera.viewportHeight = Math.max(1, h); kit.resize(w, h); }
    @Override public void dispose() { for (Model m : made) m.dispose(); if (sea != null) sea.dispose(); if (flag != null) flag.dispose(); if (fx != null) fx.dispose(); if (crateLook != null) crateLook.dispose(); if (poleLook != null) poleLook.dispose(); eye.hold(false); ballLook.dispose(); starLook.dispose(); enemyLook.dispose(); batch.dispose(); kit.dispose(); }
}
";
    }
}
