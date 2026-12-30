// Готовая сцена для «Создания игр». Гонка: 3D-трасса, соперники и круги. Это код игры на Java, NeoRing кладёт его в новую игру.
namespace NeoRing
{
    static class GameRace
    {
        public const string Code = @"import com.badlogic.gdx.ApplicationAdapter;
import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Input;
import com.badlogic.gdx.graphics.*;
import com.badlogic.gdx.graphics.g3d.*;
import com.badlogic.gdx.graphics.g3d.attributes.ColorAttribute;
import com.badlogic.gdx.graphics.g3d.environment.DirectionalLight;
import com.badlogic.gdx.graphics.g3d.utils.MeshPartBuilder;
import com.badlogic.gdx.graphics.g3d.utils.ModelBuilder;
import com.badlogic.gdx.math.CatmullRomSpline;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.RandomXS128;
import com.badlogic.gdx.math.Vector3;

/** Кольцевая гонка: 3 круга. Стрелки или WASD, пробел — ручник, C — камера. */
public class MyGame extends ApplicationAdapter {
    static final int SEG = 96, GATES = 8, TREES = 60;
    static final long ATTR = VertexAttributes.Usage.Position | VertexAttributes.Usage.Normal;
    static final float HALF = 4.5f, MAX = 38f, BUMP = 2.35f;
    static class Rival { float prog, off, pace, cool; final Vector3 pos = new Vector3(), fwd = new Vector3(); ModelInstance body, cab; }

    PerspectiveCamera camera; ModelBatch batch; Environment light;
    Model roadM, grassM, trunkM, crownM, lineM; final Model[] bits = new Model[13];
    ModelInstance roadI, grassI, lineI; final ModelInstance[] car = new ModelInstance[8], trunkI = new ModelInstance[TREES], crownI = new ModelInstance[TREES];
    final Rival[] bots = new Rival[3];
    final Vector3 pos = new Vector3(), camPos = new Vector3(), look = new Vector3(), tmp = new Vector3();
    final Vector3[] cen = new Vector3[SEG], tan = new Vector3[SEG], rit = new Vector3[SEG];
    final Vector3 q0 = new Vector3(), q1 = new Vector3(), q2 = new Vector3(), q3 = new Vector3(), up = new Vector3(0, 1, 0);
    final Kit kit = new Kit(); final Eye eye = new Eye(); final StringBuilder hud = new StringBuilder(96);
    CatmullRomSpline<Vector3> spline;
    int lap = 1, place = 1, nextGate = 1, knots;
    float lapTime, bestLap, speed, yaw, vx, vz, spin, wheel, countdown = 4, hold, nearT, nearD, trackLen = 1;
    boolean finished;
    Sea lake; ModelInstance bed, shore; Particles fx; Cloth flagL, flagR; float puff; // озеро внутри круга, дым и флаги: см. Options

    @Override public void create() {
        batch = new ModelBatch(); light = new Environment();
        light.set(new ColorAttribute(ColorAttribute.AmbientLight, .55f, .58f, .6f, 1));
        light.add(new DirectionalLight().set(1f, .97f, .9f, -.45f, -1f, -.25f));
        camera = new PerspectiveCamera(64, 1120, 630); camera.near = .08f; camera.far = 480; kit.create();
        if (kit.memory != null) bestLap = kit.memory.getFloat(""bestLap"", 0);
        for (int i = 0; i < SEG; i++) { cen[i] = new Vector3(); tan[i] = new Vector3(); rit[i] = new Vector3(); }
        buildCars(); buildWorld();
        if (Options.EFFECTS) { fx = new Particles(); fx.create(); fx.floor = 0; }
        if (Options.WATER) { lake = new Sea(0, .2f, 0, 30, 30, Sea.WATER); lake.waves = .05f; lake.create(); bed = new ModelInstance(box(11, 30, .1f, 30, .06f, .22f, .42f), 0, .07f, 0); shore = new ModelInstance(box(12, 32, .08f, 32, .78f, .7f, .46f), 0, .02f, 0); }
        track();
    }
    static Material paint(float r, float g, float b) { return NeoLook.glow(r, g, b); }
    Model box(int slot, float w, float h, float d, float r, float g, float b) { return bits[slot] = NeoLook.box(w, h, d, r, g, b); }
    void buildCars() {
        car[0] = new ModelInstance(box(0, 1.62f, .4f, 3.45f, .16f, .42f, .95f));
        car[1] = new ModelInstance(box(1, 1.32f, .38f, 1.4f, .08f, .16f, .38f));
        car[2] = new ModelInstance(box(2, 1.42f, .2f, 1.15f, .25f, .55f, 1f));
        car[3] = new ModelInstance(box(3, 1.5f, .1f, .26f, .05f, .05f, .07f));
        bits[4] = new ModelBuilder().createCylinder(.7f, .28f, .7f, 12, paint(.07f, .07f, .08f), ATTR);
        for (int i = 4; i < 8; i++) car[i] = new ModelInstance(bits[4]);
        float[][] c = {{.9f, .14f, .1f, .4f, .05f, .05f}, {.95f, .52f, .08f, .45f, .22f, .04f}, {.58f, .22f, .82f, .28f, .08f, .4f}};
        for (int i = 0; i < 3; i++) {
            bots[i] = new Rival();
            bots[i].body = new ModelInstance(box(5 + i * 2, 1.55f, .42f, 3.2f, c[i][0], c[i][1], c[i][2]));
            bots[i].cab = new ModelInstance(box(6 + i * 2, 1.22f, .36f, 1.25f, c[i][3], c[i][4], c[i][5]));
        }
    }
    void buildWorld() {
        grassM = new ModelBuilder().createBox(230, 1, 230, paint(.03f, .17f, .2f), ATTR); grassI = new ModelInstance(grassM, 0, -.5f, 0);
        trunkM = new ModelBuilder().createCylinder(.4f, 1.7f, .4f, 7, paint(.3f, .12f, .42f), ATTR);
        crownM = new ModelBuilder().createCone(2.1f, 2.5f, 2.1f, 8, paint(.1f, .85f, .72f), ATTR);
        lineM = new ModelBuilder().createBox(HALF * 2, .07f, .55f, paint(.96f, .96f, .96f), ATTR); lineI = new ModelInstance(lineM);
        for (int i = 0; i < TREES; i++) { trunkI[i] = new ModelInstance(trunkM); crownI[i] = new ModelInstance(crownM); trunkI[i].transform.setToTranslation(0, -30, 0); crownI[i].transform.setToTranslation(0, -30, 0); }
    }

    /** Замкнутая кривая без самопересечений: угол строго растёт, радиус почти постоянный. */
    void track() {
        if (roadM != null) roadM.dispose();
        RandomXS128 rnd = new RandomXS128(kit.level);
        knots = 10 + rnd.nextInt(5);
        Vector3[] cp = new Vector3[knots];
        for (int i = 0; i < knots; i++) {
            float a = (i + (rnd.nextFloat() - .5f) * .22f) * MathUtils.PI2 / knots;
            float rad = 42 + (rnd.nextFloat() - .5f) * 12f;
            cp[i] = new Vector3(MathUtils.cos(a) * rad, 0, MathUtils.sin(a) * rad);
        }
        spline = new CatmullRomSpline<Vector3>(cp, true);
        for (int i = 0; i < SEG; i++) spline.valueAt(cen[i], i / (float) SEG);
        trackLen = 0;
        for (int i = 0; i < SEG; i++) {
            int j = (i + 1) % SEG; tan[i].set(cen[j]).sub(cen[i]); tan[i].y = 0;
            trackLen += tan[i].len(); if (tan[i].len2() < 1e-6f) tan[i].set(0, 0, 1); else tan[i].nor();
            rit[i].set(tan[i].z, 0, -tan[i].x);
        }
        ModelBuilder mb = new ModelBuilder(); mb.begin();
        MeshPartBuilder road = mb.part(""road"", GL20.GL_TRIANGLES, ATTR, paint(.07f, .1f, .17f));
        // Части одной модели заполняются по очереди: следующая начинается, когда предыдущая готова.
        for (int i = 0; i < SEG; i++) {
            int j = (i + 1) % SEG;
            edge(q0, i, HALF, .07f); edge(q1, i, -HALF, .07f); edge(q2, j, -HALF, .07f); edge(q3, j, HALF, .07f); road.rect(q0, q1, q2, q3, up);
        }
        for (int c = 0; c < 2; c++) {
            MeshPartBuilder curb = mb.part(c == 0 ? ""red"" : ""white"", GL20.GL_TRIANGLES, ATTR, c == 0 ? NeoLook.rim(1, .24f, .66f) : NeoLook.rim(.35f, 1, .86f));
            for (int i = 0; i < SEG; i++) {
            if (((i / 2) & 1) != c) continue; int j = (i + 1) % SEG;
            edge(q0, i, HALF + .5f, .22f); edge(q1, i, HALF, .22f); edge(q2, j, HALF, .22f); edge(q3, j, HALF + .5f, .22f); curb.rect(q0, q1, q2, q3, up);
            edge(q0, i, -HALF, .22f); edge(q1, i, -HALF - .5f, .22f); edge(q2, j, -HALF - .5f, .22f); edge(q3, j, -HALF, .22f); curb.rect(q0, q1, q2, q3, up);
            }
        }
        MeshPartBuilder dash = mb.part(""dash"", GL20.GL_TRIANGLES, ATTR, NeoLook.rim(.97f, .99f, 1));
        for (int i = 0; i < SEG; i += 3) { int j = (i + 1) % SEG; edge(q0, i, .1f, .1f); edge(q1, i, -.1f, .1f); edge(q2, j, -.1f, .1f); edge(q3, j, .1f, .1f); dash.rect(q0, q1, q2, q3, up); }
        roadM = mb.end(); roadI = new ModelInstance(roadM);
        lineI.transform.setToTranslation(cen[0].x, .14f, cen[0].z).rotate(Vector3.Y, MathUtils.atan2(tan[0].x, tan[0].z) * MathUtils.radDeg);
        int placed = 0, guard = 0;
        while (placed < TREES && guard++ < 400) {
            float x = (rnd.nextFloat() - .5f) * 150f, z = (rnd.nextFloat() - .5f) * 150f;
            if (dist(x, z) < 8f || Options.WATER && Math.abs(x) < 17 && Math.abs(z) < 17) continue;
            float s = .8f + rnd.nextFloat() * .55f;
            trunkI[placed].transform.setToTranslation(x, .85f * s, z).scale(s, s, s);
            crownI[placed].transform.setToTranslation(x, 2.15f * s, z).scale(s, s, s); placed++;
        }
        if (Options.CLOTH) { if (flagL != null) { flagL.dispose(); flagR.dispose(); } flagL = pennant(HALF + 1); flagR = pennant(-HALF - 1); }
        grid();
    }
    Cloth pennant(float side) { edge(q0, 0, side, 4); Cloth c = Cloth.flag(q0.x, q0.y, q0.z, 2, 1.2f); c.windX = 4; c.windZ = 5; c.colors(.95f, .95f, .95f, .1f, .1f, .12f); c.create(); return c; }
    void edge(Vector3 o, int i, float side, float y) { o.set(cen[i]).mulAdd(rit[i], side); o.y = y; }
    float dist(float x, float z) { float best = 1e9f; for (int i = 0; i < SEG; i++) { float d = (x - cen[i].x) * (x - cen[i].x) + (z - cen[i].z) * (z - cen[i].z); if (d < best) best = d; } return (float) Math.sqrt(best); }

    void grid() {
        lap = 1; place = 1; lapTime = 0; finished = false; hold = 0; countdown = 4; nextGate = 1; vx = vz = speed = spin = wheel = 0;
        pose(.04f, -2.15f, pos, tmp); yaw = MathUtils.atan2(tmp.x, tmp.z) * MathUtils.radDeg; pos.y = 0; snap();
        float lv = kit.level; float[] ts = {.04f, .012f, .012f}, os = {2.15f, -2.15f, 2.15f};
        float[] ps = {Math.min(32f, 20f + lv * .7f), Math.min(34f, 23f + lv * .9f), Math.min(31f, 21f + lv * .55f)};
        for (int i = 0; i < 3; i++) { Rival b = bots[i]; b.prog = ts[i]; b.off = os[i]; b.pace = ps[i]; b.cool = 0; pose(b.prog, b.off, b.pos, b.fwd); }
        eye.reset(pos);
    }
    void pose(float t, float off, Vector3 out, Vector3 fwd) {
        float u = t - (float) Math.floor(t), f = u * SEG; int i = ((int) f) % SEG, j = (i + 1) % SEG; float w = f - (int) f;
        out.set(cen[i]).lerp(cen[j], w).mulAdd(rit[i], off); out.y = 0;
        if (fwd == null) return; fwd.set(tan[i]).lerp(tan[j], w); if (fwd.len2() < 1e-4f) fwd.set(0, 0, 1); else fwd.nor();
    }
    void snap() { float fx = MathUtils.sinDeg(yaw), fz = MathUtils.cosDeg(yaw); camPos.set(pos.x - fx * 8.8f, 3.35f, pos.z - fz * 8.8f); }

    @Override public void render() {
        float dt = Math.min(Gdx.graphics.getDeltaTime(), .05f);
        if (eye.view != Eye.FREE) eye.way.set(camPos);
        int was = eye.view; eye.look(kit);
        if (was == Eye.FREE && eye.view != Eye.FREE) camPos.set(camera.position);
        if (eye.view != Eye.FREE) update(dt);
        live(dt); draw(dt);
    }
    /** Озеро, флаги, дым и пыль из-под колёс. */
    void live(float dt) {
        float bx = pos.x - MathUtils.sinDeg(yaw) * 1.5f, bz = pos.z - MathUtils.cosDeg(yaw) * 1.5f; puff -= dt;
        if (lake != null) { if (speed > 2 && puff <= 0 && Math.abs(pos.x) < 15 && Math.abs(pos.z) < 15) { lake.hit(pos.x, pos.z, .4f); if (fx != null) fx.burst(Particles.SPLASH, bx, .2f, bz, 10, 1); puff = .06f; } lake.step(dt); }
        if (flagL != null) { flagL.step(dt); flagR.step(dt); }
        if (fx != null) { boolean grass = nearD > HALF + .15f, slide = Math.abs(vx * MathUtils.cosDeg(yaw) - vz * MathUtils.sinDeg(yaw)) > 4; if (puff <= 0 && speed > 5 && (grass || slide)) { fx.burst(grass ? Particles.DUST : Particles.SMOKE, bx, .2f, bz, 2, 1); puff = .05f; } fx.step(dt); }
    }
    static boolean key(int a, int b) { return Gdx.input.isKeyPressed(a) || Gdx.input.isKeyPressed(b); }

    /** Газ, тормоз, задний ход, сопротивление. Поворот слабее на малой скорости, на высокой чуть меньше. */
    void update(float dt) {
        if (countdown > 0) countdown -= dt;
        if (finished) { coast(dt); moveBots(dt); crash(dt); hold -= dt; if (hold <= 0) restart(); return; }
        if (countdown > 1f) { speed = 0; wheel = 0; return; }
        float turn = 0, gas = 0, brake = 0;
        if (key(Input.Keys.LEFT, Input.Keys.A)) turn--; if (key(Input.Keys.RIGHT, Input.Keys.D)) turn++;
        if (key(Input.Keys.UP, Input.Keys.W)) gas = 1; if (key(Input.Keys.DOWN, Input.Keys.S)) brake = 1;
        if (Pad.on) { turn = Pad.steer != 0 ? Pad.steer : Pad.x; gas = Math.max(Pad.gas, Pad.y); brake = Math.max(Pad.brake, -Pad.y); }
        else if (Options.TOUCH && !Eye.desk()) {
            gas = 1; turn = 0; float s = 0;
            for (int i = 0; i < 4; i++) if (Gdx.input.isTouched(i)) s += Gdx.input.getX(i) < Gdx.graphics.getWidth() * .5f ? -1 : 1;
            if (s != 0) turn = MathUtils.clamp(s, -1f, 1f);
        }
        boolean hand = Gdx.input.isKeyPressed(Input.Keys.SPACE);
        drive(dt, MathUtils.clamp(turn, -1f, 1f), MathUtils.clamp(gas, 0f, 1f), MathUtils.clamp(brake, 0f, 1f), hand);
        moveBots(dt); crash(dt); probe(); gates(); lapTime += dt; rank();
    }
    void drive(float dt, float turn, float gas, float brake, boolean hand) {
        probe(); boolean grass = nearD > HALF + .15f;
        float fx = MathUtils.sinDeg(yaw), fz = MathUtils.cosDeg(yaw), rx = fz, rz = -fx;
        float longV = vx * fx + vz * fz, latV = vx * rx + vz * rz, cap = grass ? 13f : MAX;
        if (gas > 0) longV += gas * (grass ? 13f : 36f) * dt;
        if (brake > 0) longV -= brake * (longV > 2f ? 58f : 18f) * dt;
        if (hand) longV -= Math.signum(longV) * 24f * dt;
        longV -= longV * (grass ? 1.55f : .4f) * dt;
        longV = MathUtils.clamp(longV, -12f, cap);
        if (Options.PHYSICS) latV += turn * longV * (hand ? 2.5f : grass ? 1.5f : 1.05f) * dt;
        float grip = !Options.PHYSICS ? 14f : hand ? 1.6f : grass ? 2.3f : 6.2f;
        latV *= Math.max(0f, 1f - grip * dt); latV = MathUtils.clamp(latV, -11f, 11f);
        float sp = Math.abs(longV);
        if (sp > .35f) yaw -= turn * (210f - 120f * Math.min(1f, sp / MAX)) * (sp / (sp + 3.5f)) * (longV < 0 ? -1f : 1f) * dt;
        fx = MathUtils.sinDeg(yaw); fz = MathUtils.cosDeg(yaw); rx = fz; rz = -fx;
        vx = fx * longV + rx * latV; vz = fz * longV + rz * latV;
        pos.x += vx * dt; pos.z += vz * dt; pos.y = 0;
        speed = (float) Math.sqrt(vx * vx + vz * vz);
        if (speed > cap) { float k = cap / speed; vx *= k; vz *= k; speed = cap; }
        spin = (spin - longV * 150f * dt) % 360f; wheel = -turn * 32f;
    }
    void coast(float dt) { vx *= Math.max(0, 1 - 1.3f * dt); vz *= Math.max(0, 1 - 1.3f * dt); pos.x += vx * dt; pos.z += vz * dt; speed = (float) Math.sqrt(vx * vx + vz * vz); spin -= speed * 150f * dt; wheel = 0; }
    void moveBots(float dt) {
        for (int i = 0; i < 3; i++) { Rival b = bots[i]; b.prog += b.pace * dt / trackLen; pose(b.prog, b.off, b.pos, b.fwd); }
        for (int n = 0; n < 2; n++) for (int i = 0; i < 3; i++) for (int j = i + 1; j < 3; j++) split(bots[i], bots[j]);
    }
    void split(Rival a, Rival b) {
        float dx = a.pos.x - b.pos.x, dz = a.pos.z - b.pos.z, d2 = dx * dx + dz * dz;
        if (d2 > BUMP * BUMP || d2 < 1e-4f) return;
        float d = (float) Math.sqrt(d2), push = (BUMP - d) * .55f / trackLen, along = dx * a.fwd.x + dz * a.fwd.z;
        if (along >= 0) { a.prog += push; b.prog -= push; } else { b.prog += push; a.prog -= push; }
        pose(a.prog, a.off, a.pos, a.fwd); pose(b.prog, b.off, b.pos, b.fwd);
    }
    void crash(float dt) {
        for (int i = 0; i < 3; i++) {
            Rival b = bots[i]; b.cool -= dt; float dx = pos.x - b.pos.x, dz = pos.z - b.pos.z, d2 = dx * dx + dz * dz;
            if (d2 > BUMP * BUMP || d2 < 1e-4f) continue;
            float d = (float) Math.sqrt(d2), pen = BUMP - d, nx = dx / d, nz = dz / d;
            pos.x += nx * pen * .6f; pos.z += nz * pen * .6f; vx = vx * .86f + nx * pen * 7f; vz = vz * .86f + nz * pen * 7f;
            b.prog -= pen * .7f / trackLen; pose(b.prog, b.off, b.pos, b.fwd);
            if (b.cool <= 0) { if (fx != null) fx.burst(Particles.SPARKS, (pos.x + b.pos.x) / 2, .7f, (pos.z + b.pos.z) / 2, 24, 1); kit.play(kit.hit); b.cool = .4f; }
        }
        speed = (float) Math.sqrt(vx * vx + vz * vz);
    }
    void probe() {
        int b = 0; float best = 1e9f;
        for (int i = 0; i < SEG; i++) { float d = pos.dst2(cen[i]); if (d < best) { best = d; b = i; } }
        nearT = b / (float) SEG; nearD = (float) Math.sqrt(best);
    }
    /** Ворота по порядку: чужое не засчитывается, срезка не закрывает круг. */
    void gates() {
        int g = nextGate, i = g * SEG / GATES;
        float dx = pos.x - cen[i].x, dz = pos.z - cen[i].z;
        if (Math.abs(dx * tan[i].x + dz * tan[i].z) > 2.7f || Math.abs(dx * rit[i].x + dz * rit[i].z) > HALF + 1.5f) return;
        if (vx * tan[i].x + vz * tan[i].z < 1.2f) return;
        if (g == 0) doneLap();
        nextGate = (g + 1) % GATES;
    }
    void doneLap() {
        kit.play(""lap"");
        if (lapTime > 1f && (bestLap <= 0 || lapTime < bestLap)) { bestLap = lapTime; if (kit.memory != null) { kit.memory.putFloat(""bestLap"", bestLap); kit.memory.flush(); } }
        if (lap >= 3) { rank(); finished = true; hold = 4f; return; }
        lap++; lapTime = 0;
    }
    void rank() { float prog = (lap - 1) + nearT; int p = 1; for (int i = 0; i < 3; i++) if (bots[i].prog > prog + .004f) p++; place = p; }
    void restart() { if (Options.LEVELS) { kit.level++; kit.save(); } track(); }

    void draw(float dt) {
        camera.near = eye.view == Eye.FIRST ? .08f : .6f; if (eye.view == Eye.FREE) eye.place(camera, pos, dt); else chase(dt);
        Gdx.gl.glClearColor(.016f, .027f, .063f, 1); Gdx.gl.glClear(GL20.GL_COLOR_BUFFER_BIT | GL20.GL_DEPTH_BUFFER_BIT); NeoLook.sky(camera, -1.2f, null);
        batch.begin(camera); batch.render(grassI, light); batch.render(roadI, light); batch.render(lineI, light); if (bed != null) { batch.render(shore, light); batch.render(bed, light); }
        for (int i = 0; i < TREES; i++) { batch.render(trunkI[i], light); batch.render(crownI[i], light); }
        for (int i = 0; i < 3; i++) { Rival b = bots[i]; float by = MathUtils.atan2(b.fwd.x, b.fwd.z) * MathUtils.radDeg; b.body.transform.setToTranslation(b.pos.x, .52f, b.pos.z).rotate(Vector3.Y, by); b.cab.transform.setToTranslation(b.pos.x, .9f, b.pos.z).rotate(Vector3.Y, by).translate(0, 0, -.12f); batch.render(b.body, light); batch.render(b.cab, light); }
        poseCar(); if (eye.view != Eye.FIRST) { for (int i = 0; i < 8; i++) batch.render(car[i], light); } else { batch.render(car[2], light); for (int i = 4; i < 8; i++) batch.render(car[i], light); }
        batch.end(); NeoLook.grid(camera, -115, -115, 115, 115, .02f, 5); if (flagL != null) { flagL.draw(camera); flagR.draw(camera); } if (lake != null) lake.draw(camera); if (fx != null) fx.draw(camera); Gdx.gl.glDisable(GL20.GL_DEPTH_TEST); labels();
    }
    void poseCar() {
        part(0, 0, .72f, 0); part(1, 0, 1.02f, -.18f); part(2, 0, .78f, 1.02f); part(3, 0, 1.12f, -1.55f);
        wh(4, -.82f, 1.15f, wheel); wh(5, .82f, 1.15f, wheel); wh(6, -.82f, -1.15f, 0); wh(7, .82f, -1.15f, 0);
    }
    void part(int i, float x, float y, float z) { car[i].transform.setToTranslation(pos.x, pos.y, pos.z).rotate(Vector3.Y, yaw).translate(x, y, z); }
    void wh(int i, float x, float z, float steer) { car[i].transform.setToTranslation(pos.x, pos.y, pos.z).rotate(Vector3.Y, yaw).translate(x, .4f, z).rotate(Vector3.Y, steer).rotate(Vector3.Z, 90).rotate(Vector3.Y, spin); }
    void chase(float dt) {
        float fx = MathUtils.sinDeg(yaw), fz = MathUtils.cosDeg(yaw);
        if (eye.view == Eye.FIRST) { camPos.set(pos.x + fx * .2f, 1.02f, pos.z + fz * .25f); look.set(pos.x + fx * 16f, .82f, pos.z + fz * 16f); }
        else { tmp.set(pos.x - fx * 8.8f, 3.35f, pos.z - fz * 8.8f); camPos.lerp(tmp, 1f - (float) Math.exp(-3.4f * dt)); look.set(pos.x + fx * 5f, 1.15f, pos.z + fz * 5f); }
        camera.position.set(camPos); camera.up.set(Vector3.Y); camera.lookAt(look); camera.update();
    }
    void labels() {
        hud.setLength(0); hud.append(""Speed "").append((int) speed).append(""   Lap "").append(lap).append(""/3   Place "").append(place).append(""   Time ""); clock(lapTime); hud.append(""   Best ""); if (bestLap > 0) clock(bestLap); else hud.append(""--"");
        kit.view.apply(true); kit.batch.setProjectionMatrix(kit.view.getCamera().combined); kit.batch.begin();
        kit.font.setColor(Color.WHITE); kit.font.draw(kit.batch, hud, 24, kit.view.getWorldHeight() - 20);
        String ban = banner();
        if (ban != null) { kit.font.getData().setScale(3.4f); kit.font.setColor(Color.GOLD); kit.font.draw(kit.batch, ban, kit.view.getWorldWidth() * .5f - 32, kit.view.getWorldHeight() * .5f + 28); kit.font.getData().setScale(1.7f); }
        kit.batch.end();
    }
    void clock(float t) { int x = Math.max(0, (int) (t * 10f)), m = x / 600, s = (x / 10) % 60; hud.append(m).append(':'); if (s < 10) hud.append('0'); hud.append(s).append('.').append(x % 10); }
    String banner() { if (finished) return place <= 1 ? ""1st"" : place == 2 ? ""2nd"" : place == 3 ? ""3rd"" : ""4th""; if (countdown > 3) return ""3""; if (countdown > 2) return ""2""; if (countdown > 1) return ""1""; if (countdown > 0) return ""GO""; return null; }

    @Override public void pause() { eye.hold(false); }
    @Override public void resume() { eye.hold(true); }
    @Override public void resize(int w, int h) { camera.viewportWidth = w; camera.viewportHeight = Math.max(1, h); kit.resize(w, h); }
    @Override public void dispose() {
        if (roadM != null) roadM.dispose();
        Model[] extra = {grassM, trunkM, crownM, lineM}; for (Model m : extra) if (m != null) m.dispose();
        for (Model m : bits) if (m != null) m.dispose();
        if (lake != null) lake.dispose(); if (fx != null) fx.dispose(); if (flagL != null) { flagL.dispose(); flagR.dispose(); }
        eye.hold(false); batch.dispose(); kit.dispose();
    }
}
";
    }
}
