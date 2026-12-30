// Готовая сцена для «Создания игр». Платформер: бег и прыжки, монеты, враги и флажок. Это код игры на Java, NeoRing кладёт его в новую игру.
namespace NeoRing
{
    static class GamePlat
    {
        public const string Code = @"import com.badlogic.gdx.Application;
import com.badlogic.gdx.ApplicationAdapter;
import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Input;
import com.badlogic.gdx.graphics.GL20;
import com.badlogic.gdx.graphics.glutils.ShapeRenderer;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.RandomXS128;
import com.badlogic.gdx.utils.Array;
import com.badlogic.gdx.utils.ScreenUtils;
import com.badlogic.gdx.utils.viewport.ExtendViewport;

/** Ночной платформер: круглый совёнок, неоновые крыши, монеты и колючие ёжики. */
public class MyGame extends ApplicationAdapter {
    static final int LEN = 110, ROWS = 12; // map[x][y]: 0 пусто, 1 земля, 2 платформа, 3 вопрос, 4 погас
    static final float VW = 16, VH = 9, STEP = 1f / 120f, FLAG = 105f;
    static final float HW = .28f, HH = .34f, EW = .30f, EH = .26f;
    static final float GRAV = 28f, JUMP = 14.8f, FALL = 13f, RUN = 6.2f;
    static final float ACC = 42f, BRAKE = 50f, TURN = 72f, AIR = 10f;

    final Kit kit = new Kit();
    ExtendViewport view;
    ShapeRenderer pen;
    float px, py, vx, vy;
    boolean ground, won;
    int[][] map;
    Array<Foe> foes = new Array<>();
    Array<float[]> coins = new Array<>();
    float time, rest, coyote, buf, hurt, joy = 0, camX = 8, camY = 4.5f, safeX = 3, safeY = 2.4f, pop, popX, popY, axis;
    int face = 1;
    boolean hold;
    final Array<Water> lava = new Array<>(); Particles fx; Cloth cloth; int leaves = -1; // лава в ямах, частицы и флаг: см. Options

    static class Foe { float x, y, v; int c; boolean on = true; }

    @Override public void create() { view = new ExtendViewport(VW, VH); pen = new ShapeRenderer(); kit.create();
        if (Options.EFFECTS) { fx = new Particles(); fx.create(); leaves = fx.source(Particles.LEAVES, 8, 9, 0, 1.5f, .8f); fx.area(leaves, 18, .5f, 0); }
        if (Options.CLOTH) { cloth = Cloth.flag(FLAG + .08f, 5.05f, 0, 1.6f, 1); cloth.flat = true; cloth.windX = 7; cloth.colors(.95f, .32f, .58f, 1f, .82f, .35f); cloth.create(); }
        build(); }

    // Уровень из seed = kit.level: ямы 2–3, ступеньки по 1, платформы в досягаемости прыжка.
    void build() {
        map = new int[LEN][ROWS]; coins.clear(); foes.clear();
        RandomXS128 r = new RandomXS128(kit.level);
        int[] g = new int[LEN];
        for (int i = 0; i < LEN; i++) g[i] = 2;
        int x = 8;
        while (x < LEN - 12) {
            float roll = r.nextFloat();
            if (roll < .42f) {
                int w = 2 + r.nextInt(2);
                if (x + w < LEN - 12) { for (int i = 0; i < w; i++) g[x + i] = 0; x += w + 4 + r.nextInt(3); }
                else x += 4;
            } else if (roll < .74f) {
                int n = 1 + r.nextInt(2), flat = 2 + r.nextInt(3);
                if (x + n * 2 + flat < LEN - 12) {
                    for (int i = 0; i < n; i++) g[x + i] = 3 + i;
                    for (int i = 0; i < flat; i++) g[x + n + i] = 2 + n;
                    for (int i = 0; i < n; i++) g[x + n + flat + i] = 1 + n - i;
                    x += n * 2 + flat + 2;
                } else x += 4;
            } else x += 3 + r.nextInt(5);
        }
        for (int i = 0; i < 8; i++) g[i] = 2;
        for (int i = LEN - 10; i < LEN; i++) g[i] = 2;
        for (int p = 0; p < 6; p++) for (int i = 8; i < LEN - 10; i++) {
            if (g[i] != 0 && g[i - 1] != 0) {
                if (g[i] > g[i - 1] + 1) g[i] = g[i - 1] + 1;
                if (g[i] < g[i - 1] - 1) g[i] = g[i - 1] - 1;
            }
            if (g[i] != 0 && g[i + 1] != 0 && g[i] > g[i + 1] + 1) g[i] = g[i + 1] + 1;
        }
        for (int i = 0; i < LEN; i++) for (int y = 0; y < g[i] && y < ROWS; y++) map[i][y] = 1;
        x = 12;
        while (x < LEN - 14) {
            if (r.nextFloat() < .62f && g[x] > 0) {
                int len = 2 + r.nextInt(3), y = g[x] + 2, ok = y < ROWS ? 1 : 0;
                for (int i = 0; ok == 1 && i < len; i++)
                    if (x + i >= LEN - 10 || g[x + i] != g[x] || map[x + i][y] != 0) ok = 0;
                if (ok == 1) for (int i = 0; i < len; i++) map[x + i][y] = 2;
                x += len + 4;
            } else x += 5;
        }
        for (x = 9; x < LEN - 12; x += 6 + r.nextInt(5)) {
            int y = g[x] + 3;
            if (g[x] > 0 && y < ROWS && map[x][y] == 0 && map[x][y - 1] == 0) map[x][y] = 3;
        }
        for (x = 4; x < LEN - 12; x += 8 + r.nextInt(4)) {
            int n = 4 + r.nextInt(3);
            for (int i = 0; i < n && x + i < LEN - 10; i++) if (g[x + i] > 0) coinAt(x + i + .5f, g[x + i] + 1.25f);
        }
        for (x = 8; x < LEN - 12; x++) if (g[x] == 0 && g[x - 1] > 0) {
            int w = 0; while (x + w < LEN && g[x + w] == 0) w++;
            for (int i = 0; i <= w + 1; i++) {
                float t = i / (float) (w + 1);
                coinAt(x - .5f + i, g[x - 1] + .9f + MathUtils.sin(t * MathUtils.PI) * 1.55f);
            }
            x += w;
        }
        int nf = 3 + r.nextInt(3);
        for (int k = 0; k < nf; k++) for (int t = 0; t < 30; t++) {
            int ex = 12 + r.nextInt(LEN - 36);
            if (g[ex] != 2 || g[ex - 1] != 2 || g[ex + 1] != 2 || g[ex + 2] != 2) continue;
            boolean near = false;
            for (int i = 0; i < foes.size; i++) if (Math.abs(foes.get(i).x - ex) < 5) near = true;
            if (near) continue;
            Foe f = new Foe();
            f.x = ex + .5f; f.y = 2 + EH; f.v = (r.nextBoolean() ? 1 : -1) * (1.3f + r.nextFloat() * .7f); f.c = k < 2 ? k : r.nextInt(2);
            foes.add(f); break;
        }
        for (Water w : lava) w.dispose(); lava.clear();
        if (Options.WATER) for (int i = 8; i < LEN - 10; i++) if (g[i] == 0) { int w = 0; while (g[i + w] == 0) w++; Water pool = new Water(i, -.3f, w, 1.1f, Water.LAVA); pool.create(); lava.add(pool); i += w; }
        px = 3; py = 2 + HH; vx = 0; vy = 0; ground = true; won = false; joy = 0; hurt = 0; face = 1;
        safeX = px; safeY = py; coyote = .1f; buf = 0; camX = 8;
    }

    void coinAt(float x, float y) {
        int tx = MathUtils.floor(x), ty = MathUtils.floor(y);
        if (tx < 0 || ty < 0 || tx >= LEN || ty >= ROWS || map[tx][ty] != 0) return;
        for (int i = 0; i < coins.size; i++) if (Math.abs(coins.get(i)[0] - x) < .4f && Math.abs(coins.get(i)[1] - y) < .4f) return;
        coins.add(new float[]{x, y});
    }

    boolean solid(int x, int y) { return x >= 0 && y >= 0 && x < LEN && y < ROWS && map[x][y] > 0; }

    void input() {
        axis = 0; hold = false;
        if (Gdx.input == null) return;
        if (Gdx.input.isKeyPressed(Input.Keys.LEFT) || Gdx.input.isKeyPressed(Input.Keys.A)) axis -= 1;
        if (Gdx.input.isKeyPressed(Input.Keys.RIGHT) || Gdx.input.isKeyPressed(Input.Keys.D)) axis += 1;
        hold = Gdx.input.isKeyPressed(Input.Keys.SPACE) || Gdx.input.isKeyPressed(Input.Keys.W) || Gdx.input.isKeyPressed(Input.Keys.UP);
        if (Gdx.input.isKeyJustPressed(Input.Keys.SPACE) || Gdx.input.isKeyJustPressed(Input.Keys.W) || Gdx.input.isKeyJustPressed(Input.Keys.UP)) buf = .1f;
        Application.ApplicationType kind = Gdx.app == null ? null : Gdx.app.getType();
        boolean desk = kind == Application.ApplicationType.Desktop || kind == Application.ApplicationType.HeadlessDesktop;
        if (Options.TOUCH && !desk && Gdx.input.isTouched()) {
            boolean L = false, R = false, J = false;
            for (int i = 0; i < 4; i++) if (Gdx.input.isTouched(i)) {
                float s = Gdx.input.getX(i) / (float) Math.max(1, Gdx.graphics.getWidth());
                if (s < .25f) L = true; else if (s < .5f) R = true; else J = true;
            }
            if (L != R) axis = L ? -1 : 1; else if (L) axis = 0;
            if (J) { hold = true; if (Gdx.input.justTouched()) buf = .1f; }
        }
        if (Pad.on && Math.abs(Pad.x) > .1f) axis = MathUtils.clamp(Pad.x, -1f, 1f);
        if (won) { axis = 0; hold = false; buf = 0; }
    }

    void tryJump() {
        if (buf > 0 && coyote > 0 && !won) { vy = JUMP; ground = false; coyote = 0; buf = 0; kit.play(kit.jump); }
    }

    void scoreCoin() {
        kit.score++; kit.best = Math.max(kit.best, kit.score); kit.play(kit.star); if (fx != null) fx.burst(Particles.SPARKS, px, py + .3f, 0, 10, .5f);
        if (kit.score % 50 == 0 && kit.lives < 5) kit.lives++;
    }

    /** Физика без рисования. true — уровень уже пересобран. */
    boolean tick() {
        if (!ground) coyote -= STEP;
        tryJump();
        float rate = axis == 0 ? (ground ? BRAKE : AIR) : (axis * vx < 0 ? TURN : ACC), goal = axis * RUN;
        vx = vx < goal ? Math.min(goal, vx + rate * STEP) : Math.max(goal, vx - rate * STEP);
        if (vx > .2f) face = 1; else if (vx < -.2f) face = -1;
        px += vx * STEP; hitX();
        vy -= GRAV * (!won && vy > 0 && !hold ? 2.7f : 1f) * STEP;
        if (vy < -FALL) vy = -FALL;
        if (won && ground) vy = 8;
        py += vy * STEP; ground = false; hitY();
        if (ground) { coyote = .1f; if (!won) { safeX = px; safeY = py; } }
        tryJump();
        if (buf > 0) buf -= STEP;
        for (int i = 0; i < foes.size; i++) if (foe(foes.get(i))) return true;
        for (int i = coins.size - 1; i >= 0; i--) {
            float dx = coins.get(i)[0] - px, dy = coins.get(i)[1] - py;
            if (dx * dx + dy * dy < .2f) { coins.removeIndex(i); scoreCoin(); }
        }
        if (py < .8f && vy < 0) for (Water w : lava) if (w.inside(px, py) && py - vy * STEP >= w.surface(px)) { w.hit(px, vy, .6f); if (fx != null) fx.burst(Particles.FIRE, px, w.surface(px), 0, 40, 1); }
        if (py < -1.2f) {
            if (kit.hurt()) { build(); return true; }
            px = safeX; py = safeY; vx = 0; vy = 0; hurt = 1.5f; ground = true; coyote = .1f;
        } else if (!won && px > FLAG - .6f && py > 1f) { won = true; kit.play(""level""); joy = 1.5f; face = 1; }
        return false;
    }

    void hitX() {
        int y0 = MathUtils.floor(py - HH + .03f), y1 = MathUtils.floor(py + HH - .03f);
        if (vx > 0) { int x = MathUtils.floor(px + HW); for (int y = y0; y <= y1; y++) if (solid(x, y)) { px = x - HW; vx = 0; break; } }
        else if (vx < 0) { int x = MathUtils.floor(px - HW); for (int y = y0; y <= y1; y++) if (solid(x, y)) { px = x + 1 + HW; vx = 0; break; } }
        if (px < HW) { px = HW; if (vx < 0) vx = 0; }
        if (px > LEN - HW) { px = LEN - HW; if (vx > 0) vx = 0; }
    }

    void hitY() {
        int x0 = MathUtils.floor(px - HW + .03f), x1 = MathUtils.floor(px + HW - .03f);
        if (vy > 0) {
            int y = MathUtils.floor(py + HH); boolean hit = false;
            for (int x = x0; x <= x1; x++) if (solid(x, y)) hit = true;
            if (!hit) return;
            py = y - HH; vy = 0;
            for (int x = x0; x <= x1; x++) if (x >= 0 && x < LEN && y < ROWS && map[x][y] == 3) {
                map[x][y] = 4; scoreCoin(); pop = .4f; popX = x + .5f; popY = y + 1.1f;
            }
        } else {
            int y = MathUtils.floor(py - HH);
            for (int x = x0; x <= x1; x++) if (solid(x, y)) { py = y + 1 + HH; vy = 0; ground = true; return; }
        }
    }

    boolean foe(Foe f) {
        if (!f.on) return false;
        int dir = f.v >= 0 ? 1 : -1, ax = MathUtils.floor(f.x + dir * (EW + .08f)), fy = MathUtils.floor(f.y - EH - .05f);
        if (ax < 8 || ax >= LEN - 10 || !solid(ax, fy) || solid(ax, fy + 1)) f.v = -f.v;
        else f.x += f.v * STEP;
        if (Math.abs(px - f.x) > HW + EW || Math.abs(py - f.y) > HH + EH) return false;
        if (vy < 0 && py > f.y) { f.on = false; if (fx != null) fx.burst(Particles.BOOM, f.x, f.y, 0, 24, .5f); vy = 9; ground = false; coyote = 0; return false; }
        if (hurt > 0) return false;
        hurt = 1.5f; vx = px < f.x ? -4.5f : 4.5f; vy = 6; ground = false;
        if (kit.hurt()) { build(); return true; }
        return false;
    }

    void update(float dt) {
        if (dt > .1f) dt = .1f;
        time += dt; if (hurt > 0) hurt -= dt; if (pop > 0) pop -= dt;
        if (won) { joy -= dt; if (joy <= 0) { if (Options.LEVELS) kit.level++; kit.save(); build(); return; } }
        input(); rest += dt;
        while (rest >= STEP) { rest -= STEP; if (tick()) return; }
    }

    @Override public void render() {
        float dt = Math.min(Gdx.graphics.getDeltaTime(), .1f);
        update(dt); for (Water w : lava) w.step(dt); if (cloth != null) cloth.step(dt); if (fx != null) { fx.move(leaves, camX, 9, 0); fx.step(dt); }
        draw(dt); kit.draw(dt);
    }

    void draw(float dt) {
        float vw = view.getWorldWidth(), vh = view.getWorldHeight(), halfW = vw * .5f, halfH = vh * .5f;
        if (vw >= LEN) camX = LEN * .5f;
        else if (Options.CAMERA) {
            float goal = px + MathUtils.clamp(vx * .3f, -2f, 2f);
            camX += (goal - camX) * Math.min(1f, dt * 5f);
            camX = MathUtils.clamp(camX, halfW, LEN - halfW);
        } else {
            float left = camX - halfW; int g = 0;
            while (px >= left + vw && g++ < 8) left += vw;
            g = 0; while (px < left && g++ < 8) left -= vw;
            if (left < 0) left = 0; if (left > LEN - vw) left = LEN - vw;
            camX = left + halfW;
        }
        camY = halfH;
        view.apply(false); view.getCamera().position.set(camX, camY, 0); view.getCamera().update();
        ScreenUtils.clear(.02f, .035f, .09f, 1);
        Gdx.gl.glEnable(GL20.GL_BLEND); Gdx.gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        pen.setProjectionMatrix(view.getCamera().combined); pen.begin(ShapeRenderer.ShapeType.Filled);
        sky(vw, vh);
        int x0 = Math.max(0, MathUtils.floor(camX - halfW) - 1), x1 = Math.min(LEN - 1, MathUtils.floor(camX + halfW) + 1);
        for (int x = x0; x <= x1; x++) for (int y = 0; y < ROWS; y++) if (map[x][y] != 0) tile(x, y, map[x][y]);
        pen.setColor(1f, .82f, .28f, 1);
        for (int i = 0; i < coins.size; i++) {
            float cx = coins.get(i)[0], cy = coins.get(i)[1];
            if (cx < camX - halfW - 1 || cx > camX + halfW + 1) continue;
            pen.circle(cx, cy + MathUtils.sin(time * 4 + cx) * .05f, .14f, 10);
        }
        if (pop > 0) { pen.setColor(1f, .9f, .45f, Math.min(1, pop * 2)); pen.circle(popX, popY + (1 - pop), .1f + pop, 8); }
        flag();
        for (int i = 0; i < foes.size; i++) hog(foes.get(i));
        owl();
        if (Options.TOUCH && Gdx.app != null && Gdx.app.getType() != Application.ApplicationType.Desktop && Gdx.app.getType() != Application.ApplicationType.HeadlessDesktop)
            zones(vw, vh);
        pen.end();
        for (Water w : lava) if (Math.abs(w.x - camX) < halfW + 6) w.draw(view.getCamera()); if (cloth != null && Math.abs(FLAG - camX) < halfW + 4) cloth.draw(view.getCamera()); if (fx != null) fx.draw(view.getCamera());
    }

    void sky(float vw, float vh) { NeoLook.sky(pen, camX - vw * .5f, camY - vh * .5f, vw, vh, camX * .35f, null); } // весь вид в NeoLook

    boolean soil(int x, int y) { return x >= 0 && x < LEN && y >= 0 && y < ROWS && map[x][y] == 1; }
    void tile(int x, int y, int t) {
        if (t == 1) {
            pen.setColor(.024f, .19f, .22f, 1); pen.rect(x, y, 1, 1); pen.setColor(.35f, 1, .86f, .16f); pen.rect(x, y, 1, .03f); pen.rect(x, y, .03f, 1);
            if (!soil(x, y + 1)) { NeoLook.line(pen, x, y + .97f, x + 1, y + .97f, .06f, .9f, 1, 1); } if (!soil(x - 1, y)) NeoLook.line(pen, x + .03f, y, x + .03f, y + 1, .05f, .35f, 1, .86f); if (!soil(x + 1, y)) NeoLook.line(pen, x + .97f, y, x + .97f, y + 1, .05f, .35f, 1, .86f);
        } else if (t == 2) NeoLook.slab(pen, x + .04f, y + .18f, .92f, .64f, .1f, .75f, .8f);
        else if (t == 3) {
            NeoLook.slab(pen, x + .08f, y + .08f, .84f, .84f, 1, .78f, .28f); pen.setColor(1, .24f, .66f, 1);
            pen.rect(x + .34f, y + .6f, .28f, .1f); pen.rect(x + .52f, y + .46f, .1f, .16f); pen.rect(x + .36f, y + .36f, .18f, .1f); pen.rect(x + .42f, y + .18f, .1f, .1f);
        } else NeoLook.slab(pen, x + .08f, y + .08f, .84f, .84f, .3f, .3f, .5f);
    }

    void flag() {
        if (FLAG < camX - view.getWorldWidth() || FLAG > camX + view.getWorldWidth()) return;
        pen.setColor(.95f, .9f, .75f, 1); pen.rect(FLAG, 2, .08f, 3.2f);
        if (cloth == null) { pen.setColor(.95f, .32f, .58f, 1); pen.triangle(FLAG + .08f, 4.95f, FLAG + 1f, 4.5f + MathUtils.sin(time * 5) * .12f, FLAG + .08f, 4.1f); }
        pen.setColor(1f, .82f, .35f, 1); pen.circle(FLAG + .04f, 5.28f, .11f, 8);
    }

    void hog(Foe f) {
        if (!f.on || f.x < camX - 10 || f.x > camX + 10) return;
        float s = f.v < 0 ? -1 : 1; boolean pink = (f.c & 1) == 0;
        float cr = pink ? 1f : .2f, cg = pink ? .38f : .82f, cb = pink ? .6f : .88f;
        pen.setColor(cr, cg, cb, 1);
        for (int i = 0; i < 5; i++) {
            float a = 25 + i * 28f;
            pen.triangle(f.x, f.y + .02f, f.x + MathUtils.cosDeg(a) * .4f, f.y + MathUtils.sinDeg(a) * .38f, f.x + MathUtils.cosDeg(a + 16) * .16f, f.y + .02f);
        }
        pen.setColor(cr * .7f, cg * .55f, cb * .7f, 1); pen.circle(f.x, f.y - .02f, .22f, 14);
        pen.setColor(1, 1, 1, 1); pen.circle(f.x + s * .08f, f.y + .04f, .055f, 7);
        pen.setColor(.06f, .08f, .14f, 1); pen.circle(f.x + s * .1f, f.y + .04f, .028f, 6);
        float st = MathUtils.sin(time * 12) * .05f;
        pen.setColor(.95f, .78f, .4f, 1); pen.rect(f.x - .1f, f.y - EH, .05f, .07f + st); pen.rect(f.x + .06f, f.y - EH, .05f, .07f - st);
    }

    void owl() {
        if (hurt > 0 && ((int) (time * 16) & 1) == 0) return;
        float s = face, flap = ground ? .06f : MathUtils.sin(time * 22) * .8f, step = ground && Math.abs(vx) > .3f ? MathUtils.sin(time * Math.abs(vx) * 3.2f) : 0;
        pen.setColor(.36f, .24f, .5f, 1);
        pen.triangle(px - s * .05f, py + .02f, px - .58f, py + flap * .55f, px - .1f, py - .2f);
        pen.triangle(px + s * .05f, py + .02f, px + .58f, py + flap * .55f, px + .1f, py - .2f);
        pen.setColor(.52f, .38f, .7f, 1);
        pen.triangle(px - .3f, py + .12f, px - .3f, py + .5f, px - .04f, py + .3f); // ушки
        pen.triangle(px + .3f, py + .12f, px + .3f, py + .5f, px + .04f, py + .3f);
        pen.circle(px, py, .33f, 18); pen.setColor(.88f, .8f, .95f, 1); pen.circle(px, py - .16f, .17f, 14);
        pen.setColor(.96f, .84f, .55f, 1); pen.circle(px - .12f, py + .07f, .155f, 14); pen.circle(px + .12f, py + .07f, .155f, 14);
        pen.setColor(1, 1, 1, 1); pen.circle(px - .11f, py + .07f, .11f, 12); pen.circle(px + .11f, py + .07f, .11f, 12);
        pen.setColor(.07f, .1f, .2f, 1); pen.circle(px - .11f + s * .04f, py + .07f, .05f, 8); pen.circle(px + .11f + s * .04f, py + .07f, .05f, 8);
        pen.setColor(1f, .62f, .2f, 1); pen.triangle(px - .05f, py, px + .05f, py, px, py - .12f);
        pen.setColor(.9f, .68f, .32f, 1);
        pen.triangle(px - .12f, py - HH + .04f, px - .18f + step * .12f, py - HH - .07f, px - .02f, py - HH + .02f);
        pen.triangle(px + .12f, py - HH + .04f, px + .18f - step * .12f, py - HH - .07f, px + .02f, py - HH + .02f);
    }

    void zones(float vw, float vh) {
        float L = camX - vw * .5f, B = camY - vh * .5f;
        pen.setColor(.35f, .9f, .95f, .1f); pen.rect(L, B, vw * .25f, vh);
        pen.setColor(.95f, .4f, .65f, .1f); pen.rect(L + vw * .25f, B, vw * .25f, vh);
        pen.setColor(1f, .8f, .35f, .1f); pen.rect(L + vw * .5f, B, vw * .5f, vh);
    }

    @Override public void resize(int w, int h) { view.update(w, h, false); kit.resize(w, h); }
    @Override public void dispose() { pen.dispose(); kit.dispose(); }
}
";
    }
}
