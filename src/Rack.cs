// Встроенные плагины одной дорожки. Звук идёт через них слева направо, после плагинов VST и обработки.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace NeoRing
{
    class RackRow { public string Key, State; public bool Off; } // так плагин лежит в песне
    class Slot
    {
        public readonly OwnFx Fx; public volatile bool Off; internal bool Slept; // Slept: был выключен, старый хвост надо забыть
        public Slot(OwnFx fx) { Fx = fx; }
        public RackRow Row { get { return new RackRow { Key = Fx.Key, State = Fx.State, Off = Off }; } }
    }
    class Rack
    {
        static readonly Func<OwnFx>[] Kinds = { () => new FxEq(), () => new FxPress(), () => new FxTune(), () => new FxDelay(), () => new FxReverb(), () => new FxDrive(), () => new FxChorus(), () => new FxFlanger(), () => new FxPhaser(), () => new FxWide(), () => new FxFilter(), () => new FxGate(), () => new FxLimit(), () => new FxCrush() };
        static OwnFx[] shown; public static OwnFx[] Shown { get { return shown ?? (shown = Kinds.Select(k => k()).ToArray()); } } // для списка: названия и пояснения
        public static OwnFx Make(string key, string state = null) { for (int i = 0; i < Kinds.Length; i++) if (Shown[i].Key == key) { OwnFx f = Kinds[i](); if (state != null) f.Load(state); return f; } return null; }

        public const int Most = 12; public volatile Slot[] All = new Slot[0]; // порядок в массиве и есть порядок звука. Меняется только целиком: его читает звуковой поток
        public readonly float[] L = new float[Mixer.Most], R = new float[Mixer.Most]; long next = -1; readonly object gate = new object();
        public bool Any { get { return All.Length > 0; } }
        public bool Works { get { foreach (Slot s in All) if (!s.Off) return true; return false; } }
        public double Tail { get { double t = 0; foreach (Slot s in All) if (!s.Off) t += s.Fx.Tail; return Math.Min(20, t); } }
        public List<RackRow> Rows { get { return All.Select(s => s.Row).ToList(); } }
        public static Rack Of(IEnumerable<RackRow> l) { var r = new Rack(); if (l != null) r.All = l.Where(x => x != null).Select(x => { OwnFx f = Make(x.Key, x.State); return f == null ? null : new Slot(f) { Off = x.Off }; }).Where(s => s != null).Take(Most).ToArray(); return r; }
        // Память под звук готовится до того, как плагин попадёт в звуковой поток.
        public static void Ready(Slot s, int rate) { if (s.Fx.Rate == rate) return; s.Fx.Rate = rate; s.Fx.Start(rate); var a = new float[256]; var b = new float[256]; a[0] = b[0] = .01f; s.Fx.Run(a, b, 256); s.Fx.Zero(); }
        public void Ready(int rate) { lock (gate) { bool fresh = false; foreach (Slot s in All) if (s.Fx.Rate != rate) { Ready(s, rate); fresh = true; } if (fresh) next = -1; } }
        // Свой набор для сохранения песни: играющая песня ему не мешает.
        public Rack Copy(int rate) { Rack r = Of(Rows); r.Ready(rate); return r; }

        // Готовый звук ложится в L и R, после него зовут Leave. false: плагинов нет, дорожка звучит без них.
        public bool Take(Lane q, Chain fx, Rig rig, Dress wear, long at, int n, bool patient)
        {
            if (!Works) return false; if (patient) Monitor.Enter(gate); else if (!Monitor.TryEnter(gate)) return false; bool ok = false;
            try
            {
                if (rig != null) { rig.Take(q, fx, at, n, patient, wear); Array.Copy(rig.L, L, n); Array.Copy(rig.R, R, n); } else if (fx.Take(q, at, n, patient)) { try { Array.Copy(fx.L, L, n); Array.Copy(fx.R, R, n); } finally { fx.Leave(); } } else Mixer.Raw(q, at, L, R, n);
                bool jump = next != at; next = at + n;
                foreach (Slot s in All) { if (jump || s.Slept) s.Fx.Zero(); s.Slept = s.Off; if (s.Off || s.Fx.Rate == 0) continue; s.Fx.Run(L, R, n); for (int i = 0; i < n; i++) { if (!(Math.Abs(L[i]) < 16)) L[i] = 0; if (!(Math.Abs(R[i]) < 16)) R[i] = 0; } }
                ok = true; return true;
            }
            finally { if (!ok) Monitor.Exit(gate); }
        }
        public void Leave() { Monitor.Exit(gate); }
    }
}
