// Плеер NeoRing. Всё рисуется в OnRender. C# 5, .NET Framework 4.8.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    class PlayerView : FrameworkElement
    {
        const double Tau = 6.28318530717958647692;
        const double Pi = 3.14159265358979323846;
        const int RayCount = 72;
        const double TurnSeconds = 24.0;
        const double CoverFadeSeconds = 0.6;
        const double TextFadeSeconds = 0.5;
        const double MaxStep = 0.05;
        const double PosEase = 1.5;

        enum Hot { None, Prev, Play, Next, Ring }

        // Состояние трека.
        string _title = "";
        string _artist = "";
        string _source = "";
        string _speech = "";
        ImageSource _cover;
        ImageSource _oldCover;
        bool _playing;
        bool _empty = true;
        bool _canSeek;
        bool _canPrev;
        bool _canNext;
        double _length;
        double _origin;
        double _played;
        double _corr;
        double _corrTarget;
        double _level;

        // Анимации.
        double _angle;
        double _omega;
        double _coverFade = 1;
        double _textFade = 1;
        double _morph;
        double _wave;
        double _marq;
        double _hPrev, _hPlay, _hNext;
        double _pPrev, _pPlay, _pNext;
        readonly double[] _ray = new double[RayCount / 2 + 1];
        bool _raysHot;

        // Ввод.
        Hot _hot;
        Hot _pressed;
        bool _dragging;
        double _dragAngle;
        double _dragPos;

        // Кадры. Один и тот же делегат, чтобы снять подписку.
        readonly EventHandler _onFrame;
        readonly Stopwatch _sw = new Stopwatch();
        bool _hooked;

        // Текст.
        readonly Typeface _faceTitle;
        readonly Typeface _faceBody;
        double _ppd = 1;
        FormattedText _ftTitle, _ftArtist, _ftSource, _ftTime;
        FormattedText _ftOldTitle, _ftOldArtist, _ftOldSource;
        int _timeKind = -1;
        int _shownSec = -1;
        int _lenSec = -1;

        // Раскладка и замороженные кисти. Пересоздаются только при смене размера.
        bool _ready;
        double _layW = -1, _layH = -1;
        double _cx, _cy, _ringR, _coverR, _rayIn, _rayOut, _rayThick;
        double _handleR, _ringThick;
        double _titlePx, _artistPx, _sourcePx, _timePx;
        double _titleY, _artistY, _sourceY, _timeY;
        double _titleH, _artistH, _sourceH, _timeH;
        double _textL, _textW;
        double _playR, _sideR;
        Point _prevC, _playC, _nextC;

        readonly RotateTransform _spin = new RotateTransform();
        Pen _shinePen; // блики на пластинке: по ним видно, что она крутится
        readonly TranslateTransform _noteShift = new TranslateTransform();
        readonly ScaleTransform _scPrev = new ScaleTransform(1, 1);
        readonly ScaleTransform _scPlay = new ScaleTransform(1, 1);
        readonly ScaleTransform _scNext = new ScaleTransform(1, 1);
        readonly TranslateTransform _trPrev = new TranslateTransform();
        readonly TranslateTransform _trPlay = new TranslateTransform();
        readonly TranslateTransform _trNext = new TranslateTransform();
        readonly TransformGroup _xfPrev = new TransformGroup();
        readonly TransformGroup _xfPlay = new TransformGroup();
        readonly TransformGroup _xfNext = new TransformGroup();

        // Дуга одна на всю жизнь контрола: в кадре двигаются только концы.
        readonly PathGeometry _arcGeom = new PathGeometry();
        readonly PathFigure _arcFig = new PathFigure();
        readonly ArcSegment _arcSeg = new ArcSegment();

        SolidColorBrush _brTitle, _brArtist, _brSource, _brTime;
        SolidColorBrush _brDisc, _brLabel, _brIcon, _brIconDim;
        SolidColorBrush _brBtn, _brBtnPlay, _brHandle, _brHandleDot, _brHandleGlow;
        RadialGradientBrush _rayBrush, _rayGlowBrush;
        LinearGradientBrush _noteBrush, _arcBrush, _arcGlowBrush, _fadeMask;
        Pen _groovePen, _rimPen, _trackPen;
        Pen _arcWide, _arcMid, _arcHot;
        Pen _rayCorePen, _rayGlowPen;
        Pen _btnPen, _playPen, _hoverPen;
        Pen _handleRing;
        EllipseGeometry _clip;
        RectangleGeometry _textClip;
        Geometry _shineGeom, _noteGeom, _playGeom, _pauseGeom, _prevGeom, _nextGeom;

        public PlayerView()
        {
            Focusable = true;
            FocusVisualStyle = null;
            _onFrame = OnFrame;
            _faceTitle = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            _faceBody = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

            _xfPrev.Children.Add(_scPrev);
            _xfPrev.Children.Add(_trPrev);
            _xfPlay.Children.Add(_scPlay);
            _xfPlay.Children.Add(_trPlay);
            _xfNext.Children.Add(_scNext);
            _xfNext.Children.Add(_trNext);

            _arcFig.IsClosed = false;
            _arcFig.IsFilled = false;
            _arcSeg.SweepDirection = SweepDirection.Clockwise;
            _arcSeg.IsStroked = true;
            _arcFig.Segments.Add(_arcSeg);
            _arcGeom.Figures.Add(_arcFig);

            _brTitle = FreezeSolid(255, 255, 255, 255);
            _brArtist = FreezeSolid(0x8F, 0xB4, 0xC8, 255);
            _brSource = FreezeSolid(0x6E, 0x8E, 0xA0, 255);
            _brTime = FreezeSolid(0xD5, 0xEC, 0xF6, 255);
            _brDisc = FreezeSolid(0x12, 0x10, 0x18, 255);
            _brLabel = FreezeSolid(0x2A, 0x16, 0x32, 255);
            _brIcon = FreezeSolid(255, 255, 255, 255);
            _brIconDim = FreezeSolid(0xD8, 0xEC, 0xF4, 255);
            _brBtn = FreezeSolid(0x16, 0x12, 0x22, 235);
            _brBtnPlay = FreezeSolid(0x1A, 0x10, 0x28, 245);
            _brHandle = FreezeSolid(255, 255, 255, 255);
            _brHandleDot = FreezeSolid(0xFF, 0x3D, 0xA8, 255);
            _brHandleGlow = FreezeSolid(0x22, 0xE6, 0xFF, 90);
            _noteBrush = FreezeRamp(0x22, 0xE6, 0xFF, 0xFF, 0x3D, 0xA8, false);

            AutomationProperties.SetName(this, "Плеер");
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += OnVisible;
        }

        public event Action Toggle;
        public event Action Prev;
        public event Action Next;
        public event Action<double> Seek;

        // Громкость 0..1, до 60 раз в секунду. В кадре только читается.
        public double Level
        {
            get { return _level; }
            set
            {
                if (double.IsNaN(value) || double.IsInfinity(value)) return;
                if (value < 0) value = 0;
                else if (value > 1) value = 1;
                _level = value;
                if (_level > 0.01 || _raysHot) Arm();
            }
        }

        public void Set(string title, string artist, string source, ImageSource cover, bool playing, double pos, double length, bool canSeek, bool canPrev, bool canNext)
        {
            Apply(Clean(title), Clean(artist), Clean(source), cover, playing, San(pos), San(length), canSeek, canPrev, canNext, false);
        }

        public void None(string say)
        {
            Apply(Clean(say), "", "", null, false, 0, 0, false, false, false, true);
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new PlayerPeer(this);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double w = availableSize.Width;
            double h = availableSize.Height;
            if (double.IsNaN(w) || double.IsInfinity(w) || w < 0) w = 420;
            if (double.IsNaN(h) || double.IsInfinity(h) || h < 0) h = 560;
            return new Size(w, h);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            return finalSize;
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            _layW = -1;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (double.IsNaN(w) || double.IsNaN(h) || w < 2 || h < 2) return;
            if (w != _layW || h != _layH) Build(w, h);
            if (!_ready) return;

            _spin.Angle = _angle;
            _spin.CenterX = _cx;
            _spin.CenterY = _cy;
            _noteShift.X = _cx;
            _noteShift.Y = _cy;
            ApplyButtonXf(_scPrev, _trPrev, _prevC, _pPrev);
            ApplyButtonXf(_scPlay, _trPlay, _playC, _pPlay);
            ApplyButtonXf(_scNext, _trNext, _nextC, _pNext);

            // Прозрачный, но ловит мышь по всей площади.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            DrawRays(dc);
            DrawCovers(dc);
            DrawRing(dc);
            DrawLabels(dc);
            DrawButtons(dc);

            if (IsKeyboardFocused)
                dc.DrawEllipse(null, _hoverPen, _playC, _playR + 5, _playR + 5);
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (NeedsLoop()) Arm();
        }

        void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Halt();
        }

        void OnVisible(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible && IsLoaded)
            {
                if (NeedsLoop()) Arm();
                InvalidateVisual();
            }
            else Halt();
        }

        void OnFrame(object sender, EventArgs e)
        {
            if (!_hooked) return;
            if (!IsLoaded || !IsVisible)
            {
                Halt();
                return;
            }
            double dt = _sw.Elapsed.TotalSeconds;
            _sw.Restart();
            if (double.IsNaN(dt) || double.IsInfinity(dt) || dt < 0) dt = 0;
            if (dt > MaxStep) dt = MaxStep;
            // Нулевой шаг не считаем остановкой: иначе первый кадр снимет подписку.
            bool moving = dt <= 0;
            if (dt > 0) moving = Advance(dt);
            InvalidateVisual();
            if (!moving) Halt();
        }

        // Подписка только пока элемент загружен, виден и кто-то попросил кадры.
        void Arm()
        {
            if (_hooked) return;
            if (!IsLoaded || !IsVisible) return;
            CompositionTarget.Rendering += _onFrame;
            _hooked = true;
            _sw.Restart();
        }

        void Halt()
        {
            if (!_hooked) return;
            CompositionTarget.Rendering -= _onFrame;
            _hooked = false;
            _sw.Stop();
        }

        bool NeedsLoop()
        {
            if (_playing || _level > 0.01 || _raysHot) return true;
            if (_coverFade < 1 || _textFade < 1) return true;
            if (Math.Abs(_omega) > 0.03) return true;
            if (_dragging || _pressed != Hot.None) return true;
            if (Math.Abs(_corr - _corrTarget) > 0.004) return true;
            if (Math.Abs(_morph - (_playing ? 1 : 0)) > 0.004) return true;
            if (Math.Abs(_hPrev - HoverGoal(Hot.Prev)) > 0.004) return true;
            if (Math.Abs(_hPlay - HoverGoal(Hot.Play)) > 0.004) return true;
            if (Math.Abs(_hNext - HoverGoal(Hot.Next)) > 0.004) return true;
            return false;
        }

        bool Advance(double dt)
        {
            bool moving = false;

            double wantW = _playing ? (360.0 / TurnSeconds) : 0;
            _omega += (wantW - _omega) * (1 - Math.Exp(-dt / 0.55));
            if (!_playing && Math.Abs(_omega) < 0.04) _omega = 0;
            if (double.IsNaN(_omega) || double.IsInfinity(_omega)) _omega = 0;
            _angle += _omega * dt;
            if (double.IsNaN(_angle) || double.IsInfinity(_angle)) _angle = 0;
            _angle = _angle % 360;
            if (_angle < 0) _angle += 360;
            if (_playing || _omega != 0) moving = true;

            if (_playing && !_dragging && _length > 0)
            {
                _played += dt;
                moving = true;
            }
            if (Ease(ref _corr, _corrTarget, dt, 0.28)) moving = true;
            ClampRun();

            if (_coverFade < 1)
            {
                _coverFade += dt / CoverFadeSeconds;
                if (_coverFade >= 1)
                {
                    _coverFade = 1;
                    _oldCover = null;
                }
                moving = true;
            }
            if (_textFade < 1)
            {
                _textFade += dt / TextFadeSeconds;
                if (_textFade >= 1)
                {
                    _textFade = 1;
                    _ftOldTitle = null;
                    _ftOldArtist = null;
                    _ftOldSource = null;
                }
                moving = true;
            }
            if (Ease(ref _morph, _playing ? 1 : 0, dt, 0.13)) moving = true;

            if (Ease(ref _hPrev, HoverGoal(Hot.Prev), dt, 0.08)) moving = true;
            if (Ease(ref _hPlay, HoverGoal(Hot.Play), dt, 0.08)) moving = true;
            if (Ease(ref _hNext, HoverGoal(Hot.Next), dt, 0.08)) moving = true;
            if (Ease(ref _pPrev, _pressed == Hot.Prev ? 1 : 0, dt, 0.05)) moving = true;
            if (Ease(ref _pPlay, _pressed == Hot.Play ? 1 : 0, dt, 0.05)) moving = true;
            if (Ease(ref _pNext, _pressed == Hot.Next ? 1 : 0, dt, 0.05)) moving = true;

            if (UpdateRays(dt)) moving = true;
            if (_level > 0.01) moving = true;
            if (UpdateMarquee(dt)) moving = true;
            if (_dragging) moving = true;
            return moving;
        }

        bool UpdateRays(double dt)
        {
            _wave += dt * 1.45;
            if (_wave > Tau) _wave -= Tau;
            bool hot = false;
            int n = _ray.Length;
            for (int i = 0; i < n; i++)
            {
                double x = n <= 1 ? 0 : i / (double)(n - 1);
                double s1 = Math.Sin(x * 9.6 - _wave);
                double s2 = Math.Sin(x * 17.2 + _wave * 0.67);
                double shape = 0.20 + 0.80 * (0.5 + 0.5 * (0.64 * s1 + 0.36 * s2));
                if (shape < 0) shape = 0;
                if (shape > 1) shape = 1;
                double target = _level * shape;
                double cur = _ray[i];
                double speed = target > cur ? 16.0 : 2.5;
                cur += (target - cur) * (1 - Math.Exp(-speed * dt));
                if (cur < 0.0008) cur = 0;
                if (cur > 1) cur = 1;
                if (Math.Abs(cur - target) > 0.006 || cur > 0.012) hot = true;
                _ray[i] = cur;
            }
            _raysHot = hot;
            return hot;
        }

        bool UpdateMarquee(double dt)
        {
            bool over = TextOverflow();
            if (!over && _ftTitle == null)
            {
                if (_title != null && _title.Length > 22) return true;
                if (_artist != null && _artist.Length > 32) return true;
                return false;
            }
            if (!over || _textFade < 1) return false;
            _marq += dt;
            if (_marq > 100000) _marq = 0;
            return true;
        }

        bool TextOverflow()
        {
            if (_textW <= 1) return false;
            if (_ftTitle != null && _ftTitle.Width > _textW + 1) return true;
            if (_ftArtist != null && _ftArtist.Width > _textW + 1) return true;
            if (_ftSource != null && _ftSource.Width > _textW + 1) return true;
            return false;
        }

        void ClampRun()
        {
            if (_dragging || _length <= 0) return;
            double p = _origin + _played + _corr;
            if (p > _length)
            {
                _played -= p - _length;
                if (_played < 0) _played = 0;
            }
            else if (p < 0)
            {
                _origin = 0;
                _played = 0;
                _corr = 0;
                _corrTarget = 0;
            }
        }

        void Apply(string title, string artist, string source, ImageSource cover, bool playing, double pos, double length, bool canSeek, bool canPrev, bool canNext, bool empty)
        {
            if (length > 0 && pos > length) pos = length;

            bool sameArt = _title == title && _artist == artist && _cover != null && cover != null;
            if (!ReferenceEquals(_cover, cover))
            {
                if (!sameArt)
                {
                    _oldCover = _cover;
                    _coverFade = 0;
                }
                _cover = cover;
            }

            if (title != _title || artist != _artist || source != _source)
            {
                _ftOldTitle = _ftTitle;
                _ftOldArtist = _ftArtist;
                _ftOldSource = _ftSource;
                _title = title;
                _artist = artist;
                _source = source;
                _ftTitle = null;
                _ftArtist = null;
                _ftSource = null;
                _textFade = 0;
                _marq = 0;
            }

            _playing = playing;
            _empty = empty;
            _length = length;
            _canSeek = canSeek;
            _canPrev = canPrev;
            _canNext = canNext;

            if (_dragging && (!_canSeek || _length <= 0))
            {
                _dragging = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
            }
            if (!_dragging) PullPos(pos);

            string speech = Speak();
            if (speech != _speech)
            {
                _speech = speech;
                AutomationProperties.SetHelpText(this, speech);
            }
            _timeKind = -1;
            Arm();
            InvalidateVisual();
        }

        // Меньше 1.5 с подтягиваем плавно, иначе ставим сразу. Между Set место идёт само.
        void PullPos(double pos)
        {
            double current = _origin + _played + _corr;
            if (double.IsNaN(current) || double.IsInfinity(current))
            {
                _origin = pos;
                _played = 0;
                _corr = 0;
                _corrTarget = 0;
                return;
            }
            double diff = pos - current;
            if (diff < 0) diff = -diff;
            if (diff < PosEase)
                _corrTarget = pos - _origin - _played;
            else
            {
                _origin = pos;
                _played = 0;
                _corr = 0;
                _corrTarget = 0;
            }
        }

        double Shown()
        {
            double p = _dragging ? _dragPos : _origin + _played + _corr;
            if (double.IsNaN(p) || double.IsInfinity(p) || p < 0) p = 0;
            if (_length > 0 && p > _length) p = _length;
            return p;
        }

        double Fraction()
        {
            if (_length <= 0) return 0;
            double f = Shown() / _length;
            if (f < 0) return 0;
            if (f > 1) return 1;
            return f;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (_dragging) UpdateDrag(p);
            Hot h = Hit(p);
            if (h != _hot)
            {
                _hot = h;
                Arm();
            }
            Cursor = (h == Hot.None) ? Cursors.Arrow : Cursors.Hand;
            if (_dragging) InvalidateVisual();
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            if (_hot != Hot.None)
            {
                _hot = Hot.None;
                Arm();
            }
            if (!_dragging) Cursor = Cursors.Arrow;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            Point p = e.GetPosition(this);
            Hot h = Hit(p);
            _hot = h;
            if (h == Hot.Prev || h == Hot.Play || h == Hot.Next)
            {
                if (!Enabled(h)) return;
                _pressed = h;
                CaptureMouse();
                Arm();
                e.Handled = true;
                return;
            }
            if (h == Hot.Ring && _canSeek && _length > 0)
            {
                _dragging = true;
                // Щелчок ставит место сразу, дальше ручка не прыгает через верх.
                double ang;
                if (!TryAngle(p, out ang)) ang = Fraction() * Tau;
                _dragAngle = ang;
                _dragPos = ang / Tau * _length;
                if (_dragPos < 0) _dragPos = 0;
                if (_dragPos > _length) _dragPos = _length;
                CaptureMouse();
                Arm();
                InvalidateVisual();
                e.Handled = true;
            }
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (_dragging)
            {
                UpdateDrag(p);
                double pos = _dragPos;
                _dragging = false;
                _pressed = Hot.None;
                if (IsMouseCaptured) ReleaseMouseCapture();
                CommitSeek(pos);
                e.Handled = true;
                return;
            }
            if (_pressed != Hot.None)
            {
                Hot was = _pressed;
                _pressed = Hot.None;
                if (IsMouseCaptured) ReleaseMouseCapture();
                if (Hit(p) == was && Enabled(was))
                {
                    if (was == Hot.Play) FireToggle();
                    else if (was == Hot.Prev) FirePrev();
                    else FireNext();
                }
                Arm();
                e.Handled = true;
                return;
            }
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            _pressed = Hot.None;
            _dragging = false;
            base.OnLostMouseCapture(e);
            Arm();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (!IsKeyboardFocused)
            {
                base.OnPreviewKeyDown(e);
                return;
            }
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            if (e.Key == Key.Space)
            {
                if (!e.IsRepeat) FireToggle();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Left)
            {
                if (ctrl) { if (!e.IsRepeat) FirePrev(); }
                else SeekBy(-5);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Right)
            {
                if (ctrl) { if (!e.IsRepeat) FireNext(); }
                else SeekBy(5);
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            InvalidateVisual();
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            InvalidateVisual();
        }

        void SeekBy(double delta)
        {
            if (_dragging || !_canSeek || _length <= 0) return;
            CommitSeek(Shown() + delta);
        }

        // Seek один раз: с клавиатуры сразу, с кольца при отпускании.
        void CommitSeek(double pos)
        {
            if (!_canSeek || _length <= 0) return;
            if (double.IsNaN(pos) || double.IsInfinity(pos)) return;
            if (pos < 0) pos = 0;
            if (pos > _length) pos = _length;
            _origin = pos;
            _played = 0;
            _corr = 0;
            _corrTarget = 0;
            _timeKind = -1;
            Action<double> handler = Seek;
            if (handler != null) handler(pos);
            Arm();
            InvalidateVisual();
        }

        void FireToggle()
        {
            Action handler = Toggle;
            if (handler != null) handler();
        }

        void FirePrev()
        {
            if (!_canPrev) return;
            Action handler = Prev;
            if (handler != null) handler();
        }

        void FireNext()
        {
            if (!_canNext) return;
            Action handler = Next;
            if (handler != null) handler();
        }

        bool Enabled(Hot h)
        {
            if (h == Hot.Prev) return _canPrev;
            if (h == Hot.Next) return _canNext;
            if (h == Hot.Play) return true;
            return false;
        }

        double HoverGoal(Hot h)
        {
            if (_hot != h) return 0;
            if (!Enabled(h)) return 0;
            return 1;
        }

        public bool Bare(Point p) { Hot h = Hit(p); return h == Hot.None || h == Hot.Ring && !(_canSeek && _length > 0); } // здесь нет кнопок: можно тащить окно
        Hot Hit(Point p)
        {
            if (!_ready) return Hot.None;
            if (Dist2(p, _playC) <= _playR * _playR) return Hot.Play;
            if (Dist2(p, _prevC) <= _sideR * _sideR) return Hot.Prev;
            if (Dist2(p, _nextC) <= _sideR * _sideR) return Hot.Next;
            double dx = p.X - _cx;
            double dy = p.Y - _cy;
            double d = Math.Sqrt(dx * dx + dy * dy);
            double slack = _handleR * 2.4;
            if (slack < 12) slack = 12;
            if (d >= _ringR - slack && d <= _ringR + slack) return Hot.Ring;
            return Hot.None;
        }

        bool TryAngle(Point p, out double ang)
        {
            double vx = p.X - _cx;
            double vy = p.Y - _cy;
            ang = 0;
            if (vx * vx + vy * vy < 9) return false;
            ang = Math.Atan2(vx, -vy);
            if (ang < 0) ang += Tau;
            return true;
        }

        // Короткий шаг. Через 12 часов знак шага зажимает ручку у того края, откуда её вели.
        void UpdateDrag(Point p)
        {
            if (_length <= 0) return;
            double ang;
            if (!TryAngle(p, out ang)) return;
            double d = ang - _dragAngle;
            if (d > Pi) d -= Tau;
            if (d < -Pi) d += Tau;
            double next = _dragAngle + d;
            if (next < 0) next = 0;
            if (next > Tau) next = Tau;
            _dragAngle = next;
            _dragPos = next / Tau * _length;
            if (_dragPos < 0) _dragPos = 0;
            if (_dragPos > _length) _dragPos = _length;
        }

        void Build(double w, double h)
        {
            _layW = w;
            _layH = h;
            _ppd = ReadDpi();

            double k = w / 260.0;
            double kh = h / 300.0;
            if (kh < k) k = kh;
            if (k < 0.72) k = 0.72;
            if (k > 2.1) k = 2.1;

            double pad = Clamp(8 + 6 * k, 8, 26);
            _titlePx = Clamp(15 * k, 14, 34);
            _artistPx = Clamp(12 * k, 11, 22);
            _sourcePx = Clamp(10 * k, 10, 16);
            _timePx = Clamp(11.5 * k, 11, 18);
            double g = Clamp(3 * k, 2, 7);
            _titleH = _titlePx * 1.50;
            _artistH = _artistPx * 1.45;
            _sourceH = _sourcePx * 1.40;
            _timeH = _timePx * 1.45;
            double textH = _titleH + _artistH + _sourceH + _timeH + g * 3;

            _playR = Clamp(22 * k, 20, 46);
            _sideR = _playR * 0.70;
            double btnGap = Clamp(14 * k, 10, 32);
            double btnW = _sideR * 2 + btnGap + _playR * 2 + btnGap + _sideR * 2;
            double maxBtnW = w - 12;
            if (maxBtnW < 40) maxBtnW = 40;
            if (btnW > maxBtnW)
            {
                double s = maxBtnW / btnW;
                _playR *= s;
                _sideR *= s;
                btnGap *= s;
            }
            double buttonsH = _playR * 2;
            double gapCT = Clamp(10 * k, 10, 18);
            double gapTB = Clamp(8 * k, 8, 16);
            double chrome = pad + gapCT + textH + gapTB + buttonsH + pad;
            double diam = h - chrome;
            double maxDiam = w - pad * 2;
            if (maxDiam < 48) maxDiam = 48;
            if (diam > maxDiam) diam = maxDiam;
            if (diam < 48) diam = 48;

            double used = pad + diam + gapCT + textH + gapTB + buttonsH + pad;
            double extra = h - used;
            if (extra < 0) extra = 0;
            double top = pad + extra * 0.28;
            double gap1 = gapCT + extra * 0.34;
            double gap2 = gapTB + extra * 0.22;

            _cx = w * 0.5;
            double outerR = diam * 0.5;
            _cy = top + outerR;
            _handleR = Clamp(diam * 0.028, 4, 11);
            _ringThick = Clamp(diam * 0.012, 2, 4.5);
            _ringR = outerR - _handleR - 1.5;
            if (_ringR < 16) _ringR = 16;
            _coverR = _ringR * 0.58;
            if (_coverR < 8) _coverR = 8;
            double rimGap = Clamp(diam * 0.018, 3, 10);
            _rayIn = _coverR * 1.05;
            _rayOut = _ringR - _ringThick - rimGap;
            if (_rayOut < _rayIn + 3) _rayOut = _rayIn + 3;
            _rayThick = Clamp(diam * 0.013, 2, 5.2);

            double y = _cy + outerR + gap1;
            _titleY = y;
            y += _titleH + g;
            _artistY = y;
            y += _artistH + g;
            _sourceY = y;
            y += _sourceH + g;
            _timeY = y;
            y += _timeH + gap2;
            _playC = new Point(_cx, y + _playR);
            if (_playC.Y + _playR > h - 3) _playC.Y = h - 3 - _playR;
            _prevC = new Point(_cx - _playR - btnGap - _sideR, _playC.Y);
            _nextC = new Point(_cx + _playR + btnGap + _sideR, _playC.Y);
            _textL = pad;
            _textW = w - pad * 2;
            if (_textW < 20) _textW = 20;

            _ftTitle = null;
            _ftArtist = null;
            _ftSource = null;
            _ftTime = null;
            _ftOldTitle = null;
            _ftOldArtist = null;
            _ftOldSource = null;
            _textFade = 1;
            _timeKind = -1;

            RebuildArt();
            _ready = true;
        }

        void RebuildArt()
        {
            _rayBrush = FreezeRadial(false);
            _rayGlowBrush = FreezeRadial(true);
            _rayCorePen = FreezeRoundPen(_rayBrush, _rayThick);
            _rayGlowPen = FreezeRoundPen(_rayGlowBrush, _rayThick * 2.5);
            _arcBrush = FreezeArcBrush(255, 210);
            _arcGlowBrush = FreezeArcBrush(70, 46);

            _groovePen = FreezePen(MakeBrush(0x48, 0x42, 0x5C, 150), Math.Max(1, _coverR * 0.012));
            _rimPen = FreezePen(MakeBrush(0x22, 0xE6, 0xFF, 120), Math.Max(1, _coverR * 0.018));
            _trackPen = FreezePen(MakeBrush(0x2A, 0x24, 0x3A, 255), _ringThick);

            _arcWide = FreezeRoundPen(_arcGlowBrush, _ringThick * 4.4);
            _arcMid = FreezeRoundPen(_arcGlowBrush, _ringThick * 2.5);
            _arcHot = FreezeRoundPen(_arcBrush, Math.Max(1.6, _ringThick * 1.05));

            _btnPen = FreezePen(MakeBrush(0x3A, 0x32, 0x52, 255), Math.Max(1.2, _sideR * 0.08));
            _playPen = FreezePen(MakeBrush(0x22, 0xE6, 0xFF, 210), Math.Max(1.6, _playR * 0.07));
            _hoverPen = FreezePen(MakeBrush(0xFF, 0x3D, 0xA8, 230), Math.Max(1.4, _playR * 0.055));
            _handleRing = FreezePen(MakeBrush(0x22, 0xE6, 0xFF, 230), Math.Max(1.2, _handleR * 0.28));

            _clip = new EllipseGeometry(new Point(_cx, _cy), _coverR, _coverR);
            _clip.Freeze();
            double bandTop = _titleY - 3;
            double bandH = (_timeY - 1) - bandTop;
            if (bandH < 4) bandH = 4;
            _textClip = new RectangleGeometry(new Rect(_textL, bandTop, _textW, bandH));
            _textClip.Freeze();
            _fadeMask = MakeEdgeMask();

            _arcFig.StartPoint = new Point(_cx, _cy - _ringR);
            _arcSeg.Size = new Size(_ringR, _ringR);
            _arcSeg.Point = _arcFig.StartPoint;

            BuildNote();
            BuildIcons();
        }

        void BuildNote()
        {
            double s = _coverR;
            double headRx = s * 0.16;
            double headRy = s * 0.115;
            Point headC = new Point(-s * 0.03, s * 0.12);
            EllipseGeometry head = new EllipseGeometry(headC, headRx, headRy);
            head.Transform = new RotateTransform(-30, headC.X, headC.Y);

            double stemTop = -s * 0.36;
            double stemBot = headC.Y + headRy * 0.15;
            double stemX = headC.X + headRx * 0.78;
            double stemW = Math.Max(1.3, s * 0.038);
            RectangleGeometry stem = new RectangleGeometry(
                new Rect(stemX - stemW * 0.5, stemTop, stemW, Math.Max(1, stemBot - stemTop)),
                stemW * 0.25, stemW * 0.25);

            StreamGeometry flag = new StreamGeometry();
            using (StreamGeometryContext c = flag.Open())
            {
                c.BeginFigure(new Point(stemX, stemTop), true, true);
                c.BezierTo(
                    new Point(stemX + s * 0.30, stemTop + s * 0.02),
                    new Point(stemX + s * 0.32, stemTop + s * 0.20),
                    new Point(stemX + s * 0.06, stemTop + s * 0.22),
                    true, false);
                c.BezierTo(
                    new Point(stemX + s * 0.22, stemTop + s * 0.16),
                    new Point(stemX + s * 0.18, stemTop + s * 0.05),
                    new Point(stemX, stemTop + s * 0.11),
                    true, false);
            }

            // Одним контуром: у сложенных рядом фигур на стыках остаются дыры.
            Geometry note = Geometry.Combine(Geometry.Combine(head, stem, GeometryCombineMode.Union, null), flag, GeometryCombineMode.Union, null);
            Rect b = note.Bounds;
            note.Transform = new TranslateTransform(-(b.X + b.Width * 0.5), -(b.Y + b.Height * 0.5));
            note.Freeze();
            _noteGeom = note;

            StreamGeometry shine = new StreamGeometry();
            using (StreamGeometryContext c = shine.Open())
                foreach (double r in new double[] { s * 0.80, s * 0.56 })
                    for (int k = 0; k < 2; k++)
                    {
                        double a0 = k * Math.PI + 0.5, a1 = a0 + 0.75;
                        c.BeginFigure(new Point(Math.Cos(a0) * r, Math.Sin(a0) * r), false, false);
                        c.ArcTo(new Point(Math.Cos(a1) * r, Math.Sin(a1) * r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                    }
            shine.Freeze();
            _shineGeom = shine;
            Pen pen = new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x9A, 0xDC, 0xFF)), Math.Max(1.2, s * 0.022));
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
            pen.Freeze();
            _shinePen = pen;
        }

        void BuildIcons()
        {
            _playGeom = MakePlay(_playR);
            _pauseGeom = MakePause(_playR);
            _prevGeom = MakePrev(_sideR);
            Geometry nxt = _prevGeom.Clone();
            nxt.Transform = new ScaleTransform(-1, 1);
            nxt.Freeze();
            _nextGeom = nxt;
        }

        static Geometry MakePlay(double s)
        {
            double h = s * 0.34;
            double left = -s * 0.16;
            double right = s * 0.26;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(left, -h), true, true);
                c.LineTo(new Point(left, h), true, false);
                c.LineTo(new Point(right, 0), true, false);
            }
            g.Freeze();
            return g;
        }

        static Geometry MakePause(double s)
        {
            double bh = s * 0.34;
            double bw = s * 0.10;
            double gap = s * 0.09;
            double rad = bw * 0.35;
            GeometryGroup g = new GeometryGroup();
            g.Children.Add(new RectangleGeometry(new Rect(-gap - bw, -bh, bw, bh * 2), rad, rad));
            g.Children.Add(new RectangleGeometry(new Rect(gap, -bh, bw, bh * 2), rad, rad));
            g.Freeze();
            return g;
        }

        static Geometry MakePrev(double s)
        {
            double bh = s * 0.36;
            double bw = Math.Max(1.4, s * 0.11);
            double barX = -s * 0.30;
            RectangleGeometry bar = new RectangleGeometry(new Rect(barX, -bh, bw, bh * 2), bw * 0.3, bw * 0.3);
            StreamGeometry tri = new StreamGeometry();
            using (StreamGeometryContext c = tri.Open())
            {
                double tip = -s * 0.02;
                double back = s * 0.30;
                c.BeginFigure(new Point(back, -bh), true, true);
                c.LineTo(new Point(tip, 0), true, false);
                c.LineTo(new Point(back, bh), true, false);
            }
            GeometryGroup g = new GeometryGroup();
            g.Children.Add(bar);
            g.Children.Add(tri);
            g.Freeze();
            return g;
        }

        void DrawRays(DrawingContext dc)
        {
            if (_rayCorePen == null) return;
            double span = _rayOut - _rayIn;
            if (span < 1) return;
            for (int i = 0; i < RayCount; i++)
            {
                int src = i <= (RayCount / 2) ? i : RayCount - i;
                double amp = _ray[src];
                if (amp < 0.02) continue;
                double ang = i * (Tau / RayCount);
                double dx = Math.Sin(ang);
                double dy = -Math.Cos(ang);
                double len = _rayIn + span * amp;
                Point a = new Point(_cx + dx * _rayIn, _cy + dy * _rayIn);
                Point b = new Point(_cx + dx * len, _cy + dy * len);
                double op = 0.16 + 0.84 * amp;
                if (op > 1) op = 1;
                dc.PushOpacity(op);
                if (amp > 0.28 && _rayGlowPen != null) dc.DrawLine(_rayGlowPen, a, b);
                dc.DrawLine(_rayCorePen, a, b);
                dc.Pop();
            }
        }

        void DrawCovers(DrawingContext dc)
        {
            if (_clip == null) return;
            dc.PushClip(_clip);
            dc.PushTransform(_spin);
            if (_coverFade < 1)
            {
                DrawOne(dc, _oldCover);
                if (_coverFade > 0.001)
                {
                    dc.PushOpacity(_coverFade);
                    DrawOne(dc, _cover);
                    dc.Pop();
                }
            }
            else DrawOne(dc, _cover);
            dc.Pop();
            dc.Pop();
            dc.DrawEllipse(null, _rimPen, new Point(_cx, _cy), _coverR, _coverR);
        }

        void DrawOne(DrawingContext dc, ImageSource img)
        {
            if (img == null) DrawDisc(dc);
            else DrawPhoto(dc, img);
        }

        void DrawDisc(DrawingContext dc)
        {
            Point c = new Point(_cx, _cy);
            dc.DrawEllipse(_brDisc, null, c, _coverR, _coverR);
            dc.DrawEllipse(null, _groovePen, c, _coverR * 0.86, _coverR * 0.86);
            dc.DrawEllipse(null, _groovePen, c, _coverR * 0.74, _coverR * 0.74);
            dc.DrawEllipse(null, _groovePen, c, _coverR * 0.62, _coverR * 0.62);
            dc.DrawEllipse(null, _groovePen, c, _coverR * 0.50, _coverR * 0.50);
            dc.DrawEllipse(_brLabel, null, c, _coverR * 0.30, _coverR * 0.30);
            dc.PushTransform(_noteShift);
            if (_shineGeom != null) dc.DrawGeometry(null, _shinePen, _shineGeom);
            dc.PushTransform(new RotateTransform(-_angle)); // нотка стоит ровно, крутится только пластинка
            if (_noteGeom != null) dc.DrawGeometry(_noteBrush, null, _noteGeom);
            dc.Pop();
            dc.Pop();
        }

        void DrawPhoto(DrawingContext dc, ImageSource img)
        {
            try
            {
                double iw = img.Width;
                double ih = img.Height;
                if (double.IsNaN(iw) || double.IsNaN(ih) || double.IsInfinity(iw) || double.IsInfinity(ih) || iw < 1 || ih < 1)
                {
                    iw = _coverR * 2;
                    ih = _coverR * 2;
                }
                double side = _coverR * 2;
                double sc = side / iw;
                double scY = side / ih;
                if (scY > sc) sc = scY;
                double dw = iw * sc;
                double dh = ih * sc;
                dc.DrawImage(img, new Rect(_cx - dw * 0.5, _cy - dh * 0.5, dw, dh));
            }
            catch (Exception)
            {
                DrawDisc(dc);
            }
        }

        void DrawRing(DrawingContext dc)
        {
            Point c = new Point(_cx, _cy);
            dc.DrawEllipse(null, _trackPen, c, _ringR, _ringR);
            if (_empty || _length <= 0) return;

            double f = Fraction();
            if (f > 0.994)
            {
                dc.DrawEllipse(null, _arcWide, c, _ringR, _ringR);
                dc.DrawEllipse(null, _arcMid, c, _ringR, _ringR);
                dc.DrawEllipse(null, _arcHot, c, _ringR, _ringR);
            }
            else if (f > 0.0015)
            {
                double ang = f * Tau;
                _arcFig.StartPoint = new Point(_cx, _cy - _ringR);
                _arcSeg.Size = new Size(_ringR, _ringR);
                _arcSeg.IsLargeArc = f > 0.5;
                _arcSeg.Point = new Point(_cx + Math.Sin(ang) * _ringR, _cy - Math.Cos(ang) * _ringR);
                dc.DrawGeometry(null, _arcWide, _arcGeom);
                dc.DrawGeometry(null, _arcMid, _arcGeom);
                dc.DrawGeometry(null, _arcHot, _arcGeom);
            }

            double ha = f * Tau;
            Point hp = new Point(_cx + Math.Sin(ha) * _ringR, _cy - Math.Cos(ha) * _ringR);
            double hr = _handleR * (_dragging ? 1.12 : 1);
            dc.PushOpacity(0.4);
            dc.DrawEllipse(_brHandleGlow, null, hp, hr * 2.2, hr * 2.2);
            dc.Pop();
            dc.DrawEllipse(_brHandleGlow, null, hp, hr * 1.45, hr * 1.45);
            dc.DrawEllipse(_brHandle, _handleRing, hp, hr, hr);
            dc.DrawEllipse(_brHandleDot, null, hp, hr * 0.38, hr * 0.38);
        }

        void DrawLabels(DrawingContext dc)
        {
            EnsureText();
            if (_textClip != null) dc.PushClip(_textClip);
            if (_fadeMask != null) dc.PushOpacityMask(_fadeMask);

            bool fading = _textFade < 1;
            bool hasOld = _ftOldTitle != null || _ftOldArtist != null || _ftOldSource != null;
            if (fading && hasOld)
            {
                // Сначала гаснет прежнее, потом проступает новое: строки не накладываются.
                dc.PushOpacity(Math.Max(0, 1 - 2 * _textFade));
                DrawSlide(dc, _ftOldTitle, _titleY, false);
                DrawSlide(dc, _ftOldArtist, _artistY, false);
                DrawSlide(dc, _ftOldSource, _sourceY, false);
                dc.Pop();
            }
            if (fading) dc.PushOpacity(hasOld ? Math.Max(0, 2 * _textFade - 1) : _textFade);
            DrawSlide(dc, _ftTitle, _titleY, true);
            DrawSlide(dc, _ftArtist, _artistY, true);
            DrawSlide(dc, _ftSource, _sourceY, true);
            if (fading) dc.Pop();

            if (_fadeMask != null) dc.Pop();
            if (_textClip != null) dc.Pop();

            DrawSlide(dc, _ftTime, _timeY, false);
            if (!_hooked && TextOverflow()) Arm();
        }

        void DrawSlide(DrawingContext dc, FormattedText ft, double y, bool allow)
        {
            if (ft == null) return;
            string text = ft.Text;
            if (text == null || text.Length == 0) return;
            double tw = ft.Width;
            if (double.IsNaN(tw) || double.IsInfinity(tw)) return;
            double x;
            if (!allow || _textFade < 1 || tw <= _textW + 1)
                x = _textL + (_textW - tw) * 0.5;
            else
                x = _textL - SlideOf(tw - _textW);
            dc.DrawText(ft, new Point(x, y));
        }

        // Туда и обратно, с паузой у каждого края.
        double SlideOf(double overflow)
        {
            if (overflow < 0) overflow = 0;
            double speed = 32;
            double travel = overflow / speed;
            if (travel < 0.35) travel = 0.35;
            double pause = 1.15;
            double cycle = pause + travel + pause + travel;
            double t = _marq % cycle;
            if (t < 0) t += cycle;
            if (t < pause) return 0;
            if (t < pause + travel) return overflow * Smooth((t - pause) / travel);
            if (t < pause + travel + pause) return overflow;
            return overflow * (1 - Smooth((t - pause - travel - pause) / travel));
        }

        void DrawButtons(DrawingContext dc)
        {
            DrawButton(dc, _xfPrev, _sideR, false, _canPrev, _hPrev, _prevGeom);
            DrawButton(dc, _xfNext, _sideR, false, _canNext, _hNext, _nextGeom);
            DrawMorph(dc);
        }

        void DrawMorph(DrawingContext dc)
        {
            dc.PushOpacity(1);
            dc.PushTransform(_xfPlay);
            dc.DrawEllipse(_brBtnPlay, _playPen, new Point(0, 0), _playR, _playR);
            if (_hPlay > 0.01)
            {
                dc.PushOpacity(_hPlay);
                dc.DrawEllipse(null, _hoverPen, new Point(0, 0), _playR, _playR);
                dc.Pop();
            }
            double playOp = 1 - _morph;
            double pauseOp = _morph;
            if (playOp > 0.01 && _playGeom != null)
            {
                dc.PushOpacity(playOp);
                dc.DrawGeometry(_brIcon, null, _playGeom);
                dc.Pop();
            }
            if (pauseOp > 0.01 && _pauseGeom != null)
            {
                dc.PushOpacity(pauseOp);
                dc.DrawGeometry(_brIcon, null, _pauseGeom);
                dc.Pop();
            }
            dc.Pop();
            dc.Pop();
        }

        void DrawButton(DrawingContext dc, Transform xf, double r, bool play, bool enabled, double hover, Geometry icon)
        {
            dc.PushOpacity(enabled ? 1 : 0.34);
            dc.PushTransform(xf);
            dc.DrawEllipse(play ? _brBtnPlay : _brBtn, play ? _playPen : _btnPen, new Point(0, 0), r, r);
            if (hover > 0.01)
            {
                dc.PushOpacity(hover);
                dc.DrawEllipse(null, _hoverPen, new Point(0, 0), r, r);
                dc.Pop();
            }
            if (icon != null)
                dc.DrawGeometry(enabled ? _brIcon : _brIconDim, null, icon);
            dc.Pop();
            dc.Pop();
        }

        void EnsureText()
        {
            if (_ftTitle == null) _ftTitle = MakeFt(_title, _faceTitle, _titlePx, _brTitle);
            if (_ftArtist == null) _ftArtist = MakeFt(_artist, _faceBody, _artistPx, _brArtist);
            if (_ftSource == null) _ftSource = MakeFt(_source, _faceBody, _sourcePx, _brSource);

            int kind;
            int shown;
            int total;
            TimeParts(out kind, out shown, out total);
            if (kind != _timeKind || shown != _shownSec || total != _lenSec || _ftTime == null)
            {
                _timeKind = kind;
                _shownSec = shown;
                _lenSec = total;
                _ftTime = MakeFt(TimeText(kind, shown, total), _faceBody, _timePx, _brTime);
            }
        }

        FormattedText MakeFt(string text, Typeface face, double size, Brush brush)
        {
            if (text == null) text = "";
            if (size < 1) size = 1;
            if (brush == null) brush = _brTitle;
            double ppd = _ppd;
            if (ppd < 0.5 || double.IsNaN(ppd)) ppd = 1;
            FormattedText ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, ppd);
            ft.Trimming = TextTrimming.None;
            return ft;
        }

        void TimeParts(out int kind, out int shown, out int total)
        {
            shown = 0;
            total = 0;
            if (_empty)
            {
                kind = 0;
                return;
            }
            if (_length <= 0)
            {
                kind = 1;
                return;
            }
            kind = 2;
            shown = Sec(Shown());
            total = Sec(_length);
        }

        static string TimeText(int kind, int shown, int total)
        {
            if (kind == 1) return "Эфир";
            if (kind != 2) return "";
            return Fmt(shown) + " / " + Fmt(total);
        }

        static int Sec(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) return 0;
            if (v > 3599999) v = 3599999;
            return (int)Math.Floor(v + 1e-6);
        }

        static string Fmt(int sec)
        {
            if (sec < 0) sec = 0;
            int h = sec / 3600;
            int m = (sec / 60) % 60;
            int s = sec % 60;
            if (h > 0) return h.ToString() + ":" + Two(m) + ":" + Two(s);
            return m.ToString() + ":" + Two(s);
        }

        static string Two(int n)
        {
            if (n < 0) n = 0;
            if (n < 10) return "0" + n.ToString();
            return n.ToString();
        }

        string Speak()
        {
            string t = _title == null ? "" : _title;
            string a = _artist == null ? "" : _artist;
            if (t.Length == 0 && a.Length == 0) return "";
            if (t.Length == 0) return a;
            if (a.Length == 0) return t;
            return t + ", " + a;
        }

        void ApplyButtonXf(ScaleTransform sc, TranslateTransform tr, Point c, double press)
        {
            double z = 1 - 0.08 * press;
            sc.ScaleX = z;
            sc.ScaleY = z;
            tr.X = c.X;
            tr.Y = c.Y;
        }

        double ReadDpi()
        {
            try
            {
                DpiScale scale = VisualTreeHelper.GetDpi(this);
                double d = scale.PixelsPerDip;
                if (d > 0.25 && d < 8 && !double.IsNaN(d) && !double.IsInfinity(d)) return d;
            }
            catch (Exception)
            {
            }
            return 1;
        }

        RadialGradientBrush FreezeRadial(bool glow)
        {
            RadialGradientBrush b = new RadialGradientBrush();
            b.MappingMode = BrushMappingMode.Absolute;
            b.Center = new Point(_cx, _cy);
            b.GradientOrigin = new Point(_cx, _cy);
            b.RadiusX = _rayOut;
            b.RadiusY = _rayOut;
            Color cyan = Hue.Rgb(0x22, 0xE6, 0xFF);
            Color pink = Hue.Rgb(0xFF, 0x3D, 0xA8);
            byte a0 = glow ? (byte)70 : (byte)255;
            byte a1 = glow ? (byte)40 : (byte)255;
            double stop = _rayOut > 1 ? _rayIn / _rayOut : 0;
            if (stop < 0) stop = 0;
            if (stop > 0.85) stop = 0.85;
            b.GradientStops.Add(new GradientStop(Color.FromArgb(a0, cyan.R, cyan.G, cyan.B), stop));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(a1, pink.R, pink.G, pink.B), 1));
            b.Freeze();
            return b;
        }

        LinearGradientBrush FreezeArcBrush(byte aCyan, byte aPink)
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.MappingMode = BrushMappingMode.Absolute;
            b.StartPoint = new Point(_cx, _cy - _ringR);
            b.EndPoint = new Point(_cx, _cy + _ringR);
            Color cyan = Hue.Rgb(0x22, 0xE6, 0xFF);
            Color pink = Hue.Rgb(0xFF, 0x3D, 0xA8);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(aCyan, cyan.R, cyan.G, cyan.B), 0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(aPink, pink.R, pink.G, pink.B), 1));
            b.Freeze();
            return b;
        }

        LinearGradientBrush MakeEdgeMask()
        {
            double fade = _textW * 0.07;
            if (fade < 12) fade = 12;
            if (fade > 40) fade = 40;
            double u = fade / _textW;
            if (u > 0.28) u = 0.28;
            Color white = Hue.Rgb(255, 255, 255);
            Color clear = Color.FromArgb(0, white.R, white.G, white.B);
            Color solid = Color.FromArgb(255, white.R, white.G, white.B);
            LinearGradientBrush m = new LinearGradientBrush();
            m.MappingMode = BrushMappingMode.Absolute;
            m.StartPoint = new Point(_textL, 0);
            m.EndPoint = new Point(_textL + _textW, 0);
            m.GradientStops.Add(new GradientStop(clear, 0));
            m.GradientStops.Add(new GradientStop(solid, u));
            m.GradientStops.Add(new GradientStop(solid, 1 - u));
            m.GradientStops.Add(new GradientStop(clear, 1));
            m.Freeze();
            return m;
        }

        static LinearGradientBrush FreezeRamp(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2, bool vertical)
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = vertical ? new Point(0, 1) : new Point(1, 1);
            b.GradientStops.Add(new GradientStop(Hue.Rgb(r1, g1, b1), 0));
            b.GradientStops.Add(new GradientStop(Hue.Rgb(r2, g2, b2), 1));
            b.Freeze();
            return b;
        }

        static SolidColorBrush FreezeSolid(byte r, byte g, byte b, byte a)
        {
            SolidColorBrush brush = MakeBrush(r, g, b, a);
            return brush;
        }

        static SolidColorBrush MakeBrush(byte r, byte g, byte b, byte a)
        {
            Color c = Hue.Rgb(r, g, b);
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            brush.Freeze();
            return brush;
        }

        static Pen FreezePen(Brush brush, double thickness)
        {
            if (thickness < 0.5) thickness = 0.5;
            Pen pen = new Pen(brush, thickness);
            if (pen.CanFreeze) pen.Freeze();
            return pen;
        }

        static Pen FreezeRoundPen(Brush brush, double thickness)
        {
            if (thickness < 0.5) thickness = 0.5;
            Pen pen = new Pen(brush, thickness);
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            pen.LineJoin = PenLineJoin.Round;
            if (pen.CanFreeze) pen.Freeze();
            return pen;
        }

        static bool Ease(ref double v, double goal, double dt, double tau)
        {
            if (v == goal) return false;
            if (tau < 0.01) tau = 0.01;
            double n = v + (goal - v) * (1 - Math.Exp(-dt / tau));
            if (Math.Abs(n - goal) < 0.0035) n = goal;
            if (double.IsNaN(n) || double.IsInfinity(n)) n = goal;
            v = n;
            return true;
        }

        static double Smooth(double u)
        {
            if (u < 0) u = 0;
            if (u > 1) u = 1;
            return u * u * (3 - 2 * u);
        }

        static double Clamp(double v, double a, double b)
        {
            if (v < a) return a;
            if (v > b) return b;
            return v;
        }

        static double San(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) return 0;
            return v;
        }

        static string Clean(string s)
        {
            if (s == null) return "";
            return s.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }

        static double Dist2(Point a, Point b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }

        // Имя «Плеер», текст «название, исполнитель».
        sealed class PlayerPeer : FrameworkElementAutomationPeer
        {
            readonly PlayerView _owner;

            public PlayerPeer(PlayerView owner) : base(owner)
            {
                _owner = owner;
            }

            protected override string GetNameCore()
            {
                string s = _owner.Speak(); return s.Length > 0 ? "Плеер: " + s : "Плеер";
            }

            protected override string GetClassNameCore()
            {
                return "PlayerView";
            }

            protected override AutomationControlType GetAutomationControlTypeCore()
            {
                return AutomationControlType.Custom;
            }

            protected override string GetHelpTextCore()
            {
                return _owner.Speak();
            }

            protected override string GetItemStatusCore()
            {
                return _owner.Speak();
            }
        }
    }
}
