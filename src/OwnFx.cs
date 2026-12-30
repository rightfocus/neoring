// Свои эффекты студии: дилей, реверб, эквалайзер и другие. Они встают в тот же список VST, но работают прямо в NeoRing, без отдельных программ.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NeoRing
{
    // Ручка эффекта. Значение в настоящих единицах: мс, дБ, %. Marks: переключатель с названиями положений, значение 0, 1, 2…
    class FxKnob
    {
        public string Id, Name, Unit = ""; public double Min, Max = 1, Usual; public string[] Marks; public bool Log; // Log: частоты и времена, середина ручки ближе к малым числам
        public double Fit(double v) { if (double.IsNaN(v) || double.IsInfinity(v)) return Usual; v = Math.Max(Min, Math.Min(Max, v)); return Marks != null ? Math.Round(v) : v; }
        // Место ручки 0..1 и обратно.
        public double Part(double v) { v = Fit(v); if (Max <= Min) return 0; return Log && Min > 0 ? Math.Log(v / Min) / Math.Log(Max / Min) : (v - Min) / (Max - Min); }
        public double At(double part) { part = double.IsNaN(part) ? 0 : Math.Max(0, Math.Min(1, part)); return Fit(Log && Min > 0 ? Min * Math.Pow(Max / Min, part) : Min + part * (Max - Min)); }
        public string Say(double v) { v = Fit(v); if (Marks != null) return Marks[Math.Max(0, Math.Min(Marks.Length - 1, (int)v))]; string s = v.ToString(Math.Abs(v) >= 100 ? "0" : Math.Abs(v) >= 10 ? "0.#" : "0.##", CultureInfo.GetCultureInfo("ru-RU")); return Unit.Length > 0 ? s + " " + Unit : s; }
    }
    class FxPreset { public string Name; public double[] Set; public FxPreset(string name, params double[] set) { Name = name; Set = set; } }

    abstract class OwnFx
    {
        public abstract string Key { get; } public abstract string Title { get; } public abstract string About { get; } public abstract string Group { get; } // Group: ключ из PlugGroups
        public abstract FxKnob[] Knobs { get; } public virtual FxPreset[] Presets { get { return new FxPreset[0]; } }
        public volatile double[] Set; public int Rate; // Set меняется только целиком: его читает звуковой поток
        protected OwnFx() { Set = Knobs.Select(k => k.Usual).ToArray(); }
        public abstract void Start(int rate); // память под звук выделяется здесь
        public abstract void Zero(); // забыть прошлый звук
        public abstract void Run(float[] l, float[] r, int n);
        public virtual double Tail { get { return 0; } } // сколько секунд звучит хвост
        public void Turn(int i, double v) { var x = (double[])Set.Clone(); x[i] = Knobs[i].Fit(v); Set = x; }
        public string State { get { return string.Join(";", Knobs.Select((k, i) => k.Id + "=" + Set[i].ToString("R", CultureInfo.InvariantCulture))); } }
        public void Load(string s) { var x = Knobs.Select(k => k.Usual).ToArray(); foreach (string p in (s ?? "").Split(';')) { int e = p.IndexOf('='); double v; if (e < 1 || !double.TryParse(p.Substring(e + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue; for (int i = 0; i < x.Length; i++) if (Knobs[i].Id == p.Substring(0, e)) x[i] = Knobs[i].Fit(v); } Set = x; }
    }
}
