// Код частей для игр на Java: вода, жидкость, море, частицы, ткань. Черновики писал Grok, проверено и исправлено здесь.
namespace NeoRing
{
    static class GameFxCode
    {
        public const string Water = @"import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.graphics.Camera;
import com.badlogic.gdx.graphics.GL20;
import com.badlogic.gdx.graphics.glutils.ImmediateModeRenderer20;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.Vector2;
import com.badlogic.gdx.physics.box2d.Body;
import com.badlogic.gdx.physics.box2d.BodyDef;
import com.badlogic.gdx.physics.box2d.CircleShape;
import com.badlogic.gdx.physics.box2d.Fixture;
import com.badlogic.gdx.physics.box2d.PolygonShape;
import com.badlogic.gdx.physics.box2d.Shape;
import com.badlogic.gdx.physics.box2d.World;
import com.badlogic.gdx.utils.Array;

/** Прямоугольный бассейн: волна из столбиков на пружинах и плавучесть Box2D. */
public class Water {

    public static final String WATER = ""water"", LAVA = ""lava"", ACID = ""acid"", HONEY = ""honey"", OIL = ""oil"";

    public interface Splash {
        // Сообщает о всплеске: точка и сила 0..1.
        void at(float x, float y, float power);
    }

    public Splash onSplash;

    private static final int MAX_COLS = 160;
    private static final int MAX_VERTS = 8192;
    private static final int TRACK = 64;
    private static final int POLY = 16;
    private static final float STEP = 1f / 60f;
    private static final float DT_MAX = 0.05f;
    private static final float TWO_PI = 6.2831853f;

    public final float x, y, w; // левый нижний угол и ширина
    private final int n;
    private final float spacing;
    private float depth;
    private float targetDepth;

    // Скорость столбика — метры за один шаг 1/60, не м/с.
    private final float[] colX;
    private final float[] colY;
    private final float[] colV;
    private final float[] leftD;
    private final float[] rightD;
    private final float[] phase;

    private float tension = 0.025f;
    private float damp = 0.04f;
    private float spread = 0.2f;
    private int passes = 8;
    private float rippleAmp = 0.01f;
    private float rippleFreq = 2f;
    private float hitGain = 1f;
    private float density = 1f;
    private float linDrag = 3f;
    private float angDrag = 1.2f;

    private float botR, botG, botB, botA;
    private float topR, topG, topB, topA;
    private float lineR, lineG, lineB, lineA;
    private float hiR, hiG, hiB, hiA;
    private float glowR, glowG, glowB, glowA;
    private boolean glow;

    private float accum;
    private float simTime;
    private float glint;

    private final float[] inX = new float[POLY];
    private final float[] inY = new float[POLY];
    private final float[] outX = new float[POLY];
    private final float[] outY = new float[POLY];
    private float subArea, subX, subY;

    private final Array<Body> bodies = new Array<Body>(false, 512);
    private final Vector2 tmp = new Vector2();
    private float minX, minY, maxX, maxY;
    private boolean hasBounds;
    private float sumArea, sumSpin;
    private float gravX, gravY;

    private final Body[] slotBody = new Body[TRACK];
    private final float[] slotTime = new float[TRACK];
    private final float[] slotSplash = new float[TRACK];
    private final byte[] slotState = new byte[TRACK];

    private ImmediateModeRenderer20 renderer;
    private boolean batch;
    private int curPrim;
    private int stripCount;
    private float ax, ay, ar, ag, ab, aa;
    private float bx, by, br, bg, bb, ba;

    // Бассейн: левый нижний угол, ширина, глубина в покое, вид жидкости.
    public Water(float x, float y, float w, float h, String kind) {
        this.x = san(x, 0f, -100000f, 100000f);
        this.y = san(y, 0f, -100000f, 100000f);
        this.w = san(w, 1f, 0.05f, 4000f);
        depth = san(h, 1f, 0.05f, 4000f);
        targetDepth = depth;
        int count = (int) (this.w / 0.22f) + 1;
        if (count < 2) count = 2;
        if (count > MAX_COLS) count = MAX_COLS;
        n = count;
        spacing = this.w / (n - 1);
        colX = new float[n];
        colY = new float[n];
        colV = new float[n];
        leftD = new float[n];
        rightD = new float[n];
        phase = new float[n];
        float rest = this.y + depth;
        for (int i = 0; i < n; i++) {
            colX[i] = this.x + spacing * i;
            colY[i] = rest;
            phase[i] = MathUtils.random(0f, TWO_PI);
        }
        tune(kind);
        for (int i = 0; i < TRACK; i++) slotSplash[i] = -1f;
    }

    // Только графика.
    public void create() {
        if (renderer != null) {
            renderer.dispose();
            renderer = null;
        }
        renderer = new ImmediateModeRenderer20(MAX_VERTS, false, true, 0);
    }

    // Толкает поверхность: speed м/с (вниз отрицательная), width ширина удара.
    public void hit(float px, float speed, float width) {
        px = san(px, x, -100000f, 100000f);
        speed = san(speed, 0f, -80f, 80f);
        width = san(width, spacing, 0.02f, 4000f);
        float half = width * 0.5f;
        if (half < spacing * 0.5f) half = spacing * 0.5f;
        float impulse = speed * hitGain * STEP;
        for (int i = 0; i < n; i++) {
            float dist = colX[i] - px;
            if (dist < 0f) dist = -dist;
            if (dist > half) continue;
            float t = 1f - dist / half;
            float wgt = t * t * (3f - 2f * t);
            colV[i] += impulse * wgt;
        }
        clampCols();
    }

    // Высота поверхности в точке x; за краями — высота ближайшего края.
    public float surface(float px) {
        px = san(px, x, -100000f, 100000f);
        if (n <= 1) return colY[0];
        float u = (px - x) / w * (n - 1);
        if (u <= 0f) return safeY(0);
        if (u >= n - 1) return safeY(n - 1);
        int i = (int) u;
        if (i < 0) i = 0;
        if (i >= n - 1) return safeY(n - 1);
        float f = u - i;
        float s = colY[i] + (colY[i + 1] - colY[i]) * f;
        if (!good(s)) return y + depth;
        return s;
    }

    // Точка внутри бассейна и ниже поверхности.
    public boolean inside(float px, float py) {
        px = san(px, x, -100000f, 100000f);
        py = san(py, y, -100000f, 100000f);
        if (px < x || px > x + w) return false;
        if (py < y) return false;
        return py < surface(px);
    }

    // Плавно меняет глубину к h.
    public void level(float h) {
        targetDepth = san(h, depth, 0.05f, 4000f);
    }

    // Шаг волн: dt не больше 0.05, внутри шаги 1/60.
    public void step(float dt) {
        if (!good(dt) || dt <= 0f) return;
        if (dt > DT_MAX) dt = DT_MAX;
        accum += dt;
        if (!good(accum) || accum > DT_MAX) accum = DT_MAX;
        int guard = 0;
        while (accum >= STEP && guard < 4) {
            accum -= STEP;
            advanceTime();
            waves();
            guard++;
        }
    }

    // Плавучесть и сопротивление динамических тел. Вызывать перед world.step(1/60).
    public void push(World world) {
        if (world == null) return;
        Vector2 g = world.getGravity();
        gravX = san(g.x, 0f, -2000f, 2000f);
        gravY = san(g.y, 0f, -2000f, 2000f);
        expire();
        bodies.clear();
        world.getBodies(bodies);
        for (int i = 0, bn = bodies.size; i < bn; i++) {
            Body body = bodies.get(i);
            if (body == null) continue;
            if (!body.isActive()) continue;
            if (body.getType() != BodyDef.BodyType.DynamicBody) continue;
            takeBody(body);
        }
    }

    // Рисует воду в камеру.
    public void draw(Camera camera) {
        if (renderer == null || camera == null) return;
        GL20 gl = Gdx.gl;
        gl.glEnable(GL20.GL_BLEND);
        gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        gl.glDepthMask(false);
        try {
            drawBody(camera);
            if (glow) {
                gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE);
                drawGlow(camera);
                gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
            }
            drawGlints(camera);
            drawLine(camera);
        } finally {
            endBatch();
            gl.glDisable(GL20.GL_BLEND);
            gl.glDepthMask(true);
            gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        }
    }

    // Освобождает графику.
    public void dispose() {
        if (renderer != null) {
            renderer.dispose();
            renderer = null;
        }
        batch = false;
    }

    private void tune(String kind) {
        // Вода — значения по умолчанию, дальше только отличия.
        botR = 0.04f; botG = 0.16f; botB = 0.36f; botA = 0.68f;
        topR = 0.42f; topG = 0.78f; topB = 0.96f; topA = 0.40f;
        lineR = 0.84f; lineG = 0.96f; lineB = 1f; lineA = 0.88f;
        hiR = 0.88f; hiG = 0.96f; hiB = 1f; hiA = 0.22f;
        density = 1f;
        linDrag = 3.2f;
        angDrag = 1.2f;
        tension = 0.025f;
        damp = 0.038f;
        spread = 0.22f;
        passes = 8;
        rippleAmp = 0.012f;
        rippleFreq = 2.1f;
        hitGain = 1.15f;
        glow = false;
        if (LAVA.equals(kind)) {
            botR = 0.32f; botG = 0.02f; botB = 0f; botA = 0.84f;
            topR = 1f; topG = 0.40f; topB = 0.04f; topA = 0.64f;
            lineR = 1f; lineG = 0.88f; lineB = 0.38f; lineA = 0.95f;
            hiR = 1f; hiG = 0.92f; hiB = 0.55f; hiA = 0.26f;
            glowR = 1f; glowG = 0.32f; glowB = 0.02f; glowA = 0.30f;
            density = 2.5f;
            linDrag = 48f;
            angDrag = 22f;
            tension = 0.03f;
            damp = 0.42f;
            spread = 0.035f;
            passes = 2;
            rippleAmp = 0.003f;
            rippleFreq = 1.1f;
            hitGain = 0.08f;
            glow = true;
        } else if (ACID.equals(kind)) {
            botR = 0.04f; botG = 0.26f; botB = 0.05f; botA = 0.66f;
            topR = 0.58f; topG = 0.95f; topB = 0.22f; topA = 0.44f;
            lineR = 0.78f; lineG = 1f; lineB = 0.42f; lineA = 0.9f;
            hiR = 0.86f; hiG = 1f; hiB = 0.62f; hiA = 0.22f;
            glowR = 0.45f; glowG = 1f; glowB = 0.18f; glowA = 0.26f;
            density = 1.12f;
            linDrag = 4.2f;
            angDrag = 1.6f;
            tension = 0.024f;
            damp = 0.045f;
            spread = 0.18f;
            passes = 6;
            rippleAmp = 0.01f;
            rippleFreq = 2.5f;
            hitGain = 0.85f;
            glow = true;
        } else if (HONEY.equals(kind)) {
            botR = 0.40f; botG = 0.18f; botB = 0.02f; botA = 0.86f;
            topR = 0.96f; topG = 0.70f; topB = 0.16f; topA = 0.72f;
            lineR = 1f; lineG = 0.90f; lineB = 0.5f; lineA = 0.9f;
            hiR = 1f; hiG = 0.94f; hiB = 0.65f; hiA = 0.18f;
            density = 2.15f;
            linDrag = 70f;
            angDrag = 32f;
            tension = 0.032f;
            damp = 0.5f;
            spread = 0.025f;
            passes = 2;
            rippleAmp = 0.0015f;
            rippleFreq = 0.8f;
            hitGain = 0.05f;
        } else if (OIL.equals(kind)) {
            botR = 0.05f; botG = 0.04f; botB = 0.03f; botA = 0.8f;
            topR = 0.2f; topG = 0.16f; topB = 0.09f; topA = 0.55f;
            lineR = 0.55f; lineG = 0.48f; lineB = 0.32f; lineA = 0.7f;
            hiR = 0.78f; hiG = 0.7f; hiB = 0.48f; hiA = 0.16f;
            density = 0.78f;
            linDrag = 2.1f;
            angDrag = 0.8f;
            tension = 0.02f;
            damp = 0.05f;
            spread = 0.15f;
            passes = 6;
            rippleAmp = 0.008f;
            rippleFreq = 1.5f;
            hitGain = 0.7f;
        }
        if (damp < 0f) damp = 0f;
        if (damp > 0.92f) damp = 0.92f;
        if (passes < 1) passes = 1;
        if (passes > 8) passes = 8;
    }

    private void advanceTime() {
        simTime += STEP;
        glint += STEP;
        if (glint > 628.3185f) glint -= 628.3185f;
        if (simTime > 10000f) {
            simTime -= 10000f;
            for (int i = 0; i < TRACK; i++) {
                slotTime[i] -= 10000f;
                slotSplash[i] -= 10000f;
            }
        }
    }

    private void waves() {
        float nd = depth + (targetDepth - depth) * 0.05f;
        if (!good(nd)) nd = depth;
        float shift = nd - depth;
        depth = nd;
        float rest = y + depth;
        for (int i = 0; i < n; i++) {
            colY[i] += shift;
            float rip = rippleAmp * MathUtils.sin(glint * rippleFreq + phase[i]);
            float disp = colY[i] - rest - rip;
            colV[i] += -tension * disp - colV[i] * damp;
            colY[i] += colV[i];
        }
        for (int p = 0; p < passes; p++) {
            for (int i = 0; i < n; i++) {
                if (i > 0) {
                    float d = spread * (colY[i] - colY[i - 1]);
                    if (d > 0.6f) d = 0.6f;
                    else if (d < -0.6f) d = -0.6f;
                    leftD[i] = d;
                    colV[i - 1] += d;
                } else {
                    leftD[i] = 0f;
                }
                if (i < n - 1) {
                    float d = spread * (colY[i] - colY[i + 1]);
                    if (d > 0.6f) d = 0.6f;
                    else if (d < -0.6f) d = -0.6f;
                    rightD[i] = d;
                    colV[i + 1] += d;
                } else {
                    rightD[i] = 0f;
                }
            }
            for (int i = 0; i < n; i++) {
                if (i > 0) colY[i - 1] += leftD[i];
                if (i < n - 1) colY[i + 1] += rightD[i];
            }
        }
        clampCols();
    }

    private void clampCols() {
        float rest = y + depth;
        float lim = depth * 0.65f;
        if (lim < 0.15f) lim = 0.15f;
        if (lim > 1.6f) lim = 1.6f;
        for (int i = 0; i < n; i++) {
            if (!good(colY[i]) || !good(colV[i])) {
                colY[i] = rest;
                colV[i] = 0f;
                continue;
            }
            float d = colY[i] - rest;
            if (d > lim) {
                colY[i] = rest + lim;
                if (colV[i] > 0f) colV[i] = 0f;
            } else if (d < -lim) {
                colY[i] = rest - lim;
                if (colV[i] < 0f) colV[i] = 0f;
            }
            if (colV[i] > 0.85f) colV[i] = 0.85f;
            else if (colV[i] < -0.85f) colV[i] = -0.85f;
        }
    }

    private float safeY(int i) {
        float s = colY[i];
        if (!good(s)) return y + depth;
        return s;
    }

    private void expire() {
        for (int i = 0; i < TRACK; i++) {
            if (slotBody[i] != null && simTime - slotTime[i] > 4f) slotBody[i] = null;
        }
    }

    private int slotOf(Body body) {
        int free = -1;
        int oldest = 0;
        float oldT = Float.MAX_VALUE;
        for (int i = 0; i < TRACK; i++) {
            if (slotBody[i] == body) {
                slotTime[i] = simTime;
                return i;
            }
            if (slotBody[i] == null) {
                if (free < 0) free = i;
            } else if (slotTime[i] < oldT) {
                oldT = slotTime[i];
                oldest = i;
            }
        }
        int s = free >= 0 ? free : oldest;
        slotBody[s] = body;
        slotTime[s] = simTime;
        slotSplash[s] = -1f;
        slotState[s] = 0;
        return s;
    }

    private void takeBody(Body body) {
        float bpx = body.getPosition().x;
        float bpy = body.getPosition().y;
        float ang = body.getAngle();
        if (!good(bpx) || !good(bpy) || !good(ang)) return;
        float cos = MathUtils.cos(ang);
        float sin = MathUtils.sin(ang);
        float mass = body.getMass();
        boolean solid = good(mass) && mass > 1e-6f;
        hasBounds = false;
        sumArea = 0f;
        sumSpin = 0f;
        Array<Fixture> list = body.getFixtureList();
        for (int i = 0, fn = list.size; i < fn; i++) {
            Fixture fix = list.get(i);
            if (fix == null || fix.isSensor()) continue;
            Shape shape = fix.getShape();
            if (shape == null) continue;
            if (shape.getType() == Shape.Type.Circle) {
                takeCircle(body, (CircleShape) shape, bpx, bpy, cos, sin, solid);
            } else if (shape.getType() == Shape.Type.Polygon) {
                takePolygon(body, (PolygonShape) shape, bpx, bpy, cos, sin, solid);
            }
        }
        if (solid && sumArea > 1e-5f) drag(body, mass);
        if (hasBounds) cross(body);
    }

    private void takeCircle(Body body, CircleShape circle, float bpx, float bpy, float cos, float sin, boolean solid) {
        float r = circle.getRadius();
        if (!good(r) || r < 1e-5f) return;
        if (r > 400f) r = 400f;
        Vector2 lp = circle.getPosition();
        float lx = lp.x;
        float ly = lp.y;
        if (!good(lx) || !good(ly)) return;
        float cx = bpx + lx * cos - ly * sin;
        float cy = bpy + lx * sin + ly * cos;
        if (!good(cx) || !good(cy)) return;
        include(cx - r, cy - r);
        include(cx + r, cy + r);
        if (!solid) return;
        if (cx + r < x || cx - r > x + w) return;
        float surf = surface(cx);
        // Часть круга между дном и поверхностью: сегмент минус сегмент.
        if (!(surf > y) || !fillBelow(cx, cy, r, surf)) return;
        float a1 = subArea;
        float y1 = subY;
        float a0 = 0f;
        float y0 = cy;
        if (fillBelow(cx, cy, r, y)) {
            a0 = subArea;
            y0 = subY;
        }
        float area = a1 - a0;
        if (!good(area) || area < 1e-5f) return;
        subArea = area;
        subX = cx;
        subY = a0 > 0f ? (y1 * a1 - y0 * a0) / area : y1;
        if (!good(subY)) subY = y1;
        addBuoyancy(body, r);
    }

    // Площадь и центроид части круга ниже горизонтали line.
    private boolean fillBelow(float cx, float cy, float r, float line) {
        if (cy - r >= line) return false;
        if (cy + r <= line) {
            subArea = 3.14159265f * r * r;
            subX = cx;
            subY = cy;
            return true;
        }
        float dNorm = (cy - line) / r;
        if (dNorm > 1f) dNorm = 1f;
        else if (dNorm < -1f) dNorm = -1f;
        float theta = 2f * (float) Math.acos(dNorm);
        if (!(theta > 0.02f)) return false;
        float s = (float) Math.sin(theta);
        float area = 0.5f * r * r * (theta - s);
        if (!good(area) || area < 1e-6f) return false;
        float sh = (float) Math.sin(theta * 0.5f);
        float denom = theta - s;
        float dist = 0f;
        if (denom > 1e-5f) dist = (4f * r * sh * sh * sh) / (3f * denom);
        if (!good(dist) || dist < 0f) dist = 0f;
        if (dist > r) dist = r;
        subArea = area;
        subX = cx;
        subY = cy - dist;
        return true;
    }

    private void takePolygon(Body body, PolygonShape poly, float bpx, float bpy, float cos, float sin, boolean solid) {
        int vc = poly.getVertexCount();
        if (vc < 3) return;
        if (vc > 8) vc = 8;
        float sx = 0f;
        float sy = 0f;
        for (int i = 0; i < vc; i++) {
            poly.getVertex(i, tmp);
            float lx = tmp.x;
            float ly = tmp.y;
            if (!good(lx) || !good(ly)) return;
            float wx = bpx + lx * cos - ly * sin;
            float wy = bpy + lx * sin + ly * cos;
            if (!good(wx) || !good(wy)) return;
            inX[i] = wx;
            inY[i] = wy;
            sx += wx;
            sy += wy;
            include(wx, wy);
        }
        if (!solid) return;
        float midX = sx / vc;
        float surf = surface(midX);
        if (!(surf > y)) return;
        float maxD = 0.0025f;
        float axv = sx / vc;
        float ayv = sy / vc;
        float pMin = inX[0];
        float pMax = inX[0];
        for (int i = 0; i < vc; i++) {
            if (inX[i] < pMin) pMin = inX[i];
            if (inX[i] > pMax) pMax = inX[i];
            float dx = inX[i] - axv;
            float dy = inY[i] - ayv;
            float d2 = dx * dx + dy * dy;
            if (d2 > maxD) maxD = d2;
        }
        if (pMax < x || pMin > x + w) return;
        float shapeR = (float) Math.sqrt(maxD);
        if (!good(shapeR) || shapeR < 0.05f) shapeR = 0.05f;
        // Сначала линия поверхности, затем дно бассейна.
        int m = clipHalf(vc, surf, true);
        copyOutToIn(m);
        m = clipHalf(m, y, false);
        if (centroid(outX, outY, m)) addBuoyancy(body, shapeR);
    }

    // Копия отсечённого многоугольника обратно во входные массивы.
    private void copyOutToIn(int m) {
        for (int i = 0; i < m; i++) {
            inX[i] = outX[i];
            inY[i] = outY[i];
        }
    }

    // Отсечение полуплоскостью. keepBelow: y <= line, иначе y >= line. Результат в outX/outY.
    private int clipHalf(int count, float line, boolean keepBelow) {
        int m = 0;
        for (int i = 0; i < count; i++) {
            int j = i + 1;
            if (j == count) j = 0;
            float px = inX[i];
            float py = inY[i];
            float qx = inX[j];
            float qy = inY[j];
            boolean pin = keepBelow ? py <= line : py >= line;
            boolean qin = keepBelow ? qy <= line : qy >= line;
            if (pin && qin) {
                m = pushOut(m, qx, qy);
            } else if (pin || qin) {
                float dy = qy - py;
                float ix = px;
                if (dy > 1e-8f || dy < -1e-8f) {
                    float t = (line - py) / dy;
                    if (t < 0f) t = 0f;
                    else if (t > 1f) t = 1f;
                    ix = px + t * (qx - px);
                }
                m = pushOut(m, ix, line);
                if (!pin && qin) m = pushOut(m, qx, qy);
            }
            if (m >= POLY) break;
        }
        return m;
    }

    private int pushOut(int m, float px, float py) {
        if (m >= POLY || !good(px) || !good(py)) return m;
        if (m > 0 && Math.abs(outX[m - 1] - px) < 1e-6f && Math.abs(outY[m - 1] - py) < 1e-6f) return m;
        outX[m] = px;
        outY[m] = py;
        return m + 1;
    }

    private boolean centroid(float[] xs, float[] ys, int m) {
        if (m < 3) return false;
        float ox = xs[0];
        float oy = ys[0];
        float a2 = 0f;
        float cx = 0f;
        float cy = 0f;
        for (int i = 0; i < m; i++) {
            int j = i + 1;
            if (j == m) j = 0;
            float xi = xs[i] - ox;
            float yi = ys[i] - oy;
            float xj = xs[j] - ox;
            float yj = ys[j] - oy;
            float cr = xi * yj - xj * yi;
            a2 += cr;
            cx += (xi + xj) * cr;
            cy += (yi + yj) * cr;
        }
        float signed = a2 * 0.5f;
        if (!good(signed) || (signed > -1e-6f && signed < 1e-6f)) return false;
        subX = cx / (6f * signed) + ox;
        subY = cy / (6f * signed) + oy;
        subArea = signed < 0f ? -signed : signed;
        return good(subX) && good(subY) && good(subArea);
    }

    private void addBuoyancy(Body body, float shapeR) {
        if (!(subArea > 1e-5f) || !good(subX) || !good(subY)) return;
        if (subArea > 100000f) subArea = 100000f;
        float fx = -density * subArea * gravX;
        float fy = -density * subArea * gravY;
        if (!good(fx) || !good(fy)) return;
        if (fx > 1e7f) fx = 1e7f;
        else if (fx < -1e7f) fx = -1e7f;
        if (fy > 1e7f) fy = 1e7f;
        else if (fy < -1e7f) fy = -1e7f;
        body.applyForce(fx, fy, subX, subY, true);
        sumArea += subArea;
        float r = shapeR;
        if (!good(r) || r < 0.05f) r = 0.05f;
        if (r > 200f) r = 200f;
        sumSpin += subArea * r * r;
    }

    // Сопротивление не меняет знак скорости и вращения за шаг 1/60.
    private void drag(Body body, float mass) {
        float vx = body.getLinearVelocity().x;
        float vy = body.getLinearVelocity().y;
        if (!good(vx)) vx = 0f;
        if (!good(vy)) vy = 0f;
        float dx = -linDrag * sumArea * vx;
        float dy = -linDrag * sumArea * vy;
        float limX = 0.9f * mass * Math.abs(vx) / STEP;
        float limY = 0.9f * mass * Math.abs(vy) / STEP;
        if (!good(limX) || limX < 0f) limX = 0f;
        if (!good(limY) || limY < 0f) limY = 0f;
        if (dx > limX) dx = limX;
        else if (dx < -limX) dx = -limX;
        if (dy > limY) dy = limY;
        else if (dy < -limY) dy = -limY;
        if (dx > 1e7f) dx = 1e7f;
        else if (dx < -1e7f) dx = -1e7f;
        if (dy > 1e7f) dy = 1e7f;
        else if (dy < -1e7f) dy = -1e7f;
        Vector2 wc = body.getWorldCenter();
        float wx = wc.x;
        float wy = wc.y;
        if (good(wx) && good(wy) && (dx != 0f || dy != 0f)) body.applyForce(dx, dy, wx, wy, true);

        float inertia = body.getInertia();
        if (!good(inertia) || inertia < 1e-8f || !(sumSpin > 0f)) return;
        float om = body.getAngularVelocity();
        if (!good(om) || om == 0f) return;
        float tq = -angDrag * sumSpin * om;
        float limT = 0.9f * inertia * Math.abs(om) / STEP;
        if (!good(limT) || limT < 0f) limT = 0f;
        if (tq > limT) tq = limT;
        else if (tq < -limT) tq = -limT;
        if (tq > 1e7f) tq = 1e7f;
        else if (tq < -1e7f) tq = -1e7f;
        if (good(tq) && tq != 0f) body.applyTorque(tq, true);
    }

    private void cross(Body body) {
        float mid = (minX + maxX) * 0.5f;
        if (mid < x) mid = x;
        else if (mid > x + w) mid = x + w;
        float surf = surface(mid);
        boolean horiz = maxX > x && minX < x + w;
        boolean inWater = horiz && minY < surf && maxY > y;
        int s = slotOf(body);
        if (slotState[s] == 0) {
            slotState[s] = inWater ? (byte) 2 : (byte) 1;
            return;
        }
        boolean was = slotState[s] == 2;
        slotState[s] = inWater ? (byte) 2 : (byte) 1;
        if (inWater == was) return;
        float vx = body.getLinearVelocity().x;
        float vy = body.getLinearVelocity().y;
        if (!good(vx)) vx = 0f;
        if (!good(vy)) vy = 0f;
        float cvx = vx;
        float cvy = vy;
        if (cvx > 400f) cvx = 400f;
        else if (cvx < -400f) cvx = -400f;
        if (cvy > 400f) cvy = 400f;
        else if (cvy < -400f) cvy = -400f;
        float spd = (float) Math.sqrt(cvx * cvx + cvy * cvy);
        if (!good(spd)) spd = 0f;
        float waveV = vy;
        if (waveV > 80f) waveV = 80f;
        else if (waveV < -80f) waveV = -80f;
        // Вход в воду продавливает поверхность даже при косом ударе.
        if (inWater && waveV > -spd * 0.35f) {
            waveV = -spd * 0.35f;
            if (waveV < -80f) waveV = -80f;
        }
        float bw = maxX - minX;
        if (!(bw > spacing)) bw = spacing;
        hit(mid, waveV, bw);
        if (spd > 1.5f && simTime - slotSplash[s] >= 0.2f && onSplash != null) {
            float power = spd * 0.08f;
            if (power > 1f) power = 1f;
            if (power < 0f) power = 0f;
            slotSplash[s] = simTime;
            onSplash.at(mid, surf, power);
        }
    }

    private void include(float px, float py) {
        if (!good(px) || !good(py)) return;
        if (!hasBounds) {
            minX = maxX = px;
            minY = maxY = py;
            hasBounds = true;
            return;
        }
        if (px < minX) minX = px;
        else if (px > maxX) maxX = px;
        if (py < minY) minY = py;
        else if (py > maxY) maxY = py;
    }

    private void drawBody(Camera camera) {
        beginStrip(camera);
        for (int i = 0; i < n; i++) {
            float px = colX[i];
            float top = colY[i];
            if (!good(top) || top < y) top = y;
            strip(camera, botR, botG, botB, botA, px, y);
            strip(camera, topR, topG, topB, topA, px, top);
        }
        endBatch();
    }

    private void drawGlow(Camera camera) {
        beginStrip(camera);
        for (int i = 0; i < n; i++) {
            float px = colX[i];
            float sy = colY[i];
            if (!good(sy)) sy = y + depth;
            float gy = sy - 0.42f;
            if (gy < y) gy = y;
            if (sy < y) sy = y;
            strip(camera, glowR, glowG, glowB, glowA, px, sy);
            strip(camera, glowR, glowG, glowB, 0f, px, gy);
        }
        endBatch();
    }

    private void drawLine(Camera camera) {
        beginStrip(camera);
        float half = 0.025f;
        for (int i = 0; i < n; i++) {
            int i0 = i - 1;
            int i1 = i + 1;
            if (i0 < 0) i0 = 0;
            if (i1 >= n) i1 = n - 1;
            float dx = colX[i1] - colX[i0];
            float dy = colY[i1] - colY[i0];
            float len = (float) Math.sqrt(dx * dx + dy * dy);
            float nx;
            float ny;
            if (len < 1e-5f) {
                nx = 0f;
                ny = 1f;
            } else {
                nx = -dy / len;
                ny = dx / len;
                if (ny < 0f) {
                    nx = -nx;
                    ny = -ny;
                }
            }
            float px = colX[i];
            float py = colY[i];
            if (!good(py)) py = y + depth;
            strip(camera, lineR, lineG, lineB, lineA, px - nx * half, py - ny * half);
            strip(camera, lineR, lineG, lineB, lineA, px + nx * half, py + ny * half);
        }
        endBatch();
    }

    private void drawGlints(Camera camera) {
        for (int k = 0; k < 4; k++) {
            float u = 0.14f + k * 0.22f + 0.04f * MathUtils.sin(glint * 0.7f + k * 1.7f);
            if (u < 0.05f) u = 0.05f;
            if (u > 0.95f) u = 0.95f;
            float hx = x + u * w;
            float surf = surface(hx);
            float hy = surf - 0.1f;
            if (hy < y + 0.03f) continue;
            float rx = 0.32f + k * 0.04f;
            float ry = 0.065f;
            int seg = 6;
            float stepA = TWO_PI / seg;
            for (int s = 0; s < seg; s++) {
                float a1 = s * stepA;
                float a2 = a1 + stepA;
                triFade(camera, hiR, hiG, hiB, hiA, hx, hy,
                        hx + MathUtils.cos(a1) * rx, hy + MathUtils.sin(a1) * ry,
                        hx + MathUtils.cos(a2) * rx, hy + MathUtils.sin(a2) * ry);
            }
        }
        endBatch();
    }

    private void beginStrip(Camera camera) {
        endBatch();
        beginRaw(camera, GL20.GL_TRIANGLE_STRIP);
        stripCount = 0;
    }

    private void beginRaw(Camera camera, int prim) {
        renderer.begin(camera.combined, prim);
        batch = true;
        curPrim = prim;
    }

    private void endBatch() {
        if (!batch || renderer == null) return;
        renderer.end();
        batch = false;
    }

    private void strip(Camera camera, float r, float g, float b, float a, float px, float py) {
        if (renderer.getNumVertices() >= renderer.getMaxVertices() - 4) {
            renderer.end();
            renderer.begin(camera.combined, GL20.GL_TRIANGLE_STRIP);
            batch = true;
            curPrim = GL20.GL_TRIANGLE_STRIP;
            if (stripCount >= 2) {
                renderer.color(ar, ag, ab, aa);
                renderer.vertex(ax, ay, 0f);
                renderer.color(br, bg, bb, ba);
                renderer.vertex(bx, by, 0f);
            }
        }
        renderer.color(r, g, b, a);
        renderer.vertex(px, py, 0f);
        ax = bx;
        ay = by;
        ar = br;
        ag = bg;
        ab = bb;
        aa = ba;
        bx = px;
        by = py;
        br = r;
        bg = g;
        bb = b;
        ba = a;
        stripCount++;
    }

    private void triFade(Camera camera, float r, float g, float b, float a, float x0, float y0, float x1, float y1, float x2, float y2) {
        if (!batch || curPrim != GL20.GL_TRIANGLES || renderer.getNumVertices() + 3 >= renderer.getMaxVertices() - 2) {
            endBatch();
            beginRaw(camera, GL20.GL_TRIANGLES);
        }
        renderer.color(r, g, b, a);
        renderer.vertex(x0, y0, 0f);
        renderer.color(r, g, b, 0f);
        renderer.vertex(x1, y1, 0f);
        renderer.color(r, g, b, 0f);
        renderer.vertex(x2, y2, 0f);
    }

    private static boolean good(float v) {
        return v == v && v != Float.POSITIVE_INFINITY && v != Float.NEGATIVE_INFINITY;
    }

    private static float san(float v, float fb, float lo, float hi) {
        if (!good(v)) v = fb;
        if (v < lo) return lo;
        if (v > hi) return hi;
        return v;
    }
}
";
        public const string Liquid = @"import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.graphics.Camera;
import com.badlogic.gdx.graphics.GL20;
import com.badlogic.gdx.graphics.Mesh;
import com.badlogic.gdx.graphics.Pixmap;
import com.badlogic.gdx.graphics.VertexAttribute;
import com.badlogic.gdx.graphics.glutils.FrameBuffer;
import com.badlogic.gdx.graphics.glutils.ImmediateModeRenderer20;
import com.badlogic.gdx.graphics.glutils.ShaderProgram;
import com.badlogic.gdx.math.MathUtils;

// Жидкость из капель: двойная плотность Клаве, соседи через сетку.
public class Liquid {
    public static final String WATER = ""water"", LAVA = ""lava"", ACID = ""acid"", HONEY = ""honey"", OIL = ""oil"", BLOOD = ""blood"";
    public float gravityX = 0f, gravityY = -10f;

    private static final int MAX_CAP = 1200;
    private static final int MAX_WALL = 256;
    private static final int MAX_LINE = 256;
    private static final int MAX_TAP = 8;
    private static final int MAX_BALL = 16;
    private static final int BUCKETS = 2048;
    private static final int MAX_NEIGH = 40;
    private static final int SPRING_N = 5;
    private static final int SEGS = 10;
    private static final int VERT_MAX = 20000;
    private static final float STEP = 1f / 60f;
    private static final float MAX_SPEED = 20f;
    private static final float REST = 1.12f;
    private static final float STIFF = 0.48f;
    private static final float STIFF_N = 0.78f;
    private static final int RELAX = 3;

    private static final int KW = 0, KL = 1, KA = 2, KH = 3, KO = 4, KB = 5;

    private final int cap;
    private final float radius, spacing, kernel, invKernel, kernel2, minDist;
    private int count, wallN, lineN, nextAge = 1, stampId = 1, vcount;
    private float accum;
    private boolean boundsOn;
    private float boundL, boundB, boundR, boundT;

    private final float[] px, py, vx, vy, prevX, prevY;
    private final float[] press, pressN, offX, offY, neighD2;
    private final int[] kind, age, neighOf, neighN, cellX, cellY, chain;
    private final byte[] alive, surf;

    private final int[] head = new int[BUCKETS];
    private final int[] stamp = new int[BUCKETS];

    private final float[] wx = new float[MAX_WALL], wy = new float[MAX_WALL], ww = new float[MAX_WALL], wh = new float[MAX_WALL];
    private final float[] lx0 = new float[MAX_LINE], ly0 = new float[MAX_LINE], lx1 = new float[MAX_LINE], ly1 = new float[MAX_LINE];
    private final float[] lnx = new float[MAX_LINE], lny = new float[MAX_LINE], ltx = new float[MAX_LINE], lty = new float[MAX_LINE], llen = new float[MAX_LINE];

    private final float[] tapX = new float[MAX_TAP], tapY = new float[MAX_TAP], tapVx = new float[MAX_TAP], tapVy = new float[MAX_TAP];
    private final float[] tapRate = new float[MAX_TAP], tapAcc = new float[MAX_TAP];
    private final int[] tapKind = new int[MAX_TAP];
    private final byte[] tapOn = new byte[MAX_TAP];

    private final float[] ballX = new float[MAX_BALL], ballY = new float[MAX_BALL], ballR = new float[MAX_BALL];
    private final byte[] ballOn = new byte[MAX_BALL];

    private final int[] springJ;
    private final float[] springL;

    private final float[] kSig = new float[6], kBeta = new float[6], kCoh = new float[6], kDamp = new float[6];
    private final float[] kCr = new float[6], kCg = new float[6], kCb = new float[6];
    private final float[] kSk = new float[6], kSy = new float[6];
    private final byte[] kVisc = new byte[6];

    private final float[] fanC = new float[SEGS], fanS = new float[SEGS];
    private final int[] order;

    private ImmediateModeRenderer20 renderer;
    private Camera drawCam;
    private float hitT, hitNx, hitNy;

    /** Создаёт жидкость: не больше max капель заданного радиуса. */
    public Liquid(int max, float radius) {
        if (max < 1) max = 1;
        if (max > MAX_CAP) max = MAX_CAP;
        if (!(radius > 0.0001f && radius < 10f)) radius = 0.12f;
        this.cap = max;
        this.radius = radius;
        this.spacing = radius * 2f;
        this.kernel = radius * 4f;
        this.invKernel = 1f / kernel;
        this.kernel2 = kernel * kernel;
        this.minDist = spacing * 0.78f;

        px = new float[cap];
        py = new float[cap];
        vx = new float[cap];
        vy = new float[cap];
        prevX = new float[cap];
        prevY = new float[cap];
        press = new float[cap];
        pressN = new float[cap];
        offX = new float[cap];
        offY = new float[cap];
        kind = new int[cap];
        age = new int[cap];
        alive = new byte[cap];
        surf = new byte[cap];
        cellX = new int[cap];
        cellY = new int[cap];
        chain = new int[cap];
        neighN = new int[cap];
        neighOf = new int[cap * MAX_NEIGH];
        neighD2 = new float[cap * MAX_NEIGH];
        springJ = new int[cap * SPRING_N];
        springL = new float[cap * SPRING_N];
        order = new int[cap];
        for (int i = 0; i < springJ.length; i++) springJ[i] = -1;
        for (int i = 0; i < chain.length; i++) chain[i] = -1;

        // вода, лава, кислота, мёд, масло, кровь — вязкость, сцепление, тягучесть
        float[] sig = {0.08f, 0.55f, 0.06f, 0.88f, 0.34f, 0.26f};
        float[] bet = {0.02f, 0.14f, 0.02f, 0.22f, 0.08f, 0.06f};
        float[] coh = {0.05f, 0.30f, 0.04f, 0.62f, 0.10f, 0.13f};
        float[] damp = {0.18f, 1.15f, 0.14f, 2.4f, 0.75f, 0.48f};
        float[] cr = {0.16f, 1.00f, 0.42f, 0.96f, 0.16f, 0.62f};
        float[] cg = {0.46f, 0.36f, 0.95f, 0.64f, 0.18f, 0.03f};
        float[] cb = {0.98f, 0.02f, 0.16f, 0.08f, 0.26f, 0.05f};
        float[] sk = {0f, 0.18f, 0f, 0.34f, 0f, 0f};
        float[] sy = {0f, 0.58f, 0f, 0.20f, 0f, 0f};
        byte[] vis = {0, 1, 0, 1, 0, 0};
        for (int i = 0; i < 6; i++) {
            kSig[i] = sig[i];
            kBeta[i] = bet[i];
            kCoh[i] = coh[i];
            kDamp[i] = damp[i];
            kCr[i] = cr[i];
            kCg[i] = cg[i];
            kCb[i] = cb[i];
            kSk[i] = sk[i];
            kSy[i] = sy[i];
            kVisc[i] = vis[i];
        }
        for (int i = 0; i < SEGS; i++) {
            float a = (float) (Math.PI * 2.0 * i / SEGS);
            fanC[i] = (float) Math.cos(a);
            fanS[i] = (float) Math.sin(a);
        }
    }

    /** Создаёт отрисовщик, когда уже есть графический контекст. */
    public void create() {
        if (renderer != null) renderer.dispose();
        renderer = new ImmediateModeRenderer20(VERT_MAX, false, true, 0);
    }

    /** Добавляет одну каплю и возвращает её номер; если места нет — забывает самую старую. */
    public int add(float x, float y, float vx0, float vy0, String kindName) {
        if (!fine(x) || !fine(y) || !fine(vx0) || !fine(vy0)) return -1;
        if (count >= cap) {
            int old = oldest();
            if (old >= 0) kill(old);
        }
        return spawn(x, y, vx0, vy0, kindId(kindName));
    }

    /** Заполняет прямоугольник каплями без наложений. */
    public void fill(float x, float y, float w, float h, String kindName) {
        if (!fine(x) || !fine(y) || !fine(w) || !fine(h)) return;
        if (w < 0f) { x += w; w = -w; }
        if (h < 0f) { y += h; h = -h; }
        int kid = kindId(kindName);
        float step = spacing;
        if (!(step > 1e-5f) || w <= 0f || h <= 0f) return;
        float x0 = x + radius, y0 = y + radius, x1 = x + w - radius, y1 = y + h - radius;
        if (x0 > x1 || y0 > y1) {
            if (count >= cap) {
                int old = oldest();
                if (old >= 0) kill(old);
            }
            spawn(x + w * 0.5f, y + h * 0.5f, 0f, 0f, kid);
            return;
        }
        int guard = cap * 2;
        for (float yy = y0; yy <= y1 + 1e-4f; yy += step) {
            for (float xx = x0; xx <= x1 + 1e-4f; xx += step) {
                if (count >= cap) {
                    int old = oldest();
                    if (old >= 0) kill(old);
                }
                spawn(xx, yy, 0f, 0f, kid);
                if (--guard <= 0) return;
            }
        }
    }

    /** Открывает кран (до восьми) и возвращает его номер. */
    public int tap(float x, float y, float vx0, float vy0, float perSecond, String kindName) {
        if (!fine(x) || !fine(y) || !fine(vx0) || !fine(vy0)) return -1;
        if (!fine(perSecond) || perSecond < 0f) perSecond = 0f;
        if (perSecond > 200f) perSecond = 200f;
        int slot = -1;
        for (int i = 0; i < MAX_TAP; i++) if (tapOn[i] == 0) { slot = i; break; }
        if (slot < 0) return -1;
        tapX[slot] = x;
        tapY[slot] = y;
        tapVx[slot] = vx0;
        tapVy[slot] = vy0;
        tapRate[slot] = perSecond;
        tapAcc[slot] = 0f;
        tapKind[slot] = kindId(kindName);
        tapOn[slot] = 1;
        return slot;
    }

    /** Закрывает кран. */
    public void close(int tap) {
        if (tap < 0 || tap >= MAX_TAP) return;
        tapOn[tap] = 0;
        tapAcc[tap] = 0f;
    }

    /** Добавляет неподвижный прямоугольник-стену. */
    public void wall(float x, float y, float w, float h) {
        if (wallN >= MAX_WALL) return;
        if (!fine(x) || !fine(y) || !fine(w) || !fine(h)) return;
        if (w < 0f) { x += w; w = -w; }
        if (h < 0f) { y += h; h = -h; }
        wx[wallN] = x;
        wy[wallN] = y;
        ww[wallN] = w;
        wh[wallN] = h;
        wallN++;
    }

    /** Добавляет тонкую стенку под любым углом. */
    public void line(float x1, float y1, float x2, float y2) {
        if (lineN >= MAX_LINE) return;
        if (!fine(x1) || !fine(y1) || !fine(x2) || !fine(y2)) return;
        float dx = x2 - x1, dy = y2 - y1;
        float len = (float) Math.sqrt(dx * dx + dy * dy);
        if (len < 1e-5f) return;
        float inv = 1f / len;
        lx0[lineN] = x1;
        ly0[lineN] = y1;
        lx1[lineN] = x2;
        ly1[lineN] = y2;
        ltx[lineN] = dx * inv;
        lty[lineN] = dy * inv;
        lnx[lineN] = -lty[lineN];
        lny[lineN] = ltx[lineN];
        llen[lineN] = len;
        lineN++;
    }

    /** Убирает все стены и линии. */
    public void clearWalls() {
        wallN = 0;
        lineN = 0;
    }

    /** Ставит движущийся круг, который раздвигает капли; r<=0 убирает его. */
    public void ball(int index, float x, float y, float r) {
        if (index < 0 || index >= MAX_BALL) return;
        if (!fine(x) || !fine(y) || !fine(r) || r <= 0f) {
            ballOn[index] = 0;
            return;
        }
        ballX[index] = x;
        ballY[index] = y;
        ballR[index] = r;
        ballOn[index] = 1;
    }

    /** Задаёт границы, за которыми капли исчезают. */
    public void bounds(float left, float bottom, float right, float top) {
        if (!fine(left) || !fine(bottom) || !fine(right) || !fine(top)) return;
        if (left > right) { float t = left; left = right; right = t; }
        if (bottom > top) { float t = bottom; bottom = top; top = t; }
        boundL = left;
        boundB = bottom;
        boundR = right;
        boundT = top;
        boundsOn = true;
    }

    /** Доля прямоугольника, занятая жидкостью, от 0 до 1. */
    public float amount(float x, float y, float w, float h) {
        if (!fine(x) || !fine(y) || !fine(w) || !fine(h)) return 0f;
        if (w < 0f) { x += w; w = -w; }
        if (h < 0f) { y += h; h = -h; }
        if (w < 1e-6f || h < 1e-6f || count == 0) return 0f;
        buildGrid();
        float reach = radius * 2.2f;
        float reach2 = reach * reach;
        int nx = (int) (w / spacing);
        int ny = (int) (h / spacing);
        if (nx < 1) nx = 1;
        if (ny < 1) ny = 1;
        if (nx > 40) nx = 40;
        if (ny > 40) ny = 40;
        float sx = w / nx, sy = h / ny;
        int hit = 0;
        int total = nx * ny;
        for (int iy = 0; iy < ny; iy++) {
            float qy = y + (iy + 0.5f) * sy;
            for (int ix = 0; ix < nx; ix++) {
                if (covered(x + (ix + 0.5f) * sx, qy, reach2)) hit++;
            }
        }
        float a = (float) hit / (float) total;
        if (a < 0f) return 0f;
        if (a > 1f) return 1f;
        return a;
    }

    /** Сколько капель касается круга. */
    public int touching(float x, float y, float r) {
        if (!fine(x) || !fine(y) || !fine(r)) return 0;
        if (r < 0f) r = 0f;
        float lim = r + radius;
        float lim2 = lim * lim;
        int n = 0;
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            float dx = px[i] - x, dy = py[i] - y;
            if (dx * dx + dy * dy <= lim2) n++;
        }
        return n;
    }

    /** Сколько капель сейчас живо. */
    public int alive() {
        return count;
    }

    /** Удаляет все капли. */
    public void clear() {
        for (int i = 0; i < cap; i++) {
            alive[i] = 0;
            surf[i] = 0;
            int b = i * SPRING_N;
            for (int s = 0; s < SPRING_N; s++) springJ[b + s] = -1;
        }
        count = 0;
        accum = 0f;
    }

    /** Сдвигает жидкость на dt секунд. */
    public void step(float dt) {
        if (!(dt > 0f) || dt != dt) return;
        if (dt > 0.05f) dt = 0.05f;
        accum += dt;
        int guard = 0;
        while (accum >= STEP && guard < 4) {
            accum -= STEP;
            substep(STEP);
            guard++;
        }
        if (accum > STEP) accum = 0f;
    }

    // Капли рисуются пятнами в отдельную картинку, а шейдер сливает близкие пятна в сплошную жидкость.
    private static final String VERT = ""attribute vec2 a_position; varying vec2 v_uv; void main(){ v_uv = a_position * 0.5 + 0.5; gl_Position = vec4(a_position, 0.0, 1.0); }"";
    private static final String FRAG = ""#ifdef GL_ES\nprecision mediump float;\n#endif\nvarying vec2 v_uv; uniform sampler2D u_tex; uniform vec2 u_px;\n""
        + ""void main(){ vec4 c = texture2D(u_tex, v_uv); float a = smoothstep(0.50, 0.60, c.a); if (a < 0.01) discard; vec3 col = c.rgb / max(c.a, 0.01);""
        + "" float up = texture2D(u_tex, v_uv + vec2(0.0, u_px.y * 5.0)).a, side = texture2D(u_tex, v_uv + vec2(u_px.x * 4.0, u_px.y * 2.0)).a;""
        + "" float edge = clamp((c.a - min(up, side)) * 1.6, 0.0, 1.0) * (1.0 - smoothstep(0.75, 1.0, c.a) * 0.6);""
        + "" col = col * (0.78 + 0.22 * smoothstep(1.0, 0.6, c.a)) + edge * 0.45; gl_FragColor = vec4(col, a * 0.94); }"";
    private FrameBuffer pic;
    private ShaderProgram blend;
    private Mesh quad;
    private boolean plain; // видеокарта не справилась: рисуем просто каплями
    private final java.nio.IntBuffer box = com.badlogic.gdx.utils.BufferUtils.newIntBuffer(16);

    /** Рисует жидкость сплошной, с бликом по краю. */
    public void draw(Camera camera) {
        if (renderer == null || camera == null || count == 0) return;
        if (!plain) try { drawSmooth(camera); return; } catch (RuntimeException e) { plain = true; }
        drawDrops(camera);
    }

    private void drawSmooth(Camera camera) {
        GL20 gl = Gdx.gl;
        box.clear();
        gl.glGetIntegerv(GL20.GL_VIEWPORT, box);
        int vx0 = box.get(0), vy0 = box.get(1), vw = box.get(2), vh = box.get(3);
        box.clear();
        gl.glGetIntegerv(GL20.GL_FRAMEBUFFER_BINDING, box);
        int was = box.get(0), w = Math.max(16, vw / 2), h = Math.max(16, vh / 2);
        if (pic == null || pic.getWidth() != w || pic.getHeight() != h) {
            if (pic != null) pic.dispose();
            pic = null;
            pic = new FrameBuffer(Pixmap.Format.RGBA8888, w, h, false);
        }
        if (blend == null) {
            boolean strict = ShaderProgram.pedantic;
            ShaderProgram.pedantic = false;
            blend = new ShaderProgram(VERT, FRAG);
            ShaderProgram.pedantic = strict;
            if (!blend.isCompiled()) throw new IllegalStateException(blend.getLog());
            quad = new Mesh(true, 4, 0, new VertexAttribute(com.badlogic.gdx.graphics.VertexAttributes.Usage.Position, 2, ""a_position""));
            quad.setVertices(new float[]{-1, -1, 1, -1, -1, 1, 1, 1});
        }
        boolean cull = gl.glIsEnabled(GL20.GL_CULL_FACE), depth = gl.glIsEnabled(GL20.GL_DEPTH_TEST);
        if (cull) gl.glDisable(GL20.GL_CULL_FACE);
        if (depth) gl.glDisable(GL20.GL_DEPTH_TEST);
        try {
            pic.begin();
            gl.glClearColor(0, 0, 0, 0);
            gl.glClear(GL20.GL_COLOR_BUFFER_BIT);
            gl.glEnable(GL20.GL_BLEND);
            gl.glBlendFuncSeparate(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA, GL20.GL_ONE, GL20.GL_ONE_MINUS_SRC_ALPHA);
            drawCam = camera;
            vcount = 0;
            renderer.begin(camera.combined, GL20.GL_TRIANGLES);
            float r = radius * 2.7f;
            for (int i = 0; i < cap; i++) {
                if (alive[i] == 0) continue;
                int k = kind[i];
                fan(px[i], py[i], r, kCr[k], kCg[k], kCb[k], kCr[k], kCg[k], kCb[k], 0.92f, 0f, false);
            }
            renderer.end();
            pic.end(vx0, vy0, vw, vh);
            gl.glBindFramebuffer(GL20.GL_FRAMEBUFFER, was);
            gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
            pic.getColorBufferTexture().bind(0);
            blend.bind();
            blend.setUniformi(""u_tex"", 0);
            blend.setUniformf(""u_px"", 1f / w, 1f / h);
            quad.render(blend, GL20.GL_TRIANGLE_STRIP);
        } finally {
            gl.glBindFramebuffer(GL20.GL_FRAMEBUFFER, was);
            gl.glViewport(vx0, vy0, vw, vh);
            gl.glDisable(GL20.GL_BLEND);
            if (cull) gl.glEnable(GL20.GL_CULL_FACE);
            if (depth) gl.glEnable(GL20.GL_DEPTH_TEST);
        }
    }

    private void drawDrops(Camera camera) {
        GL20 gl = Gdx.gl;
        boolean cull = gl.glIsEnabled(GL20.GL_CULL_FACE);
        if (cull) gl.glDisable(GL20.GL_CULL_FACE);
        gl.glEnable(GL20.GL_BLEND);
        gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        gl.glDepthMask(false);
        drawCam = camera;
        int n = 0;
        boolean anyLava = false;
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            order[n++] = i;
            if (kind[i] == KL) anyLava = true;
        }
        sortY(n);
        vcount = 0;
        renderer.begin(camera.combined, GL20.GL_TRIANGLES);
        float vr = radius * 2.2f;
        for (int a = 0; a < n; a++) {
            int i = order[a];
            int k = kind[i];
            float r = kCr[k], g = kCg[k], b = kCb[k];
            float cr = r, cg = g, cb = b;
            if (k == KL) {
                cr = 1f;
                cg = 0.92f;
                cb = 0.45f;
            }
            fan(px[i], py[i], vr, cr, cg, cb, r, g, b, 1f, 0f, surf[i] != 0);
        }
        renderer.end();
        if (anyLava) {
            gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE);
            vcount = 0;
            renderer.begin(camera.combined, GL20.GL_TRIANGLES);
            float hr = radius * 3.35f;
            for (int a = 0; a < n; a++) {
                int i = order[a];
                if (kind[i] != KL) continue;
                fan(px[i], py[i], hr, 1f, 0.62f, 0.08f, 1f, 0.08f, 0f, 0.30f, 0f, false);
            }
            renderer.end();
        }
        gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        gl.glDisable(GL20.GL_BLEND);
        gl.glDepthMask(true);
        if (cull) gl.glEnable(GL20.GL_CULL_FACE);
    }

    /** Освобождает отрисовщик. */
    public void dispose() {
        if (pic != null) pic.dispose();
        if (blend != null) blend.dispose();
        if (quad != null) quad.dispose();
        pic = null;
        blend = null;
        quad = null;
        if (renderer != null) {
            renderer.dispose();
            renderer = null;
        }
    }

    private void substep(float dt) {
        emitTaps(dt);
        buildGrid();
        buildNeighbors();
        viscosity(dt);
        integrate(dt);
        for (int iter = 0; iter < RELAX; iter++) {
            buildGrid();
            buildNeighbors();
            densities();
            displace();
            pushAll();
        }
        buildGrid();
        buildNeighbors();
        springs();
        pushAll();
        float invDt = 1f / dt;
        float max2 = MAX_SPEED * MAX_SPEED;
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            float dx = px[i] - prevX[i];
            float dy = py[i] - prevY[i];
            if (dx != dx || dy != dy || px[i] != px[i] || py[i] != py[i]) {
                kill(i);
                continue;
            }
            vx[i] = dx * invDt;
            vy[i] = dy * invDt;
            float s2 = vx[i] * vx[i] + vy[i] * vy[i];
            if (s2 > max2) {
                float s = MAX_SPEED / (float) Math.sqrt(s2);
                vx[i] *= s;
                vy[i] *= s;
            } else if (s2 < 1e-8f) {
                vx[i] = 0f;
                vy[i] = 0f;
            } else if (s2 < 0.04f) {
                vx[i] *= 0.985f;
                vy[i] *= 0.985f;
            }
            if (boundsOn && (px[i] < boundL || px[i] > boundR || py[i] < boundB || py[i] > boundT)) kill(i);
        }
    }

    private void emitTaps(float dt) {
        for (int t = 0; t < MAX_TAP; t++) {
            if (tapOn[t] == 0 || tapRate[t] <= 0f) continue;
            tapAcc[t] += dt * tapRate[t];
            if (tapAcc[t] > 6f) tapAcc[t] = 6f;
            int spawned = 0;
            while (tapAcc[t] >= 1f && spawned < 8) {
                tapAcc[t] -= 1f;
                float back = spawned / tapRate[t];
                float jx = (MathUtils.random() - 0.5f) * radius * 0.35f;
                float jy = (MathUtils.random() - 0.5f) * radius * 0.35f;
                float x = tapX[t] - tapVx[t] * back + jx;
                float y = tapY[t] - tapVy[t] * back + jy;
                if (count >= cap) {
                    int old = oldest();
                    if (old >= 0) kill(old);
                }
                spawn(x, y, tapVx[t], tapVy[t], tapKind[t]);
                spawned++;
            }
        }
    }

    private void viscosity(float dt) {
        float scale = dt * 60f;
        if (scale > 1.5f) scale = 1.5f;
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            int n = neighN[i];
            int base = i * MAX_NEIGH;
            float si = kSig[kind[i]];
            float bi = kBeta[kind[i]];
            for (int a = 0; a < n; a++) {
                int j = neighOf[base + a];
                if (j <= i || alive[j] == 0) continue;
                float dx = px[j] - px[i];
                float dy = py[j] - py[i];
                float d2 = dx * dx + dy * dy;
                if (d2 < 1e-10f || d2 >= kernel2) continue;
                float dist = (float) Math.sqrt(d2);
                float inv = 1f / dist;
                float nx = dx * inv, ny = dy * inv;
                float q = dist * invKernel;
                if (q >= 1f) continue;
                float u = (vx[i] - vx[j]) * nx + (vy[i] - vy[j]) * ny;
                float w = (1f - q) * scale;
                float sig = 0.5f * (si + kSig[kind[j]]);
                float bet = 0.5f * (bi + kBeta[kind[j]]);
                if (u > 0f) {
                    float I = w * (sig * u + bet * u * u);
                    if (I > u) I = u;
                    float ix = nx * I * 0.5f, iy = ny * I * 0.5f;
                    vx[i] -= ix;
                    vy[i] -= iy;
                    vx[j] += ix;
                    vy[j] += iy;
                }
                float tx = -ny, ty = nx;
                float ut = (vx[i] - vx[j]) * tx + (vy[i] - vy[j]) * ty;
                float shear = w * sig * 0.65f;
                if (shear > 0.85f) shear = 0.85f;
                float J = ut * shear;
                float jx = tx * J * 0.5f, jy = ty * J * 0.5f;
                vx[i] -= jx;
                vy[i] -= jy;
                vx[j] += jx;
                vy[j] += jy;
            }
        }
    }

    private void integrate(float dt) {
        float gx = fine(gravityX) ? gravityX : 0f;
        float gy = fine(gravityY) ? gravityY : 0f;
        if (gx > 80f) gx = 80f;
        if (gx < -80f) gx = -80f;
        if (gy > 80f) gy = 80f;
        if (gy < -80f) gy = -80f;
        float max2 = MAX_SPEED * MAX_SPEED;
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            vx[i] += gx * dt;
            vy[i] += gy * dt;
            float damp = 1f - dt * kDamp[kind[i]];
            if (damp < 0f) damp = 0f;
            vx[i] *= damp;
            vy[i] *= damp;
            float s2 = vx[i] * vx[i] + vy[i] * vy[i];
            if (s2 > max2) {
                float s = MAX_SPEED / (float) Math.sqrt(s2);
                vx[i] *= s;
                vy[i] *= s;
            }
            if (vx[i] != vx[i] || vy[i] != vy[i]) {
                vx[i] = 0f;
                vy[i] = 0f;
            }
            prevX[i] = px[i];
            prevY[i] = py[i];
            px[i] += vx[i] * dt;
            py[i] += vy[i] * dt;
            sweep(i);
        }
    }

    private void densities() {
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) {
                press[i] = 0f;
                pressN[i] = 0f;
                continue;
            }
            int n = neighN[i];
            int base = i * MAX_NEIGH;
            float dens = 0f, near = 0f;
            int above = 0;
            for (int a = 0; a < n; a++) {
                int j = neighOf[base + a];
                if (alive[j] == 0) continue;
                float dx = px[j] - px[i];
                float dy = py[j] - py[i];
                float d2 = dx * dx + dy * dy;
                if (d2 >= kernel2) continue;
                float dist = d2 < 1e-10f ? 1e-4f : (float) Math.sqrt(d2);
                float q = dist * invKernel;
                if (q >= 1f) continue;
                float w = 1f - q;
                dens += w * w;
                near += w * w * w;
                if (dy > radius * 0.35f && dist < spacing * 1.25f) above++;
            }
            float diff = dens - REST;
            float lin = diff > 0f ? STIFF * diff : STIFF * kCoh[kind[i]] * diff;
            press[i] = lin;
            pressN[i] = STIFF_N * near;
            surf[i] = (byte) (above == 0 ? 1 : 0);
        }
    }

    private void displace() {
        for (int i = 0; i < cap; i++) {
            offX[i] = 0f;
            offY[i] = 0f;
        }
        float magLim = spacing * 0.28f;
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            int n = neighN[i];
            int base = i * MAX_NEIGH;
            for (int a = 0; a < n; a++) {
                int j = neighOf[base + a];
                if (j <= i || alive[j] == 0) continue;
                float dx = px[j] - px[i];
                float dy = py[j] - py[i];
                float d2 = dx * dx + dy * dy;
                float nx, ny, dist;
                if (d2 < 1e-8f) {
                    float ang = MathUtils.random() * 6.2831853f;
                    nx = MathUtils.cos(ang);
                    ny = MathUtils.sin(ang);
                    dist = 1e-3f;
                } else {
                    dist = (float) Math.sqrt(d2);
                    float inv = 1f / dist;
                    nx = dx * inv;
                    ny = dy * inv;
                }
                if (dist >= kernel) continue;
                float q = dist * invKernel;
                float w = 1f - q;
                float p = 0.5f * (press[i] + press[j]);
                float pn = 0.5f * (pressN[i] + pressN[j]);
                float mag = (p * w + pn * w * w) * kernel * 0.52f;
                if (dist < minDist) mag += (minDist - dist) * 0.6f;
                if (mag > magLim) mag = magLim;
                if (mag < -magLim) mag = -magLim;
                float hx = nx * mag * 0.5f;
                float hy = ny * mag * 0.5f;
                offX[i] -= hx;
                offY[i] -= hy;
                offX[j] += hx;
                offY[j] += hy;
            }
        }
        float maxD = spacing * 0.42f;
        float maxD2 = maxD * maxD;
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            float d2 = offX[i] * offX[i] + offY[i] * offY[i];
            if (d2 > maxD2) {
                float s = maxD / (float) Math.sqrt(d2);
                offX[i] *= s;
                offY[i] *= s;
            }
            px[i] += offX[i];
            py[i] += offY[i];
        }
    }

    private void springs() {
        float maxC = radius * 0.45f;
        float link = spacing * 1.45f;
        float link2 = link * link;
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            int kk = kind[i];
            if (kVisc[kk] == 0) continue;
            int sb = i * SPRING_N;
            for (int s = 0; s < SPRING_N; s++) {
                int j = springJ[sb + s];
                if (j < 0) continue;
                if (j >= cap || alive[j] == 0 || kind[j] != kk) {
                    springJ[sb + s] = -1;
                    continue;
                }
                float dx = px[j] - px[i];
                float dy = py[j] - py[i];
                float d2 = dx * dx + dy * dy;
                if (d2 < 1e-8f || d2 > kernel2) {
                    springJ[sb + s] = -1;
                    continue;
                }
                float dist = (float) Math.sqrt(d2);
                float rest = springL[sb + s];
                if (!(rest > 0f)) rest = dist;
                float err = dist - rest;
                float corr = err * kSk[kk];
                if (corr > maxC) corr = maxC;
                if (corr < -maxC) corr = -maxC;
                float inv = 1f / dist;
                float nx = dx * inv, ny = dy * inv;
                float hx = nx * corr * 0.5f, hy = ny * corr * 0.5f;
                px[i] += hx;
                py[i] += hy;
                px[j] -= hx;
                py[j] -= hy;
                float stretch = rest * 0.32f;
                if (stretch < radius * 0.2f) stretch = radius * 0.2f;
                if (err > stretch || err < -stretch) springL[sb + s] = rest + err * kSy[kk] * 0.08f;
                if (springL[sb + s] > kernel * 0.92f || springL[sb + s] < radius * 0.35f) springJ[sb + s] = -1;
            }
            int n = neighN[i];
            int nb = i * MAX_NEIGH;
            for (int a = 0; a < n; a++) {
                int j = neighOf[nb + a];
                if (j <= i || alive[j] == 0 || kind[j] != kk) continue;
                if (neighD2[nb + a] > link2) continue;
                int free = -1;
                boolean has = false;
                for (int s = 0; s < SPRING_N; s++) {
                    int to = springJ[sb + s];
                    if (to == j) { has = true; break; }
                    if (to < 0 && free < 0) free = s;
                }
                if (!has && free >= 0) {
                    springJ[sb + free] = j;
                    float d2 = neighD2[nb + a];
                    springL[sb + free] = d2 < 1e-8f ? spacing : (float) Math.sqrt(d2);
                }
            }
        }
    }

    private void sweep(int i) {
        float x0 = prevX[i];
        float y0 = prevY[i];
        float destX = px[i];
        float destY = py[i];
        float sx = x0, sy = y0;
        pushPoint(sx, sy);
        sx = hitNx;
        sy = hitNy;
        destX += sx - x0;
        destY += sy - y0;
        float x = sx, y = sy;
        for (int iter = 0; iter < 3; iter++) {
            float dx = destX - x;
            float dy = destY - y;
            if (dx * dx + dy * dy < 1e-12f) break;
            if (!earliest(x, y, dx, dy)) break;
            float t = hitT;
            if (t < 0f) t = 0f;
            if (t > 1f) break;
            float cx = x + dx * t;
            float cy = y + dy * t;
            float eps = radius * 0.001f;
            if (eps < 1e-5f) eps = 1e-5f;
            if (eps > 5e-4f) eps = 5e-4f;
            if (t > 0f) {
                cx += hitNx * eps;
                cy += hitNy * eps;
            }
            float rx = destX - (x + dx * t);
            float ry = destY - (y + dy * t);
            float vn = rx * hitNx + ry * hitNy;
            if (vn < 0f) {
                rx -= hitNx * vn;
                ry -= hitNy * vn;
            }
            x = cx;
            y = cy;
            destX = cx + rx;
            destY = cy + ry;
        }
        pushPoint(destX, destY);
        px[i] = hitNx;
        py[i] = hitNy;
    }

    private void pushAll() {
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            pushPoint(px[i], py[i]);
            px[i] = hitNx;
            py[i] = hitNy;
        }
    }

    // Выталкивает точку из стен и кругов. Результат кладёт в hitNx, hitNy — это x, y, не нормаль.
    private void pushPoint(float x, float y) {
        float eps = radius * 0.001f;
        if (eps < 1e-5f) eps = 1e-5f;
        if (eps > 5e-4f) eps = 5e-4f;
        for (int iter = 0; iter < 3; iter++) {
            boolean moved = false;
            for (int w = 0; w < wallN; w++) {
                float minX = wx[w] - radius, minY = wy[w] - radius;
                float maxX = wx[w] + ww[w] + radius, maxY = wy[w] + wh[w] + radius;
                if (x <= minX || x >= maxX || y <= minY || y >= maxY) continue;
                float dl = x - minX, dr = maxX - x, db = y - minY, du = maxY - y;
                float m = dl;
                float nx = -1f, ny = 0f;
                if (dr < m) { m = dr; nx = 1f; ny = 0f; }
                if (db < m) { m = db; nx = 0f; ny = -1f; }
                if (du < m) { m = du; nx = 0f; ny = 1f; }
                x += nx * (m + eps);
                y += ny * (m + eps);
                moved = true;
            }
            for (int s = 0; s < lineN; s++) {
                float along = (x - lx0[s]) * ltx[s] + (y - ly0[s]) * lty[s];
                if (along < 0f) along = 0f;
                else if (along > llen[s]) along = llen[s];
                float cx = lx0[s] + ltx[s] * along;
                float cy = ly0[s] + lty[s] * along;
                float dx = x - cx, dy = y - cy;
                float d2 = dx * dx + dy * dy;
                float rad = radius;
                if (d2 >= rad * rad) continue;
                float d = (float) Math.sqrt(d2);
                float nx, ny;
                if (d > 1e-6f) {
                    nx = dx / d;
                    ny = dy / d;
                } else {
                    nx = lnx[s];
                    ny = lny[s];
                }
                x = cx + nx * (rad + eps);
                y = cy + ny * (rad + eps);
                moved = true;
            }
            for (int b = 0; b < MAX_BALL; b++) {
                if (ballOn[b] == 0) continue;
                float dx = x - ballX[b], dy = y - ballY[b];
                float rad = radius + ballR[b];
                float d2 = dx * dx + dy * dy;
                if (d2 >= rad * rad) continue;
                float d = (float) Math.sqrt(d2);
                float nx, ny;
                if (d > 1e-6f) {
                    nx = dx / d;
                    ny = dy / d;
                } else {
                    nx = 0f;
                    ny = 1f;
                    d = 0f;
                }
                x = ballX[b] + nx * (rad + eps);
                y = ballY[b] + ny * (rad + eps);
                moved = true;
            }
            if (!moved) break;
        }
        hitNx = x;
        hitNy = y;
    }

    // Первое столкновение отрезка движения. Нормаль наружу в hitNx, hitNy.
    private boolean earliest(float x, float y, float dx, float dy) {
        float best = 2f;
        float bnx = 0f, bny = 0f;
        float minPx = x < x + dx ? x : x + dx;
        float maxPx = x > x + dx ? x : x + dx;
        float minPy = y < y + dy ? y : y + dy;
        float maxPy = y > y + dy ? y : y + dy;
        float margin = radius + 0.02f;
        for (int w = 0; w < wallN; w++) {
            float minX = wx[w] - radius, minY = wy[w] - radius;
            float maxX = wx[w] + ww[w] + radius, maxY = wy[w] + wh[w] + radius;
            if (maxPx < minX - margin || minPx > maxX + margin || maxPy < minY - margin || minPy > maxY + margin) continue;
            if (!slab(x, y, dx, dy, minX, minY, maxX, maxY)) continue;
            if (hitT < best) {
                best = hitT;
                bnx = hitNx;
                bny = hitNy;
            }
        }
        for (int s = 0; s < lineN; s++) {
            float minX = lx0[s] < lx1[s] ? lx0[s] : lx1[s];
            float maxX = lx0[s] > lx1[s] ? lx0[s] : lx1[s];
            float minY = ly0[s] < ly1[s] ? ly0[s] : ly1[s];
            float maxY = ly0[s] > ly1[s] ? ly0[s] : ly1[s];
            if (maxPx < minX - margin || minPx > maxX + margin || maxPy < minY - margin || minPy > maxY + margin) continue;
            if (!lineHit(x, y, dx, dy, s)) continue;
            if (hitT < best) {
                best = hitT;
                bnx = hitNx;
                bny = hitNy;
            }
        }
        for (int b = 0; b < MAX_BALL; b++) {
            if (ballOn[b] == 0) continue;
            float rad = radius + ballR[b];
            if (maxPx < ballX[b] - rad - margin || minPx > ballX[b] + rad + margin
                    || maxPy < ballY[b] - rad - margin || minPy > ballY[b] + rad + margin) continue;
            float t = rayCircle(x, y, dx, dy, ballX[b], ballY[b], rad);
            if (t < 0f || t >= best) continue;
            float hx = x + dx * t, hy = y + dy * t;
            float nx = hx - ballX[b], ny = hy - ballY[b];
            float nd = (float) Math.sqrt(nx * nx + ny * ny);
            if (nd < 1e-6f) { nx = 0f; ny = 1f; }
            else { nx /= nd; ny /= nd; }
            float vn = dx * nx + dy * ny;
            if (vn >= 0f) continue;
            best = t;
            bnx = nx;
            bny = ny;
        }
        if (best > 1f) return false;
        hitT = best;
        hitNx = bnx;
        hitNy = bny;
        return bnx != 0f || bny != 0f;
    }

    private boolean slab(float x, float y, float dx, float dy, float minX, float minY, float maxX, float maxY) {
        float tmin = 0f, tmax = 1f;
        float nx = 0f, ny = 0f;
        if (dx > -1e-10f && dx < 1e-10f) {
            if (x <= minX || x >= maxX) return false;
        } else {
            float inv = 1f / dx;
            float t1 = (minX - x) * inv;
            float t2 = (maxX - x) * inv;
            float sn = -1f;
            if (t1 > t2) {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
                sn = 1f;
            }
            if (t1 >= tmin) {
                tmin = t1;
                nx = sn;
                ny = 0f;
            }
            if (t2 < tmax) tmax = t2;
            if (tmin > tmax) return false;
        }
        if (dy > -1e-10f && dy < 1e-10f) {
            if (y <= minY || y >= maxY) return false;
        } else {
            float inv = 1f / dy;
            float t1 = (minY - y) * inv;
            float t2 = (maxY - y) * inv;
            float sn = -1f;
            if (t1 > t2) {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
                sn = 1f;
            }
            if (t1 >= tmin) {
                tmin = t1;
                nx = 0f;
                ny = sn;
            }
            if (t2 < tmax) tmax = t2;
            if (tmin > tmax) return false;
        }
        if (tmin < 0f || tmin > 1f || tmin > tmax) return false;
        if (nx == 0f && ny == 0f) return false;
        float vn = dx * nx + dy * ny;
        if (vn >= 0f) return false;
        hitT = tmin;
        hitNx = nx;
        hitNy = ny;
        return true;
    }

    private boolean lineHit(float x, float y, float dx, float dy, int s) {
        float ax = lx0[s], ay = ly0[s];
        float nx = lnx[s], ny = lny[s];
        float tx = ltx[s], ty = lty[s];
        float len = llen[s];
        float sd = (x - ax) * nx + (y - ay) * ny;
        float denom = dx * nx + dy * ny;
        float best = 2f;
        float bnx = 0f, bny = 0f;
        if (sd >= radius && denom < -1e-8f) {
            float t = (radius - sd) / denom;
            if (t >= 0f && t <= 1f) {
                float qx = x + dx * t, qy = y + dy * t;
                float along = (qx - ax) * tx + (qy - ay) * ty;
                if (along >= 0f && along <= len) {
                    best = t;
                    bnx = nx;
                    bny = ny;
                }
            }
        } else if (sd <= -radius && denom > 1e-8f) {
            float t = (-radius - sd) / denom;
            if (t >= 0f && t <= 1f) {
                float qx = x + dx * t, qy = y + dy * t;
                float along = (qx - ax) * tx + (qy - ay) * ty;
                if (along >= 0f && along <= len) {
                    best = t;
                    bnx = -nx;
                    bny = -ny;
                }
            }
        }
        float sd1 = sd + denom;
        if ((sd > 0f && sd1 < 0f) || (sd < 0f && sd1 > 0f)) {
            float den = sd - sd1;
            if (den > 1e-8f || den < -1e-8f) {
                float t = sd / den;
                if (t >= 0f && t <= 1f && t < best) {
                    float qx = x + dx * t, qy = y + dy * t;
                    float along = (qx - ax) * tx + (qy - ay) * ty;
                    if (along >= 0f && along <= len) {
                        best = t;
                        if (sd >= 0f) { bnx = nx; bny = ny; }
                        else { bnx = -nx; bny = -ny; }
                    }
                }
            }
        }
        float tA = rayCircle(x, y, dx, dy, ax, ay, radius);
        if (tA >= 0f && tA < best) {
            float hx = x + dx * tA, hy = y + dy * tA;
            float nnx = hx - ax, nny = hy - ay;
            float nd = (float) Math.sqrt(nnx * nnx + nny * nny);
            if (nd > 1e-6f) {
                nnx /= nd;
                nny /= nd;
                if (dx * nnx + dy * nny < 0f) {
                    best = tA;
                    bnx = nnx;
                    bny = nny;
                }
            }
        }
        float tB = rayCircle(x, y, dx, dy, lx1[s], ly1[s], radius);
        if (tB >= 0f && tB < best) {
            float hx = x + dx * tB, hy = y + dy * tB;
            float nnx = hx - lx1[s], nny = hy - ly1[s];
            float nd = (float) Math.sqrt(nnx * nnx + nny * nny);
            if (nd > 1e-6f) {
                nnx /= nd;
                nny /= nd;
                if (dx * nnx + dy * nny < 0f) {
                    best = tB;
                    bnx = nnx;
                    bny = nny;
                }
            }
        }
        if (best > 1f) return false;
        hitT = best;
        hitNx = bnx;
        hitNy = bny;
        return bnx != 0f || bny != 0f;
    }

    private float rayCircle(float ox, float oy, float dx, float dy, float cx, float cy, float rad) {
        float lx = ox - cx, ly = oy - cy;
        float a = dx * dx + dy * dy;
        if (a < 1e-12f) return -1f;
        float b = 2f * (lx * dx + ly * dy);
        float c = lx * lx + ly * ly - rad * rad;
        float disc = b * b - 4f * a * c;
        if (disc < 0f) return -1f;
        float s = (float) Math.sqrt(disc);
        float t = (-b - s) / (2f * a);
        if (t >= 0f && t <= 1f) return t;
        return -1f;
    }

    private void buildGrid() {
        stampId++;
        if (stampId == Integer.MAX_VALUE) {
            stampId = 1;
            for (int i = 0; i < BUCKETS; i++) stamp[i] = 0;
        }
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) continue;
            float fx = px[i] * invKernel;
            float fy = py[i] * invKernel;
            if (fx > 1000000f) fx = 1000000f;
            if (fx < -1000000f) fx = -1000000f;
            if (fy > 1000000f) fy = 1000000f;
            if (fy < -1000000f) fy = -1000000f;
            int cx = fastFloor(fx);
            int cy = fastFloor(fy);
            cellX[i] = cx;
            cellY[i] = cy;
            int b = hash(cx, cy);
            if (stamp[b] != stampId) {
                stamp[b] = stampId;
                head[b] = -1;
            }
            chain[i] = head[b];
            head[b] = i;
        }
    }

    private void buildNeighbors() {
        for (int i = 0; i < cap; i++) {
            if (alive[i] == 0) {
                neighN[i] = 0;
                continue;
            }
            int base = i * MAX_NEIGH;
            int n = 0;
            int cx = cellX[i], cy = cellY[i];
            for (int oy = -1; oy <= 1; oy++) {
                for (int ox = -1; ox <= 1; ox++) {
                    int bucket = hash(cx + ox, cy + oy);
                    if (stamp[bucket] != stampId) continue;
                    for (int j = head[bucket]; j >= 0; j = chain[j]) {
                        if (j == i || alive[j] == 0) continue;
                        if (cellX[j] != cx + ox || cellY[j] != cy + oy) continue;
                        float dx = px[j] - px[i];
                        float dy = py[j] - py[i];
                        float d2 = dx * dx + dy * dy;
                        if (d2 >= kernel2) continue;
                        if (n < MAX_NEIGH) {
                            neighOf[base + n] = j;
                            neighD2[base + n] = d2;
                            n++;
                        } else {
                            int far = 0;
                            float farD = neighD2[base];
                            for (int k = 1; k < MAX_NEIGH; k++) {
                                if (neighD2[base + k] > farD) {
                                    farD = neighD2[base + k];
                                    far = k;
                                }
                            }
                            if (d2 < farD) {
                                neighOf[base + far] = j;
                                neighD2[base + far] = d2;
                            }
                        }
                    }
                }
            }
            neighN[i] = n;
        }
    }

    private boolean covered(float x, float y, float r2) {
        float fx = x * invKernel;
        float fy = y * invKernel;
        if (fx > 1000000f) fx = 1000000f;
        if (fx < -1000000f) fx = -1000000f;
        if (fy > 1000000f) fy = 1000000f;
        if (fy < -1000000f) fy = -1000000f;
        int cx = fastFloor(fx);
        int cy = fastFloor(fy);
        for (int oy = -1; oy <= 1; oy++) {
            for (int ox = -1; ox <= 1; ox++) {
                int bucket = hash(cx + ox, cy + oy);
                if (stamp[bucket] != stampId) continue;
                for (int j = head[bucket]; j >= 0; j = chain[j]) {
                    if (alive[j] == 0) continue;
                    if (cellX[j] != cx + ox || cellY[j] != cy + oy) continue;
                    float dx = px[j] - x, dy = py[j] - y;
                    if (dx * dx + dy * dy <= r2) return true;
                }
            }
        }
        return false;
    }

    private int spawn(float x, float y, float vx0, float vy0, int kid) {
        int i = freeSlot();
        if (i < 0) return -1;
        float max2 = MAX_SPEED * MAX_SPEED;
        float s2 = vx0 * vx0 + vy0 * vy0;
        if (s2 > max2) {
            float s = MAX_SPEED / (float) Math.sqrt(s2);
            vx0 *= s;
            vy0 *= s;
        }
        px[i] = x;
        py[i] = y;
        vx[i] = vx0;
        vy[i] = vy0;
        prevX[i] = x;
        prevY[i] = y;
        kind[i] = kid;
        alive[i] = 1;
        surf[i] = 1;
        if (nextAge > 1500000000) renormAge();
        age[i] = nextAge++;
        count++;
        int b = i * SPRING_N;
        for (int s = 0; s < SPRING_N; s++) springJ[b + s] = -1;
        return i;
    }

    private void kill(int i) {
        if (i < 0 || i >= cap || alive[i] == 0) return;
        alive[i] = 0;
        surf[i] = 0;
        count--;
        if (count < 0) count = 0;
        int n = cap * SPRING_N;
        for (int s = 0; s < n; s++) if (springJ[s] == i) springJ[s] = -1;
    }

    private int freeSlot() {
        for (int i = 0; i < cap; i++) if (alive[i] == 0) return i;
        return -1;
    }

    private int oldest() {
        int best = -1;
        int bestAge = Integer.MAX_VALUE;
        for (int i = 0; i < cap; i++) {
            if (alive[i] != 0 && age[i] < bestAge) {
                bestAge = age[i];
                best = i;
            }
        }
        return best;
    }

    private void renormAge() {
        int min = Integer.MAX_VALUE;
        for (int i = 0; i < cap; i++) if (alive[i] != 0 && age[i] < min) min = age[i];
        if (min == Integer.MAX_VALUE || min <= 1) {
            nextAge = 1;
            return;
        }
        int shift = min - 1;
        for (int i = 0; i < cap; i++) if (alive[i] != 0) age[i] -= shift;
        nextAge -= shift;
        if (nextAge < 1) nextAge = 1;
    }

    private void fan(float cx, float cy, float rad, float r, float g, float b,
                     float rr, float rg, float rb, float a0, float a1, boolean shine) {
        if (vcount + SEGS * 3 > VERT_MAX - 20) {
            renderer.end();
            renderer.begin(drawCam.combined, GL20.GL_TRIANGLES);
            vcount = 0;
        }
        for (int s = 0; s < SEGS; s++) {
            int s2 = s + 1 == SEGS ? 0 : s + 1;
            float c0 = fanC[s], n0 = fanS[s];
            float c1 = fanC[s2], n1 = fanS[s2];
            renderer.color(r, g, b, a0);
            renderer.vertex(cx, cy, 0f);
            float ar = rr, ag = rg, ab = rb;
            if (shine && n0 > 0f) {
                float k = n0 * 0.85f;
                ar = ar + (1f - ar) * k;
                ag = ag + (1f - ag) * k;
                ab = ab + (1f - ab) * k;
            }
            renderer.color(ar, ag, ab, a1);
            renderer.vertex(cx + c0 * rad, cy + n0 * rad, 0f);
            float br = rr, bg = rg, bb = rb;
            if (shine && n1 > 0f) {
                float k = n1 * 0.85f;
                br = br + (1f - br) * k;
                bg = bg + (1f - bg) * k;
                bb = bb + (1f - bb) * k;
            }
            renderer.color(br, bg, bb, a1);
            renderer.vertex(cx + c1 * rad, cy + n1 * rad, 0f);
            vcount += 3;
        }
    }

    private void sortY(int n) {
        int gap = n >> 1;
        while (gap > 0) {
            for (int i = gap; i < n; i++) {
                int tmp = order[i];
                float ty = py[tmp];
                int j = i;
                while (j >= gap && py[order[j - gap]] > ty) {
                    order[j] = order[j - gap];
                    j -= gap;
                }
                order[j] = tmp;
            }
            gap >>= 1;
        }
    }

    private int hash(int cx, int cy) {
        return (cx * 73856093 ^ cy * 19349663) & (BUCKETS - 1);
    }

    private static int fastFloor(float v) {
        int i = (int) v;
        return v < i ? i - 1 : i;
    }

    private static boolean fine(float v) {
        return v == v && v < 1e12f && v > -1e12f;
    }

    private static int kindId(String name) {
        if (name == null) return KW;
        if (name.equals(LAVA)) return KL;
        if (name.equals(ACID)) return KA;
        if (name.equals(HONEY)) return KH;
        if (name.equals(OIL)) return KO;
        if (name.equals(BLOOD)) return KB;
        return KW;
    }
}
";
        public const string Sea = @"import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.graphics.Camera;
import com.badlogic.gdx.graphics.GL20;
import com.badlogic.gdx.graphics.glutils.ImmediateModeRenderer20;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.Vector3;

/** Прямоугольная гладь: волны, круги, плавучесть. Единицы: метры и секунды, Y вверх. */
public class Sea {
    public static final String WATER = ""water"";
    public static final String LAVA = ""lava"";
    public static final String ACID = ""acid"";
    public static final String HONEY = ""honey"";
    public static final String OIL = ""oil"";

    /** Всплеск на поверхности. */
    public interface Splash {
        /** Сообщает о всплеске в точке, power от 0 до 1. */
        void at(float x, float y, float z, float power);
    }

    public Splash onSplash;
    /** Высота волн, м. */
    public float waves = 0.15f;
    public float windX = 1f;
    public float windZ = 0.4f;

    private static final int GRID = 48;
    private static final int N = GRID * GRID;
    private static final int MAX_CELLS = 48;
    private static final int MAX_VERTS = 16000;
    private static final float DT_MAX = 0.05f;
    private static final float FIXED = 1f / 120f;
    private static final float SUN_X = 0.4187f;
    private static final float SUN_Y = 0.8574f;
    private static final float SUN_Z = 0.2991f;

    private final float cx, waterY, cz, w, d;
    private final int kind;
    private final float ph0, ph1, ph2, ph3;

    private final float[] b0 = new float[N];
    private final float[] b1 = new float[N];
    private final float[] b2 = new float[N];
    private int iCurr;
    private int iPrev = 1;

    private final float[] rowYa = new float[MAX_CELLS + 1];
    private final float[] rowYb = new float[MAX_CELLS + 1];
    private final float[] rowCa = new float[(MAX_CELLS + 1) * 4];
    private final float[] rowCb = new float[(MAX_CELLS + 1) * 4];

    private float time;
    private float accum;
    private float wnx = 1f;
    private float wnz;
    private float windSrcX = Float.NaN;
    private float windSrcZ = Float.NaN;
    private float sY, sDx, sDz;

    private float fluidRho = 1f;
    private float linDrag = 0.9f;
    private float quadDrag = 0.35f;
    private float freqScale = 1f;
    private float rippleC2;
    private float rippleDamp = 0.994f;
    private float emissive;
    private float emitR, emitG, emitB;
    private float baseAlpha = 0.55f;
    private float maxAlpha = 0.8f;
    private float fresnelAlpha = 0.28f;
    private float f0 = 0.02f;
    private int specPow = 6;
    private float specGain = 0.85f;
    private float deepR = 0.03f, deepG = 0.16f, deepB = 0.30f;
    private float shalR = 0.20f, shalG = 0.50f, shalB = 0.55f;
    private float skyR = 0.62f, skyG = 0.78f, skyB = 0.92f;
    private float specR = 1f, specG = 0.98f, specB = 0.94f;
    private float foamR = 0.86f, foamG = 0.93f, foamB = 0.95f;

    private ImmediateModeRenderer20 renderer;
    private Camera drawCam;

    /** Создаёт гладь: центр (x, z), уровень покоя y, ширина w, глубина d, вид жидкости. */
    public Sea(float x, float y, float z, float w, float d, String kind) {
        if (bad(x)) x = 0f;
        if (bad(y)) y = 0f;
        if (bad(z)) z = 0f;
        if (bad(w)) w = 1f;
        if (bad(d)) d = 1f;
        if (w < 0f) w = -w;
        if (d < 0f) d = -d;
        this.cx = x;
        this.waterY = y;
        this.cz = z;
        this.w = w;
        this.d = d;
        this.kind = kindOf(kind);
        ph0 = MathUtils.random(0f, MathUtils.PI2);
        ph1 = MathUtils.random(0f, MathUtils.PI2);
        ph2 = MathUtils.random(0f, MathUtils.PI2);
        ph3 = MathUtils.random(0f, MathUtils.PI2);
        setupKind();
    }

    /** Создаёт отрисовщик. Вызвать один раз, когда есть окно. */
    public void create() {
        if (renderer == null) renderer = new ImmediateModeRenderer20(MAX_VERTS, false, true, 0);
    }

    /** Высота поверхности в точке: синусы ветра плюс круги. */
    public float height(float x, float z) {
        if (bad(x) || bad(z)) return waterY;
        waveAt(x, z);
        return sY;
    }

    /** Истина, если точка в прямоугольнике и ниже поверхности. */
    public boolean inside(float x, float y, float z) {
        if (bad(x) || bad(y) || bad(z)) return false;
        if (!inRect(x, z)) return false;
        waveAt(x, z);
        return y < sY;
    }

    /** Пускает круги от точки, power от 0 до 1. */
    public void hit(float x, float z, float power) {
        if (bad(x) || bad(z) || bad(power)) return;
        if (w < 1e-4f || d < 1e-4f) return;
        power = cl(power, 0f, 1f);
        if (power <= 0f) return;
        float u = (x - (cx - w * 0.5f)) / w * (GRID - 1f);
        float v = (z - (cz - d * 0.5f)) / d * (GRID - 1f);
        if (u < 0f || v < 0f || u > GRID - 1f || v > GRID - 1f) return;
        int i = (int) (u + 0.5f);
        int j = (int) (v + 0.5f);
        if (i < 1) i = 1;
        if (j < 1) j = 1;
        if (i > GRID - 2) i = GRID - 2;
        if (j > GRID - 2) j = GRID - 2;
        float cellX = w / (GRID - 1f);
        float cellZ = d / (GRID - 1f);
        if (cellX < 1e-4f) cellX = 1e-4f;
        if (cellZ < 1e-4f) cellZ = 1e-4f;
        int radX = (int) (0.6f / cellX + 0.5f);
        int radZ = (int) (0.6f / cellZ + 0.5f);
        if (radX < 1) radX = 1;
        if (radZ < 1) radZ = 1;
        if (radX > 8) radX = 8;
        if (radZ > 8) radZ = 8;
        float amp = power * (0.12f + waveAmp() * 0.9f);
        float[] curr = buf(iCurr);
        for (int dj = -radZ; dj <= radZ; dj++) {
            for (int di = -radX; di <= radX; di++) {
                int ii = i + di;
                int jj = j + dj;
                if (ii <= 0 || jj <= 0 || ii >= GRID - 1 || jj >= GRID - 1) continue;
                float wx = di * cellX;
                float wz = dj * cellZ;
                float dist = (float) Math.sqrt(wx * wx + wz * wz);
                if (dist > 0.6f) continue;
                float k = 1f - dist / 0.6f;
                poke(curr, ii, jj, amp * k);
            }
        }
    }

    /** Меняет скорость от выталкивания и сопротивления за dt. Вернёт долю под водой 0..1. */
    public float push(Vector3 at, Vector3 speed, float half, float density, float gravity, float dt) {
        if (at == null || speed == null) return 0f;
        if (bad(at.x) || bad(at.y) || bad(at.z)) return 0f;
        if (!inRect(at.x, at.z)) return 0f;
        if (bad(dt) || dt <= 0f) return submerged(at.x, at.y, at.z, half);
        if (dt > DT_MAX) dt = DT_MAX;
        speed.x = saneSpeed(speed.x);
        speed.y = saneSpeed(speed.y);
        speed.z = saneSpeed(speed.z);
        float gMag = gravity;
        if (bad(gMag)) gMag = 9.8f;
        if (gMag < 0f) gMag = -gMag;
        if (gMag > 40f) gMag = 40f;
        float dens = density;
        if (bad(dens) || dens < 0.2f) dens = 0.2f;
        if (dens > 20f) dens = 20f;
        float hh = half;
        if (bad(hh) || hh < 0f) hh = 0f;
        if (hh > 50f) hh = 50f;
        // Вошёл: центр за этот шаг пересёк поверхность сверху вниз.
        float spd = (float) Math.sqrt(speed.x * speed.x + speed.y * speed.y + speed.z * speed.z);
        if (speed.y < 0f && spd > 2f) {
            float px = at.x - speed.x * dt;
            float py = at.y - speed.y * dt;
            float pz = at.z - speed.z * dt;
            waveAt(px, pz);
            float hPrev = sY;
            waveAt(at.x, at.z);
            float hNow = sY;
            if (py >= hPrev && at.y < hNow) {
                float power = (spd - 2f) / 7f;
                if (power > 1f) power = 1f;
                hit(at.x, at.z, power);
                if (onSplash != null) onSplash.at(at.x, hNow, at.z, power);
            }
        }
        float sub = 0f;
        float left = dt;
        int guard = 0;
        // gravity вниз: и -9.8, и 9.8 дают выталкивание вверх
        while (left > 1e-6f && guard++ < 8) {
            float h = left > FIXED ? FIXED : left;
            left -= h;
            sub = integrate(at, speed, hh, dens, gMag, h);
        }
        return sub;
    }

    /** Сдвигает волны и круги. Можно звать без окна. */
    public void step(float dt) {
        if (bad(dt) || dt <= 0f) return;
        if (dt > DT_MAX) dt = DT_MAX;
        time += dt;
        accum += dt;
        int guard = 0;
        while (accum >= FIXED && guard++ < 12) {
            accum -= FIXED;
            rippleStep();
        }
    }

    /** Рисует полупрозрачную гладь. Звать после непрозрачных предметов. */
    public void draw(Camera camera) {
        if (renderer == null || camera == null) return;
        if (!(w > 0.001f) || !(d > 0.001f)) return;
        boolean cullWas = Gdx.gl.glIsEnabled(GL20.GL_CULL_FACE);
        boolean depthWas = Gdx.gl.glIsEnabled(GL20.GL_DEPTH_TEST);
        Gdx.gl.glEnable(GL20.GL_BLEND);
        Gdx.gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        Gdx.gl.glEnable(GL20.GL_DEPTH_TEST);
        Gdx.gl.glDepthMask(false);
        Gdx.gl.glDisable(GL20.GL_CULL_FACE);
        drawCam = camera;
        renderer.begin(camera.combined, GL20.GL_TRIANGLES);
        drawGrid();
        renderer.end();
        Gdx.gl.glDisable(GL20.GL_BLEND);
        Gdx.gl.glDepthMask(true);
        Gdx.gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        if (cullWas) Gdx.gl.glEnable(GL20.GL_CULL_FACE);
        if (!depthWas) Gdx.gl.glDisable(GL20.GL_DEPTH_TEST);
    }

    /** Освобождает отрисовщик. */
    public void dispose() {
        if (renderer != null) {
            renderer.dispose();
            renderer = null;
        }
    }

    private void setupKind() {
        if (kind == 1) {
            fluidRho = 2.55f;
            linDrag = 2.2f;
            quadDrag = 0.85f;
            freqScale = 0.33f;
            rippleDamp = 0.972f;
            emissive = 0.78f;
            emitR = 0.62f;
            emitG = 0.18f;
            emitB = 0.01f;
            baseAlpha = 0.80f;
            maxAlpha = 0.93f;
            fresnelAlpha = 0.08f;
            f0 = 0.06f;
            specPow = 4;
            specGain = 0.40f;
            deepR = 0.28f;
            deepG = 0.03f;
            deepB = 0f;
            shalR = 0.90f;
            shalG = 0.28f;
            shalB = 0.02f;
            skyR = 0.62f;
            skyG = 0.16f;
            skyB = 0.03f;
            specR = 1f;
            specG = 0.78f;
            specB = 0.35f;
            foamR = 1f;
            foamG = 0.72f;
            foamB = 0.25f;
        } else if (kind == 2) {
            fluidRho = 1.12f;
            linDrag = 1.3f;
            quadDrag = 0.45f;
            freqScale = 0.38f;
            rippleDamp = 0.984f;
            emissive = 0.62f;
            emitR = 0.25f;
            emitG = 0.55f;
            emitB = 0.08f;
            baseAlpha = 0.48f;
            maxAlpha = 0.78f;
            fresnelAlpha = 0.22f;
            f0 = 0.03f;
            specPow = 5;
            specGain = 0.55f;
            deepR = 0.05f;
            deepG = 0.22f;
            deepB = 0.05f;
            shalR = 0.45f;
            shalG = 0.82f;
            shalB = 0.18f;
            skyR = 0.70f;
            skyG = 0.90f;
            skyB = 0.45f;
            specR = 0.85f;
            specG = 1f;
            specB = 0.55f;
            foamR = 0.75f;
            foamG = 0.95f;
            foamB = 0.55f;
        } else if (kind == 3) {
            fluidRho = 1.42f;
            linDrag = 4.5f;
            quadDrag = 1.6f;
            freqScale = 1f;
            rippleDamp = 0.94f;
            emissive = 0f;
            baseAlpha = 0.75f;
            maxAlpha = 0.90f;
            fresnelAlpha = 0.12f;
            f0 = 0.05f;
            specPow = 5;
            specGain = 0.50f;
            deepR = 0.45f;
            deepG = 0.24f;
            deepB = 0.02f;
            shalR = 0.82f;
            shalG = 0.58f;
            shalB = 0.12f;
            skyR = 0.95f;
            skyG = 0.78f;
            skyB = 0.40f;
            specR = 1f;
            specG = 0.92f;
            specB = 0.65f;
            foamR = 0.95f;
            foamG = 0.82f;
            foamB = 0.45f;
        } else if (kind == 4) {
            fluidRho = 0.82f;
            linDrag = 1.8f;
            quadDrag = 0.55f;
            freqScale = 1f;
            rippleDamp = 0.965f;
            emissive = 0f;
            baseAlpha = 0.62f;
            maxAlpha = 0.86f;
            fresnelAlpha = 0.34f;
            f0 = 0.08f;
            specPow = 7;
            specGain = 0.95f;
            deepR = 0.012f;
            deepG = 0.014f;
            deepB = 0.02f;
            shalR = 0.06f;
            shalG = 0.06f;
            shalB = 0.07f;
            skyR = 0.40f;
            skyG = 0.44f;
            skyB = 0.50f;
            specR = 0.75f;
            specG = 0.85f;
            specB = 0.95f;
            foamR = 0.35f;
            foamG = 0.38f;
            foamB = 0.40f;
        }
        float c = 12f * freqScale;
        rippleC2 = (c * FIXED) * (c * FIXED);
    }

    private float integrate(Vector3 at, Vector3 speed, float half, float dens, float gMag, float dt) {
        float sub = submerged(at.x, at.y, at.z, half);
        float vx = speed.x;
        float vy = speed.y;
        float vz = speed.z;
        float sp = (float) Math.sqrt(vx * vx + vy * vy + vz * vz);
        // Доля 1/(1+k) глушит скорость и не переворачивает знак.
        float remove = (linDrag + quadDrag * sp) * sub * dt;
        if (remove < 0f) remove = 0f;
        float keep = 1f / (1f + remove);
        float slopeX = sDx;
        float slopeZ = sDz;
        float sl2 = slopeX * slopeX + slopeZ * slopeZ;
        if (sl2 > 1f) {
            float inv = (float) (1.0 / Math.sqrt(sl2));
            slopeX *= inv;
            slopeZ *= inv;
        }
        float ny = 1f;
        float invN = (float) (1.0 / Math.sqrt(slopeX * slopeX + ny * ny + slopeZ * slopeZ));
        float buoy = gMag * sub * (fluidRho / dens);
        speed.x = vx * keep + (-slopeX * invN * buoy) * dt;
        speed.y = vy * keep + (ny * invN * buoy) * dt;
        speed.z = vz * keep + (-slopeZ * invN * buoy) * dt;
        return sub;
    }

    private float submerged(float x, float y, float z, float half) {
        waveAt(x, z);
        float surface = sY;
        float hh = half;
        if (bad(hh) || hh < 0.01f) hh = 0.01f;
        float pen = surface - (y - hh);
        float sub = pen / (hh * 2f);
        if (sub < 0f) return 0f;
        if (sub > 1f) return 1f;
        return sub;
    }

    /** Волновое уравнение на сетке: скорость гасится, шаг устойчив по CFL. */
    private void rippleStep() {
        int iNext = 3 - iCurr - iPrev;
        float[] curr = buf(iCurr);
        float[] prev = buf(iPrev);
        float[] next = buf(iNext);
        float c2 = rippleC2;
        for (int j = 1; j < GRID - 1; j++) {
            int row = j * GRID;
            for (int i = 1; i < GRID - 1; i++) {
                int id = row + i;
                float lap = curr[id - 1] + curr[id + 1] + curr[id - GRID] + curr[id + GRID] - 4f * curr[id];
                float vel = curr[id] - prev[id];
                int edge = i;
                if (j < edge) edge = j;
                int ri = GRID - 1 - i;
                int rj = GRID - 1 - j;
                if (ri < edge) edge = ri;
                if (rj < edge) edge = rj;
                float dmp = rippleDamp;
                if (edge < 4) dmp *= 0.62f + 0.38f * (edge * 0.25f);
                float h = curr[id] + dmp * vel + c2 * lap;
                if (h > 1.25f) h = 1.25f;
                else if (h < -1.25f) h = -1.25f;
                if (bad(h)) h = 0f;
                next[id] = h;
            }
        }
        for (int i = 0; i < GRID; i++) {
            next[i] = 0f;
            next[(GRID - 1) * GRID + i] = 0f;
            next[i * GRID] = 0f;
            next[i * GRID + (GRID - 1)] = 0f;
        }
        iPrev = iCurr;
        iCurr = iNext;
    }

    private void poke(float[] curr, int i, int j, float a) {
        int id = j * GRID + i;
        float h = curr[id] + a;
        if (h > 1.25f) h = 1.25f;
        else if (h < -1.25f) h = -1.25f;
        curr[id] = h;
    }

    private void waveAt(float x, float z) {
        normWind();
        sY = waterY;
        sDx = 0f;
        sDz = 0f;
        float s = (x - cx) * wnx + (z - cz) * wnz;
        float cr = (x - cx) * (-wnz) + (z - cz) * wnx;
        float a = waveAmp();
        float fs = freqScale;
        oct(s, cr, 0.62f, 0.07f, 2.45f * fs, a * 0.46f, ph0);
        oct(s, cr, 1.15f, 0.48f, 3.55f * fs, a * 0.27f, ph1);
        oct(s, cr, 1.85f, -0.62f, 4.55f * fs, a * 0.17f, ph2);
        oct(s, cr, 2.70f, 0.95f, 5.70f * fs, a * 0.10f, ph3);
        addRipple(x, z);
    }

    private void oct(float s, float cr, float kS, float kC, float omega, float amp, float phase) {
        float ang = kS * s + kC * cr + time * omega + phase;
        float sn = MathUtils.sin(ang);
        float cs = MathUtils.cos(ang);
        sY += amp * sn;
        float ddx = kS * wnx - kC * wnz;
        float ddz = kS * wnz + kC * wnx;
        sDx += amp * cs * ddx;
        sDz += amp * cs * ddz;
    }

    private void addRipple(float x, float z) {
        if (w < 1e-4f || d < 1e-4f) return;
        float u = (x - (cx - w * 0.5f)) / w * (GRID - 1f);
        float v = (z - (cz - d * 0.5f)) / d * (GRID - 1f);
        if (u < 0f || v < 0f || u > GRID - 1f || v > GRID - 1f) return;
        int i = (int) u;
        int j = (int) v;
        if (i < 0) i = 0;
        if (j < 0) j = 0;
        if (i > GRID - 2) i = GRID - 2;
        if (j > GRID - 2) j = GRID - 2;
        float tx = u - i;
        float ty = v - j;
        float[] curr = buf(iCurr);
        int i0 = j * GRID + i;
        int i1 = i0 + GRID;
        float h00 = curr[i0];
        float h10 = curr[i0 + 1];
        float h01 = curr[i1];
        float h11 = curr[i1 + 1];
        float hx0 = h00 + (h10 - h00) * tx;
        float hx1 = h01 + (h11 - h01) * tx;
        sY += hx0 + (hx1 - hx0) * ty;
        float du = (h10 - h00) + ((h11 - h01) - (h10 - h00)) * ty;
        float dv = hx1 - hx0;
        sDx += du * ((GRID - 1f) / w);
        sDz += dv * ((GRID - 1f) / d);
    }

    private void normWind() {
        float x = windX;
        float z = windZ;
        if (bad(x) || bad(z)) {
            x = 1f;
            z = 0.4f;
        }
        if (x == windSrcX && z == windSrcZ) return;
        windSrcX = x;
        windSrcZ = z;
        float len = (float) Math.sqrt(x * x + z * z);
        if (len < 1e-5f) {
            wnx = 1f;
            wnz = 0f;
        } else {
            wnx = x / len;
            wnz = z / len;
        }
    }

    private float waveAmp() {
        float a = waves;
        if (bad(a)) return 0.15f;
        if (a < 0f) a = -a;
        if (a > 3f) a = 3f;
        return a;
    }

    private void drawGrid() {
        int nx = cells(w);
        int nz = cells(d);
        float x0 = cx - w * 0.5f;
        float z0 = cz - d * 0.5f;
        float dx = w / nx;
        float dz = d / nz;
        float camX = drawCam.position.x;
        float camY = drawCam.position.y;
        float camZ = drawCam.position.z;
        float[] ys0 = rowYa;
        float[] ys1 = rowYb;
        float[] cs0 = rowCa;
        float[] cs1 = rowCb;
        fillRow(ys0, cs0, nx, z0, x0, dx, camX, camY, camZ);
        for (int j = 0; j < nz; j++) {
            float za = z0 + dz * j;
            float zb = za + dz;
            fillRow(ys1, cs1, nx, zb, x0, dx, camX, camY, camZ);
            for (int i = 0; i < nx; i++) {
                float xa = x0 + dx * i;
                float xb = xa + dx;
                // Обход против часовой, нормаль вверх. Из-под воды грань тоже видна: куллинг выключен.
                emitTri(cs0, i, xa, ys0[i], za, cs1, i, xa, ys1[i], zb, cs0, i + 1, xb, ys0[i + 1], za);
                emitTri(cs0, i + 1, xb, ys0[i + 1], za, cs1, i, xa, ys1[i], zb, cs1, i + 1, xb, ys1[i + 1], zb);
            }
            float[] tys = ys0;
            ys0 = ys1;
            ys1 = tys;
            float[] tcs = cs0;
            cs0 = cs1;
            cs1 = tcs;
        }
    }

    private void fillRow(float[] ys, float[] cols, int n, float z, float x0, float dx,
                         float camX, float camY, float camZ) {
        for (int i = 0; i <= n; i++) {
            float x = x0 + dx * i;
            waveAt(x, z);
            ys[i] = sY;
            paint(cols, i, x, sY, z, camX, camY, camZ);
        }
    }

    private void paint(float[] cols, int i, float x, float y, float z, float camX, float camY, float camZ) {
        float nx = -sDx;
        float ny = 1f;
        float nz = -sDz;
        float vx = camX - x;
        float vy = camY - y;
        float vz = camZ - z;
        float vlen2 = vx * vx + vy * vy + vz * vz;
        if (vlen2 < 1e-8f) {
            vx = 0f;
            vy = 1f;
            vz = 0f;
            vlen2 = 1f;
        }
        float invV = (float) (1.0 / Math.sqrt(vlen2));
        vx *= invV;
        vy *= invV;
        vz *= invV;
        if (nx * vx + ny * vy + nz * vz < 0f) {
            nx = -nx;
            ny = -ny;
            nz = -nz;
        }
        float invN = (float) (1.0 / Math.sqrt(nx * nx + ny * ny + nz * nz));
        nx *= invN;
        ny *= invN;
        nz *= invN;
        float ndv = nx * vx + ny * vy + nz * vz;
        if (ndv < 0f) ndv = 0f;
        else if (ndv > 1f) ndv = 1f;
        float ndl = nx * SUN_X + ny * SUN_Y + nz * SUN_Z;
        if (ndl < 0f) ndl = 0f;

        float halfW = w * 0.5f;
        float halfD = d * 0.5f;
        float ex = halfW - Math.abs(x - cx);
        float ez = halfD - Math.abs(z - cz);
        float edgeDist = ex < ez ? ex : ez;
        if (edgeDist < 0f) edgeDist = 0f;
        float shore = 1.5f;
        float lim = halfW < halfD ? halfW : halfD;
        if (shore > lim * 0.48f) shore = lim * 0.48f;
        if (shore < 0.12f) shore = 0.12f;
        float deepK = edgeDist / (shore * 3.2f);
        if (deepK > 1f) deepK = 1f;
        float foam = 1f - edgeDist / shore;
        if (foam < 0f) foam = 0f;
        foam *= foam;
        float shimmer = 0.7f + 0.3f * MathUtils.sin(x * 2.3f + z * 1.7f + time * 2.1f + ph0);
        foam *= shimmer * 0.72f;

        float r = shalR + (deepR - shalR) * deepK;
        float g = shalG + (deepG - shalG) * deepK;
        float b = shalB + (deepB - shalB) * deepK;
        float below = waterY - y;
        if (below > 0f) {
            float dark = below / (waveAmp() + 0.2f);
            if (dark > 0.35f) dark = 0.35f;
            float k = 1f - dark;
            r *= k;
            g *= k;
            b *= k;
        }
        float amb = emissive > 0f ? (0.55f + 0.45f * emissive) : 0.30f;
        float lit = amb + (1f - amb) * ndl;
        r *= lit;
        g *= lit;
        b *= lit;
        if (emissive > 0f) {
            float pulse = 0.75f + 0.25f * MathUtils.sin(time * freqScale * 1.6f + x * 0.13f + z * 0.11f);
            r += emitR * pulse;
            g += emitG * pulse;
            b += emitB * pulse;
        }
        float om = 1f - ndv;
        float fres = om * om;
        fres = fres * fres * om;
        fres = f0 + (1f - f0) * fres;
        r = r + (skyR - r) * fres;
        g = g + (skyG - g) * fres;
        b = b + (skyB - b) * fres;

        float hx = SUN_X + vx;
        float hy = SUN_Y + vy;
        float hz = SUN_Z + vz;
        float hl2 = hx * hx + hy * hy + hz * hz;
        if (hl2 < 1e-8f) hl2 = 1e-8f;
        float invH = (float) (1.0 / Math.sqrt(hl2));
        hx *= invH;
        hy *= invH;
        hz *= invH;
        float spec = nx * hx + ny * hy + nz * hz;
        if (spec < 0f) spec = 0f;
        for (int s = 0; s < specPow; s++) spec *= spec;
        float gain = emissive > 0f ? specGain : specGain * (0.35f + 0.65f * ndl);
        r += specR * spec * gain;
        g += specG * spec * gain;
        b += specB * spec * gain;

        r += (foamR - r) * foam;
        g += (foamG - g) * foam;
        b += (foamB - b) * foam;
        if (r < 0f) r = 0f;
        else if (r > 1f) r = 1f;
        if (g < 0f) g = 0f;
        else if (g > 1f) g = 1f;
        if (b < 0f) b = 0f;
        else if (b > 1f) b = 1f;
        float a = baseAlpha * (0.75f + 0.25f * deepK) + fres * fresnelAlpha + foam * 0.22f;
        if (a < 0.08f) a = 0.08f;
        if (a > maxAlpha) a = maxAlpha;

        int o = i * 4;
        cols[o] = r;
        cols[o + 1] = g;
        cols[o + 2] = b;
        cols[o + 3] = a;
    }

    private void emitTri(float[] c0, int i0, float x0, float y0, float z0,
                         float[] c1, int i1, float x1, float y1, float z1,
                         float[] c2, int i2, float x2, float y2, float z2) {
        if (renderer.getNumVertices() + 3 > renderer.getMaxVertices()) {
            renderer.end();
            renderer.begin(drawCam.combined, GL20.GL_TRIANGLES);
        }
        put(c0, i0, x0, y0, z0);
        put(c1, i1, x1, y1, z1);
        put(c2, i2, x2, y2, z2);
    }

    private void put(float[] c, int i, float x, float y, float z) {
        int o = i * 4;
        renderer.color(c[o], c[o + 1], c[o + 2], c[o + 3]);
        renderer.vertex(x, y, z);
    }

    private int cells(float size) {
        int n = (int) (size / 0.6f + 0.5f);
        if (n < 4) n = 4;
        if (n > MAX_CELLS) n = MAX_CELLS;
        return n;
    }

    private boolean inRect(float x, float z) {
        float hx = w * 0.5f;
        float hz = d * 0.5f;
        return x >= cx - hx && x <= cx + hx && z >= cz - hz && z <= cz + hz;
    }

    private float[] buf(int i) {
        if (i == 0) return b0;
        if (i == 1) return b1;
        return b2;
    }

    private static int kindOf(String kind) {
        if (LAVA.equals(kind)) return 1;
        if (ACID.equals(kind)) return 2;
        if (HONEY.equals(kind)) return 3;
        if (OIL.equals(kind)) return 4;
        return 0;
    }

    private static boolean bad(float v) {
        return v != v || v == Float.POSITIVE_INFINITY || v == Float.NEGATIVE_INFINITY;
    }

    private static float cl(float v, float lo, float hi) {
        if (v < lo) return lo;
        if (v > hi) return hi;
        return v;
    }

    private static float saneSpeed(float v) {
        if (bad(v)) return 0f;
        if (v > 400f) return 400f;
        if (v < -400f) return -400f;
        return v;
    }
}
";
        public const string Particles = @"import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.graphics.Camera;
import com.badlogic.gdx.graphics.GL20;
import com.badlogic.gdx.graphics.OrthographicCamera;
import com.badlogic.gdx.graphics.glutils.ImmediateModeRenderer20;
import com.badlogic.gdx.math.MathUtils;
import com.badlogic.gdx.math.Matrix4;

/**
 * Одна система частиц на игру: до 3000 частиц в готовых массивах.
 * Y вверх, метры и секунды. Неизвестный вид ведёт себя как искры.
 */
public class Particles {
    public static final String FIRE = ""fire"", SMOKE = ""smoke"", SPARKS = ""sparks"", SPLASH = ""splash"",
            DUST = ""dust"", SNOW = ""snow"", RAIN = ""rain"", MAGIC = ""magic"", BOOM = ""boom"", LEAVES = ""leaves"";

    public float windX, windZ; // ветер, м/с
    public float floor = Float.NaN; // высота пола; NaN — пола нет

    private static final int MAX = 3000;
    private static final int SRC = 32;
    private static final int SEG = 8;
    private static final int VERTS = SEG * 3;
    private static final float STEP = 1f / 60f;
    private static final float MAX_DT = 0.05f;
    private static final float MAX_SPEED = 80f;

    private static final int K_FIRE = 0, K_SMOKE = 1, K_SPARKS = 2, K_SPLASH = 3, K_DUST = 4,
            K_SNOW = 5, K_RAIN = 6, K_MAGIC = 7, K_LEAVES = 8, K_FLASH = 9, K_BOOM = 10;

    // Ускорение по Y (вверх положительное) и трение о воздух, 1/с.
    private static final float[] AY = {
            2.8f, 0.9f, -16f, -12f, -2.2f, -0.5f, -20f, 1.5f, -1.6f, 0f, 0f
    };
    private static final float[] DRAG = {
            1.35f, 0.7f, 0.55f, 0.4f, 2.5f, 1.2f, 0.2f, 0.75f, 1.1f, 3f, 0f
    };

    private float[] px, py, pz, vx, vy, vz, age, life, psize, seed;
    private int[] pkind;
    private long[] born;
    private boolean[] live;
    private int[] freeStack;
    private int freeTop, aliveCount;
    private long bornSeq;

    private int[] skind;
    private float[] sx, sy, sz, sw, sh, sd, srate, ssize, sacc;
    private boolean[] son;

    private float debt;
    private int emitSeq;
    private float[] cos8, sin8;

    private ImmediateModeRenderer20 renderer;
    private int vertLimit;
    private Matrix4 drawMat;
    private float rightX, rightY, rightZ, upX, upY, upZ, fwdX, fwdY, fwdZ;
    private float elX, elY, elZ, esX, esY, esZ;
    private float cr, cg, cb, ca;
    private float tvx, tvy, tvz;

    // Готовит массивы: частицы можно считать и без окна.
    public Particles() {
        px = new float[MAX];
        py = new float[MAX];
        pz = new float[MAX];
        vx = new float[MAX];
        vy = new float[MAX];
        vz = new float[MAX];
        age = new float[MAX];
        life = new float[MAX];
        psize = new float[MAX];
        seed = new float[MAX];
        pkind = new int[MAX];
        born = new long[MAX];
        live = new boolean[MAX];
        freeStack = new int[MAX];
        skind = new int[SRC];
        sx = new float[SRC];
        sy = new float[SRC];
        sz = new float[SRC];
        sw = new float[SRC];
        sh = new float[SRC];
        sd = new float[SRC];
        srate = new float[SRC];
        ssize = new float[SRC];
        sacc = new float[SRC];
        son = new boolean[SRC];
        cos8 = new float[SEG];
        sin8 = new float[SEG];
        for (int i = 0; i < SEG; i++) {
            float a = i * (MathUtils.PI2 / SEG);
            cos8[i] = MathUtils.cos(a);
            sin8[i] = MathUtils.sin(a);
        }
    }

    // Готовит отрисовщик.
    public void create() {
        resetSlots();
        if (renderer != null) renderer.dispose();
        renderer = new ImmediateModeRenderer20(MAX, false, true, 0);
        vertLimit = renderer.getMaxVertices();
    }

    // Разовый выброс. size — масштаб, 1 обычный.
    public void burst(String kind, float x, float y, float z, int count, float size) {
        if (px == null) return;
        int k = kindOf(kind);
        int n = count;
        if (n < 0) n = 0;
        if (n > MAX) n = MAX;
        float sc = fixScale(size);
        x = fixPos(x);
        y = fixPos(y);
        z = fixPos(z);
        if (k == K_BOOM) {
            if (n <= 0) return;
            spawn(K_FLASH, x, y, z, sc);
            int rest = n - 1;
            int sparks = rest * 2 / 3;
            int smoke = rest - sparks;
            for (int i = 0; i < sparks; i++) spawn(K_SPARKS, x, y, z, sc);
            for (int i = 0; i < smoke; i++) spawn(K_SMOKE, x, y, z, sc);
            return;
        }
        for (int i = 0; i < n; i++) spawn(k, x, y, z, sc);
    }

    // Включает постоянный источник и возвращает его номер, либо -1.
    public int source(String kind, float x, float y, float z, float perSecond, float size) {
        if (px == null) return -1;
        int slot = -1;
        for (int s = 0; s < SRC; s++) {
            if (!son[s]) {
                slot = s;
                break;
            }
        }
        if (slot < 0) return -1;
        son[slot] = true;
        skind[slot] = kindOf(kind);
        sx[slot] = fixPos(x);
        sy[slot] = fixPos(y);
        sz[slot] = fixPos(z);
        sw[slot] = 0f;
        sh[slot] = 0f;
        sd[slot] = 0f;
        srate[slot] = fixRate(perSecond);
        ssize[slot] = fixScale(size);
        sacc[slot] = 0f;
        return slot;
    }

    // Переносит источник в новую точку.
    public void move(int source, float x, float y, float z) {
        if (!srcOk(source)) return;
        sx[source] = fixPos(x);
        sy[source] = fixPos(y);
        sz[source] = fixPos(z);
    }

    // Источник занимает объём, а не точку.
    public void area(int source, float w, float h, float d) {
        if (!srcOk(source)) return;
        sw[source] = fixExtent(w);
        sh[source] = fixExtent(h);
        sd[source] = fixExtent(d);
    }

    // Гасит источник; уже вылетевшие частицы доживают.
    public void stop(int source) {
        if (px == null || source < 0 || source >= SRC) return;
        son[source] = false;
        sacc[source] = 0f;
    }

    // Убирает все частицы и источники.
    public void clear() {
        if (px == null) return;
        resetSlots();
    }

    // Сколько частиц сейчас живо.
    public int alive() {
        return aliveCount;
    }

    // Сдвигает симуляцию на dt секунд, без обращения к графике.
    public void step(float dt) {
        if (px == null) return;
        if (dt != dt || dt == Float.POSITIVE_INFINITY || dt == Float.NEGATIVE_INFINITY || dt <= 0f) return;
        if (dt > MAX_DT) dt = MAX_DT;
        debt += dt;
        int guard = 0;
        while (debt >= STEP && guard < 6) {
            debt -= STEP;
            tick(STEP);
            guard++;
        }
        if (guard >= 6 || debt < 0f) debt = 0f;
    }

    // Рисует живые частицы мягкими кружками лицом к камере.
    public void draw(Camera camera) {
        if (renderer == null || camera == null || aliveCount <= 0 || vertLimit < VERTS) return;
        drawMat = camera.combined;
        cameraAxes(camera);

        GL20 gl = Gdx.gl;
        boolean depthWas = gl.glIsEnabled(GL20.GL_DEPTH_TEST);
        boolean cullWas = gl.glIsEnabled(GL20.GL_CULL_FACE);
        boolean ortho = camera instanceof OrthographicCamera;

        gl.glEnable(GL20.GL_BLEND);
        gl.glDepthMask(false);
        gl.glDisable(GL20.GL_CULL_FACE);
        if (ortho) gl.glDisable(GL20.GL_DEPTH_TEST);
        else gl.glEnable(GL20.GL_DEPTH_TEST);

        gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        drawPass(false);
        gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE);
        drawPass(true);

        gl.glDisable(GL20.GL_BLEND);
        gl.glDepthMask(true);
        gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        if (depthWas) gl.glEnable(GL20.GL_DEPTH_TEST);
        else gl.glDisable(GL20.GL_DEPTH_TEST);
        if (cullWas) gl.glEnable(GL20.GL_CULL_FACE);
        else gl.glDisable(GL20.GL_CULL_FACE);
    }

    // Освобождает отрисовщик.
    public void dispose() {
        if (renderer != null) {
            renderer.dispose();
            renderer = null;
        }
    }

    private void resetSlots() {
        freeTop = MAX;
        aliveCount = 0;
        bornSeq = 0L;
        debt = 0f;
        emitSeq = 0;
        for (int i = 0; i < MAX; i++) {
            live[i] = false;
            born[i] = 0L;
            freeStack[i] = i;
        }
        for (int s = 0; s < SRC; s++) {
            son[s] = false;
            sacc[s] = 0f;
        }
    }

    private void tick(float dt) {
        float wx = windX;
        float wz = windZ;
        if (wx != wx || wx > 1e5f || wx < -1e5f) wx = 0f;
        else if (wx > 60f) wx = 60f;
        else if (wx < -60f) wx = -60f;
        if (wz != wz || wz > 1e5f || wz < -1e5f) wz = 0f;
        else if (wz > 60f) wz = 60f;
        else if (wz < -60f) wz = -60f;

        float floorY = floor;
        boolean hasFloor = floorY == floorY && floorY < 1e5f && floorY > -1e5f;

        for (int s = 0; s < SRC; s++) {
            if (!son[s] || srate[s] <= 0f) continue;
            sacc[s] += srate[s] * dt;
            if (sacc[s] > 80f) sacc[s] = 80f;
            int guard = 0;
            while (sacc[s] >= 1f && guard < 80) {
                sacc[s] -= 1f;
                emitSource(s);
                guard++;
            }
            if (sacc[s] < 0f) sacc[s] = 0f;
        }

        float max2 = MAX_SPEED * MAX_SPEED;
        for (int i = 0; i < MAX; i++) {
            if (!live[i]) continue;
            age[i] += dt;
            if (!(age[i] < life[i])) {
                kill(i);
                continue;
            }
            int k = pkind[i];
            float damp = DRAG[k] * dt;
            if (damp < 0f) damp = 0f;
            if (damp > 0.85f) damp = 0.85f;
            // Уже лежат на полу: не даём тяжести снова проталкивать их вниз.
            boolean rest = hasFloor && vy[i] == 0f && py[i] <= floorY
                    && (k == K_SPARKS || k == K_DUST || k == K_SNOW || k == K_LEAVES);
            vx[i] += (wx - vx[i]) * damp;
            vz[i] += (wz - vz[i]) * damp;
            if (rest) {
                vy[i] = 0f;
                py[i] = floorY;
            } else {
                vy[i] += AY[k] * dt;
                vy[i] -= vy[i] * damp;
                sway(i, k, dt);
            }

            float sp2 = vx[i] * vx[i] + vy[i] * vy[i] + vz[i] * vz[i];
            if (sp2 > max2) {
                float sc = MAX_SPEED / (float) Math.sqrt(sp2);
                vx[i] *= sc;
                vy[i] *= sc;
                vz[i] *= sc;
            }
            px[i] += vx[i] * dt;
            py[i] += vy[i] * dt;
            pz[i] += vz[i] * dt;

            if (hasFloor && py[i] < floorY) {
                if (k == K_RAIN) {
                    kill(i);
                    continue;
                }
                if (k == K_SPARKS || k == K_SPLASH) {
                    py[i] = floorY;
                    if (vy[i] < 0f) vy[i] = -vy[i] * (k == K_SPARKS ? 0.45f : 0.28f);
                    vx[i] *= 0.62f;
                    vz[i] *= 0.62f;
                    if (k == K_SPLASH && vy[i] < 0.4f) {
                        kill(i);
                        continue;
                    }
                    if (k == K_SPARKS && vy[i] < 0.35f) vy[i] = 0f;
                } else if (k == K_DUST || k == K_SNOW || k == K_LEAVES) {
                    py[i] = floorY;
                    if (vy[i] < 0f) vy[i] = 0f;
                    vx[i] *= 0.88f;
                    vz[i] *= 0.88f;
                }
            }
            if (badNum(px[i]) || badNum(py[i]) || badNum(pz[i])
                    || badNum(vx[i]) || badNum(vy[i]) || badNum(vz[i])) {
                kill(i);
            }
        }
    }

    private void sway(int i, int k, float dt) {
        float a = age[i];
        float s = seed[i];
        if (k == K_FIRE) {
            vx[i] += MathUtils.sin(a * 22f + s) * 3.4f * dt;
            vz[i] += MathUtils.cos(a * 17f + s) * 3.4f * dt;
        } else if (k == K_SMOKE) {
            vx[i] += MathUtils.sin(a * 1.8f + s) * 0.45f * dt;
            vz[i] += MathUtils.cos(a * 1.5f + s) * 0.45f * dt;
        } else if (k == K_SNOW) {
            vx[i] += MathUtils.sin(a * 1.6f + s) * 0.6f * dt;
            vz[i] += MathUtils.cos(a * 1.3f + s) * 0.6f * dt;
        } else if (k == K_LEAVES) {
            vx[i] += MathUtils.sin(a * 2.7f + s) * 1.5f * dt;
            vz[i] += MathUtils.cos(a * 2.2f + s) * 1.5f * dt;
            vy[i] += MathUtils.sin(a * 4.5f + s) * 0.65f * dt;
        } else if (k == K_MAGIC) {
            float ang = a * 6.5f + s;
            vx[i] += MathUtils.cos(ang) * 2.4f * dt;
            vz[i] += MathUtils.sin(ang) * 2.4f * dt;
        } else if (k == K_DUST) {
            vx[i] += MathUtils.sin(a * 5f + s) * 0.8f * dt;
            vz[i] += MathUtils.cos(a * 4f + s) * 0.8f * dt;
        }
    }

    private void emitSource(int s) {
        float x = sx[s];
        float y = sy[s];
        float z = sz[s];
        if (sw[s] > 0f) x += (MathUtils.random() - 0.5f) * sw[s];
        if (sh[s] > 0f) y += (MathUtils.random() - 0.5f) * sh[s];
        if (sd[s] > 0f) z += (MathUtils.random() - 0.5f) * sd[s];
        int k = skind[s];
        if (k == K_BOOM) {
            int m = emitSeq++ & 7;
            if (m == 0) spawn(K_FLASH, x, y, z, ssize[s]);
            else if (m >= 6) spawn(K_SMOKE, x, y, z, ssize[s]);
            else spawn(K_SPARKS, x, y, z, ssize[s]);
        } else {
            spawn(k, x, y, z, ssize[s]);
        }
    }

    private void spawn(int k, float x, float y, float z, float scale) {
        int i = alloc();
        boolean was = live[i];
        live[i] = true;
        if (!was) aliveCount++;
        born[i] = ++bornSeq;
        pkind[i] = k;
        px[i] = x;
        py[i] = y;
        pz[i] = z;
        age[i] = 0f;
        seed[i] = MathUtils.random(0f, MathUtils.PI2);
        switch (k) {
            case K_FIRE:
                life[i] = span(0.4f, 0.85f);
                psize[i] = 0.15f * scale * MathUtils.random(0.75f, 1.3f);
                tvx = MathUtils.random(-0.4f, 0.4f);
                tvy = MathUtils.random(1.1f, 2.3f);
                tvz = MathUtils.random(-0.4f, 0.4f);
                break;
            case K_SMOKE:
                life[i] = span(1.7f, 3.4f);
                psize[i] = 0.24f * scale * MathUtils.random(0.8f, 1.35f);
                tvx = MathUtils.random(-0.25f, 0.25f);
                tvy = MathUtils.random(0.45f, 1.15f);
                tvz = MathUtils.random(-0.25f, 0.25f);
                break;
            case K_SPARKS:
                life[i] = span(0.28f, 0.75f);
                psize[i] = 0.05f * scale * MathUtils.random(0.7f, 1.4f);
                vel(-0.25f, 1f, MathUtils.random(4.5f, 9f));
                break;
            case K_SPLASH:
                life[i] = span(0.35f, 0.85f);
                psize[i] = 0.06f * scale * MathUtils.random(0.7f, 1.3f);
                vel(0.4f, 1f, MathUtils.random(2f, 5f));
                break;
            case K_DUST:
                life[i] = span(0.7f, 1.6f);
                psize[i] = 0.14f * scale * MathUtils.random(0.75f, 1.35f);
                vel(-1f, 1f, MathUtils.random(0.3f, 1.5f));
                break;
            case K_SNOW:
                life[i] = span(4f, 7f);
                psize[i] = 0.045f * scale * MathUtils.random(0.7f, 1.4f);
                tvx = MathUtils.random(-0.3f, 0.3f);
                tvy = -MathUtils.random(0.35f, 0.9f);
                tvz = MathUtils.random(-0.3f, 0.3f);
                break;
            case K_RAIN:
                life[i] = span(0.7f, 1.3f);
                psize[i] = 0.028f * scale * MathUtils.random(0.8f, 1.2f);
                tvx = MathUtils.random(-0.4f, 0.4f);
                tvy = -MathUtils.random(10f, 14f);
                tvz = MathUtils.random(-0.4f, 0.4f);
                break;
            case K_MAGIC:
                life[i] = span(0.7f, 1.5f);
                psize[i] = 0.12f * scale * MathUtils.random(0.75f, 1.3f);
                vel(-0.2f, 1f, MathUtils.random(0.8f, 2.4f));
                break;
            case K_LEAVES:
                life[i] = span(2.4f, 4.5f);
                psize[i] = 0.11f * scale * MathUtils.random(0.8f, 1.3f);
                vel(-0.6f, 0.8f, MathUtils.random(0.4f, 1.6f));
                break;
            default: // вспышка взрыва
                life[i] = span(0.09f, 0.18f);
                psize[i] = 0.85f * scale * MathUtils.random(0.9f, 1.15f);
                vel(-1f, 1f, MathUtils.random(0.05f, 0.35f));
                break;
        }
        vx[i] = tvx;
        vy[i] = tvy;
        vz[i] = tvz;
    }

    private void vel(float yMin, float yMax, float speed) {
        if (speed < 0f) speed = 0f;
        if (speed > MAX_SPEED) speed = MAX_SPEED;
        float x = MathUtils.random(-1f, 1f);
        float y = MathUtils.random(yMin, yMax);
        float z = MathUtils.random(-1f, 1f);
        float l2 = x * x + y * y + z * z;
        if (l2 < 1e-8f) {
            x = 0f;
            y = yMin >= 0f ? 1f : -1f;
            z = 0f;
            l2 = 1f;
        }
        float inv = speed / (float) Math.sqrt(l2);
        tvx = x * inv;
        tvy = y * inv;
        tvz = z * inv;
    }

    private int alloc() {
        if (freeTop > 0) return freeStack[--freeTop];
        int best = 0;
        long bestB = born[0];
        for (int i = 1; i < MAX; i++) {
            if (born[i] < bestB) {
                bestB = born[i];
                best = i;
            }
        }
        return best;
    }

    private void kill(int i) {
        if (!live[i]) return;
        live[i] = false;
        aliveCount--;
        if (aliveCount < 0) aliveCount = 0;
        if (freeTop < MAX) freeStack[freeTop++] = i;
    }

    private void drawPass(boolean additive) {
        boolean on = false;
        for (int i = 0; i < MAX; i++) {
            if (!live[i]) continue;
            int k = pkind[i];
            if (additiveKind(k) != additive) continue;
            float t = age[i] / life[i];
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            float rad = radiusOf(i, k, t);
            if (!(rad > 0.0001f)) continue;
            if (!on) {
                renderer.begin(drawMat, GL20.GL_TRIANGLES);
                on = true;
            } else if (renderer.getNumVertices() + VERTS > vertLimit) {
                renderer.end();
                renderer.begin(drawMat, GL20.GL_TRIANGLES);
            }
            colorOf(i, k, t);
            shape(i, k, rad);
            fan(px[i], py[i], pz[i]);
        }
        if (on) renderer.end();
    }

    private void fan(float cx, float cy, float cz) {
        float r = cr, g = cg, b = cb, a = ca;
        if (r < 0f) r = 0f;
        else if (r > 1f) r = 1f;
        if (g < 0f) g = 0f;
        else if (g > 1f) g = 1f;
        if (b < 0f) b = 0f;
        else if (b > 1f) b = 1f;
        if (a < 0f) a = 0f;
        else if (a > 1f) a = 1f;
        for (int s = 0; s < SEG; s++) {
            int n = s + 1;
            if (n == SEG) n = 0;
            float c0 = cos8[s], s0 = sin8[s];
            float c1 = cos8[n], s1 = sin8[n];
            renderer.color(r, g, b, a);
            renderer.vertex(cx, cy, cz);
            renderer.color(r, g, b, 0f);
            renderer.vertex(cx + elX * c0 + esX * s0, cy + elY * c0 + esY * s0, cz + elZ * c0 + esZ * s0);
            renderer.color(r, g, b, 0f);
            renderer.vertex(cx + elX * c1 + esX * s1, cy + elY * c1 + esY * s1, cz + elZ * c1 + esZ * s1);
        }
    }

    private void shape(int i, int k, float rad) {
        if (k == K_SPARKS || k == K_RAIN) {
            float spx = vx[i], spy = vy[i], spz = vz[i];
            float dot = spx * fwdX + spy * fwdY + spz * fwdZ;
            float lx = spx - fwdX * dot;
            float ly = spy - fwdY * dot;
            float lz = spz - fwdZ * dot;
            float pl = (float) Math.sqrt(lx * lx + ly * ly + lz * lz);
            if (pl > 0.02f) {
                float inv = 1f / pl;
                lx *= inv;
                ly *= inv;
                lz *= inv;
                float sxv = fwdY * lz - fwdZ * ly;
                float syv = fwdZ * lx - fwdX * lz;
                float szv = fwdX * ly - fwdY * lx;
                float sl = (float) Math.sqrt(sxv * sxv + syv * syv + szv * szv);
                if (sl > 1e-6f) {
                    sxv /= sl;
                    syv /= sl;
                    szv /= sl;
                    float speed = (float) Math.sqrt(spx * spx + spy * spy + spz * spz);
                    float halfL;
                    float halfS;
                    if (k == K_RAIN) {
                        halfL = rad * 1.5f + speed * 0.07f;
                        if (halfL < rad) halfL = rad;
                        if (halfL > 1.8f) halfL = 1.8f;
                        halfS = rad * 0.4f;
                    } else {
                        halfL = rad + speed * 0.045f;
                        if (halfL > 0.7f) halfL = 0.7f;
                        halfS = rad * 0.5f;
                    }
                    elX = lx * halfL;
                    elY = ly * halfL;
                    elZ = lz * halfL;
                    esX = sxv * halfS;
                    esY = syv * halfS;
                    esZ = szv * halfS;
                    return;
                }
            }
        }
        float angC = 1f, angS = 0f, radB = rad;
        if (k == K_LEAVES) {
            float ang = seed[i] + age[i] * 3.1f;
            angC = MathUtils.cos(ang);
            angS = MathUtils.sin(ang);
            radB = rad * 0.62f;
        }
        elX = (rightX * angC + upX * angS) * rad;
        elY = (rightY * angC + upY * angS) * rad;
        elZ = (rightZ * angC + upZ * angS) * rad;
        esX = (upX * angC - rightX * angS) * radB;
        esY = (upY * angC - rightY * angS) * radB;
        esZ = (upZ * angC - rightZ * angS) * radB;
    }

    private float radiusOf(int i, int k, float t) {
        float s = psize[i];
        float r;
        switch (k) {
            case K_FIRE:
                r = s * (0.65f + 0.95f * t);
                r *= 0.88f + 0.12f * MathUtils.sin(age[i] * 30f + seed[i]);
                break;
            case K_SMOKE:
                r = s * (0.5f + 2f * t);
                break;
            case K_FLASH:
                r = s * (1.1f + 0.65f * t);
                break;
            case K_DUST:
                r = s * (0.85f + 0.75f * t);
                break;
            case K_MAGIC:
                r = s * (0.85f + 0.25f * MathUtils.sin(age[i] * 9f + seed[i]));
                break;
            default:
                r = s;
                break;
        }
        if (r != r || r < 0f) return 0f;
        if (r > 40f) return 40f;
        return r;
    }

    private void colorOf(int i, int k, float t) {
        float u;
        switch (k) {
            case K_FIRE:
                if (t < 0.18f) {
                    u = t / 0.18f;
                    cr = 1f;
                    cg = 1f - 0.06f * u;
                    cb = 0.9f - 0.55f * u;
                } else if (t < 0.48f) {
                    u = (t - 0.18f) / 0.3f;
                    cr = 1f;
                    cg = 0.94f - 0.52f * u;
                    cb = 0.35f - 0.32f * u;
                } else {
                    u = (t - 0.48f) / 0.52f;
                    cr = 1f - 0.74f * u;
                    cg = 0.42f - 0.4f * u;
                    cb = 0.03f * (1f - u);
                }
                ca = t < 0.62f ? 0.95f : 0.95f * (1f - (t - 0.62f) / 0.38f);
                break;
            case K_SMOKE:
                u = 0.8f - 0.34f * t;
                cr = u;
                cg = u;
                cb = u + 0.02f;
                float fin = t < 0.12f ? t / 0.12f : 1f;
                ca = 0.4f * fin * (1f - t);
                break;
            case K_SPARKS:
                if (t < 0.22f) {
                    u = t / 0.22f;
                    cr = 1f;
                    cg = 0.98f - 0.18f * u;
                    cb = 0.8f - 0.55f * u;
                } else {
                    u = (t - 0.22f) / 0.78f;
                    cr = 1f;
                    cg = 0.8f - 0.62f * u;
                    cb = 0.25f * (1f - u);
                }
                ca = 1f - t;
                break;
            case K_SPLASH:
                cr = 0.84f - 0.2f * t;
                cg = 0.94f - 0.2f * t;
                cb = 1f;
                ca = 0.72f * (1f - t);
                break;
            case K_DUST:
                cr = 0.75f - 0.16f * t;
                cg = 0.63f - 0.14f * t;
                cb = 0.44f - 0.1f * t;
                ca = 0.48f * (1f - t);
                break;
            case K_SNOW:
                cr = 0.96f;
                cg = 0.98f;
                cb = 1f;
                ca = 0.9f * (t < 0.85f ? 1f : (1f - t) / 0.15f);
                break;
            case K_RAIN:
                cr = 0.62f;
                cg = 0.74f;
                cb = 0.86f;
                ca = 0.5f * (1f - 0.25f * t);
                break;
            case K_MAGIC:
                float h = seed[i];
                cr = 0.55f + 0.45f * MathUtils.sin(h + t * 5f);
                cg = 0.55f + 0.45f * MathUtils.sin(h + 2.1f + t * 5f);
                cb = 0.55f + 0.45f * MathUtils.sin(h + 4.2f + t * 5f);
                ca = 1f - t;
                break;
            case K_LEAVES:
                float j = 0.5f + 0.5f * MathUtils.sin(seed[i]);
                cr = (0.28f + 0.16f * j) * (1f - t) + 0.45f * t;
                cg = (0.52f + 0.16f * j) * (1f - t) + 0.3f * t;
                cb = 0.14f * (1f - t) + 0.08f * t;
                ca = t < 0.8f ? 0.92f : 0.92f * (1f - t) / 0.2f;
                break;
            default:
                cr = 1f;
                cg = 1f - 0.28f * t;
                cb = 0.92f - 0.7f * t;
                ca = (1f - t) * (1f - t);
                break;
        }
        if (ca < 0f) ca = 0f;
        if (ca > 1f) ca = 1f;
    }

    private void cameraAxes(Camera camera) {
        float dx = camera.direction.x;
        float dy = camera.direction.y;
        float dz = camera.direction.z;
        float dl = (float) Math.sqrt(dx * dx + dy * dy + dz * dz);
        if (dl < 1e-8f) {
            dx = 0f;
            dy = 0f;
            dz = -1f;
        } else {
            dx /= dl;
            dy /= dl;
            dz /= dl;
        }
        float ux = camera.up.x;
        float uy = camera.up.y;
        float uz = camera.up.z;
        float ul = (float) Math.sqrt(ux * ux + uy * uy + uz * uz);
        if (ul < 1e-8f) {
            ux = 0f;
            uy = 1f;
            uz = 0f;
        } else {
            ux /= ul;
            uy /= ul;
            uz /= ul;
        }
        float rx = dy * uz - dz * uy;
        float ry = dz * ux - dx * uz;
        float rz = dx * uy - dy * ux;
        float rl = (float) Math.sqrt(rx * rx + ry * ry + rz * rz);
        if (rl < 1e-6f) {
            if (Math.abs(dy) < 0.9f) {
                rx = dy;
                ry = -dx;
                rz = 0f;
            } else {
                rx = 0f;
                ry = dz;
                rz = -dy;
            }
            rl = (float) Math.sqrt(rx * rx + ry * ry + rz * rz);
            if (rl < 1e-6f) {
                rx = 1f;
                ry = 0f;
                rz = 0f;
                rl = 1f;
            }
        }
        rx /= rl;
        ry /= rl;
        rz /= rl;
        float bx = ry * dz - rz * dy;
        float by = rz * dx - rx * dz;
        float bz = rx * dy - ry * dx;
        float bl = (float) Math.sqrt(bx * bx + by * by + bz * bz);
        if (bl < 1e-6f) {
            bx = 0f;
            by = 1f;
            bz = 0f;
        } else {
            bx /= bl;
            by /= bl;
            bz /= bl;
        }
        rightX = rx;
        rightY = ry;
        rightZ = rz;
        upX = bx;
        upY = by;
        upZ = bz;
        fwdX = dx;
        fwdY = dy;
        fwdZ = dz;
    }

    private static boolean additiveKind(int k) {
        return k == K_FIRE || k == K_SPARKS || k == K_MAGIC || k == K_FLASH;
    }

    private static int kindOf(String kind) {
        if (kind == null) return K_SPARKS;
        switch (kind) {
            case FIRE: return K_FIRE;
            case SMOKE: return K_SMOKE;
            case SPARKS: return K_SPARKS;
            case SPLASH: return K_SPLASH;
            case DUST: return K_DUST;
            case SNOW: return K_SNOW;
            case RAIN: return K_RAIN;
            case MAGIC: return K_MAGIC;
            case BOOM: return K_BOOM;
            case LEAVES: return K_LEAVES;
            default: return K_SPARKS;
        }
    }

    private boolean srcOk(int source) {
        return px != null && source >= 0 && source < SRC && son[source];
    }

    private static float span(float a, float b) {
        float v = MathUtils.random(a, b);
        if (v != v || v == Float.POSITIVE_INFINITY || v == Float.NEGATIVE_INFINITY || v < 0.05f) return 0.05f;
        return v;
    }

    private static float fixScale(float s) {
        if (s != s || s == Float.POSITIVE_INFINITY || s == Float.NEGATIVE_INFINITY) return 1f;
        if (s < 0f) s = -s;
        if (s > 100f) s = 100f;
        return s;
    }

    private static float fixPos(float v) {
        if (v != v || v == Float.POSITIVE_INFINITY || v == Float.NEGATIVE_INFINITY) return 0f;
        if (v > 1e5f) return 1e5f;
        if (v < -1e5f) return -1e5f;
        return v;
    }

    private static float fixExtent(float v) {
        if (v != v || v == Float.POSITIVE_INFINITY || v == Float.NEGATIVE_INFINITY) return 0f;
        if (v < 0f) v = -v;
        if (v > 1000f) v = 1000f;
        return v;
    }

    private static float fixRate(float r) {
        if (r != r || r == Float.POSITIVE_INFINITY || r == Float.NEGATIVE_INFINITY || r < 0f) return 0f;
        if (r > 4000f) return 4000f;
        return r;
    }

    private static boolean badNum(float v) {
        return v != v || v > 1e5f || v < -1e5f;
    }
}
";
        public const string Cloth = @"import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.graphics.Camera;
import com.badlogic.gdx.graphics.GL20;
import com.badlogic.gdx.graphics.OrthographicCamera;
import com.badlogic.gdx.graphics.glutils.ImmediateModeRenderer20;
import com.badlogic.gdx.math.MathUtils;

// Ткань из точек и связей (Верле), одна и та же для 2D и 3D.
public class Cloth {
    public float windX, windY, windZ; // ветер, м/с; порывы добавляются внутри
    public float gravity = -10f;
    public float floor = Float.NaN; // пол по Y, NaN — нет пола
    public boolean flat; // true: вся ткань в плоскости z = 0
    public float tear = 0f; // во сколько раз связь длиннее покоя рвётся; 0 — не рвётся

    private static final int MAX_VERTS = 8192;
    private static final float STEP = 1f / 60f;
    private static final float DAMP = 0.99f;
    private static final float MAX_SPEED = 20f;
    private static final float MAX_SNAP = 10f;
    private static final float STIFF = 1f;
    private static final float SHEAR = 0.55f;
    private static final float BEND = 0.22f;
    private static final float RIBBON = 0.03f;
    private static final float SUN_X = 0.26726124f;
    private static final float SUN_Y = 0.80178373f;
    private static final float SUN_Z = 0.5345225f;
    private static final int KH = 0, KV = 1, KD1 = 2, KD2 = 3;

    private final int cols, rows, n;
    private final float[] px, py, pz, ox, oy, oz, qx, qy, qz, fx, fy, fz;
    private final byte[] pinned;
    private final int[] ca, cb, cslot;
    private final float[] crest, cstiff;
    private final byte[] calive, ckind;
    private final byte[] aliveH, aliveV, aliveD1, aliveD2;
    private final float[] ballX = new float[8], ballY = new float[8], ballZ = new float[8], ballR = new float[8];
    private int ncon, nStruct, nDiagEnd;
    private float cr1 = 0.75f, cg1 = 0.12f, cb1 = 0.14f, cr2 = 0.92f, cg2 = 0.90f, cb2 = 0.86f;
    private float acc, time, phase1, phase2, phase3;
    private ImmediateModeRenderer20 renderer;
    private boolean batch;

    // Своя сетка до 32x32: (x, y) — верхний левый угол, ткань вправо и вниз.
    public Cloth(int cols, int rows, float x, float y, float z, float w, float h) {
        this.cols = clampCount(cols);
        this.rows = clampCount(rows);
        n = this.cols * this.rows;
        px = new float[n];
        py = new float[n];
        pz = new float[n];
        ox = new float[n];
        oy = new float[n];
        oz = new float[n];
        qx = new float[n];
        qy = new float[n];
        qz = new float[n];
        fx = new float[n];
        fy = new float[n];
        fz = new float[n];
        pinned = new byte[n];
        int hN = this.cols > 1 ? (this.cols - 1) * this.rows : 0;
        int vN = this.rows > 1 ? this.cols * (this.rows - 1) : 0;
        int dN = this.cols > 1 && this.rows > 1 ? (this.cols - 1) * (this.rows - 1) : 0;
        int bH = this.cols > 2 ? (this.cols - 2) * this.rows : 0;
        int bV = this.rows > 2 ? this.cols * (this.rows - 2) : 0;
        int max = hN + vN + dN * 2 + bH + bV;
        ca = new int[max];
        cb = new int[max];
        cslot = new int[max];
        crest = new float[max];
        cstiff = new float[max];
        calive = new byte[max];
        ckind = new byte[max];
        aliveH = new byte[hN];
        aliveV = new byte[vN];
        aliveD1 = new byte[dN];
        aliveD2 = new byte[dN];
        place(coord(x), coord(y), coord(z), sizeOf(w), sizeOf(h));
        buildLinks();
        phase1 = MathUtils.random(6.2831855f);
        phase2 = MathUtils.random(6.2831855f);
        phase3 = MathUtils.random(6.2831855f);
    }

    // Флаг на древке: закреплён левый край, (x, y) — верхний левый угол.
    public static Cloth flag(float x, float y, float z, float w, float h) {
        Cloth cloth = new Cloth(segments(w, 0.16f), segments(h, 0.16f), x, y, z, w, h);
        for (int r = 0; r < cloth.rows; r++) cloth.pin(0, r, true);
        return cloth;
    }

    // Занавеска: верх закреплён в нескольких точках.
    public static Cloth curtain(float x, float y, float z, float w, float h) {
        Cloth cloth = new Cloth(segments(w, 0.16f), segments(h, 0.16f), x, y, z, w, h);
        for (int c = 0; c < cloth.cols; c++) {
            if (c == 0 || c == cloth.cols - 1 || (c & 1) == 0) cloth.pin(c, 0, true);
        }
        return cloth;
    }

    // Плащ: закреплены два верхних угла, их двигает игра через hold.
    public static Cloth cape(float w, float h) {
        Cloth cloth = new Cloth(segments(w, 0.14f), segments(h, 0.14f), 0f, 0f, 0f, w, h);
        cloth.pin(0, 0, true);
        cloth.pin(cloth.cols - 1, 0, true);
        return cloth;
    }

    // Верёвка вниз от (x, y, z), закреплено начало.
    public static Cloth rope(float x, float y, float z, float length) {
        x = coord(x);
        y = coord(y);
        z = coord(z);
        length = sizeOf(length);
        int count = segments(length, 0.12f);
        Cloth cloth = new Cloth(count, 1, x, y, z, 0f, 0f);
        float step = count > 1 ? length / (count - 1) : 0f;
        for (int i = 0; i < count; i++) {
            cloth.px[i] = x;
            cloth.py[i] = y - step * i;
            cloth.pz[i] = z;
            cloth.ox[i] = x;
            cloth.oy[i] = cloth.py[i];
            cloth.oz[i] = z;
        }
        cloth.buildLinks();
        cloth.pin(0, 0, true);
        return cloth;
    }

    // Два цвета вертикальных полос.
    public void colors(float r1, float g1, float b1, float r2, float g2, float b2) {
        cr1 = color(r1);
        cg1 = color(g1);
        cb1 = color(b1);
        cr2 = color(r2);
        cg2 = color(g2);
        cb2 = color(b2);
    }

    // Создаёт рисовальщик. Вызывать, когда уже есть OpenGL.
    public void create() {
        if (renderer == null) renderer = new ImmediateModeRenderer20(MAX_VERTS, false, true, 0);
    }

    // Закрепляет или отпускает точку.
    public void pin(int col, int row, boolean on) {
        int i = id(col, row);
        if (i < 0) return;
        pinned[i] = on ? (byte) 1 : 0;
        if (on) {
            ox[i] = px[i];
            oy[i] = py[i];
            oz[i] = pz[i];
        }
    }

    // Ставит точку (плечо). Большой скачок не оставляет огромную скорость.
    public void hold(int col, int row, float x, float y, float z) {
        int i = id(col, row);
        if (i < 0) return;
        x = coord(x);
        y = coord(y);
        z = flat ? 0f : coord(z);
        float dx = x - px[i];
        float dy = y - py[i];
        float dz = z - pz[i];
        if (dx * dx + dy * dy + dz * dz > 4f) {
            ox[i] = x;
            oy[i] = y;
            oz[i] = z;
        } else {
            ox[i] = px[i];
            oy[i] = py[i];
            oz[i] = pz[i];
        }
        px[i] = x;
        py[i] = y;
        pz[i] = z;
    }

    // Шар или круг, который раздвигает ткань. r <= 0 убирает. index от 0 до 7.
    public void ball(int index, float x, float y, float z, float r) {
        if (index < 0 || index > 7) return;
        if (!Float.isFinite(r) || r <= 0f) {
            ballR[index] = 0f;
            return;
        }
        if (r > 100f) r = 100f;
        ballX[index] = coord(x);
        ballY[index] = coord(y);
        ballZ[index] = flat ? 0f : coord(z);
        ballR[index] = r;
    }

    // Добавляет скорость точкам в радиусе.
    public void push(float x, float y, float z, float r, float vx, float vy, float vz) {
        if (!Float.isFinite(r) || r <= 0f) return;
        x = coord(x);
        y = coord(y);
        z = flat ? 0f : coord(z);
        vx = vel(vx);
        vy = vel(vy);
        vz = flat ? 0f : vel(vz);
        float r2 = r * r;
        float scale = STEP;
        for (int i = 0; i < n; i++) {
            if (pinned[i] != 0) continue;
            float dx = px[i] - x;
            float dy = py[i] - y;
            float dz = flat ? 0f : pz[i] - z;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 > r2) continue;
            float dist = (float) Math.sqrt(d2);
            float inf = 1f - dist / r;
            ox[i] -= vx * scale * inf;
            oy[i] -= vy * scale * inf;
            if (!flat) oz[i] -= vz * scale * inf;
        }
    }

    // Рвёт связи в радиусе. true, если что-то разрезано.
    public boolean cut(float x, float y, float z, float r) {
        if (!Float.isFinite(r) || r <= 0f) return false;
        x = coord(x);
        y = coord(y);
        z = flat ? 0f : coord(z);
        float r2 = r * r;
        boolean hit = false;
        for (int k = 0; k < ncon; k++) {
            if (calive[k] == 0) continue;
            if (!near(k, x, y, z, r2)) continue;
            kill(k);
            hit = true;
        }
        return hit;
    }

    // Координата X точки.
    public float x(int col, int row) {
        int i = id(col, row);
        return i < 0 ? 0f : px[i];
    }

    // Координата Y точки.
    public float y(int col, int row) {
        int i = id(col, row);
        return i < 0 ? 0f : py[i];
    }

    // Координата Z точки.
    public float z(int col, int row) {
        int i = id(col, row);
        return i < 0 ? 0f : pz[i];
    }

    // Шаг физики без OpenGL. dt копится и считается кусками по 1/60.
    public void step(float dt) {
        if (!Float.isFinite(dt) || dt < 0f) dt = 0f;
        if (dt > 0.05f) dt = 0.05f;
        acc += dt;
        if (!Float.isFinite(acc) || acc < 0f) acc = 0f;
        int guard = 0;
        while (acc >= STEP && guard < 4) {
            substep(STEP);
            acc -= STEP;
            guard++;
        }
    }

    // Рисует ткань или ленту верёвки. Смещение и свет только из уже посчитанных точек.
    public void draw(Camera camera) {
        if (renderer == null || camera == null) return;
        GL20 gl = Gdx.gl;
        boolean depthWas = gl.glIsEnabled(GL20.GL_DEPTH_TEST);
        boolean cullWas = gl.glIsEnabled(GL20.GL_CULL_FACE);
        gl.glEnable(GL20.GL_BLEND);
        gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
        gl.glDisable(GL20.GL_CULL_FACE);
        if (camera instanceof OrthographicCamera) gl.glDisable(GL20.GL_DEPTH_TEST);
        else {
            gl.glEnable(GL20.GL_DEPTH_TEST);
            gl.glDepthMask(true);
        }
        batch = false;
        try {
            if (cols < 2 || rows < 2) drawRibbon(camera);
            else drawGrid(camera);
        } finally {
            if (batch) renderer.end();
            batch = false;
            gl.glDisable(GL20.GL_BLEND);
            gl.glDepthMask(true);
            gl.glBlendFunc(GL20.GL_SRC_ALPHA, GL20.GL_ONE_MINUS_SRC_ALPHA);
            if (cullWas) gl.glEnable(GL20.GL_CULL_FACE);
            else gl.glDisable(GL20.GL_CULL_FACE);
            if (depthWas) gl.glEnable(GL20.GL_DEPTH_TEST);
            else gl.glDisable(GL20.GL_DEPTH_TEST);
        }
    }

    // Освобождает рисовальщик.
    public void dispose() {
        if (renderer != null) {
            renderer.dispose();
            renderer = null;
        }
    }

    private void substep(float dt) {
        time += dt;
        if (time > 10000f) time -= 10000f;
        if (flat) {
            for (int i = 0; i < n; i++) {
                pz[i] = 0f;
                oz[i] = 0f;
            }
        }
        float wx = finite(windX);
        float wy = finite(windY);
        float wz = flat ? 0f : finite(windZ);
        float s1 = (float) Math.sin(time * 1.9f + phase1);
        float s2 = (float) Math.sin(time * 3.7f + phase2);
        float s3 = (float) Math.sin(time * 0.85f + phase3);
        float gust = 1f + 0.34f * s1 + 0.16f * s2;
        wx *= gust;
        wy *= gust;
        wz *= gust;
        if (!flat) {
            float side = (Math.abs(finite(windX)) + Math.abs(finite(windY))) * (0.42f * s1 + 0.12f * s3);
            wz += side;
        }
        float axw = windAcc(wx);
        float ayw = windAcc(wy);
        float azw = windAcc(wz);
        float g = finite(gravity);
        if (g > 200f) g = 200f;
        if (g < -200f) g = -200f;
        baseForces(g, axw, ayw, azw);
        if (!flat && cols > 1 && rows > 1) addTriangleWind(wx, wy, wz);
        integrate(dt);
        float tearLim = tear;
        if (!Float.isFinite(tearLim) || tearLim <= 0f) tearLim = 0f;
        for (int it = 0; it < 8; it++) {
            solveRange(0, nStruct, tearLim);
            solveRange(nStruct, nDiagEnd, tearLim);
            solveRange(nDiagEnd, ncon, tearLim);
            collideBalls();
            collideFloor();
        }
        solveRange(0, nStruct, tearLim);
        collideBalls();
        collideFloor();
        solveRange(0, nStruct, tearLim);
        collideBalls();
        collideFloor();
        for (int i = 0; i < n; i++) finishPoint(i, dt);
    }

    private void baseForces(float g, float axw, float ayw, float azw) {
        float horiz = (float) Math.sqrt(axw * axw + ayw * ayw);
        float inv = horiz > 1e-4f ? 1f / horiz : 0f;
        float perpX = -ayw * inv;
        float perpY = axw * inv;
        float swing = flat ? .55f + horiz * 1.1f : .55f; // в 2D складки видны только по изгибу
        for (int r = 0; r < rows; r++) {
            float ry = rows > 1 ? (float) r / (rows - 1) : 0f;
            for (int c = 0; c < cols; c++) {
                int i = r * cols + c;
                if (pinned[i] != 0) {
                    fx[i] = 0f;
                    fy[i] = 0f;
                    fz[i] = 0f;
                    continue;
                }
                float edge = cols > 1 ? (float) c / (cols - 1) : ry;
                if (ry > edge) edge = ry;
                float amp = 0.25f + 0.75f * edge;
                float wave = (float) Math.sin(time * 5.1f + c * 0.8f + r * 0.33f + phase1);
                float wave2 = (float) Math.sin(time * 2.6f + c * 0.41f - r * 0.55f + phase2);
                fx[i] = axw * (0.4f + 0.8f * edge) + perpX * wave * swing * amp;
                fy[i] = ayw * (0.4f + 0.8f * edge) + perpY * wave * swing * amp + g;
                if (flat) fz[i] = 0f;
                else fz[i] = azw * (0.4f + 0.8f * edge) + wave2 * horiz * 0.45f * amp;
            }
        }
    }

    private void addTriangleWind(float wx, float wy, float wz) {
        int cw = cols - 1;
        for (int r = 0; r < rows - 1; r++) {
            for (int c = 0; c < cw; c++) {
                int cell = r * cw + c;
                if (aliveH[r * cw + c] == 0 || aliveH[(r + 1) * cw + c] == 0) continue;
                if (aliveV[r * cols + c] == 0 || aliveV[r * cols + c + 1] == 0) continue;
                int i00 = r * cols + c;
                int i10 = i00 + 1;
                int i01 = i00 + cols;
                int i11 = i01 + 1;
                float ripple = 1f + 0.32f * (float) Math.sin(time * 4.4f + c * 0.83f + r * 0.47f + phase3);
                if (aliveD1[cell] != 0) pushTri(i00, i10, i01, wx, wy, wz, ripple);
                if (aliveD2[cell] != 0) pushTri(i10, i11, i01, wx, wy, wz, ripple);
            }
        }
    }

    private void pushTri(int i0, int i1, int i2, float wx, float wy, float wz, float ripple) {
        float ex = px[i1] - px[i0];
        float ey = py[i1] - py[i0];
        float ez = pz[i1] - pz[i0];
        float bx = px[i2] - px[i0];
        float by = py[i2] - py[i0];
        float bz = pz[i2] - pz[i0];
        float nx = ey * bz - ez * by;
        float ny = ez * bx - ex * bz;
        float nz = ex * by - ey * bx;
        float nl = (float) Math.sqrt(nx * nx + ny * ny + nz * nz);
        if (nl < 1e-8f) return;
        float inv = 1f / nl;
        nx *= inv;
        ny *= inv;
        nz *= inv;
        float wn = nx * wx + ny * wy + nz * wz;
        float q = wn * Math.abs(wn) * 0.02f * ripple;
        if (q > 40f) q = 40f;
        if (q < -40f) q = -40f;
        q *= 0.34f;
        float ax = nx * q;
        float ay = ny * q;
        float az = nz * q;
        if (pinned[i0] == 0) {
            fx[i0] += ax;
            fy[i0] += ay;
            fz[i0] += az;
        }
        if (pinned[i1] == 0) {
            fx[i1] += ax;
            fy[i1] += ay;
            fz[i1] += az;
        }
        if (pinned[i2] == 0) {
            fx[i2] += ax;
            fy[i2] += ay;
            fz[i2] += az;
        }
    }

    private void integrate(float dt) {
        float dt2 = dt * dt;
        float maxV2 = MAX_SPEED * MAX_SPEED;
        for (int i = 0; i < n; i++) {
            if (pinned[i] != 0) {
                if (flat) {
                    pz[i] = 0f;
                    oz[i] = 0f;
                }
                qx[i] = px[i];
                qy[i] = py[i];
                qz[i] = pz[i];
                continue;
            }
            float vx = (px[i] - ox[i]) * DAMP;
            float vy = (py[i] - oy[i]) * DAMP;
            float vz = flat ? 0f : (pz[i] - oz[i]) * DAMP;
            float v2 = vx * vx + vy * vy + vz * vz;
            if (v2 > maxV2) {
                float s = MAX_SPEED / (float) Math.sqrt(v2);
                vx *= s;
                vy *= s;
                vz *= s;
            }
            if (!Float.isFinite(vx)) vx = 0f;
            if (!Float.isFinite(vy)) vy = 0f;
            if (!Float.isFinite(vz)) vz = 0f;
            ox[i] = px[i];
            oy[i] = py[i];
            oz[i] = pz[i];
            px[i] = ox[i] + vx + fx[i] * dt2;
            py[i] = oy[i] + vy + fy[i] * dt2;
            pz[i] = flat ? 0f : oz[i] + vz + fz[i] * dt2;
            qx[i] = px[i];
            qy[i] = py[i];
            qz[i] = pz[i];
        }
    }

    private void solveRange(int from, int to, float tearLim) {
        for (int k = from; k < to; k++) solve(k, tearLim);
    }

    private void solve(int k, float tearLim) {
        if (calive[k] == 0) return;
        int a = ca[k];
        int b = cb[k];
        float dx = px[b] - px[a];
        float dy = py[b] - py[a];
        float dz = pz[b] - pz[a];
        float len2 = dx * dx + dy * dy + dz * dz;
        if (!(len2 > 1e-12f)) return;
        float len = (float) Math.sqrt(len2);
        float rest = crest[k];
        if (tearLim > 0f && len > rest * tearLim) {
            kill(k);
            return;
        }
        float wa = pinned[a] == 0 ? 1f : 0f;
        float wb = pinned[b] == 0 ? 1f : 0f;
        float sum = wa + wb;
        if (sum == 0f) return;
        float gap = (len - rest) * cstiff[k];
        if (gap > 2f) gap = 2f;
        if (gap < -2f) gap = -2f;
        if (!Float.isFinite(gap)) return;
        float f = (gap / len) / sum;
        float mx = dx * f;
        float my = dy * f;
        float mz = dz * f;
        if (wa != 0f) {
            px[a] += mx;
            py[a] += my;
            pz[a] += mz;
        }
        if (wb != 0f) {
            px[b] -= mx;
            py[b] -= my;
            pz[b] -= mz;
        }
        if (flat) {
            pz[a] = 0f;
            pz[b] = 0f;
        }
    }

    private void collideBalls() {
        for (int b = 0; b < 8; b++) {
            float r = ballR[b];
            if (r <= 0f) continue;
            float bx = ballX[b];
            float by = ballY[b];
            float bz = ballZ[b];
            float r2 = r * r;
            for (int i = 0; i < n; i++) {
                if (pinned[i] != 0) continue;
                float dx = px[i] - bx;
                float dy = py[i] - by;
                float dz = flat ? 0f : pz[i] - bz;
                float d2 = dx * dx + dy * dy + dz * dz;
                if (d2 >= r2) continue;
                if (!(d2 > 1e-12f)) {
                    px[i] = bx + r;
                    py[i] = by;
                    if (!flat) pz[i] = bz;
                    continue;
                }
                float dist = (float) Math.sqrt(d2);
                float k = (r - dist) / dist;
                px[i] += dx * k;
                py[i] += dy * k;
                if (!flat) pz[i] += dz * k;
            }
        }
    }

    private void collideFloor() {
        float f = floor;
        if (!Float.isFinite(f)) return;
        for (int i = 0; i < n; i++) {
            if (pinned[i] != 0) continue;
            if (py[i] < f) py[i] = f;
        }
    }

    private void finishPoint(int i, float dt) {
        if (pinned[i] != 0) {
            if (flat) {
                pz[i] = 0f;
                oz[i] = 0f;
            }
            return;
        }
        float cx = px[i] - qx[i];
        float cy = py[i] - qy[i];
        float cz = pz[i] - qz[i];
        float maxC = MAX_SNAP * dt;
        float c2 = cx * cx + cy * cy + cz * cz;
        if (c2 > maxC * maxC && c2 > 0f) {
            float s = maxC / (float) Math.sqrt(c2);
            cx *= s;
            cy *= s;
            cz *= s;
        }
        float vx = qx[i] - ox[i] + cx;
        float vy = qy[i] - oy[i] + cy;
        float vz = flat ? 0f : qz[i] - oz[i] + cz;
        float maxV2 = MAX_SPEED * MAX_SPEED;
        float v2 = vx * vx + vy * vy + vz * vz;
        if (v2 > maxV2) {
            float s = MAX_SPEED / (float) Math.sqrt(v2);
            vx *= s;
            vy *= s;
            vz *= s;
        }
        if (!Float.isFinite(vx) || !Float.isFinite(vy) || !Float.isFinite(vz)
                || !Float.isFinite(px[i]) || !Float.isFinite(py[i]) || !Float.isFinite(pz[i])
                || px[i] > 1e5f || px[i] < -1e5f || py[i] > 1e5f || py[i] < -1e5f
                || pz[i] > 1e5f || pz[i] < -1e5f) {
            px[i] = 0f;
            py[i] = 0f;
            pz[i] = 0f;
            ox[i] = 0f;
            oy[i] = 0f;
            oz[i] = 0f;
            return;
        }
        ox[i] = px[i] - vx;
        oy[i] = py[i] - vy;
        oz[i] = flat ? 0f : pz[i] - vz;
        if (flat) pz[i] = 0f;
        float f = floor;
        if (Float.isFinite(f) && py[i] <= f) {
            py[i] = f;
            if (oy[i] > py[i]) oy[i] = py[i];
        }
    }

    private void place(float x, float y, float z, float w, float h) {
        float sx = cols > 1 ? w / (cols - 1) : 0f;
        float sy = rows > 1 ? h / (rows - 1) : 0f;
        for (int r = 0; r < rows; r++) {
            for (int c = 0; c < cols; c++) {
                int i = r * cols + c;
                px[i] = x + sx * c;
                py[i] = y - sy * r;
                pz[i] = z;
                ox[i] = px[i];
                oy[i] = py[i];
                oz[i] = pz[i];
            }
        }
    }

    private void buildLinks() {
        ncon = 0;
        for (int i = 0; i < aliveH.length; i++) aliveH[i] = 0;
        for (int i = 0; i < aliveV.length; i++) aliveV[i] = 0;
        for (int i = 0; i < aliveD1.length; i++) {
            aliveD1[i] = 0;
            aliveD2[i] = 0;
        }
        if (cols > 1) {
            for (int r = 0; r < rows; r++) {
                for (int c = 0; c < cols - 1; c++) {
                    addLink(r * cols + c, r * cols + c + 1, STIFF, KH, r * (cols - 1) + c);
                }
            }
        }
        if (rows > 1) {
            for (int r = 0; r < rows - 1; r++) {
                for (int c = 0; c < cols; c++) {
                    addLink(r * cols + c, (r + 1) * cols + c, STIFF, KV, r * cols + c);
                }
            }
        }
        nStruct = ncon;
        if (cols > 1 && rows > 1) {
            int cw = cols - 1;
            for (int r = 0; r < rows - 1; r++) {
                for (int c = 0; c < cw; c++) {
                    int slot = r * cw + c;
                    addLink(r * cols + c, (r + 1) * cols + c + 1, SHEAR, KD1, slot);
                    addLink(r * cols + c + 1, (r + 1) * cols + c, SHEAR, KD2, slot);
                }
            }
        }
        nDiagEnd = ncon;
        if (cols > 2) {
            for (int r = 0; r < rows; r++) {
                for (int c = 0; c < cols - 2; c++) {
                    addLink(r * cols + c, r * cols + c + 2, BEND, -1, -1);
                }
            }
        }
        if (rows > 2) {
            for (int r = 0; r < rows - 2; r++) {
                for (int c = 0; c < cols; c++) {
                    addLink(r * cols + c, (r + 2) * cols + c, BEND, -1, -1);
                }
            }
        }
    }

    private void addLink(int a, int b, float stiff, int kind, int slot) {
        float dx = px[b] - px[a];
        float dy = py[b] - py[a];
        float dz = pz[b] - pz[a];
        float rest = (float) Math.sqrt(dx * dx + dy * dy + dz * dz);
        ca[ncon] = a;
        cb[ncon] = b;
        crest[ncon] = rest;
        cstiff[ncon] = stiff;
        calive[ncon] = 1;
        ckind[ncon] = (byte) kind;
        cslot[ncon] = slot;
        if (kind == KH) aliveH[slot] = 1;
        else if (kind == KV) aliveV[slot] = 1;
        else if (kind == KD1) aliveD1[slot] = 1;
        else if (kind == KD2) aliveD2[slot] = 1;
        ncon++;
    }

    private void kill(int k) {
        calive[k] = 0;
        int slot = cslot[k];
        if (slot < 0) return;
        byte kind = ckind[k];
        if (kind == KH) aliveH[slot] = 0;
        else if (kind == KV) aliveV[slot] = 0;
        else if (kind == KD1) aliveD1[slot] = 0;
        else if (kind == KD2) aliveD2[slot] = 0;
    }

    private boolean near(int k, float x, float y, float z, float r2) {
        int a = ca[k];
        int b = cb[k];
        float abx = px[b] - px[a];
        float aby = py[b] - py[a];
        float abz = pz[b] - pz[a];
        float apx = x - px[a];
        float apy = y - py[a];
        float apz = z - pz[a];
        float ab2 = abx * abx + aby * aby + abz * abz;
        float t = 0f;
        if (ab2 > 1e-12f) {
            t = (apx * abx + apy * aby + apz * abz) / ab2;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;
        }
        float cx = px[a] + abx * t - x;
        float cy = py[a] + aby * t - y;
        float cz = pz[a] + abz * t - z;
        return cx * cx + cy * cy + cz * cz <= r2;
    }

    private void drawGrid(Camera camera) {
        int cw = cols - 1;
        for (int r = 0; r < rows - 1; r++) {
            for (int c = 0; c < cw; c++) {
                int cell = r * cw + c;
                if (aliveH[r * cw + c] == 0 || aliveH[(r + 1) * cw + c] == 0) continue;
                if (aliveV[r * cols + c] == 0 || aliveV[r * cols + c + 1] == 0) continue;
                if (aliveD1[cell] == 0 || aliveD2[cell] == 0) continue;
                int i00 = r * cols + c;
                int i10 = i00 + 1;
                int i01 = i00 + cols;
                int i11 = i01 + 1;
                if (flat) {
                    ensure(camera, 6);
                    putFold(i00, c, r);
                    putFold(i10, c + 1, r);
                    putFold(i01, c, r + 1);
                    putFold(i10, c + 1, r);
                    putFold(i11, c + 1, r + 1);
                    putFold(i01, c, r + 1);
                } else {
                    shadeTri(camera, i00, i10, i01);
                    shadeTri(camera, i10, i11, i01);
                }
            }
        }
    }

    private void shadeTri(Camera camera, int i0, int i1, int i2) {
        float ex = px[i1] - px[i0];
        float ey = py[i1] - py[i0];
        float ez = pz[i1] - pz[i0];
        float bx = px[i2] - px[i0];
        float by = py[i2] - py[i0];
        float bz = pz[i2] - pz[i0];
        float nx = ey * bz - ez * by;
        float ny = ez * bx - ex * bz;
        float nz = ex * by - ey * bx;
        float nl = (float) Math.sqrt(nx * nx + ny * ny + nz * nz);
        float light = 0.72f;
        if (nl > 1e-8f) {
            float nd = (nx * SUN_X + ny * SUN_Y + nz * SUN_Z) / nl;
            if (nd < 0f) nd = -nd;
            light = 0.36f + 0.64f * nd;
        }
        ensure(camera, 3);
        put(i0, light);
        put(i1, light);
        put(i2, light);
    }

    private void drawRibbon(Camera camera) {
        if (rows == 1 && cols >= 2) {
            for (int c = 0; c < cols - 1; c++) {
                if (aliveH[c] == 0) continue;
                ribbon(camera, c, c + 1);
            }
        } else if (cols == 1 && rows >= 2) {
            for (int r = 0; r < rows - 1; r++) {
                if (aliveV[r] == 0) continue;
                ribbon(camera, r * cols, (r + 1) * cols);
            }
        }
    }

    private void ribbon(Camera camera, int a, int b) {
        float x1 = px[a], y1 = py[a], z1 = pz[a];
        float x2 = px[b], y2 = py[b], z2 = pz[b];
        float dx = x2 - x1, dy = y2 - y1, dz = z2 - z1;
        float vx = camera.direction.x, vy = camera.direction.y, vz = camera.direction.z;
        float sx = dy * vz - dz * vy;
        float sy = dz * vx - dx * vz;
        float sz = dx * vy - dy * vx;
        float sl2 = sx * sx + sy * sy + sz * sz;
        if (!(sl2 > 1e-10f)) {
            vx = camera.up.x;
            vy = camera.up.y;
            vz = camera.up.z;
            sx = dy * vz - dz * vy;
            sy = dz * vx - dx * vz;
            sz = dx * vy - dy * vx;
            sl2 = sx * sx + sy * sy + sz * sz;
            if (!(sl2 > 1e-10f)) {
                sx = RIBBON;
                sy = 0f;
                sz = 0f;
                sl2 = RIBBON * RIBBON;
            }
        }
        float inv = RIBBON / (float) Math.sqrt(sl2);
        sx *= inv;
        sy *= inv;
        sz *= inv;
        float nx = dy * sz - dz * sy;
        float ny = dz * sx - dx * sz;
        float nz = dx * sy - dy * sx;
        float nl = (float) Math.sqrt(nx * nx + ny * ny + nz * nz);
        float light = 0.75f;
        if (nl > 1e-8f) {
            float nd = (nx * SUN_X + ny * SUN_Y + nz * SUN_Z) / nl;
            if (nd < 0f) nd = -nd;
            light = 0.4f + 0.6f * nd;
        }
        ensure(camera, 6);
        putAt(a, x1 + sx, y1 + sy, z1 + sz, light);
        putAt(b, x2 + sx, y2 + sy, z2 + sz, light);
        putAt(a, x1 - sx, y1 - sy, z1 - sz, light);
        putAt(a, x1 - sx, y1 - sy, z1 - sz, light);
        putAt(b, x2 + sx, y2 + sy, z2 + sz, light);
        putAt(b, x2 - sx, y2 - sy, z2 - sz, light);
    }

    private void putFold(int i, int c, int r) {
        int il = c > 0 ? i - 1 : i;
        int ir = c + 1 < cols ? i + 1 : i;
        int iu = r > 0 ? i - cols : i;
        int idn = r + 1 < rows ? i + cols : i;
        float hx = px[ir] - px[il];
        float hy = py[ir] - py[il];
        float vx = px[idn] - px[iu];
        float vy = py[idn] - py[iu];
        float hl = (float) Math.sqrt(hx * hx + hy * hy);
        float vl = (float) Math.sqrt(vx * vx + vy * vy);
        float h = hl > 1e-6f ? hx / hl : 1f;
        float v = vl > 1e-6f ? vy / vl : -1f;
        float light = 0.36f + 0.4f * Math.abs(h) + 0.24f * Math.abs(v);
        if (light > 1f) light = 1f;
        put(i, light);
    }

    private void put(int i, float light) {
        if (flat) { // в 2D складок не видно: полотно волнуется вдоль ветра только на картинке
            int c = i % cols, r = i / cols;
            float wind = Math.min(1f, (Math.abs(finite(windX)) + Math.abs(finite(windY))) / 9f), along = cols > 1 ? (float) c / (cols - 1) : 0f, down = rows > 1 ? (float) r / (rows - 1) : 0f;
            float free = Math.min(1f, (px[i] - px[0]) * (px[i] - px[0]) + (py[i] - py[0]) * (py[i] - py[0]));
            boolean side = pinned[(rows - 1) * cols] != 0; // закреплён левый край: флаг
            float reach = (side ? along : down) * free * wind, wave = (float) Math.sin(time * 7f - (side ? c * 0.75f : r * 0.6f) + (side ? r * 0.12f : c * 0.25f));
            float size = side ? Math.abs(py[(rows - 1) * cols] - py[0]) * 0.09f : 0.12f;
            light *= 1f - 0.22f * reach + 0.22f * reach * (float) Math.cos(time * 7f - (side ? c * 0.75f : r * 0.6f));
            putAt(i, px[i] + (side ? 0f : wave * reach * size), py[i] + (side ? wave * reach * size : 0f), pz[i], light);
            return;
        }
        putAt(i, px[i], py[i], pz[i], light);
    }

    private void putAt(int i, float x, float y, float z, float light) {
        float r, g, b;
        if ((i % cols & 1) == 0) {
            r = cr1 * light;
            g = cg1 * light;
            b = cb1 * light;
        } else {
            r = cr2 * light;
            g = cg2 * light;
            b = cb2 * light;
        }
        renderer.color(r, g, b, 1f);
        renderer.vertex(x, y, z);
    }

    private void ensure(Camera camera, int need) {
        if (!batch) {
            renderer.begin(camera.combined, GL20.GL_TRIANGLES);
            batch = true;
            return;
        }
        if (renderer.getNumVertices() + need > renderer.getMaxVertices()) {
            renderer.end();
            renderer.begin(camera.combined, GL20.GL_TRIANGLES);
        }
    }

    private int id(int c, int r) {
        if (c < 0 || r < 0 || c >= cols || r >= rows) return -1;
        return r * cols + c;
    }

    private static int clampCount(int v) {
        if (v < 1) return 1;
        if (v > 32) return 32;
        return v;
    }

    private static int segments(float size, float spacing) {
        size = sizeOf(size);
        int count = (int) (size / spacing) + 1;
        if (count < 2) count = 2;
        if (count > 32) count = 32;
        return count;
    }

    private static float sizeOf(float v) {
        v = finite(v);
        if (v < 0f) v = -v;
        if (v > 10000f) return 10000f;
        return v;
    }

    private static float coord(float v) {
        v = finite(v);
        if (v > 100000f) return 100000f;
        if (v < -100000f) return -100000f;
        return v;
    }

    private static float color(float v) {
        v = finite(v);
        if (v < 0f) return 0f;
        if (v > 1f) return 1f;
        return v;
    }

    private static float vel(float v) {
        v = finite(v);
        if (v > 200f) return 200f;
        if (v < -200f) return -200f;
        return v;
    }

    private static float windAcc(float v) {
        float a = v * 0.12f + v * Math.abs(v) * 0.008f;
        if (a > 40f) return 40f;
        if (a < -40f) return -40f;
        return a;
    }

    private static float finite(float v) {
        return Float.isFinite(v) ? v : 0f;
    }
}
";
    }
}
