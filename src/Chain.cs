// Плагины одной дорожки друг за другом: звук идёт через них по порядку, сверху вниз.
using System;
using System.Diagnostics;
using System.Threading;

namespace NeoRing
{
    class Chain
    {
        public const int Most = 12; public volatile Plug[] All = new Plug[0]; // порядок в массиве и есть порядок звука. Меняется только целиком: его читает звуковой поток
        public readonly float[] L = new float[Mixer.Most], R = new float[Mixer.Most]; readonly object gate = new object();
        public bool Any { get { return All.Length > 0; } }
        static int Last(Plug[] l, int i) { while (i >= 0 && (l[i].Row.Off || !l[i].Ready)) i--; return i; }
        // Готовый звук ложится в L и R, после него зовут Leave. false: работающих плагинов нет, дорожка играет как записана.
        public bool Take(Lane q, long at, int n, bool patient)
        {
            Plug[] l = All; int top = Last(l, l.Length - 1); if (top < 0) return false; if (patient) Monitor.Enter(gate); else if (!Monitor.TryEnter(gate)) return false; bool ok = false;
            try { Fill(l, top, q, at, L, R, n, patient, Stopwatch.GetTimestamp() + n * 8 * Stopwatch.Frequency / (10L * Math.Max(8000, l[top].Rate))); ok = true; return true; } finally { if (!ok) Monitor.Exit(gate); }
        }
        public void Leave() { Monitor.Exit(gate); }
        // Каждый плагин просит звук у того, что стоит перед ним, со своим опережением. Не успел один: звук идёт мимо него. until: общий срок на всю цепочку.
        internal static void Fill(Plug[] l, int i, Lane q, long at, float[] a, float[] b, int n, bool patient, long until)
        {
            i = Last(l, i); if (i < 0) { Mixer.Raw(q, at, a, b, n); return; } Plug p = l[i];
            if (p.Take(l, i, q, at, n, patient, until)) { try { Array.Copy(p.L, a, n); Array.Copy(p.R, b, n); } finally { p.Leave(); } } else Fill(l, i - 1, q, at, a, b, n, patient, until);
        }
    }
}
