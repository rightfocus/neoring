// Шайба «Рисования» с клавиатуры: WASD и стрелки ведут её, другие клавиши крутят кольцо и включают след. Клавиши можно поменять в настройках.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    static class PuckKeys
    {
        public const int Most = 3; // клавиш на одно действие
        public static readonly string[][] Acts = { new[] { "up", "Вверх", "87,38" }, new[] { "left", "Влево", "65,37" }, new[] { "down", "Вниз", "83,40" }, new[] { "right", "Вправо", "68,39" }, new[] { "ccw", "Кольцо влево", "81" }, new[] { "cw", "Кольцо вправо", "69" }, new[] { "ring", "Следующее кольцо", "82" }, new[] { "trail", "Рисует, пока летит", "70" } };
        static readonly Dictionary<string, List<int>> map = new Dictionary<string, List<int>>(); static PuckKeys() { Fresh(); }
        static List<int> Codes(string s) { int n; return s.Split(',').Select(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : 0).Where(v => v > 0 && v < 255 && Bad(KeyInterop.KeyFromVirtualKey(v)) == null).Distinct().Take(Most).ToList(); }
        static void Fresh() { foreach (string[] a in Acts) map[a[0]] = Codes(a[2]); }
        public static bool Usual { get { return Acts.All(a => map[a[0]].SequenceEqual(Codes(a[2]))); } }
        // Одна клавиша делает только одно. Пустое действие тоже запоминается: его клавиши убрали нарочно.
        public static string Text
        {
            get { return Usual ? "" : string.Join(";", Acts.Select(a => a[0] + ":" + string.Join(",", map[a[0]]))); }
            set { Fresh(); if (string.IsNullOrWhiteSpace(value)) return; var seen = new HashSet<int>(); foreach (string p in value.Split(';')) { int i = p.IndexOf(':'); if (i > 0 && map.ContainsKey(p.Substring(0, i).Trim())) map[p.Substring(0, i).Trim()] = Codes(p.Substring(i + 1)); } foreach (string[] a in Acts) map[a[0]] = map[a[0]].Where(seen.Add).ToList(); }
        }
        public static List<int> Of(string act) { return map[act].ToList(); }
        public static string Act(Key k) { int v = KeyInterop.VirtualKeyFromKey(k); return map.Where(p => p.Value.Contains(v)).Select(p => p.Key).FirstOrDefault(); }
        public static string Title(string act) { return Acts.First(a => a[0] == act)[1]; }
        public static string Name(int vk) { return new Combo { Vk = vk }.Name; }
        public static string Bad(Key k)
        {
            switch (k) { case Key.LeftCtrl: case Key.RightCtrl: case Key.LeftAlt: case Key.RightAlt: case Key.LeftShift: case Key.RightShift: case Key.LWin: case Key.RWin: return "Ctrl, Alt, Shift и Win сами по себе не подойдут"; case Key.Space: return "Пробел двигает полотно, выберите другую клавишу"; case Key.Enter: case Key.Tab: case Key.Escape: case Key.Delete: case Key.Back: case Key.Apps: case Key.F10: return "Эта клавиша занята, выберите другую"; } return KeyInterop.VirtualKeyFromKey(k) == 0 ? "Эту клавишу программа не различает, выберите другую" : null;
        }
        // Поставить клавишу действию. Если она была у другого, переходит сюда; ответ: у кого забрали.
        public static string Set(string act, int old, Key k)
        {
            string bad = Bad(k); if (bad != null) throw new InvalidOperationException(bad); int v = KeyInterop.VirtualKeyFromKey(k); string from = Act(k); if (from == act) { if (old == v) return null; throw new InvalidOperationException("Эта клавиша здесь уже есть"); }
            Change(delegate { if (from != null) map[from].Remove(v); int i = map[act].IndexOf(old); if (i >= 0) map[act][i] = v; else if (map[act].Count < Most) map[act].Add(v); }); return from;
        }
        public static void Remove(string act, int v) { Change(delegate { map[act].Remove(v); }); }
        public static void Reset() { Change(Fresh); }
        static void Change(Action a) { var was = map.ToDictionary(p => p.Key, p => p.Value.ToList()); a(); try { Config.Save(); } catch (Exception) { foreach (var p in was) map[p.Key] = p.Value; throw; } }
    }

    partial class DrawWindow
    {
        const double Push = 2600, Fast = 820; // разгон и предельная скорость с клавиш, точек в секунду
        readonly Dictionary<Key, string> held = new Dictionary<Key, string>(); bool keyed; // keyed: шайбу последними вели клавиши, она тормозит быстрее брошенной
        bool Steers { get { return held.Count > 0; } }
        void LetGo() { held.Clear(); }
        // Ответ: клавиша для шайбы, дальше её не передаём.
        bool PuckKey(KeyEventArgs e)
        {
            string a = PuckKeys.Act(e.Key); if (a == null) return false; bool arrow = e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down; if (arrow && (sel.Count > 0 || !puck)) return false; // стрелками двигают выделенное
            if (!puck) { if (!e.IsRepeat) Say("Шайба выключена. Включите её кнопкой сверху, и клавиши её поведут"); return true; }
            Ring1 r = rings.Count == 0 ? null : rings[Math.Min(usedRing, rings.Count - 1)];
            if (a == "trail") { if (!e.IsRepeat) { EndTail(); trail = !trail; Later(); Say(trail ? "Шайба рисует, пока летит" : "Шайба больше не рисует"); } }
            else if (a == "ring") { if (!e.IsRepeat && r != null) { usedRing = (rings.IndexOf(r) + 1) % rings.Count; Say("Кольцо: " + RingKinds.First(k => k[0] == rings[usedRing].K)[1]); } }
            else if (a == "cw" || a == "ccw") { if (r == null) Say("Наденьте на шайбу кольцо: щёлкните по её середине"); else { r.V = 0; if (r.K == "tools") Spin(r, (a == "cw" ? 1.0 : -1.0) / N); else held[e.Key] = a; } }
            else { if (!Steers) frameAt = clock.Elapsed.TotalSeconds; held[e.Key] = a; }
            Live(); return true;
        }
        void PuckUp(KeyEventArgs e) { if (held.Remove(e.Key)) Live(); }
        // Доля кадра: разгон к нажатой стороне. Shift ведёт медленно и точно.
        void Steer(double dt)
        {
            if (dt <= 0) return; var go = new Vector(); double spin = 0; foreach (string a in held.Values.Distinct()) { if (a == "up") go.Y--; else if (a == "down") go.Y++; else if (a == "left") go.X--; else if (a == "right") go.X++; else if (a == "cw") spin++; else if (a == "ccw") spin--; }
            if (spin != 0 && rings.Count > 0) { Ring1 r = rings[Math.Min(usedRing, rings.Count - 1)]; r.V = 0; Spin(r, spin * .3 * dt); }
            if (act == Act.Puck) return; if (go.Length == 0) { if (keyed && pv.Length > 0) pv *= Math.Exp(-2.2 * dt); return; }
            go.Normalize(); keyed = true; double top = Keyboard.Modifiers == ModifierKeys.Shift ? Fast * .3 : Fast, along = Vector.Multiply(pv, go); Vector side = pv - go * along; along = along > top ? Math.Max(top, along * Math.Exp(-6 * dt)) : Math.Min(top, along + Push * dt); pv = go * along + side * Math.Exp(-7 * dt);
        }
    }

    class PuckKeysWindow : NeoWindow
    {
        readonly StackPanel rows = new StackPanel(); readonly Button usual = new Button { Content = "Вернуть как было", HorizontalAlignment = HorizontalAlignment.Left, Focusable = false }; readonly TextBlock say = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) });
        string waits; int old; // какому действию и вместо какой клавиши ждём нажатия; old 0: добавить ещё одну
        static Brush Paint(byte r, byte g, byte b) { return new SolidColorBrush(Hue.Rgb(r, g, b)); }
        public PuckKeysWindow() : base("Клавиши шайбы", false)
        {
            Width = 500; SizeToContent = SizeToContent.Height; var p = new StackPanel(); p.Children.Add(new TextBlock { Text = "Так шайбой управляют в «Рисовании» на компьютере. Щёлкните по клавише и нажмите новую. Shift ведёт шайбу медленно и точно. Если что-то выделено, стрелки двигают выделенное.", TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Paint(0x8F, 0xB4, 0xC8), Margin = new Thickness(0, 0, 0, 14) });
            p.Children.Add(rows); p.Children.Add(usual); p.Children.Add(say); Body = p; usual.Click += delegate { Do(PuckKeys.Reset, "Клавиши снова обычные"); }; Deactivated += delegate { Stop(); }; IsVisibleChanged += delegate { if (!IsVisible) Stop(); }; Fill();
        }
        void Stop() { if (waits == null) return; waits = null; say.Text = ""; Fill(); }
        void Do(Action a, string done) { waits = null; try { a(); say.Text = done; } catch (InvalidOperationException ex) { say.Text = ex.Message; } catch (Exception ex) { say.Text = "Не сохранилось: " + ex.Message; } Fill(); }
        void Wait(string act, int v) { waits = act; old = v; say.Text = v == 0 ? "Нажмите клавишу. Передумали: Esc" : "Нажмите новую клавишу. Delete: убрать эту, Esc: оставить"; Fill(); Activate(); Focus(); }
        void Fill()
        {
            rows.Children.Clear(); usual.Visibility = PuckKeys.Usual ? Visibility.Collapsed : Visibility.Visible;
            foreach (string[] x in PuckKeys.Acts)
            {
                string act = x[0]; var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) }; var name = new TextBlock { Text = x[1], Width = 180, FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(name, Dock.Left); row.Children.Add(name); var line = new WrapPanel(); row.Children.Add(line); List<int> l = PuckKeys.Of(act);
                Action<string, int, string> add = (text, v, tip) => { bool on = waits == act && old == v; var b = new Button { Content = on ? "Нажмите…" : text, MinWidth = 44, Focusable = false, Margin = new Thickness(0, 0, 8, 0), ToolTip = tip }; AutomationProperties.SetName(b, x[1] + ": " + tip + (v == 0 ? "" : " " + text)); if (on) { b.Background = Paint(0xC2, 0x2F, 0x80); b.Foreground = Brushes.White; } b.Click += delegate { if (on) Stop(); else Wait(act, v); }; line.Children.Add(b); };
                foreach (int v in l) add(PuckKeys.Name(v), v, "Заменить или убрать"); if (l.Count < PuckKeys.Most) add("＋", 0, "Добавить клавишу"); rows.Children.Add(row);
            }
        }
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (waits == null) { base.OnPreviewKeyDown(e); return; } e.Handled = true; if (e.IsRepeat) return; Key k = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key; if (k == Key.Escape) { Stop(); return; } Got(k);
        }
        void Got(Key k)
        {
            string act = waits; int was = old; if (k == Key.Delete && was != 0) { Do(delegate { PuckKeys.Remove(act, was); }, "Убрано"); return; } string bad = PuckKeys.Bad(k); if (bad != null) { say.Text = bad; return; }
            string from = null; Do(delegate { from = PuckKeys.Set(act, was, k); }, "Готово"); if (from != null) say.Text = "Готово. Раньше эта клавиша была у «" + PuckKeys.Title(from) + "»";
        }
    }
}
