// Пространство и движение: дилей, реверб, хорус, фленджер, фейзер, стерео. C# 5.
using System;

namespace NeoRing
{
    static class FxLive
    {
        internal static float Finite(float x)
        {
            if (float.IsNaN(x) || float.IsInfinity(x)) return 0f;
            if (x > -1e-15f && x < 1e-15f) return 0f;
            return x;
        }

        internal static float Go(float cur, float to, float k)
        {
            float y = cur + (to - cur) * k;
            if (y > -1e-15f && y < 1e-15f) return 0f;
            return y;
        }

        // Мягкий упор: до 1.25 линейно, выше не даёт петле раздуться.
        internal static float Soft(float x)
        {
            if (float.IsNaN(x) || float.IsInfinity(x)) return 0f;
            float a = x < 0f ? -x : x;
            if (a < 1e-15f) return 0f;
            if (a <= 1.25f) return x;
            float y = 1.25f + (a - 1.25f) / (1f + 0.9f * (a - 1.25f));
            if (y > 2.4f) y = 2.4f;
            return x > 0f ? y : -y;
        }

        // Насыщение с единичным усилением на тихом сигнале. amt 0..1.
        internal static float Warm(float x, float amt)
        {
            float a = x < 0f ? -x : x;
            if (a < 1e-15f) return 0f;
            if (amt <= 0.0001f) return x;
            return x / (1f + amt * 1.7f * a);
        }

        internal static float Sqrt01(float x)
        {
            if (x <= 0f) return 0f;
            if (x >= 1f) return 1f;
            float g = 0.5f + 0.5f * x;
            g = 0.5f * (g + x / g);
            g = 0.5f * (g + x / g);
            return g;
        }

        internal static float Coef(float hz, int rate)
        {
            if (rate < 1) rate = 44100;
            if (hz < 1f) hz = 1f;
            float ny = rate * 0.45f;
            if (hz > ny) hz = ny;
            double a = 1.0 - Math.Exp(-6.283185307179586 * hz / rate);
            if (a < 0.000001) a = 0.000001;
            if (a > 1.0) a = 1.0;
            return (float)a;
        }

        internal static float Lp(ref float s, float x, float a)
        {
            s += (x - s) * a;
            if (s > -1e-15f && s < 1e-15f) s = 0f;
            return s;
        }

        internal static float Hp(ref float s, float x, float a)
        {
            s += (x - s) * a;
            if (s > -1e-15f && s < 1e-15f) s = 0f;
            return x - s;
        }

        internal static void OscCoef(int rate, float hz, out float c1, out float s1)
        {
            if (rate < 1) rate = 44100;
            if (hz < 0.001f) hz = 0.001f;
            double w = 6.283185307179586 * hz / rate;
            c1 = (float)Math.Cos(w);
            s1 = (float)Math.Sin(w);
        }

        internal static void Osc(ref float s, ref float c, float s1, float c1)
        {
            float ns = s * c1 + c * s1;
            float nc = c * c1 - s * s1;
            s = ns;
            c = nc;
        }

        internal static void Norm(ref float s, ref float c)
        {
            float e = 1.5f - 0.5f * (s * s + c * c);
            s *= e;
            c *= e;
            if (s > -1e-15f && s < 1e-15f) s = 0f;
            if (c > -1e-15f && c < 1e-15f) c = 0f;
        }

        // exp для качания фейзера, аргумент около ±1.6
        internal static float Exp1(float x)
        {
            if (x > 1.6f) x = 1.6f;
            else if (x < -1.6f) x = -1.6f;
            float x2 = x * x;
            float x4 = x2 * x2;
            return 1f + x + 0.5f * x2 + 0.16666667f * x2 * x + 0.041666668f * x4 + 0.008333334f * x4 * x + 0.001388889f * x4 * x2;
        }

        internal static float TanP(float x)
        {
            float x2 = x * x;
            return x + x * x2 * (0.33333334f + x2 * 0.13333334f);
        }

        internal static void Had8(float[] v)
        {
            float a0 = v[0], a1 = v[1], a2 = v[2], a3 = v[3], a4 = v[4], a5 = v[5], a6 = v[6], a7 = v[7];
            float b0 = a0 + a1, b1 = a0 - a1, b2 = a2 + a3, b3 = a2 - a3;
            float b4 = a4 + a5, b5 = a4 - a5, b6 = a6 + a7, b7 = a6 - a7;
            float c0 = b0 + b2, c1 = b1 + b3, c2 = b0 - b2, c3 = b1 - b3;
            float c4 = b4 + b6, c5 = b5 + b7, c6 = b4 - b6, c7 = b5 - b7;
            const float S = 0.35355338f;
            v[0] = (c0 + c4) * S; v[1] = (c1 + c5) * S; v[2] = (c2 + c6) * S; v[3] = (c3 + c7) * S;
            v[4] = (c0 - c4) * S; v[5] = (c1 - c5) * S; v[6] = (c2 - c6) * S; v[7] = (c3 - c7) * S;
        }

        internal static void Blend(float[] l, float[] r, int i, float inL, float inR, float wetL, float wetR, float m)
        {
            if (m < 0f) m = 0f;
            else if (m > 1f) m = 1f;
            float wG = Sqrt01(m);
            float dG = Sqrt01(1f - m);
            l[i] = Finite(dG * inL + wG * wetL);
            r[i] = Finite(dG * inR + wG * wetR);
        }

        // Фейзер и фленджер похожи на исходный звук, поэтому доли складываются просто, иначе станет громче.
        internal static void Mix(float[] l, float[] r, int i, float inL, float inR, float wetL, float wetR, float m)
        {
            if (m < 0f) m = 0f; else if (m > 1f) m = 1f;
            l[i] = Finite(inL + (wetL - inL) * m); r[i] = Finite(inR + (wetR - inR) * m);
        }

        internal static int Pot(int need)
        {
            if (need < 8) need = 8;
            int c = 8;
            while (c < need)
            {
                int n2 = c << 1;
                if (n2 <= c) return 1 << 20;
                c = n2;
            }
            return c;
        }

        internal static int ClampN(float[] l, float[] r, int n)
        {
            if (n > l.Length) n = l.Length;
            if (n > r.Length) n = r.Length;
            return n;
        }
    }

    sealed class FxRing
    {
        internal float[] B;
        internal int M;
        internal int W;

        internal void Make(int need)
        {
            int c = FxLive.Pot(need);
            B = new float[c];
            M = c - 1;
            W = 0;
        }

        internal void Clear()
        {
            if (B == null) return;
            Array.Clear(B, 0, B.Length);
            W = 0;
        }

        internal void Push(float x)
        {
            if (float.IsNaN(x) || float.IsInfinity(x) || (x > -1e-15f && x < 1e-15f)) x = 0f;
            B[W] = x;
            W = (W + 1) & M;
        }

        internal float Lin(float delay)
        {
            int last = M - 2;
            if (delay < 1f) delay = 1f;
            else if (delay > last) delay = last;
            int id = (int)delay;
            float f = delay - id;
            int i1 = (W - id) & M;
            int i2 = (i1 - 1) & M;
            float a = B[i1];
            float b = B[i2];
            return a + (b - a) * f;
        }

        // Эрмит между целой задержкой и следующей, долей f.
        internal float Herm(float delay)
        {
            int last = M - 4;
            if (delay < 2f) delay = 2f;
            else if (delay > last) delay = last;
            int id = (int)delay;
            float f = delay - id;
            int i1 = (W - id) & M;
            int i0 = (i1 + 1) & M;
            int i2 = (i1 - 1) & M;
            int i3 = (i1 - 2) & M;
            float y0 = B[i0];
            float y1 = B[i1];
            float y2 = B[i2];
            float y3 = B[i3];
            float c0 = y1;
            float c1 = 0.5f * (y2 - y0);
            float c2 = y0 - 2.5f * y1 + 2f * y2 - 0.5f * y3;
            float c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
            return ((c3 * f + c2) * f + c1) * f + c0;
        }

        internal float Ap(float x, float delay, float g)
        {
            float d = Lin(delay);
            float y = d - g * x;
            Push(x + g * y);
            if (float.IsNaN(y) || float.IsInfinity(y)) return 0f;
            if (y > -1e-15f && y < 1e-15f) return 0f;
            return y;
        }
    }

    // Повторы. Доли такта, если не «Выкл», берут время из темпа.
    class FxDelay : OwnFx
    {
        const int ITime = 0, ISync = 1, ITempo = 2, IFb = 3, ILo = 4, IHi = 5, IMode = 6, IWow = 7, ISat = 8, IMix = 9;

        static readonly string[] MarksSync = new string[] { "Выкл", "1/4", "1/8 с точкой", "1/8", "1/8 триоль", "1/16" };
        static readonly string[] MarksMode = new string[] { "Обычный", "Пинг-понг", "Широкий" };
        static readonly float[] Beats = new float[] { 0f, 1f, 0.75f, 0.5f, 1f / 3f, 0.25f };

        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "time", Name = "Время", Unit = "мс", Min = 10, Max = 2000, Usual = 375, Log = true },
            new FxKnob { Id = "sync", Name = "Доли такта", Min = 0, Max = 5, Usual = 0, Marks = MarksSync },
            new FxKnob { Id = "tempo", Name = "Темп", Unit = "уд/мин", Min = 40, Max = 240, Usual = 120 },
            new FxKnob { Id = "fb", Name = "Обратная связь", Unit = "%", Min = 0, Max = 95, Usual = 32 },
            new FxKnob { Id = "lo", Name = "Срез низа", Unit = "Гц", Min = 20, Max = 2000, Usual = 80, Log = true },
            new FxKnob { Id = "hi", Name = "Срез верха", Unit = "Гц", Min = 400, Max = 18000, Usual = 7200, Log = true },
            new FxKnob { Id = "mode", Name = "Режим", Min = 0, Max = 2, Usual = 0, Marks = MarksMode },
            new FxKnob { Id = "wow", Name = "Дрожание ленты", Unit = "%", Min = 0, Max = 100, Usual = 8 },
            new FxKnob { Id = "sat", Name = "Насыщение повторов", Unit = "%", Min = 0, Max = 100, Usual = 12 },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 26 }
        };

        // время, доли, темп, связь, низ, верх, режим, лента, насыщение, смесь
        static readonly FxPreset[] Pre = new FxPreset[] {
            new FxPreset("Четверть", 500, 1, 120, 32, 70, 7000, 0, 8, 6, 26),
            new FxPreset("Пинг-понг", 375, 3, 110, 42, 100, 5200, 1, 10, 12, 30),
            new FxPreset("Слэп", 95, 0, 120, 14, 160, 10000, 0, 4, 18, 28),
            new FxPreset("Старая лента", 460, 0, 84, 58, 200, 2600, 0, 72, 48, 34),
            new FxPreset("Широкий хвост", 420, 2, 100, 36, 90, 6000, 2, 22, 10, 28)
        };

        readonly FxRing _l = new FxRing();
        readonly FxRing _r = new FxRing();
        float _k = 0.002f;
        float _smL, _smR, _smFb, _smWow, _smSat, _smMix = 0.26f, _pp;
        float _aLo, _aHi = 1f;
        float _h1L, _h2L, _p1L, _p2L, _h1R, _h2R, _p1R, _p2R;
        float _ws, _wc = 1f, _fs, _fc = 1f;
        float _wc1 = 1f, _ws1, _fc1 = 1f, _fs1;
        int _tick;

        public override string Key { get { return "delay"; } }
        public override string Title { get { return "Дилей"; } }
        public override string About { get { return "Эхо: обычное, пинг-понг или широкое. Может идти в темп песни."; } }
        public override string Group { get { return "space"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pre; } }

        public override double Tail
        {
            get
            {
                double[] s = Set;
                if (s == null || s.Length < 10) return 0.4;
                double ms = Ms(s);
                double fb = s[IFb] / 100.0;
                if (double.IsNaN(fb) || fb < 0.02) return ms / 1000.0 * 1.5;
                if (fb > 0.95) fb = 0.95;
                double reps = Math.Log(0.001) / Math.Log(fb);
                double sec = ms / 1000.0 * reps;
                if (sec < 0 || double.IsNaN(sec)) return 0.4;
                if (sec > 20) sec = 20;
                return sec;
            }
        }

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            Rate = rate;
            _k = (float)(1.0 - Math.Exp(-1.0 / (0.016 * rate)));
            int need = (int)(rate * 3.12f) + 32;
            _l.Make(need);
            _r.Make(need);
            float c1, s1;
            FxLive.OscCoef(rate, 0.42f, out c1, out s1);
            _wc1 = c1; _ws1 = s1;
            FxLive.OscCoef(rate, 6.1f, out c1, out s1);
            _fc1 = c1; _fs1 = s1;
            Zero();
        }

        public override void Zero()
        {
            _l.Clear();
            _r.Clear();
            _h1L = _h2L = _p1L = _p2L = 0f;
            _h1R = _h2R = _p1R = _p2R = 0f;
            _ws = _fs = 0f;
            _wc = _fc = 1f;
            _tick = 0;
            Catch();
        }

        float Ms(double[] set)
        {
            int sy = (int)(set[ISync] + 0.5);
            if (sy < 0) sy = 0;
            if (sy > 5) sy = 5;
            float ms;
            if (sy == 0)
            {
                ms = (float)set[ITime];
            }
            else
            {
                float bpm = (float)set[ITempo];
                if (float.IsNaN(bpm) || bpm < 40f) bpm = 40f;
                if (bpm > 240f) bpm = 240f;
                ms = 60000f / bpm * Beats[sy];
            }
            if (float.IsNaN(ms) || float.IsInfinity(ms)) ms = 375f;
            if (ms < 10f) ms = 10f;
            if (ms > 2000f) ms = 2000f;
            return ms;
        }

        void Catch()
        {
            if (Rate < 8000 || _l.B == null) return;
            double[] set = Set;
            if (set == null || set.Length < 10) return;
            int mode = (int)(set[IMode] + 0.5);
            if (mode < 0) mode = 0;
            if (mode > 2) mode = 2;
            _smL = Ms(set) * 0.001f * Rate;
            _smR = mode == 2 ? _smL * 1.5f : _smL;
            float max = _l.M - 8;
            if (_smR > max) _smR = max;
            _smFb = (float)(set[IFb] * 0.01);
            if (_smFb > 0.95f) _smFb = 0.95f;
            if (_smFb < 0f) _smFb = 0f;
            _smWow = (float)(set[IWow] * 0.01);
            _smSat = (float)(set[ISat] * 0.01);
            _smMix = (float)(set[IMix] * 0.01);
            _pp = mode == 1 ? 1f : 0f;
            _aLo = FxLive.Coef((float)set[ILo], Rate);
            _aHi = FxLive.Coef((float)set[IHi], Rate);
        }

        public override void Run(float[] l, float[] r, int n)
        {
            if (l == null || r == null || n < 1 || _l.B == null || _r.B == null) return;
            n = FxLive.ClampN(l, r, n);
            if (n < 1) return;
            double[] set = Set;
            if (set == null || set.Length < 10) return;

            bool dry = set[IMix] <= 0.0;
            float tMs = Ms(set);
            int mode = (int)(set[IMode] + 0.5);
            if (mode < 0) mode = 0;
            if (mode > 2) mode = 2;
            float tL = tMs * 0.001f * Rate;
            float tR = mode == 2 ? tL * 1.5f : tL;
            float max = _l.M - 8;
            if (tL > max) tL = max;
            if (tR > max) tR = max;
            float fbT = (float)(set[IFb] * 0.01);
            if (fbT > 0.95f) fbT = 0.95f;
            if (fbT < 0f) fbT = 0f;
            float wowT = (float)(set[IWow] * 0.01);
            if (wowT < 0f) wowT = 0f;
            if (wowT > 1f) wowT = 1f;
            float satT = (float)(set[ISat] * 0.01);
            if (satT < 0f) satT = 0f;
            if (satT > 1f) satT = 1f;
            float mixT = (float)(set[IMix] * 0.01);
            if (mixT < 0f) mixT = 0f;
            if (mixT > 1f) mixT = 1f;
            float ppT = mode == 1 ? 1f : 0f;
            float aLoT = FxLive.Coef((float)set[ILo], Rate);
            float aHiT = FxLive.Coef((float)set[IHi], Rate);
            float k = _k;
            float rate = Rate;

            for (int i = 0; i < n; i++)
            {
                _smL = FxLive.Go(_smL, tL, k);
                _smR = FxLive.Go(_smR, tR, k);
                _smFb = FxLive.Go(_smFb, fbT, k);
                _smWow = FxLive.Go(_smWow, wowT, k);
                _smSat = FxLive.Go(_smSat, satT, k);
                _smMix = FxLive.Go(_smMix, mixT, k);
                _pp = FxLive.Go(_pp, ppT, k);
                _aLo = FxLive.Go(_aLo, aLoT, k);
                _aHi = FxLive.Go(_aHi, aHiT, k);

                FxLive.Osc(ref _ws, ref _wc, _ws1, _wc1);
                FxLive.Osc(ref _fs, ref _fc, _fs1, _fc1);
                _tick++;
                if ((_tick & 255) == 0)
                {
                    FxLive.Norm(ref _ws, ref _wc);
                    FxLive.Norm(ref _fs, ref _fc);
                }

                float wobL = (_ws * 0.75f + _fs * 0.25f) * _smWow * (0.0042f * rate + _smL * 0.004f);
                float wobR = (_wc * 0.75f + _fc * 0.25f) * _smWow * (0.0042f * rate + _smR * 0.004f);
                float dL = _smL + wobL;
                float dR = _smR + wobR;
                if (dL < 2f) dL = 2f;
                if (dR < 2f) dR = 2f;
                if (dL > max) dL = max;
                if (dR > max) dR = max;

                float inL = FxLive.Finite(l[i]);
                float inR = FxLive.Finite(r[i]);
                float yL = _l.Herm(dL);
                float yR = _r.Herm(dR);
                yL = FxLive.Hp(ref _h1L, yL, _aLo);
                yL = FxLive.Hp(ref _h2L, yL, _aLo);
                yL = FxLive.Lp(ref _p1L, yL, _aHi);
                yL = FxLive.Lp(ref _p2L, yL, _aHi);
                yR = FxLive.Hp(ref _h1R, yR, _aLo);
                yR = FxLive.Hp(ref _h2R, yR, _aLo);
                yR = FxLive.Lp(ref _p1R, yR, _aHi);
                yR = FxLive.Lp(ref _p2R, yR, _aHi);
                yL = FxLive.Warm(yL, _smSat);
                yR = FxLive.Warm(yR, _smSat);

                float pp = _pp;
                if (pp < 0f) pp = 0f;
                else if (pp > 1f) pp = 1f;
                float mid = 0.5f * (inL + inR);
                float sendL = inL + pp * (mid - inL);
                float sendR = inR * (1f - pp);
                float fbL = yL + pp * (yR - yL);
                float fbR = yR + pp * (yL - yR);
                _l.Push(FxLive.Soft(sendL + _smFb * fbL));
                _r.Push(FxLive.Soft(sendR + _smFb * fbR));

                if (!dry) FxLive.Blend(l, r, i, inL, inR, yL, yR, _smMix);
            }
        }
    }

    // Зал: предзадержка, ранние отражения, 6 всепропускающих, сеть из 8 линий (Адамар).
    class FxReverb : OwnFx
    {
        const int ISize = 0, IDec = 1, IPre = 2, IDiff = 3, ILo = 4, IDamp = 5, IWid = 6, IEarly = 7, IMix = 8;

        static readonly float[] TankMs = new float[] { 29.3f, 37.1f, 43.9f, 53.7f, 61.3f, 71.9f, 83.3f, 97.1f };
        static readonly float[] ApMs = new float[] { 3.7f, 5.9f, 8.3f, 12.7f, 7.1f, 11.9f };
        static readonly float[] ModHz = new float[] { 0.13f, 0.17f, 0.23f, 0.29f, 0.31f, 0.37f, 0.41f, 0.47f };
        static readonly float[] ErMs = new float[] { 6.1f, 13.7f, 21.3f, 31.9f, 44.7f, 61.3f };
        static readonly float[] ErA = new float[] { 0.42f, 0.34f, 0.28f, 0.22f, 0.17f, 0.13f };
        static readonly float[] ErP = new float[] { -0.7f, 0.55f, -0.35f, 0.8f, -0.15f, 0.4f };
        static readonly float[] ErGL = new float[6];
        static readonly float[] ErGR = new float[6];

        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "size", Name = "Размер зала", Unit = "%", Min = 0, Max = 100, Usual = 48 },
            new FxKnob { Id = "decay", Name = "Затухание", Unit = "с", Min = 0.2, Max = 12, Usual = 2.2, Log = true },
            new FxKnob { Id = "pre", Name = "Предзадержка", Unit = "мс", Min = 0, Max = 200, Usual = 18 },
            new FxKnob { Id = "diff", Name = "Рассеивание", Unit = "%", Min = 0, Max = 100, Usual = 64 },
            new FxKnob { Id = "lo", Name = "Срез низа", Unit = "Гц", Min = 20, Max = 500, Usual = 55, Log = true },
            new FxKnob { Id = "damp", Name = "Приглушение верха", Unit = "%", Min = 0, Max = 100, Usual = 38 },
            new FxKnob { Id = "width", Name = "Ширина стерео", Unit = "%", Min = 0, Max = 200, Usual = 110 },
            new FxKnob { Id = "early", Name = "Ранние отражения", Unit = "%", Min = 0, Max = 100, Usual = 42 },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 24 }
        };

        // размер, затухание, предзадержка, рассеивание, низ, приглушение, ширина, ранние, смесь
        static readonly FxPreset[] Pre = new FxPreset[] {
            new FxPreset("Комната", 24, 0.7, 8, 52, 90, 28, 85, 68, 20),
            new FxPreset("Зал", 55, 2.5, 26, 66, 50, 40, 115, 42, 24),
            new FxPreset("Собор", 88, 8.5, 40, 74, 35, 48, 140, 28, 30),
            new FxPreset("Пластина", 30, 1.4, 0, 90, 160, 18, 155, 10, 22),
            new FxPreset("Вокал", 40, 1.8, 16, 60, 130, 64, 100, 50, 18)
        };

        static FxReverb()
        {
            for (int i = 0; i < 6; i++)
            {
                float p = ErP[i];
                float g = ErA[i];
                ErGL[i] = g * (float)Math.Sqrt(0.5 * (1.0 - p));
                ErGR[i] = g * (float)Math.Sqrt(0.5 * (1.0 + p));
            }
        }

        readonly FxRing _erL = new FxRing();
        readonly FxRing _erR = new FxRing();
        readonly FxRing[] _ap = new FxRing[6];
        readonly FxRing[] _tank = new FxRing[8];
        readonly float[] _base = new float[8];
        readonly float[] _apB = new float[6];
        readonly float[] _erB = new float[6];
        readonly float[] _v = new float[8];
        readonly float[] _g = new float[8];
        readonly float[] _inA = new float[8];
        readonly float[] _hp = new float[8];
        readonly float[] _lp = new float[8];
        readonly float[] _os = new float[8];
        readonly float[] _oc = new float[8];
        readonly float[] _os1 = new float[8];
        readonly float[] _oc1 = new float[8];

        float _k = 0.002f;
        float _smSize = 48f, _smDec = 2.2f, _smPre, _smG = 0.6f, _smW = 110f, _smE = 42f, _smM = 0.24f;
        float _aLo, _aHi = 1f, _aEr = 0.5f;
        float _erHpL, _erHpR, _erLpL, _erLpR;
        float _mod;
        int _tick;

        public FxReverb()
        {
            for (int i = 0; i < 6; i++) _ap[i] = new FxRing();
            for (int i = 0; i < 8; i++) _tank[i] = new FxRing();
        }

        public override string Key { get { return "reverb"; } }
        public override string Title { get { return "Реверб"; } }
        public override string About { get { return "Отзвук помещения: от комнаты до собора."; } }
        public override string Group { get { return "space"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pre; } }

        public override double Tail
        {
            get
            {
                double[] s = Set;
                if (s == null || s.Length < 9) return 2;
                double dec = s[IDec];
                double pre = s[IPre] / 1000.0;
                if (double.IsNaN(dec) || dec < 0) dec = 0;
                if (double.IsNaN(pre) || pre < 0) pre = 0;
                double t = pre + dec;
                if (t > 16) t = 16;
                return t;
            }
        }

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            Rate = rate;
            _k = (float)(1.0 - Math.Exp(-1.0 / (0.016 * rate)));
            _mod = 0.00055f * rate;
            int erNeed = (int)(rate * 0.40f) + 32;
            _erL.Make(erNeed);
            _erR.Make(erNeed);
            int apNeed = (int)(rate * 0.030f) + 16;
            for (int i = 0; i < 6; i++)
            {
                _ap[i].Make(apNeed);
                _apB[i] = ApMs[i] * 0.001f * rate;
            }
            int tankNeed = (int)(rate * 0.22f) + 32;
            for (int i = 0; i < 8; i++)
            {
                _tank[i].Make(tankNeed);
                _base[i] = TankMs[i] * 0.001f * rate;
                float c1, s1;
                FxLive.OscCoef(rate, ModHz[i], out c1, out s1);
                _oc1[i] = c1;
                _os1[i] = s1;
                _erB[i < 6 ? i : 0] = i < 6 ? ErMs[i] * 0.001f * rate : _erB[0];
            }
            for (int i = 0; i < 6; i++) _erB[i] = ErMs[i] * 0.001f * rate;
            _aEr = FxLive.Coef(10000f, rate);
            Zero();
        }

        public override void Zero()
        {
            _erL.Clear();
            _erR.Clear();
            for (int i = 0; i < 6; i++) _ap[i].Clear();
            for (int i = 0; i < 8; i++)
            {
                _tank[i].Clear();
                _hp[i] = 0f;
                _lp[i] = 0f;
                _os[i] = (float)Math.Sin(i * 0.9);
                _oc[i] = (float)Math.Cos(i * 0.9);
            }
            _erHpL = _erHpR = _erLpL = _erLpR = 0f;
            _tick = 0;
            Catch();
        }

        static float Room(float size)
        {
            if (size < 0f) size = 0f;
            if (size > 100f) size = 100f;
            return 0.4f + size * 0.016f;
        }

        static float ApSc(float size)
        {
            if (size < 0f) size = 0f;
            if (size > 100f) size = 100f;
            return 0.7f + size * 0.011f;
        }

        static float DampHz(float damp)
        {
            if (damp < 0f) damp = 0f;
            if (damp > 100f) damp = 100f;
            float t = damp * 0.01f;
            return 14000f * (float)Math.Pow(800.0 / 14000.0, t);
        }

        void Catch()
        {
            if (Rate < 8000 || _tank[0] == null || _tank[0].B == null) return;
            double[] set = Set;
            if (set == null || set.Length < 9) return;
            _smSize = (float)set[ISize];
            _smDec = (float)set[IDec];
            if (_smDec < 0.2f) _smDec = 0.2f;
            if (_smDec > 12f) _smDec = 12f;
            _smPre = (float)(set[IPre] * 0.001 * Rate);
            float diff = (float)set[IDiff];
            _smG = 0.40f + diff * 0.0034f;
            if (_smG > 0.74f) _smG = 0.74f;
            _smW = (float)set[IWid];
            _smE = (float)set[IEarly];
            _smM = (float)(set[IMix] * 0.01);
            _aLo = FxLive.Coef((float)set[ILo], Rate);
            _aHi = FxLive.Coef(DampHz((float)set[IDamp]), Rate);
            UpdateGains();
        }

        void UpdateGains()
        {
            float rt = _smDec;
            if (rt < 0.2f) rt = 0.2f;
            float sc = Room(_smSize);
            for (int i = 0; i < 8; i++)
            {
                float sec = _base[i] * sc / Rate;
                if (sec < 0.008f) sec = 0.008f;
                float g = (float)Math.Exp(-6.907755278982137 * sec / rt);
                if (g > 0.995f) g = 0.995f;
                if (g < 0f) g = 0f;
                _g[i] = g;
                _inA[i] = (float)Math.Sqrt(1f - g * g) * 0.5f;
            }
        }

        public override void Run(float[] l, float[] r, int n)
        {
            if (l == null || r == null || n < 1 || _erL.B == null || _tank[0].B == null) return;
            n = FxLive.ClampN(l, r, n);
            if (n < 1) return;
            double[] set = Set;
            if (set == null || set.Length < 9) return;

            bool dry = set[IMix] <= 0.0;
            float sizeT = (float)set[ISize];
            if (sizeT < 0f) sizeT = 0f;
            if (sizeT > 100f) sizeT = 100f;
            float decT = (float)set[IDec];
            if (float.IsNaN(decT) || decT < 0.2f) decT = 0.2f;
            if (decT > 12f) decT = 12f;
            float preT = (float)(set[IPre] * 0.001 * Rate);
            if (preT < 0f) preT = 0f;
            float gT = 0.40f + (float)set[IDiff] * 0.0034f;
            if (gT < 0.2f) gT = 0.2f;
            if (gT > 0.74f) gT = 0.74f;
            float aLoT = FxLive.Coef((float)set[ILo], Rate);
            float aHiT = FxLive.Coef(DampHz((float)set[IDamp]), Rate);
            float widT = (float)set[IWid];
            if (widT < 0f) widT = 0f;
            if (widT > 200f) widT = 200f;
            float erT = (float)set[IEarly];
            if (erT < 0f) erT = 0f;
            if (erT > 100f) erT = 100f;
            float mixT = (float)(set[IMix] * 0.01);
            if (mixT < 0f) mixT = 0f;
            if (mixT > 1f) mixT = 1f;
            float k = _k;
            float mod = _mod;

            for (int i = 0; i < n; i++)
            {
                _smSize = FxLive.Go(_smSize, sizeT, k);
                _smDec = FxLive.Go(_smDec, decT, k);
                _smPre = FxLive.Go(_smPre, preT, k);
                _smG = FxLive.Go(_smG, gT, k);
                _aLo = FxLive.Go(_aLo, aLoT, k);
                _aHi = FxLive.Go(_aHi, aHiT, k);
                _smW = FxLive.Go(_smW, widT, k);
                _smE = FxLive.Go(_smE, erT, k);
                _smM = FxLive.Go(_smM, mixT, k);

                _tick++;
                if ((_tick & 63) == 0) UpdateGains();
                if ((_tick & 255) == 0)
                {
                    for (int m = 0; m < 8; m++) FxLive.Norm(ref _os[m], ref _oc[m]);
                }
                for (int m = 0; m < 8; m++) FxLive.Osc(ref _os[m], ref _oc[m], _os1[m], _oc1[m]);

                float inL = FxLive.Finite(l[i]);
                float inR = FxLive.Finite(r[i]);
                float preL = _smPre <= 1.2f ? inL : _erL.Lin(_smPre);
                float preR = _smPre <= 1.2f ? inR : _erR.Lin(_smPre);

                float sc = Room(_smSize);
                float eL = 0f, eR = 0f;
                for (int t = 0; t < 6; t++)
                {
                    float dly = _smPre + _erB[t] * sc;
                    float tap = 0.5f * (_erL.Lin(dly) + _erR.Lin(dly));
                    eL += tap * ErGL[t];
                    eR += tap * ErGR[t];
                }
                eL = FxLive.Hp(ref _erHpL, eL, _aLo);
                eR = FxLive.Hp(ref _erHpR, eR, _aLo);
                eL = FxLive.Lp(ref _erLpL, eL, _aEr);
                eR = FxLive.Lp(ref _erLpR, eR, _aEr);
                _erL.Push(inL);
                _erR.Push(inR);

                float asc = ApSc(_smSize);
                float g = _smG;
                float mid = 0.5f * (preL + preR);
                float side = 0.5f * (preL - preR);
                mid = _ap[0].Ap(mid, _apB[0] * asc, g);
                mid = _ap[1].Ap(mid, _apB[1] * asc, g * 0.97f);
                mid = _ap[2].Ap(mid, _apB[2] * asc, g * 0.93f);
                mid = _ap[3].Ap(mid, _apB[3] * asc, g * 0.89f);
                side = _ap[4].Ap(side, _apB[4] * asc, g * 0.9f);
                side = _ap[5].Ap(side, _apB[5] * asc, g * 0.85f);
                float busL = mid + side;
                float busR = mid - side;

                for (int m = 0; m < 8; m++)
                {
                    float len = _base[m] * sc + _os[m] * mod;
                    float raw = _tank[m].Lin(len);
                    raw = FxLive.Hp(ref _hp[m], raw, _aLo);
                    _v[m] = FxLive.Lp(ref _lp[m], raw, _aHi);
                }
                FxLive.Had8(_v);

                float lateL = (_v[0] + _v[2] + _v[4] + _v[6]) * 0.8f;
                float lateR = (_v[1] + _v[3] + _v[5] + _v[7]) * 0.8f;
                for (int m = 0; m < 8; m++)
                {
                    float bus = (m & 1) == 0 ? busL : busR;
                    _tank[m].Push(FxLive.Soft(_v[m] * _g[m] + bus * _inA[m]));
                }

                float w = _smW * 0.01f;
                if (w < 0f) w = 0f;
                if (w > 2f) w = 2f;
                float oM = 0.5f * (lateL + lateR);
                float oS = 0.5f * (lateL - lateR) * w;
                lateL = oM + oS;
                lateR = oM - oS;

                float eAmt = _smE * 0.01f;
                if (eAmt < 0f) eAmt = 0f;
                if (eAmt > 1f) eAmt = 1f;
                float wetL = eL * (0.9f * eAmt) + lateL * (1f - 0.28f * eAmt);
                float wetR = eR * (0.9f * eAmt) + lateR * (1f - 0.28f * eAmt);
                if (!dry) FxLive.Blend(l, r, i, inL, inR, wetL, wetR, _smM);
            }
        }
    }

    class FxChorus : OwnFx
    {
        const int IVoices = 0, IRate = 1, IDepth = 2, IDelay = 3, IStereo = 4, IMix = 5;

        static readonly string[] MarksV = new string[] { "1", "2", "3", "4" };
        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "voices", Name = "Голоса", Min = 0, Max = 3, Usual = 1, Marks = MarksV },
            new FxKnob { Id = "rate", Name = "Скорость", Unit = "Гц", Min = 0.05, Max = 6, Usual = 0.4, Log = true },
            new FxKnob { Id = "depth", Name = "Глубина", Unit = "%", Min = 0, Max = 100, Usual = 28 },
            new FxKnob { Id = "delay", Name = "Задержка", Unit = "мс", Min = 5, Max = 40, Usual = 15 },
            new FxKnob { Id = "stereo", Name = "Стерео", Unit = "%", Min = 0, Max = 100, Usual = 75 },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 32 }
        };

        // голоса (0..3 это 1..4), скорость, глубина, задержка, стерео, смесь
        static readonly FxPreset[] Pre = new FxPreset[] {
            new FxPreset("Лёгкий", 1, 0.35, 22, 12, 60, 28),
            new FxPreset("Густой", 3, 0.22, 48, 20, 100, 40),
            new FxPreset("Быстрый", 1, 2.8, 26, 7, 50, 24),
            new FxPreset("Широкий", 2, 0.4, 38, 24, 100, 36)
        };

        readonly FxRing _l = new FxRing();
        readonly FxRing _r = new FxRing();
        float _k = 0.002f;
        float _smRate = 0.4f, _smDepth = 28f, _smDel = 15f, _smSt = 0.75f, _smM = 0.32f;
        float _g0, _g1 = 1f, _g2, _g3;
        float _s, _c = 1f, _ss, _sc = 1f;
        float _c1 = 1f, _s1, _sc1 = 1f, _ss1;
        float _aHp;
        float _hL, _hR;
        int _tick;

        public override string Key { get { return "chorus"; } }
        public override string Title { get { return "Хорус"; } }
        public override string About { get { return "Делает один голос похожим на несколько."; } }
        public override string Group { get { return "move"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pre; } }
        public override double Tail { get { return 0.05; } }

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            Rate = rate;
            _k = (float)(1.0 - Math.Exp(-1.0 / (0.016 * rate)));
            int need = (int)(rate * 0.08f) + 32;
            _l.Make(need);
            _r.Make(need);
            _aHp = FxLive.Coef(70f, rate);
            float c1, s1;
            FxLive.OscCoef(rate, 0.08f, out c1, out s1);
            _sc1 = c1; _ss1 = s1;
            Zero();
        }

        public override void Zero()
        {
            _l.Clear();
            _r.Clear();
            _hL = _hR = 0f;
            _s = _ss = 0f;
            _c = _sc = 1f;
            _tick = 0;
            Catch();
        }

        void Catch()
        {
            if (Rate < 8000) return;
            double[] set = Set;
            if (set == null || set.Length < 6) return;
            int nv = (int)(set[IVoices] + 0.5) + 1;
            if (nv < 1) nv = 1;
            if (nv > 4) nv = 4;
            _g0 = nv >= 1 ? 1f : 0f;
            _g1 = nv >= 2 ? 1f : 0f;
            _g2 = nv >= 3 ? 1f : 0f;
            _g3 = nv >= 4 ? 1f : 0f;
            _smRate = (float)set[IRate];
            _smDepth = (float)set[IDepth];
            _smDel = (float)set[IDelay];
            _smSt = (float)(set[IStereo] * 0.01);
            _smM = (float)(set[IMix] * 0.01);
            float c1, s1;
            FxLive.OscCoef(Rate, _smRate, out c1, out s1);
            _c1 = c1; _s1 = s1;
        }

        public override void Run(float[] l, float[] r, int n)
        {
            if (l == null || r == null || n < 1 || _l.B == null) return;
            n = FxLive.ClampN(l, r, n);
            if (n < 1) return;
            double[] set = Set;
            if (set == null || set.Length < 6) return;

            bool dry = set[IMix] <= 0.0;
            int nv = (int)(set[IVoices] + 0.5) + 1;
            if (nv < 1) nv = 1;
            if (nv > 4) nv = 4;
            float rateT = (float)set[IRate];
            if (rateT < 0.05f) rateT = 0.05f;
            if (rateT > 6f) rateT = 6f;
            float c1, s1;
            FxLive.OscCoef(Rate, rateT, out c1, out s1);
            _c1 = c1; _s1 = s1;
            float depT = (float)set[IDepth];
            if (depT < 0f) depT = 0f;
            if (depT > 100f) depT = 100f;
            float delT = (float)set[IDelay];
            if (delT < 5f) delT = 5f;
            if (delT > 40f) delT = 40f;
            float stT = (float)(set[IStereo] * 0.01);
            if (stT < 0f) stT = 0f;
            if (stT > 1f) stT = 1f;
            float mixT = (float)(set[IMix] * 0.01);
            if (mixT < 0f) mixT = 0f;
            if (mixT > 1f) mixT = 1f;
            float k = _k;
            float sr = Rate;

            for (int i = 0; i < n; i++)
            {
                _smDepth = FxLive.Go(_smDepth, depT, k);
                _smDel = FxLive.Go(_smDel, delT, k);
                _smSt = FxLive.Go(_smSt, stT, k);
                _smM = FxLive.Go(_smM, mixT, k);
                _g0 = FxLive.Go(_g0, nv >= 1 ? 1f : 0f, k);
                _g1 = FxLive.Go(_g1, nv >= 2 ? 1f : 0f, k);
                _g2 = FxLive.Go(_g2, nv >= 3 ? 1f : 0f, k);
                _g3 = FxLive.Go(_g3, nv >= 4 ? 1f : 0f, k);
                FxLive.Osc(ref _s, ref _c, _s1, _c1);
                FxLive.Osc(ref _ss, ref _sc, _ss1, _sc1);
                _tick++;
                if ((_tick & 255) == 0)
                {
                    FxLive.Norm(ref _s, ref _c);
                    FxLive.Norm(ref _ss, ref _sc);
                }

                float inL = FxLive.Finite(l[i]);
                float inR = FxLive.Finite(r[i]);
                float b = _smDel * 0.001f * sr;
                float dep = _smDepth * 0.01f * b * 0.48f * (0.9f + 0.1f * _ss);
                float st = _smSt;
                float s = _s, c = _c;
                float sum = _g0 + _g1 + _g2 + _g3;
                if (sum < 1e-4f) sum = 1f;
                float wetL = 0f, wetR = 0f;
                if (_g0 > 0.0008f)
                {
                    wetL += _g0 * _l.Herm(b + dep * s);
                    wetR += _g0 * _r.Herm(b + dep * (s * (1f - st) + c * st));
                }
                if (_g1 > 0.0008f)
                {
                    wetL += _g1 * _l.Herm(b + dep * c);
                    wetR += _g1 * _r.Herm(b + dep * (c * (1f - st) - s * st));
                }
                if (_g2 > 0.0008f)
                {
                    wetL += _g2 * _l.Herm(b - dep * s);
                    wetR += _g2 * _r.Herm(b + dep * (-s * (1f - st) - c * st));
                }
                if (_g3 > 0.0008f)
                {
                    wetL += _g3 * _l.Herm(b - dep * c);
                    wetR += _g3 * _r.Herm(b + dep * (-c * (1f - st) + s * st));
                }
                wetL = FxLive.Hp(ref _hL, wetL / sum, _aHp);
                wetR = FxLive.Hp(ref _hR, wetR / sum, _aHp);
                _l.Push(inL);
                _r.Push(inR);
                if (!dry) FxLive.Blend(l, r, i, inL, inR, wetL, wetR, _smM);
            }
        }
    }

    class FxFlanger : OwnFx
    {
        const int IRate = 0, IDepth = 1, IDelay = 2, IFb = 3, IStereo = 4, IMix = 5;

        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "rate", Name = "Скорость", Unit = "Гц", Min = 0.03, Max = 10, Usual = 0.25, Log = true },
            new FxKnob { Id = "depth", Name = "Глубина", Unit = "%", Min = 0, Max = 100, Usual = 45 },
            new FxKnob { Id = "delay", Name = "Задержка", Unit = "мс", Min = 0.2, Max = 10, Usual = 2.2, Log = true },
            new FxKnob { Id = "fb", Name = "Обратная связь", Unit = "%", Min = -95, Max = 95, Usual = 40 },
            new FxKnob { Id = "stereo", Name = "Стерео", Unit = "%", Min = 0, Max = 100, Usual = 65 },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 35 }
        };

        // скорость, глубина, задержка, связь, стерео, смесь
        static readonly FxPreset[] Pre = new FxPreset[] {
            new FxPreset("Мягкий", 0.18, 35, 3.5, 25, 50, 30),
            new FxPreset("Реактивный", 0.7, 75, 1.1, 78, 85, 42),
            new FxPreset("Медленный", 0.06, 55, 5, 45, 40, 36),
            new FxPreset("Обратный", 0.3, 60, 1.6, -62, 70, 40)
        };

        readonly FxRing _l = new FxRing();
        readonly FxRing _r = new FxRing();
        float _k = 0.002f;
        float _smDepth = 45f, _smMs = 2.2f, _smFb = 0.4f, _smSt = 0.65f, _smM = 0.35f;
        float _s, _c = 1f;
        float _c1 = 1f, _s1;
        int _tick;

        public override string Key { get { return "flanger"; } }
        public override string Title { get { return "Фленджер"; } }
        public override string About { get { return "Плавающий «реактивный» призвук."; } }
        public override string Group { get { return "move"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pre; } }
        public override double Tail { get { return 0.03; } }

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            Rate = rate;
            _k = (float)(1.0 - Math.Exp(-1.0 / (0.016 * rate)));
            int need = (int)(rate * 0.025f) + 32;
            _l.Make(need);
            _r.Make(need);
            Zero();
        }

        public override void Zero()
        {
            _l.Clear();
            _r.Clear();
            _s = 0f;
            _c = 1f;
            _tick = 0;
            Catch();
        }

        void Catch()
        {
            if (Rate < 8000) return;
            double[] set = Set;
            if (set == null || set.Length < 6) return;
            _smDepth = (float)set[IDepth];
            _smMs = (float)set[IDelay];
            _smFb = (float)(set[IFb] * 0.01);
            if (_smFb > 0.95f) _smFb = 0.95f;
            if (_smFb < -0.95f) _smFb = -0.95f;
            _smSt = (float)(set[IStereo] * 0.01);
            _smM = (float)(set[IMix] * 0.01);
        }

        public override void Run(float[] l, float[] r, int n)
        {
            if (l == null || r == null || n < 1 || _l.B == null) return;
            n = FxLive.ClampN(l, r, n);
            if (n < 1) return;
            double[] set = Set;
            if (set == null || set.Length < 6) return;

            bool dry = set[IMix] <= 0.0;
            float hz = (float)set[IRate];
            if (hz < 0.03f) hz = 0.03f;
            if (hz > 10f) hz = 10f;
            float c1, s1;
            FxLive.OscCoef(Rate, hz, out c1, out s1);
            _c1 = c1; _s1 = s1;
            float depT = (float)set[IDepth];
            if (depT < 0f) depT = 0f;
            if (depT > 100f) depT = 100f;
            float msT = (float)set[IDelay];
            if (msT < 0.2f) msT = 0.2f;
            if (msT > 10f) msT = 10f;
            float fbT = (float)(set[IFb] * 0.01);
            if (fbT > 0.95f) fbT = 0.95f;
            if (fbT < -0.95f) fbT = -0.95f;
            float stT = (float)(set[IStereo] * 0.01);
            if (stT < 0f) stT = 0f;
            if (stT > 1f) stT = 1f;
            float mixT = (float)(set[IMix] * 0.01);
            if (mixT < 0f) mixT = 0f;
            if (mixT > 1f) mixT = 1f;
            float k = _k;
            float sr = Rate;
            float max = _l.M - 8;

            for (int i = 0; i < n; i++)
            {
                _smDepth = FxLive.Go(_smDepth, depT, k);
                _smMs = FxLive.Go(_smMs, msT, k);
                _smFb = FxLive.Go(_smFb, fbT, k);
                _smSt = FxLive.Go(_smSt, stT, k);
                _smM = FxLive.Go(_smM, mixT, k);
                FxLive.Osc(ref _s, ref _c, _s1, _c1);
                _tick++;
                if ((_tick & 255) == 0) FxLive.Norm(ref _s, ref _c);

                float inL = FxLive.Finite(l[i]);
                float inR = FxLive.Finite(r[i]);
                float center = _smMs * 0.001f * sr;
                float dep = _smDepth * 0.01f * center * 0.85f;
                float st = _smSt;
                float dL = center + dep * _s;
                float dR = center + dep * (_s * (1f - st) + _c * st);
                if (dL < 2f) dL = 2f;
                if (dR < 2f) dR = 2f;
                if (dL > max) dL = max;
                if (dR > max) dR = max;
                float yL = _l.Herm(dL);
                float yR = _r.Herm(dR);
                float fb = _smFb;
                if (fb > 0.95f) fb = 0.95f;
                if (fb < -0.95f) fb = -0.95f;
                _l.Push(FxLive.Soft(inL + fb * FxLive.Warm(yL, 0.22f)));
                _r.Push(FxLive.Soft(inR + fb * FxLive.Warm(yR, 0.22f)));
                if (!dry) FxLive.Mix(l, r, i, inL, inR, yL, yR, _smM);
            }
        }
    }

    class FxPhaser : OwnFx
    {
        const int IRate = 0, IDepth = 1, IFreq = 2, IFb = 3, ISteps = 4, IMix = 5;

        static readonly string[] MarksS = new string[] { "4", "6", "8", "12" };
        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "rate", Name = "Скорость", Unit = "Гц", Min = 0.03, Max = 8, Usual = 0.28, Log = true },
            new FxKnob { Id = "depth", Name = "Глубина", Unit = "%", Min = 0, Max = 100, Usual = 50 },
            new FxKnob { Id = "freq", Name = "Частота", Unit = "Гц", Min = 80, Max = 8000, Usual = 750, Log = true },
            new FxKnob { Id = "fb", Name = "Обратная связь", Unit = "%", Min = -95, Max = 95, Usual = 32 },
            new FxKnob { Id = "steps", Name = "Ступени", Min = 0, Max = 3, Usual = 1, Marks = MarksS },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 45 }
        };

        // скорость, глубина, частота, связь, ступени (0..3 это 4/6/8/12), смесь
        static readonly FxPreset[] Pre = new FxPreset[] {
            new FxPreset("Классика", 0.28, 48, 800, 35, 1, 45),
            new FxPreset("Глубокий", 0.12, 78, 360, 60, 3, 50),
            new FxPreset("Быстрый", 2.4, 36, 1400, 22, 0, 38),
            new FxPreset("Обратный", 0.4, 65, 600, -48, 2, 46)
        };

        readonly float[] _zL = new float[12];
        readonly float[] _zR = new float[12];
        float _k = 0.002f;
        float _smDepth = 50f, _smFc = 750f, _smFb = 0.32f, _smM = 0.45f;
        float _memL, _memR;
        float _s, _c = 1f;
        float _c1 = 1f, _s1;
        int _tick;

        public override string Key { get { return "phaser"; } }
        public override string Title { get { return "Фейзер"; } }
        public override string About { get { return "Мягкое покачивание звука, как у старых синтезаторов."; } }
        public override string Group { get { return "move"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pre; } }
        public override double Tail { get { return 0.02; } }

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            Rate = rate;
            _k = (float)(1.0 - Math.Exp(-1.0 / (0.016 * rate)));
            Zero();
        }

        public override void Zero()
        {
            Array.Clear(_zL, 0, 12);
            Array.Clear(_zR, 0, 12);
            _memL = _memR = 0f;
            _s = 0f;
            _c = 1f;
            _tick = 0;
            Catch();
        }

        void Catch()
        {
            if (Rate < 8000) return;
            double[] set = Set;
            if (set == null || set.Length < 6) return;
            _smDepth = (float)set[IDepth];
            _smFc = (float)set[IFreq];
            _smFb = (float)(set[IFb] * 0.01);
            if (_smFb > 0.95f) _smFb = 0.95f;
            if (_smFb < -0.95f) _smFb = -0.95f;
            _smM = (float)(set[IMix] * 0.01);
        }

        static int Stages(double v)
        {
            int ix = (int)(v + 0.5);
            if (ix < 0) ix = 0;
            if (ix > 3) ix = 3;
            if (ix == 0) return 4;
            if (ix == 1) return 6;
            if (ix == 2) return 8;
            return 12;
        }

        float AllCoef(float fc)
        {
            float ny = Rate * 0.45f;
            if (fc < 25f) fc = 25f;
            if (fc > ny) fc = ny;
            float w = FxLive.TanP(3.14159265f * fc / Rate);
            float den = 1f + w;
            if (den < 1e-6f) den = 1e-6f;
            float a = (1f - w) / den;
            if (a > 0.992f) a = 0.992f;
            if (a < -0.992f) a = -0.992f;
            if (float.IsNaN(a) || float.IsInfinity(a)) a = 0f;
            return a;
        }

        static float Ap1(float x, ref float z, float a)
        {
            float y = a * x + z;
            z = x - a * y;
            if (z > -1e-15f && z < 1e-15f) z = 0f;
            if (float.IsNaN(y) || float.IsInfinity(y))
            {
                z = 0f;
                return 0f;
            }
            return y;
        }

        public override void Run(float[] l, float[] r, int n)
        {
            if (l == null || r == null || n < 1) return;
            n = FxLive.ClampN(l, r, n);
            if (n < 1) return;
            double[] set = Set;
            if (set == null || set.Length < 6) return;

            bool dry = set[IMix] <= 0.0;
            int stages = Stages(set[ISteps]);
            float hz = (float)set[IRate];
            if (hz < 0.03f) hz = 0.03f;
            if (hz > 8f) hz = 8f;
            float c1, s1;
            FxLive.OscCoef(Rate, hz, out c1, out s1);
            _c1 = c1; _s1 = s1;
            float depT = (float)set[IDepth];
            if (depT < 0f) depT = 0f;
            if (depT > 100f) depT = 100f;
            float fcT = (float)set[IFreq];
            if (fcT < 80f) fcT = 80f;
            if (fcT > 8000f) fcT = 8000f;
            float fbT = (float)(set[IFb] * 0.01);
            if (fbT > 0.95f) fbT = 0.95f;
            if (fbT < -0.95f) fbT = -0.95f;
            float mixT = (float)(set[IMix] * 0.01);
            if (mixT < 0f) mixT = 0f;
            if (mixT > 1f) mixT = 1f;
            float k = _k;

            for (int i = 0; i < n; i++)
            {
                _smDepth = FxLive.Go(_smDepth, depT, k);
                _smFc = FxLive.Go(_smFc, fcT, k);
                _smFb = FxLive.Go(_smFb, fbT, k);
                _smM = FxLive.Go(_smM, mixT, k);
                FxLive.Osc(ref _s, ref _c, _s1, _c1);
                _tick++;
                if ((_tick & 255) == 0) FxLive.Norm(ref _s, ref _c);

                float inL = FxLive.Finite(l[i]);
                float inR = FxLive.Finite(r[i]);
                float oct = _smDepth * 0.022f;
                float lfoR = _s * 0.35f + _c * 0.65f;
                float fcL = _smFc * FxLive.Exp1(_s * oct * 0.6931472f);
                float fcR = _smFc * FxLive.Exp1(lfoR * oct * 0.6931472f);
                float aL = AllCoef(fcL);
                float aR = AllCoef(fcR);
                float fb = _smFb;
                if (fb > 0.95f) fb = 0.95f;
                if (fb < -0.95f) fb = -0.95f;

                float xL = FxLive.Soft(inL + _memL * fb);
                float xR = FxLive.Soft(inR + _memR * fb);
                float yL = xL;
                float yR = xR;
                for (int s = 0; s < stages; s++)
                {
                    yL = Ap1(yL, ref _zL[s], aL);
                    yR = Ap1(yR, ref _zR[s], aR);
                }
                for (int s = stages; s < 12; s++)
                {
                    _zL[s] *= 0.995f;
                    _zR[s] *= 0.995f;
                    if (_zL[s] > -1e-15f && _zL[s] < 1e-15f) _zL[s] = 0f;
                    if (_zR[s] > -1e-15f && _zR[s] < 1e-15f) _zR[s] = 0f;
                }
                _memL = FxLive.Finite(yL);
                _memR = FxLive.Finite(yR);
                if (!dry) FxLive.Mix(l, r, i, inL, inR, yL, yR, _smM);
            }
        }
    }

    // Ширина, баланс, моно низ и короткая задержка правой стороны (Хаас).
    class FxWide : OwnFx
    {
        const int IWidth = 0, ISide = 1, IMono = 2, IHaas = 3, IMix = 4;

        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "width", Name = "Ширина", Unit = "%", Min = 0, Max = 200, Usual = 100 },
            new FxKnob { Id = "side", Name = "Сторона", Unit = "%", Min = -100, Max = 100, Usual = 0 },
            new FxKnob { Id = "mono", Name = "Моно низ", Unit = "Гц", Min = 20, Max = 400, Usual = 90, Log = true },
            new FxKnob { Id = "haas", Name = "Задержка сторон", Unit = "мс", Min = 0, Max = 30, Usual = 0 },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 100 }
        };

        // ширина, сторона, моно низ, задержка сторон, смесь
        static readonly FxPreset[] Pre = new FxPreset[] {
            new FxPreset("Прозрачно", 100, 0, 20, 0, 100),
            new FxPreset("Шире", 160, 0, 110, 6, 100),
            new FxPreset("Моно низ", 100, 0, 220, 0, 100),
            new FxPreset("Хаас", 130, 25, 90, 16, 85),
            new FxPreset("Уже", 45, 0, 160, 0, 100)
        };

        readonly FxRing _ha = new FxRing();
        float _k = 0.002f;
        float _smW = 100f, _smHaas, _smM = 1f;
        float _gL = 1f, _gR = 1f;
        float _a = 0.01f;
        float _m1L, _m2L, _m1R, _m2R;

        public override string Key { get { return "wide"; } }
        public override string Title { get { return "Стерео"; } }
        public override string About { get { return "Ширина звука, баланс и моно для низа."; } }
        public override string Group { get { return "space"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pre; } }

        public override double Tail
        {
            get
            {
                double[] s = Set;
                if (s == null || s.Length < 5) return 0;
                double ms = s[IHaas];
                if (double.IsNaN(ms) || ms < 0) return 0;
                return ms / 1000.0;
            }
        }

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            Rate = rate;
            _k = (float)(1.0 - Math.Exp(-1.0 / (0.016 * rate)));
            _ha.Make((int)(rate * 0.045f) + 32);
            Zero();
        }

        public override void Zero()
        {
            _ha.Clear();
            _m1L = _m2L = _m1R = _m2R = 0f;
            Catch();
        }

        void Catch()
        {
            if (Rate < 8000) return;
            double[] set = Set;
            if (set == null || set.Length < 5) return;
            _smW = (float)set[IWidth];
            _smHaas = (float)(set[IHaas] * 0.001 * Rate);
            _smM = (float)(set[IMix] * 0.01);
            _a = FxLive.Coef((float)set[IMono], Rate);
            float side = (float)set[ISide];
            float gl, gr;
            Pan(side, out gl, out gr);
            _gL = gl;
            _gR = gr;
        }

        static void Pan(float side, out float gL, out float gR)
        {
            if (side < -100f) side = -100f;
            if (side > 100f) side = 100f;
            if (side > -0.01f && side < 0.01f)
            {
                gL = 1f;
                gR = 1f;
                return;
            }
            double ang = (side + 100.0) * (1.57079632679 / 200.0);
            gL = (float)(Math.Cos(ang) * 1.41421356237);
            gR = (float)(Math.Sin(ang) * 1.41421356237);
        }

        public override void Run(float[] l, float[] r, int n)
        {
            if (l == null || r == null || n < 1 || _ha.B == null) return;
            n = FxLive.ClampN(l, r, n);
            if (n < 1) return;
            double[] set = Set;
            if (set == null || set.Length < 5) return;

            bool dry = set[IMix] <= 0.0;
            float wT = (float)set[IWidth];
            if (wT < 0f) wT = 0f;
            if (wT > 200f) wT = 200f;
            float haasT = (float)(set[IHaas] * 0.001 * Rate);
            if (haasT < 0f) haasT = 0f;
            float mixT = (float)(set[IMix] * 0.01);
            if (mixT < 0f) mixT = 0f;
            if (mixT > 1f) mixT = 1f;
            float aT = FxLive.Coef((float)set[IMono], Rate);
            float glT, grT;
            Pan((float)set[ISide], out glT, out grT);
            float k = _k;
            float max = _ha.M - 8;

            for (int i = 0; i < n; i++)
            {
                _smW = FxLive.Go(_smW, wT, k);
                _smHaas = FxLive.Go(_smHaas, haasT, k);
                _smM = FxLive.Go(_smM, mixT, k);
                _a = FxLive.Go(_a, aT, k);
                _gL = FxLive.Go(_gL, glT, k);
                _gR = FxLive.Go(_gR, grT, k);

                float inL = FxLive.Finite(l[i]);
                float inR = FxLive.Finite(r[i]);
                float lowL = FxLive.Lp(ref _m1L, inL, _a);
                lowL = FxLive.Lp(ref _m2L, lowL, _a);
                float lowR = FxLive.Lp(ref _m1R, inR, _a);
                lowR = FxLive.Lp(ref _m2R, lowR, _a);
                float highL = inL - lowL;
                float highR = inR - lowR;
                float low = 0.5f * (lowL + lowR);
                float mid = 0.5f * (highL + highR);
                float w = _smW * 0.01f;
                if (w < 0f) w = 0f;
                if (w > 2f) w = 2f;
                float side = 0.5f * (highL - highR) * w;
                float oL = low + mid + side;
                float oR = low + mid - side;

                float haas = _smHaas;
                if (haas < 0f) haas = 0f;
                if (haas > max) haas = max;
                float delayed = oR;
                if (haas >= 1f) delayed = _ha.Herm(haas < 2f ? 2f : haas);
                _ha.Push(oR);
                oR = delayed;
                oL *= _gL;
                oR *= _gR;
                if (!dry) FxLive.Blend(l, r, i, inL, inR, oL, oR, _smM);
            }
        }
    }
}
