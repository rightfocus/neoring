// Эквалайзер, динамика, тон и автотюн. Звук считается в Run без выделений памяти.
using System;

namespace NeoRing
{
    static class FxCalc
    {
        internal static double Clean(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return 0;
            if (x < 1e-15 && x > -1e-15) return 0;
            return x;
        }

        internal static float Out(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return 0f;
            if (x > 16) x = 16;
            else if (x < -16) x = -16;
            if (x < 1e-15 && x > -1e-15) return 0f;
            return (float)x;
        }

        internal static double Clamp(double x, double a, double b)
        {
            if (x < a) return a;
            if (x > b) return b;
            return x;
        }

        internal static double Db(double db) { return Math.Pow(10.0, db / 20.0); }

        internal static double Move(double cur, double tgt, double k)
        {
            double d = tgt - cur;
            if (d < 1e-8 && d > -1e-8) return tgt;
            return cur + d * k;
        }

        // Доля сглаживания за один отсчёт. ms — постоянная времени.
        internal static double Coef(double ms, double rate)
        {
            if (ms < 0.0001) return 1;
            if (rate < 1) return 1;
            double c = 1 - Math.Exp(-1000.0 / (ms * rate));
            if (c < 0) return 0;
            if (c > 1) return 1;
            return c;
        }
    }

    // Семь полос RBJ: полки по краям, пять средних с добротностью, срез низа и общий уровень.
    class FxEq : OwnFx
    {
        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "lsF", Name = "Низ, частота", Unit = "Гц", Min = 30, Max = 400, Usual = 90, Log = true },
            new FxKnob { Id = "lsG", Name = "Низ, усиление", Unit = "дБ", Min = -18, Max = 18, Usual = 0 },
            new FxKnob { Id = "aF", Name = "Полоса 1, частота", Unit = "Гц", Min = 40, Max = 600, Usual = 150, Log = true },
            new FxKnob { Id = "aG", Name = "Полоса 1, усиление", Unit = "дБ", Min = -18, Max = 18, Usual = 0 },
            new FxKnob { Id = "aQ", Name = "Полоса 1, острота", Unit = "", Min = 0.3, Max = 8, Usual = 1, Log = true },
            new FxKnob { Id = "bF", Name = "Полоса 2, частота", Unit = "Гц", Min = 80, Max = 1600, Usual = 400, Log = true },
            new FxKnob { Id = "bG", Name = "Полоса 2, усиление", Unit = "дБ", Min = -18, Max = 18, Usual = 0 },
            new FxKnob { Id = "bQ", Name = "Полоса 2, острота", Unit = "", Min = 0.3, Max = 8, Usual = 1, Log = true },
            new FxKnob { Id = "cF", Name = "Полоса 3, частота", Unit = "Гц", Min = 200, Max = 5000, Usual = 1000, Log = true },
            new FxKnob { Id = "cG", Name = "Полоса 3, усиление", Unit = "дБ", Min = -18, Max = 18, Usual = 0 },
            new FxKnob { Id = "cQ", Name = "Полоса 3, острота", Unit = "", Min = 0.3, Max = 8, Usual = 1, Log = true },
            new FxKnob { Id = "dF", Name = "Полоса 4, частота", Unit = "Гц", Min = 500, Max = 8000, Usual = 2500, Log = true },
            new FxKnob { Id = "dG", Name = "Полоса 4, усиление", Unit = "дБ", Min = -18, Max = 18, Usual = 0 },
            new FxKnob { Id = "dQ", Name = "Полоса 4, острота", Unit = "", Min = 0.3, Max = 8, Usual = 1, Log = true },
            new FxKnob { Id = "eF", Name = "Полоса 5, частота", Unit = "Гц", Min = 1000, Max = 16000, Usual = 6000, Log = true },
            new FxKnob { Id = "eG", Name = "Полоса 5, усиление", Unit = "дБ", Min = -18, Max = 18, Usual = 0 },
            new FxKnob { Id = "eQ", Name = "Полоса 5, острота", Unit = "", Min = 0.3, Max = 8, Usual = 1, Log = true },
            new FxKnob { Id = "hsF", Name = "Верх, частота", Unit = "Гц", Min = 2000, Max = 18000, Usual = 10000, Log = true },
            new FxKnob { Id = "hsG", Name = "Верх, усиление", Unit = "дБ", Min = -18, Max = 18, Usual = 0 },
            new FxKnob { Id = "cut", Name = "Срез низа", Min = 0, Max = 1, Usual = 0, Marks = new string[] { "Выкл", "Вкл" } },
            new FxKnob { Id = "cutF", Name = "Срез, частота", Unit = "Гц", Min = 20, Max = 400, Usual = 80, Log = true },
            new FxKnob { Id = "out", Name = "Общий уровень", Unit = "дБ", Min = -18, Max = 18, Usual = 0 }
        };
        static readonly FxPreset[] Pr = new FxPreset[] {
            new FxPreset("Ровно", 90, 0, 150, 0, 1, 400, 0, 1, 1000, 0, 1, 2500, 0, 1, 6000, 0, 1, 10000, 0, 0, 80, 0),
            new FxPreset("Голос", 100, -0.5, 200, -2.5, 0.9, 450, 0, 1, 1000, 0.8, 1, 3200, 3.2, 1.2, 7000, 1.5, 1, 11000, 2, 1, 90, 0),
            new FxPreset("Бас", 60, 4.5, 120, 1.5, 0.8, 350, -2.5, 1.2, 800, -1.5, 1, 2000, 2, 1, 5000, 1, 0.8, 8000, 1, 0, 40, 0),
            new FxPreset("Ясность", 80, 0, 180, -1, 1, 500, 0, 1, 1200, 1, 1, 3500, 2.5, 1, 8000, 2, 0.8, 12000, 3, 1, 60, 0),
            new FxPreset("Тёплый", 150, 3, 250, 1, 0.7, 500, 0.5, 0.8, 1500, -1.5, 1, 3000, -1, 0.8, 6000, -1.5, 1, 9000, -2, 0, 30, 0),
            new FxPreset("Радио", 200, -4, 350, -2, 1, 700, 0, 1, 1400, 5, 2, 2500, 3, 1.4, 4500, -3, 1, 5000, -6, 1, 300, 2)
        };

        public override string Key { get { return "eq"; } }
        public override string Title { get { return "Эквалайзер"; } }
        public override string About { get { return "Делает низ, середину и верх громче или тише."; } }
        public override string Group { get { return "eq"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pr; } }
        public override double Tail { get { return 0.2; } }

        double[] sm, cf, z;
        double sK, outLin;
        int tick, rate;

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            this.rate = rate;
            Rate = rate;
            sm = new double[22];
            cf = new double[40];
            z = new double[32];
            sK = FxCalc.Coef(15, rate);
            Zero();
        }

        public override void Zero()
        {
            if (z != null) for (int i = 0; i < z.Length; i++) z[i] = 0;
            double[] set = Set;
            if (sm != null) for (int i = 0; i < sm.Length; i++) sm[i] = set != null && i < set.Length ? set[i] : 0;
            outLin = 1;
            tick = 0;
            Design();
        }

        void Design()
        {
            if (cf == null) return;
            double ny = rate * 0.49;
            double cutAmt = sm[19] >= 0.5 ? 1 : 0;
            // Срез всегда в коэффициентах, а в Run его доля плавная.
            Biquad(0, 3, FxCalc.Clamp(sm[20], 20, Math.Min(400, ny)), 0, 0.70710678118);
            Biquad(1, 1, FxCalc.Clamp(sm[0], 20, ny), sm[1], 0.707);
            for (int i = 0; i < 5; i++)
            {
                int k = 2 + i * 3;
                Biquad(2 + i, 0, FxCalc.Clamp(sm[k], 20, ny), sm[k + 1], FxCalc.Clamp(sm[k + 2], 0.3, 8));
            }
            Biquad(7, 2, FxCalc.Clamp(sm[17], 20, ny), sm[18], 0.707);
            outLin = FxCalc.Db(FxCalc.Clamp(sm[21], -18, 18));
            if (cutAmt == 0) { } // доля среза считается отдельно
        }

        // kind: 0 колокол, 1 низкая полка, 2 верхняя полка, 3 срез низа.
        void Biquad(int band, int kind, double freq, double gainDb, double q)
        {
            if (freq < 15) freq = 15;
            double ny = rate * 0.49;
            if (freq > ny) freq = ny;
            if (q < 0.2) q = 0.2;
            double w = 2 * Math.PI * freq / rate;
            double cw = Math.Cos(w);
            double sw = Math.Sin(w);
            double A = Math.Pow(10.0, gainDb / 40.0);
            if (A < 1e-4) A = 1e-4;
            double a0, a1, a2, b0, b1, b2;
            if (kind == 0)
            {
                double alpha = sw / (2 * q);
                b0 = 1 + alpha * A; b1 = -2 * cw; b2 = 1 - alpha * A;
                a0 = 1 + alpha / A; a1 = -2 * cw; a2 = 1 - alpha / A;
            }
            else if (kind == 3)
            {
                double alpha = sw / (2 * q);
                b0 = (1 + cw) * 0.5; b1 = -(1 + cw); b2 = (1 + cw) * 0.5;
                a0 = 1 + alpha; a1 = -2 * cw; a2 = 1 - alpha;
            }
            else
            {
                double alpha = sw * 0.5 * Math.Sqrt(2);
                double sA = Math.Sqrt(A);
                double two = 2 * sA * alpha;
                if (kind == 1)
                {
                    b0 = A * ((A + 1) - (A - 1) * cw + two);
                    b1 = 2 * A * ((A - 1) - (A + 1) * cw);
                    b2 = A * ((A + 1) - (A - 1) * cw - two);
                    a0 = (A + 1) + (A - 1) * cw + two;
                    a1 = -2 * ((A - 1) + (A + 1) * cw);
                    a2 = (A + 1) + (A - 1) * cw - two;
                }
                else
                {
                    b0 = A * ((A + 1) + (A - 1) * cw + two);
                    b1 = -2 * A * ((A - 1) + (A + 1) * cw);
                    b2 = A * ((A + 1) + (A - 1) * cw - two);
                    a0 = (A + 1) - (A - 1) * cw + two;
                    a1 = 2 * ((A - 1) - (A + 1) * cw);
                    a2 = (A + 1) - (A - 1) * cw - two;
                }
            }
            if (a0 < 1e-12 && a0 > -1e-12) a0 = 1;
            double inv = 1 / a0;
            int o = band * 5;
            cf[o] = b0 * inv; cf[o + 1] = b1 * inv; cf[o + 2] = b2 * inv; cf[o + 3] = a1 * inv; cf[o + 4] = a2 * inv;
        }

        double Step(int band, int ch, double x)
        {
            int o = band * 5;
            int s = (band * 2 + ch) * 2;
            double y = cf[o] * x + z[s];
            double z1 = cf[o + 1] * x - cf[o + 3] * y + z[s + 1];
            double z2 = cf[o + 2] * x - cf[o + 4] * y;
            if (z1 < 1e-15 && z1 > -1e-15) z1 = 0;
            if (z2 < 1e-15 && z2 > -1e-15) z2 = 0;
            z[s] = z1; z[s + 1] = z2;
            return y;
        }

        public override void Run(float[] l, float[] r, int n)
        {
            double[] set = Set;
            if (l == null || r == null || n < 1 || sm == null || set == null || set.Length < 22) return;
            for (int i = 0; i < n; i++)
            {
                if ((tick & 7) == 0)
                {
                    for (int k = 0; k < 22; k++) sm[k] = FxCalc.Move(sm[k], set[k], 1 - Math.Pow(1 - sK, 8));
                    Design();
                }
                tick++;
                double xL = FxCalc.Clean(l[i]);
                double xR = FxCalc.Clean(r[i]);
                double hpf = sm[19];
                if (hpf < 0) hpf = 0;
                if (hpf > 1) hpf = 1;
                double hL = Step(0, 0, xL);
                double hR = Step(0, 1, xR);
                xL = xL + (hL - xL) * hpf;
                xR = xR + (hR - xR) * hpf;
                for (int b = 1; b <= 7; b++)
                {
                    xL = Step(b, 0, xL);
                    xR = Step(b, 1, xR);
                }
                l[i] = FxCalc.Out(xL * outLin);
                r[i] = FxCalc.Out(xR * outLin);
            }
        }
    }

    // Компрессор со общей огибающей на обе стороны.
    class FxPress : OwnFx
    {
        static readonly string[] OnOff = new string[] { "Выкл", "Вкл" };
        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "thr", Name = "Порог", Unit = "дБ", Min = -60, Max = 0, Usual = -18 },
            new FxKnob { Id = "ratio", Name = "Сжатие", Min = 1, Max = 20, Usual = 2, Log = true },
            new FxKnob { Id = "att", Name = "Атака", Unit = "мс", Min = 0.1, Max = 200, Usual = 10, Log = true },
            new FxKnob { Id = "rel", Name = "Отпускание", Unit = "мс", Min = 10, Max = 2000, Usual = 120, Log = true },
            new FxKnob { Id = "knee", Name = "Мягкость", Unit = "дБ", Min = 0, Max = 24, Usual = 6 },
            new FxKnob { Id = "make", Name = "Добор", Unit = "дБ", Min = -12, Max = 24, Usual = 0 },
            new FxKnob { Id = "auto", Name = "Автодобор", Min = 0, Max = 1, Usual = 0, Marks = OnOff },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 100 }
        };
        static readonly FxPreset[] Pr = new FxPreset[] {
            new FxPreset("Мягко", -20, 2, 15, 150, 8, 0, 0, 100),
            new FxPreset("Вокал", -18, 3, 8, 80, 6, 2, 0, 100),
            new FxPreset("Барабаны", -14, 4, 3, 80, 3, 2, 0, 100),
            new FxPreset("Параллельно", -28, 8, 2, 120, 6, 0, 0, 35),
            new FxPreset("Жёстко", -24, 10, 0.8, 70, 2, 6, 0, 100),
            new FxPreset("Авто", -20, 3, 12, 140, 6, 0, 1, 100)
        };

        public override string Key { get { return "press"; } }
        public override string Title { get { return "Компрессор"; } }
        public override string About { get { return "Выравнивает громкость: громкое тише, тихое слышнее."; } }
        public override string Group { get { return "dyn"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pr; } }

        double[] sm;
        double sK, env, attK, relK;
        int tick, rate;

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            this.rate = rate;
            Rate = rate;
            sm = new double[8];
            sK = FxCalc.Coef(15, rate);
            Zero();
        }

        public override void Zero()
        {
            env = 0;
            tick = 0;
            attK = 0.1; relK = 0.01;
            double[] set = Set;
            if (sm != null) for (int i = 0; i < sm.Length; i++) sm[i] = set != null && i < set.Length ? set[i] : 0;
            Ballistics();
        }

        void Ballistics()
        {
            attK = FxCalc.Coef(FxCalc.Clamp(sm[2], 0.1, 200), rate);
            relK = FxCalc.Coef(FxCalc.Clamp(sm[3], 10, 2000), rate);
        }

        public override void Run(float[] l, float[] r, int n)
        {
            double[] set = Set;
            if (l == null || r == null || n < 1 || sm == null || set == null || set.Length < 8) return;
            if (set[7] <= 0) return;
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 8; k++) sm[k] = FxCalc.Move(sm[k], set[k], sK);
                if ((tick++ & 7) == 0) Ballistics();
                double dL = FxCalc.Clean(l[i]);
                double dR = FxCalc.Clean(r[i]);
                double det = Math.Abs(dL);
                double ar = Math.Abs(dR);
                if (ar > det) det = ar;
                if (det > env) env += (det - env) * attK;
                else env += (det - env) * relK;
                if (env < 1e-15) env = 0;
                double envDb = env > 1e-10 ? 20 * Math.Log10(env) : -200;
                double ratio = sm[1];
                if (ratio < 1) ratio = 1;
                double slope = 1 / ratio - 1;
                double over = envDb - sm[0];
                double knee = sm[4];
                if (knee < 0) knee = 0;
                double half = knee * 0.5;
                double gDb;
                if (over <= -half) gDb = 0;
                else if (knee <= 0.0001 || over >= half) gDb = slope * over;
                else
                {
                    double x = over + half;
                    gDb = slope * x * x / (2 * knee);
                }
                if (gDb > 0) gDb = 0;
                double make = sm[5];
                if (sm[6] > 0)
                {
                    double auto = -sm[0] * (1 - 1 / ratio);
                    if (auto < 0) auto = 0;
                    if (auto > 18) auto = 18;
                    make += 0.5 * auto * (sm[6] > 1 ? 1 : sm[6]);
                }
                if (make > 24) make = 24;
                if (make < -24) make = -24;
                double g = FxCalc.Db(gDb + make);
                if (g > 12) g = 12;
                if (g < 0) g = 0;
                double wL = dL * g;
                double wR = dR * g;
                double m = sm[7] / 100.0;
                if (m < 0) m = 0;
                if (m > 1) m = 1;
                l[i] = FxCalc.Out(dL + (wL - dL) * m);
                r[i] = FxCalc.Out(dR + (wR - dR) * m);
            }
        }
    }

    // Лимитер без упреждения: атака мгновенная, под потолком мягкое закругление.
    class FxLimit : OwnFx
    {
        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "in", Name = "Усиление на входе", Unit = "дБ", Min = 0, Max = 24, Usual = 0 },
            new FxKnob { Id = "ceil", Name = "Потолок", Unit = "дБ", Min = -12, Max = 0, Usual = -0.3 },
            new FxKnob { Id = "rel", Name = "Отпускание", Unit = "мс", Min = 5, Max = 500, Usual = 80, Log = true }
        };
        static readonly FxPreset[] Pr = new FxPreset[] {
            new FxPreset("Защита", 0, -0.3, 80),
            new FxPreset("Громко", 6, -0.4, 50),
            new FxPreset("Барабан", 4, -1, 25),
            new FxPreset("Тихий потолок", 0, -6, 140),
            new FxPreset("Мастеринг", 2, -0.8, 100)
        };

        public override string Key { get { return "limit"; } }
        public override string Title { get { return "Лимитер"; } }
        public override string About { get { return "Не даёт звуку стать громче потолка."; } }
        public override string Group { get { return "dyn"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pr; } }

        double[] sm;
        double sK, env, relK, gIn, ceil;
        int tick, rate;

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            this.rate = rate;
            Rate = rate;
            sm = new double[3];
            sK = FxCalc.Coef(12, rate);
            Zero();
        }

        public override void Zero()
        {
            env = 0; tick = 0; relK = 0.01; gIn = 1; ceil = 1;
            double[] set = Set;
            if (sm != null) for (int i = 0; i < sm.Length; i++) sm[i] = set != null && i < set.Length ? set[i] : 0;
            Gains();
        }

        void Gains()
        {
            gIn = FxCalc.Db(FxCalc.Clamp(sm[0], 0, 24));
            ceil = FxCalc.Db(FxCalc.Clamp(sm[1], -12, 0));
            if (ceil < 1e-4) ceil = 1e-4;
            relK = FxCalc.Coef(FxCalc.Clamp(sm[2], 5, 500), rate);
        }

        // Ниже 80% потолка сигнал прямой. Дальше кривая доходит до потолка и не поднимается выше.
        static double Soft(double a, double c)
        {
            if (a <= 0) return 0;
            double n = a / c;
            if (n <= 0.8) return a;
            if (n >= 1.2) return c;
            double t = (n - 0.8) / 0.4;
            double p = 0.8 + 0.4 * t - 0.2 * t * t;
            return p * c;
        }

        public override void Run(float[] l, float[] r, int n)
        {
            double[] set = Set;
            if (l == null || r == null || n < 1 || sm == null || set == null || set.Length < 3) return;
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 3; k++) sm[k] = FxCalc.Move(sm[k], set[k], sK);
                if ((tick++ & 7) == 0) Gains();
                double dL = FxCalc.Clean(l[i]) * gIn;
                double dR = FxCalc.Clean(r[i]) * gIn;
                double peak = Math.Abs(dL);
                double ar = Math.Abs(dR);
                if (ar > peak) peak = ar;
                if (peak > env) env = peak;
                else env += (peak - env) * relK;
                if (env < 1e-15) env = 0;
                double gain = 1;
                if (env > ceil * 0.8)
                {
                    double shaped = Soft(env, ceil);
                    gain = shaped / env;
                }
                if (gain < 0) gain = 0;
                if (gain > 1) gain = 1;
                double oL = dL * gain;
                double oR = dR * gain;
                if (oL > ceil) oL = ceil;
                else if (oL < -ceil) oL = -ceil;
                if (oR > ceil) oR = ceil;
                else if (oR < -ceil) oR = -ceil;
                if (oL < 1e-15 && oL > -1e-15) oL = 0;
                if (oR < 1e-15 && oR > -1e-15) oR = 0;
                l[i] = (float)oL;
                r[i] = (float)oR;
            }
        }
    }

    // Дисторшн с двукратной передискретизацией. Сухой звук задержан на ту же величину.
    class FxDrive : OwnFx
    {
        const double C1 = 0.31263044;
        const double C3 = -0.09010609;
        const double C5 = 0.04010705;
        const double C7 = -0.01791690;
        const double C9 = 0.00710070;
        const double C11 = -0.00223030;
        const double C13 = 0.00041030;
        const int DryN = 13;

        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "kind", Name = "Вид", Min = 0, Max = 4, Usual = 0, Marks = new string[] { "Лампа", "Лента", "Перегруз", "Фузз", "Складка" } },
            new FxKnob { Id = "drive", Name = "Сила", Unit = "%", Min = 0, Max = 100, Usual = 25 },
            new FxKnob { Id = "tone", Name = "Тон", Unit = "%", Min = 0, Max = 100, Usual = 70 },
            new FxKnob { Id = "asym", Name = "Асимметрия", Unit = "%", Min = -100, Max = 100, Usual = 0 },
            new FxKnob { Id = "level", Name = "Уровень", Unit = "дБ", Min = -18, Max = 12, Usual = 0 },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 100 }
        };
        static readonly FxPreset[] Pr = new FxPreset[] {
            new FxPreset("Лампа", 0, 30, 72, 18, 0, 100),
            new FxPreset("Лента", 1, 28, 58, 0, 0, 100),
            new FxPreset("Перегруз", 2, 48, 62, 12, -1.5, 100),
            new FxPreset("Фузз", 3, 55, 48, 25, -3, 85),
            new FxPreset("Складка", 4, 36, 66, 0, -2, 100),
            new FxPreset("Чуть теплее", 0, 12, 78, 8, 0, 45)
        };

        public override string Key { get { return "drive"; } }
        public override string Title { get { return "Дисторшн"; } }
        public override string About { get { return "Перегруз: от тёплой лампы до злого фузза."; } }
        public override string Group { get { return "tone"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pr; } }

        double[] upL, upR, dnL, dnR, dryL, dryR, sm;
        int upP, dnP, dryP, tick, rate, kind;
        double sK, toneK, comp, lvl, dcR;
        double dcXL, dcYL, dcXR, dcYR, lp1L, lp2L, lp1R, lp2R;

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            this.rate = rate;
            Rate = rate;
            upL = new double[16]; upR = new double[16];
            dnL = new double[32]; dnR = new double[32];
            dryL = new double[32]; dryR = new double[32];
            sm = new double[6];
            sK = FxCalc.Coef(15, rate);
            dcR = Math.Exp(-2 * Math.PI * 12 / rate);
            Zero();
        }

        public override void Zero()
        {
            upP = dnP = dryP = tick = 0;
            comp = 1; lvl = 1; toneK = 0.5; kind = 0;
            dcXL = dcYL = dcXR = dcYR = 0;
            lp1L = lp2L = lp1R = lp2R = 0;
            if (upL != null) for (int i = 0; i < upL.Length; i++) { upL[i] = 0; upR[i] = 0; }
            if (dnL != null) for (int i = 0; i < dnL.Length; i++) { dnL[i] = 0; dnR[i] = 0; }
            if (dryL != null) for (int i = 0; i < dryL.Length; i++) { dryL[i] = 0; dryR[i] = 0; }
            double[] set = Set;
            if (sm != null) for (int i = 0; i < sm.Length; i++) sm[i] = set != null && i < set.Length ? set[i] : 0;
            kind = (int)Math.Round(sm[0]);
            Refresh();
        }

        void Refresh()
        {
            double tone = FxCalc.Clamp(sm[2], 0, 100) / 100.0;
            double ny = rate * 0.45;
            double fc = 700 * Math.Pow(ny / 700.0, tone);
            toneK = 1 - Math.Exp(-2 * Math.PI * fc / rate);
            if (toneK < 0) toneK = 0;
            if (toneK > 1) toneK = 1;
            kind = (int)Math.Round(FxCalc.Clamp(sm[0], 0, 4));
            double d = FxCalc.Clamp(sm[1], 0, 100) / 100.0;
            double g = 1 + d * d * 24;
            if (kind == 1) g = 1 + d * d * 12;
            if (kind == 3) g = 1 + d * d * 70;
            if (kind == 4) g = 1 + d * d * 10;
            double a = FxCalc.Clamp(sm[3], -100, 100) / 100.0;
            double y = Shape(kind, 0.25, g, a);
            if (y < 0) y = -y;
            comp = y > 1e-4 ? Math.Pow(0.25 / y, 0.55) : 1;
            if (comp > 4) comp = 4;
            if (comp < 0.25) comp = 0.25;
            lvl = FxCalc.Db(FxCalc.Clamp(sm[4], -18, 12)) * comp;
        }

        static double Tube(double x, double g, double a)
        {
            double b = a * 0.75;
            double tb = Math.Tanh(b);
            double sech2 = 1 - tb * tb;
            if (sech2 < 0.3) sech2 = 0.3;
            return (Math.Tanh(g * x + b) - tb) / (g * sech2);
        }

        static double Tape(double x, double g, double a)
        {
            double b = a * 0.45;
            double u = g * x + b;
            double au = u >= 0 ? u : -u;
            double ab = b >= 0 ? b : -b;
            double s = u / (1 + au);
            double s0 = b / (1 + ab);
            double deriv = 1 / ((1 + ab) * (1 + ab));
            if (deriv < 1e-3) deriv = 1e-3;
            return (s - s0) / (g * deriv);
        }

        static double Over(double x, double g, double a)
        {
            double b = a * 0.55;
            double u = g * x + b;
            double neg = u < 0 ? 1.35 : 0.85;
            double s = u / (1 + (u >= 0 ? u : -u) * neg);
            double s0 = b / (1 + (b >= 0 ? b : -b) * (b < 0 ? 1.35 : 0.85));
            double nb = b < 0 ? 1.35 : 0.85;
            double denom = 1 + (b >= 0 ? b : -b) * nb;
            double deriv = 1 / (denom * denom);
            if (deriv < 1e-3) deriv = 1e-3;
            return (s - s0) / (g * deriv);
        }

        static double Fuzz(double x, double g, double a)
        {
            double b = a * 0.25;
            double u = g * 1.6 * x + b;
            double y;
            if (u > 0.55) y = 0.55 + 0.12 * Math.Tanh((u - 0.55) / 0.12);
            else if (u < -0.35) y = -0.35 + 0.1 * Math.Tanh((u + 0.35) / 0.1);
            else y = u;
            double y0;
            if (b > 0.55) y0 = 0.55 + 0.12 * Math.Tanh((b - 0.55) / 0.12);
            else if (b < -0.35) y0 = -0.35 + 0.1 * Math.Tanh((b + 0.35) / 0.1);
            else y0 = b;
            double z = (y - y0) / (g * 1.6);
            double oct = z * z;
            if (z < 0) oct = -oct;
            return z + oct * 0.12;
        }

        static double Fold(double x, double g, double a)
        {
            double b = a * 0.3;
            double u = g * x + b;
            int i;
            for (i = 0; i < 8; i++)
            {
                if (u > 1) u = 2 - u;
                else if (u < -1) u = -2 - u;
                else break;
            }
            if (u > 1) u = 1;
            else if (u < -1) u = -1;
            double bias = b;
            for (i = 0; i < 8; i++)
            {
                if (bias > 1) bias = 2 - bias;
                else if (bias < -1) bias = -2 - bias;
                else break;
            }
            if (bias > 1) bias = 1;
            else if (bias < -1) bias = -1;
            return (u - bias) / g;
        }

        static double Shape(int kind, double x, double g, double a)
        {
            if (g < 1) g = 1;
            if (kind == 1) return Tape(x, g, a);
            if (kind == 2) return Over(x, g, a);
            if (kind == 3) return Fuzz(x, g, a);
            if (kind == 4) return Fold(x, g, a);
            return Tube(x, g, a);
        }

        void Up(double[] h, double x, out double a, out double b)
        {
            upP = (upP + 1) & 15;
            h[upP] = x;
            int p = upP;
            double acc = C1 * (h[(p - 6) & 15] + h[(p - 7) & 15])
                + C3 * (h[(p - 5) & 15] + h[(p - 8) & 15])
                + C5 * (h[(p - 4) & 15] + h[(p - 9) & 15])
                + C7 * (h[(p - 3) & 15] + h[(p - 10) & 15])
                + C9 * (h[(p - 2) & 15] + h[(p - 11) & 15])
                + C11 * (h[(p - 1) & 15] + h[(p - 12) & 15])
                + C13 * (h[p] + h[(p - 13) & 15]);
            a = 2 * acc;
            b = h[(p - 6) & 15];
        }

        double Down(double[] h, double sA, double sB)
        {
            dnP = (dnP + 1) & 31;
            h[dnP] = sA;
            int n = dnP;
            double y = C13 * h[n]
                + C11 * h[(n - 2) & 31]
                + C9 * h[(n - 4) & 31]
                + C7 * h[(n - 6) & 31]
                + C5 * h[(n - 8) & 31]
                + C3 * h[(n - 10) & 31]
                + C1 * h[(n - 12) & 31]
                + 0.5 * h[(n - 13) & 31]
                + C1 * h[(n - 14) & 31]
                + C3 * h[(n - 16) & 31]
                + C5 * h[(n - 18) & 31]
                + C7 * h[(n - 20) & 31]
                + C9 * h[(n - 22) & 31]
                + C11 * h[(n - 24) & 31]
                + C13 * h[(n - 26) & 31];
            dnP = (dnP + 1) & 31;
            h[dnP] = sB;
            if (y < 1e-15 && y > -1e-15) return 0;
            return y;
        }

        double Dc(double x, ref double px, ref double py)
        {
            double y = x - px + dcR * py;
            px = x;
            if (y < 1e-15 && y > -1e-15) y = 0;
            py = y;
            return y;
        }

        double Tone(double x, ref double a, ref double b)
        {
            a += (x - a) * toneK;
            b += (a - b) * toneK;
            if (b < 1e-15 && b > -1e-15) b = 0;
            return b;
        }

        public override void Run(float[] l, float[] r, int n)
        {
            double[] set = Set;
            if (l == null || r == null || n < 1 || sm == null || set == null || set.Length < 6) return;
            if (set[5] <= 0) return;
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 6; k++) sm[k] = FxCalc.Move(sm[k], set[k], sK);
                if ((tick++ & 15) == 0) Refresh();
                double inL = FxCalc.Clean(l[i]);
                double inR = FxCalc.Clean(r[i]);
                dryL[dryP] = inL;
                dryR[dryP] = inR;
                int rd = (dryP - DryN) & 31;
                double dDryL = dryL[rd];
                double dDryR = dryR[rd];
                dryP = (dryP + 1) & 31;

                int savedUp = upP;
                double aL, bL, aR, bR;
                Up(upL, inL, out aL, out bL);
                upP = savedUp;
                Up(upR, inR, out aR, out bR);

                double d = FxCalc.Clamp(sm[1], 0, 100) / 100.0;
                double g = 1 + d * d * 24;
                if (kind == 1) g = 1 + d * d * 12;
                if (kind == 3) g = 1 + d * d * 70;
                if (kind == 4) g = 1 + d * d * 10;
                double asym = FxCalc.Clamp(sm[3], -100, 100) / 100.0;
                aL = Shape(kind, aL, g, asym);
                bL = Shape(kind, bL, g, asym);
                aR = Shape(kind, aR, g, asym);
                bR = Shape(kind, bR, g, asym);

                int savedDn = dnP;
                double wL = Down(dnL, aL, bL);
                dnP = savedDn;
                double wR = Down(dnR, aR, bR);
                wL = Dc(wL, ref dcXL, ref dcYL);
                wR = Dc(wR, ref dcXR, ref dcYR);
                wL = Tone(wL, ref lp1L, ref lp2L) * lvl;
                wR = Tone(wR, ref lp1R, ref lp2R) * lvl;
                double m = sm[5] / 100.0;
                if (m < 0) m = 0;
                if (m > 1) m = 1;
                l[i] = FxCalc.Out(dDryL + (wL - dDryL) * m);
                r[i] = FxCalc.Out(dDryR + (wR - dDryR) * m);
            }
        }
    }

    // Снижение разрядности и частоты, с шумом.
    class FxCrush : OwnFx
    {
        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "bits", Name = "Разрядность", Unit = "бит", Min = 2, Max = 16, Usual = 12 },
            new FxKnob { Id = "rate", Name = "Частота", Unit = "Гц", Min = 500, Max = 48000, Usual = 22050, Log = true },
            new FxKnob { Id = "noise", Name = "Шум", Unit = "%", Min = 0, Max = 100, Usual = 6 },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 100 }
        };
        static readonly FxPreset[] Pr = new FxPreset[] {
            new FxPreset("Лёгкий", 12, 22050, 4, 100),
            new FxPreset("Радио", 8, 8000, 12, 100),
            new FxPreset("Игрушка", 4, 5000, 8, 100),
            new FxPreset("Пыль", 10, 12000, 40, 75),
            new FxPreset("Телефон", 6, 6000, 10, 100)
        };

        public override string Key { get { return "crush"; } }
        public override string Title { get { return "Лоу-фай"; } }
        public override string About { get { return "Старый, шершавый звук: радио, телефон, игрушка."; } }
        public override string Group { get { return "tone"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pr; } }

        double[] sm;
        double sK, hold, preK, preL, preR, curL, curR;
        uint rng;
        int tick, rate;

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            this.rate = rate;
            Rate = rate;
            sm = new double[4];
            sK = FxCalc.Coef(15, rate);
            Zero();
        }

        public override void Zero()
        {
            hold = 0; preL = preR = curL = curR = 0; preK = 1; tick = 0;
            rng = 2463534242;
            double[] set = Set;
            if (sm != null) for (int i = 0; i < sm.Length; i++) sm[i] = set != null && i < set.Length ? set[i] : 0;
        }

        uint Rand()
        {
            rng = rng * 1664525u + 1013904223u;
            return rng;
        }

        double Noise()
        {
            return (Rand() & 65535) / 32768.0 - 1.0;
        }

        public override void Run(float[] l, float[] r, int n)
        {
            double[] set = Set;
            if (l == null || r == null || n < 1 || sm == null || set == null || set.Length < 4) return;
            if (set[3] <= 0) return;
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 4; k++) sm[k] = FxCalc.Move(sm[k], set[k], sK);
                if ((tick++ & 7) == 0)
                {
                    double fc = FxCalc.Clamp(sm[1], 500, 48000) * 0.45;
                    double ny = rate * 0.49;
                    if (fc > ny) fc = ny;
                    preK = 1 - Math.Exp(-2 * Math.PI * fc / rate);
                    if (preK < 0) preK = 0;
                    if (preK > 1) preK = 1;
                }
                double dL = FxCalc.Clean(l[i]);
                double dR = FxCalc.Clean(r[i]);
                preL += (dL - preL) * preK;
                preR += (dR - preR) * preK;
                if (preL < 1e-15 && preL > -1e-15) preL = 0;
                if (preR < 1e-15 && preR > -1e-15) preR = 0;
                double step = rate / FxCalc.Clamp(sm[1], 500, 48000);
                if (step < 1) step = 1;
                hold += 1;
                if (hold >= step)
                {
                    int guard = 0;
                    while (hold >= step && guard < 6) { hold -= step; guard++; }
                    if (hold >= step) hold = 0;
                    double bits = FxCalc.Clamp(sm[0], 2, 16);
                    double steps = Math.Pow(2.0, bits - 1);
                    double n1 = Noise(), n2 = Noise(), n3 = Noise();
                    double dither = (n1 - n2) * (0.5 / steps);
                    double extra = n3 * (FxCalc.Clamp(sm[2], 0, 100) / 100.0) * 0.04;
                    curL = Math.Round((preL + extra + dither) * steps) / steps;
                    curR = Math.Round((preR + extra * 0.97 + dither) * steps) / steps;
                }
                double m = sm[3] / 100.0;
                if (m < 0) m = 0;
                if (m > 1) m = 1;
                l[i] = FxCalc.Out(dL + (curL - dL) * m);
                r[i] = FxCalc.Out(dR + (curR - dR) * m);
            }
        }
    }

    // Фильтр состояния в форме TPT: низ, верх, полоса или вырез.
    class FxFilter : OwnFx
    {
        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "kind", Name = "Вид", Min = 0, Max = 3, Usual = 0, Marks = new string[] { "Низкие", "Высокие", "Полоса", "Вырез" } },
            new FxKnob { Id = "freq", Name = "Частота", Unit = "Гц", Min = 20, Max = 20000, Usual = 14000, Log = true },
            new FxKnob { Id = "res", Name = "Резонанс", Unit = "%", Min = 0, Max = 100, Usual = 18 },
            new FxKnob { Id = "speed", Name = "Скорость", Unit = "Гц", Min = 0.05, Max = 18, Usual = 0.8, Log = true },
            new FxKnob { Id = "depth", Name = "Глубина", Unit = "%", Min = 0, Max = 100, Usual = 0 },
            new FxKnob { Id = "env", Name = "За громкостью", Unit = "%", Min = -100, Max = 100, Usual = 0 },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 100 }
        };
        static readonly FxPreset[] Pr = new FxPreset[] {
            new FxPreset("Открытый", 0, 16000, 12, 0.8, 0, 0, 100),
            new FxPreset("Тёплый низ", 0, 700, 22, 0.4, 0, 0, 100),
            new FxPreset("Воздух", 1, 7000, 10, 0.6, 0, 0, 100),
            new FxPreset("Телефон", 2, 1400, 38, 0.5, 0, 0, 100),
            new FxPreset("Вау", 0, 450, 62, 1.6, 25, 75, 100),
            new FxPreset("Вырез", 3, 1200, 45, 0.35, 55, 0, 80)
        };

        public override string Key { get { return "filter"; } }
        public override string Title { get { return "Фильтр"; } }
        public override string About { get { return "Убирает верх или низ, умеет «вау» и покачивание."; } }
        public override string Group { get { return "tone"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pr; } }
        public override double Tail { get { return 0.25; } }

        double[] sm;
        double sK, ic1L, ic2L, ic1R, ic2R, fol, lfoPh, typeFade, folAtt, folRel;
        int tick, rate, curKind, prevKind;

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            this.rate = rate;
            Rate = rate;
            sm = new double[7];
            sK = FxCalc.Coef(15, rate);
            folAtt = FxCalc.Coef(6, rate);
            folRel = FxCalc.Coef(90, rate);
            Zero();
        }

        public override void Zero()
        {
            ic1L = ic2L = ic1R = ic2R = 0;
            fol = 0; lfoPh = 0; typeFade = 1; tick = 0;
            double[] set = Set;
            if (sm != null) for (int i = 0; i < sm.Length; i++) sm[i] = set != null && i < set.Length ? set[i] : 0;
            curKind = prevKind = (int)Math.Round(FxCalc.Clamp(sm[0], 0, 3));
        }

        static double Mode(int kind, double x, double lp, double bp, double hp, double notch)
        {
            if (kind == 1) return hp;
            if (kind == 2) return bp;
            if (kind == 3) return notch;
            return lp;
        }

        void Tick(double v0, ref double ic1, ref double ic2, double a1, double a2, double a3, double k, out double lp, out double bp, out double hp, out double notch)
        {
            double v3 = v0 - ic2;
            double v1 = a1 * ic1 + a2 * v3;
            double v2 = ic2 + a2 * ic1 + a3 * v3;
            ic1 = 2 * v1 - ic1;
            ic2 = 2 * v2 - ic2;
            if (ic1 > 4) ic1 = 4;
            else if (ic1 < -4) ic1 = -4;
            if (ic2 > 4) ic2 = 4;
            else if (ic2 < -4) ic2 = -4;
            if (ic1 < 1e-15 && ic1 > -1e-15) ic1 = 0;
            if (ic2 < 1e-15 && ic2 > -1e-15) ic2 = 0;
            lp = v2;
            bp = v1;
            hp = v0 - k * v1 - v2;
            notch = v0 - k * v1;
        }

        public override void Run(float[] l, float[] r, int n)
        {
            double[] set = Set;
            if (l == null || r == null || n < 1 || sm == null || set == null || set.Length < 7) return;
            if (set[6] <= 0) return;
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 7; k++) sm[k] = FxCalc.Move(sm[k], set[k], sK);
                int want = (int)Math.Round(FxCalc.Clamp(set[0], 0, 3));
                if (want != curKind)
                {
                    prevKind = curKind;
                    curKind = want;
                    typeFade = 0;
                }
                typeFade = FxCalc.Move(typeFade, 1, sK);
                double dL = FxCalc.Clean(l[i]);
                double dR = FxCalc.Clean(r[i]);
                double lev = Math.Abs(dL) + Math.Abs(dR);
                if (lev > fol) fol += (lev - fol) * folAtt;
                else fol += (lev - fol) * folRel;
                if (fol < 1e-15) fol = 0;
                double db = fol > 1e-8 ? 20 * Math.Log10(fol * 0.5) : -80;
                double norm = (db + 24) / 30.0;
                if (norm > 1) norm = 1;
                else if (norm < -1) norm = -1;
                lfoPh += FxCalc.Clamp(sm[3], 0.05, 18) / rate;
                if (lfoPh >= 1) lfoPh -= 1;
                double lfo = Math.Sin(lfoPh * 2 * Math.PI);
                double oct = lfo * (FxCalc.Clamp(sm[4], 0, 100) / 100.0) * 2.0;
                oct += (FxCalc.Clamp(sm[5], -100, 100) / 100.0) * 2.0 * norm;
                if (oct > 4) oct = 4;
                else if (oct < -4) oct = -4;
                double f = FxCalc.Clamp(sm[1], 20, 20000) * Math.Pow(2, oct);
                double ny = rate * 0.45;
                if (f < 15) f = 15;
                if (f > ny) f = ny;
                if (f > 20000) f = 20000;
                double q = 0.5 * Math.Pow(32, FxCalc.Clamp(sm[2], 0, 100) / 100.0);
                if (q < 0.5) q = 0.5;
                if (q > 18) q = 18;
                double kk = 1 / q;
                double g = Math.Tan(Math.PI * f / rate);
                double a1 = 1 / (1 + g * (g + kk));
                double a2 = g * a1;
                double a3 = g * a2;
                double lp, bp, hp, notch;
                Tick(dL, ref ic1L, ref ic2L, a1, a2, a3, kk, out lp, out bp, out hp, out notch);
                double yL = Mode(curKind, dL, lp, bp, hp, notch);
                if (typeFade < 0.999)
                {
                    double yP = Mode(prevKind, dL, lp, bp, hp, notch);
                    yL = yP + (yL - yP) * typeFade;
                }
                Tick(dR, ref ic1R, ref ic2R, a1, a2, a3, kk, out lp, out bp, out hp, out notch);
                double yR = Mode(curKind, dR, lp, bp, hp, notch);
                if (typeFade < 0.999)
                {
                    double yP = Mode(prevKind, dR, lp, bp, hp, notch);
                    yR = yP + (yR - yP) * typeFade;
                }
                double m = sm[6] / 100.0;
                if (m < 0) m = 0;
                if (m > 1) m = 1;
                l[i] = FxCalc.Out(dL + (yL - dL) * m);
                r[i] = FxCalc.Out(dR + (yR - dR) * m);
            }
        }
    }

    // Гейт: общая громкость двух сторон, удержание и глубина приглушения.
    class FxGate : OwnFx
    {
        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "thr", Name = "Порог", Unit = "дБ", Min = -80, Max = 0, Usual = -48 },
            new FxKnob { Id = "att", Name = "Атака", Unit = "мс", Min = 0.1, Max = 80, Usual = 2, Log = true },
            new FxKnob { Id = "hold", Name = "Удержание", Unit = "мс", Min = 0, Max = 500, Usual = 40 },
            new FxKnob { Id = "rel", Name = "Отпускание", Unit = "мс", Min = 5, Max = 1500, Usual = 90, Log = true },
            new FxKnob { Id = "depth", Name = "Глубина", Unit = "дБ", Min = 0, Max = 80, Usual = 60 }
        };
        static readonly FxPreset[] Pr = new FxPreset[] {
            new FxPreset("Шум", -52, 3, 40, 100, 55),
            new FxPreset("Жёсткий", -36, 0.4, 12, 35, 80),
            new FxPreset("Вокал", -44, 4, 70, 140, 48),
            new FxPreset("Барабан", -28, 0.2, 25, 45, 80),
            new FxPreset("Мягко", -58, 12, 90, 280, 28)
        };

        public override string Key { get { return "gate"; } }
        public override string Title { get { return "Гейт"; } }
        public override string About { get { return "Приглушает звук, когда вы молчите."; } }
        public override string Group { get { return "dyn"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pr; } }

        double[] sm;
        double sK, env, gain, attK, relK, detK;
        int holdLeft, rate, tick;
        bool open;

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            this.rate = rate;
            Rate = rate;
            sm = new double[5];
            sK = FxCalc.Coef(15, rate);
            detK = FxCalc.Coef(1.5, rate);
            Zero();
        }

        public override void Zero()
        {
            env = 0; gain = 1; holdLeft = 0; open = true; tick = 0;
            double[] set = Set;
            if (sm != null) for (int i = 0; i < sm.Length; i++) sm[i] = set != null && i < set.Length ? set[i] : 0;
            Ballistics();
        }

        void Ballistics()
        {
            attK = FxCalc.Coef(FxCalc.Clamp(sm[1], 0.1, 80), rate);
            relK = FxCalc.Coef(FxCalc.Clamp(sm[3], 5, 1500), rate);
        }

        public override void Run(float[] l, float[] r, int n)
        {
            double[] set = Set;
            if (l == null || r == null || n < 1 || sm == null || set == null || set.Length < 5) return;
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 5; k++) sm[k] = FxCalc.Move(sm[k], set[k], sK);
                if ((tick++ & 7) == 0) Ballistics();
                double dL = FxCalc.Clean(l[i]);
                double dR = FxCalc.Clean(r[i]);
                double det = Math.Abs(dL);
                double ar = Math.Abs(dR);
                if (ar > det) det = ar;
                if (det > env) env += (det - env) * detK;
                else env += (det - env) * detK;
                if (env < 1e-15) env = 0;
                double openTh = FxCalc.Db(FxCalc.Clamp(sm[0], -80, 0));
                double closeTh = openTh * 0.7;
                if (!open)
                {
                    if (env >= openTh) { open = true; holdLeft = (int)(FxCalc.Clamp(sm[2], 0, 500) * 0.001 * rate); }
                }
                else if (env >= closeTh) holdLeft = (int)(FxCalc.Clamp(sm[2], 0, 500) * 0.001 * rate);
                else if (holdLeft > 0) holdLeft--;
                else open = false;
                double floor = FxCalc.Db(-FxCalc.Clamp(sm[4], 0, 80));
                double target = open ? 1 : floor;
                double coef = target > gain ? attK : relK;
                gain += (target - gain) * coef;
                if (gain < 1e-8) gain = 0;
                if (gain > 1) gain = 1;
                l[i] = FxCalc.Out(dL * gain);
                r[i] = FxCalc.Out(dR * gain);
            }
        }
    }

    // Автотюн: высота по YIN, сдвиг двумя головами с переходом на периоде.
    class FxTune : OwnFx
    {
        static readonly string[] Notes = new string[] { "До", "До#", "Ре", "Ре#", "Ми", "Фа", "Фа#", "Соль", "Соль#", "Ля", "Ля#", "Си" };
        static readonly string[] Scales = new string[] { "Все ноты", "Мажор", "Минор", "Минорная пентатоника" };
        static readonly int[] Major = new int[] { 0, 2, 4, 5, 7, 9, 11 };
        static readonly int[] Minor = new int[] { 0, 2, 3, 5, 7, 8, 10 };
        static readonly int[] Pent = new int[] { 0, 3, 5, 7, 10 };
        static readonly FxKnob[] Kn = new FxKnob[] {
            new FxKnob { Id = "key", Name = "Тональность", Min = 0, Max = 11, Usual = 0, Marks = Notes },
            new FxKnob { Id = "scale", Name = "Лад", Min = 0, Max = 3, Usual = 1, Marks = Scales },
            new FxKnob { Id = "speed", Name = "Скорость", Unit = "мс", Min = 0, Max = 400, Usual = 0 },
            new FxKnob { Id = "amount", Name = "Сила", Unit = "%", Min = 0, Max = 100, Usual = 100 },
            new FxKnob { Id = "shift", Name = "Сдвиг", Unit = "пт", Min = -12, Max = 12, Usual = 0 },
            new FxKnob { Id = "mix", Name = "Сколько эффекта", Unit = "%", Min = 0, Max = 100, Usual = 100 }
        };
        static readonly FxPreset[] Pr = new FxPreset[] {
            new FxPreset("Рэп", 0, 1, 0, 100, 0, 100),
            new FxPreset("Мягко", 0, 1, 90, 70, 0, 100),
            new FxPreset("Пентатоника", 9, 3, 0, 100, 0, 100),
            new FxPreset("Минор", 2, 2, 15, 90, 0, 100),
            new FxPreset("На квинту", 0, 0, 0, 0, 7, 55),
            new FxPreset("Октава", 0, 0, 0, 0, 12, 40)
        };

        public override string Key { get { return "tune"; } }
        public override string Title { get { return "Автотюн"; } }
        public override string About { get { return "Подтягивает голос к нотам. Скорость 0 даёт тот самый роботный звук."; } }
        public override string Group { get { return "vocal"; } }
        public override FxKnob[] Knobs { get { return Kn; } }
        public override FxPreset[] Presets { get { return Pr; } }
        public override double Tail { get { return 0.025; } }

        double[] sm, bufL, bufR, ana, scratch, cm;
        int w, mask, len, rate, decim, anaW, anaFill, maxLag, minLag, win, hop, hopLeft, tick;
        int key, scale, unvoicedHops;
        double sK, releaseK, semiK, anaLp, anaK;
        double at, old, period, curPull; // at: откуда читаем звук, old: прежнее место, пока одно плавно сменяет другое
        int fade, fadeLen;
        double detectedMidi, snapped;
        bool voiced, haveDet;

        public override void Start(int rate)
        {
            if (rate < 8000) rate = 8000;
            if (rate > 192000) rate = 192000;
            this.rate = rate;
            Rate = rate;
            int need = (int)(0.025 * rate) + 32;
            len = 1024;
            while (len < need) len *= 2;
            if (len > 16384) len = 16384;
            mask = len - 1;
            bufL = new double[len];
            bufR = new double[len];
            decim = rate / 8000;
            if (decim < 1) decim = 1;
            double anaRate = (double)rate / decim;
            maxLag = (int)(anaRate / 70.0);
            if (maxLag < 32) maxLag = 32;
            if (maxLag > 180) maxLag = 180;
            minLag = (int)(anaRate / 900.0);
            if (minLag < 2) minLag = 2;
            if (minLag >= maxLag) minLag = maxLag / 4;
            win = maxLag;
            ana = new double[1024];
            scratch = new double[maxLag + win + 8];
            cm = new double[maxLag + 2];
            hop = rate / 250;
            if (hop < 64) hop = 64;
            sm = new double[6];
            sK = FxCalc.Coef(15, rate);
            releaseK = FxCalc.Coef(10, rate);
            anaK = 1 - Math.Exp(-2 * Math.PI * 3400 / rate);
            Zero();
        }

        public override void Zero()
        {
            w = 0; anaW = 0; anaFill = 0; hopLeft = 0; tick = 0;
            at = old = 0.012 * rate; period = rate / 200.0; fade = 0; fadeLen = 1; curPull = 0; anaLp = 0;
            detectedMidi = 0; snapped = 0; voiced = false; haveDet = false; unvoicedHops = 9;
            key = 0; scale = 1; semiK = 1;
            if (bufL != null) for (int i = 0; i < bufL.Length; i++) { bufL[i] = 0; bufR[i] = 0; }
            if (ana != null) for (int i = 0; i < ana.Length; i++) ana[i] = 0;
            double[] set = Set;
            if (sm != null) for (int i = 0; i < sm.Length; i++) sm[i] = set != null && i < set.Length ? set[i] : 0;
        }

        static bool InScale(int rel, int sc)
        {
            if (sc <= 0) return true;
            int[] a = sc == 1 ? Major : sc == 2 ? Minor : Pent;
            for (int i = 0; i < a.Length; i++) if (a[i] == rel) return true;
            return false;
        }

        double Read(double[] buf, double delay)
        {
            double pos = w - delay;
            int nlen = len;
            if (pos < 0) pos += nlen;
            if (pos >= nlen) pos -= nlen;
            int i0 = (int)pos;
            double f = pos - i0;
            if (i0 >= nlen) i0 = 0;
            int im = (i0 - 1) & mask;
            int i1 = (i0 + 1) & mask;
            int i2 = (i0 + 2) & mask;
            i0 &= mask;
            double xm = buf[im], x0 = buf[i0], x1 = buf[i1], x2 = buf[i2];
            double c1 = 0.5 * (x1 - xm);
            double c2 = xm - 2.5 * x0 + 2 * x1 - 0.5 * x2;
            double c3 = 0.5 * (x2 - xm) + 1.5 * (x0 - x1);
            return ((c3 * f + c2) * f + c1) * f + x0;
        }

        // Грубый период найден по прореженному звуку, здесь он уточняется по полному: ошибка меньше сотой доли тона.
        double Exact(double rough)
        {
            int from = Math.Max(2, (int)rough - decim), till = (int)rough + decim + 1, size = Math.Min(len - till - 4, Math.Max(256, till)); if (size < 32) return rough;
            double best = double.MaxValue, prev = 0, before = 0, after = 0; int at = 0; bool next = false;
            for (int tau = from; tau <= till; tau++)
            {
                double sum = 0;
                for (int j = 0; j < size; j++) { int a = (w - j) & mask, b = (w - j - tau) & mask; double d = bufL[a] + bufR[a] - bufL[b] - bufR[b]; sum += d * d; }
                if (next) { after = sum; next = false; }
                if (sum < best) { best = sum; at = tau; before = prev; next = true; }
                prev = sum;
            }
            if (at <= from || at >= till) return rough;
            double bend = before - 2 * best + after; return bend > 1e-12 ? at + FxCalc.Clamp((before - after) / (2 * bend), -0.5, 0.5) : at;
        }

        void Analyze()
        {
            int need = win + maxLag;
            if (anaFill < need) { voiced = false; return; }
            int newest = anaW - 1;
            if (newest < 0) newest = 1023;
            for (int j = 0; j < need; j++)
            {
                int idx = newest - (need - 1) + j;
                if (idx < 0) idx += 1024;
                if (idx >= 1024) idx -= 1024;
                scratch[j] = ana[idx];
            }
            double energy = 0;
            for (int j = 0; j < win; j++) energy += scratch[j] * scratch[j];
            energy /= win;
            if (energy < 1e-7) { voiced = false; unvoicedHops++; return; }

            for (int tau = 1; tau <= maxLag; tau++)
            {
                double sum = 0;
                int end = win;
                for (int j = 0; j < end; j++)
                {
                    double d = scratch[j] - scratch[j + tau];
                    sum += d * d;
                }
                cm[tau] = sum;
            }
            double acc = 0;
            int tauEst = 0;
            double bestCm = 1;
            for (int tau = 1; tau <= maxLag; tau++)
            {
                acc += cm[tau];
                double norm = acc > 1e-18 ? cm[tau] * tau / acc : 1;
                cm[tau] = norm;
            }
            for (int tau = minLag; tau <= maxLag; tau++)
            {
                if (cm[tau] < 0.16)
                {
                    while (tau + 1 <= maxLag && cm[tau + 1] < cm[tau]) tau++;
                    tauEst = tau;
                    bestCm = cm[tau];
                    break;
                }
            }
            if (tauEst < minLag)
            {
                unvoicedHops++;
                if (unvoicedHops >= 2) voiced = false;
                return;
            }
            double y0 = cm[tauEst - 1];
            double y1 = cm[tauEst];
            double y2 = tauEst + 1 <= maxLag ? cm[tauEst + 1] : y1;
            double den = 2 * y1 - y2 - y0;
            double delta = 0;
            if (den > 1e-12 || den < -1e-12) delta = (y2 - y0) / (2 * den);
            if (delta > 0.5) delta = 0.5;
            if (delta < -0.5) delta = -0.5;
            double periodAna = tauEst + delta;
            if (periodAna < 1) periodAna = 1;
            double hz = rate / Exact(periodAna * decim);
            if (hz < 75 || hz > 850) { unvoicedHops++; if (unvoicedHops >= 2) voiced = false; return; }
            double midi = 69 + 12 * Math.Log(hz / 440.0, 2);
            if (haveDet && (midi - detectedMidi > 7 || detectedMidi - midi > 7) && bestCm > 0.08)
            {
                voiced = true;
                unvoicedHops = 0;
                return;
            }
            detectedMidi = midi;
            period = rate / hz;
            haveDet = true;
            voiced = true;
            unvoicedHops = 0;
            int sc = scale;
            int ky = key;
            int center = (int)Math.Round(midi);
            double bestDist = 100;
            double bestNote = center;
            for (int note = center - 4; note <= center + 4; note++)
            {
                int rel = note - ky;
                rel %= 12;
                if (rel < 0) rel += 12;
                if (!InScale(rel, sc)) continue;
                double dist = note - midi;
                if (dist < 0) dist = -dist;
                if (dist < bestDist) { bestDist = dist; bestNote = note; }
            }
            snapped = bestNote;
        }

        public override void Run(float[] l, float[] r, int n)
        {
            double[] set = Set;
            if (l == null || r == null || n < 1 || sm == null || bufL == null || set == null || set.Length < 6) return;
            if (set[5] <= 0) return;
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 6; k++) sm[k] = FxCalc.Move(sm[k], set[k], sK);
                if ((tick++ & 7) == 0)
                {
                    key = (int)Math.Round(FxCalc.Clamp(sm[0], 0, 11));
                    scale = (int)Math.Round(FxCalc.Clamp(sm[1], 0, 3));
                    double sp = sm[2];
                    if (sp < 0.5) semiK = 1;
                    else semiK = FxCalc.Coef(sp, rate);
                }
                double inL = FxCalc.Clean(l[i]);
                double inR = FxCalc.Clean(r[i]);
                bufL[w] = inL;
                bufR[w] = inR;
                double mono = 0.5 * (inL + inR);
                anaLp += (mono - anaLp) * anaK;
                if (anaLp < 1e-15 && anaLp > -1e-15) anaLp = 0;
                if (tick % decim == 0)
                {
                    ana[anaW] = anaLp;
                    anaW = (anaW + 1) & 1023;
                    if (anaFill < 10000) anaFill++;
                }
                hopLeft++;
                if (hopLeft >= hop)
                {
                    hopLeft = 0;
                    Analyze();
                }

                double pull = 0;
                if (voiced) pull = (snapped - detectedMidi) * (FxCalc.Clamp(sm[3], 0, 100) / 100.0) + FxCalc.Clamp(sm[4], -12, 12);
                double coef = voiced ? semiK : releaseK;
                if (coef >= 0.999) curPull = pull;
                else curPull += (pull - curPull) * coef;
                if (curPull > 14) curPull = 14;
                else if (curPull < -14) curPull = -14;
                double ratio = Math.Pow(2, curPull / 12.0);
                if (ratio < 0.4) ratio = 0.4;
                if (ratio > 2.5) ratio = 2.5;
                // Место чтения уползает от записи или к ней. Когда места мало, прыгаем ровно на целое число периодов: шва не слышно.
                at += 1 - ratio;
                if (fade > 0) { old += 1 - ratio; fade--; }
                else
                {
                    int len1 = (int)FxCalc.Clamp(period, 0.002 * rate, 0.005 * rate);
                    double jump = period * Math.Max(1, Math.Floor(0.009 * rate / period)), low = 8 + len1 * Math.Max(0, ratio - 1), high = 0.022 * rate;
                    if (at < low) { old = at; at += jump; fade = fadeLen = len1; }
                    else if (at > high) { old = at; at -= jump; fade = fadeLen = len1; }
                }
                double dryLs = Read(bufL, 0.012 * rate);
                double dryRs = Read(bufR, 0.012 * rate);
                double here = FxCalc.Clamp(at, 4, len - 8);
                double yL = Read(bufL, here), yR = Read(bufR, here);
                if (fade > 0)
                {
                    double was = (double)fade / fadeLen, back = FxCalc.Clamp(old, 4, len - 8);
                    yL += (Read(bufL, back) - yL) * was;
                    yR += (Read(bufR, back) - yR) * was;
                }
                double m = sm[5] / 100.0;
                if (m < 0) m = 0;
                if (m > 1) m = 1;
                l[i] = FxCalc.Out(dryLs + (yL - dryLs) * m);
                r[i] = FxCalc.Out(dryRs + (yR - dryRs) * m);
                w = (w + 1) & mask;
            }
        }
    }
}
