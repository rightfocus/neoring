using System;
// Движок NeoRing: один каркас, инструменты задаются ручками и режимом.
namespace NeoRing
{
    class Knob1
    {
        public string Key, Name, Unit;
        public double Min, Max, Start, Value;
        public Knob1(string key, string name, string unit, double min, double max, double start)
        {
            Key = key; Name = name; Unit = unit;
            Min = min; Max = max; Start = start; Value = start;
        }
    }

    abstract class OwnKeys
    {
        public string Key, Title, Group, About;
        public Knob1[] Knobs;
        public abstract void Open(int rate);
        public abstract void Down(int key, double vel);
        public abstract void Up(int key);
        public abstract void Bend(double semis);
        public abstract void Hush();
        public abstract void Mix(float[] l, float[] r, int n);
        public abstract bool Quiet { get; }
    }

    class OwnSynth : OwnKeys
    {
        const int K808 = 0, KSub = 1, KReese = 2, KAcid = 3, KPluck = 4, KFm = 5, KWob = 6, KSlap = 7;
        const int KEp = 8, KOrgan = 9, KLead = 10, KPad = 11, KBell = 12, KStr = 13;
        const int RBright = 0, RDrive = 1, RDecay = 2, RGlide = 3, RWidth = 4, RSub = 5;
        const int RRes = 6, RSpeed = 7, RAttack = 8, RDepth = 9, RForm = 10, RRatio = 11, RDrop = 12, RClick = 13;
        const double VG = 0.78, VC = 0.52;

        class V
        {
            public int stage = 4, note, fStage;
            public double vel, env, fEnv, pEnv, clk, clkA, cur, target;
            public double inc, inc2, inc3, st, st2, st3;
            public bool snap, fast, pend;
            public double p1, p2, p3, pm, ps, pc, t1, t2;
            public double ic1, ic2, ic3, ic4, g, k, gT, kT, sat, lfo, side;
            public int pendNote;
            public double pendVel, dLen, dT, fb, lp, dcIn, dcOut;
            public float[] buf;
            public int wp;
            public uint rng;
        }

        int kind, mode, nOsc;
        bool mono, hold, filt, f24, lfoCut, lfoDet;
        double fOct, gainK;
        int[] role;
        double[] kv;
        V[] voices;
        int rate, tick;
        double bend, bendTarget, smC, hushC, glideC, cAtk, cDec, cRel, cFdec, sus, clkAtkC, clkDecC, pEnvC, triLeak, dcA;
        bool quiet;
        readonly object gate = new object();

        public override bool Quiet { get { return quiet; } }

        public OwnSynth(int kind, string key, string title, string group, string about)
        {
            this.kind = kind;
            Key = key; Title = title; Group = group; About = about;
            kv = new double[14];
            mono = kind == K808 || kind == KSub || kind == KReese || kind == KAcid || kind == KFm || kind == KWob || kind == KLead;
            hold = kind != K808 && kind != KPluck && kind != KSlap && kind != KEp && kind != KBell;
            filt = kind == KReese || kind == KAcid || kind == KPluck || kind == KFm || kind == KWob || kind == KLead || kind == KPad || kind == KStr;
            f24 = kind == KAcid || kind == KWob || kind == KLead;
            lfoCut = kind == KWob || kind == KPad;
            lfoDet = kind == KReese || kind == KStr;
            fOct = kind == KAcid ? 4.2 : kind == KPluck ? 2.4 : kind == KFm ? 1.6 : kind == KLead ? 1.3 : kind == KReese ? 0.7 : kind == KWob ? 0.35 : kind == KPad ? 0.45 : kind == KStr ? 0.35 : 0;
            gainK = (kind == KAcid || kind == KWob) ? 0.92 : 1;
            mode = kind == KSub ? 0 : kind == K808 ? 1 : (kind == KFm || kind == KEp || kind == KBell) ? 3 : kind == KSlap ? 4 : kind == KOrgan ? 5 : 2;
            nOsc = kind == KLead ? 3 : (kind == KReese || kind == KPad || kind == KStr) ? 2 : 1;
            Setup();
        }

        Knob1 N(string k, string n, string u, double a, double b, double s) { return new Knob1(k, n, u, a, b, s); }

        void K6(Knob1 a, Knob1 b, Knob1 c, Knob1 d, Knob1 e, Knob1 f, int ra, int rb, int rc, int rd, int re, int rf)
        {
            Knobs = new Knob1[] { a, b, c, d, e, f };
            role = new int[] { ra, rb, rc, rd, re, rf };
        }

        void Setup()
        {
            if (kind == K808) K6(N("decay", "Затухание", "с", 0.15, 2.6, 0.95), N("glide", "Скольжение", "с", 0, 0.35, 0.04), N("drive", "Перегруз", "", 0, 1, 0.42), N("click", "Щелчок", "", 0, 1, 0.55), N("drop", "Падение", "пт", 0, 24, 12), N("sub", "Суб", "", 0, 1, 0.35), RDecay, RGlide, RDrive, RClick, RDrop, RSub);
            else if (kind == KSub) K6(N("bright", "Яркость", "", 0, 1, 0.25), N("drive", "Перегруз", "", 0, 1, 0.18), N("decay", "Затухание", "с", 0.04, 0.8, 0.12), N("glide", "Скольжение", "с", 0, 0.25, 0.02), N("sub", "Суб", "", 0, 1, 0.55), N("width", "Ширина", "", 0, 1, 0.1), RBright, RDrive, RDecay, RGlide, RSub, RWidth);
            else if (kind == KReese) K6(N("bright", "Яркость", "", 0, 1, 0.42), N("drive", "Перегруз", "", 0, 1, 0.38), N("width", "Ширина", "", 0, 1, 0.45), N("speed", "Движение", "Гц", 0.05, 3, 0.22), N("glide", "Скольжение", "с", 0, 0.3, 0.03), N("decay", "Затухание", "с", 0.05, 0.9, 0.16), RBright, RDrive, RWidth, RSpeed, RGlide, RDecay);
            else if (kind == KAcid) K6(N("bright", "Яркость", "", 0, 1, 0.38), N("res", "Резонанс", "", 0, 1, 0.62), N("decay", "Затухание", "с", 0.04, 0.55, 0.16), N("glide", "Скольжение", "с", 0, 0.28, 0.05), N("drive", "Перегруз", "", 0, 1, 0.3), N("form", "Форма", "", 0, 1, 0.25), RBright, RRes, RDecay, RGlide, RDrive, RForm);
            else if (kind == KPluck) K6(N("bright", "Яркость", "", 0, 1, 0.62), N("decay", "Затухание", "с", 0.05, 0.7, 0.22), N("drive", "Перегруз", "", 0, 1, 0.2), N("width", "Ширина", "", 0, 1, 0.3), N("sub", "Суб", "", 0, 1, 0.28), N("res", "Резонанс", "", 0, 1, 0.28), RBright, RDecay, RDrive, RWidth, RSub, RRes);
            else if (kind == KFm) K6(N("bright", "Яркость", "", 0, 1, 0.55), N("ratio", "Соотношение", "", 0.5, 6, 1.5), N("decay", "Затухание", "с", 0.05, 0.8, 0.18), N("drive", "Перегруз", "", 0, 1, 0.36), N("glide", "Скольжение", "с", 0, 0.25, 0.02), N("sub", "Суб", "", 0, 1, 0.4), RBright, RRatio, RDecay, RDrive, RGlide, RSub);
            else if (kind == KWob) K6(N("speed", "Скорость", "Гц", 0.15, 10, 3.2), N("bright", "Яркость", "", 0, 1, 0.48), N("depth", "Глубина", "", 0, 1, 0.55), N("res", "Резонанс", "", 0, 1, 0.48), N("drive", "Перегруз", "", 0, 1, 0.32), N("decay", "Затухание", "с", 0.05, 0.7, 0.14), RSpeed, RBright, RDepth, RRes, RDrive, RDecay);
            else if (kind == KSlap) K6(N("bright", "Яркость", "", 0, 1, 0.58), N("decay", "Затухание", "с", 0.12, 2.2, 0.7), N("click", "Щелчок", "", 0, 1, 0.6), N("width", "Ширина", "", 0, 1, 0.28), N("drive", "Перегруз", "", 0, 1, 0.22), N("sub", "Суб", "", 0, 1, 0.34), RBright, RDecay, RClick, RWidth, RDrive, RSub);
            else if (kind == KEp) K6(N("bright", "Яркость", "", 0, 1, 0.48), N("decay", "Затухание", "с", 0.15, 2.8, 0.9), N("ratio", "Соотношение", "", 1, 12, 5.2), N("width", "Ширина", "", 0, 1, 0.35), N("drive", "Перегруз", "", 0, 1, 0.12), N("click", "Щелчок", "", 0, 1, 0.35), RBright, RDecay, RRatio, RWidth, RDrive, RClick);
            else if (kind == KOrgan) K6(N("bright", "Яркость", "", 0, 1, 0.45), N("sub", "Суб", "", 0, 1, 0.3), N("drive", "Перегруз", "", 0, 1, 0.12), N("width", "Ширина", "", 0, 1, 0.25), N("decay", "Затухание", "с", 0.03, 0.6, 0.09), N("click", "Щелчок", "", 0, 1, 0.3), RBright, RSub, RDrive, RWidth, RDecay, RClick);
            else if (kind == KLead) K6(N("bright", "Яркость", "", 0, 1, 0.58), N("glide", "Скольжение", "с", 0, 0.4, 0.06), N("width", "Ширина", "", 0, 1, 0.32), N("drive", "Перегруз", "", 0, 1, 0.28), N("decay", "Затухание", "с", 0.04, 0.7, 0.12), N("res", "Резонанс", "", 0, 1, 0.22), RBright, RGlide, RWidth, RDrive, RDecay, RRes);
            else if (kind == KPad) K6(N("atk", "Атака", "с", 0.08, 1.8, 0.55), N("bright", "Яркость", "", 0, 1, 0.4), N("width", "Ширина", "", 0, 1, 0.7), N("decay", "Затухание", "с", 0.2, 2.4, 0.8), N("drive", "Перегруз", "", 0, 1, 0.1), N("speed", "Движение", "Гц", 0.03, 1.2, 0.12), RAttack, RBright, RWidth, RDecay, RDrive, RSpeed);
            else if (kind == KBell) K6(N("bright", "Яркость", "", 0, 1, 0.42), N("decay", "Затухание", "с", 0.25, 3.5, 1.4), N("ratio", "Соотношение", "", 1.5, 9, 3.51), N("width", "Ширина", "", 0, 1, 0.4), N("drive", "Перегруз", "", 0, 1, 0.08), N("sub", "Суб", "", 0, 1, 0.2), RBright, RDecay, RRatio, RWidth, RDrive, RSub);
            else K6(N("atk", "Атака", "с", 0.03, 0.9, 0.16), N("bright", "Яркость", "", 0, 1, 0.55), N("width", "Ширина", "", 0, 1, 0.48), N("speed", "Движение", "Гц", 0.08, 2.5, 0.35), N("decay", "Затухание", "с", 0.08, 1.6, 0.35), N("drive", "Перегруз", "", 0, 1, 0.12), RAttack, RBright, RWidth, RSpeed, RDecay, RDrive);
        }

        static double Clamp(double v, double a, double b)
        {
            if (v != v) return (a + b) * 0.5;
            if (v < a) return a;
            return v > b ? b : v;
        }
        static double ExpC(double sec, int sr)
        {
            if (sec < 0.0008) sec = 0.0008;
            if (sec > 12) sec = 12;
            double e = Math.Exp(-1.0 / (sec * sr));
            if (e < 0) e = 0;
            if (e > 0.999999) e = 0.999999;
            return 1.0 - e;
        }
        static double Hz(double midi) { return 440.0 * Math.Pow(2.0, (Clamp(midi, 0, 156) - 69.0) / 12.0); }
        static double Tanh(double x)
        {
            if (x != x) return 0;
            if (x > 3.5) return 1;
            if (x < -3.5) return -1;
            double y = x * (27.0 + x * x) / (27.0 + 9.0 * x * x);
            if (y > 1) return 1;
            if (y < -1) return -1;
            return y;
        }
        // polyBLEP: пила, квадрат и треугольник без ступенек на стыке периода.
        static double Blep(double t, double dt)
        {
            if (dt <= 1e-8) return 0;
            if (t < dt) { t /= dt; return t + t - t * t - 1.0; }
            if (t > 1.0 - dt) { t = (t - 1.0) / dt; return t * t + t + t + 1.0; }
            return 0;
        }
        static double Saw(double t, double dt) { return 2.0 * t - 1.0 - Blep(t, dt); }
        static double Sqr(double t, double dt)
        {
            double v = t < 0.5 ? 1.0 : -1.0;
            v += Blep(t, dt);
            double t2 = t + 0.5;
            if (t2 >= 1.0) t2 -= 1.0;
            return v - Blep(t2, dt);
        }
        static double Sin1(double t)
        {
            double x = t < 0.25 ? 4.0 * t : (t < 0.75 ? 2.0 - 4.0 * t : 4.0 * t - 4.0);
            return x * (1.5 - 0.5 * x * x);
        }
        static double Wrap(double p)
        {
            if (p >= 0 && p < 1) return p;
            if (p != p) return 0;
            if (p >= 1 && p < 2) return p - 1;
            p -= Math.Floor(p);
            return (p < 0 || p >= 1) ? 0 : p;
        }
        static void Step(ref double p, double inc)
        {
            p += inc;
            if (p >= 1 && p < 2) p -= 1;
            else if (p < 0 || p >= 2) p = Wrap(p);
        }
        double Sn(ref double p, double inc)
        {
            p = Wrap(p);
            double s = Sin1(p);
            Step(ref p, inc);
            return s;
        }
        double KnobOf(int i) { Knob1 k = Knobs[i]; return Clamp(k.Value, k.Min, k.Max); }

        void Defaults()
        {
            kv[RBright] = 0.55; kv[RDrive] = 0.15; kv[RDecay] = 0.3; kv[RGlide] = 0;
            kv[RWidth] = 0; kv[RSub] = 0.3; kv[RRes] = 0.15; kv[RSpeed] = 0.4;
            kv[RAttack] = 0.02; kv[RDepth] = 0.4; kv[RForm] = 0.2; kv[RRatio] = 2;
            kv[RDrop] = 0; kv[RClick] = 0.3;
            for (int i = 0; i < Knobs.Length; i++) kv[role[i]] = KnobOf(i);
        }

        public override void Open(int sr)
        {
            lock (gate)
            {
                if (sr < 8000) sr = 8000;
                if (sr > 192000) sr = 192000;
                rate = sr;
                int n = mono ? 1 : 16;
                voices = new V[n];
                for (int i = 0; i < n; i++)
                {
                    V v = new V();
                    v.stage = 4;
                    v.rng = 1000u + (uint)(i + 1) * 997u;
                    if (kind == KSlap) v.buf = new float[32768];
                    voices[i] = v;
                }
                tick = 0; bend = bendTarget = 0;
                smC = ExpC(0.012, rate); hushC = ExpC(0.007, rate);
                clkAtkC = ExpC(0.0016, rate); clkDecC = ExpC(0.02, rate); pEnvC = ExpC(0.05, rate);
                triLeak = 1.0 - 40.0 / rate; if (triLeak < 0.99) triLeak = 0.99;
                dcA = 1.0 - 50.0 / rate; if (dcA < 0.98) dcA = 0.98;
                Defaults(); Coefs(); quiet = true;
            }
        }

        void Coefs()
        {
            double d = kv[RDecay];
            if (d < 0.02) d = 0.02;
            double a = kv[RAttack];
            if (kind != KPad && kind != KStr) a = (kind == K808 || kind == KPluck || kind == KSlap) ? 0.003 : 0.008;
            if (a < 0.002) a = 0.002;
            cAtk = ExpC(a, rate);
            sus = hold ? ((kind == KOrgan || kind == KPad) ? 1.0 : 0.9) : 0;
            cDec = ExpC(hold ? 0.12 : d, rate);
            cRel = hold ? ExpC(d, rate) : cDec;
            double fd = kind == KAcid ? d : (kind == K808 ? 0.04 : d * 0.45);
            if (fd < 0.02) fd = 0.02;
            cFdec = ExpC(fd, rate);
            double gs = kv[RGlide];
            glideC = gs < 0.001 ? 1.0 : ExpC(gs, rate);
        }
        void Smooth()
        {
            for (int i = 0; i < Knobs.Length; i++) kv[role[i]] += (KnobOf(i) - kv[role[i]]) * smC;
            bend = Clamp(bend + (bendTarget - bend) * smC, -48, 48);
        }
        double DetOf(V v)
        {
            double span = kind == KReese ? 26.0 : (kind == KLead ? 18.0 : 14.0);
            double cents = kv[RWidth] * span;
            if (cents < 0) cents = 0;
            if (cents > 80) cents = 80;
            if (lfoDet) cents *= 0.55 + 0.45 * (0.5 + 0.5 * Sin1(Wrap(v.lfo)));
            return Math.Pow(2.0, cents / 1200.0);
        }
        void Pitch(V v, bool now)
        {
            double semi = v.cur + bend;
            if (kind == K808) semi += v.pEnv * kv[RDrop];
            double inc = Hz(semi) / rate;
            if (inc > 0.45) inc = 0.45;
            if (inc < 1e-6) inc = 1e-6;
            double det = DetOf(v);
            double i2 = inc * det; if (i2 > 0.48) i2 = 0.48;
            double i3 = inc / det; if (i3 > 0.48) i3 = 0.48;
            if (now) { v.inc = inc; v.inc2 = i2; v.inc3 = i3; v.st = v.st2 = v.st3 = 0; v.snap = false; }
            else { v.st = (inc - v.inc) / 32.0; v.st2 = (i2 - v.inc2) / 32.0; v.st3 = (i3 - v.inc3) / 32.0; }
            if (kind != KSlap) return;
            double hz = inc * rate;
            if (hz < 8) hz = 8;
            double period = rate / hz;
            double damp = 0.18 + (1.0 - Clamp(kv[RBright], 0, 1)) * 0.62;
            double w = 6.283185307179586 / period;
            double phi = Math.Atan2(damp * Math.Sin(w), 1.0 - damp * Math.Cos(w));
            double len = period - phi / w;
            if (len < 2) len = 2;
            if (len > 30000) len = 30000;
            v.dT = len;
            double lossT = kv[RDecay];
            if (lossT < 0.05) lossT = 0.05;
            v.fb = Math.Exp(-6.91 * len / (lossT * rate));
            if (v.fb > 0.9999) v.fb = 0.9999;
            if (v.fb < 0.9) v.fb = 0.9;
            if (now || v.dLen < 2) v.dLen = len;
        }
        // TPT SVF: 12 дБ, для кислотного и лида второй каскад даёт 24 дБ.
        void Cut(V v)
        {
            if (!filt) return;
            double br = Clamp(kv[RBright], 0, 1);
            double fc = 50.0 * Math.Pow(2.0, br * 7.5 + fOct * v.fEnv + (v.cur - 48.0) / 60.0);
            if (lfoCut) fc *= Math.Pow(2.0, Sin1(Wrap(v.lfo)) * (kind == KWob ? kv[RDepth] * 2.4 : 0.35));
            if (fc < 28) fc = 28;
            if (fc > rate * 0.42) fc = rate * 0.42;
            v.gT = Math.Tan(Math.PI * fc / rate);
            v.kT = 1.9 - Clamp(kv[RRes], 0, 1) * 1.55;
            if (v.g < 1e-4) v.g = v.gT;
            if (v.k < 0.1) v.k = v.kT;
        }
        void Control()
        {
            Coefs();
            if (voices == null) return;
            for (int i = 0; i < voices.Length; i++)
            {
                V v = voices[i];
                if (v.stage == 4 && !v.pend) continue;
                Pitch(v, v.snap); Cut(v);
            }
        }
        void ResetPh(V v, int key)
        {
            double b = (key * 17 % 100) * 0.01;
            v.p1 = b; v.p2 = Wrap(b + 0.37); v.p3 = Wrap(b + 0.69);
            v.pm = Wrap(b + 0.13); v.ps = Wrap(b * 0.5); v.pc = Wrap(b + 0.21);
            v.t1 = v.t2 = v.ic1 = v.ic2 = v.ic3 = v.ic4 = 0;
            v.sat = v.lp = v.dcIn = v.dcOut = v.side = 0;
        }
        double Rnd(V v)
        {
            v.rng = v.rng * 1664525u + 1013904223u;
            return ((v.rng >> 8) & 16777215u) / 16777215.0;
        }

        void Pluck(V v, double amp)
        {
            int n = v.buf.Length;
            int len = (int)v.dLen + 2;
            if (len < 4) len = 4;
            if (len > n - 2) len = n - 2;
            for (int i = 0; i < len; i++)
            {
                int idx = v.wp - 1 - i;
                if (idx < 0) idx += n;
                v.buf[idx] = (float)((Rnd(v) * 2 - 1) * amp);
            }
            v.lp = v.dcIn = v.dcOut = 0;
        }

        void Go(V v, int key, double vel, bool keep)
        {
            bool fresh = v.stage == 4 || v.env < 0.001;
            v.pend = false; v.fast = false;
            v.note = key; v.target = key; v.vel = vel;
            v.fStage = 0; v.pEnv = 1; v.clk = 1; v.clkA = 0;
            v.stage = 0;
            if (fresh || !keep)
            {
                v.cur = key; v.snap = true;
                ResetPh(v, key);
                if (rate > 0)
                {
                    Pitch(v, true); Cut(v);
                    v.g = v.gT; v.k = v.kT;
                }
                if (kind == KSlap && v.buf != null) Pluck(v, 0.32 + Clamp(kv[RClick], 0, 1) * 0.5);
            }
            else if (kind == K808 && rate > 0) Pitch(v, true);
        }

        void Arm(V v, int key, double vel) { v.pend = true; v.pendNote = key; v.pendVel = vel; v.stage = 3; v.fast = true; }
        public override void Down(int key, double vel)
        {
            lock (gate)
            {
                if (voices == null) return;
                key = (int)Clamp(key, 0, 127);
                vel = Clamp(vel, 0, 1);
                quiet = false;
                if (mono) { Go(voices[0], key, vel, voices[0].stage != 4); return; }
                V same = null, free = null, weak = null;
                double we = 1000;
                for (int i = 0; i < voices.Length; i++)
                {
                    V v = voices[i];
                    if (v.stage != 4 && v.note == key && !v.pend) same = v;
                    if (v.stage == 4 && free == null && !v.pend) free = v;
                    double e = v.stage == 4 ? -1 : (v.stage == 3 ? v.env - 0.25 : v.env);
                    if (e < we) { we = e; weak = v; }
                }
                if (same != null)
                {
                    if (hold && same.env > 0.03) Go(same, key, vel, true);
                    else if (same.env <= 0.03) Go(same, key, vel, false);
                    else Arm(same, key, vel);
                    return;
                }
                if (free != null) { Go(free, key, vel, false); return; }
                if (weak == null) return;
                if (weak.env < 0.001) Go(weak, key, vel, false);
                else Arm(weak, key, vel);
            }
        }

        public override void Up(int key)
        {
            lock (gate)
            {
                if (voices == null || !hold) return;
                for (int i = 0; i < voices.Length; i++)
                    if (voices[i].note == key && voices[i].stage < 3 && !voices[i].pend) voices[i].stage = 3;
            }
        }
        public override void Bend(double semis) { lock (gate) { bendTarget = Clamp(semis, -48, 48); } }
        public override void Hush()
        {
            lock (gate)
            {
                if (voices == null) return;
                for (int i = 0; i < voices.Length; i++)
                    if (voices[i].stage != 4) { voices[i].stage = 3; voices[i].fast = true; voices[i].pend = false; }
            }
        }
        void Kill(V v)
        {
            v.env = 0; v.stage = 4; v.fast = false;
            v.ic1 = v.ic2 = v.ic3 = v.ic4 = v.sat = v.side = v.t1 = v.t2 = v.lp = 0;
        }

        void Env(V v)
        {
            if (v.stage == 0)
            {
                v.env += (1.04 - v.env) * cAtk;
                if (v.env >= 1) { v.env = 1; v.stage = 1; }
            }
            else if (v.stage == 1)
            {
                v.env += (sus - v.env) * cDec;
                if (!hold && v.env < 0.0008) { Kill(v); return; }
                if (hold && v.env < sus + 0.002 && v.env > sus - 0.02) { v.stage = 2; v.env = sus; }
            }
            else if (v.stage == 3)
            {
                v.env += (0 - v.env) * (v.fast ? hushC : cRel);
                if (v.env < 0.0008) { Kill(v); return; }
            }
            if (v.env < 1e-8) v.env = 0;
            if (v.fStage == 0) { v.fEnv += (1.02 - v.fEnv) * clkAtkC; if (v.fEnv >= 1) { v.fEnv = 1; v.fStage = 1; } }
            else v.fEnv += (0 - v.fEnv) * cFdec;
            if (v.fEnv < 1e-6) v.fEnv = 0;
            v.pEnv += (0 - v.pEnv) * pEnvC; if (v.pEnv < 1e-5) v.pEnv = 0;
            v.clkA += (1 - v.clkA) * clkAtkC; v.clk += (0 - v.clk) * clkDecC; if (v.clk < 1e-5) v.clk = 0;
        }

        double Tri(ref double s, double sq, double inc)
        {
            s = (s + sq * 4.0 * inc) * triLeak;
            if (s > 1.4) s = 1.4;
            if (s < -1.4) s = -1.4;
            if (s < 1e-15 && s > -1e-15) s = 0;
            return s;
        }

        double Lp(ref double a, ref double b, double x, double g, double kk)
        {
            double den = 1.0 + g * (g + kk);
            if (den < 1e-8) den = 1e-8;
            double v1 = (a + g * (x - b)) / den;
            double v2 = b + g * v1;
            a = 2.0 * v1 - a; b = 2.0 * v2 - b;
            if (a < 1e-15 && a > -1e-15) a = 0;
            if (b < 1e-15 && b > -1e-15) b = 0;
            if (v2 != v2 || v2 > 8 || v2 < -8) { a = 0; b = 0; return 0; }
            return v2;
        }

        double Filt(V v, double x)
        {
            v.g += (v.gT - v.g) * 0.14; v.k += (v.kT - v.k) * 0.14;
            if (v.g < 1e-5) v.g = 1e-5; if (v.g > 8) v.g = 8; if (v.k < 0.18) v.k = 0.18;
            x = Lp(ref v.ic1, ref v.ic2, x, v.g, v.k);
            if (f24) x = Lp(ref v.ic3, ref v.ic4, x, v.g, v.k + 0.15);
            return x;
        }
        double Sat(V v, double x, double drive)
        {
            if (drive < 0.8) drive = 0.8;
            double y = 0.5 * (Tanh(0.5 * (v.sat + x) * drive) + Tanh(x * drive));
            v.sat = x;
            double nrm = Tanh(drive); if (nrm < 0.25) nrm = 0.25;
            y /= nrm;
            if (y != y) { v.sat = 0; return 0; }
            if (y > 1.8) return 1.8;
            if (y < -1.8) return -1.8;
            return y;
        }

        double Analog(V v)
        {
            v.p1 = Wrap(v.p1);
            double a, m;
            if (kind == KAcid)
            {
                double form = Clamp(kv[RForm], 0, 1);
                m = Saw(v.p1, v.inc) * (1 - form) + Sqr(v.p1, v.inc) * form;
                Step(ref v.p1, v.inc);
                v.side = 0;
                return m;
            }
            a = Saw(v.p1, v.inc);
            Step(ref v.p1, v.inc);
            if (kind == KPad || kind == KStr)
            {
                v.p3 = Wrap(v.p3);
                double tr = Tri(ref v.t1, Sqr(v.p3, v.inc), v.inc);
                Step(ref v.p3, v.inc);
                double br = Clamp(kv[RBright], 0, 1);
                a = kind == KStr ? a * (0.55 + 0.45 * br) + tr * (1 - br) * 0.7 : a * (0.4 + 0.6 * br) + tr * (0.85 - 0.5 * br);
            }
            if (nOsc < 2) { m = a; v.side = 0; }
            else
            {
                v.p2 = Wrap(v.p2);
                double b = Saw(v.p2, v.inc2);
                Step(ref v.p2, v.inc2);
                if (nOsc < 3) { m = 0.5 * (a + b); v.side = 0.5 * (a - b); }
                else
                {
                    double c = Saw(Wrap(v.pc), v.inc3);
                    Step(ref v.pc, v.inc3);
                    m = (a + b + c) / 3.0; v.side = 0.5 * (a - c);
                }
            }
            if (kind == KPluck)
            {
                double sm = Clamp(kv[RSub], 0, 1);
                m = m * (1 - sm * 0.35) + Sn(ref v.ps, v.inc * 0.5) * sm * 0.55;
            }
            return m;
        }

        double DoSub(V v)
        {
            double s = Sn(ref v.p1, v.inc);
            v.p2 = Wrap(v.p2);
            double h = Tri(ref v.t1, Sqr(v.p2, v.inc * 2), v.inc * 2);
            Step(ref v.p2, v.inc * 2);
            double br = Clamp(kv[RBright], 0, 1);
            double sm = Clamp(kv[RSub], 0, 1);
            double m = s * (1 - br * 0.25) + h * br * 0.22;
            m = m * (1 - sm * 0.4) + Sn(ref v.ps, v.inc * 0.5) * sm * 0.85;
            v.side = h * 0.15;
            return m;
        }

        double Do808(V v)
        {
            double sm = Clamp(kv[RSub], 0, 1);
            double m = Sn(ref v.p1, v.inc) * (1 - sm * 0.25) + Sn(ref v.ps, v.inc * 0.5) * sm * 0.7;
            double ck = v.clkA * v.clk * Clamp(kv[RClick], 0, 1);
            if (ck > 0.001) m += ((Rnd(v) * 2 - 1) * 0.55 + Sn(ref v.pc, v.inc * 7) * 0.45) * ck * 0.2;
            v.side = 0;
            return m;
        }

        double DoFm(V v)
        {
            double ratio = Clamp(kv[RRatio], 0.5, 12);
            double br = Clamp(kv[RBright], 0, 1);
            double idx = kind == KBell ? 0.08 + br * 0.85 : (kind == KEp ? 0.04 + br * 0.62 : 0.12 + br * 1.35);
            idx *= kind == KFm ? (0.4 + 0.6 * v.fEnv) : (0.15 + 0.85 * v.fEnv);
            double mod = Sn(ref v.pm, v.inc * ratio);
            double car = Sin1(Wrap(v.p1 + mod * idx));
            Step(ref v.p1, v.inc);
            double m = car;
            if (kind == KEp)
            {
                double ck = v.clkA * v.clk * Clamp(kv[RClick], 0, 1);
                m = car * 0.72 + Sn(ref v.p2, v.inc * 2.003) * 0.28 + (Rnd(v) * 2 - 1) * ck * 0.08;
            }
            else if (kind == KBell) m = car * (1 - Clamp(kv[RSub], 0, 1) * 0.25) + Sn(ref v.ps, v.inc) * Clamp(kv[RSub], 0, 1) * 0.3;
            else m = car * (1 - Clamp(kv[RSub], 0, 1) * 0.3) + Sn(ref v.ps, v.inc * 0.5) * Clamp(kv[RSub], 0, 1) * 0.5;
            v.side = mod * 0.08;
            return m;
        }

        double ReadKs(V v, double len)
        {
            int n = v.buf.Length;
            double pos = v.wp - len; pos %= n; if (pos < 0) pos += n;
            int i0 = (int)pos; if (i0 < 0) i0 = 0; if (i0 >= n) i0 = 0;
            int i1 = i0 + 1; if (i1 >= n) i1 = 0;
            double fr = pos - (int)pos;
            return v.buf[i0] * (1 - fr) + v.buf[i1] * fr;
        }

        double DoKs(V v)
        {
            if (v.buf == null) return 0;
            v.dLen += (v.dT - v.dLen) * 0.004;
            if (v.dLen < 2) v.dLen = 2;
            double damp = 0.18 + (1.0 - Clamp(kv[RBright], 0, 1)) * 0.62;
            double x = ReadKs(v, v.dLen);
            double y = (1 - damp) * x + damp * v.lp;
            v.lp = (y < 1e-12 && y > -1e-12) ? 0 : y;
            double z = y - v.dcIn + dcA * v.dcOut;
            v.dcIn = y; v.dcOut = z;
            if (v.dcOut < 1e-12 && v.dcOut > -1e-12) v.dcOut = 0;
            double w = z * v.fb;
            if (w != w || w > 1.2) w = w != w ? 0 : 1.2;
            if (w < -1.2) w = -1.2;
            v.buf[v.wp] = (float)w;
            if (++v.wp >= v.buf.Length) v.wp = 0;
            double sm = Clamp(kv[RSub], 0, 1);
            double m = z * 1.55 * (1 - sm * 0.25) + Sn(ref v.p1, v.inc) * sm * 0.45;
            v.side = z * 0.1;
            return m;
        }

        double DoOrg(V v)
        {
            double br = Clamp(kv[RBright], 0, 1), sm = Clamp(kv[RSub], 0, 1);
            double a1 = 0.52, a2 = 0.12 + br * 0.38, a3 = br * 0.26, a4 = br * br * 0.16, aS = sm * 0.48;
            double sum = a1 + a2 + a3 + a4 + aS;
            if (sum < 0.2) sum = 0.2;
            double s1 = Sn(ref v.p1, v.inc), s2 = Sn(ref v.p2, v.inc * 2), s3 = Sn(ref v.p3, v.inc * 3);
            double s4 = Sn(ref v.pm, v.inc * 4), sS = Sn(ref v.ps, v.inc * 0.5);
            double m = (s1 * a1 + s2 * a2 + s3 * a3 + s4 * a4 + sS * aS) / sum;
            if (v.stage == 0) m += (Rnd(v) * 2 - 1) * Clamp(kv[RClick], 0, 1) * (1 - v.env) * 0.12;
            v.side = s2 * 0.2;
            return m;
        }

        double VoiceOsc(V v)
        {
            double x;
            if (mode == 0) x = DoSub(v);
            else if (mode == 1) x = Do808(v);
            else if (mode == 3) x = DoFm(v);
            else if (mode == 4) x = DoKs(v);
            else if (mode == 5) x = DoOrg(v);
            else x = Analog(v);
            if (x != x || x > 4 || x < -4) return 0;
            return x;
        }

        void Tick(V v, ref double accL, ref double accR)
        {
            if (v.pend && v.env < 0.001) Go(v, v.pendNote, v.pendVel, false);
            if (v.stage == 4) return;
            if (!mono || kv[RGlide] < 0.001) v.cur = v.target;
            else v.cur += (v.target - v.cur) * glideC;
            v.inc += v.st; v.inc2 += v.st2; v.inc3 += v.st3;
            if (v.inc < 1e-6) v.inc = 1e-6;
            if (v.inc > 0.48) v.inc = 0.48;
            if (lfoCut || lfoDet)
            {
                double sp = kv[RSpeed]; if (sp < 0.02) sp = 0.02; if (sp > 20) sp = 20;
                v.lfo += sp / rate; if (v.lfo >= 1) v.lfo -= 1;
            }
            Env(v);
            if (v.stage == 4) return;
            double x = Sat(v, (filt ? Filt(v, VoiceOsc(v) * gainK) : VoiceOsc(v) * gainK), 1.0 + Clamp(kv[RDrive], 0, 1) * 3.4);
            double y = VC * Tanh((x * v.env * v.vel * VG) / VC);
            if (y != y) y = 0;
            double s = v.side * y * Clamp(kv[RWidth], 0, 1) * 0.1;
            if (s != s) s = 0;
            accL += y + s;
            accR += y - s;
        }

        void Refresh()
        {
            if (voices == null) { quiet = true; return; }
            for (int i = 0; i < voices.Length; i++)
                if (voices[i].stage != 4 || voices[i].pend) { quiet = false; return; }
            quiet = true;
        }

        public override void Mix(float[] l, float[] r, int n)
        {
            lock (gate)
            {
                if (voices == null || rate <= 0 || l == null || r == null || n <= 0) return;
                if (n > l.Length) n = l.Length;
                if (n > r.Length) n = r.Length;
                for (int i = 0; i < n; i++)
                {
                    Smooth();
                    if ((tick & 31) == 0) Control();
                    tick++;
                    double accL = 0, accR = 0;
                    for (int vi = 0; vi < voices.Length; vi++) Tick(voices[vi], ref accL, ref accR);
                    l[i] += (float)Tanh(accL);
                    r[i] += (float)Tanh(accR);
                }
                Refresh();
            }
        }
    }

    static class KeysShelf
    {
        public static readonly string[][] All = new string[][] {
            new string[] { "808", "808 бас", "Басы", "Гулкий синус со щелчком и долгим хвостом" }, new string[] { "sub", "Саб", "Басы", "Ровный низкий синус" },
            new string[] { "reese", "Рис", "Басы", "Расстроенные пилы медленно дышат" }, new string[] { "acid", "Кислотный", "Басы", "Пила сквозь визжащий фильтр со скольжением" },
            new string[] { "pluck", "Щипковый бас", "Басы", "Короткий яркий щипок" }, new string[] { "fm", "FM-бас", "Басы", "Плотный удар и гудящее тело" },
            new string[] { "wob", "Вобл", "Басы", "Пила, фильтр которой качается" }, new string[] { "slap", "Бас-гитара", "Басы", "Упругая струна с хлопком" },
            new string[] { "epiano", "Электропианино", "Клавиши", "Мягкий молоточек и тёплый звон" }, new string[] { "organ", "Орган", "Клавиши", "Ровные тянущиеся трубы" },
            new string[] { "lead", "Лид", "Клавиши", "Три пилы со скольжением между нот" }, new string[] { "pad", "Пэд", "Клавиши", "Медленное широкое полотно" },
            new string[] { "bell", "Колокольчики", "Клавиши", "Чистый звон с долгим затуханием" }, new string[] { "strings", "Струнные", "Клавиши", "Тёплые смычки с лёгким хором" } };
        public static OwnKeys Make(string key)
        {
            if (key == null) return null;
            for (int i = 0; i < All.Length; i++) if (All[i][0] == key) return new OwnSynth(i, All[i][0], All[i][1], All[i][2], All[i][3]);
            return null;
        }
    }
}
