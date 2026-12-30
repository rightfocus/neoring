// Полотно карты: рисует уровень, выделяет фигуры, двигает их и помнит отмену.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    class MapCanvas : FrameworkElement
    {
        public const string HeroId = "hero";
        public readonly HashSet<string> Sel = new HashSet<string>();

        const double ZoomMin = 4, ZoomMax = 200, MinSide = 0.1, HitR = 9, Handle = 10;

        MapLevel level;
        readonly List<MapLevel> hist = new List<MapLevel>();
        int index;
        string lastMark = "";
        int markTick;

        double zoom = 40, ox, oy;
        bool snap = true, grid = true, fitPending, spaceDown, hoverOk, finishing;
        double step = 0.5;
        Point mousePx, downPx, grabMap;
        string tip;

        Act act, pending;
        MouseButton gestureButton;
        MapLevel gestureBase, draft;
        List<Pose> poses;
        HashSet<string> selBefore;
        string clickId;
        bool clickCtrl, boxAdd, roundShape;
        Point box0;
        double centerX, centerY, anchorX, anchorY, axX, axY, ayX, ayY, startW, startH, sizeA, spinLast, spinRaw;
        int sizeGrip;

        List<MapItem> brush;
        List<Point> spots;
        static List<MapItem> pocket;
        static int pocketN;

        Point[] sizePts, framePoly;
        Rect frameRect;
        bool frameBox, spinOn, heroGlow, eatRight;
        Point spinScr, heroScr;
        double heroRad;

        readonly Dictionary<int, SolidColorBrush> brushBy = new Dictionary<int, SolidColorBrush>();
        readonly Dictionary<long, Pen> penBy = new Dictionary<long, Pen>();
        readonly Dictionary<string, Color> colorBy = new Dictionary<string, Color>();
        readonly CultureInfo ru = CultureInfo.GetCultureInfo("ru-RU");
        readonly Typeface font = new Typeface("Segoe UI");
        SolidColorBrush outsideBrush, selBrush, tipBg, whiteBrush, shadeBrush, labelBrush;
        Pen glow1, glow2, glow3, thinSel, handleEdge, pathPen, gridMinor, gridMajor, borderPen, boxPen;

        static readonly int[] GX = { -1, 0, 1, 1, 1, 0, -1, -1 };
        static readonly int[] GY = { 1, 1, 1, 0, -1, -1, -1, 0 };

        enum Act { None, Pan, Move, Size, Spin, Box, Path, Brush }

        sealed class Pose
        {
            public bool Hero;
            public MapItem Item;
            public string Id;
            public double X, Y, W, H, A, Dx, Dy;
        }

        public MapCanvas()
        {
            Focusable = true;
            KeyboardNavigation.SetIsTabStop(this, true);
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            AutomationProperties.SetName(this, "Карта уровня");
            level = new MapLevel();
            hist.Add(level);
            ReadyPaint();
        }

        public MapLevel Level { get { return level; } }

        public bool Snap { get { return snap; } set { snap = value; } }
        public bool Grid { get { return grid; } set { grid = value; InvalidateVisual(); } }
        public double Step { get { return step; } set { step = value; InvalidateVisual(); } }

        public double Zoom
        {
            get { return zoom; }
            set
            {
                double z = value;
                if (double.IsNaN(z) || double.IsInfinity(z)) return;
                if (z < ZoomMin) z = ZoomMin;
                if (z > ZoomMax) z = ZoomMax;
                if (Math.Abs(z - zoom) < 1e-12) return;
                double w = ActualWidth, h = ActualHeight;
                if (w > 1 && h > 1)
                {
                    Point m = ToMap(new Point(w / 2, h / 2));
                    zoom = z;
                    ox = m.X - (w / 2) / zoom;
                    oy = m.Y + (h / 2) / zoom;
                }
                else zoom = z;
                InvalidateVisual();
            }
        }

        public List<MapItem> Brush
        {
            get { return brush; }
            set { brush = value; InvalidateVisual(); }
        }

        public event Action Changed;
        public event Action Picked;
        public event Action BrushOff;

        public bool CanUndo { get { return index > 0; } }
        public bool CanRedo { get { return index >= 0 && index < hist.Count - 1; } }

        public void Open(MapLevel m)
        {
            if (act != Act.None || pending != Act.None) Finish(true);
            if (m == null) m = new MapLevel();
            if (m.Items == null) m.Items = new List<MapItem>();
            if (m.Hero == null) m.Hero = new MapHero();
            level = m.Copy();
            if (level.Items == null) level.Items = new List<MapItem>();
            if (level.Hero == null) level.Hero = new MapHero();
            hist.Clear();
            hist.Add(level);
            index = 0;
            Sel.Clear();
            lastMark = "";
            markTick = 0;
            tip = null;
            Fit();
            InvalidateVisual();
            FirePicked();
        }

        public List<MapItem> Chosen()
        {
            var r = new List<MapItem>();
            if (level == null || level.Items == null) return r;
            foreach (var it in level.Items)
                if (it != null && Sel.Contains(it.Id)) r.Add(it);
            return r;
        }

        public void Select(IEnumerable<string> ids)
        {
            Sel.Clear();
            if (ids != null)
            {
                foreach (var id in ids)
                {
                    if (id == null) continue;
                    if (id == HeroId || HasItem(id)) Sel.Add(id);
                }
            }
            InvalidateVisual();
            FirePicked();
        }

        public void SelectAll()
        {
            Sel.Clear();
            if (level.Items != null)
                foreach (var it in level.Items)
                    if (it != null && it.Id != null && it.Id.Length > 0) Sel.Add(it.Id);
            Sel.Add(HeroId);
            InvalidateVisual();
            FirePicked();
        }

        public void Edit(Func<MapItem, MapItem> f, string mark)
        {
            if (f == null || level == null || level.Items == null) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            bool any = false;
            var list = new List<MapItem>(level.Items.Count);
            foreach (var it in level.Items)
            {
                if (it != null && Sel.Contains(it.Id))
                {
                    any = true;
                    MapItem n = f(it);
                    list.Add(n == null ? it : n);
                }
                else list.Add(it);
            }
            if (!any) return;
            var next = level.Copy();
            next.Items = list;
            Commit(next, mark);
        }

        public void EditHero(Func<MapHero, MapHero> f, string mark)
        {
            if (f == null || level == null || level.Hero == null) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            MapHero n = f(level.Hero);
            if (n == null) return;
            var next = level.Copy();
            next.Hero = n;
            Commit(next, mark);
        }

        public void EditLevel(Action<MapLevel> f, string mark)
        {
            if (f == null || level == null) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            var next = level.Copy();
            f(next);
            if (next.Items == null) next.Items = new List<MapItem>();
            if (next.Hero == null) next.Hero = level.Hero;
            Commit(next, mark);
        }

        public void Undo()
        {
            if (act != Act.None || pending != Act.None) { Finish(true); return; }
            if (!CanUndo) return;
            index--;
            level = hist[index];
            lastMark = "";
            Prune();
            tip = null;
            InvalidateVisual();
            FireChanged();
            FirePicked();
        }

        public void Redo()
        {
            if (act != Act.None || pending != Act.None) { Finish(true); return; }
            if (!CanRedo) return;
            index++;
            level = hist[index];
            lastMark = "";
            Prune();
            tip = null;
            InvalidateVisual();
            FireChanged();
            FirePicked();
        }

        public void Delete()
        {
            if (level == null || level.Items == null) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            bool any = false;
            var list = new List<MapItem>();
            foreach (var it in level.Items)
            {
                if (it != null && Sel.Contains(it.Id))
                {
                    any = true;
                    Sel.Remove(it.Id);
                }
                else list.Add(it);
            }
            if (!any) return;
            var next = level.Copy();
            next.Items = list;
            Commit(next, "");
            FirePicked();
        }

        public void Copy()
        {
            pocket = new List<MapItem>();
            pocketN = 0;
            if (level == null || level.Items == null) return;
            foreach (var it in level.Items)
                if (it != null && Sel.Contains(it.Id)) pocket.Add(it.With(delegate(MapItem t) { }));
        }

        public void Paste()
        {
            if (pocket == null || pocket.Count == 0) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            pocketN++;
            double s = GridStep();
            var made = new List<MapItem>();
            foreach (var it in pocket)
            {
                double dx = s * pocketN, dy = s * pocketN;
                made.Add(it.With(delegate(MapItem t)
                {
                    t.Id = MapItem.NewId();
                    t.X = t.X + dx;
                    t.Y = t.Y + dy;
                }));
            }
            AddAndSelect(made, "");
        }

        public void Duplicate()
        {
            var src = Chosen();
            if (src.Count == 0) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            double s = GridStep();
            var made = new List<MapItem>();
            foreach (var it in src)
            {
                made.Add(it.With(delegate(MapItem t)
                {
                    t.Id = MapItem.NewId();
                    t.X = t.X + s;
                    t.Y = t.Y + s;
                }));
            }
            AddAndSelect(made, "");
        }

        public void Raise(bool top)
        {
            if (level == null || level.Items == null) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            var pick = new List<MapItem>();
            var rest = new List<MapItem>();
            foreach (var it in level.Items)
            {
                if (it != null && Sel.Contains(it.Id)) pick.Add(it);
                else rest.Add(it);
            }
            if (pick.Count == 0) return;
            var list = new List<MapItem>();
            if (top) { list.AddRange(rest); list.AddRange(pick); }
            else { list.AddRange(pick); list.AddRange(rest); }
            bool same = list.Count == level.Items.Count;
            if (same)
                for (int i = 0; i < list.Count; i++)
                    if (!object.ReferenceEquals(list[i], level.Items[i])) { same = false; break; }
            if (same) return;
            var next = level.Copy();
            next.Items = list;
            Commit(next, "raise");
        }

        public void Turn(double by)
        {
            if (Sel.Count == 0 || double.IsNaN(by) || double.IsInfinity(by) || Math.Abs(by) < 1e-12) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            int n;
            Point mid = GroupMid(out n);
            if (n == 0) return;
            var next = level.Copy();
            double rad = by * Math.PI / 180.0;
            double cs = Math.Cos(rad), sn = Math.Sin(rad);
            if (Sel.Contains(HeroId) && level.Hero != null)
            {
                next.Hero = level.Hero.With(delegate(MapHero h)
                {
                    if (n > 1)
                    {
                        double dx = h.X - mid.X, dy = h.Y - mid.Y;
                        h.X = mid.X + dx * cs - dy * sn;
                        h.Y = mid.Y + dx * sn + dy * cs;
                    }
                    h.A = MapItem.Turned(h.A + by);
                });
            }
            var list = new List<MapItem>();
            foreach (var it in level.Items)
            {
                if (it == null || !Sel.Contains(it.Id)) { list.Add(it); continue; }
                list.Add(it.With(delegate(MapItem t)
                {
                    if (n > 1)
                    {
                        double dx = t.X - mid.X, dy = t.Y - mid.Y;
                        t.X = mid.X + dx * cs - dy * sn;
                        t.Y = mid.Y + dx * sn + dy * cs;
                    }
                    t.A = MapItem.Turned(t.A + by);
                }));
            }
            next.Items = list;
            Commit(next, "turn");
            FirePicked();
        }

        public void Flip()
        {
            if (Sel.Count == 0) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            int n;
            Point mid = GroupMid(out n);
            if (n == 0) return;
            double mx = mid.X;
            var next = level.Copy();
            if (Sel.Contains(HeroId) && level.Hero != null)
            {
                next.Hero = level.Hero.With(delegate(MapHero h)
                {
                    h.X = mx * 2 - h.X;
                    h.A = MapItem.Turned(360 - h.A);
                });
            }
            var list = new List<MapItem>();
            foreach (var it in level.Items)
            {
                if (it == null || !Sel.Contains(it.Id)) { list.Add(it); continue; }
                list.Add(it.With(delegate(MapItem t)
                {
                    t.X = mx * 2 - t.X;
                    if (t.S == "wedge")
                    {
                        t.A = MapItem.Turned(270 - t.A);
                        double w = t.W; t.W = t.H; t.H = w;
                    }
                    else t.A = MapItem.Turned(360 - t.A);
                }));
            }
            next.Items = list;
            Commit(next, "flip");
            FirePicked();
        }

        bool moved; // масштаб или место карты выбрал человек
        public void Fit()
        {
            moved = false;
            fitPending = false;
            if (level == null) return;
            if (ActualWidth < 2 || ActualHeight < 2) { fitPending = true; return; }
            double lw = level.W < 1 ? 1 : level.W;
            double lh = level.H < 1 ? 1 : level.H;
            double z = Math.Min(ActualWidth / lw, ActualHeight / lh) * 0.92;
            if (z < ZoomMin) z = ZoomMin;
            if (z > ZoomMax) z = ZoomMax;
            zoom = z;
            ox = lw / 2 - ActualWidth / (2 * zoom);
            oy = lh / 2 + ActualHeight / (2 * zoom);
            InvalidateVisual();
        }

        // Точка в координатах полотна (как у мыши), не монитора.
        public Point ToMap(Point screen)
        {
            return new Point(ox + screen.X / zoom, oy - screen.Y / zoom);
        }

        public Point ToScreen(double x, double y)
        {
            return new Point((x - ox) * zoom, (oy - y) * zoom);
        }

        public void Put(List<MapItem> set, Point screen)
        {
            if (set == null || set.Count == 0) return;
            if (double.IsNaN(screen.X) || double.IsNaN(screen.Y)) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            AddAndSelect(Spawn(set, ToMap(screen), true), "");
        }

        void AddAndSelect(List<MapItem> made, string mark)
        {
            if (made == null || made.Count == 0 || level == null) return;
            var list = new List<MapItem>();
            if (level.Items != null) list.AddRange(level.Items);
            list.AddRange(made);
            var next = level.Copy();
            next.Items = list;
            Sel.Clear();
            foreach (var it in made) if (it != null && it.Id != null) Sel.Add(it.Id);
            Commit(next, mark);
            FirePicked();
        }

        void Commit(MapLevel next, string mark)
        {
            if (next == null) return;
            int now = Environment.TickCount;
            int dt = unchecked(now - markTick);
            bool merge = mark != null && mark.Length > 0 && mark == lastMark && index > 0 && hist.Count > 0 && index == hist.Count - 1 && dt >= 0 && dt <= 800;
            if (merge) hist[index] = next;
            else
            {
                while (hist.Count > index + 1) hist.RemoveAt(hist.Count - 1);
                hist.Add(next);
                index++;
                while (hist.Count > 201)
                {
                    hist.RemoveAt(0);
                    if (index > 0) index--;
                }
                lastMark = mark == null ? "" : mark;
            }
            markTick = now;
            level = next;
            InvalidateVisual();
            FireChanged();
        }

        void Nudge(double dx, double dy)
        {
            if (Sel.Count == 0 || level == null) return;
            if (act != Act.None || pending != Act.None) Finish(false);
            bool hero = Sel.Contains(HeroId) && level.Hero != null;
            bool any = hero;
            if (level.Items != null)
                foreach (var it in level.Items)
                    if (it != null && Sel.Contains(it.Id)) { any = true; break; }
            if (!any) return;
            var next = level.Copy();
            if (hero) next.Hero = level.Hero.With(delegate(MapHero h) { h.X += dx; h.Y += dy; });
            var list = new List<MapItem>();
            if (level.Items != null)
                foreach (var it in level.Items)
                {
                    if (it != null && Sel.Contains(it.Id)) list.Add(it.With(delegate(MapItem t) { t.X += dx; t.Y += dy; }));
                    else list.Add(it);
                }
            next.Items = list;
            Commit(next, "arrow");
            FirePicked();
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.ChangedButton != MouseButton.Middle) return;
            Take(e);
            Focus();
            BeginPan(MouseButton.Middle);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Take(e);
            downPx = mousePx;
            grabMap = ToMap(mousePx);
            Focus();
            if (spaceDown) { BeginPan(MouseButton.Left); e.Handled = true; return; }
            if (brush != null && brush.Count > 0) { BeginBrush(); e.Handled = true; return; }
            UpdateChrome();
            int grip = HitGrip(mousePx);
            bool onSpin = HitSpin(mousePx);
            if (grip >= 0 && onSpin)
            {
                if (Dist(spinScr, mousePx) < Dist(sizePts[grip], mousePx)) grip = -1;
                else onSpin = false;
            }
            if (grip >= 0) { BeginSize(grip); e.Handled = true; return; }
            if (onSpin) { BeginSpin(); e.Handled = true; return; }
            MapItem path = PathHit(mousePx);
            if (path != null) { BeginPath(path); e.Handled = true; return; }

            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            string id = HitTop(grabMap);
            if (id != null)
            {
                if (ctrl)
                {
                    if (Sel.Contains(id)) Sel.Remove(id);
                    else Sel.Add(id);
                    InvalidateVisual();
                    FirePicked();
                }
                else
                {
                    if (!Sel.Contains(id))
                    {
                        Sel.Clear();
                        Sel.Add(id);
                        FirePicked();
                        InvalidateVisual();
                    }
                    clickId = id;
                    clickCtrl = false;
                    Remember();
                    Arm(Act.Move);
                }
            }
            else
            {
                clickId = null;
                selBefore = new HashSet<string>(Sel);
                boxAdd = ctrl;
                box0 = mousePx;
                if (!ctrl)
                {
                    if (Sel.Count > 0) { Sel.Clear(); FirePicked(); }
                }
                Arm(Act.Box);
            }
            e.Handled = true;
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);
            Focus();
            eatRight = brush != null;
            if (!eatRight) return;
            if (act != Act.None || pending != Act.None) Finish(true);
            brush = null;
            spots = null;
            InvalidateVisual();
            FireBrushOff();
            e.Handled = true;
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if (eatRight) { eatRight = false; e.Handled = true; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Take(e);
            if (act == Act.Pan) DoPan(mousePx);
            else if (act == Act.Move) DoMove(ToMap(mousePx));
            else if (act == Act.Size) DoSize(ToMap(mousePx));
            else if (act == Act.Spin) DoSpin(ToMap(mousePx));
            else if (act == Act.Path) DoPath(ToMap(mousePx));
            else if (act == Act.Box) InvalidateVisual();
            else if (act == Act.Brush) { Lay(ToMap(mousePx)); InvalidateVisual(); }
            else if (pending == Act.Move || pending == Act.Box)
            {
                if (Dist(mousePx, downPx) >= 4)
                {
                    if (pending == Act.Move) BeginMove();
                    else { act = Act.Box; pending = Act.None; InvalidateVisual(); }
                }
            }
            else if (brush != null) InvalidateVisual();
            UpdateCursor();
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            Take(e);
            if ((act != Act.None || pending != Act.None) && e.ChangedButton == gestureButton)
            {
                Finish(false);
                e.Handled = true;
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (finishing) return;
            if (act != Act.None || pending != Act.None) Finish(false);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Take(e);
            if (brush != null && brush.Count > 0 && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            {
                SpinBrush(e.Delta > 0 ? 15 : -15);
                e.Handled = true;
                return;
            }
            Point m = ToMap(mousePx);
            double z = zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12);
            if (z < ZoomMin) z = ZoomMin;
            if (z > ZoomMax) z = ZoomMax;
            if (Math.Abs(z - zoom) > 1e-12)
            {
                zoom = z; moved = true;
                ox = m.X - mousePx.X / zoom;
                oy = m.Y + mousePx.Y / zoom;
                InvalidateVisual();
            }
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (HandleKey(e)) { e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.Key == Key.Space) spaceDown = false;
            base.OnKeyUp(e);
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            spaceDown = false;
            base.OnLostKeyboardFocus(e);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            if (fitPending || !moved) Fit(); // пока карту не двигали, она видна целиком
        }

        bool HandleKey(KeyEventArgs e)
        {
            ModifierKeys mod = Keyboard.Modifiers;
            bool ctrl = (mod & ModifierKeys.Control) != 0;
            bool shift = (mod & ModifierKeys.Shift) != 0;
            bool alt = (mod & ModifierKeys.Alt) != 0;
            if (e.Key == Key.Escape)
            {
                if (act != Act.None || pending != Act.None) Finish(true);
                if (brush != null)
                {
                    brush = null;
                    spots = null;
                    InvalidateVisual();
                    FireBrushOff();
                }
                return true;
            }
            if (e.Key == Key.Space) { spaceDown = true; return true; }
            if (ctrl && e.Key == Key.Z) { if (shift) Redo(); else Undo(); return true; }
            if (ctrl && e.Key == Key.Y) { Redo(); return true; }
            if (ctrl && (e.Key == Key.D0 || e.Key == Key.NumPad0)) { Fit(); return true; }
            if (ctrl && e.Key == Key.A) { SelectAll(); return true; }
            if (ctrl && e.Key == Key.C) { Copy(); return true; }
            if (ctrl && e.Key == Key.V) { Paste(); return true; }
            if (ctrl && e.Key == Key.D) { Duplicate(); return true; }
            if (e.Key == Key.Delete) { Delete(); return true; }
            if (!ctrl && !alt && e.Key == Key.R)
            {
                double by = shift ? -15 : 15;
                if (brush != null && brush.Count > 0) SpinBrush(by);
                else Turn(by);
                return true;
            }
            if (!ctrl && (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down))
            {
                double s = GridStep();
                if (shift) s *= 5;
                if (e.Key == Key.Left) Nudge(-s, 0);
                else if (e.Key == Key.Right) Nudge(s, 0);
                else if (e.Key == Key.Up) Nudge(0, s);
                else Nudge(0, -s);
                return true;
            }
            return false;
        }

        void Arm(Act kind)
        {
            pending = kind;
            gestureButton = MouseButton.Left;
            if (!IsMouseCaptured) CaptureMouse();
        }

        void BeginPan(MouseButton button)
        {
            gestureButton = button;
            act = Act.Pan;
            pending = Act.None;
            downPx = mousePx;
            ox0 = ox;
            oy0 = oy;
            if (!IsMouseCaptured) CaptureMouse();
        }

        double ox0, oy0;

        void DoPan(Point screen)
        {
            moved = true; ox = ox0 - (screen.X - downPx.X) / zoom;
            oy = oy0 + (screen.Y - downPx.Y) / zoom;
            InvalidateVisual();
        }

        void Remember()
        {
            gestureBase = hist.Count > 0 ? hist[index] : level;
            selBefore = new HashSet<string>(Sel);
        }

        void BeginMove()
        {
            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            bool anyItem = false;
            if (selBefore != null)
                foreach (var id in selBefore)
                    if (id != HeroId) { anyItem = true; break; }
            BuildDraft(alt && anyItem);
            if (poses == null || poses.Count == 0)
            {
                DropDraft();
                act = Act.None;
                pending = Act.None;
                if (IsMouseCaptured) ReleaseMouseCapture();
                return;
            }
            Point c = CenterOf(poses);
            centerX = c.X; centerY = c.Y;
            act = Act.Move;
            pending = Act.None;
            DoMove(ToMap(mousePx));
        }

        void BeginSize(int grip)
        {
            Remember();
            BuildDraft(false);
            if (poses == null || poses.Count != 1 || poses[0].Hero || poses[0].Item == null)
            {
                DropDraft();
                act = Act.None;
                if (IsMouseCaptured) ReleaseMouseCapture();
                return;
            }
            Pose p = poses[0];
            sizeGrip = grip;
            sizeA = p.A;
            startW = p.W;
            startH = p.H;
            roundShape = p.Item.Round;
            double rad = sizeA * Math.PI / 180.0;
            axX = Math.Cos(rad); axY = Math.Sin(rad);
            ayX = -Math.Sin(rad); ayY = Math.Cos(rad);
            int hx = GX[grip], hy = GY[grip];
            double ux = hx == 0 ? 0 : -hx * 0.5;
            double uy = hy == 0 ? 0 : -hy * 0.5;
            double lx = ux * startW, ly = uy * startH;
            anchorX = p.X + lx * axX + ly * ayX;
            anchorY = p.Y + lx * axY + ly * ayY;
            act = Act.Size;
            pending = Act.None;
            gestureButton = MouseButton.Left;
            if (!IsMouseCaptured) CaptureMouse();
        }

        void BeginSpin()
        {
            Remember();
            BuildDraft(false);
            if (poses == null || poses.Count == 0)
            {
                DropDraft();
                act = Act.None;
                if (IsMouseCaptured) ReleaseMouseCapture();
                return;
            }
            Point c = CenterOf(poses);
            centerX = c.X; centerY = c.Y;
            grabMap = ToMap(mousePx);
            spinLast = Math.Atan2(grabMap.Y - centerY, grabMap.X - centerX) * 180.0 / Math.PI;
            spinRaw = 0;
            act = Act.Spin;
            pending = Act.None;
            gestureButton = MouseButton.Left;
            if (!IsMouseCaptured) CaptureMouse();
        }

        void BeginPath(MapItem it)
        {
            if (it.Id != null && !Sel.Contains(it.Id)) Sel.Add(it.Id);
            Remember();
            BuildDraft(false);
            act = Act.Path;
            pending = Act.None;
            clickId = it.Id;
            gestureButton = MouseButton.Left;
            if (!IsMouseCaptured) CaptureMouse();
        }

        void BeginBrush()
        {
            spots = new List<Point>();
            act = Act.Brush;
            pending = Act.None;
            gestureButton = MouseButton.Left;
            Lay(ToMap(mousePx));
            if (!IsMouseCaptured) CaptureMouse();
            InvalidateVisual();
        }

        void BuildDraft(bool cloneItems)
        {
            if (gestureBase == null) gestureBase = level;
            var list = new List<MapItem>();
            var neu = new List<Pose>();
            Sel.Clear();
            bool wantHero = selBefore != null && selBefore.Contains(HeroId);
            if (gestureBase.Items != null)
            {
                foreach (var it in gestureBase.Items)
                {
                    if (it == null) { list.Add(it); continue; }
                    bool on = selBefore != null && it.Id != null && selBefore.Contains(it.Id);
                    if (on && cloneItems)
                    {
                        // Копия остаётся на месте, выделенная фигура едет дальше.
                        list.Add(it.With(delegate(MapItem t) { t.Id = MapItem.NewId(); }));
                        MapItem mov = it.With(delegate(MapItem t) { });
                        list.Add(mov);
                        neu.Add(TakePose(mov));
                        Sel.Add(mov.Id);
                    }
                    else if (on)
                    {
                        MapItem c = it.With(delegate(MapItem t) { });
                        list.Add(c);
                        neu.Add(TakePose(c));
                        if (c.Id != null) Sel.Add(c.Id);
                    }
                    else list.Add(it);
                }
            }
            var next = gestureBase.Copy();
            next.Items = list;
            if (wantHero && gestureBase.Hero != null)
            {
                next.Hero = gestureBase.Hero.With(delegate(MapHero h) { });
                neu.Add(TakeHero(next.Hero));
                Sel.Add(HeroId);
            }
            poses = neu;
            draft = next;
            level = next;
        }

        static Pose TakePose(MapItem it)
        {
            var p = new Pose();
            p.Item = it;
            p.Id = it.Id;
            p.X = it.X; p.Y = it.Y; p.W = it.W; p.H = it.H; p.A = it.A; p.Dx = it.Dx; p.Dy = it.Dy;
            return p;
        }

        static Pose TakeHero(MapHero h)
        {
            var p = new Pose();
            p.Hero = true;
            p.Id = HeroId;
            p.X = h.X; p.Y = h.Y; p.A = h.A;
            return p;
        }

        void DoMove(Point map)
        {
            if (poses == null) return;
            double dx = map.X - grabMap.X, dy = map.Y - grabMap.Y;
            Point want = new Point(centerX + dx, centerY + dy);
            Point sn = SnapPt(want);
            dx = sn.X - centerX; dy = sn.Y - centerY;
            foreach (var p in poses) WritePos(p, p.X + dx, p.Y + dy, p.A);
            InvalidateVisual();
            FirePicked();
        }

        void DoSize(Point map)
        {
            if (poses == null || poses.Count == 0 || poses[0].Item == null) return;
            int hx = GX[sizeGrip], hy = GY[sizeGrip];
            double amx = map.X - anchorX, amy = map.Y - anchorY;
            double projX = amx * axX + amy * axY;
            double projY = amx * ayX + amy * ayY;
            double newW = hx == 0 ? startW : (hx > 0 ? projX : -projX);
            double newH = hy == 0 ? startH : (hy > 0 ? projY : -projY);
            if (newW < MinSide) newW = MinSide;
            if (newH < MinSide) newH = MinSide;
            if (snap)
            {
                double st = GridStep();
                if (hx != 0) newW = Math.Max(MinSide, Math.Round(newW / st) * st);
                if (hy != 0) newH = Math.Max(MinSide, Math.Round(newH / st) * st);
            }
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (roundShape)
            {
                double s = (hx != 0 && hy != 0) ? Math.Max(newW, newH) : (hx != 0 ? newW : newH);
                newW = s; newH = s;
            }
            else if (shift && startW > 1e-8 && startH > 1e-8)
            {
                if (hx != 0 && hy == 0) newH = newW * startH / startW;
                else if (hy != 0 && hx == 0) newW = newH * startW / startH;
                else if (hx != 0 && hy != 0)
                {
                    if (newW / startW >= newH / startH) newH = newW * startH / startW;
                    else newW = newH * startW / startH;
                }
            }
            if (newW < MinSide) newW = MinSide;
            if (newH < MinSide) newH = MinSide;
            double oxs = hx == 0 ? 0 : hx * newW / 2.0;
            double oys = hy == 0 ? 0 : hy * newH / 2.0;
            double cx = anchorX + oxs * axX + oys * ayX;
            double cy = anchorY + oxs * axY + oys * ayY;
            Pose p = poses[0];
            p.Item.X = cx; p.Item.Y = cy; p.Item.W = newW; p.Item.H = newH; p.Item.A = sizeA;
            tip = Num(newW) + " × " + Num(newH) + " м";
            InvalidateVisual();
            FirePicked();
        }

        void DoSpin(Point map)
        {
            if (poses == null || poses.Count == 0) return;
            double ang = Math.Atan2(map.Y - centerY, map.X - centerX) * 180.0 / Math.PI;
            spinRaw += Norm(ang - spinLast);
            spinLast = ang;
            bool free = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            double delta = free ? spinRaw : Math.Round(spinRaw / 15.0) * 15.0;
            double rad = delta * Math.PI / 180.0;
            double cs = Math.Cos(rad), sn = Math.Sin(rad);
            bool one = poses.Count == 1;
            foreach (var p in poses)
            {
                double x = p.X, y = p.Y;
                if (!one)
                {
                    double dx = p.X - centerX, dy = p.Y - centerY;
                    x = centerX + dx * cs - dy * sn;
                    y = centerY + dx * sn + dy * cs;
                }
                WritePos(p, x, y, MapItem.Turned(p.A + delta));
            }
            double show = one ? MapItem.Turned(poses[0].A + delta) : delta;
            tip = Num(show) + "°";
            InvalidateVisual();
            FirePicked();
        }

        void DoPath(Point map)
        {
            if (poses == null) return;
            Point e = SnapPt(map);
            foreach (var p in poses)
            {
                if (p.Hero || p.Item == null || p.Id != clickId) continue;
                p.Item.Dx = e.X - p.X;
                p.Item.Dy = e.Y - p.Y;
            }
            InvalidateVisual();
            FirePicked();
        }

        void WritePos(Pose p, double x, double y, double a)
        {
            if (p.Hero)
            {
                if (draft != null && draft.Hero != null) { draft.Hero.X = x; draft.Hero.Y = y; draft.Hero.A = a; }
            }
            else if (p.Item != null)
            {
                p.Item.X = x; p.Item.Y = y; p.Item.A = a;
            }
        }

        void Finish(bool cancel)
        {
            if (finishing) return;
            Act was = act;
            Act pend = pending;
            if (was == Act.None && pend == Act.None) return;
            finishing = true;
            act = Act.None;
            pending = Act.None;
            try
            {
                if (was == Act.Pan)
                {
                    if (cancel) { ox = ox0; oy = oy0; InvalidateVisual(); }
                }
                else if (was == Act.Box)
                {
                    if (cancel) RestoreSel();
                    else ApplyBox();
                    InvalidateVisual();
                    FirePicked();
                }
                else if (was == Act.Brush)
                {
                    if (cancel) { spots = null; InvalidateVisual(); }
                    else CommitBrush();
                }
                else if (was == Act.Move || was == Act.Size || was == Act.Spin || was == Act.Path)
                {
                    if (cancel) DropDraft();
                    else KeepDraft();
                    InvalidateVisual();
                    FirePicked();
                }
                else if (pend == Act.Box)
                {
                    if (cancel) RestoreSel();
                }
                else if (pend == Act.Move && !cancel) Collapse();
                tip = null;
                if (IsMouseCaptured) ReleaseMouseCapture();
            }
            finally { finishing = false; }
        }

        void KeepDraft()
        {
            if (draft != null && gestureBase != null && Differs(draft, gestureBase)) Commit(draft, "");
            else
            {
                if (hist.Count > 0) level = hist[index];
                RestoreSel();
            }
            draft = null;
            poses = null;
        }

        void DropDraft()
        {
            if (hist.Count > 0) level = hist[index];
            RestoreSel();
            draft = null;
            poses = null;
            InvalidateVisual();
        }

        void RestoreSel()
        {
            if (selBefore == null) return;
            Sel.Clear();
            foreach (var id in selBefore) Sel.Add(id);
        }

        void Collapse()
        {
            if (clickId == null || clickCtrl) return;
            if (Sel.Count == 1 && Sel.Contains(clickId)) return;
            Sel.Clear();
            if (clickId == HeroId || HasItem(clickId)) Sel.Add(clickId);
            InvalidateVisual();
            FirePicked();
        }

        void ApplyBox()
        {
            Point a = ToMap(box0);
            Point b = ToMap(mousePx);
            double l = Math.Min(a.X, b.X), r = Math.Max(a.X, b.X);
            double bot = Math.Min(a.Y, b.Y), top = Math.Max(a.Y, b.Y);
            if (!boxAdd) Sel.Clear();
            if (level.Items != null)
            {
                foreach (var it in level.Items)
                {
                    if (it == null) continue;
                    Rect q = it.Bounds();
                    if (q.X <= r && q.X + q.Width >= l && q.Y <= top && q.Y + q.Height >= bot && it.Id != null)
                        Sel.Add(it.Id);
                }
            }
            if (level.Hero != null && level.Hero.X >= l && level.Hero.X <= r && level.Hero.Y >= bot && level.Hero.Y <= top)
                Sel.Add(HeroId);
        }

        void Lay(Point map)
        {
            if (spots == null) spots = new List<Point>();
            if (brush == null || brush.Count == 0) return;
            Point p = SnapPt(map);
            Rect bb = SetBounds(brush);
            if (spots.Count == 0) { spots.Add(p); return; }
            Point a = spots[spots.Count - 1];
            double dx = p.X - a.X, dy = p.Y - a.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double span = Span(bb.Width, bb.Height, dx, dy);
            if (dist < span * 0.999) return;
            int n = (int)Math.Floor(dist / span + 1e-9);
            if (n > 2000) n = 2000;
            for (int i = 1; i <= n && spots.Count < 2000; i++)
            {
                double t = span * i / dist;
                Point q = SnapPt(new Point(a.X + dx * t, a.Y + dy * t));
                if (Free(q, span)) spots.Add(q);
            }
        }

        bool Free(Point q, double span)
        {
            double need = span * 0.8;
            foreach (var s in spots)
            {
                double dx = q.X - s.X, dy = q.Y - s.Y;
                if (dx * dx + dy * dy < need * need) return false;
            }
            return true;
        }

        static double Span(double w, double h, double dx, double dy)
        {
            if (w < 0.05) w = 0.05;
            if (h < 0.05) h = 0.05;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9) return Math.Max(w, h);
            return Math.Abs(dx) / len * w + Math.Abs(dy) / len * h;
        }

        void CommitBrush()
        {
            if (spots == null || spots.Count == 0 || brush == null || brush.Count == 0) return;
            var made = new List<MapItem>();
            foreach (var s in spots)
            {
                var part = Spawn(brush, s, false);
                made.AddRange(part);
            }
            spots = null;
            AddAndSelect(made, "");
        }

        void SpinBrush(double by)
        {
            if (brush == null || brush.Count == 0) return;
            Point c = SetCenter(brush);
            double rad = by * Math.PI / 180.0;
            double cs = Math.Cos(rad), sn = Math.Sin(rad);
            var next = new List<MapItem>(brush.Count);
            foreach (var it in brush)
            {
                if (it == null) continue;
                double dx = it.X - c.X, dy = it.Y - c.Y;
                double nx = c.X + dx * cs - dy * sn;
                double ny = c.Y + dx * sn + dy * cs;
                double na = MapItem.Turned(it.A + by);
                next.Add(it.With(delegate(MapItem t) { t.X = nx; t.Y = ny; t.A = na; }));
            }
            brush = next;
            InvalidateVisual();
        }

        List<MapItem> Spawn(List<MapItem> set, Point dest, bool doSnap)
        {
            var r = new List<MapItem>();
            if (set == null || set.Count == 0) return r;
            if (doSnap) dest = SnapPt(dest);
            Point c = SetCenter(set);
            double dx = dest.X - c.X, dy = dest.Y - c.Y;
            foreach (var it in set)
            {
                if (it == null) continue;
                r.Add(it.With(delegate(MapItem t)
                {
                    t.Id = MapItem.NewId();
                    t.X = t.X + dx;
                    t.Y = t.Y + dy;
                }));
            }
            return r;
        }

        Point SnapPt(Point p)
        {
            if (!snap) return p;
            double s = GridStep();
            return new Point(Math.Round(p.X / s) * s, Math.Round(p.Y / s) * s);
        }

        double GridStep()
        {
            double s = step;
            if (double.IsNaN(s) || double.IsInfinity(s) || s == 0) s = 0.5;
            s = Math.Abs(s);
            if (s < 1e-4) s = 1e-4;
            return s;
        }

        Point CenterOf(List<Pose> ps)
        {
            if (ps == null || ps.Count == 0) return new Point();
            if (ps.Count == 1) return new Point(ps[0].X, ps[0].Y);
            double l = 0, r = 0, b = 0, t = 0;
            bool any = false;
            foreach (var p in ps)
            {
                double x1, y1, x2, y2;
                if (p.Hero || p.Item == null)
                {
                    x1 = p.X - 0.45; y1 = p.Y - 0.45; x2 = p.X + 0.45; y2 = p.Y + 0.45;
                }
                else
                {
                    Rect q = p.Item.Bounds();
                    x1 = q.X; y1 = q.Y; x2 = q.X + q.Width; y2 = q.Y + q.Height;
                }
                if (!any) { l = x1; r = x2; b = y1; t = y2; any = true; }
                else
                {
                    if (x1 < l) l = x1;
                    if (y1 < b) b = y1;
                    if (x2 > r) r = x2;
                    if (y2 > t) t = y2;
                }
            }
            return new Point((l + r) / 2, (b + t) / 2);
        }

        Point GroupMid(out int n)
        {
            n = 0;
            Point only = new Point();
            bool any = false;
            double l = 0, r = 0, b = 0, t = 0;
            if (Sel.Contains(HeroId) && level.Hero != null)
            {
                n++;
                only = new Point(level.Hero.X, level.Hero.Y);
                l = only.X - 0.45; r = only.X + 0.45; b = only.Y - 0.45; t = only.Y + 0.45;
                any = true;
            }
            if (level.Items != null)
            {
                foreach (var it in level.Items)
                {
                    if (it == null || !Sel.Contains(it.Id)) continue;
                    n++;
                    only = new Point(it.X, it.Y);
                    Rect q = it.Bounds();
                    if (!any) { l = q.X; r = q.X + q.Width; b = q.Y; t = q.Y + q.Height; any = true; }
                    else
                    {
                        if (q.X < l) l = q.X;
                        if (q.Y < b) b = q.Y;
                        if (q.X + q.Width > r) r = q.X + q.Width;
                        if (q.Y + q.Height > t) t = q.Y + q.Height;
                    }
                }
            }
            if (n <= 1) return only;
            return new Point((l + r) / 2, (b + t) / 2);
        }

        Point SetCenter(List<MapItem> set)
        {
            Rect q = SetBounds(set);
            return new Point(q.X + q.Width / 2, q.Y + q.Height / 2);
        }

        Rect SetBounds(List<MapItem> set)
        {
            bool any = false;
            double l = 0, b = 0, r = 0, t = 0;
            if (set != null)
            {
                foreach (var it in set)
                {
                    if (it == null) continue;
                    Rect q = it.Bounds();
                    if (!any) { l = q.X; b = q.Y; r = q.X + q.Width; t = q.Y + q.Height; any = true; }
                    else
                    {
                        if (q.X < l) l = q.X;
                        if (q.Y < b) b = q.Y;
                        if (q.X + q.Width > r) r = q.X + q.Width;
                        if (q.Y + q.Height > t) t = q.Y + q.Height;
                    }
                }
            }
            if (!any) return new Rect(0, 0, 0.5, 0.5);
            return new Rect(l, b, Math.Max(0.05, r - l), Math.Max(0.05, t - b));
        }

        bool Differs(MapLevel a, MapLevel b)
        {
            if (a == null || b == null) return true;
            MapHero ha = a.Hero, hb = b.Hero;
            if (ha == null || hb == null) return ha != hb;
            if (ha.X != hb.X || ha.Y != hb.Y || ha.A != hb.A || ha.Kind != hb.Kind) return true;
            int na = a.Items == null ? 0 : a.Items.Count;
            int nb = b.Items == null ? 0 : b.Items.Count;
            if (na != nb) return true;
            for (int i = 0; i < na; i++)
            {
                MapItem p = a.Items[i], q = b.Items[i];
                if (p == null || q == null) return p != q;
                if (p.Id != q.Id || p.X != q.X || p.Y != q.Y || p.W != q.W || p.H != q.H || p.A != q.A || p.Dx != q.Dx || p.Dy != q.Dy) return true;
            }
            return false;
        }

        bool HasItem(string id)
        {
            if (id == null || level == null || level.Items == null) return false;
            for (int i = 0; i < level.Items.Count; i++)
            {
                MapItem it = level.Items[i];
                if (it != null && it.Id == id) return true;
            }
            return false;
        }

        void Prune()
        {
            if (Sel.Count == 0) return;
            var dead = new List<string>();
            foreach (var id in Sel)
                if (id != HeroId && !HasItem(id)) dead.Add(id);
            foreach (var id in dead) Sel.Remove(id);
        }

        string HitTop(Point map)
        {
            if (level != null && level.Hero != null && HeroHit(map.X, map.Y)) return HeroId;
            if (level == null || level.Items == null) return null;
            double near = 6.0 / zoom;
            for (int i = level.Items.Count - 1; i >= 0; i--)
            {
                MapItem it = level.Items[i];
                if (it != null && it.Hit(map.X, map.Y, near)) return it.Id;
            }
            return null;
        }

        bool HeroHit(double x, double y)
        {
            if (level.Hero == null) return false;
            double dx = x - level.Hero.X, dy = y - level.Hero.Y;
            double n = 0.6 + 6.0 / zoom;
            return dx * dx + dy * dy <= n * n;
        }

        int HitGrip(Point p)
        {
            if (sizePts == null) return -1;
            int best = -1;
            double bd = HitR;
            for (int i = 0; i < sizePts.Length; i++)
            {
                double d = Dist(sizePts[i], p);
                if (d <= bd) { bd = d; best = i; }
            }
            return best;
        }

        bool HitSpin(Point p)
        {
            return spinOn && Dist(spinScr, p) <= HitR;
        }

        MapItem PathHit(Point screen)
        {
            if (level == null || level.Items == null) return null;
            MapItem found = null;
            foreach (var it in level.Items)
            {
                if (it == null || !Sel.Contains(it.Id)) continue;
                if (it.Role != "move" && it.Role != "foe") continue;
                if (it.Dx * it.Dx + it.Dy * it.Dy < 1e-8) continue;
                Point c = ToScreen(it.X, it.Y);
                Point e = ToScreen(it.X + it.Dx, it.Y + it.Dy);
                if (Dist(e, c) > HitR && Dist(e, screen) <= HitR) found = it;
            }
            return found;
        }

        void UpdateChrome()
        {
            sizePts = null;
            framePoly = null;
            frameBox = false;
            spinOn = false;
            heroGlow = false;
            if (level == null) return;
            int itemN = 0;
            MapItem lone = null;
            bool hero = Sel.Contains(HeroId) && level.Hero != null;
            if (level.Items != null)
            {
                foreach (var it in level.Items)
                {
                    if (it != null && Sel.Contains(it.Id)) { itemN++; lone = it; }
                }
            }
            int total = itemN + (hero ? 1 : 0);
            if (total == 0) return;
            if (total == 1 && itemN == 1 && lone != null)
            {
                framePoly = new Point[4];
                framePoly[0] = ToScreenPt(Unit(lone, -0.5, 0.5));
                framePoly[1] = ToScreenPt(Unit(lone, 0.5, 0.5));
                framePoly[2] = ToScreenPt(Unit(lone, 0.5, -0.5));
                framePoly[3] = ToScreenPt(Unit(lone, -0.5, -0.5));
                sizePts = new Point[8];
                for (int i = 0; i < 8; i++) sizePts[i] = ToScreenPt(Unit(lone, GX[i] * 0.5, GY[i] * 0.5));
                spinScr = OutAlong(sizePts[1], Unit(lone, 0, 0.5), Unit(lone, 0, 0.5 + 0.2));
                spinOn = true;
                return;
            }
            if (hero) heroGlow = true;
            if (total == 1 && hero)
            {
                heroScr = ToScreen(level.Hero.X, level.Hero.Y);
                heroRad = Math.Max(12, 0.55 * zoom);
                spinScr = new Point(heroScr.X, heroScr.Y - heroRad - 16);
                spinOn = true;
                return;
            }
            double l = 0, r = 0, b = 0, t = 0;
            bool any = false;
            UnionSel(ref any, ref l, ref b, ref r, ref t);
            if (!any) return;
            Point p0 = ToScreen(l, b);
            Point p1 = ToScreen(r, t);
            double x = Math.Min(p0.X, p1.X), y = Math.Min(p0.Y, p1.Y);
            frameRect = new Rect(x, y, Math.Abs(p1.X - p0.X), Math.Abs(p1.Y - p0.Y));
            frameBox = true;
            Point top = ToScreen((l + r) / 2, t);
            spinScr = new Point(top.X, top.Y - 22);
            spinOn = true;
        }

        void UnionSel(ref bool any, ref double l, ref double b, ref double r, ref double t)
        {
            if (Sel.Contains(HeroId) && level.Hero != null)
            {
                double x1 = level.Hero.X - 0.45, y1 = level.Hero.Y - 0.45, x2 = level.Hero.X + 0.45, y2 = level.Hero.Y + 0.45;
                l = x1; b = y1; r = x2; t = y2; any = true;
            }
            if (level.Items == null) return;
            foreach (var it in level.Items)
            {
                if (it == null || !Sel.Contains(it.Id)) continue;
                Rect q = it.Bounds();
                double x2 = q.X + q.Width, y2 = q.Y + q.Height;
                if (!any) { l = q.X; b = q.Y; r = x2; t = y2; any = true; }
                else
                {
                    if (q.X < l) l = q.X;
                    if (q.Y < b) b = q.Y;
                    if (x2 > r) r = x2;
                    if (y2 > t) t = y2;
                }
            }
        }

        Point OutAlong(Point fromScr, Point nearMap, Point farMap)
        {
            Point far = ToScreenPt(farMap);
            Point near = ToScreenPt(nearMap);
            double dx = far.X - near.X, dy = far.Y - near.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-3) return new Point(fromScr.X, fromScr.Y - 22);
            return new Point(fromScr.X + dx / len * 22, fromScr.Y + dy / len * 22);
        }

        Point Unit(MapItem it, double ux, double uy)
        {
            double x = ux * it.W, y = uy * it.H;
            double rad = it.A * Math.PI / 180.0;
            double c = Math.Cos(rad), s = Math.Sin(rad);
            return new Point(it.X + x * c - y * s, it.Y + x * s + y * c);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (fitPending && ActualWidth > 2 && ActualHeight > 2) Fit();
            if (level == null || ActualWidth < 1 || ActualHeight < 1) return;
            dc.DrawRectangle(Neon.Hall, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Rect lr = LevelRect();
            bool floor = level.View == "top" || level.View == "3d";
            // Тот же вид, что у запущенной игры: NeoLook.table и NeoLook.sky.
            Color tint = ParseColor(floor ? level.Ground : level.Sky);
            Brush ground = floor ? Slope(Mix(Color.FromRgb(14, 105, 112), tint, .45), 0, Mix(Color.FromRgb(6, 48, 56), tint, .45), 1)
                : Slope(Mix(Color.FromRgb(4, 7, 16), tint, .3), 0, Mix(Color.FromRgb(8, 16, 34), tint, .35), .34, Mix(Color.FromRgb(10, 38, 54), tint, .3), .68, Color.FromRgb(8, 26, 36), .681, Color.FromRgb(5, 11, 22), 1);
            if (lr.Width > 0 && lr.Height > 0) dc.DrawRectangle(ground, null, lr);
            if (!floor && lr.Width > 0 && lr.Height > 0) { Color c0 = Color.FromArgb(0, 46, 196, 186); dc.DrawRectangle(Slope(c0, 0, Color.FromArgb(46, 46, 196, 186), .67, c0, 1), null, new Rect(lr.X, lr.Y + lr.Height * .48, lr.Width, lr.Height * .3)); }

            Point va = ToMap(new Point(0, 0));
            Point vb = ToMap(new Point(ActualWidth, ActualHeight));
            double minX = Math.Min(va.X, vb.X) - 1, maxX = Math.Max(va.X, vb.X) + 1;
            double minY = Math.Min(va.Y, vb.Y) - 1, maxY = Math.Max(va.Y, vb.Y) + 1;

            if (grid && lr.Width > 0) DrawGrid(dc, lr, minX, minY, maxX, maxY);
            if (lr.Width > 0 && lr.Height > 0) { dc.DrawRectangle(null, Neon.Glow, lr); dc.DrawRectangle(null, borderPen, lr); }

            if (level.Items != null)
            {
                foreach (var it in level.Items)
                {
                    if (it == null || !See(it, minX, minY, maxX, maxY)) continue;
                    bool path = (it.Role == "move" || it.Role == "foe") && (it.Dx * it.Dx + it.Dy * it.Dy) > 1e-8;
                    if (path)
                    {
                        DrawShape(dc, it, it.Dx, it.Dy, 70, false);
                        dc.DrawLine(pathPen, ToScreen(it.X, it.Y), ToScreen(it.X + it.Dx, it.Y + it.Dy));
                    }
                    DrawShape(dc, it, 0, 0, -1, true);
                }
            }

            UpdateChrome();
            if (level.Items != null)
            {
                foreach (var it in level.Items)
                {
                    if (it == null || !Sel.Contains(it.Id) || !See(it, minX, minY, maxX, maxY)) continue;
                    Point[] pts = it.Points();
                    if (pts == null || pts.Length < 2) continue;
                    StreamGeometry g = GeoMap(pts);
                    dc.DrawGeometry(null, glow1, g);
                    dc.DrawGeometry(null, glow2, g);
                    dc.DrawGeometry(null, glow3, g);
                }
            }

            DrawHero(dc, minX, minY, maxX, maxY);
            DrawChrome(dc);
            DrawBrushGhost(dc);
            if (act == Act.Box)
            {
                double x = Math.Min(box0.X, mousePx.X), y = Math.Min(box0.Y, mousePx.Y);
                dc.DrawRectangle(BrushOf(Color.FromArgb(36, 35, 240, 224)), boxPen, new Rect(x, y, Math.Abs(mousePx.X - box0.X), Math.Abs(mousePx.Y - box0.Y)));
            }
            if (tip != null && (act == Act.Size || act == Act.Spin)) DrawTip(dc, tip, mousePx);
        }

        void DrawGrid(DrawingContext dc, Rect lr, double minX, double minY, double maxX, double maxY)
        {
            double g = GridStep();
            int guard = 0;
            while (g * zoom < 7 && guard < 24) { g *= 2; guard++; }
            double x0 = Math.Max(0, minX), x1 = Math.Min(level.W, maxX);
            double y0 = Math.Max(0, minY), y1 = Math.Min(level.H, maxY);
            if (x1 < x0 || y1 < y0) return;
            dc.PushClip(new RectangleGeometry(lr));
            long i0 = (long)Math.Floor(x0 / g), i1 = (long)Math.Ceiling(x1 / g);
            if (i1 - i0 < 4000)
            {
                for (long i = i0; i <= i1; i++)
                {
                    double x = i * g;
                    Point a = ToScreen(x, 0), b = ToScreen(x, level.H);
                    dc.DrawLine((i % 10) == 0 ? gridMajor : gridMinor, a, b);
                }
            }
            long j0 = (long)Math.Floor(y0 / g), j1 = (long)Math.Ceiling(y1 / g);
            if (j1 - j0 < 4000)
            {
                for (long j = j0; j <= j1; j++)
                {
                    double y = j * g;
                    dc.DrawLine((j % 10) == 0 ? gridMajor : gridMinor, ToScreen(0, y), ToScreen(level.W, y));
                }
            }
            dc.Pop();
            if (i1 - i0 < 4000)
            {
                for (long i = i0; i <= i1; i++)
                {
                    if ((i % 10) != 0) continue;
                    double sx = ToScreen(i * g, 0).X;
                    if (sx < 0 || sx > ActualWidth - 4) continue;
                    DrawSmall(dc, Num(i * g), sx + 2, ActualHeight - 14);
                }
            }
            if (j1 - j0 < 4000)
            {
                for (long j = j0; j <= j1; j++)
                {
                    if ((j % 10) != 0) continue;
                    double sy = ToScreen(0, j * g).Y;
                    if (sy < 0 || sy > ActualHeight - 4) continue;
                    DrawSmall(dc, Num(j * g), 4, sy + 1);
                }
            }
        }

        void DrawShape(DrawingContext dc, MapItem it, double shiftX, double shiftY, int forceA, bool extras)
        {
            Point[] pts = it.Points();
            if (pts == null || pts.Length < 2) return;
            if (shiftX != 0 || shiftY != 0)
            {
                var moved = new Point[pts.Length];
                for (int i = 0; i < pts.Length; i++) moved[i] = new Point(pts[i].X + shiftX, pts[i].Y + shiftY);
                pts = moved;
            }
            Color col = ParseColor(it.C);
            int alpha = 255;
            if (it.Role == "decor") alpha = 120;
            else if (it.Role == "water") alpha = 140;
            if (forceA >= 0) alpha = forceA;
            Color fill = Color.FromArgb((byte)alpha, col.R, col.G, col.B);
            Color edge = Lift(col);
            byte ea = (byte)Math.Max(alpha, 180);
            if (it.Role == "decor") ea = 170;
            if (forceA >= 0) ea = (byte)Math.Min(255, forceA + 40);
            edge.A = ea;
            double thick = 1.25;
            if (extras && it.Role == "coin") { edge = Color.FromRgb(255, 211, 78); edge.A = ea; thick = 2.2; }
            else if (extras && (it.Role == "foe" || it.Role == "hurt")) { edge = Color.FromRgb(255, 78, 96); edge.A = 255; thick = 2; }
            StreamGeometry g = GeoMap(pts);
            if (it.Role == "coin" || it.Role == "goal" || forceA >= 0) dc.DrawGeometry(BrushOf(fill), MakePen(edge, thick, false), g);
            else
            {
                // Как NeoLook.slab: сияние, тёмная середина, светлый край.
                if (it.Role != "decor") for (int i = 3; i > 0; i--) dc.DrawGeometry(null, MakePen(Color.FromArgb(28, col.R, col.G, col.B), Math.Min(14, i * .11 * zoom + 1), false), g);
                Color deep = Color.FromArgb((byte)alpha, (byte)(col.R * .42), (byte)(col.G * .42 + 5), (byte)(col.B * .42 + 7)), up = Mix(deep, col, .35); up.A = deep.A;
                if (edge.R != 255 || edge.G != 78) { edge = Mix(col, Colors.White, .35); edge.A = ea; }
                dc.DrawGeometry(Slope(up, 0, deep, 1), MakePen(edge, Math.Max(thick, Math.Min(3, .05 * zoom)), false), g);
            }
            if (!extras) return;
            double pix = Math.Min(it.W, it.H) * zoom;
            if (pix >= 14)
            {
                if (it.Role == "ice") DrawIce(dc, it);
                else if (it.Role == "water") DrawWave(dc, it);
                else if (it.Role == "jump") DrawArrow(dc, it, 90);
                else if (it.Role == "fall") DrawArrow(dc, it, -90);
                else if (it.Role == "ramp") DrawArrow(dc, it, 28);
                else if (it.Role == "goal") DrawFlag(dc, it);
                else if (it.Role == "foe") DrawFoe(dc, it);
                else if (it.Role == "hurt") DrawHurt(dc, it);
            }
            if (level.View == "3d" && zoom > 25)
            {
                Point c = ToScreen(it.X, it.Y);
                DrawSmall(dc, "↑" + Num(it.T), c.X + 4, c.Y - 16);
            }
        }

        void DrawIce(DrawingContext dc, MapItem it)
        {
            var pts = new Point[10];
            for (int i = 0; i < 10; i++)
            {
                double a = i * Math.PI * 2 / 10;
                pts[i] = Unit(it, Math.Cos(a) * 0.22, 0.16 + Math.Sin(a) * 0.12);
            }
            dc.DrawGeometry(BrushOf(Color.FromArgb(150, 255, 255, 255)), null, GeoMap(pts));
        }

        void DrawWave(DrawingContext dc, MapItem it)
        {
            var pts = new Point[9];
            for (int i = 0; i < 9; i++)
            {
                double t = -0.42 + 0.84 * i / 8.0;
                pts[i] = Unit(it, t, 0.22 + Math.Sin(i * 1.15) * 0.06);
            }
            dc.DrawGeometry(null, MakePen(Color.FromArgb(220, 220, 245, 255), 1.4, false), GeoOpen(pts));
        }

        void DrawArrow(DrawingContext dc, MapItem it, double deg)
        {
            double a = deg * Math.PI / 180.0;
            double cs = Math.Cos(a), sn = Math.Sin(a);
            Point tail = Unit(it, -0.22 * cs, -0.22 * sn);
            Point head = Unit(it, 0.24 * cs, 0.24 * sn);
            Pen pen = MakePen(Color.FromArgb(230, 255, 255, 255), 1.6, false);
            dc.DrawLine(pen, ToScreenPt(tail), ToScreenPt(head));
            Point l = Unit(it, 0.24 * cs - 0.12 * sn - 0.10 * cs, 0.24 * sn + 0.12 * cs - 0.10 * sn);
            Point r = Unit(it, 0.24 * cs + 0.12 * sn - 0.10 * cs, 0.24 * sn - 0.12 * cs - 0.10 * sn);
            dc.DrawLine(pen, ToScreenPt(head), ToScreenPt(l));
            dc.DrawLine(pen, ToScreenPt(head), ToScreenPt(r));
        }

        void DrawFlag(DrawingContext dc, MapItem it)
        {
            Pen pole = MakePen(Color.FromArgb(230, 255, 255, 255), 1.5, false);
            dc.DrawLine(pole, ToScreenPt(Unit(it, -0.02, -0.38)), ToScreenPt(Unit(it, -0.02, 0.38)));
            var flag = new Point[3];
            flag[0] = Unit(it, -0.02, 0.38);
            flag[1] = Unit(it, 0.30, 0.22);
            flag[2] = Unit(it, -0.02, 0.08);
            dc.DrawGeometry(BrushOf(Color.FromRgb(255, 214, 74)), null, GeoMap(flag));
        }

        void DrawFoe(DrawingContext dc, MapItem it)
        {
            Point c = ToScreen(it.X, it.Y);
            double u = Math.Max(4, Math.Min(it.W, it.H) * zoom * 0.16);
            Brush eye = whiteBrush;
            dc.DrawEllipse(eye, null, new Point(c.X - u, c.Y - u * 0.2), u * 0.45, u * 0.55);
            dc.DrawEllipse(eye, null, new Point(c.X + u, c.Y - u * 0.2), u * 0.45, u * 0.55);
            dc.DrawEllipse(BrushOf(Color.FromRgb(40, 10, 20)), null, new Point(c.X - u, c.Y - u * 0.1), u * 0.18, u * 0.22);
            dc.DrawEllipse(BrushOf(Color.FromRgb(40, 10, 20)), null, new Point(c.X + u, c.Y - u * 0.1), u * 0.18, u * 0.22);
        }

        void DrawHurt(DrawingContext dc, MapItem it)
        {
            Pen pen = MakePen(Color.FromArgb(240, 255, 230, 80), 1.5, false);
            Point a = ToScreenPt(Unit(it, 0, 0.22));
            Point b = ToScreenPt(Unit(it, -0.08, 0.02));
            Point c = ToScreenPt(Unit(it, 0.06, 0.02));
            Point d = ToScreenPt(Unit(it, -0.02, -0.22));
            dc.DrawLine(pen, a, b);
            dc.DrawLine(pen, b, c);
            dc.DrawLine(pen, c, d);
        }

        void DrawHero(DrawingContext dc, double minX, double minY, double maxX, double maxY)
        {
            MapHero h = level.Hero;
            if (h == null) return;
            if (h.X < minX - 2 || h.X > maxX + 2 || h.Y < minY - 2 || h.Y > maxY + 2) return;
            Point c = ToScreen(h.X, h.Y);
            double u = Math.Max(10, 0.92 * zoom);
            dc.DrawEllipse(BrushOf(Color.FromArgb(70, 0, 0, 0)), null, new Point(c.X, c.Y + u * 0.46), u * 0.34, u * 0.09);
            string k = h.Kind;
            if (k == "man") DrawMan(dc, c, u);
            else if (k == "owl") DrawOwl(dc, c, u);
            else if (k == "car") DrawCar(dc, c, u, h.A);
            else DrawBallHero(dc, c, u * 0.42);
            if (level.View == "top" || level.View == "3d")
            {
                double rad = h.A * Math.PI / 180.0;
                double len = Math.Max(14, u * 0.85);
                Point tipPt = new Point(c.X + Math.Cos(rad) * len, c.Y - Math.Sin(rad) * len);
                Pen pen = MakePen(Color.FromRgb(255, 255, 255), 1.7, false);
                dc.DrawLine(pen, c, tipPt);
                double hx = Math.Cos(rad), hy = -Math.Sin(rad);
                double px = -hy, py = hx;
                dc.DrawLine(pen, tipPt, new Point(tipPt.X - hx * 7 + px * 4, tipPt.Y - hy * 7 + py * 4));
                dc.DrawLine(pen, tipPt, new Point(tipPt.X - hx * 7 - px * 4, tipPt.Y - hy * 7 - py * 4));
            }
            DrawLabel(dc, "Игрок", c.X, c.Y + u * 0.5, 12, whiteBrush, true);
            heroScr = c;
            heroRad = u * 0.5;
        }

        void DrawBallHero(DrawingContext dc, Point c, double r)
        {
            dc.DrawEllipse(BrushOf(Color.FromRgb(255, 77, 154)), MakePen(Color.FromRgb(255, 170, 210), 1.4, false), c, r, r);
            dc.DrawEllipse(BrushOf(Color.FromArgb(200, 255, 255, 255)), null, new Point(c.X - r * 0.32, c.Y - r * 0.34), r * 0.28, r * 0.2);
        }

        void DrawMan(DrawingContext dc, Point c, double u)
        {
            Pen limb = MakePen(Color.FromRgb(90, 230, 255), Math.Max(1.6, u * 0.07), false);
            Brush skin = BrushOf(Color.FromRgb(255, 214, 180));
            dc.DrawEllipse(skin, MakePen(Color.FromRgb(255, 236, 220), 1, false), new Point(c.X, c.Y - u * 0.26), u * 0.16, u * 0.16);
            dc.DrawLine(limb, new Point(c.X, c.Y - u * 0.1), new Point(c.X, c.Y + u * 0.16));
            dc.DrawLine(limb, new Point(c.X - u * 0.2, c.Y), new Point(c.X + u * 0.2, c.Y));
            dc.DrawLine(limb, new Point(c.X, c.Y + u * 0.16), new Point(c.X - u * 0.16, c.Y + u * 0.42));
            dc.DrawLine(limb, new Point(c.X, c.Y + u * 0.16), new Point(c.X + u * 0.16, c.Y + u * 0.42));
        }

        void DrawOwl(DrawingContext dc, Point c, double u)
        {
            Brush body = BrushOf(Color.FromRgb(196, 160, 255));
            Pen edge = MakePen(Color.FromRgb(230, 210, 255), 1.3, false);
            dc.DrawEllipse(body, edge, new Point(c.X, c.Y + u * 0.02), u * 0.28, u * 0.34);
            // ушки
            Pen ear = MakePen(Color.FromRgb(196, 160, 255), Math.Max(2, u * 0.08), false);
            dc.DrawLine(ear, new Point(c.X - u * 0.16, c.Y - u * 0.22), new Point(c.X - u * 0.28, c.Y - u * 0.48));
            dc.DrawLine(ear, new Point(c.X + u * 0.16, c.Y - u * 0.22), new Point(c.X + u * 0.28, c.Y - u * 0.48));
            dc.DrawEllipse(whiteBrush, null, new Point(c.X - u * 0.11, c.Y - u * 0.04), u * 0.11, u * 0.13);
            dc.DrawEllipse(whiteBrush, null, new Point(c.X + u * 0.11, c.Y - u * 0.04), u * 0.11, u * 0.13);
            Brush pupil = BrushOf(Color.FromRgb(28, 16, 48));
            dc.DrawEllipse(pupil, null, new Point(c.X - u * 0.11, c.Y - u * 0.03), u * 0.045, u * 0.055);
            dc.DrawEllipse(pupil, null, new Point(c.X + u * 0.11, c.Y - u * 0.03), u * 0.045, u * 0.055);
            var beak = new Point[3];
            beak[0] = new Point(c.X, c.Y + u * 0.02);
            beak[1] = new Point(c.X - u * 0.06, c.Y + u * 0.1);
            beak[2] = new Point(c.X + u * 0.06, c.Y + u * 0.1);
            dc.DrawGeometry(BrushOf(Color.FromRgb(255, 176, 64)), null, GeoScreen(beak));
        }

        void DrawCar(DrawingContext dc, Point c, double u, double angle)
        {
            dc.PushTransform(new RotateTransform(-angle, c.X, c.Y));
            double w = u * 1.35, h = u * 0.62;
            dc.DrawRoundedRectangle(BrushOf(Color.FromRgb(80, 170, 255)), MakePen(Color.FromRgb(170, 220, 255), 1.3, false), new Rect(c.X - w / 2, c.Y - h / 2, w, h), 4, 4);
            dc.DrawRectangle(BrushOf(Color.FromArgb(180, 220, 245, 255)), null, new Rect(c.X - w * 0.02, c.Y - h * 0.32, w * 0.38, h * 0.55));
            Brush wheel = BrushOf(Color.FromRgb(20, 24, 32));
            double wr = Math.Max(2.5, u * 0.12);
            dc.DrawEllipse(wheel, null, new Point(c.X - w * 0.28, c.Y + h * 0.38), wr, wr);
            dc.DrawEllipse(wheel, null, new Point(c.X + w * 0.28, c.Y + h * 0.38), wr, wr);
            dc.Pop();
        }

        void DrawChrome(DrawingContext dc)
        {
            if (framePoly != null && framePoly.Length == 4)
            {
                for (int i = 0; i < 4; i++) dc.DrawLine(thinSel, framePoly[i], framePoly[(i + 1) % 4]);
            }
            else if (frameBox)
            {
                dc.DrawRectangle(null, thinSel, frameRect);
            }
            if (heroGlow && level.Hero != null)
            {
                Point c = ToScreen(level.Hero.X, level.Hero.Y);
                double rad = Math.Max(12, 0.55 * zoom);
                dc.DrawEllipse(null, glow1, c, rad + 3, rad + 3);
                dc.DrawEllipse(null, glow2, c, rad + 1, rad + 1);
                dc.DrawEllipse(null, glow3, c, rad, rad);
            }
            if (sizePts != null)
            {
                for (int i = 0; i < sizePts.Length; i++)
                {
                    Point p = sizePts[i];
                    dc.DrawRectangle(selBrush, handleEdge, new Rect(p.X - Handle / 2, p.Y - Handle / 2, Handle, Handle));
                }
            }
            if (spinOn)
            {
                Point from = spinScr;
                if (sizePts != null) from = sizePts[1];
                else if (frameBox) from = new Point(frameRect.X + frameRect.Width / 2, frameRect.Y);
                else if (heroGlow && level.Hero != null)
                {
                    Point c = ToScreen(level.Hero.X, level.Hero.Y);
                    from = new Point(c.X, c.Y - Math.Max(12, 0.55 * zoom));
                }
                dc.DrawLine(thinSel, from, spinScr);
                dc.DrawEllipse(selBrush, handleEdge, spinScr, Handle / 2, Handle / 2);
            }
            if (level.Items != null)
            {
                foreach (var it in level.Items)
                {
                    if (it == null || !Sel.Contains(it.Id)) continue;
                    if (it.Role != "move" && it.Role != "foe") continue;
                    if (it.Dx * it.Dx + it.Dy * it.Dy < 1e-8) continue;
                    Point c = ToScreen(it.X, it.Y);
                    Point e = ToScreen(it.X + it.Dx, it.Y + it.Dy);
                    if (Dist(e, c) <= HitR) continue;
                    DrawDiamond(dc, e);
                }
            }
        }

        void DrawDiamond(DrawingContext dc, Point p)
        {
            double s = Handle / 2;
            var pts = new Point[4];
            pts[0] = new Point(p.X, p.Y - s);
            pts[1] = new Point(p.X + s, p.Y);
            pts[2] = new Point(p.X, p.Y + s);
            pts[3] = new Point(p.X - s, p.Y);
            dc.DrawGeometry(selBrush, handleEdge, GeoScreen(pts));
        }

        void DrawBrushGhost(DrawingContext dc)
        {
            if (brush == null || brush.Count == 0 || !hoverOk) return;
            if (act == Act.Brush && spots != null)
            {
                foreach (var s in spots) PaintSet(dc, s, 175);
            }
            if (act != Act.Brush)
                PaintSet(dc, SnapPt(ToMap(mousePx)), 120);
        }

        void PaintSet(DrawingContext dc, Point dest, int alpha)
        {
            Point c = SetCenter(brush);
            double dx = dest.X - c.X, dy = dest.Y - c.Y;
            foreach (var it in brush)
            {
                if (it == null) continue;
                MapItem ghost = it.With(delegate(MapItem t) { t.X = t.X + dx; t.Y = t.Y + dy; });
                DrawShape(dc, ghost, 0, 0, alpha, false);
            }
        }

        void DrawTip(DrawingContext dc, string text, Point at)
        {
            double size = 13;
            FormattedText ft = Text(text, size, whiteBrush);
            double x = at.X + 14, y = at.Y + 16;
            if (x + ft.Width > ActualWidth - 4) x = at.X - ft.Width - 12;
            if (y + ft.Height > ActualHeight - 4) y = at.Y - ft.Height - 12;
            dc.DrawRoundedRectangle(tipBg, null, new Rect(x - 5, y - 2, ft.Width + 10, ft.Height + 4), 4, 4);
            dc.DrawText(ft, new Point(x, y));
        }

        void DrawSmall(DrawingContext dc, string text, double x, double y)
        {
            FormattedText shade = Text(text, 10, shadeBrush);
            FormattedText ft = Text(text, 10, labelBrush);
            dc.DrawText(shade, new Point(x + 1, y + 1));
            dc.DrawText(ft, new Point(x, y));
        }

        void DrawLabel(DrawingContext dc, string text, double cx, double top, double size, Brush color, bool center)
        {
            FormattedText ft = Text(text, size, color);
            double x = center ? cx - ft.Width / 2 : cx;
            FormattedText shade = Text(text, size, shadeBrush);
            dc.DrawText(shade, new Point(x + 1, top + 1));
            dc.DrawText(ft, new Point(x, top));
        }

        FormattedText Text(string text, double size, Brush color)
        {
            return new FormattedText(text, ru, FlowDirection.LeftToRight, font, size, color, 1.0);
        }

        Rect LevelRect()
        {
            Point a = ToScreen(0, 0);
            Point b = ToScreen(level.W, level.H);
            double x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
            return new Rect(x, y, Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        }

        bool See(MapItem it, double minX, double minY, double maxX, double maxY)
        {
            Rect r;
            try { r = it.Bounds(); }
            catch (Exception) { return false; }
            double x1 = r.X, y1 = r.Y, x2 = r.X + r.Width, y2 = r.Y + r.Height;
            if (it.Role == "move" || it.Role == "foe")
            {
                double ex1 = x1 + it.Dx, ey1 = y1 + it.Dy, ex2 = x2 + it.Dx, ey2 = y2 + it.Dy;
                if (ex1 < x1) x1 = ex1;
                if (ey1 < y1) y1 = ey1;
                if (ex2 > x2) x2 = ex2;
                if (ey2 > y2) y2 = ey2;
            }
            return x2 >= minX && x1 <= maxX && y2 >= minY && y1 <= maxY;
        }

        StreamGeometry GeoMap(Point[] mapPts)
        {
            var scr = new Point[mapPts.Length];
            for (int i = 0; i < mapPts.Length; i++) scr[i] = ToScreen(mapPts[i].X, mapPts[i].Y);
            return GeoScreen(scr);
        }

        StreamGeometry GeoOpen(Point[] mapPts)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(ToScreen(mapPts[0].X, mapPts[0].Y), false, false);
                for (int i = 1; i < mapPts.Length; i++)
                    ctx.LineTo(ToScreen(mapPts[i].X, mapPts[i].Y), true, false);
            }
            g.Freeze();
            return g;
        }

        StreamGeometry GeoScreen(Point[] pts)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(pts[0], true, true);
                for (int i = 1; i < pts.Length; i++) ctx.LineTo(pts[i], true, false);
            }
            g.Freeze();
            return g;
        }

        Point ToScreenPt(Point map) { return ToScreen(map.X, map.Y); }

        void UpdateCursor()
        {
            if (act == Act.Pan || spaceDown) Cursor = Cursors.Hand;
            else if (brush != null && brush.Count > 0 && act == Act.None) Cursor = Cursors.Cross;
            else if (act == Act.Size || act == Act.Move) Cursor = Cursors.SizeAll;
            else Cursor = Cursors.Arrow;
        }

        // Набор несут с полки: показать его там, где сейчас мышь.
        public void Hover(Point p) { mousePx = p; hoverOk = p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight; InvalidateVisual(); }

        void Take(MouseEventArgs e)
        {
            mousePx = e.GetPosition(this);
            hoverOk = true;
        }

        static double Dist(Point a, Point b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        static double Norm(double d)
        {
            while (d > 180) d -= 360;
            while (d < -180) d += 360;
            return d;
        }

        string Num(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            v = Math.Round(v, 2);
            if (Math.Abs(v - Math.Round(v)) < 1e-6) return Math.Round(v).ToString("0", ru);
            return v.ToString("0.##", ru);
        }

        Color ParseColor(string s)
        {
            Color c;
            if (s != null && colorBy.TryGetValue(s, out c)) return c;
            c = Color.FromRgb(28, 143, 176);
            if (s != null && s.Length == 7 && s[0] == '#')
            {
                byte r, g, b;
                if (byte.TryParse(s.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
                    && byte.TryParse(s.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
                    && byte.TryParse(s.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                    c = Color.FromRgb(r, g, b);
            }
            if (s != null) colorBy[s] = c;
            return c;
        }

        static Color Mix(Color a, Color b, double k) { return Color.FromArgb(a.A, (byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k)); }
        // Переход сверху вниз: цвет, место, цвет, место…
        static readonly Dictionary<string, Brush> slopes = new Dictionary<string, Brush>();
        static Brush Slope(params object[] v)
        {
            string key = string.Join("|", v); Brush had; if (slopes.TryGetValue(key, out had)) return had; if (slopes.Count > 400) slopes.Clear();
            var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; for (int i = 0; i < v.Length; i += 2) b.GradientStops.Add(new GradientStop((Color)v[i], Convert.ToDouble(v[i + 1]))); b.Freeze(); slopes[key] = b; return b;
        }
        static Color Lift(Color c)
        {
            return Color.FromRgb((byte)Math.Min(255, c.R + 48), (byte)Math.Min(255, c.G + 48), (byte)Math.Min(255, c.B + 48));
        }

        void ReadyPaint()
        {
            outsideBrush = BrushOf(Color.FromRgb(6, 11, 20));
            selBrush = BrushOf(Color.FromRgb(35, 240, 224));
            tipBg = BrushOf(Color.FromArgb(220, 8, 16, 28));
            whiteBrush = BrushOf(Color.FromRgb(255, 255, 255));
            shadeBrush = BrushOf(Color.FromArgb(180, 0, 0, 0));
            labelBrush = BrushOf(Color.FromRgb(214, 230, 242));
            Color sel = Color.FromRgb(35, 240, 224);
            glow1 = MakePen(Color.FromArgb(48, 35, 240, 224), 8, false);
            glow2 = MakePen(Color.FromArgb(120, 35, 240, 224), 3.5, false);
            glow3 = MakePen(sel, 1.4, false);
            thinSel = glow3;
            handleEdge = MakePen(Color.FromRgb(6, 20, 28), 1, false);
            pathPen = MakePen(Color.FromArgb(210, 170, 220, 255), 1.3, true);
            gridMinor = MakePen(Color.FromArgb(62, 36, 190, 180), 1, false);
            gridMajor = MakePen(Color.FromArgb(125, 90, 255, 220), 1.35, false);
            borderPen = MakePen(Color.FromRgb(248, 252, 255), 2, false);
            boxPen = MakePen(sel, 1, true);
        }

        SolidColorBrush BrushOf(Color c)
        {
            int k = (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
            SolidColorBrush b;
            if (!brushBy.TryGetValue(k, out b))
            {
                b = new SolidColorBrush(c);
                b.Freeze();
                brushBy[k] = b;
            }
            return b;
        }

        Pen MakePen(Color c, double thick, bool dash)
        {
            int q = (int)Math.Round(thick * 100);
            if (q < 1) q = 1;
            if (q > 20000) q = 20000;
            uint uk = ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
            long key = ((long)uk << 16) | (uint)q;
            if (dash) key |= 1L << 48;
            Pen p;
            if (penBy.TryGetValue(key, out p)) return p;
            p = new Pen(BrushOf(c), thick);
            p.StartLineCap = PenLineCap.Round;
            p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            if (dash)
            {
                var dashes = new DoubleCollection();
                dashes.Add(3);
                dashes.Add(2);
                p.DashStyle = new DashStyle(dashes, 0);
            }
            if (p.CanFreeze) p.Freeze();
            penBy[key] = p;
            return p;
        }

        void FireChanged() { Action h = Changed; if (h != null) h(); }
        void FirePicked() { Action h = Picked; if (h != null) h(); }
        void FireBrushOff() { Action h = BrushOff; if (h != null) h(); }
    }
}
