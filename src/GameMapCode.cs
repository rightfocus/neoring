// Игра из карты: эти классы программа кладёт в проект игры на LibGDX. Уровень лежит в assets/map.json, его рисуют в редакторе.
namespace NeoRing
{
    static class GameMapCode
    {
        public const string GameMap = @"import com.badlogic.gdx.ApplicationListener;
import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.graphics.Color;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.utils.Array;
import com.badlogic.gdx.utils.JsonReader;
import com.badlogic.gdx.utils.JsonValue;

/** Карта из редактора NeoRing: assets/map.json. Метры, y вверх, углы в градусах против часовой стрелки. Файл ведёт NeoRing. */
public class GameMap {
    /** Фигура: s вид (box, tri, wedge, ball, hex, star, ramp), role что делает (wall, fall, move, jump, ice, water, coin, foe, hurt, goal, decor). */
    public static class Item {
        public String id, s, role; public float x, y, w, h, a, z, t, dx, dy, sp; public Color c;
        public boolean round() { return s.equals(""ball"") || s.equals(""star""); }
        /** Углы фигуры вокруг её середины, уже с размером, без поворота: x, y, x, y… против часовой стрелки, выпуклая. */
        public float[] corners() {
            float[] u;
            switch (s) {
                case ""tri"": u = new float[]{-.5f, -.5f, .5f, -.5f, 0, .5f}; break;
                case ""wedge"": u = new float[]{-.5f, -.5f, .5f, -.5f, .5f, .5f}; break;
                case ""hex"": case ""ball"": case ""star"": int n = s.equals(""hex"") ? 6 : 24; u = new float[n * 2]; for (int i = 0; i < n; i++) { u[i * 2] = MathUtils.cosDeg(i * 360f / n) / 2; u[i * 2 + 1] = MathUtils.sinDeg(i * 360f / n) / 2; } break;
                default: u = new float[]{-.5f, -.5f, .5f, -.5f, .5f, .5f, -.5f, .5f};
            }
            for (int i = 0; i < u.length; i += 2) { u[i] *= w; u[i + 1] *= h; } return u;
        }
    }
    public static class Hero { public String kind = ""ball"", cam = ""third""; public float x = 2, y = 2, a; }

    public String name = """", view = ""side""; public Color sky, ground; public float w, h, gravity; public final Hero hero = new Hero(); public final Array<Item> items = new Array<>();

    static JsonValue root() { return Gdx.files.internal(""map.json"").exists() ? new JsonReader().parse(Gdx.files.internal(""map.json"")) : null; }
    /** Чем играть: картой из редактора, если она включена, или кодом MyGame. Вызывать, когда окно игры уже открыто. */
    public static ApplicationListener game(java.util.function.Supplier<ApplicationListener> code) {
        JsonValue r = root(); if (r == null || !r.getBoolean(""on"", true) || r.get(""maps"") == null || r.get(""maps"").size == 0) return code.get(); return new MapGame();
    }
    /** Все уровни по порядку. */
    public static Array<GameMap> all() { Array<GameMap> l = new Array<>(); JsonValue r = root(); if (r != null) for (JsonValue m = r.get(""maps"").child; m != null; m = m.next) l.add(new GameMap(m)); return l; }

    static Color hue(String s, String or) { try { return Color.valueOf(s); } catch (RuntimeException e) { return Color.valueOf(or); } }
    GameMap(JsonValue m) {
        name = m.getString(""name"", """"); view = m.getString(""view"", ""side""); sky = hue(m.getString(""sky"", """"), ""#0A1020""); ground = hue(m.getString(""ground"", """"), ""#1B3550""); w = m.getFloat(""w"", 40); h = m.getFloat(""h"", 20); gravity = m.getFloat(""gravity"", 14);
        JsonValue q = m.get(""hero""); if (q != null) { hero.kind = q.getString(""kind"", ""ball""); hero.cam = q.getString(""cam"", ""third""); hero.x = q.getFloat(""x"", 2); hero.y = q.getFloat(""y"", 2); hero.a = q.getFloat(""a"", 0); }
        if (m.get(""items"") != null) for (JsonValue i = m.get(""items"").child; i != null; i = i.next) {
            Item t = new Item(); t.id = i.getString(""i"", """"); t.s = i.getString(""s"", ""box""); t.role = i.getString(""role"", ""wall""); t.c = hue(i.getString(""c"", """"), ""#1C8FB0""); t.x = i.getFloat(""x"", 0); t.y = i.getFloat(""y"", 0); t.w = Math.max(.05f, i.getFloat(""w"", 1)); t.h = Math.max(.05f, i.getFloat(""h"", 1)); t.a = i.getFloat(""a"", 0); t.z = i.getFloat(""z"", 0); t.t = Math.max(.05f, i.getFloat(""t"", 1)); t.dx = i.getFloat(""dx"", 0); t.dy = i.getFloat(""dy"", 0); t.sp = i.getFloat(""sp"", 2); items.add(t);
        }
    }
}
";
        public const string MapGame = @"import com.badlogic.gdx.ApplicationAdapter;
import com.badlogic.gdx.utils.Array;

/** Игра по карте из редактора: показывает уровни по порядку. Плоские уровни ведёт MapFlat, объёмные MapSolid. */
public class MapGame extends ApplicationAdapter {
    /** Один запущенный уровень. */
    interface Stage { void create(); /** true: уровень пройден */ boolean step(float dt); void draw(); void resize(int w, int h); void hold(boolean on); void dispose(); }
    Array<GameMap> maps; Stage now; int at; final MapKit kit = new MapKit(); int width = 1120, height = 630;

    @Override public void create() { maps = GameMap.all(); kit.create(); at = (kit.level - 1) % maps.size; open(); }
    void open() { if (now != null) { now.hold(false); now.dispose(); } GameMap m = maps.get(at); now = m.view.equals(""3d"") ? new MapSolid(m, kit) : new MapFlat(m, kit); now.create(); now.resize(width, height); now.hold(true); }
    @Override public void render() {
        float dt = Math.min(com.badlogic.gdx.Gdx.graphics.getDeltaTime(), .05f); int was = kit.level;
        if (now.step(dt)) { at = (at + 1) % maps.size; kit.level = at + 1; kit.play(""level""); kit.save(); kit.say(maps.get(at).name.matches(""[\\x20-\\x7e]+"") ? maps.get(at).name : ""Level "" + (at + 1)); open(); }
        else if (kit.over > 1.95f && kit.level == 1 && at != 0) { at = 0; open(); }
        now.draw(); kit.draw(dt);
    }
    @Override public void resize(int w, int h) { width = w; height = h; if (now != null) now.resize(w, h); kit.resize(w, h); }
    @Override public void pause() { if (now != null) now.hold(false); }
    @Override public void resume() { if (now != null) now.hold(true); }
    @Override public void dispose() { if (now != null) now.dispose(); kit.dispose(); }
}
";
        public const string MapFlat = @"import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Input;
import com.badlogic.gdx.graphics.Color;
import com.badlogic.gdx.graphics.GL20;
import com.badlogic.gdx.graphics.OrthographicCamera;
import com.badlogic.gdx.graphics.glutils.ShapeRenderer;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.Vector2;
import com.badlogic.gdx.physics.box2d.Body;
import com.badlogic.gdx.physics.box2d.BodyDef;
import com.badlogic.gdx.physics.box2d.Box2D;
import com.badlogic.gdx.physics.box2d.CircleShape;
import com.badlogic.gdx.physics.box2d.Contact;
import com.badlogic.gdx.physics.box2d.ContactListener;
import com.badlogic.gdx.physics.box2d.Fixture;
import com.badlogic.gdx.physics.box2d.FixtureDef;
import com.badlogic.gdx.physics.box2d.Manifold;
import com.badlogic.gdx.physics.box2d.PolygonShape;
import com.badlogic.gdx.physics.box2d.RayCastCallback;
import com.badlogic.gdx.physics.box2d.World;
import com.badlogic.gdx.utils.viewport.ExtendViewport;

/** Плоский уровень: вид сбоку или сверху по карте редактора. */
public class MapFlat implements MapGame.Stage, ContactListener, RayCastCallback {
    static final float STEP = 1f / 60f;
    static final float R = 0.45f;
    static final int WALL = 0, ICE = 1, FALL = 2, MOVE = 3, JUMP = 4, WATER = 5, COIN = 6, FOE = 7, HURT = 8, GOAL = 9, DECOR = 10;
    static final int BALL = 0, MAN = 1, OWL = 2, CAR = 3;

    final GameMap map;
    final MapKit kit;
    final boolean top;
    final Vector2 tmp = new Vector2();
    final Vector2 tmp2 = new Vector2();
    final BodyDef bd = new BodyDef();
    final FixtureDef fd = new FixtureDef();
    final float[] buf3 = new float[6];
    final float[] buf4 = new float[8];
    final float[] buf6 = new float[12];
    final float[] buf8 = new float[16];
    final float[] sx = new float[10];
    final float[] sy = new float[10];

    World world;
    Body player;
    Body support;
    OrthographicCamera cam;
    ExtendViewport view;
    ShapeRenderer pen;
    Particles parts;

    int n;
    Body[] bodies;
    Tag[] tags;
    Tag playerTag;
    int[] role, vcount;
    float[] loc, baseAng, along, dirM, ux, uy, dist, ox, oy, foeDir;
    boolean[] show, mover, chase, circ, star, pendCoin, pendStomp;
    int[] waterN, waterId;

    float acc, clock, invuln, coyote, flipT, gait, wing, roll, aim = -999f;
    float inX, inY, steer, throttle, boostX, boostY, boostT;
    boolean jumpHeld, jumpEdge, cutJump, hopped, grounded, wasGround, passNow, passed, rebuilt, goalHit;
    int groundN, playerWater, playerWid = -1, jumpI = -1;
    boolean jumpAbove, pendHurt, rayHit;
    Body rayIgnore;
    float viewL, viewB, viewR, viewT;
    int hero = BALL;

    public MapFlat(GameMap map, MapKit kit) {
        this.map = map;
        this.kit = kit;
        top = ""top"".equals(map.view);
        Box2D.init();
    }

    @Override
    public void create() {
        n = map.items.size;
        bodies = new Body[n];
        tags = new Tag[n];
        role = new int[n];
        vcount = new int[n];
        loc = new float[Math.max(1, n) * 16];
        baseAng = new float[n];
        along = new float[n];
        dirM = new float[n];
        ux = new float[n];
        uy = new float[n];
        dist = new float[n];
        ox = new float[n];
        oy = new float[n];
        foeDir = new float[n];
        show = new boolean[n];
        mover = new boolean[n];
        chase = new boolean[n];
        circ = new boolean[n];
        star = new boolean[n];
        pendCoin = new boolean[n];
        pendStomp = new boolean[n];
        waterN = new int[n];
        waterId = new int[n];
        for (int i = 0; i < n; i++) tags[i] = new Tag();
        playerTag = new Tag();
        cam = new OrthographicCamera();
        view = new ExtendViewport(20f, 11.25f, cam);
        pen = new ShapeRenderer();
        if (Options.EFFECTS) {
            parts = new Particles();
            parts.create();
            parts.floor = Float.NaN;
        }
        hero = kindOf(map.hero.kind);
        restart();
    }

    /** Всё как в начале уровня: мир, игрок, фигуры. Счёт и жизни не трогаем. */
    public void restart() {
        if (world != null) {
            world.setContactListener(null);
            world.dispose();
            world = null;
        }
        float g = top ? 0f : -Math.abs(map.gravity);
        world = new World(new Vector2(0f, g), true);
        world.setContactListener(this);
        player = null;
        support = null;
        acc = 0f;
        invuln = 0f;
        coyote = 0f;
        flipT = 0f;
        gait = 0f;
        wing = 0f;
        roll = 0f;
        grounded = false;
        wasGround = false;
        passNow = false;
        passed = false;
        goalHit = false;
        cutJump = false;
        hopped = false;
        boostT = 0f;
        groundN = 0;
        playerWater = 0;
        playerWid = -1;
        jumpI = -1;
        pendHurt = false;
        aim = -999f;
        rebuilt = true;
        for (int i = 0; i < n; i++) {
            bodies[i] = null;
            show[i] = true;
            pendCoin[i] = false;
            pendStomp[i] = false;
            waterN[i] = 0;
            waterId[i] = -1;
            along[i] = 0f;
            dirM[i] = 1f;
        }
        borders();
        for (int i = 0; i < n; i++) buildItem(i);
        buildPlayer();
        if (parts != null) parts.clear();
    }

    void borders() {
        float t = 0.5f;
        float hh = map.h + 2f;
        solidWall(-t * 0.5f, map.h * 0.5f, t, hh);
        solidWall(map.w + t * 0.5f, map.h * 0.5f, t, hh);
        solidWall(map.w * 0.5f, map.h + t * 0.5f, map.w + 2f, t);
        if (top) solidWall(map.w * 0.5f, -t * 0.5f, map.w + 2f, t);
    }

    void solidWall(float x, float y, float w, float h) {
        bd.type = BodyDef.BodyType.StaticBody;
        bd.position.set(x, y);
        bd.angle = 0f;
        bd.fixedRotation = true;
        bd.linearDamping = 0f;
        bd.angularDamping = 0f;
        Body b = world.createBody(bd);
        Tag tag = new Tag();
        tag.role = WALL;
        tag.i = -1;
        tag.solid = true;
        b.setUserData(tag);
        PolygonShape poly = new PolygonShape();
        poly.setAsBox(Math.max(0.05f, w) * 0.5f, Math.max(0.05f, h) * 0.5f);
        fd.shape = poly;
        fd.density = 0f;
        fd.friction = 0.6f;
        fd.restitution = 0f;
        fd.isSensor = false;
        b.createFixture(fd);
        poly.dispose();
    }

    void buildItem(int i) {
        GameMap.Item it = map.items.get(i);
        int r = roleOf(it.role);
        role[i] = r;
        String s = shapeOf(it.s);
        star[i] = ""star"".equals(s);
        circ[i] = false;
        mover[i] = false;
        chase[i] = false;
        baseAng[i] = it.a * MathUtils.degreesToRadians;
        ox[i] = it.x;
        oy[i] = it.y;
        float dx = it.dx, dy = it.dy;
        float len = (float) Math.hypot(dx, dy);
        dist[i] = len;
        if (len > 1e-4f) {
            ux[i] = dx / len;
            uy[i] = dy / len;
        } else {
            ux[i] = 1f;
            uy[i] = 0f;
        }
        foeDir[i] = MathUtils.cosDeg(it.a) >= 0f ? 1f : -1f;
        vcount[i] = 0;
        if (r == DECOR) {
            storeDraw(i, it, s);
            return;
        }
        boolean sensor = r == WATER || r == COIN || r == GOAL;
        boolean dynamic = r == FALL;
        boolean kinematic = r == MOVE || r == COIN || r == FOE;
        bd.type = dynamic ? BodyDef.BodyType.DynamicBody : kinematic ? BodyDef.BodyType.KinematicBody : BodyDef.BodyType.StaticBody;
        bd.position.set(it.x, it.y);
        bd.angle = baseAng[i];
        bd.fixedRotation = false;
        bd.linearDamping = top && dynamic ? 4f : 0f;
        bd.angularDamping = top && dynamic ? 4f : (dynamic ? 0.4f : 0f);
        Body b = world.createBody(bd);
        Tag tag = tags[i];
        tag.role = r;
        tag.i = i;
        tag.solid = !sensor && r != DECOR;
        tag.player = false;
        b.setUserData(tag);
        float fr = 0.6f, rest = 0f, dens = 0f;
        if (r == ICE) fr = 0f;
        else if (r == FALL) {
            fr = 0.5f;
            rest = 0.1f;
            dens = 1f;
        } else if (r == MOVE) fr = 0.9f;
        else if (r == FOE) fr = 0.4f;
        putShape(b, it, s, dens, fr, rest, sensor);
        storeDraw(i, it, s);
        bodies[i] = b;
        if (r == MOVE || (r == FOE && len > 1e-4f)) mover[i] = true;
        if (r == FOE && len <= 1e-4f) chase[i] = true;
    }

    /** Физическая форма: corners(), а ball и star — круг или 8 точек эллипса. */
    void putShape(Body b, GameMap.Item it, String s, float dens, float fr, float rest, boolean sensor) {
        boolean round = ""ball"".equals(s) || ""star"".equals(s);
        if (round && it.w == it.h) {
            CircleShape c = new CircleShape();
            c.setRadius(Math.max(0.025f, Math.min(it.w, it.h) * 0.5f));
            fd.shape = c;
            fd.density = dens;
            fd.friction = fr;
            fd.restitution = rest;
            fd.isSensor = sensor;
            b.createFixture(fd);
            c.dispose();
            return;
        }
        float[] src;
        if (round) {
            src = buf8;
            ellipse8(src, it.w, it.h);
        } else src = vertsOf(it);
        PolygonShape poly = new PolygonShape();
        try {
            poly.set(src);
        } catch (RuntimeException e) {
            poly.setAsBox(Math.max(0.025f, it.w * 0.5f), Math.max(0.025f, it.h * 0.5f));
        }
        fd.shape = poly;
        fd.density = dens;
        fd.friction = fr;
        fd.restitution = rest;
        fd.isSensor = sensor;
        b.createFixture(fd);
        poly.dispose();
    }

    void storeDraw(int i, GameMap.Item it, String s) {
        circ[i] = ""ball"".equals(s) && it.w == it.h;
        star[i] = ""star"".equals(s);
        if (circ[i] || star[i]) {
            vcount[i] = 0;
            loc[i * 16] = Math.max(0.025f, Math.min(it.w, it.h) * 0.5f);
            return;
        }
        float[] raw = ""ball"".equals(s) ? buf8 : vertsOf(it);
        if (""ball"".equals(s)) ellipse8(raw, it.w, it.h);
        vcount[i] = raw.length / 2;
        System.arraycopy(raw, 0, loc, i * 16, raw.length);
    }

    /** Ровно 3, 4, 6 или 8 вершин — иначе коробка. null и чужой вид тоже коробка. */
    float[] vertsOf(GameMap.Item it) {
        float[] raw = it.s == null ? null : it.corners();
        int nv = raw == null ? 0 : raw.length / 2;
        float[] src = nv == 3 ? buf3 : nv == 4 ? buf4 : nv == 6 ? buf6 : nv == 8 ? buf8 : null;
        if (src == null || raw == null) {
            boxVerts(buf4, Math.max(0.05f, it.w), Math.max(0.05f, it.h));
            return buf4;
        }
        System.arraycopy(raw, 0, src, 0, nv * 2);
        return src;
    }

    static void ellipse8(float[] d, float w, float h) {
        float rx = Math.max(0.025f, w * 0.5f);
        float ry = Math.max(0.025f, h * 0.5f);
        for (int k = 0; k < 8; k++) {
            float a = k * 45f * MathUtils.degreesToRadians;
            d[k * 2] = MathUtils.cos(a) * rx;
            d[k * 2 + 1] = MathUtils.sin(a) * ry;
        }
    }

    static void boxVerts(float[] d, float w, float h) {
        float hx = w * 0.5f, hy = h * 0.5f;
        d[0] = -hx;
        d[1] = -hy;
        d[2] = hx;
        d[3] = -hy;
        d[4] = hx;
        d[5] = hy;
        d[6] = -hx;
        d[7] = hy;
    }

    void buildPlayer() {
        GameMap.Hero h = map.hero;
        hero = kindOf(h.kind);
        bd.type = BodyDef.BodyType.DynamicBody;
        bd.position.set(h.x, h.y);
        bd.angle = h.a * MathUtils.degreesToRadians;
        // сбоку человечек и сова не крутятся; сверху лицом управляем сами, машинка свободна
        bd.fixedRotation = hero == MAN || hero == OWL || (top && hero != CAR);
        bd.linearDamping = top ? 4f : 0f;
        bd.angularDamping = top ? 4f : (hero == BALL ? 0.15f : 0.4f);
        player = world.createBody(bd);
        playerTag.role = -1;
        playerTag.i = -1;
        playerTag.player = true;
        playerTag.solid = true;
        player.setUserData(playerTag);
        player.setSleepingAllowed(false);
        player.setBullet(true);
        float dens = 1.2f, fr = hero == BALL ? 0.8f : hero == CAR ? 0.7f : 0.25f;
        if (hero == CAR) {
            PolygonShape poly = new PolygonShape();
            poly.setAsBox(0.85f, 0.4f);
            fd.shape = poly;
            fd.density = dens;
            fd.friction = fr;
            fd.restitution = 0.02f;
            fd.isSensor = false;
            player.createFixture(fd);
            poly.dispose();
        } else {
            CircleShape c = new CircleShape();
            c.setRadius(R);
            fd.shape = c;
            fd.density = dens;
            fd.friction = fr;
            fd.restitution = hero == BALL ? 0.12f : 0f;
            fd.isSensor = false;
            player.createFixture(fd);
            c.dispose();
        }
    }

    static int roleOf(String r) {
        if (r == null) return WALL;
        switch (r) {
            case ""wall"": return WALL;
            case ""ice"": return ICE;
            case ""fall"": return FALL;
            case ""move"": return MOVE;
            case ""jump"": return JUMP;
            case ""water"": return WATER;
            case ""coin"": return COIN;
            case ""foe"": return FOE;
            case ""hurt"": return HURT;
            case ""goal"": return GOAL;
            case ""decor"": return DECOR;
            default: return WALL;
        }
    }

    static String shapeOf(String s) {
        if (s == null) return ""box"";
        switch (s) {
            case ""box"":
            case ""tri"":
            case ""wedge"":
            case ""ball"":
            case ""hex"":
            case ""star"":
            case ""ramp"":
                return s;
            default:
                return ""box"";
        }
    }

    static int kindOf(String k) {
        if (""man"".equals(k)) return MAN;
        if (""owl"".equals(k)) return OWL;
        if (""car"".equals(k)) return CAR;
        return BALL;
    }

    @Override
    public boolean step(float dt) {
        if (passed || world == null) return false;
        if (dt < 0f) dt = 0f;
        clock += dt;
        if (invuln > 0f) invuln -= dt;
        readInput();
        acc += dt;
        if (acc > STEP * 5f) acc = STEP * 5f;
        passNow = false;
        int guard = 0;
        while (acc >= STEP && guard++ < 5) {
            acc -= STEP;
            tick(STEP);
            if (rebuilt || passNow) break;
        }
        if (player != null) {
            float vx = player.getLinearVelocity().x;
            gait += Math.abs(vx) * dt;
            roll += vx * dt;
            if (!grounded) wing += dt * 14f;
            follow(dt);
        }
        if (parts != null) parts.step(dt);
        if (passNow) {
            passed = true;
            return true;
        }
        return false;
    }

    void tick(float dt) {
        rebuilt = false;
        hopped = false;
        float fallVy = player != null ? player.getLinearVelocity().y : 0f;
        movers(dt);
        coins(dt);
        foes(dt);
        buoy(dt);
        drive(dt);
        groundN = 0;
        support = null;
        world.step(dt, 7, 3);
        grounded = groundN > 0;
        if (hopped) coyote = 0f;
        else if (grounded) coyote = 0.1f;
        else coyote -= dt;
        if (player != null && grounded && !wasGround && fallVy < -2f) dust();
        wasGround = grounded;
        events();
    }

    void readInput() {
        float kx = 0f, ky = 0f;
        if (down(Input.Keys.A) || down(Input.Keys.LEFT)) kx -= 1f;
        if (down(Input.Keys.D) || down(Input.Keys.RIGHT)) kx += 1f;
        if (down(Input.Keys.W) || down(Input.Keys.UP)) ky += 1f;
        if (down(Input.Keys.S) || down(Input.Keys.DOWN)) ky -= 1f;
        boolean jump = down(Input.Keys.SPACE);
        float st = kx;
        float gas = ky > 0f ? ky : 0f;
        float brake = ky < 0f ? -ky : 0f;
        if (Pad.on) {
            kx += Pad.x;
            ky += Pad.y;
            st += Pad.steer + Pad.x;
            if (Pad.gas > gas) gas = Pad.gas;
            if (Pad.y > gas) gas = Pad.y;
            if (Pad.brake > brake) brake = Pad.brake;
            if (-Pad.y > brake) brake = -Pad.y;
            if (!top && Pad.y > 0.55f) jump = true;
        }
        if (Options.TOUCH) {
            int sw = Gdx.graphics.getWidth();
            int sh = Gdx.graphics.getHeight();
            if (sw < 1) sw = 1;
            if (sh < 1) sh = 1;
            for (int p = 0; p < 4; p++) {
                if (!Gdx.input.isTouched(p)) continue;
                float sx = Gdx.input.getX(p);
                float sy = Gdx.input.getY(p);
                if (!top && hero != CAR) {
                    if (sx >= sw * 0.5f) jump = true;
                    else kx += sx < sw * 0.25f ? -1f : 1f;
                } else {
                    float cx = sx < sw * 0.5f ? sw * 0.25f : sw * 0.75f;
                    float dx = MathUtils.clamp((sx - cx) / (sw * 0.18f), -1f, 1f);
                    float dy = MathUtils.clamp((sh * 0.62f - sy) / (sh * 0.28f), -1f, 1f);
                    kx += dx;
                    ky += dy;
                    st += dx;
                    if (dy > 0.15f) gas = Math.max(gas, dy);
                    if (dy < -0.15f) brake = Math.max(brake, -dy);
                    if (!top && sy < sh * 0.28f) jump = true;
                }
            }
        }
        if (!top && ky > 0.4f && hero != CAR) jump = true;
        inX = MathUtils.clamp(kx, -1f, 1f);
        inY = MathUtils.clamp(ky, -1f, 1f);
        steer = MathUtils.clamp(st, -1f, 1f);
        throttle = MathUtils.clamp(gas - brake, -1f, 1f);
        jumpEdge = jump && !jumpHeld;
        jumpHeld = jump;
    }

    static boolean down(int key) {
        return Gdx.input.isKeyPressed(key);
    }

    void drive(float dt) {
        if (player == null) return;
        if (top && boostT > 0f) {
            boostT -= dt;
            player.setLinearVelocity(boostX, boostY);
            return;
        }
        float damp = 1f + dt * player.getLinearDamping();
        float slow = playerWater > 0 && top ? 0.5f : 1f;
        if (top) driveTop(dt, damp, slow);
        else if (hero == CAR) driveCarSide(dt);
        else if (hero == BALL) driveBallSide(dt);
        else driveRunSide(dt);
    }

    boolean icy() {
        if (support == null) return false;
        Object u = support.getUserData();
        return u instanceof Tag && ((Tag) u).role == ICE;
    }

    void driveRunSide(float dt) {
        float px = 0f, py = 0f;
        if (support != null) {
            Vector2 v = support.getLinearVelocity();
            px = v.x;
            py = v.y;
        }
        boolean ice = icy();
        Vector2 lv = player.getLinearVelocity();
        float vx = lv.x - px;
        float vy = lv.y;
        float cap = playerWater > 0 ? 4.2f : 7f;
        float want = inX * cap;
        if (grounded && inX == 0f) vx = approach(vx, 0f, (ice ? 2f : 38f) * dt);
        else if (inX != 0f) vx = approach(vx, want, (grounded ? (ice ? 9f : 50f) : 15f) * dt);
        if (jumpEdge && (grounded || coyote > 0f)) {
            vy = 9f + Math.max(0f, py);
            hopped = true;
            cutJump = true;
            jumpEdge = false;
            kit.play(kit.jump);
        }
        if (cutJump && !jumpHeld && vy > 0f) {
            vy *= 0.42f;
            cutJump = false;
        }
        if (vy <= 0f) cutJump = false;
        if (!hopped && grounded && vy < py) vy = py;
        player.setLinearVelocity(vx + px, vy);
    }

    void driveBallSide(float dt) {
        float px = 0f, py = 0f;
        if (support != null && grounded) {
            Vector2 v = support.getLinearVelocity();
            px = v.x;
            py = v.y;
        }
        Vector2 lv = player.getLinearVelocity();
        float rel = lv.x - px;
        float w = player.getAngularVelocity();
        float wantW = -inX * (7f / R);
        float grip = icy() ? 0.35f : 1f;
        player.applyTorque(MathUtils.clamp(wantW - w, -28f, 28f) * 2.2f * grip, true);
        if (Math.abs(rel) < 9f) player.applyForceToCenter(inX * (grounded ? 26f : 10f) * grip, 0f, true);
        float vy = lv.y;
        if (grounded && vy < py) vy = py;
        player.setLinearVelocity(rel + px, vy);
    }

    void driveCarSide(float dt) {
        float ang = player.getAngle();
        float c = MathUtils.cos(ang);
        float s = MathUtils.sin(ang);
        float px = 0f, py = 0f;
        if (support != null && grounded) {
            Vector2 v = support.getLinearVelocity();
            px = v.x;
            py = v.y;
        }
        Vector2 lv = player.getLinearVelocity();
        float rx = lv.x - px;
        float ry = lv.y - py;
        float fwd = rx * c + ry * s;
        float lat = rx * -s + ry * c;
        float throttleNow = throttle;
        if (Math.abs(throttleNow) < 0.05f) throttleNow = inX;
        boolean ice = icy();
        fwd = approach(fwd, throttleNow * 12f, (ice ? 7f : 24f) * dt);
        if (!ice) lat *= 1f - Math.min(0.5f, dt * 4f);
        player.setLinearVelocity(c * fwd - s * lat + px, s * fwd + c * lat + py);
        if (MathUtils.cos(ang) < 0f) flipT += dt;
        else flipT = 0f;
        if (flipT > 2f) {
            float x = player.getPosition().x;
            float y = player.getPosition().y;
            player.setTransform(x, y + 0.75f, 0f);
            player.setLinearVelocity(MathUtils.clamp(fwd, -6f, 6f), 1f);
            player.setAngularVelocity(0f);
            flipT = 0f;
        }
    }

    void driveTop(float dt, float damp, float slow) {
        if (hero == CAR) {
            float ang = player.getAngle();
            float fx = MathUtils.cos(ang);
            float fy = MathUtils.sin(ang);
            Vector2 lv = player.getLinearVelocity();
            float fwd = lv.x * fx + lv.y * fy;
            float lat = lv.x * -fy + lv.y * fx;
            lat *= Math.max(0f, 1f - dt * 14f);
            float max = 14f * slow;
            fwd = approach(fwd, throttle * max, (Math.abs(throttle) > 0.05f ? 22f : 10f) * dt);
            float sp = Math.abs(fwd);
            if (sp > 0.45f) {
                float back = fwd >= 0f ? 1f : -1f;
                float turn = -steer * back * MathUtils.clamp(sp / 6f, 0.35f, 1.5f) * 2.6f;
                player.setAngularVelocity(turn * (1f + dt * 4f));
            } else player.setAngularVelocity(0f);
            player.setLinearVelocity((fx * fwd - fy * lat) * damp, (fy * fwd + fx * lat) * damp);
            return;
        }
        float len = (float) Math.hypot(inX, inY);
        float ix = inX, iy = inY;
        if (len > 1f) {
            ix /= len;
            iy /= len;
            len = 1f;
        }
        if (len < 0.08f) return; // тормозит linearDamping
        float sp = 6f * slow;
        player.setLinearVelocity(ix * sp * damp, iy * sp * damp);
        float x = player.getPosition().x;
        float y = player.getPosition().y;
        player.setTransform(x, y, MathUtils.atan2(iy, ix));
    }

    void movers(float dt) {
        for (int i = 0; i < n; i++) {
            if (!mover[i] || bodies[i] == null) continue;
            float len = dist[i];
            float sp = Math.abs(map.items.get(i).sp);
            if (len < 1e-4f || sp < 1e-4f) {
                bodies[i].setLinearVelocity(0f, 0f);
                continue;
            }
            float zone = Math.min(0.45f, len * 0.3f);
            float edge = Math.min(along[i], len - along[i]);
            float k = zone < 0.02f ? 1f : MathUtils.clamp(edge / zone, 0.22f, 1f);
            along[i] += dirM[i] * sp * k * dt;
            if (along[i] >= len) {
                along[i] = len;
                dirM[i] = -1f;
            } else if (along[i] <= 0f) {
                along[i] = 0f;
                dirM[i] = 1f;
            }
            float tx = ox[i] + ux[i] * along[i];
            float ty = oy[i] + uy[i] * along[i];
            float x = bodies[i].getPosition().x;
            float y = bodies[i].getPosition().y;
            float vx = (tx - x) / dt;
            float vy = (ty - y) / dt;
            float vm = (float) Math.hypot(vx, vy);
            float cap = sp * 1.35f;
            if (vm > cap && vm > 1e-4f) {
                vx *= cap / vm;
                vy *= cap / vm;
            }
            bodies[i].setLinearVelocity(vx, vy);
        }
    }

    void coins(float dt) {
        for (int i = 0; i < n; i++) {
            if (role[i] != COIN || bodies[i] == null || !show[i]) continue;
            float a = baseAng[i] + MathUtils.sin(clock * 1.7f + i * 0.7f) * 0.2f;
            float x = bodies[i].getPosition().x;
            float y = bodies[i].getPosition().y;
            bodies[i].setTransform(x, y, a);
        }
    }

    void foes(float dt) {
        float px = player.getPosition().x;
        float py = player.getPosition().y;
        for (int i = 0; i < n; i++) {
            if (!chase[i] || bodies[i] == null || !show[i]) continue;
            GameMap.Item it = map.items.get(i);
            float sp = Math.abs(it.sp);
            float x = bodies[i].getPosition().x;
            float y = bodies[i].getPosition().y;
            if (top) {
                float dx = px - x, dy = py - y;
                float d2 = dx * dx + dy * dy;
                if (d2 < 64f && d2 > 1e-4f) {
                    float d = (float) Math.sqrt(d2);
                    bodies[i].setLinearVelocity(dx / d * sp, dy / d * sp);
                    bodies[i].setTransform(x, y, MathUtils.atan2(dy, dx));
                } else bodies[i].setLinearVelocity(0f, 0f);
            } else {
                float hw = Math.max(0.15f, it.w * 0.5f);
                float hh = Math.max(0.15f, it.h * 0.5f);
                boolean turn = false;
                if (x < 0.35f && foeDir[i] < 0f) turn = true;
                if (x > map.w - 0.35f && foeDir[i] > 0f) turn = true;
                rayIgnore = bodies[i];
                if (ray(x, y, x + foeDir[i] * (hw + 0.18f), y)) turn = true;
                boolean below = ray(x, y, x, y - hh - 0.35f);
                boolean ahead = ray(x + foeDir[i] * (hw + 0.12f), y, x + foeDir[i] * (hw + 0.12f), y - hh - 0.45f);
                if (below && !ahead) turn = true;
                if (along[i] > 0f) along[i] -= dt;
                else if (turn) {
                    foeDir[i] = -foeDir[i];
                    along[i] = 0.28f;
                }
                bodies[i].setLinearVelocity(foeDir[i] * sp, 0f);
            }
        }
    }

    boolean ray(float x1, float y1, float x2, float y2) {
        rayHit = false;
        world.rayCast(this, x1, y1, x2, y2);
        return rayHit;
    }

    @Override
    public float reportRayFixture(Fixture f, Vector2 point, Vector2 normal, float fraction) {
        if (f.isSensor() || f.getBody() == rayIgnore || f.getBody() == player) return -1f;
        rayHit = true;
        return fraction;
    }

    void buoy(float dt) {
        if (player != null && !top) player.setLinearDamping(playerWater > 0 ? 2.6f : 0f);
        if (player != null && top) player.setLinearDamping(playerWater > 0 ? 8f : 4f);
        if (playerWater > 0 && !top && player != null) lift(player, playerWid, dt);
        for (int i = 0; i < n; i++) {
            if (bodies[i] == null || role[i] != FALL || waterN[i] <= 0) continue;
            if (top) {
                if (along[i] < 0.5f) {
                    Vector2 v = bodies[i].getLinearVelocity();
                    bodies[i].setLinearVelocity(v.x * 0.5f, v.y * 0.5f);
                }
                along[i] = 1f;
                bodies[i].setLinearDamping(8f);
            } else {
                lift(bodies[i], waterId[i], dt);
                bodies[i].setLinearDamping(2.8f);
            }
        }
        if (top) {
            for (int i = 0; i < n; i++) {
                if (bodies[i] == null || role[i] != FALL || waterN[i] > 0) continue;
                bodies[i].setLinearDamping(4f);
                along[i] = 0f;
            }
        } else {
            for (int i = 0; i < n; i++) {
                if (bodies[i] == null || role[i] != FALL || waterN[i] > 0) continue;
                bodies[i].setLinearDamping(0.05f);
            }
        }
    }

    void lift(Body b, int wid, float dt) {
        if (wid < 0 || wid >= n || bodies[wid] == null) {
            b.applyForceToCenter(0f, b.getMass() * Math.abs(map.gravity) * 1.1f, true);
            return;
        }
        GameMap.Item w = map.items.get(wid);
        tmp.set(b.getWorldCenter());
        tmp2.set(bodies[wid].getLocalPoint(tmp));
        float sub = (w.h * 0.5f - tmp2.y) / Math.max(0.05f, w.h);
        sub = MathUtils.clamp(sub, 0.15f, 1f);
        float force = b.getMass() * Math.abs(map.gravity) * (1.55f * sub);
        b.applyForceToCenter(0f, force, true);
        Vector2 v = b.getLinearVelocity();
        float drag = 1f - Math.min(0.45f, dt * 3f);
        b.setLinearVelocity(v.x * drag, v.y);
    }

    void events() {
        boolean stomped = false;
        for (int i = 0; i < n; i++) {
            if (!pendStomp[i]) continue;
            pendStomp[i] = false;
            if (!show[i] || role[i] != FOE) continue;
            show[i] = false;
            kit.score++;
            kill(i);
            stomped = true;
            spark(player.getPosition().x, player.getPosition().y);
        }
        if (stomped && player != null) {
            float vx = player.getLinearVelocity().x;
            float vy = player.getLinearVelocity().y;
            player.setLinearVelocity(vx, Math.max(vy, 9.5f));
            cutJump = false;
        }
        if (goalHit) {
            takeCoins();
            goalHit = false;
            passNow = true;
            return;
        }
        boolean pit = !top && player != null && player.getPosition().y < -3f;
        boolean danger = (pendHurt || pit) && invuln <= 0f;
        if (!danger) takeCoins();
        if (danger) {
            pendHurt = false;
            boom();
            if (kit.hurt()) {
                restart();
                return;
            }
            invuln = 1.5f;
        } else pendHurt = false;
        if (pit && player != null) {
            respawn();
            jumpI = -1;
            boostT = 0f;
        }
        if (danger) takeCoins();
        if (jumpI >= 0 && player != null && jumpI < n && bodies[jumpI] != null) {
            int j = jumpI;
            jumpI = -1;
            if (!top && jumpAbove) {
                float vx = player.getLinearVelocity().x;
                player.setLinearVelocity(vx, 13f);
                cutJump = false;
                kit.play(kit.jump);
            } else if (top) {
                float x = player.getPosition().x;
                float y = player.getPosition().y;
                float jx = bodies[j].getPosition().x;
                float jy = bodies[j].getPosition().y;
                float dx = x - jx, dy = y - jy;
                float d = (float) Math.hypot(dx, dy);
                if (d < 0.001f) {
                    dx = 0f;
                    dy = 1f;
                    d = 1f;
                }
                boostX = dx / d * 12f;
                boostY = dy / d * 12f;
                boostT = 0.22f;
                player.setLinearVelocity(boostX, boostY);
            }
        } else jumpI = -1;
    }

    void takeCoins() {
        for (int i = 0; i < n; i++) {
            if (!pendCoin[i]) continue;
            pendCoin[i] = false;
            if (!show[i] || role[i] != COIN) continue;
            show[i] = false;
            kit.score++;
            kit.best = Math.max(kit.best, kit.score);
            kit.play(kit.star);
            kit.save();
            float x = ox[i], y = oy[i];
            if (bodies[i] != null) {
                x = bodies[i].getPosition().x;
                y = bodies[i].getPosition().y;
            }
            spark(x, y);
            kill(i);
        }
    }

    void respawn() {
        GameMap.Hero h = map.hero;
        player.setTransform(h.x, h.y, h.a * MathUtils.degreesToRadians);
        player.setLinearVelocity(0f, 0f);
        player.setAngularVelocity(0f);
        flipT = 0f;
    }

    void kill(int i) {
        if (bodies[i] == null) return;
        if (support == bodies[i]) support = null;
        world.destroyBody(bodies[i]);
        bodies[i] = null;
    }

    void dust() {
        if (parts == null || player == null) return;
        float x = player.getPosition().x;
        float y = player.getPosition().y - (hero == CAR ? 0.4f : R);
        parts.burst(Particles.SMOKE, x, y, 0f, 12, 0.18f);
    }

    void spark(float x, float y) {
        if (parts == null) return;
        parts.burst(Particles.SPARKS, x, y, 0.2f, 16, 0.14f);
    }

    void boom() {
        if (parts == null || player == null) return;
        float x = player.getPosition().x;
        float y = player.getPosition().y;
        parts.burst(Particles.FIRE, x, y, 0.3f, 18, 0.4f);
        parts.burst(Particles.SPARKS, x, y, 0.3f, 14, 0.22f);
        parts.burst(Particles.SMOKE, x, y, 0.2f, 8, 0.3f);
    }

    @Override
    public void beginContact(Contact c) {
        Fixture fa = c.getFixtureA();
        Fixture fb = c.getFixtureB();
        Tag a = (Tag) fa.getBody().getUserData();
        Tag b = (Tag) fb.getBody().getUserData();
        if (a == null || b == null) return;
        touchWater(a, b, 1);
        touchWater(b, a, 1);
        Tag other;
        Fixture of;
        float ny = c.getWorldManifold().getNormal().y;
        if (a.player) {
            other = b;
            of = fb;
        } else if (b.player) {
            other = a;
            of = fa;
            ny = -ny;
        } else return;
        int i = other.i;
        if (other.role == COIN && i >= 0) pendCoin[i] = true;
        if (other.role == GOAL) goalHit = true;
        if (other.role == HURT) pendHurt = true;
        if (other.role == JUMP && i >= 0 && jumpI < 0) {
            jumpI = i;
            float py = player.getPosition().y;
            float oy = of.getBody().getPosition().y;
            jumpAbove = ny > 0.42f || (ny > 0.15f && py > oy && player.getLinearVelocity().y <= 0.5f);
        }
        if (other.role == FOE && i >= 0 && show[i]) {
            float py = player.getPosition().y;
            float fy = of.getBody().getPosition().y;
            float vy = player.getLinearVelocity().y;
            float above = fy + map.items.get(i).h * 0.2f;
            if (!top && py > above && (ny > 0.5f || vy < -1.2f)) pendStomp[i] = true;
            else pendHurt = true;
        }
    }

    @Override
    public void endContact(Contact c) {
        Fixture fa = c.getFixtureA();
        Fixture fb = c.getFixtureB();
        Object ua = fa.getBody().getUserData();
        Object ub = fb.getBody().getUserData();
        if (!(ua instanceof Tag) || !(ub instanceof Tag)) return;
        Tag a = (Tag) ua;
        Tag b = (Tag) ub;
        touchWater(a, b, -1);
        touchWater(b, a, -1);
    }

    void touchWater(Tag who, Tag water, int d) {
        if (water.role != WATER || water.i < 0) return;
        if (who.player) {
            playerWater += d;
            if (playerWater < 0) playerWater = 0;
            if (d > 0) playerWid = water.i;
        } else if (who.role == FALL && who.i >= 0) {
            waterN[who.i] += d;
            if (waterN[who.i] < 0) waterN[who.i] = 0;
            if (d > 0) waterId[who.i] = water.i;
        }
    }

    @Override
    public void preSolve(Contact c, Manifold m) {
        Fixture fa = c.getFixtureA();
        Fixture fb = c.getFixtureB();
        Tag a = (Tag) fa.getBody().getUserData();
        Tag b = (Tag) fb.getBody().getUserData();
        if (a == null || b == null) return;
        Fixture other;
        float ny = c.getWorldManifold().getNormal().y;
        if (a.player) {
            other = fb;
        } else if (b.player) {
            other = fa;
            ny = -ny;
        } else return;
        if (other.isSensor()) return;
        if (ny > 0.5f) {
            groundN++;
            support = other.getBody();
        }
    }

    @Override
    public void postSolve(Contact c, com.badlogic.gdx.physics.box2d.ContactImpulse impulse) {
    }

    void follow(float dt) {
        if (view == null || player == null) return;
        float vw = view.getWorldWidth();
        float vh = view.getWorldHeight();
        if (vw < 1f || vh < 1f) return;
        cam.viewportWidth = vw;
        cam.viewportHeight = vh;
        float px = player.getPosition().x;
        float py = player.getPosition().y;
        float tx = map.w <= vw ? map.w * 0.5f : MathUtils.clamp(px, vw * 0.5f, map.w - vw * 0.5f);
        float ty = map.h <= vh ? map.h * 0.5f : MathUtils.clamp(py, vh * 0.5f, map.h - vh * 0.5f);
        if (aim < -100f) {
            cam.position.set(tx, ty, 0f);
            aim = 0f;
        } else {
            float k = 1f - (float) Math.exp(-dt * 6f);
            cam.position.x += (tx - cam.position.x) * k;
            cam.position.y += (ty - cam.position.y) * k;
        }
        cam.update();
    }

    @Override
    public void draw() {
        if (pen == null || cam == null || view == null) return;
        view.apply(false);
        if (cam.viewportWidth < 1f) {
            cam.viewportWidth = view.getWorldWidth();
            cam.viewportHeight = view.getWorldHeight();
            cam.update();
        }
        Gdx.gl.glClearColor(map.sky.r, map.sky.g, map.sky.b, 1f);
        Gdx.gl.glClear(GL20.GL_COLOR_BUFFER_BIT);
        Gdx.gl.glEnable(GL20.GL_BLEND);
        Gdx.gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        pen.setProjectionMatrix(cam.combined);
        viewL = cam.position.x - cam.viewportWidth * 0.5f - 1.5f;
        viewR = cam.position.x + cam.viewportWidth * 0.5f + 1.5f;
        viewB = cam.position.y - cam.viewportHeight * 0.5f - 1.5f;
        viewT = cam.position.y + cam.viewportHeight * 0.5f + 1.5f;
        pen.begin(ShapeRenderer.ShapeType.Filled);
        if (top) NeoLook.table(pen, map.w, map.h, 1f, viewL, viewB, viewR, viewT, map.ground);
        else NeoLook.sky(pen, viewL, viewB, viewR - viewL, viewT - viewB, cam.position.x * 0.35f, map.sky);
        drawPass(true, false);
        drawPass(false, false);
        drawHero();
        drawPass(false, true);
        pen.end();
        if (parts != null) parts.draw(cam);
    }



    void drawPass(boolean decor, boolean water) {
        for (int i = 0; i < n; i++) {
            if (!show[i]) continue;
            boolean isDecor = role[i] == DECOR;
            boolean isWater = role[i] == WATER;
            if (decor != isDecor) continue;
            if (!decor && water != isWater) continue;
            GameMap.Item it = map.items.get(i);
            float x, y, a;
            if (bodies[i] != null) {
                x = bodies[i].getPosition().x;
                y = bodies[i].getPosition().y;
                a = bodies[i].getAngle();
            } else {
                x = it.x;
                y = it.y;
                a = baseAng[i];
            }
            float reach = 0.5f * (Math.abs(it.w) + Math.abs(it.h)) + 0.4f;
            if (x + reach < viewL || x - reach > viewR || y + reach < viewB || y - reach > viewT) continue;
            Color c = it.c != null ? it.c : Color.WHITE;
            if (isWater) drawWater(i, it, x, y, a, c);
            else drawThing(i, it, x, y, a, c, 1f);
        }
    }

    /** Фигура в общем стиле: сияние вокруг, светлый край, тёмная середина. */
    void drawThing(int i, GameMap.Item it, float x, float y, float a, Color c, float alpha) {
        float w = Math.max(0.05f, it.w), h = Math.max(0.05f, it.h), line = Math.min(0.07f, Math.min(w, h) * 0.22f);
        for (int k = 3; k > 0; k--) { float o = k * 0.11f; pen.setColor(c.r, c.g, c.b, 0.11f * alpha); form(i, it, x, y, a, 1f + o / w, 1f + o / h); }
        NeoLook.rim(c, tone); tone.a = alpha; pen.setColor(tone); form(i, it, x, y, a, 1f, 1f);
        if (role[i] == COIN || role[i] == GOAL) tone.set(c.r, c.g, c.b, alpha); else { NeoLook.fill(c, tone); tone.a = alpha; }
        pen.setColor(tone); form(i, it, x, y, a, 1f - 2f * line / w, 1f - 2f * line / h);
    }

    final Color tone = new Color();

    void form(int i, GameMap.Item it, float x, float y, float a, float sx, float sy) {
        if (star[i]) drawStar(x, y, it.w * 0.5f * sx, it.h * 0.5f * sy, a, 1f);
        else if (circ[i]) pen.circle(x, y, loc[i * 16] * sx, 24);
        else if (""ball"".equals(shapeOf(it.s))) ellipse(x, y, it.w * 0.5f * sx, it.h * 0.5f * sy, a, 20);
        else fan(i, x, y, a, sx, sy, 0f);
    }

    void drawWater(int i, GameMap.Item it, float x, float y, float a, Color c) {
        pen.setColor(c.r, c.g, c.b, 0.42f);
        if (circ[i]) pen.circle(x, y, loc[i * 16], 18);
        else if (star[i]) drawStar(x, y, it.w * 0.5f, it.h * 0.5f, a, 1f);
        else if (""ball"".equals(shapeOf(it.s))) ellipse(x, y, it.w * 0.5f, it.h * 0.5f, a, 16);
        else fan(i, x, y, a, 1f, 1f, 0f);
        float cos = MathUtils.cos(a), sin = MathUtils.sin(a);
        pen.setColor(Math.min(1f, c.r + 0.25f), Math.min(1f, c.g + 0.25f), Math.min(1f, c.b + 0.25f), 0.75f);
        int seg = 6;
        float prevLx = 0f, prevLy = 0f, prevWx = 0f, prevWy = 0f;
        for (int k = 0; k <= seg; k++) {
            float t = k / (float) seg;
            float lx = -it.w * 0.5f + it.w * t;
            float wave = MathUtils.sin(clock * 3.2f + lx * 2.4f + i) * Math.min(0.12f, it.h * 0.12f);
            float ly = it.h * 0.5f + wave;
            float wx = x + lx * cos - ly * sin;
            float wy = y + lx * sin + ly * cos;
            if (k > 0) {
                float by0 = prevLy - Math.min(0.18f, it.h * 0.18f);
                float by1 = ly - Math.min(0.18f, it.h * 0.18f);
                float bx0 = x + prevLx * cos - by0 * sin;
                float bwy0 = y + prevLx * sin + by0 * cos;
                float bx1 = x + lx * cos - by1 * sin;
                float bwy1 = y + lx * sin + by1 * cos;
                pen.triangle(prevWx, prevWy, wx, wy, bx1, bwy1);
                pen.triangle(prevWx, prevWy, bx1, bwy1, bx0, bwy0);
            }
            prevLx = lx;
            prevLy = ly;
            prevWx = wx;
            prevWy = wy;
        }
    }

    void fan(int i, float x, float y, float ang, float sxScale, float syScale, float lift) {
        int nv = vcount[i];
        if (nv < 3) return;
        float cos = MathUtils.cos(ang), sin = MathUtils.sin(ang);
        int o = i * 16;
        float lx = loc[o] * sxScale;
        float ly = loc[o + 1] * syScale + lift;
        float x0 = x + lx * cos - ly * sin;
        float y0 = y + lx * sin + ly * cos;
        lx = loc[o + 2] * sxScale;
        ly = loc[o + 3] * syScale + lift;
        float px = x + lx * cos - ly * sin;
        float py = y + lx * sin + ly * cos;
        for (int k = 2; k < nv; k++) {
            lx = loc[o + k * 2] * sxScale;
            ly = loc[o + k * 2 + 1] * syScale + lift;
            float qx = x + lx * cos - ly * sin;
            float qy = y + lx * sin + ly * cos;
            pen.triangle(x0, y0, px, py, qx, qy);
            px = qx;
            py = qy;
        }
    }

    void ellipse(float x, float y, float rx, float ry, float ang, int seg) {
        float cos = MathUtils.cos(ang), sin = MathUtils.sin(ang);
        float px = 0f, py = 0f;
        for (int k = 0; k <= seg; k++) {
            float t = k * MathUtils.PI2 / seg;
            float lx = MathUtils.cos(t) * rx;
            float ly = MathUtils.sin(t) * ry;
            float wx = x + lx * cos - ly * sin;
            float wy = y + lx * sin + ly * cos;
            if (k > 0) pen.triangle(x, y, px, py, wx, wy);
            px = wx;
            py = wy;
        }
    }

    void drawStar(float x, float y, float rx, float ry, float ang, float scale) {
        rx *= scale;
        ry *= scale;
        for (int k = 0; k < 10; k++) {
            float t = ang + MathUtils.degreesToRadians * (-90f + k * 36f);
            float rad = (k & 1) == 0 ? 1f : 0.4f;
            sx[k] = x + MathUtils.cos(t) * rx * rad;
            sy[k] = y + MathUtils.sin(t) * ry * rad;
        }
        for (int k = 0; k < 10; k++) {
            int j = (k + 1) % 10;
            pen.triangle(x, y, sx[k], sy[k], sx[j], sy[j]);
        }
    }

    void drawHero() {
        if (player == null) return;
        if (invuln > 0f && ((int) (clock * 14f) & 1) == 0) return;
        float x = player.getPosition().x;
        float y = player.getPosition().y;
        if (x < viewL - 2f || x > viewR + 2f || y < viewB - 2f || y > viewT + 2f) return;
        float ang = player.getAngle();
        float vx = player.getLinearVelocity().x;
        if (hero == BALL) drawBall(x, y, ang, vx);
        else if (hero == MAN) drawMan(x, y, ang, vx);
        else if (hero == OWL) drawOwl(x, y, ang);
        else drawCar(x, y, ang, vx);
    }

    void drawBall(float x, float y, float ang, float vx) {
        NeoLook.orb(pen, x, y, R, 1f, 0.24f, 0.66f);
        float spin = top ? ang : -roll / R;
        float cx = MathUtils.cos(spin) * R * 0.45f;
        float cy = MathUtils.sin(spin) * R * 0.45f;
        pen.setColor(0.85f, 0.22f, 0.42f, 1f);
        pen.circle(x + cx, y + cy, R * 0.22f, 10);
        pen.circle(x - cy * 0.7f, y + cx * 0.7f, R * 0.12f, 8);
        pen.setColor(1f, 0.92f, 0.95f, 0.95f);
        pen.circle(x - R * 0.28f, y + R * 0.32f, R * 0.16f, 8);
    }

    void drawMan(float x, float y, float ang, float vx) {
        boolean side = !top;
        float face = 1f;
        float cos, sin;
        if (side) {
            face = vx < -0.2f ? -1f : 1f;
            cos = face;
            sin = 0f;
        } else {
            cos = MathUtils.cos(ang);
            sin = MathUtils.sin(ang);
        }
        float step = MathUtils.sin(gait * 7f) * (Math.abs(vx) > 0.3f ? 0.22f : 0.04f);
        // ноги
        pen.setColor(0.18f, 0.22f, 0.38f, 1f);
        limb(x, y, cos, sin, -0.08f, -0.05f, -0.1f, -0.42f + step);
        limb(x, y, cos, sin, 0.08f, -0.05f, 0.1f, -0.42f - step);
        // тело
        pen.setColor(0.2f, 0.55f, 0.95f, 1f);
        blob(x, y, cos, sin, 0f, 0.02f, 0.22f, 0.28f);
        pen.setColor(0.55f, 0.78f, 1f, 1f);
        blob(x, y, cos, sin, 0.04f * (side ? face : 1f), 0.08f, 0.1f, 0.12f);
        // голова
        pen.setColor(0.98f, 0.8f, 0.62f, 1f);
        float hx = x + (side ? 0f : cos * 0.02f);
        float hy = y + 0.28f;
        if (!side) {
            hx = x + cos * 0.16f - sin * 0.02f;
            hy = y + sin * 0.16f + cos * 0.02f;
        }
        pen.circle(side ? x : hx, side ? y + 0.3f : hy, 0.16f, 12);
        pen.setColor(0.15f, 0.12f, 0.1f, 1f);
        float ex = side ? x + face * 0.06f : hx + cos * 0.08f;
        float ey = side ? y + 0.33f : hy + sin * 0.08f;
        pen.circle(ex, ey, 0.035f, 6);
    }

    void drawOwl(float x, float y, float ang) {
        float cos, sin;
        if (!top) {
            cos = 1f;
            sin = 0f;
        } else {
            cos = MathUtils.cos(ang);
            sin = MathUtils.sin(ang);
        }
        float flap = !grounded || !top && player.getLinearVelocity().y > 0.4f ? MathUtils.sin(wing) * 0.35f : 0.05f;
        if (top) flap = MathUtils.sin(clock * 2f) * 0.08f;
        pen.setColor(0.45f, 0.32f, 0.22f, 1f);
        // крылья
        limb(x, y, cos, sin, -0.05f, 0.05f, -0.42f, 0.05f + flap);
        limb(x, y, cos, sin, 0.05f, 0.05f, 0.42f, 0.05f + flap);
        pen.setColor(0.62f, 0.45f, 0.28f, 1f);
        pen.circle(x, y, 0.28f, 16);
        pen.setColor(0.86f, 0.72f, 0.5f, 1f);
        pen.circle(x, y - 0.04f, 0.16f, 10);
        // глаза
        float fx = top ? cos * 0.1f : 0.08f;
        float fy = top ? sin * 0.1f : 0.08f;
        pen.setColor(1f, 1f, 1f, 1f);
        pen.circle(x - 0.1f + fx * 0.2f, y + 0.06f + fy * 0.2f, 0.09f, 8);
        pen.circle(x + 0.1f + fx * 0.2f, y + 0.06f + fy * 0.2f, 0.09f, 8);
        pen.setColor(0.1f, 0.1f, 0.12f, 1f);
        pen.circle(x - 0.1f + fx * 0.35f, y + 0.06f + fy * 0.35f, 0.04f, 6);
        pen.circle(x + 0.1f + fx * 0.35f, y + 0.06f + fy * 0.35f, 0.04f, 6);
        pen.setColor(0.9f, 0.55f, 0.2f, 1f);
        float bx = x + (top ? cos * 0.2f : 0f);
        float by = y - 0.02f + (top ? sin * 0.2f : 0f);
        pen.triangle(bx - 0.04f, by, bx + 0.04f, by, bx + (top ? cos * 0.08f : 0f), by - 0.07f + (top ? sin * 0.08f : 0f));
    }

    void drawCar(float x, float y, float ang, float vx) {
        float cos = MathUtils.cos(ang), sin = MathUtils.sin(ang);
        float spin = roll * 6f;
        if (!top) {
            pen.setColor(0.12f, 0.12f, 0.14f, 1f);
            wheel(x, y, cos, sin, -0.5f, -0.32f, spin);
            wheel(x, y, cos, sin, 0.5f, -0.32f, spin);
            pen.setColor(0.86f, 0.18f, 0.2f, 1f);
            blob(x, y, cos, sin, 0f, 0f, 0.85f, 0.28f);
            pen.setColor(0.55f, 0.82f, 0.95f, 1f);
            blob(x, y, cos, sin, 0.05f, 0.16f, 0.38f, 0.16f);
            pen.setColor(1f, 0.85f, 0.4f, 1f);
            blob(x, y, cos, sin, 0.72f, 0.02f, 0.08f, 0.06f);
        } else {
            pen.setColor(0.12f, 0.12f, 0.14f, 1f);
            wheel(x, y, cos, sin, -0.5f, 0.28f, spin);
            wheel(x, y, cos, sin, 0.5f, 0.28f, spin);
            wheel(x, y, cos, sin, -0.5f, -0.28f, spin);
            wheel(x, y, cos, sin, 0.5f, -0.28f, spin);
            pen.setColor(0.86f, 0.18f, 0.2f, 1f);
            blob(x, y, cos, sin, 0f, 0f, 0.85f, 0.38f);
            pen.setColor(0.45f, 0.7f, 0.85f, 1f);
            blob(x, y, cos, sin, 0.12f, 0f, 0.28f, 0.22f);
            pen.setColor(1f, 0.9f, 0.5f, 1f);
            blob(x, y, cos, sin, 0.7f, 0f, 0.08f, 0.12f);
        }
    }

    void wheel(float x, float y, float cos, float sin, float lx, float ly, float spin) {
        float wx = x + lx * cos - ly * sin;
        float wy = y + lx * sin + ly * cos;
        pen.setColor(0.1f, 0.1f, 0.12f, 1f);
        pen.circle(wx, wy, 0.14f, 10);
        pen.setColor(0.75f, 0.75f, 0.78f, 1f);
        pen.circle(wx + MathUtils.cos(spin) * 0.05f, wy + MathUtils.sin(spin) * 0.05f, 0.05f, 6);
    }

    void blob(float x, float y, float cos, float sin, float ox, float oy, float hw, float hh) {
        float cx = x + ox * cos - oy * sin;
        float cy = y + ox * sin + oy * cos;
        float x0 = cx + -hw * cos - -hh * sin;
        float y0 = cy + -hw * sin + -hh * cos;
        float x1 = cx + hw * cos - -hh * sin;
        float y1 = cy + hw * sin + -hh * cos;
        float x2 = cx + hw * cos - hh * sin;
        float y2 = cy + hw * sin + hh * cos;
        float x3 = cx + -hw * cos - hh * sin;
        float y3 = cy + -hw * sin + hh * cos;
        pen.triangle(x0, y0, x1, y1, x2, y2);
        pen.triangle(x0, y0, x2, y2, x3, y3);
    }

    void limb(float x, float y, float cos, float sin, float x0, float y0, float x1, float y1) {
        float ax = x + x0 * cos - y0 * sin;
        float ay = y + x0 * sin + y0 * cos;
        float bx = x + x1 * cos - y1 * sin;
        float by = y + x1 * sin + y1 * cos;
        float dx = bx - ax, dy = by - ay;
        float len = (float) Math.hypot(dx, dy);
        if (len < 1e-4f) return;
        float nx = -dy / len * 0.045f;
        float ny = dx / len * 0.045f;
        pen.triangle(ax + nx, ay + ny, ax - nx, ay - ny, bx - nx, by - ny);
        pen.triangle(ax + nx, ay + ny, bx - nx, by - ny, bx + nx, by + ny);
    }

    static float approach(float v, float t, float d) {
        if (d < 0f) d = 0f;
        if (v < t) return Math.min(t, v + d);
        return Math.max(t, v - d);
    }

    @Override
    public void resize(int w, int h) {
        if (view != null) view.update(w, h, false);
    }

    @Override
    public void hold(boolean on) {
    }

    @Override
    public void dispose() {
        if (world != null) {
            world.setContactListener(null);
            world.dispose();
            world = null;
        }
        if (pen != null) {
            pen.dispose();
            pen = null;
        }
        if (parts != null) {
            parts.dispose();
            parts = null;
        }
    }

    static final class Tag {
        int role, i;
        boolean player, solid;
    }
}
";
        public const string MapSolid = @"import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Input;
import com.badlogic.gdx.graphics.Color;
import com.badlogic.gdx.graphics.GL20;
import com.badlogic.gdx.graphics.PerspectiveCamera;
import com.badlogic.gdx.graphics.VertexAttributes;
import com.badlogic.gdx.graphics.VertexAttributes.Usage;
import com.badlogic.gdx.graphics.g3d.Environment;
import com.badlogic.gdx.graphics.g3d.Material;
import com.badlogic.gdx.graphics.g3d.Model;
import com.badlogic.gdx.graphics.g3d.ModelBatch;
import com.badlogic.gdx.graphics.g3d.ModelInstance;
import com.badlogic.gdx.graphics.g3d.attributes.BlendingAttribute;
import com.badlogic.gdx.graphics.g3d.attributes.ColorAttribute;
import com.badlogic.gdx.graphics.g3d.attributes.DepthTestAttribute;
import com.badlogic.gdx.graphics.g3d.attributes.IntAttribute;
import com.badlogic.gdx.graphics.g3d.environment.DirectionalLight;
import com.badlogic.gdx.graphics.g3d.utils.MeshPartBuilder;
import com.badlogic.gdx.graphics.g3d.utils.MeshPartBuilder.VertexInfo;
import com.badlogic.gdx.graphics.g3d.utils.ModelBuilder;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.Matrix4;
import com.badlogic.gdx.math.Vector3;

import java.util.ArrayList;
import java.util.HashMap;

/**
 * Объёмный уровень по карте редактора.
 * x карты = x мира, y карты = −z мира, высота = y мира.
 */
public class MapSolid implements MapGame.Stage {
    static final int WALL = 0, ICE = 1, FALL = 2, MOVE = 3, JUMP = 4, WATER = 5;
    static final int COIN = 6, FOE = 7, HURT = 8, GOAL = 9, DECOR = 10;
    static final int BOX = 0, TRI = 1, WEDGE = 2, HEX = 3, BALL = 4, STAR = 5, RAMP = 6;

    static final float STEP = 0.35f, MAX_STEP = 0.2f, CELL = 8f, FIXED = 1f / 60f;
    static final int BUCKETS = 4096;

    final GameMap map;
    final MapKit kit;
    final MapEye eye = new MapEye();
    final Vector3 camPos = new Vector3();
    final Vector3 stick = new Vector3();
    final Matrix4 rollMat = new Matrix4();
    final Matrix4 matA = new Matrix4();
    final Matrix4 matB = new Matrix4();
    final Matrix4 basis = new Matrix4();

    PerspectiveCamera camera;
    ModelBatch batch;
    Environment env;
    Particles fx;
    ArrayList<Model> models;

    ModelInstance groundI, gridI, shadowI;
    BlendingAttribute shadowBlend;
    float groundR, groundX, groundZ;

    Body[] bodies = new Body[0];
    int n;

    int[] head, nodeBody, nodeNext, huge, stamp, nearP, nearF;
    int nodeN, hugeN, stampToken = 1;
    float splashT;

    float px, py, pz, pvx, pvy, pvz;
    float heading, carSpeed, radius = 0.45f, tall = 1f;
    float acc, coyote, invul, lastDt, gait, wheelSpin, wishX, wishZ;
    float throttle, brake, steerAmt;
    float g = 14f;
    int groundId = -1;
    int startView;
    boolean car, ball, man, owl;
    boolean grounded, onIce, swimming, jumpQueued, won, goalHit;
    boolean harmLock, respawn;
    int holdId = -1;

    float sepX, sepZ, hitX, hitZ;
    boolean hitIn;
    float mtvX, mtvZ, bestPen;
    float probeY;
    boolean probeOk;

    ModelInstance[] actor = new ModelInstance[12];
    int actorN;
    Model unitBox, unitSphere, unitCyl;

    public MapSolid(GameMap map, MapKit kit) {
        this.map = map;
        this.kit = kit;
    }

    public void create() {
        g = map.gravity == 0f ? 14f : map.gravity;
        String kind = map.hero.kind == null ? ""ball"" : map.hero.kind;
        car = kind.equals(""car"");
        man = kind.equals(""man"");
        owl = kind.equals(""owl"");
        ball = !car && !man && !owl;
        if (car) { radius = 0.8f; tall = 0.8f; eye.back = 6.5f; }
        if (map.hero.cam != null) {
            if (map.hero.cam.equals(""first"")) startView = MapEye.FIRST;
            else if (map.hero.cam.equals(""free"")) startView = MapEye.FREE;
            else startView = MapEye.THIRD;
        }
        eye.view = startView;
        eye.yaw = 90f - map.hero.a;
        eye.pitch = startView == MapEye.FIRST ? 0f : -22f;
        heading = map.hero.a;

        camera = new PerspectiveCamera(67f, 1120f, 630f);
        camera.near = startView == MapEye.THIRD ? 0.4f : 0.1f;
        camera.far = 400f;
        camera.update();

        batch = new ModelBatch();
        env = new Environment();
        env.set(new ColorAttribute(ColorAttribute.AmbientLight, 0.58f, 0.60f, 0.66f, 1f));
        env.add(new DirectionalLight().set(0.95f, 0.90f, 0.78f, -0.45f, -1f, -0.28f));
        Color sky = map.sky == null ? Color.valueOf(""0A1020"") : map.sky;
        env.set(new ColorAttribute(ColorAttribute.Fog, sky.r, sky.g, sky.b, 1f));

        models = new ArrayList<>();
        if (Options.EFFECTS) {
            fx = new Particles();
            fx.create();
            fx.floor = 0f;
        }

        ModelBuilder mb = new ModelBuilder();
        long attr = Usage.Position | Usage.Normal;
        Material white = new Material(ColorAttribute.createDiffuse(Color.WHITE));
        unitBox = mb.createBox(1f, 1f, 1f, white, attr);
        unitSphere = mb.createSphere(1f, 1f, 1f, 16, 12, white, attr);
        unitCyl = mb.createCylinder(1f, 1f, 1f, 14, white, attr);
        models.add(unitBox);
        models.add(unitSphere);
        models.add(unitCyl);

        buildFloor(mb);
        buildShadow(mb);
        buildActor();

        int count = map.items.size;
        bodies = new Body[count];
        n = count;
        HashMap<String, Model> share = new HashMap<>();
        for (int i = 0; i < count; i++) {
            GameMap.Item it = map.items.get(i);
            Body b = new Body();
            bodies[i] = b;
            b.it = it;
            b.role = roleOf(it.role);
            b.shape = shapeOf(it.s);
            b.x0 = b.x = it.x;
            b.y0 = b.y = it.y;
            b.z0 = b.z = it.z;
            b.w = Math.max(0.05f, it.w);
            b.h = Math.max(0.05f, it.h);
            b.t = Math.max(0.05f, it.t);
            b.a = it.a;
            b.alive = true;
            b.ramp = b.shape == RAMP;
            b.centered = b.shape == BALL || b.shape == STAR;
            b.path = b.role == MOVE || (b.role == FOE && (Math.abs(it.dx) > 1e-4f || Math.abs(it.dy) > 1e-4f));
            b.chase = b.role == FOE && !b.path;
            b.spins = b.role == COIN || b.shape == STAR;
            b.visual = b.path || b.role == FALL || b.chase || b.spins;
            float[] corners = it.corners();
            if (corners == null || corners.length < 6) corners = new float[]{-b.w * .5f, -b.h * .5f, b.w * .5f, -b.h * .5f, b.w * .5f, b.h * .5f, -b.w * .5f, b.h * .5f};
            b.nv = corners.length / 2;
            b.local = corners;
            b.poly = new float[corners.length];
            String key = b.shape + "":"" + Math.round(b.w * 1000f) + "":"" + Math.round(b.h * 1000f) + "":"" + Math.round(b.t * 1000f);
            Model model = share.get(key);
            if (model == null) {
                model = buildShape(mb, b);
                share.put(key, model);
                models.add(model);
            }
            b.inst = new ModelInstance(model);
            paint(b.inst, it.c == null ? Color.WHITE : it.c);
            if (b.role == WATER) makeWater(b.inst);
            if (b.role == GOAL) makeGlow(b.inst, it.c == null ? Color.GOLD : it.c);
            b.srad = 0.5f * (float) Math.sqrt(b.w * b.w + b.h * b.h + b.t * b.t) + 0.2f;
            updatePoly(b);
            pose(b);
            if (fx != null && b.role == GOAL) {
                b.glow = fx.source(Particles.FIRE, b.x, b.z + b.t * 0.5f, -b.y, 8f, 0.35f);
            } else b.glow = -1;
        }
        int pool = Math.max(64, n * 40 + 8);
        head = new int[BUCKETS];
        nodeBody = new int[pool];
        nodeNext = new int[pool];
        huge = new int[Math.max(1, n)];
        stamp = new int[Math.max(1, n)];
        nearP = new int[Math.max(1, n)];
        nearF = new int[Math.max(1, n)];
        restart();
    }

    static int roleOf(String r) {
        if (r == null) return WALL;
        switch (r) {
            case ""ice"": return ICE;
            case ""fall"": return FALL;
            case ""move"": return MOVE;
            case ""jump"": return JUMP;
            case ""water"": return WATER;
            case ""coin"": return COIN;
            case ""foe"": return FOE;
            case ""hurt"": return HURT;
            case ""goal"": return GOAL;
            case ""decor"": return DECOR;
            case ""wall"": return WALL;
            default: return WALL;
        }
    }

    static int shapeOf(String s) {
        if (s == null) return BOX;
        switch (s) {
            case ""tri"": return TRI;
            case ""wedge"": return WEDGE;
            case ""hex"": return HEX;
            case ""ball"": return BALL;
            case ""star"": return STAR;
            case ""ramp"": return RAMP;
            case ""box"": return BOX;
            default: return BOX;
        }
    }

    static boolean solid(Body b) {
        if (!b.alive) return false;
        int r = b.role;
        return r == WALL || r == ICE || r == FALL || r == MOVE || r == JUMP || r == HURT || r == GOAL || r == FOE;
    }

    static void makeWater(ModelInstance inst) {
        Material m = matOf(inst);
        ColorAttribute a = (ColorAttribute) m.get(ColorAttribute.Diffuse);
        if (a != null) a.color.a = 0.42f;
        m.set(new BlendingAttribute(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA, 0.42f));
        m.set(IntAttribute.createCullFace(0));
    }

    static void makeGlow(ModelInstance inst, Color c) {
        matOf(inst).set(ColorAttribute.createEmissive(c.r * 0.55f, c.g * 0.55f, c.b * 0.4f, 1f));
    }

    /** Свой материал на экземпляр, сетка остаётся общей. */
    static Material matOf(ModelInstance inst) {
        return inst.nodes.first().parts.first().material;
    }

    static void paint(ModelInstance inst, Color c) {
        Material m = matOf(inst).copy();
        inst.nodes.first().parts.first().material = m;
        inst.materials.clear();
        inst.materials.add(m);
        ColorAttribute a = (ColorAttribute) m.get(ColorAttribute.Diffuse);
        Color face = new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, 1f);
        if (a == null) m.set(ColorAttribute.createDiffuse(face));
        else a.color.set(face);
        m.set(ColorAttribute.createEmissive(c.r * 0.22f, c.g * 0.22f, c.b * 0.22f, 1f));
        if (inst.nodes.first().parts.size > 1) inst.nodes.first().parts.get(1).material = NeoLook.rim(c.r, c.g, c.b);
    }

    static Color floorTone(Color c) { return new Color(NeoLook.TABLE).lerp(c, 0.45f); }

    void buildFloor(ModelBuilder mb) {
        if (map.w <= 0.05f || map.h <= 0.05f) return;
        Color gc = map.ground == null ? Color.valueOf(""1B3550"") : map.ground;
        mb.begin();
        MeshPartBuilder p = mb.part(""floor"", GL20.GL_TRIANGLES, Usage.Position | Usage.Normal,
                new Material(ColorAttribute.createDiffuse(floorTone(gc))));
        VertexInfo v = new VertexInfo().setNor(0f, 1f, 0f);
        float w = map.w, h = map.h;
        short i0 = p.vertex(v.setPos(0f, 0f, 0f));
        short i1 = p.vertex(v.setPos(w, 0f, 0f));
        short i2 = p.vertex(v.setPos(w, 0f, -h));
        short i3 = p.vertex(v.setPos(0f, 0f, -h));
        p.triangle(i0, i1, i2);
        p.triangle(i0, i2, i3);
        Model floor = mb.end();
        models.add(floor);
        groundI = new ModelInstance(floor);
        groundX = w * 0.5f;
        groundZ = -h * 0.5f;
        groundR = 0.5f * (float) Math.hypot(w, h) + 2f;

        float step = 4f;
        int nx = (int) (w / step);
        int nz = (int) (h / step);
        if (nx > 80) step = w / 80f;
        if (h / step > 80f) step = Math.max(step, h / 80f);
        nx = Math.max(0, (int) (w / step));
        nz = Math.max(0, (int) (h / step));
        if (nx + nz == 0) return;
        Color line = new Color(gc).lerp(Color.WHITE, 0.28f);
        mb.begin();
        MeshPartBuilder g = mb.part(""grid"", GL20.GL_LINES, Usage.Position | Usage.Normal,
                new Material(ColorAttribute.createDiffuse(line), ColorAttribute.createEmissive(line.r * 0.35f, line.g * 0.35f, line.b * 0.35f, 1f)));
        VertexInfo a = new VertexInfo().setNor(0f, 1f, 0f);
        VertexInfo b = new VertexInfo().setNor(0f, 1f, 0f);
        float y = 0.025f;
        for (int i = 0; i <= nx; i++) {
            float x = Math.min(w, i * step);
            short s0 = g.vertex(a.setPos(x, y, 0f));
            short s1 = g.vertex(b.setPos(x, y, -h));
            g.line(s0, s1);
        }
        for (int i = 0; i <= nz; i++) {
            float z = -Math.min(h, i * step);
            short s0 = g.vertex(a.setPos(0f, y, z));
            short s1 = g.vertex(b.setPos(w, y, z));
            g.line(s0, s1);
        }
        Model grid = mb.end();
        models.add(grid);
        gridI = new ModelInstance(grid);
    }

    void buildShadow(ModelBuilder mb) {
        mb.begin();
        Material mat = new Material(ColorAttribute.createDiffuse(0f, 0f, 0f, 1f),
                new BlendingAttribute(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA, 0.4f));
        DepthTestAttribute depth = new DepthTestAttribute();
        depth.depthMask = false;
        mat.set(depth);
        MeshPartBuilder p = mb.part(""sh"", GL20.GL_TRIANGLES, Usage.Position | Usage.Normal | Usage.ColorUnpacked, mat);
        VertexInfo c = new VertexInfo().setPos(0f, 0f, 0f).setNor(0f, 1f, 0f).setCol(0f, 0f, 0f, 0.55f);
        short ci = p.vertex(c);
        VertexInfo e = new VertexInfo().setNor(0f, 1f, 0f);
        int seg = 20;
        short prev = 0;
        for (int i = 0; i <= seg; i++) {
            float a = i * 360f / seg;
            e.setPos(MathUtils.cosDeg(a) * 0.5f, 0f, MathUtils.sinDeg(a) * 0.5f).setCol(0f, 0f, 0f, 0f);
            short id = p.vertex(e);
            if (i > 0) p.triangle(ci, prev, id);
            prev = id;
        }
        Model m = mb.end();
        models.add(m);
        shadowI = new ModelInstance(m);
        shadowBlend = (BlendingAttribute) shadowI.materials.first().get(BlendingAttribute.Type);
    }

    void buildActor() {
        if (ball) {
            actor[actorN] = new ModelInstance(unitSphere);
            paint(actor[actorN], new Color(0.95f, 0.40f, 0.62f, 1f));
            actorN++;
            return;
        }
        if (man) {
            addBox(new Color(0.16f, 0.48f, 0.78f, 1f));
            addBox(new Color(0.93f, 0.76f, 0.62f, 1f));
            addBox(new Color(0.16f, 0.20f, 0.32f, 1f));
            addBox(new Color(0.16f, 0.20f, 0.32f, 1f));
            addBox(new Color(0.93f, 0.76f, 0.62f, 1f));
            addBox(new Color(0.93f, 0.76f, 0.62f, 1f));
            addBox(new Color(0.08f, 0.08f, 0.10f, 1f));
            addBox(new Color(0.08f, 0.08f, 0.10f, 1f));
            return;
        }
        if (owl) {
            addSphere(new Color(0.55f, 0.38f, 0.22f, 1f));
            addSphere(new Color(0.93f, 0.88f, 0.74f, 1f));
            addSphere(new Color(0.50f, 0.34f, 0.20f, 1f));
            addSphere(new Color(0.96f, 0.96f, 0.94f, 1f));
            addSphere(new Color(0.96f, 0.96f, 0.94f, 1f));
            addSphere(new Color(0.08f, 0.08f, 0.10f, 1f));
            addSphere(new Color(0.08f, 0.08f, 0.10f, 1f));
            addSphere(new Color(0.90f, 0.55f, 0.16f, 1f));
            addBox(new Color(0.42f, 0.28f, 0.16f, 1f));
            addBox(new Color(0.42f, 0.28f, 0.16f, 1f));
            return;
        }
        addBox(new Color(0.86f, 0.18f, 0.16f, 1f));
        addBox(new Color(0.62f, 0.86f, 0.92f, 1f));
        for (int i = 0; i < 4; i++) {
            actor[actorN] = new ModelInstance(unitCyl);
            paint(actor[actorN], new Color(0.10f, 0.10f, 0.11f, 1f));
            actorN++;
        }
    }

    void addBox(Color c) {
        actor[actorN] = new ModelInstance(unitBox);
        paint(actor[actorN], c);
        actorN++;
    }

    void addSphere(Color c) {
        actor[actorN] = new ModelInstance(unitSphere);
        paint(actor[actorN], c);
        actorN++;
    }

    Model buildShape(ModelBuilder mb, Body b) {
        if (b.shape == BALL && b.t > Math.max(b.w, b.h) * 1.4f) { // высокий круг это колонна
            return mb.createCylinder(b.w, b.t, b.h, 24, new Material(ColorAttribute.createDiffuse(Color.WHITE)), Usage.Position | Usage.Normal);
        }
        if (b.shape == BALL) {
            return mb.createSphere(b.w, b.t, b.h, 18, 12,
                    new Material(ColorAttribute.createDiffuse(Color.WHITE)), Usage.Position | Usage.Normal);
        }
        if (b.shape == STAR) return buildStar(mb, b.w, b.t);
        if (b.shape == RAMP) return buildRamp(mb, b.w, b.h, b.t);
        return buildPrism(mb, b.local, b.nv, b.t);
    }

    Model buildPrism(ModelBuilder mb, float[] xy, int nv, float height) {
        mb.begin();
        MeshPartBuilder p = mb.part(""p"", GL20.GL_TRIANGLES, Usage.Position | Usage.Normal,
                new Material(ColorAttribute.createDiffuse(Color.WHITE)));
        VertexInfo vi = new VertexInfo();
        int sides = nv;
        // низ y=0, верх y=height; углы карты (cx,cy) -> локально (cx, y, -cy)
        float[] px = new float[sides], pz = new float[sides];
        for (int i = 0; i < sides; i++) {
            px[i] = xy[i * 2];
            pz[i] = -xy[i * 2 + 1];
        }
        short[] bot = new short[sides];
        short[] top = new short[sides];
        for (int i = 0; i < sides; i++) {
            bot[i] = p.vertex(vi.setPos(px[i], 0f, pz[i]).setNor(0f, -1f, 0f));
            top[i] = p.vertex(vi.setPos(px[i], height, pz[i]).setNor(0f, 1f, 0f));
        }
        for (int i = 1; i < sides - 1; i++) {
            p.triangle(bot[0], bot[i + 1], bot[i]);
            p.triangle(top[0], top[i], top[i + 1]);
        }
        for (int i = 0; i < sides; i++) {
            int j = (i + 1) % sides;
            float ex = px[j] - px[i], ez = pz[j] - pz[i];
            float len = (float) Math.hypot(ex, ez);
            float nx = 0f, nz = 1f;
            if (len > 1e-6f) { nx = ez / len; nz = -ex / len; }
            // наружу: порядок ниж_i, верх_j, верх_i даёт +Y-нормаль крышки, бок проверялся отдельно
            float nx2 = -ez, nz2 = ex;
            float l2 = (float) Math.hypot(nx2, nz2);
            if (l2 > 1e-6f) { nx = nx2 / l2; nz = nz2 / l2; }
            short b0 = p.vertex(vi.setPos(px[i], 0f, pz[i]).setNor(nx, 0f, nz));
            short b1 = p.vertex(vi.setPos(px[j], 0f, pz[j]).setNor(nx, 0f, nz));
            short t1 = p.vertex(vi.setPos(px[j], height, pz[j]).setNor(nx, 0f, nz));
            short t0 = p.vertex(vi.setPos(px[i], height, pz[i]).setNor(nx, 0f, nz));
            p.triangle(b0, b1, t1);
            p.triangle(b0, t1, t0);
        }
        MeshPartBuilder e = mb.part(""rim"", GL20.GL_LINES, Usage.Position | Usage.Normal, NeoLook.rim(1f, 1f, 1f));
        for (int i = 0; i < sides; i++) { int j = (i + 1) % sides; edge(e, px[i], height, pz[i], px[j], height, pz[j]); edge(e, px[i], 0.01f, pz[i], px[j], 0.01f, pz[j]); edge(e, px[i], 0f, pz[i], px[i], height, pz[i]); }
        return mb.end();
    }

    /** Светящееся ребро, чуть снаружи грани. */
    static void edge(MeshPartBuilder p, float x, float y, float z, float x2, float y2, float z2) {
        VertexInfo v = new VertexInfo().setNor(0f, 1f, 0f);
        short s0 = p.vertex(v.setPos(x * 1.004f, y + 0.008f, z * 1.004f)), s1 = p.vertex(v.setPos(x2 * 1.004f, y2 + 0.008f, z2 * 1.004f));
        p.line(s0, s1);
    }

    Model buildRamp(ModelBuilder mb, float w, float h, float t) {
        float hw = w * 0.5f, hh = h * 0.5f;
        float x0 = -hw, x1 = hw, z0 = -hh, z1 = hh;
        mb.begin();
        MeshPartBuilder p = mb.part(""r"", GL20.GL_TRIANGLES, Usage.Position | Usage.Normal,
                new Material(ColorAttribute.createDiffuse(Color.WHITE)));
        // низ плоский на y=0, верх от левого края y=0 к правому y=t
        tri(p, x0, 0, z0, x1, 0, z1, x0, 0, z1, 0, -1, 0);
        tri(p, x0, 0, z0, x1, 0, z0, x1, 0, z1, 0, -1, 0);
        float slx = -t, sly = w, sl = (float) Math.hypot(slx, sly);
        if (sl < 1e-4f) sl = 1f;
        slx /= sl; sly /= sl;
        tri(p, x0, 0, z0, x0, 0, z1, x1, t, z1, slx, sly, 0);
        tri(p, x0, 0, z0, x1, t, z1, x1, t, z0, slx, sly, 0);
        tri(p, x1, 0, z0, x1, t, z0, x1, t, z1, 1, 0, 0);
        tri(p, x1, 0, z0, x1, t, z1, x1, 0, z1, 1, 0, 0);
        tri(p, x0, 0, z0, x1, t, z0, x1, 0, z0, 0, 0, -1);
        tri(p, x0, 0, z1, x1, 0, z1, x1, t, z1, 0, 0, 1);
        MeshPartBuilder e = mb.part(""rim"", GL20.GL_LINES, Usage.Position | Usage.Normal, NeoLook.rim(1f, 1f, 1f));
        edge(e, x0, 0.01f, z0, x1, t, z0); edge(e, x0, 0.01f, z1, x1, t, z1); edge(e, x1, t, z0, x1, t, z1); edge(e, x0, 0.01f, z0, x0, 0.01f, z1); edge(e, x1, 0f, z0, x1, t, z0); edge(e, x1, 0f, z1, x1, t, z1);
        return mb.end();
    }

    Model buildStar(ModelBuilder mb, float w, float t) {
        float[] sx = new float[10], sy = new float[10];
        for (int i = 0; i < 10; i++) {
            float ang = 90f + i * 36f;
            float rad = (i % 2 == 0) ? 1f : 0.382f;
            sx[i] = MathUtils.cosDeg(ang) * (w * 0.5f) * rad;
            sy[i] = MathUtils.sinDeg(ang) * (t * 0.5f) * rad;
        }
        float hz = 0.125f;
        mb.begin();
        MeshPartBuilder p = mb.part(""s"", GL20.GL_TRIANGLES, Usage.Position | Usage.Normal,
                new Material(ColorAttribute.createDiffuse(Color.WHITE)));
        VertexInfo c = new VertexInfo().setPos(0f, 0f, hz).setNor(0f, 0f, 1f);
        short cf = p.vertex(c);
        c.setPos(0f, 0f, -hz).setNor(0f, 0f, -1f);
        short cb = p.vertex(c);
        short[] f = new short[10], b = new short[10];
        VertexInfo e = new VertexInfo();
        for (int i = 0; i < 10; i++) {
            f[i] = p.vertex(e.setPos(sx[i], sy[i], hz).setNor(0f, 0f, 1f));
            b[i] = p.vertex(e.setPos(sx[i], sy[i], -hz).setNor(0f, 0f, -1f));
        }
        for (int i = 0; i < 10; i++) {
            int j = (i + 1) % 10;
            p.triangle(cf, f[i], f[j]);
            p.triangle(cb, b[j], b[i]);
            float ex = sx[j] - sx[i], ey = sy[j] - sy[i];
            float len = (float) Math.hypot(ex, ey);
            float nx = 0f, ny = 1f;
            if (len > 1e-6f) { nx = ey / len; ny = -ex / len; }
            short s0 = p.vertex(e.setPos(sx[i], sy[i], hz).setNor(nx, ny, 0f));
            short s1 = p.vertex(e.setPos(sx[j], sy[j], hz).setNor(nx, ny, 0f));
            short s2 = p.vertex(e.setPos(sx[j], sy[j], -hz).setNor(nx, ny, 0f));
            short s3 = p.vertex(e.setPos(sx[i], sy[i], -hz).setNor(nx, ny, 0f));
            p.triangle(s0, s1, s2);
            p.triangle(s0, s2, s3);
        }
        return mb.end();
    }

    void tri(MeshPartBuilder p, float x0, float y0, float z0, float x1, float y1, float z1, float x2, float y2, float z2, float nx, float ny, float nz) {
        VertexInfo v = new VertexInfo().setNor(nx, ny, nz);
        short a = p.vertex(v.setPos(x0, y0, z0));
        short b = p.vertex(v.setPos(x1, y1, z1));
        short c = p.vertex(v.setPos(x2, y2, z2));
        p.triangle(a, b, c);
    }

    public void resize(int w, int h) {
        if (camera == null || w <= 0 || h <= 0) return;
        camera.viewportWidth = w;
        camera.viewportHeight = h;
        camera.update();
    }

    public void hold(boolean on) { eye.hold(on); }

    public void restart() {
        for (int i = 0; i < n; i++) {
            Body b = bodies[i];
            b.x = b.x0;
            b.y = b.y0;
            b.z = b.z0;
            b.vx = b.vy = b.vz = 0f;
            b.phase = 0f;
            b.spin = 0f;
            b.carryX = b.carryY = b.carryZ = 0f;
            b.alive = true;
            updatePoly(b);
            pose(b);
        }
        px = map.hero.x;
        pz = -map.hero.y;
        py = 0.05f;
        pvx = pvy = pvz = 0f;
        carSpeed = 0f;
        heading = map.hero.a;
        coyote = 0.1f;
        grounded = true;
        onIce = false;
        swimming = false;
        groundId = -1;
        rollMat.idt();
        gait = 0f;
        wheelSpin = 0f;
        eye.view = startView;
        eye.yaw = 90f - map.hero.a;
        eye.pitch = startView == MapEye.FIRST ? 0f : -22f;
        float fx = MathUtils.sinDeg(eye.yaw), fz = -MathUtils.cosDeg(eye.yaw);
        eye.fly.set(px - fx * 8f, py + 5f, pz - fz * 8f);
        eye.hold(true);
        rebuild();
        unstuck();
    }

    /** Вытолкнуть героя из фигуры, если старт внутри неё, и поставить на опору. */
    void unstuck() {
        for (int pass = 0; pass < 6; pass++) {
            boolean hit = false;
            for (int i = 0; i < n; i++) {
                Body b = bodies[i];
                if (!solid(b)) continue;
                float top = b.ramp ? surface(b, px, pz) : b.z + b.t;
                if (py + tall <= b.z + 0.01f || py >= top - 0.01f) continue;
                if (!circleHit(px, pz, radius, b.poly, b.nv)) continue;
                px += sepX;
                pz += sepZ;
                hit = true;
            }
            if (!hit) break;
        }
        supportAt(px, pz, py + 0.2f, 3f);
        if (probeOk) py = probeY;
        else if (onFloor(px, pz)) py = 0f;
        grounded = probeOk || onFloor(px, pz);
        if (grounded && onFloor(px, pz) && py < 0f) py = 0f;
    }

    public boolean step(float dt) {
        if (won) return false;
        if (dt < 0f) dt = 0f;
        lastDt = dt;
        eye.look(kit);
        if (car) {
            eye.view = MapEye.THIRD;
            eye.yaw = 90f - heading;
            eye.hold(true);
        }
        readInput();
        acc += dt;
        if (acc > 0.25f) acc = 0.25f;
        goalHit = false;
        while (acc >= FIXED) {
            acc -= FIXED;
            tick(FIXED);
            if (goalHit) { won = true; return true; }
        }
        if (fx != null) fx.step(dt);
        return false;
    }

    void readInput() {
        jumpQueued = Gdx.input.isKeyJustPressed(Input.Keys.SPACE) || eye.tap();
        float forward = 0f, strafe = 0f;
        boolean keys = eye.view != MapEye.FREE;
        if (keys) {
            if (MapEye.key(Input.Keys.W, Input.Keys.UP)) forward += 1f;
            if (MapEye.key(Input.Keys.S, Input.Keys.DOWN)) forward -= 1f;
            if (MapEye.key(Input.Keys.D, Input.Keys.RIGHT)) strafe += 1f;
            if (MapEye.key(Input.Keys.A, Input.Keys.LEFT)) strafe -= 1f;
        }
        throttle = 0f;
        brake = 0f;
        steerAmt = 0f;
        if (keys) {
            if (MapEye.key(Input.Keys.W, Input.Keys.UP)) throttle = 1f;
            if (MapEye.key(Input.Keys.S, Input.Keys.DOWN)) brake = 1f;
            if (MapEye.key(Input.Keys.D, Input.Keys.RIGHT)) steerAmt += 1f;
            if (MapEye.key(Input.Keys.A, Input.Keys.LEFT)) steerAmt -= 1f;
        }
        if (Pad.on) {
            strafe += Pad.x + Pad.steer;
            forward += Pad.y + Pad.gas - Pad.brake;
            throttle = Math.max(throttle, Pad.gas);
            throttle = Math.max(throttle, Math.max(0f, Pad.y));
            brake = Math.max(brake, Pad.brake);
            brake = Math.max(brake, Math.max(0f, -Pad.y));
            steerAmt += Pad.steer + Pad.x;
        }
        if (Options.TOUCH && eye.view != MapEye.FREE && eye.hand(stick)) {
            strafe += stick.x;
            forward -= stick.z;
            throttle = Math.max(throttle, Math.max(0f, -stick.z));
            brake = Math.max(brake, Math.max(0f, stick.z));
            steerAmt += stick.x;
        }
        float mag = (float) Math.hypot(forward, strafe);
        if (mag > 1f) { forward /= mag; strafe /= mag; }
        float yaw = eye.yaw;
        float fx = MathUtils.sinDeg(yaw), fz = -MathUtils.cosDeg(yaw);
        float rx = MathUtils.cosDeg(yaw), rz = MathUtils.sinDeg(yaw);
        wishX = fx * forward + rx * strafe;
        wishZ = fz * forward + rz * strafe;
        if (steerAmt > 1f) steerAmt = 1f;
        else if (steerAmt < -1f) steerAmt = -1f;
        if (throttle > 1f) throttle = 1f;
        if (brake > 1f) brake = 1f;
    }

    void tick(float dt) {
        if (invul > 0f) invul -= dt;
        harmLock = false;
        respawn = false;
        if (jumpQueued) {
            if (!car && (grounded || coyote > 0f)) {
                pvy = 9.5f;
                grounded = false;
                coyote = 0f;
                groundId = -1;
                kit.play(kit.jump);
                if (fx != null) fx.burst(Particles.SMOKE, px, py + 0.05f, pz, 6, 0.22f);
            }
            jumpQueued = false;
        }
        swimming = waterAt(px, py, pz);
        if (swimming && !grounded) {
            float target = probeY - tall * 0.45f;
            pvy += (target - py) * 3.4f * dt;
            pvy *= Math.max(0f, 1f - 2.4f * dt);
        } else if (!grounded) {
            pvy -= g * dt;
            if (pvy < -40f) pvy = -40f;
            if (pvy > 20f) pvy = 20f;
        } else if (pvy < 0f) pvy = 0f;

        if (swimming && fx != null) {
            splashT -= dt;
            if (splashT <= 0f) {
                splashT = 0.16f;
                fx.burst(Particles.SPLASH, px, Math.min(py + tall * 0.5f, probeY), pz, 4, 0.28f);
            }
        }

        if (car) drive(dt);
        else accelerate(dt);

        shiftPaths(dt);
        if (groundId >= 0 && groundId < n) {
            Body gnd = bodies[groundId];
            px += gnd.carryX;
            pz += gnd.carryZ;
            py += gnd.carryY;
        }
        rebuild();
        for (int i = 0; i < n; i++) if (bodies[i].role == FALL && bodies[i].alive) tickFall(bodies[i], dt);
        for (int i = 0; i < n; i++) if (bodies[i].chase && bodies[i].alive) tickChase(bodies[i], dt);
        rebuild();

        boolean wasGround = grounded;
        float ox = px, oz = pz;
        holdId = groundId;
        grounded = false;
        onIce = false;
        groundId = -1;
        float time = dt;
        int guard = 0;
        while (time > 1e-5f && guard++ < 12) {
            float sp = (float) Math.sqrt(pvx * pvx + pvy * pvy + pvz * pvz);
            float step = time;
            if (sp > 1e-4f && sp * step > MAX_STEP) step = MAX_STEP / sp;
            moveHorizontal(pvx * step, pvz * step, step);
            moveVertical(pvy * step);
            if (car) stickCar();
            time -= step;
        }
        if (!grounded && wasGround && pvy <= 0.25f) snapDown(0.55f);
        if (!grounded && wasGround && pvy <= 0.25f && holdId >= 0 && holdId < n && bodies[holdId].ramp && bodies[holdId].alive) {
            Body ramp = bodies[holdId];
            if (circleHit(px, pz, radius, ramp.poly, ramp.nv)) {
                float top = surface(ramp, px, pz);
                if (top <= py + STEP && py - top < 3f && py + tall > ramp.z) {
                    py = top;
                    if (pvy < 0f) pvy = 0f;
                    grounded = true;
                    groundId = holdId;
                }
            }
        }
        if (grounded) coyote = 0.1f;
        else coyote -= dt;

        if (ball) {
            float d = (float) Math.hypot(px - ox, pz - oz);
            if (d > 1e-5f) {
                float ax = -(pz - oz), az = px - ox;
                float l = (float) Math.hypot(ax, az);
                if (l > 1e-5f) {
                    matA.setToRotation(ax / l, 0f, az / l, (d / 0.45f) * MathUtils.radiansToDegrees);
                    matB.set(matA).mul(rollMat);
                    rollMat.set(matB);
                }
            }
        }

        sense(px, py, pz);
        if (py < -8f) {
            if (!harmLock && invul <= 0f && !kit.hurt()) invul = 1.5f;
            respawn = true;
        }
        if (respawn) {
            restart();
            if (invul <= 0f) invul = 1.5f;
            return;
        }
        for (int i = 0; i < n; i++) {
            Body b = bodies[i];
            if (!b.visual || !b.alive) continue;
            if (b.spins) b.spin = (b.spin + 110f * dt) % 360f;
            pose(b);
        }
    }

    void drive(float dt) {
        float rate = onIce ? 10f : 20f;
        carSpeed += throttle * rate * dt;
        carSpeed -= brake * (onIce ? 12f : 28f) * dt;
        if (throttle == 0f && brake == 0f) {
            float drag = (onIce ? 1.2f : 6f) * dt;
            if (Math.abs(carSpeed) <= drag) carSpeed = 0f;
            else carSpeed -= Math.signum(carSpeed) * drag;
        }
        if (carSpeed > 22f) carSpeed = 22f;
        else if (carSpeed < -8f) carSpeed = -8f;
        if (Math.abs(carSpeed) > 0.45f && steerAmt != 0f) {
            float k = MathUtils.clamp(Math.abs(carSpeed) / 5f, 0.3f, 1f);
            if (onIce) k *= 0.45f;
            heading -= steerAmt * Math.signum(carSpeed) * 130f * k * dt;
        }
        float fwx = MathUtils.cosDeg(heading), fwz = -MathUtils.sinDeg(heading);
        pvx = fwx * carSpeed;
        pvz = fwz * carSpeed;
    }

    void stickCar() {
        float fwx = MathUtils.cosDeg(heading), fwz = -MathUtils.sinDeg(heading);
        float along = pvx * fwx + pvz * fwz;
        float lx = pvx - fwx * along, lz = pvz - fwz * along;
        float keep = onIce ? 0.85f : 0.08f;
        pvx = fwx * along + lx * keep;
        pvz = fwz * along + lz * keep;
        carSpeed = along;
        if (carSpeed > 22f) carSpeed = 22f;
        else if (carSpeed < -8f) carSpeed = -8f;
    }

    void accelerate(float dt) {
        float maxSp = swimming ? 3.2f : 7f;
        float tx = wishX * maxSp, tz = wishZ * maxSp;
        if (grounded && onIce) {
            pvx += (tx - pvx) * Math.min(1f, 0.55f * dt);
            pvz += (tz - pvz) * Math.min(1f, 0.55f * dt);
            float damp = Math.max(0f, 1f - 0.10f * dt);
            pvx *= damp;
            pvz *= damp;
            return;
        }
        float rate = !grounded ? (swimming ? 7f : 5f) : 32f;
        float ax = tx - pvx, az = tz - pvz;
        float al = (float) Math.hypot(ax, az);
        float m = rate * dt;
        if (al > m && al > 1e-6f) { ax *= m / al; az *= m / al; }
        pvx += ax;
        pvz += az;
    }

    void shiftPaths(float dt) {
        for (int i = 0; i < n; i++) {
            Body b = bodies[i];
            b.carryX = b.carryY = b.carryZ = 0f;
            if (!b.path || !b.alive) continue;
            float dx = b.it.dx, dy = b.it.dy;
            float len = (float) Math.hypot(dx, dy);
            float ox = b.x, oy = b.y;
            if (len > 1e-4f && b.it.sp != 0f) {
                b.phase += dt * (2f * Math.abs(b.it.sp) / len) * Math.signum(b.it.sp == 0f ? 1f : b.it.sp);
                float k = (1f - MathUtils.cos(b.phase)) * 0.5f;
                b.x = b.x0 + dx * k;
                b.y = b.y0 + dy * k;
            }
            b.carryX = b.x - ox;
            b.carryZ = -(b.y - oy);
            updatePoly(b);
        }
    }

    void tickFall(Body b, float dt) {
        b.vy -= g * dt;
        if (b.vy < -30f) b.vy = -30f;
        b.vx *= Math.max(0f, 1f - 2.5f * dt);
        b.vz *= Math.max(0f, 1f - 2.5f * dt);
        float time = dt;
        int guard = 0;
        while (time > 1e-5f && guard++ < 8) {
            float sp = (float) Math.sqrt(b.vx * b.vx + b.vy * b.vy + b.vz * b.vz);
            float step = time;
            if (sp > 1e-4f && sp * step > MAX_STEP) step = MAX_STEP / sp;
            b.x += b.vx * step;
            b.y -= b.vz * step;
            updatePoly(b);
            nudge(b, false);
            b.z += b.vy * step;
            landBox(b);
            time -= step;
        }
        b.carryX = 0f;
        b.carryY = 0f;
        b.carryZ = 0f;
    }

    void tickChase(Body b, float dt) {
        float dx = px - b.x, dy = (-pz) - b.y;
        float dist = (float) Math.hypot(dx, dy);
        if (dist < 10f && dist > 0.05f) {
            float sp = b.it.sp == 0f ? 2f : Math.abs(b.it.sp);
            float step = sp * dt;
            if (step > MAX_STEP) step = MAX_STEP;
            b.x += dx / dist * step;
            b.y += dy / dist * step;
            updatePoly(b);
            nudge(b, false);
        }
    }

    void landBox(Body b) {
        float floor = -1000f;
        boolean has = false;
        if (onFloor(b.x, -b.y) && b.z <= 0.15f) { floor = 0f; has = true; }
        float cx = b.x, cz = -b.y;
        int cnt = query(cx, cz, b.rad + 0.5f, nearF);
        for (int k = 0; k < cnt; k++) {
            Body o = bodies[nearF[k]];
            if (o == b || !solid(o)) continue;
            if (b.maxX < o.minX || b.minX > o.maxX || b.maxZ < o.minZ || b.minZ > o.maxZ) continue;
            if (!sat(b.poly, b.nv, o.poly, o.nv)) continue;
            float top = o.ramp ? surface(o, cx, cz) : o.z + o.t;
            if (b.z <= top + 0.2f && b.z >= top - 0.8f && b.vy <= 0.2f && b.z + b.t > o.z) {
                if (!has || top > floor) { floor = top; has = true; }
            } else if (b.z < top && b.z + b.t > o.z + 0.05f) {
                // боком: выталкиваем в плане
                b.x += mtvX;
                b.y -= mtvZ;
                updatePoly(b);
            }
        }
        if (has && b.z <= floor) { b.z = floor; if (b.vy < 0f) b.vy = 0f; }
        if (!has && onFloor(b.x, -b.y) && b.z < 0f) { b.z = 0f; if (b.vy < 0f) b.vy = 0f; }
        updatePoly(b);
    }

    /** Вытолкнуть призму из статичных соседей по плану. */
    void nudge(Body b, boolean vertical) {
        for (int pass = 0; pass < 3; pass++) {
            int cnt = query(b.x, -b.y, b.rad + 0.4f, nearF);
            boolean any = false;
            for (int k = 0; k < cnt; k++) {
                Body o = bodies[nearF[k]];
                if (o == b || !solid(o)) continue;
                if (b.z + b.t <= o.z + 0.02f || b.z >= (o.ramp ? surface(o, b.x, -b.y) : o.z + o.t) - 0.02f) continue;
                if (b.maxX < o.minX || b.minX > o.maxX || b.maxZ < o.minZ || b.minZ > o.maxZ) continue;
                if (!sat(b.poly, b.nv, o.poly, o.nv)) continue;
                float push = o.role == FALL ? 0.5f : 1f;
                b.x += mtvX * push;
                b.y -= mtvZ * push;
                updatePoly(b);
                any = true;
            }
            if (!any) break;
        }
        if (vertical) landBox(b);
    }

    void moveHorizontal(float dx, float dz, float dt) {
        float prevX = px, prevZ = pz;
        px += dx;
        pz += dz;
        float stepTo = -1e9f;
        int stepBody = -1;
        boolean stepRamp = false;
        for (int pass = 0; pass < 3; pass++) {
            int cnt = query(px, pz, radius + 0.6f, nearP);
            for (int k = 0; k < cnt; k++) {
                Body b = bodies[nearP[k]];
                if (!b.alive) continue;
                if (b.role == COIN) {
                    if (vertHit(b, py, tall) && circleHit(px, pz, radius * 0.85f, b.poly, b.nv)) collect(b);
                    continue;
                }
                if (b.role == WATER || b.role == DECOR) continue;
                if (!solid(b)) continue;
                if (b.role == GOAL && vertHit(b, py, tall) && circleHit(px, pz, radius, b.poly, b.nv)) goalHit = true;
                if (!circleHit(px, pz, radius, b.poly, b.nv)) continue;
                if (b.ramp) {
                    if (rampSide(b, prevX, prevZ)) {
                        if (probeOk && probeY > stepTo) { stepTo = probeY; stepBody = nearP[k]; stepRamp = true; }
                        continue;
                    }
                } else {
                    float top = b.z + b.t;
                    float bot = b.z;
                    if (top <= py + STEP + 0.02f && top >= py - 0.1f && py + tall > bot) {
                        if (top > stepTo) { stepTo = top; stepBody = nearP[k]; }
                        continue;
                    }
                    if (!(py + 0.03f < top && py + tall > bot + 0.02f)) continue;
                }
                if (b.role == FOE && py + 0.12f < b.z + b.t) touchFoe(b, false);
                if (b.role == HURT) harm();
                if (b.role == FALL) shoveFall(b, dt);
                else {
                    px += sepX;
                    pz += sepZ;
                    killInto(sepX, sepZ);
                }
            }
        }
        float climb = stepRamp ? 2.5f : STEP + 0.02f;
        if (stepTo > py && stepTo - py <= climb) {
            py = stepTo;
            if (pvy < 0f) pvy = 0f;
            grounded = true;
            groundId = stepBody;
            onIce = stepBody >= 0 && bodies[stepBody].role == ICE;
            if (stepBody >= 0 && bodies[stepBody].role == JUMP) launch();
            if (stepBody >= 0 && bodies[stepBody].role == HURT) harm();
            if (stepBody >= 0 && bodies[stepBody].role == FOE) touchFoe(bodies[stepBody], true);
            if (stepBody >= 0 && bodies[stepBody].role == GOAL) goalHit = true;
        }
    }

    /** true: это съезд, боком не толкаем. В probeY высота опоры. */
    boolean rampSide(Body b, float prevX, float prevZ) {
        probeOk = false;
        float topNew = surface(b, px, pz);
        float topOld = surface(b, prevX, prevZ);
        float topHit = surface(b, hitX, hitZ);
        boolean same = holdId >= 0 && holdId < n && bodies[holdId] == b;
        boolean wasOn = same || py + 0.08f >= topOld;
        if (same && py + tall > b.z && pvy <= 8f) {
            probeOk = true;
            probeY = topNew;
            return true;
        }
        if ((wasOn && py <= topNew + 0.35f && py + tall > b.z && pvy <= 8f) || (py >= topNew - STEP && py <= topNew + 0.25f && pvy <= 3f)) {
            probeOk = true;
            probeY = topNew;
            return true;
        }
        if (py + tall > b.z + 0.02f && py < topNew - 0.02f) {
            if (topHit <= py + STEP && topHit >= py - 0.15f) {
                probeOk = true;
                probeY = Math.min(topNew, py + Math.max(STEP, topNew - py));
                // плавный подъём: не выше, чем успевает подшаг
                if (probeY - py > STEP && !wasOn) {
                    probeOk = false;
                    return false;
                }
                return true;
            }
            return false;
        }
        return true;
    }

    void shoveFall(Body b, float dt) {
        float ox = b.x, oy = b.y;
        float giveX = -sepX, giveZ = -sepZ;
        b.x += giveX;
        b.y -= giveZ;
        b.vx = dt > 1e-5f ? giveX / dt * 0.35f : 0f;
        b.vz = dt > 1e-5f ? giveZ / dt * 0.35f : 0f;
        updatePoly(b);
        nudge(b, false);
        float ax = b.x - ox;
        float az = -(b.y - oy);
        px += sepX + ax;
        pz += sepZ + az;
        killInto(sepX + ax, sepZ + az);
    }

    void killInto(float nx, float nz) {
        float sl = (float) Math.hypot(nx, nz);
        if (sl < 1e-5f) return;
        nx /= sl;
        nz /= sl;
        float vn = pvx * nx + pvz * nz;
        if (vn < 0f) { pvx -= vn * nx; pvz -= vn * nz; }
    }

    void moveVertical(float dy) {
        float prev = py;
        py += dy;
        boolean land = false;
        int landId = -1;
        float landY = -1e9f;
        boolean landIce = false, landJump = false, landHurt = false, landFoe = false, landGoal = false;

        if (pvy <= 0.05f && onFloor(px, pz) && prev >= -0.02f && py <= 0.02f) {
            land = true;
            landY = 0f;
            landId = -1;
        }
        int cnt = query(px, pz, radius + 0.4f, nearP);
        for (int k = 0; k < cnt; k++) {
            Body b = bodies[nearP[k]];
            if (!b.alive || !solid(b)) continue;
            if (!circleHit(px, pz, radius * 0.92f, b.poly, b.nv)) continue;
            float top = b.ramp ? surface(b, px, pz) : b.z + b.t;
            if (pvy <= 0.1f && prev >= top - 0.12f && py <= top + 0.05f && py > top - 1.2f) {
                if (top >= landY) {
                    land = true;
                    landY = top;
                    landId = nearP[k];
                    landIce = b.role == ICE;
                    landJump = b.role == JUMP;
                    landHurt = b.role == HURT;
                    landFoe = b.role == FOE;
                    landGoal = b.role == GOAL;
                }
            }
            if (pvy > 0f && prev + tall <= b.z + 0.08f && py + tall > b.z && py < top) {
                py = b.z - tall;
                pvy = 0f;
            }
        }
        if (land && py <= landY + 0.02f) {
            py = landY;
            pvy = 0f;
            grounded = true;
            groundId = landId;
            onIce = landIce;
            if (landJump) launch();
            if (landHurt) harm();
            if (landFoe && landId >= 0) touchFoe(bodies[landId], prev >= bodies[landId].z + bodies[landId].t - 0.2f && pvy <= 0.1f);
            if (landGoal) goalHit = true;
        } else if (dy < 0f) {
            grounded = false;
            onIce = false;
            groundId = -1;
        }
        if (pvy > 0f) { grounded = false; groundId = -1; onIce = false; }
    }

    void snapDown(float maxDrop) {
        float best = -1e9f;
        int id = -1;
        boolean ice = false, jump = false, hurt = false, foe = false, goal = false;
        boolean any = false;
        if (onFloor(px, pz) && py - 0f <= maxDrop && py >= -0.05f) { best = 0f; any = true; id = -1; }
        int cnt = query(px, pz, radius + 0.3f, nearP);
        for (int k = 0; k < cnt; k++) {
            Body b = bodies[nearP[k]];
            if (!solid(b)) continue;
            if (!circleHit(px, pz, radius * 0.92f, b.poly, b.nv)) continue;
            float top = b.ramp ? surface(b, px, pz) : b.z + b.t;
            if (top <= py + 0.08f && py - top <= maxDrop && top > best) {
                best = top;
                any = true;
                id = nearP[k];
                ice = b.role == ICE;
                jump = b.role == JUMP;
                hurt = b.role == HURT;
                foe = b.role == FOE;
                goal = b.role == GOAL;
            }
        }
        if (!any) return;
        py = best;
        if (pvy < 0f) pvy = 0f;
        grounded = true;
        groundId = id;
        onIce = ice;
        if (jump) launch();
        if (hurt) harm();
        if (foe && id >= 0) touchFoe(bodies[id], true);
        if (goal) goalHit = true;
    }

    void launch() {
        pvy = 14f;
        grounded = false;
        groundId = -1;
        coyote = 0f;
        onIce = false;
    }

    void touchFoe(Body b, boolean fromAbove) {
        if (!b.alive) return;
        if (fromAbove && pvy <= 0.15f) {
            b.alive = false;
            kit.score++;
            kit.best = Math.max(kit.best, kit.score);
            kit.play(kit.star);
            kit.save();
            pvy = 8.5f;
            grounded = false;
            groundId = -1;
            if (fx != null) fx.burst(Particles.SPARKS, b.x, b.z + b.t, -b.y, 12, 0.28f);
            return;
        }
        harm();
    }

    void harm() {
        if (harmLock || invul > 0f || won || respawn) return;
        harmLock = true;
        if (kit.hurt()) respawn = true;
        else invul = 1.5f;
    }

    void collect(Body b) {
        if (!b.alive) return;
        b.alive = false;
        kit.score++;
        kit.best = Math.max(kit.best, kit.score);
        kit.play(kit.star);
        kit.save();
        if (fx != null) fx.burst(Particles.SPARKS, b.x, b.z + b.t * 0.5f, -b.y, 10, 0.3f);
    }

    void sense(float x, float y, float z) {
        // монеты и цель, если подшаг их только задел центром
        int cnt = query(x, z, radius + 1f, nearP);
        for (int k = 0; k < cnt; k++) {
            Body b = bodies[nearP[k]];
            if (!b.alive) continue;
            if (b.role == COIN && vertHit(b, y, tall) && circleHit(x, z, radius + 0.05f, b.poly, b.nv)) collect(b);
            else if (b.role == HURT && solid(b) && vertHit(b, y, tall) && circleHit(x, z, radius, b.poly, b.nv)) harm();
            else if (b.role == GOAL && vertHit(b, y, tall) && circleHit(x, z, radius, b.poly, b.nv)) goalHit = true;
            else if (b.role == FOE && vertHit(b, y, tall) && circleHit(x, z, radius, b.poly, b.nv)) {
                boolean above = y >= b.z + b.t - 0.18f && pvy <= 0.2f;
                touchFoe(b, above);
            }
        }
    }

    boolean vertHit(Body b, float feet, float height) {
        return feet < b.z + b.t && feet + height > b.z;
    }

    boolean onFloor(float x, float z) {
        return map.w > 0.05f && map.h > 0.05f && x >= 0f && x <= map.w && z <= 0f && z >= -map.h;
    }

    /** Есть ли вода вокруг цилиндра. В probeY — верхняя кромка. */
    boolean waterAt(float x, float y, float z) {
        probeOk = false;
        probeY = y + tall;
        if (!Options.WATER) return false;
        int cnt = query(x, z, radius + 0.5f, nearP);
        boolean in = false;
        for (int k = 0; k < cnt; k++) {
            Body b = bodies[nearP[k]];
            if (b.role != WATER || !b.alive) continue;
            if (y > b.z + b.t || y + tall < b.z) continue;
            if (!circleHit(x, z, radius * 0.7f, b.poly, b.nv) && !hitIn) {
                // circleHit ложный снаружи; для воды достаточно попадания круга
            }
            if (x < b.minX - radius || x > b.maxX + radius || z < b.minZ - radius || z > b.maxZ + radius) continue;
            if (!circleHit(x, z, radius * 0.65f, b.poly, b.nv)) continue;
            in = true;
            float top = b.z + b.t;
            if (!probeOk || top > probeY) { probeY = top; probeOk = true; }
        }
        return in;
    }

    /** Верх опоры не выше стоп и не глубже reach. */
    float supportAt(float x, float z, float feet, float reach) {
        probeOk = false;
        probeY = -1e9f;
        if (onFloor(x, z) && feet + 0.05f >= 0f && feet - 0f <= reach) { probeOk = true; probeY = 0f; }
        if (head == null) return probeY;
        int cnt = query(x, z, radius + 0.4f, nearP);
        for (int k = 0; k < cnt; k++) {
            Body b = bodies[nearP[k]];
            if (!solid(b)) continue;
            if (!circleHit(x, z, radius * 0.92f, b.poly, b.nv)) continue;
            float top = b.ramp ? surface(b, x, z) : b.z + b.t;
            if (top <= feet + 0.08f && feet - top <= reach && top > probeY) { probeY = top; probeOk = true; }
        }
        return probeY;
    }

    float surface(Body b, float wx, float wz) {
        if (!b.ramp) return b.z + b.t;
        float dx = wx - b.x;
        float dz = wz + b.y;
        float c = MathUtils.cosDeg(b.a), s = MathUtils.sinDeg(b.a);
        float lx = dx * c - dz * s;
        float u = (lx + b.w * 0.5f) / Math.max(b.w, 1e-4f);
        if (u < 0f) u = 0f;
        else if (u > 1f) u = 1f;
        return b.z + b.t * u;
    }

    void updatePoly(Body b) {
        float c = MathUtils.cosDeg(b.a), s = MathUtils.sinDeg(b.a);
        float minX = 1e9f, maxX = -1e9f, minZ = 1e9f, maxZ = -1e9f;
        int nv = b.nv;
        for (int i = 0; i < nv; i++) {
            float lx = b.local[i * 2], ly = b.local[i * 2 + 1];
            float rx = lx * c - ly * s;
            float ry = lx * s + ly * c;
            float wx = b.x + rx;
            float wz = -(b.y + ry);
            b.poly[i * 2] = wx;
            b.poly[i * 2 + 1] = wz;
            if (wx < minX) minX = wx;
            if (wx > maxX) maxX = wx;
            if (wz < minZ) minZ = wz;
            if (wz > maxZ) maxZ = wz;
        }
        b.minX = minX;
        b.maxX = maxX;
        b.minZ = minZ;
        b.maxZ = maxZ;
        b.rad = 0.5f * (float) Math.hypot(maxX - minX, maxZ - minZ);
    }

    void pose(Body b) {
        float yy = b.centered ? b.z + b.t * 0.5f : b.z;
        b.inst.transform.setToTranslation(b.x, yy, -b.y);
        float ang = b.a + b.spin;
        if (ang != 0f) b.inst.transform.rotate(0f, 1f, 0f, ang);
        b.sx = b.x;
        b.sy = b.z + b.t * 0.5f;
        b.sz = -b.y;
    }

    void rebuild() {
        for (int i = 0; i < BUCKETS; i++) head[i] = -1;
        nodeN = 0;
        hugeN = 0;
        int cap = nodeBody.length;
        for (int i = 0; i < n; i++) {
            Body b = bodies[i];
            if (!b.alive || b.role == DECOR) continue;
            int x0 = MathUtils.floor(b.minX / CELL);
            int x1 = MathUtils.floor(b.maxX / CELL);
            int z0 = MathUtils.floor(b.minZ / CELL);
            int z1 = MathUtils.floor(b.maxZ / CELL);
            int span = (x1 - x0 + 1) * (z1 - z0 + 1);
            if (span > 36 || span < 1 || nodeN + span > cap) {
                huge[hugeN++] = i;
                continue;
            }
            for (int x = x0; x <= x1; x++) {
                for (int z = z0; z <= z1; z++) {
                    int h = (x * 73856093 ^ z * 19349663) & (BUCKETS - 1);
                    nodeBody[nodeN] = i;
                    nodeNext[nodeN] = head[h];
                    head[h] = nodeN++;
                }
            }
        }
    }

    int query(float x, float z, float rad, int[] out) {
        if (stampToken >= Integer.MAX_VALUE - 2) {
            stampToken = 1;
            for (int i = 0; i < n; i++) stamp[i] = 0;
        }
        int token = ++stampToken;
        int c = 0;
        for (int i = 0; i < hugeN; i++) {
            int b = huge[i];
            stamp[b] = token;
            out[c++] = b;
        }
        int x0 = MathUtils.floor((x - rad) / CELL);
        int x1 = MathUtils.floor((x + rad) / CELL);
        int z0 = MathUtils.floor((z - rad) / CELL);
        int z1 = MathUtils.floor((z + rad) / CELL);
        if (x1 - x0 > 8) { int m = MathUtils.floor(x / CELL); x0 = m - 4; x1 = m + 4; }
        if (z1 - z0 > 8) { int m = MathUtils.floor(z / CELL); z0 = m - 4; z1 = m + 4; }
        for (int cx = x0; cx <= x1; cx++) {
            for (int cz = z0; cz <= z1; cz++) {
                int h = (cx * 73856093 ^ cz * 19349663) & (BUCKETS - 1);
                for (int e = head[h]; e >= 0; e = nodeNext[e]) {
                    int b = nodeBody[e];
                    if (stamp[b] == token) continue;
                    stamp[b] = token;
                    out[c++] = b;
                }
            }
        }
        return c;
    }

    /** Круг против выпуклого многоугольника. sep — выталкивание круга. */
    boolean circleHit(float cx, float cz, float rad, float[] poly, int nv) {
        if (nv < 3) return false;
        float best = 1e12f;
        hitIn = true;
        float qx = cx, qz = cz;
        for (int i = 0; i < nv; i++) {
            int j = (i + 1) % nv;
            float ax = poly[i * 2], az = poly[i * 2 + 1];
            float ex = poly[j * 2] - ax, ez = poly[j * 2 + 1] - az;
            float dx = cx - ax, dz = cz - az;
            float cross = ez * dx - ex * dz;
            if (cross < -1e-4f) hitIn = false;
            float len2 = ex * ex + ez * ez;
            float t = len2 < 1e-10f ? 0f : (dx * ex + dz * ez) / len2;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;
            float px0 = ax + ex * t, pz0 = az + ez * t;
            float ddx = cx - px0, ddz = cz - pz0;
            float d2 = ddx * ddx + ddz * ddz;
            if (d2 < best) { best = d2; qx = px0; qz = pz0; }
        }
        hitX = qx;
        hitZ = qz;
        float dist = (float) Math.sqrt(Math.max(0f, best));
        if (hitIn) {
            float nx, nz;
            if (dist < 1e-5f) { nx = 1f; nz = 0f; dist = 0f; }
            else { nx = (qx - cx) / dist; nz = (qz - cz) / dist; }
            sepX = nx * (dist + rad);
            sepZ = nz * (dist + rad);
            return true;
        }
        if (dist >= rad) return false;
        if (dist < 1e-5f) { sepX = rad; sepZ = 0f; return true; }
        float nx = (cx - qx) / dist, nz = (cz - qz) / dist;
        sepX = nx * (rad - dist);
        sepZ = nz * (rad - dist);
        return true;
    }

    /** SAT: mtv выталкивает многоугольник A из B. */
    boolean sat(float[] A, int na, float[] B, int nb) {
        bestPen = 1e9f;
        mtvX = mtvZ = 0f;
        if (!satAxes(A, na, A, na, B, nb)) return false;
        if (!satAxes(B, nb, A, na, B, nb)) return false;
        if (bestPen > 1e8f) return false;
        mtvX *= bestPen;
        mtvZ *= bestPen;
        return bestPen > 1e-5f;
    }

    boolean satAxes(float[] edges, int ne, float[] A, int na, float[] B, int nb) {
        for (int i = 0; i < ne; i++) {
            int j = (i + 1) % ne;
            float ex = edges[j * 2] - edges[i * 2];
            float ez = edges[j * 2 + 1] - edges[i * 2 + 1];
            float len = (float) Math.hypot(ex, ez);
            if (len < 1e-6f) continue;
            float nx = -ez / len, nz = ex / len;
            float a0 = 1e9f, a1 = -1e9f, b0 = 1e9f, b1 = -1e9f;
            for (int k = 0; k < na; k++) {
                float p = A[k * 2] * nx + A[k * 2 + 1] * nz;
                if (p < a0) a0 = p;
                if (p > a1) a1 = p;
            }
            for (int k = 0; k < nb; k++) {
                float p = B[k * 2] * nx + B[k * 2 + 1] * nz;
                if (p < b0) b0 = p;
                if (p > b1) b1 = p;
            }
            if (a1 < b0 || b1 < a0) return false;
            float overlap = Math.min(a1, b1) - Math.max(a0, b0);
            float ca = (a0 + a1) * 0.5f, cb = (b0 + b1) * 0.5f;
            float dir = ca < cb ? -1f : 1f;
            if (overlap < bestPen) {
                bestPen = overlap;
                mtvX = nx * dir;
                mtvZ = nz * dir;
            }
        }
        return true;
    }

    public void draw() {
        if (camera == null) return;
        Color sky = map.sky == null ? Color.BLACK : map.sky;
        Gdx.gl.glClearColor(sky.r, sky.g, sky.b, 1f);
        Gdx.gl.glClear(GL20.GL_COLOR_BUFFER_BIT | GL20.GL_DEPTH_BUFFER_BIT);
        Gdx.gl.glCullFace(GL20.GL_BACK);

        float near = eye.view == MapEye.THIRD ? 0.4f : 0.1f;
        if (camera.near != near) camera.near = near;
        if (car) eye.yaw = 90f - heading;
        camPos.set(px, py + (car ? 0.42f : 0.7f), pz);
        eye.place(camera, camPos, lastDt > 0f ? lastDt : FIXED);

        boolean blink = invul > 0f && ((int) (invul * 10f) & 1) == 0;
        poseActor();

        NeoLook.sky(camera, -0.05f, map.sky);
        batch.begin(camera);
        if (groundI != null && camera.frustum.sphereInFrustum(groundX, 0f, groundZ, groundR)) batch.render(groundI, env);
        for (int i = 0; i < n; i++) {
            Body b = bodies[i];
            if (!b.alive || b.role == WATER) continue;
            if (!camera.frustum.sphereInFrustum(b.sx, b.sy, b.sz, b.srad)) continue;
            batch.render(b.inst, env);
        }
        if (!blink) {
            for (int i = 0; i < actorN; i++) if (actor[i] != null) batch.render(actor[i], env);
        }
        drawShadow();
        batch.end();

        NeoLook.grid(camera, 0f, -map.h, map.w, 0f, 0.025f, Math.max(1f, Math.max(map.w, map.h) / 80f));
        Gdx.gl.glEnable(GL20.GL_BLEND);
        batch.begin(camera);
        for (int i = 0; i < n; i++) {
            Body b = bodies[i];
            if (!b.alive || b.role != WATER) continue;
            if (!camera.frustum.sphereInFrustum(b.sx, b.sy, b.sz, b.srad)) continue;
            batch.render(b.inst, env);
        }
        batch.end();
        Gdx.gl.glDepthMask(true);
        if (fx != null) fx.draw(camera);
    }

    void drawShadow() {
        float sy = py;
        boolean has = false;
        if (grounded) { sy = py; has = true; }
        else {
            supportAt(px, pz, py, 30f);
            if (probeOk) { sy = probeY; has = true; }
        }
        if (!has) return;
        if (!camera.frustum.sphereInFrustum(px, sy, pz, 2f)) return;
        float lift = Math.max(0f, py - sy);
        float a = MathUtils.clamp(0.4f - lift * 0.02f, 0.08f, 0.42f);
        float sc = (car ? 1.8f : 1.2f) + lift * 0.035f;
        if (shadowBlend != null) shadowBlend.opacity = a;
        shadowI.transform.setToTranslation(px, sy + 0.045f, pz);
        shadowI.transform.scale(sc, 1f, sc);
        batch.render(shadowI, env);
    }

    void poseActor() {
        float spd = (float) Math.hypot(pvx, pvz);
        float fx, fz;
        if (car) {
            fx = MathUtils.cosDeg(heading);
            fz = -MathUtils.sinDeg(heading);
            wheelSpin = (wheelSpin + carSpeed / 0.32f * (lastDt > 0f ? lastDt : FIXED) * MathUtils.radiansToDegrees) % 360f;
        } else if (spd > 0.35f) {
            fx = pvx / spd;
            fz = pvz / spd;
        } else {
            fx = MathUtils.sinDeg(eye.yaw);
            fz = -MathUtils.cosDeg(eye.yaw);
        }
        if (grounded && spd > 0.4f) gait += spd * (lastDt > 0f ? lastDt : FIXED) * 2.4f;
        float swing = grounded && spd > 0.4f ? MathUtils.sin(gait) * 32f : 0f;
        if (ball) {
            actor[0].transform.setToTranslation(px, py + 0.45f, pz);
            actor[0].transform.mul(rollMat);
            actor[0].transform.scale(0.9f, 0.9f, 0.9f);
            return;
        }
        setBasis(px, py, pz, fx, fz);
        if (man) poseMan(swing);
        else if (owl) poseOwl(spd);
        else poseCar();
    }

    /** Базис: локальный −Z смотрит вперёд, +X вправо. */
    void setBasis(float tx, float ty, float tz, float fx, float fz) {
        float len = (float) Math.hypot(fx, fz);
        if (len < 1e-5f) { fx = 1f; fz = 0f; len = 1f; }
        fx /= len;
        fz /= len;
        float rx = -fz, rz = fx;
        float[] v = basis.val;
        v[0] = rx; v[1] = 0f; v[2] = rz; v[3] = 0f;
        v[4] = 0f; v[5] = 1f; v[6] = 0f; v[7] = 0f;
        v[8] = -fx; v[9] = 0f; v[10] = -fz; v[11] = 0f;
        v[12] = tx; v[13] = ty; v[14] = tz; v[15] = 1f;
    }

    void applyPart(ModelInstance inst, float lx, float ly, float lz, float rotX, float sx, float sy, float sz) {
        partSet(inst, lx, ly, lz, rotX, 0f, sx, sy, sz);
    }

    void partSet(ModelInstance inst, float lx, float ly, float lz, float rotX, float rotZ, float sx, float sy, float sz) {
        matA.set(basis);
        matA.translate(lx, ly, lz);
        if (rotZ != 0f) matA.rotate(0f, 0f, 1f, rotZ);
        if (rotX != 0f) matA.rotate(1f, 0f, 0f, rotX);
        matA.scale(sx, sy, sz);
        inst.transform.set(matA);
    }

    void poseMan(float swing) {
        applyPart(actor[0], 0f, 0.70f, 0f, 0f, 0.40f, 0.42f, 0.22f);
        applyPart(actor[1], 0f, 1.04f, 0f, 0f, 0.26f, 0.26f, 0.26f);
        limb(actor[2], -0.11f, 0.50f, 0f, swing, 0.46f, 0.13f, 0.46f, 0.14f);
        limb(actor[3], 0.11f, 0.50f, 0f, -swing, 0.46f, 0.13f, 0.46f, 0.14f);
        limb(actor[4], -0.28f, 0.86f, 0f, -swing, 0.36f, 0.10f, 0.36f, 0.10f);
        limb(actor[5], 0.28f, 0.86f, 0f, swing, 0.36f, 0.10f, 0.36f, 0.10f);
        applyPart(actor[6], -0.07f, 1.08f, -0.12f, 0f, 0.06f, 0.06f, 0.04f);
        applyPart(actor[7], 0.07f, 1.08f, -0.12f, 0f, 0.06f, 0.06f, 0.04f);
    }

    /** Конечность крутится в суставе, а не вокруг своего центра. */
    void limb(ModelInstance inst, float hx, float hy, float hz, float rotX, float len, float sx, float sy, float sz) {
        matA.set(basis);
        matA.translate(hx, hy, hz);
        if (rotX != 0f) matA.rotate(1f, 0f, 0f, rotX);
        matA.translate(0f, -len * 0.5f, 0f);
        matA.scale(sx, sy, sz);
        inst.transform.set(matA);
    }

    void poseOwl(float spd) {
        float flap = MathUtils.sin(gait * 1.6f + lastDt) * (18f + Math.min(24f, spd * 4f));
        applyPart(actor[0], 0f, 0.46f, 0f, 0f, 0.52f, 0.48f, 0.46f);
        applyPart(actor[1], 0f, 0.62f, -0.06f, 0f, 0.34f, 0.32f, 0.30f);
        applyPart(actor[2], 0f, 0.86f, -0.02f, 0f, 0.40f, 0.38f, 0.36f);
        applyPart(actor[3], -0.12f, 0.92f, -0.16f, 0f, 0.12f, 0.12f, 0.08f);
        applyPart(actor[4], 0.12f, 0.92f, -0.16f, 0f, 0.12f, 0.12f, 0.08f);
        applyPart(actor[5], -0.12f, 0.92f, -0.20f, 0f, 0.06f, 0.06f, 0.05f);
        applyPart(actor[6], 0.12f, 0.92f, -0.20f, 0f, 0.06f, 0.06f, 0.05f);
        applyPart(actor[7], 0f, 0.80f, -0.22f, 0f, 0.10f, 0.08f, 0.12f);
        partSet(actor[8], -0.40f, 0.55f, 0.02f, 0f, flap, 0.42f, 0.10f, 0.26f);
        partSet(actor[9], 0.40f, 0.55f, 0.02f, 0f, -flap, 0.42f, 0.10f, 0.26f);
    }

    void poseCar() {
        applyPart(actor[0], 0f, 0.40f, 0f, 0f, 1.30f, 0.34f, 1.55f);
        applyPart(actor[1], 0f, 0.70f, 0.12f, 0f, 1.00f, 0.28f, 0.85f);
        float[] wx = {-0.62f, 0.62f, -0.62f, 0.62f};
        float[] wz = {-0.62f, -0.62f, 0.62f, 0.62f};
        for (int i = 0; i < 4; i++) {
            matA.set(basis);
            matA.translate(wx[i], 0.28f, wz[i]);
            matA.rotate(0f, 0f, 1f, 90f);
            matA.rotate(0f, 1f, 0f, wheelSpin);
            matA.scale(0.58f, 0.26f, 0.58f);
            actor[2 + i].transform.set(matA);
        }
    }

    public void dispose() {
        if (batch != null) batch.dispose();
        batch = null;
        if (models != null) {
            for (int i = 0; i < models.size(); i++) {
                Model m = models.get(i);
                if (m != null) m.dispose();
            }
            models.clear();
        }
        models = null;
        if (fx != null) fx.dispose();
        fx = null;
        groundI = gridI = shadowI = null;
        for (int i = 0; i < actor.length; i++) actor[i] = null;
    }

    static final class Body {
        GameMap.Item it;
        int role, shape, nv, glow = -1;
        float x, y, z, x0, y0, z0, w, h, t, a;
        float vx, vy, vz, phase, spin;
        float carryX, carryY, carryZ;
        float minX, maxX, minZ, maxZ, rad;
        float sx, sy, sz, srad;
        float[] local, poly;
        boolean alive = true, ramp, centered, path, chase, spins, visual;
        ModelInstance inst;
    }
}
";
        public const string NeoLook = @"import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Graphics;
import com.badlogic.gdx.graphics.Camera;
import com.badlogic.gdx.graphics.Color;
import com.badlogic.gdx.graphics.GL20;
import com.badlogic.gdx.graphics.VertexAttributes;
import com.badlogic.gdx.graphics.g3d.Material;
import com.badlogic.gdx.graphics.g3d.Model;
import com.badlogic.gdx.graphics.g3d.attributes.ColorAttribute;
import com.badlogic.gdx.graphics.g3d.utils.ModelBuilder;
import com.badlogic.gdx.graphics.glutils.ShapeRenderer;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.Matrix4;
import com.badlogic.gdx.math.Vector3;

/**
 * Вид игр NeoRing: тёмный зал, бирюзовая сетка, светящиеся линии. Здесь только рисование, правил игры нет.
 * Поэтому механику придумывают на простых фигурах, а потом меняют один вид. Цвет tint может быть null.
 */
public class NeoLook {
    public static final Color LINE = new Color(.35f, 1, .86f, 1), WHITE = new Color(.97f, .99f, 1, 1), PINK = new Color(1, .24f, .66f, 1), TABLE = new Color(.05f, .34f, .37f, 1);
    static final Color a = new Color(), b = new Color(), c = new Color(), d = new Color();
    static final Matrix4 flat = new Matrix4(); static final Vector3 far = new Vector3();
    static ShapeRenderer own; static Graphics made;

    static ShapeRenderer pen() { if (own == null || made != Gdx.graphics) { own = new ShapeRenderer(); made = Gdx.graphics; } return own; }
    static void blend() { Gdx.gl.glEnable(GL20.GL_BLEND); Gdx.gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA); }

    // ---------- плоские игры: pen уже начат в режиме Filled ----------

    /** Небо, сияние и уходящий вдаль пол. l и y левый нижний угол экрана, move сдвигает пол вслед за камерой. */
    public static void sky(ShapeRenderer pen, float l, float y, float w, float h, float move, Color tint) {
        blend(); float hz = y + h * .32f, px = h / 630;
        a.set(.016f, .027f, .063f, 1); b.set(.031f, .063f, .133f, 1); c.set(.04f, .15f, .21f, 1); if (tint != null) { a.lerp(tint, .3f); b.lerp(tint, .35f); c.lerp(tint, .3f); }
        float mid = hz + h * .34f; pen.rect(l, mid, w, y + h - mid, b, b, a, a); pen.rect(l, hz, w, mid - hz, c, c, b, b);
        a.set(.02f, .045f, .085f, 1); b.set(.03f, .10f, .14f, 1); pen.rect(l, y, w, hz - y, a, a, b, b);
        a.set(.18f, .77f, .73f, .3f); b.set(a); b.a = 0; pen.rect(l, hz, w, h * .2f, a, a, b, b); pen.rect(l, hz - h * .1f, w, h * .1f, b, b, a, a);
        for (int i = 1; i < 16; i++) { float k = 1f / (i * .5f + .5f), at = hz - (hz - y) * k; pen.setColor(.3f, .95f, .85f, .14f + .46f * k); pen.rect(l, at, w, px * (1 + k)); }
        float near = w * .15f, top = w * .028f, slide = move / near; slide -= MathUtils.floor(slide); a.set(.3f, .95f, .85f, .16f); b.set(.3f, .95f, .85f, .6f);
        for (int i = -20; i <= 21; i++) { float u = i - slide; pen.rectLine(l + w / 2 + u * top, hz, l + w / 2 + u * near, y, px * 1.5f, a, b); }
    }

    /** Поле сверху: стол с сеткой и светлым краем. На экране видна часть l..r, lo..hi. */
    public static void table(ShapeRenderer pen, float w, float h, float step, float l, float lo, float r, float hi, Color tint) {
        blend(); a.set(.024f, .19f, .22f, 1); b.set(.055f, .41f, .44f, 1); if (tint != null) { a.lerp(tint, .45f); b.lerp(tint, .45f); }
        for (int i = 3; i > 0; i--) { float o = i * .16f; pen.setColor(.27f, 1, .86f, .07f); pen.rect(-o, -o, w + 2 * o, h + 2 * o); } pen.rect(0, 0, w, h, a, a, b, b);
        float x0 = Math.max(0, l), x1 = Math.min(w, r), y0 = Math.max(0, lo), y1 = Math.min(h, hi); if (x1 > x0 && y1 > y0) {
            for (int i = (int) (x0 / step); i * step <= x1; i++) { pen.setColor(.35f, 1, .86f, i % 5 == 0 ? .34f : .15f); pen.rect(i * step - .015f, y0, .03f, y1 - y0); }
            for (int i = (int) (y0 / step); i * step <= y1; i++) { pen.setColor(.35f, 1, .86f, i % 5 == 0 ? .34f : .15f); pen.rect(x0, i * step - .015f, x1 - x0, .03f); } }
        pen.setColor(WHITE); frame(pen, 0, 0, w, h, .06f);
    }
    static void frame(ShapeRenderer pen, float x, float y, float w, float h, float t) { pen.rect(x, y, w, t); pen.rect(x, y + h - t, w, t); pen.rect(x, y + t, t, h - 2 * t); pen.rect(x + w - t, y + t, t, h - 2 * t); }

    /** Тёмная заливка фигуры этого цвета и её светлый край. */
    public static Color fill(Color from, Color out) { return out.set(from.r * .42f, from.g * .42f + .02f, from.b * .42f + .03f, from.a); }
    public static Color rim(Color from, Color out) { out.set(from); out.a = 1; return out.lerp(Color.WHITE, .35f); }

    /** Плита: сияние, тёмная середина, светящийся край. */
    public static void slab(ShapeRenderer pen, float x, float y, float w, float h, float red, float green, float blue) {
        blend(); d.set(red, green, blue, 1); for (int i = 3; i > 0; i--) { float o = i * .055f; pen.setColor(red, green, blue, .11f); pen.rect(x - o, y - o, w + 2 * o, h + 2 * o); }
        fill(d, a); b.set(a).lerp(d, .35f); pen.rect(x, y, w, h, a, a, b, b); pen.setColor(rim(d, c)); frame(pen, x, y, w, h, Math.min(.05f, Math.min(w, h) * .2f));
    }
    /** Шар: сияние, цвет и блик. */
    public static void orb(ShapeRenderer pen, float x, float y, float r, float red, float green, float blue) {
        blend(); for (int i = 3; i > 0; i--) { pen.setColor(red, green, blue, .12f); pen.circle(x, y, r * (1 + i * .17f), 32); }
        pen.setColor(rim(d.set(red, green, blue, 1), c)); pen.circle(x, y, r, 36); pen.setColor(red, green, blue, 1); pen.circle(x, y, r * .88f, 36); pen.setColor(1, 1, 1, .35f); pen.circle(x - r * .28f, y + r * .34f, r * .24f, 18);
    }
    /** Светящаяся линия. */
    public static void line(ShapeRenderer pen, float x, float y, float x2, float y2, float t, float red, float green, float blue) { blend(); pen.setColor(red, green, blue, .2f); pen.rectLine(x, y, x2, y2, t * 3.4f); pen.setColor(red, green, blue, 1); pen.rectLine(x, y, x2, y2, t); }

    // ---------- объёмные игры ----------

    /** Фон до моделей: небо, сияние у горизонта и бесконечная сетка пола на высоте ground. Экран уже очищен. */
    public static void sky(Camera cam, float ground, Color tint) {
        ShapeRenderer pen = pen(); float hz = cam.direction.y < 0 ? 1.6f : -1.6f; far.set(cam.direction.x, 0, cam.direction.z);
        if (far.len() > .08f) { far.nor().scl(5000).add(cam.position); far.prj(cam.combined); hz = MathUtils.clamp(far.y, -1.6f, 1.6f); }
        Gdx.gl.glDisable(GL20.GL_DEPTH_TEST); Gdx.gl.glDisable(GL20.GL_CULL_FACE); Gdx.gl.glDepthMask(false); blend(); pen.setProjectionMatrix(flat.idt()); pen.begin(ShapeRenderer.ShapeType.Filled);
        a.set(.016f, .027f, .063f, 1); b.set(.031f, .063f, .133f, 1); c.set(.04f, .15f, .21f, 1); if (tint != null) { a.lerp(tint, .3f); b.lerp(tint, .35f); c.lerp(tint, .3f); }
        pen.rect(-1, hz + .7f, 2, 3, b, b, a, a); pen.rect(-1, hz, 2, .7f, c, c, b, b); a.set(.02f, .045f, .085f, 1); b.set(.03f, .10f, .14f, 1); pen.rect(-1, hz - 4, 2, 3, a, a, a, a); pen.rect(-1, hz - 1, 2, 1, a, a, b, b);
        a.set(.18f, .77f, .73f, .34f); b.set(a); b.a = 0; pen.rect(-1, hz, 2, .36f, a, a, b, b); pen.rect(-1, hz - .2f, 2, .2f, b, b, a, a); pen.end();
        if (cam.position.y > ground) { float s = 4, size = 140, x = MathUtils.floor(cam.position.x / s) * s, z = MathUtils.floor(cam.position.z / s) * s; pen.setProjectionMatrix(cam.combined); pen.begin(ShapeRenderer.ShapeType.Line); b.set(.3f, .95f, .85f, 0);
            for (float o = -size; o <= size; o += s) { a.set(.3f, .95f, .85f, .34f * (1 - Math.abs(o) / size)); pen.line(x + o, ground, z, x + o, ground, z - size, a, b); pen.line(x + o, ground, z, x + o, ground, z + size, a, b); pen.line(x, ground, z + o, x - size, ground, z + o, a, b); pen.line(x, ground, z + o, x + size, ground, z + o, a, b); } pen.end(); }
        Gdx.gl.glDepthMask(true); Gdx.gl.glEnable(GL20.GL_DEPTH_TEST); Gdx.gl.glEnable(GL20.GL_CULL_FACE); Gdx.gl.glDisable(GL20.GL_BLEND);
    }
    /** Сетка и светлый край поля поверх пола: после моделей, за блоками её не видно. */
    public static void grid(Camera cam, float x0, float z0, float x1, float z1, float y, float step) {
        ShapeRenderer pen = pen(); Gdx.gl.glEnable(GL20.GL_DEPTH_TEST); Gdx.gl.glDepthMask(false); blend(); pen.setProjectionMatrix(cam.combined); pen.begin(ShapeRenderer.ShapeType.Line); int n = 0;
        for (float x = x0; x <= x1 + .01f; x += step, n++) { pen.setColor(.35f, 1, .86f, n % 5 == 0 ? .55f : .25f); pen.line(x, y, z0, x, y, z1); } n = 0;
        for (float z = z0; z <= z1 + .01f; z += step, n++) { pen.setColor(.35f, 1, .86f, n % 5 == 0 ? .55f : .25f); pen.line(x0, y, z, x1, y, z); }
        for (int i = 0; i < 3; i++) { float o = i * .03f; pen.setColor(.97f, .99f, 1, 1 - i * .3f); pen.line(x0 - o, y, z0 - o, x1 + o, y, z0 - o); pen.line(x1 + o, y, z0 - o, x1 + o, y, z1 + o); pen.line(x1 + o, y, z1 + o, x0 - o, y, z1 + o); pen.line(x0 - o, y, z1 + o, x0 - o, y, z0 - o); }
        pen.end(); Gdx.gl.glDepthMask(true); Gdx.gl.glDisable(GL20.GL_BLEND);
    }
    /** Материал, который немного светится сам. */
    public static Material glow(float r, float g, float b1) { return new Material(ColorAttribute.createDiffuse(r * .62f, g * .62f, b1 * .62f, 1), ColorAttribute.createEmissive(r * .26f, g * .26f, b1 * .26f, 1)); }
    /** Материал светящихся линий этого цвета. */
    public static Material rim(float r, float g, float b1) { Color e = rim(d.set(r, g, b1, 1), new Color()); return new Material(ColorAttribute.createDiffuse(0, 0, 0, 1), ColorAttribute.createEmissive(e)); }
    /** Блок с тёмными гранями и светящимися рёбрами. */
    public static Model box(float w, float h, float dd, float r, float g, float b1) {
        long use = VertexAttributes.Usage.Position | VertexAttributes.Usage.Normal; ModelBuilder m = new ModelBuilder(); m.begin();
        m.part(""body"", GL20.GL_TRIANGLES, use, glow(r * .55f, g * .55f, b1 * .55f)).box(w, h, dd); m.part(""rim"", GL20.GL_LINES, use, rim(r, g, b1)).box(w + .015f, h + .015f, dd + .015f); return m.end();
    }
}
";
    }
}
