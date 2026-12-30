// Шумоподавление микрофона для «Студии». Само узнаёт ровный шум (вентилятор, гул, шипение) в паузах и убирает его в каждой полосе частот отдельно.
// Голос идёт через короткий фильтр, поэтому задержка меньше трёх миллисекунд: в наушниках её не слышно.
using System;

namespace NeoRing
{
    class Hush
    {
        const int N = 1024, Hop = 256, Bins = N / 2 + 1; public const int Lag = 128; const int Taps = Lag * 2 + 1; // Lag: на сколько отсчётов звук опаздывает
        readonly int rate; readonly float[] left = new float[N], right = new float[N]; int at, wait; // последние N отсчётов по кругу
        float[] was = new float[Taps], next = new float[Taps]; int fade = Hop; float mix; int heard;
        readonly double[] re = new double[N], im = new double[N], window = new double[N], cos = new double[N / 2], sin = new double[N / 2], soft = new double[Bins], noise = new double[Bins], gain = new double[Bins], raw = new double[Bins], taper = new double[Taps];
        public Hush(int rate)
        {
            this.rate = rate; for (int i = 0; i < N; i++) window[i] = .5 - .5 * Math.Cos(2 * Math.PI * i / N); for (int i = 0; i < N / 2; i++) { cos[i] = Math.Cos(2 * Math.PI * i / N); sin[i] = -Math.Sin(2 * Math.PI * i / N); }
            for (int i = 0; i < Taps; i++) taper[i] = .5 - .5 * Math.Cos(2 * Math.PI * (i + 1) / (Taps + 1)); taper[Lag] = 1; for (int i = 0; i < Bins; i++) gain[i] = 1; was[Lag] = next[Lag] = 1;
        }
        void Fft()
        {
            for (int i = 1, j = 0; i < N; i++) { int bit = N >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
            for (int size = 2; size <= N; size <<= 1) { int half = size / 2, step = N / size; for (int i = 0; i < N; i += size) for (int k = 0; k < half; k++) { double c = cos[k * step], s = sin[k * step]; int a = i + k, b = a + half; double x = re[b] * c - im[b] * s, y = re[b] * s + im[b] * c; re[b] = re[a] - x; im[b] = im[a] - y; re[a] += x; im[a] += y; } }
        }
        // Раз в пять миллисекунд решает, какие частоты сейчас шум.
        void Think(float force)
        {
            for (int i = 0; i < N; i++) { int k = at + i & N - 1; re[i] = (left[k] + right[k]) * .5 * window[i]; im[i] = 0; } Fft();
            double hop = Hop / (double)rate, slow = Math.Exp(-hop / .045), climb = Math.Pow(10, .08 * hop), let = Math.Exp(-hop / .09), least = Math.Pow(10, -(4 + 32 * force) / 20), bite = 1.2 + 3.3 * force; bool first = heard * hop < .35; heard++;
            for (int i = 0; i < Bins; i++)
            {
                double p = re[i] * re[i] + im[i] * im[i] + 1e-12; soft[i] = heard == 1 ? p : soft[i] * slow + p * (1 - slow);
                // Шум растёт медленно (меньше децибела в секунду), а вниз идёт сразу: длинная нота не станет «шумом».
                if (first) noise[i] = heard == 1 ? p * .7 : noise[i] + (p * .7 - noise[i]) / heard; else noise[i] = soft[i] < noise[i] ? noise[i] * .85 + soft[i] * .15 : noise[i] * climb; raw[i] = p;
            }
            for (int i = 0; i < Bins; i++)
            {
                double near = 0, floor = 0; int c = 0; for (int k = Math.Max(0, i - 2); k <= Math.Min(Bins - 1, i + 2); k++, c++) { near += Math.Max(raw[k], soft[k]); floor += noise[k]; }
                double g = Math.Max(least, 1 - bite * 1.9 * floor / near); g = Math.Min(1, g); gain[i] = g > gain[i] ? gain[i] * .15 + g * .85 : gain[i] * let + g * (1 - let);
            }
            for (int i = 0; i < Bins; i++) { re[i] = gain[i]; im[i] = 0; if (i > 0 && i < N / 2) { re[N - i] = gain[i]; im[N - i] = 0; } } Fft();
            var t = was; was = next; next = t; for (int i = 0; i < Taps; i++) next[i] = (float)(re[i - Lag & N - 1] / N * taper[i]); fade = 0;
        }
        // force: от 0 до 1, меньше нуля: выключено. Зовёт драйвер звука, поэтому без новой памяти.
        public void Run(float[] a, float[] b, int n, bool stereo, float force)
        {
            float to = force >= 0 ? 1 : 0, from = mix, step = (to - from) / n; mix = to; if (from == 0 && to == 0) { if (heard > 0) { heard = 0; at = wait = 0; Array.Clear(left, 0, N); Array.Clear(right, 0, N); } return; } if (force < 0) force = 0;
            for (int i = 0; i < n; i++)
            {
                left[at] = a[i]; right[at] = b[i]; at = at + 1 & N - 1; if (++wait == Hop) { wait = 0; Think(force); }
                float q = fade < Hop ? ++fade / (float)Hop : 1, w = 1 - q, x = 0, y = 0; int k = at - 1 & N - 1;
                if (w > 0) { if (stereo) for (int j = 0; j < Taps; j++, k = k - 1 & N - 1) { float h = was[j] * w + next[j] * q; x += left[k] * h; y += right[k] * h; } else for (int j = 0; j < Taps; j++, k = k - 1 & N - 1) x += left[k] * (was[j] * w + next[j] * q); }
                else if (stereo) for (int j = 0; j < Taps; j++, k = k - 1 & N - 1) { x += left[k] * next[j]; y += right[k] * next[j]; } else for (int j = 0; j < Taps; j++, k = k - 1 & N - 1) x += left[k] * next[j];
                if (!stereo) y = x; float m = from + step * (i + 1); a[i] += (x - a[i]) * m; b[i] += (y - b[i]) * m;
            }
        }
    }
}
