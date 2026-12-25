package com.neoring.phone;

/** Высота звука по методу YIN. Только расчёт, без Android: проверяется на компьютере. */
final class Pitch {
    /** Гитара с запасом: от низкой струны, спущенной на пару тонов, до перетянутой первой. */
    static final float LOW = 55, HIGH = 500;
    static final int WINDOW = 4096;
    private final int rate, min, max;
    private final double[] d;

    Pitch(int rate) { this.rate = rate; min = (int) (rate / HIGH); max = (int) (rate / LOW) + 2; d = new double[max + 1]; }
    /** Сколько отсчётов нужно для одного измерения. */
    int size() { return WINDOW + max; }

    /** Частота в герцах или 0, если это тишина, шум или несколько нот сразу. */
    float find(float[] x) {
        double mean = 0, power = 0;
        for (int i = 0; i < size(); i++) mean += x[i];
        mean /= size();
        for (int i = 0; i < size(); i++) power += (x[i] - mean) * (x[i] - mean);
        if (Math.sqrt(power / size()) < .0015) return 0;
        // Насколько звук похож на себя же со сдвигом: у периода отличие близко к нулю.
        double sum = 0;
        d[0] = 1;
        for (int t = 1; t <= max; t++) {
            double s = 0;
            for (int i = 0; i < WINDOW; i++) { double v = x[i] - x[i + t]; s += v * v; }
            sum += s;
            d[t] = sum <= 0 ? 1 : s * t / sum;
        }
        // Первый достаточно глубокий провал, а не самый глубокий: иначе можно ошибиться на октаву вниз.
        int best = 0;
        for (int t = min; t < max; t++) if (d[t] < .15) { while (t + 1 < max && d[t + 1] < d[t]) t++; best = t; break; }
        if (best <= 1) return 0;
        double a = d[best - 1], b = d[best], c = d[best + 1], k = a - 2 * b + c;
        return (float) (rate / (best + (k <= 0 ? 0 : (a - c) / (2 * k))));
    }

    /** На сколько сотых полутона звук выше (плюс) или ниже (минус) нужного. */
    static float cents(float hz, float need) { return (float) (1200 * Math.log(hz / need) / Math.log(2)); }
}
