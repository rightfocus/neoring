using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NeoRing
{
    // Phone — телефон на связи; Flash — вспышка удара 0..1; Hint — 0 нет, ближе к 1 момент удара.
    class TennisScene
    {
        public P3 Ball;
        public bool BallShown;
        public List<P3> Trail;
        public Bat Me, Foe;
        public int Mine, Yours;
        public bool MyServe;
        public string Say;
        public double Hint;
        public bool Phone;
        public double Flash;
    }

    class TennisView : FrameworkElement
    {
        const int KShadow = 1;
        const int KTrail = 2;
        const int KFoe = 3;
        const int KMe = 4;
        const int KBall = 5;
        const int KHint = 6;
        const int KFlash = 7;
        const int KNet = 8;

        TennisScene _scene;
        Cam _cam;
        List<Spr> _spr;
        int _n;
        SprCmp _cmp;
        DrawingGroup _world;
        double _worldW, _worldH;

        Typeface _fontMain;
        Pen _lineWhite, _lineGlow, _edgeDark;
        Pen _netPen, _rimPink, _rimDark, _woodPen, _gripPen, _hintPen, _owlPen;
        Pen[] _trail;
        Brush _haze, _apron, _apronNear, _leg, _legDark;
        Brush _post, _postSide, _tape;
        Brush _rubber, _rubberBack, _wood;
        Brush _ball, _ballGlow, _ballHi, _shadowBr, _flashBr;
        Brush _owlBody, _owlBelly, _owlWing, _eyeW, _pupil, _catch, _beak, _blush;
        Brush _scoreBr, _scoreDim, _sayBr, _sayGlow, _dotBr;

        public TennisView()
        {
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            _cam = new Cam();
            _cmp = new SprCmp();
            _spr = new List<Spr>(80);
            for (int i = 0; i < 80; i++) _spr.Add(new Spr());
            _fontMain = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            InitResources();
        }

        public void Show(TennisScene s)
        {
            _scene = s;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 2 || h < 2) return;
            _cam.Setup(w, h);
            EnsureWorld(w, h);
            dc.DrawDrawing(_world);
            _n = 0;
            BuildSprites();
            if (_n > 1) _spr.Sort(0, _n, _cmp);
            for (int i = 0; i < _n; i++) DrawSprite(dc, _spr[i]);
            if (_scene != null) DrawHud(dc, w, h);
        }

        void InitResources()
        {
            _apron = Solid(255, 6, 28, 34);
            _apronNear = Solid(255, 10, 52, 60);
            _haze = Solid(46, 8, 14, 24);
            _leg = Solid(255, 44, 62, 74);
            _legDark = Solid(255, 28, 40, 50);
            _lineWhite = MakePen(Color.FromRgb(248, 252, 255), 2.1);
            _lineGlow = MakePen(Color.FromArgb(150, 70, 255, 220), 7);
            _edgeDark = MakePen(Color.FromRgb(3, 14, 18), 1.4);
            _netPen = MakePen(Color.FromArgb(78, 226, 248, 248), 1);
            _post = Solid(255, 232, 238, 242);
            _postSide = Solid(255, 168, 180, 190);
            _tape = Solid(230, 255, 255, 255);
            _rubber = Rad(Color.FromRgb(255, 170, 214), Color.FromRgb(255, 61, 168), Color.FromRgb(176, 18, 96), 0.32, 0.30);
            _rubberBack = Rad(Color.FromRgb(70, 52, 60), Color.FromRgb(28, 18, 26), Color.FromRgb(12, 8, 12), 0.35, 0.32);
            _rimPink = MakePen(Color.FromRgb(255, 236, 246), 1.7);
            _rimDark = MakePen(Color.FromRgb(180, 160, 170), 1.7);
            _wood = Solid(255, 214, 158, 86);
            _woodPen = MakePen(Color.FromRgb(120, 78, 40), 1);
            _gripPen = MakePen(Color.FromRgb(90, 54, 28), 1);
            _ball = Rad(Color.FromRgb(255, 255, 255), Color.FromRgb(230, 236, 242), Color.FromRgb(176, 186, 196), 0.30, 0.28);
            _ballGlow = Rad(Color.FromArgb(80, 255, 255, 255), Color.FromArgb(28, 170, 240, 255), Color.FromArgb(0, 170, 240, 255), 0.5, 0.5);
            _ballHi = Solid(230, 255, 255, 255);
            _shadowBr = Rad(Color.FromArgb(150, 0, 0, 0), Color.FromArgb(60, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0.5, 0.5);
            _flashBr = Rad(Color.FromArgb(230, 255, 255, 255), Color.FromArgb(110, 255, 70, 160), Color.FromArgb(0, 255, 61, 168), 0.5, 0.5);
            _hintPen = MakePen(Color.FromRgb(255, 210, 236), 2);
            _owlBody = Solid(255, 58, 72, 96);
            _owlBelly = Solid(255, 246, 232, 208);
            _owlWing = Solid(255, 86, 104, 128);
            _owlPen = MakePen(Color.FromRgb(28, 36, 52), 1.2);
            _eyeW = Solid(255, 248, 252, 255);
            _pupil = Solid(255, 22, 16, 12);
            _catch = Solid(255, 255, 255, 255);
            _beak = Solid(255, 240, 164, 72);
            _blush = Solid(90, 255, 120, 180);
            _scoreBr = Solid(255, 246, 250, 255);
            _scoreDim = Solid(160, 0, 0, 0);
            _sayBr = Solid(255, 255, 255, 255);
            _sayGlow = Solid(150, 130, 255, 240);
            _dotBr = Solid(255, 255, 61, 168);
            _trail = new Pen[8];
            for (int i = 0; i < 8; i++)
            {
                byte a = (byte)(28 + i * 28);
                _trail[i] = MakePen(Color.FromArgb(a, 255, 61, 168), 1.15 + i * 0.28);
            }
        }

        static SolidColorBrush Solid(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        static Pen MakePen(Color c, double w)
        {
            SolidColorBrush br = new SolidColorBrush(c);
            br.Freeze();
            Pen p = new Pen(br, w);
            p.StartLineCap = PenLineCap.Round;
            p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            p.Freeze();
            return p;
        }

        static RadialGradientBrush Rad(Color c0, Color c1, Color c2, double ox, double oy)
        {
            RadialGradientBrush b = new RadialGradientBrush();
            b.GradientOrigin = new Point(ox, oy);
            b.Center = new Point(0.5, 0.5);
            b.GradientStops.Add(new GradientStop(c0, 0));
            b.GradientStops.Add(new GradientStop(c1, 0.55));
            b.GradientStops.Add(new GradientStop(c2, 1));
            b.Freeze();
            return b;
        }

        void EnsureWorld(double w, double h)
        {
            if (_world != null && _worldW == w && _worldH == h) return;
            _worldW = w;
            _worldH = h;
            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                dc.DrawRectangle(Solid(1, 0, 0, 0), null, new Rect(0, 0, w, h)); // глазу не видно, но щелчок рядом со столом остаётся в игре
                DrawLegs(dc);
                DrawApron(dc);
                DrawTop(dc);
            }
            dg.Freeze();
            _world = dg;
        }

        void DrawLegs(DrawingContext dc)
        {
            double ix = Table.Wide * 0.5 - 0.24;
            double iz = Table.Long * 0.5 - 0.32;
            double[] xs = new double[4];
            double[] zs = new double[4];
            double[] ds = new double[4];
            int n = 0;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    xs[n] = ix * sx;
                    zs[n] = iz * sz;
                    ds[n] = _cam.Depth(new P3(xs[n], 0, zs[n]));
                    n++;
                }
            }
            for (int a = 0; a < 3; a++)
            {
                for (int b = a + 1; b < 4; b++)
                {
                    if (ds[b] > ds[a])
                    {
                        double t = ds[a]; ds[a] = ds[b]; ds[b] = t;
                        t = xs[a]; xs[a] = xs[b]; xs[b] = t;
                        t = zs[a]; zs[a] = zs[b]; zs[b] = t;
                    }
                }
            }
            double top = Table.High - 0.03;
            for (int i = 0; i < 4; i++)
                DrawUpright(dc, xs[i], zs[i], 0.032, 0.032, 0, top, _leg, _legDark);
        }

        void DrawUpright(DrawingContext dc, double x, double z, double hx, double hz, double y0, double y1, Brush light, Brush dark)
        {
            Face4(dc,
                new P3(x - hx, y0, z + hz), new P3(x + hx, y0, z + hz),
                new P3(x + hx, y1, z + hz), new P3(x - hx, y1, z + hz), light);
            Face4(dc,
                new P3(x + hx, y0, z - hz), new P3(x - hx, y0, z - hz),
                new P3(x - hx, y1, z - hz), new P3(x + hx, y1, z - hz), dark);
            Face4(dc,
                new P3(x + hx, y0, z + hz), new P3(x + hx, y0, z - hz),
                new P3(x + hx, y1, z - hz), new P3(x + hx, y1, z + hz), dark);
            Face4(dc,
                new P3(x - hx, y0, z - hz), new P3(x - hx, y0, z + hz),
                new P3(x - hx, y1, z + hz), new P3(x - hx, y1, z - hz), dark);
        }

        void DrawApron(DrawingContext dc)
        {
            double hw = Table.Wide * 0.5;
            double hl = Table.Long * 0.5;
            double y1 = Table.High;
            double y0 = Table.High - 0.03;
            // Ближний борт к игроку, затем бока и дальний — по нормали наружу.
            Face4(dc,
                new P3(-hw, y0, hl), new P3(hw, y0, hl),
                new P3(hw, y1, hl), new P3(-hw, y1, hl), _apronNear);
            Face4(dc,
                new P3(hw, y0, -hl), new P3(-hw, y0, -hl),
                new P3(-hw, y1, -hl), new P3(hw, y1, -hl), _apron);
            Face4(dc,
                new P3(-hw, y0, -hl), new P3(-hw, y0, hl),
                new P3(-hw, y1, hl), new P3(-hw, y1, -hl), _apron);
            Face4(dc,
                new P3(hw, y0, hl), new P3(hw, y0, -hl),
                new P3(hw, y1, -hl), new P3(hw, y1, hl), _apron);
            AddEdge(dc, new P3(-hw, y0, hl), new P3(hw, y0, hl));
            AddEdge(dc, new P3(-hw, y0, hl), new P3(-hw, y1, hl));
            AddEdge(dc, new P3(hw, y0, hl), new P3(hw, y1, hl));
        }

        void AddEdge(DrawingContext dc, P3 a, P3 b)
        {
            Point pa, pb;
            if (!ProjectSeg(a, b, out pa, out pb)) return;
            dc.DrawLine(_edgeDark, pa, pb);
        }

        void DrawTop(DrawingContext dc)
        {
            double hw = Table.Wide * 0.5;
            double hl = Table.Long * 0.5;
            double y = Table.High;
            P3 c0 = new P3(-hw, y, -hl);
            P3 c1 = new P3(hw, y, -hl);
            P3 c2 = new P3(hw, y, hl);
            P3 c3 = new P3(-hw, y, hl);
            Point farP, nearP;
            double ppm, dep;
            Brush fill = _apron;
            if (_cam.Project(new P3(0, y, -hl), out farP, out ppm, out dep) &&
                _cam.Project(new P3(0, y, hl), out nearP, out ppm, out dep))
            {
                LinearGradientBrush g = new LinearGradientBrush();
                g.MappingMode = BrushMappingMode.Absolute;
                g.StartPoint = farP;
                g.EndPoint = nearP;
                g.GradientStops.Add(new GradientStop(Color.FromRgb(6, 40, 48), 0));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(9, 72, 82), 0.5));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(14, 104, 112), 1));
                g.Freeze();
                fill = g;
            }
            DrawQuad(dc, c0, c1, c2, c3, fill, null);
            double ly = y + 0.005;
            P3 l0 = new P3(-hw, ly, -hl);
            P3 l1 = new P3(hw, ly, -hl);
            P3 l2 = new P3(hw, ly, hl);
            P3 l3 = new P3(-hw, ly, hl);
            StrokeLoop(dc, _lineGlow, l0, l1, l2, l3);
            StrokeLoop(dc, _lineWhite, l0, l1, l2, l3);
            StrokeOpen(dc, _lineWhite, new P3(0, ly, -hl + 0.03), new P3(0, ly, -0.02));
            StrokeOpen(dc, _lineWhite, new P3(0, ly, 0.02), new P3(0, ly, hl - 0.03));
        }

        void BuildSprites()
        {
            if (_scene == null) return;
            TennisScene sc = _scene;
            if (sc.Trail != null && sc.Trail.Count >= 2)
            {
                int count = sc.Trail.Count;
                int begin = count - 36;
                if (begin < 0) begin = 0;
                int usable = count - begin;
                for (int i = begin; i < count - 1; i++)
                {
                    P3 a = sc.Trail[i];
                    P3 b = sc.Trail[i + 1];
                    if (Bad(a) || Bad(b)) continue;
                    P3 dlt = b - a;
                    if (dlt.Length > 0.75) continue;
                    double d0 = _cam.Depth(a);
                    double d1 = _cam.Depth(b);
                    if (d0 < 0.05 && d1 < 0.05) continue;
                    // Trail от старого к новому: последний отрезок самый яркий.
                    double t = (double)(i - begin + 1) / (double)(usable - 1);
                    if (t > 1) t = 1;
                    int bucket = (int)(t * 7.0);
                    if (bucket < 0) bucket = 0;
                    if (bucket > 7) bucket = 7;
                    Spr s = NewSpr();
                    s.Kind = KTrail;
                    s.Bucket = bucket;
                    s.A = a;
                    s.B = b;
                    s.Depth = (d0 + d1) * 0.5;
                }
            }
            if (sc.BallShown && !Bad(sc.Ball))
            {
                Point bp;
                double ppm, bd;
                if (_cam.Project(sc.Ball, out bp, out ppm, out bd))
                {
                    AddKind(KBall, bd);
                    if (sc.Hint > 0.001) AddKind(KHint, bd);
                    if (sc.Flash > 0.01) AddKind(KFlash, bd);
                }
                AddShadow(sc.Ball);
            }
            if (sc.Foe != null && !Bad(sc.Foe.At))
            {
                double d = _cam.Depth(sc.Foe.At);
                if (d > 0.05) AddKind(KFoe, d);
            }
            if (sc.Me != null && !Bad(sc.Me.At))
            {
                double d = _cam.Depth(sc.Me.At);
                if (d > 0.05) AddKind(KMe, d);
            }
            double nd = _cam.Depth(new P3(0, Table.High + Table.Net * 0.5, 0));
            AddKind(KNet, nd);
        }

        void AddShadow(P3 ball)
        {
            double hw = Table.Wide * 0.5;
            double hl = Table.Long * 0.5;
            bool inside = Math.Abs(ball.X) <= hw && Math.Abs(ball.Z) <= hl;
            P3 p;
            if (inside && ball.Y >= Table.High - 0.05)
                p = new P3(ball.X, Table.High + 0.004, ball.Z);
            else
                return;
            double d = _cam.Depth(p);
            if (d < 0.05) return;
            Spr s = NewSpr();
            s.Kind = KShadow;
            s.Depth = d;
            s.A = p;
        }

        void AddKind(int kind, double depth)
        {
            Spr s = NewSpr();
            s.Kind = kind;
            s.Depth = depth;
        }

        Spr NewSpr()
        {
            Spr s;
            if (_n < _spr.Count) s = _spr[_n];
            else
            {
                s = new Spr();
                _spr.Add(s);
            }
            _n++;
            s.Kind = 0;
            s.Bucket = 0;
            s.Depth = 0;
            return s;
        }

        void DrawSprite(DrawingContext dc, Spr s)
        {
            if (s.Kind == KShadow) DrawShadow(dc, s.A);
            else if (s.Kind == KTrail) DrawTrailSeg(dc, s);
            else if (s.Kind == KFoe) DrawFoe(dc);
            else if (s.Kind == KMe) DrawMe(dc);
            else if (s.Kind == KBall) DrawBall(dc, false, false);
            else if (s.Kind == KHint) DrawBall(dc, true, false);
            else if (s.Kind == KFlash) DrawBall(dc, false, true);
            else if (s.Kind == KNet) DrawNet(dc);
        }

        void DrawShadow(DrawingContext dc, P3 center)
        {
            if (_scene == null) return;
            double ground = center.Y;
            double lift = _scene.Ball.Y - ground;
            if (lift < 0) lift = 0;
            double rad = Table.Ball * 1.2 + lift * 0.12;
            if (rad > 0.40) rad = 0.40;
            double fade = 0.62 / (1.0 + lift * 2.5);
            if (fade < 0.06) fade = 0.06;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext g = geo.Open())
            {
                int n = 18;
                for (int i = 0; i < n; i++)
                {
                    double a = i * Math.PI * 2.0 / n;
                    P3 p = new P3(center.X + Math.Cos(a) * rad, center.Y, center.Z + Math.Sin(a) * rad);
                    Point sp;
                    double ppm, dep;
                    if (!_cam.Project(p, out sp, out ppm, out dep)) return;
                    if (i == 0) g.BeginFigure(sp, true, true);
                    else g.LineTo(sp, true, false);
                }
            }
            geo.Freeze();
            dc.PushOpacity(fade);
            dc.DrawGeometry(_shadowBr, null, geo);
            dc.Pop();
        }

        void DrawTrailSeg(DrawingContext dc, Spr s)
        {
            Point pa, pb;
            if (!ProjectSeg(s.A, s.B, out pa, out pb)) return;
            int b = s.Bucket;
            if (b < 0) b = 0;
            if (b > 7) b = 7;
            dc.DrawLine(_trail[b], pa, pb);
        }

        void DrawBall(DrawingContext dc, bool hint, bool flash)
        {
            if (_scene == null || !_scene.BallShown || Bad(_scene.Ball)) return;
            Point c;
            double ppm, dep;
            if (!_cam.Project(_scene.Ball, out c, out ppm, out dep)) return;
            double r = Table.Ball * ppm;
            if (r < 0.8) r = 0.8;
            if (hint)
            {
                double t = _scene.Hint;
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                double mul = 3.5 - 2.25 * t;
                dc.PushOpacity(0.16 + 0.84 * t);
                dc.DrawEllipse(null, _hintPen, c, r * mul, r * mul);
                dc.Pop();
                return;
            }
            if (flash)
            {
                double f = _scene.Flash;
                if (f < 0) f = 0;
                if (f > 1) f = 1;
                dc.PushOpacity(0.30 + 0.70 * f);
                double rr = r * (2.4 + 5.0 * f);
                dc.DrawEllipse(_flashBr, null, c, rr, rr);
                dc.Pop();
                return;
            }
            dc.DrawEllipse(_ballGlow, null, c, r * 3.6, r * 3.6);
            dc.DrawEllipse(_ball, null, c, r, r);
            dc.DrawEllipse(_ballHi, null, new Point(c.X - r * 0.32, c.Y - r * 0.34), r * 0.28, r * 0.20);
        }

        void DrawNet(DrawingContext dc)
        {
            double hw = Table.Wide * 0.5;
            double y0 = Table.High;
            double xPost = hw + 0.012;
            DrawUpright(dc, -xPost, 0, 0.012, 0.012, y0 - 0.01, y0 + Table.Net, _post, _postSide);
            DrawUpright(dc, xPost, 0, 0.012, 0.012, y0 - 0.01, y0 + Table.Net, _post, _postSide);
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext g = geo.Open())
            {
                int cols = 40;
                for (int i = 0; i <= cols; i++)
                {
                    double x = -hw + (2 * hw) * i / cols;
                    double top = NetTop(x) - 0.014;
                    AddLine(g, new P3(x, y0, 0), new P3(x, top, 0));
                }
                int rows = 7;
                for (int j = 1; j <= rows; j++)
                {
                    double f = j / (double)(rows + 1);
                    for (int i = 0; i < cols; i++)
                    {
                        double x0 = -hw + (2 * hw) * i / cols;
                        double x1 = -hw + (2 * hw) * (i + 1) / cols;
                        double h0 = NetTop(x0) - 0.014 - y0;
                        double h1 = NetTop(x1) - 0.014 - y0;
                        AddLine(g, new P3(x0, y0 + h0 * f, 0), new P3(x1, y0 + h1 * f, 0));
                    }
                }
            }
            geo.Freeze();
            dc.DrawGeometry(null, _netPen, geo);
            int seg = 14;
            for (int i = 0; i < seg; i++)
            {
                double x0 = -hw + (2 * hw) * i / seg;
                double x1 = -hw + (2 * hw) * (i + 1) / seg;
                double t0 = NetTop(x0);
                double t1 = NetTop(x1);
                DrawQuad(dc,
                    new P3(x0, t0 - 0.015, 0), new P3(x1, t1 - 0.015, 0),
                    new P3(x1, t1, 0), new P3(x0, t0, 0),
                    _tape, null);
            }
        }

        static double NetTop(double x)
        {
            double hw = Table.Wide * 0.5;
            double u = x / hw;
            if (u < -1) u = -1;
            if (u > 1) u = 1;
            return Table.High + Table.Net - 0.012 * (1 - u * u);
        }

        void DrawFoe(DrawingContext dc)
        {
            if (_scene == null || _scene.Foe == null) return;
            DrawOwl(dc, _scene.Foe);
            DrawBat(dc, _scene.Foe, false);
        }

        void DrawMe(DrawingContext dc)
        {
            if (_scene == null || _scene.Me == null) return;
            DrawBat(dc, _scene.Me, true);
        }

        void DrawBat(DrawingContext dc, Bat bat, bool mine)
        {
            if (bat == null || Bad(bat.At) || Bad(bat.Face) || Bad(bat.Up)) return;
            if (mine) dc.PushOpacity(0.6);
            try
            {
                P3 face = Nrm(bat.Face, new P3(0, 0, -1));
                P3 up = bat.Up - face * bat.Up.Dot(face);
                up = Nrm(up, new P3(0, 1, 0));
                P3 side = Nrm(face.Cross(up), new P3(1, 0, 0));
                bool pink = face.Dot(_cam.Eye - bat.At) >= 0;
                P3 frontN = pink ? face : face * -1;
                DrawHandle(dc, bat.At, up, side);
                DrawOval(dc, bat.At - frontN * 0.008, up, side, Bat.R, _rubberBack, null);
                DrawOval(dc, bat.At, up, side, Bat.R, pink ? _rubber : _rubberBack, pink ? _rimPink : _rimDark);
            }
            finally
            {
                if (mine) dc.Pop();
            }
        }

        void DrawHandle(DrawingContext dc, P3 at, P3 up, P3 side)
        {
            double R = Bat.R;
            P3 p0 = at - up * (R * 0.82);
            P3 p1 = at - up * (R + 0.11);
            double w0 = 0.017;
            double w1 = 0.011;
            DrawQuad(dc,
                p0 - side * w0, p0 + side * w0,
                p1 + side * w1, p1 - side * w1,
                _wood, _woodPen);
            for (int i = 1; i <= 3; i++)
            {
                double t = i / 4.0;
                P3 c = p0 + (p1 - p0) * t;
                double w = w0 + (w1 - w0) * t;
                StrokeOpen(dc, _gripPen, c - side * w, c + side * w);
            }
        }

        void DrawOval(DrawingContext dc, P3 at, P3 up, P3 side, double radius, Brush fill, Pen rim)
        {
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext g = geo.Open())
            {
                int n = 36;
                for (int i = 0; i < n; i++)
                {
                    double a = i * Math.PI * 2.0 / n;
                    P3 p = at + up * (Math.Cos(a) * radius) + side * (Math.Sin(a) * radius);
                    Point sp;
                    double ppm, dep;
                    if (!_cam.Project(p, out sp, out ppm, out dep)) return;
                    if (i == 0) g.BeginFigure(sp, true, true);
                    else g.LineTo(sp, true, false);
                }
            }
            geo.Freeze();
            dc.DrawGeometry(fill, rim, geo);
        }

        void DrawOwl(DrawingContext dc, Bat bat)
        {
            P3 face = Nrm(bat.Face, new P3(0, 0, 1));
            P3 up = Nrm(bat.Up, new P3(0, 1, 0));
            P3 side = Nrm(face.Cross(up), new P3(1, 0, 0));
            // Тело сбоку и за ракеткой, крылышко тянется к ободу.
            P3 body = bat.At - face * 0.18 + side * 0.12 + up * 0.02;
            Point c;
            double ppm, dep;
            if (!_cam.Project(body, out c, out ppm, out dep)) return;
            double br = 0.135 * ppm;
            if (br < 2) return;
            Point batP;
            double ppm2, dep2;
            if (_cam.Project(bat.At, out batP, out ppm2, out dep2))
            {
                Vector wdir = batP - c;
                double wl = Math.Sqrt(wdir.X * wdir.X + wdir.Y * wdir.Y);
                if (wl > 1)
                {
                    double ang = Math.Atan2(wdir.Y, wdir.X) * 180.0 / Math.PI;
                    Point mid = new Point(c.X + wdir.X * 0.40, c.Y + wdir.Y * 0.40);
                    double reach = wl * 0.46;
                    if (reach > br * 1.35) reach = br * 1.35;
                    dc.PushTransform(new RotateTransform(ang, mid.X, mid.Y));
                    dc.DrawEllipse(_owlWing, _owlPen, mid, reach, br * 0.34);
                    dc.Pop();
                }
            }
            StreamGeometry ears = new StreamGeometry();
            using (StreamGeometryContext g = ears.Open())
            {
                g.BeginFigure(new Point(c.X - br * 0.50, c.Y - br * 0.45), true, true);
                g.LineTo(new Point(c.X - br * 0.95, c.Y - br * 1.28), true, false);
                g.LineTo(new Point(c.X - br * 0.08, c.Y - br * 0.78), true, false);
                g.BeginFigure(new Point(c.X + br * 0.08, c.Y - br * 0.78), true, true);
                g.LineTo(new Point(c.X + br * 0.88, c.Y - br * 1.25), true, false);
                g.LineTo(new Point(c.X + br * 0.50, c.Y - br * 0.45), true, false);
            }
            ears.Freeze();
            dc.DrawGeometry(_owlBody, null, ears);
            dc.DrawEllipse(_owlBody, _owlPen, c, br, br * 1.04);
            dc.DrawEllipse(_owlBelly, null, new Point(c.X, c.Y + br * 0.22), br * 0.58, br * 0.52);
            dc.DrawEllipse(_blush, null, new Point(c.X - br * 0.40, c.Y + br * 0.12), br * 0.16, br * 0.10);
            dc.DrawEllipse(_blush, null, new Point(c.X + br * 0.40, c.Y + br * 0.12), br * 0.16, br * 0.10);
            double eyeR = br * 0.40;
            bool follow = _scene != null && _scene.BallShown && !Bad(_scene.Ball);
            P3 look = follow ? _scene.Ball : body;
            DrawEye(dc, new Point(c.X - br * 0.36, c.Y - br * 0.10), eyeR, look, follow);
            DrawEye(dc, new Point(c.X + br * 0.36, c.Y - br * 0.10), eyeR, look, follow);
            StreamGeometry beak = new StreamGeometry();
            using (StreamGeometryContext g = beak.Open())
            {
                g.BeginFigure(new Point(c.X - br * 0.14, c.Y + br * 0.16), true, true);
                g.LineTo(new Point(c.X + br * 0.14, c.Y + br * 0.16), true, false);
                g.LineTo(new Point(c.X, c.Y + br * 0.40), true, false);
            }
            beak.Freeze();
            dc.DrawGeometry(_beak, null, beak);
            dc.DrawEllipse(_owlBody, null, new Point(c.X - br * 0.32, c.Y + br * 0.98), br * 0.16, br * 0.10);
            dc.DrawEllipse(_owlBody, null, new Point(c.X + br * 0.32, c.Y + br * 0.98), br * 0.16, br * 0.10);
        }

        void DrawEye(DrawingContext dc, Point e, double r, P3 look, bool follow)
        {
            dc.DrawEllipse(_eyeW, null, e, r, r * 1.05);
            double px = 0, py = r * 0.08;
            if (follow)
            {
                Point bp;
                double ppm, dep;
                if (_cam.Project(look, out bp, out ppm, out dep))
                {
                    Vector v = bp - e;
                    double len = Math.Sqrt(v.X * v.X + v.Y * v.Y);
                    double max = r * 0.42;
                    if (len > 0.01)
                    {
                        if (len > max)
                        {
                            v.X = v.X * max / len;
                            v.Y = v.Y * max / len;
                        }
                        px = v.X;
                        py = v.Y;
                    }
                }
            }
            Point pc = new Point(e.X + px, e.Y + py);
            dc.DrawEllipse(_pupil, null, pc, r * 0.48, r * 0.48);
            dc.DrawEllipse(_catch, null, new Point(pc.X - r * 0.16, pc.Y - r * 0.18), r * 0.16, r * 0.16);
        }

        void DrawHud(DrawingContext dc, double w, double h)
        {
            TennisScene sc = _scene;
            double size = h * 0.068;
            if (size < 28) size = 28;
            if (size > 68) size = 68;
            string left = sc.Mine.ToString();
            string right = sc.Yours.ToString();
            string mid = " : ";
            FormattedText fl = Text(left, _fontMain, size, _scoreBr, 0);
            FormattedText fm = Text(mid, _fontMain, size, _scoreBr, 0);
            FormattedText fr = Text(right, _fontMain, size, _scoreBr, 0);
            FormattedText dl = Text(left, _fontMain, size, _scoreDim, 0);
            FormattedText dm = Text(mid, _fontMain, size, _scoreDim, 0);
            FormattedText dr = Text(right, _fontMain, size, _scoreDim, 0);
            double total = fl.Width + fm.WidthIncludingTrailingWhitespace + fr.Width;
            double x = (w - total) * 0.5;
            double y = h * 0.03;
            Haze(dc, new Rect(x - 8, y, total + 16, fl.Height + size * 0.2 + 6));
            dc.DrawText(dl, new Point(x, y + 2));
            dc.DrawText(dm, new Point(x + fl.Width, y + 2));
            dc.DrawText(dr, new Point(x + fl.Width + fm.WidthIncludingTrailingWhitespace, y + 2));
            dc.DrawText(fl, new Point(x, y));
            dc.DrawText(fm, new Point(x + fl.Width, y));
            dc.DrawText(fr, new Point(x + fl.Width + fm.WidthIncludingTrailingWhitespace, y));
            double dotR = size * 0.075;
            if (dotR < 3.5) dotR = 3.5;
            double dotX = sc.MyServe ? x + fl.Width * 0.5 : x + fl.Width + fm.WidthIncludingTrailingWhitespace + fr.Width * 0.5;
            double dotY = y + fl.Height + dotR + 4;
            dc.DrawEllipse(_dotBr, null, new Point(dotX, dotY), dotR, dotR);

            if (sc.Say != null && sc.Say.Length > 0)
            {
                double ss = h * 0.052;
                if (ss < 24) ss = 24;
                if (ss > 54) ss = 54;
                double maxW = w * 0.86;
                FormattedText glow = Text(sc.Say, _fontMain, ss, _sayGlow, maxW);
                FormattedText solid = Text(sc.Say, _fontMain, ss, _sayBr, maxW);
                double tx = (w - maxW) * 0.5;
                double ty = (h - solid.Height) * 0.5;
                Haze(dc, new Rect((w - solid.Width) * 0.5 - 10, ty, solid.Width + 20, solid.Height));
                dc.DrawText(glow, new Point(tx - 2, ty));
                dc.DrawText(glow, new Point(tx + 2, ty));
                dc.DrawText(glow, new Point(tx, ty - 2));
                dc.DrawText(glow, new Point(tx, ty + 2));
                dc.DrawText(solid, new Point(tx, ty));
            }
        }

        // Мягкая тень под надписью: вокруг стола виден рабочий стол, а он бывает и белым.
        void Haze(DrawingContext dc, Rect r)
        {
            for (int i = 0; i < 7; i++)
            {
                double m = 14 - i * 3;
                var q = new Rect(r.X - m, r.Y - m * 0.7, r.Width + 2 * m, r.Height + 1.4 * m);
                dc.DrawRoundedRectangle(_haze, null, q, q.Height * 0.4, q.Height * 0.4);
            }
        }

        // Точка пространства под курсором на расстоянии z. Туда встаёт ракетка, когда играют мышью.
        public P3 Under(Point p, double z)
        {
            if (ActualWidth < 2 || ActualHeight < 2) return new P3(0, 1, z);
            _cam.Setup(ActualWidth, ActualHeight);
            P3 d = _cam.Right * ((p.X - _cam.Cx) / _cam.Focal) - _cam.Up * ((p.Y - _cam.Cy) / _cam.Focal) - _cam.Back;
            if (d.Z > -0.05) return new P3(0, 1.4, z);
            return _cam.Eye + d * ((z - _cam.Eye.Z) / d.Z);
        }

        FormattedText Text(string text, Typeface face, double size, Brush brush, double maxW)
        {
            double dip = 1;
            try
            {
                dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            }
            catch (Exception)
            {
                dip = 1;
            }
            FormattedText ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, dip);
            if (maxW > 0)
            {
                ft.MaxTextWidth = maxW;
                ft.TextAlignment = TextAlignment.Center;
                ft.Trimming = TextTrimming.CharacterEllipsis;
            }
            return ft;
        }

        void DrawQuad(DrawingContext dc, P3 a, P3 b, P3 c, P3 d, Brush fill, Pen pen)
        {
            Point pa, pb, pc, pd;
            double ppm, dep;
            if (!_cam.Project(a, out pa, out ppm, out dep)) return;
            if (!_cam.Project(b, out pb, out ppm, out dep)) return;
            if (!_cam.Project(c, out pc, out ppm, out dep)) return;
            if (!_cam.Project(d, out pd, out ppm, out dep)) return;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext g = geo.Open())
            {
                g.BeginFigure(pa, true, true);
                g.LineTo(pb, true, false);
                g.LineTo(pc, true, false);
                g.LineTo(pd, true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(fill, pen, geo);
        }

        void Face4(DrawingContext dc, P3 a, P3 b, P3 c, P3 d, Brush br)
        {
            if (!Front(a, b, c)) return;
            DrawQuad(dc, a, b, c, d, br, null);
        }

        bool Front(P3 a, P3 b, P3 c)
        {
            P3 n = (b - a).Cross(c - a);
            P3 mid = (a + b + c) * (1.0 / 3.0);
            return n.Dot(_cam.Eye - mid) > 0;
        }

        void StrokeLoop(DrawingContext dc, Pen pen, P3 a, P3 b, P3 c, P3 d)
        {
            Point pa, pb, pc, pd;
            double ppm, dep;
            if (!_cam.Project(a, out pa, out ppm, out dep)) return;
            if (!_cam.Project(b, out pb, out ppm, out dep)) return;
            if (!_cam.Project(c, out pc, out ppm, out dep)) return;
            if (!_cam.Project(d, out pd, out ppm, out dep)) return;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext g = geo.Open())
            {
                g.BeginFigure(pa, false, true);
                g.LineTo(pb, true, false);
                g.LineTo(pc, true, false);
                g.LineTo(pd, true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        void StrokeOpen(DrawingContext dc, Pen pen, P3 a, P3 b)
        {
            Point pa, pb;
            if (!ProjectSeg(a, b, out pa, out pb)) return;
            dc.DrawLine(pen, pa, pb);
        }

        void AddLine(StreamGeometryContext g, P3 a, P3 b)
        {
            Point pa, pb;
            if (!ProjectSeg(a, b, out pa, out pb)) return;
            g.BeginFigure(pa, false, false);
            g.LineTo(pb, true, false);
        }

        bool ProjectSeg(P3 a, P3 b, out Point pa, out Point pb)
        {
            pa = new Point();
            pb = new Point();
            const double near = 0.12;
            double da = _cam.Depth(a);
            double db = _cam.Depth(b);
            if (da < near && db < near) return false;
            if (da < near || db < near)
            {
                if (Math.Abs(da - db) < 1e-8) return false;
                if (da < near)
                {
                    double t = (near - da) / (db - da);
                    a = a + (b - a) * t;
                }
                else
                {
                    double t = (near - db) / (da - db);
                    b = b + (a - b) * t;
                }
            }
            double ppm, dep;
            if (!_cam.Project(a, out pa, out ppm, out dep)) return false;
            if (!_cam.Project(b, out pb, out ppm, out dep)) return false;
            return true;
        }

        static bool Bad(P3 p)
        {
            return double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsNaN(p.Z)
                || double.IsInfinity(p.X) || double.IsInfinity(p.Y) || double.IsInfinity(p.Z);
        }

        static P3 Nrm(P3 v, P3 fallback)
        {
            if (v.Length < 1e-8) return fallback;
            return v.Unit;
        }

        // Камера и проекция. Точка за глазом не рисуется.
        class Cam
        {
            public P3 Eye, Right, Up, Back;
            public double Cx, Cy, Focal;

            public Cam()
            {
                Eye = new P3(0, 1.75, 3.6);
                P3 look = new P3(0, 0.75, -0.35);
                Back = (Eye - look).Unit;
                Right = (new P3(0, 1, 0)).Cross(Back).Unit;
                Up = Back.Cross(Right).Unit;
                Focal = 800;
                Cx = 400;
                Cy = 300;
            }

            // 42° по вертикали. В узком окне шире, чтобы столешница влезла по ширине.
            public void Setup(double w, double h)
            {
                Cx = w * 0.5;
                Cy = h * 0.5;
                double tanHalf = Math.Tan(21.0 * Math.PI / 180.0);
                double aspect = w / h;
                if (aspect < 0.05) aspect = 0.05;
                double hw = Table.Wide * 0.5;
                double hl = Table.Long * 0.5;
                double maxAbs = 0;
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    for (int ix = -1; ix <= 1; ix += 2)
                    {
                        Consider(new P3(hw * ix, Table.High, hl * iz), ref maxAbs);
                        Consider(new P3(hw * ix, Table.High - 0.03, hl * iz), ref maxAbs);
                    }
                }
                Consider(new P3(-(hw + 0.04), Table.High + Table.Net, 0), ref maxAbs);
                Consider(new P3(hw + 0.04, Table.High + Table.Net, 0), ref maxAbs);
                double need = maxAbs / aspect * 1.14;
                if (need > tanHalf) tanHalf = need;
                if (tanHalf > 1.8) tanHalf = 1.8;
                Focal = (h * 0.5) / tanHalf;
            }

            void Consider(P3 p, ref double maxAbs)
            {
                P3 d = p - Eye;
                double depth = -(d.Dot(Back));
                if (depth < 0.05) return;
                double ax = Math.Abs(d.Dot(Right) / depth);
                if (ax > maxAbs) maxAbs = ax;
            }

            public double Depth(P3 p)
            {
                return -((p - Eye).Dot(Back));
            }

            // screen — точка экрана, ppm — пикселей на метр на этой глубине.
            public bool Project(P3 p, out Point screen, out double ppm, out double depth)
            {
                P3 d = p - Eye;
                depth = -(d.Dot(Back));
                ppm = 0;
                screen = new Point();
                if (depth < 0.05) return false;
                ppm = Focal / depth;
                screen = new Point(Cx + d.Dot(Right) * ppm, Cy - d.Dot(Up) * ppm);
                return true;
            }
        }

        class Spr
        {
            public double Depth;
            public int Kind;
            public int Bucket;
            public P3 A, B;
        }

        class SprCmp : IComparer<Spr>
        {
            public int Compare(Spr x, Spr y)
            {
                if (x.Depth > y.Depth) return -1;
                if (x.Depth < y.Depth) return 1;
                if (x.Kind < y.Kind) return -1;
                if (x.Kind > y.Kind) return 1;
                return 0;
            }
        }
    }
}
