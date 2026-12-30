using System;
using System.Collections.Generic;

namespace NeoRing
{
    // Игрок машет телефоном. Ракетка сама встаёт в удобную точку, рисует другой файл.
    class TennisGame
    {
        public Phase Phase;
        public int Mine, Yours;
        public bool MyServe;
        public string Say;
        public P3 Ball, BallSpeed, Spin;
        public bool BallShown;
        public List<P3> Trail;
        public Bat Me, Foe;
        public double Rally1;
        public double Hint;
        public event Action<string, double> Sound;

        const double G = 9.81;
        const double Hdt = 1.0 / 240.0;
        const double DragK = 0.11;     // a = -DragK |v| v
        const double MagK = 0.0024;    // a = MagK (spin × v)
        const double SpinDamp = 0.30;
        const double ETable = 0.89;
        const double MuTable = 0.27;
        const double EFloor = 0.42;
        const double MuFloor = 0.62;
        const double PredMax = 3.0;

        static readonly P3 HomeMe = new P3(0.25, 1.0, 1.65);
        static readonly P3 HomeFoe = new P3(-0.25, 1.0, -1.65);

        int level, to, servesLeft;
        Random rng;
        P3 meBase, foeBase, meAim, foeAim, foeBadAim, foeAnimDir;
        double pause, serveClock, foeReact, arm, foeAnim, tossY;
        int striker, bounces, bounceSide, tossOwner, foeKind, token, sweetTok;
        bool flightLive, wasServe, clippedNet, blockDone, swingGate, swingUsed;
        bool foeSkip, foeBad, serveHeld, haveSweet;
        P3 sweet;
        BallFly fly;
        StepOut info;

        public TennisGame(int level, int to)
        {
            if (level < 0) level = 0;
            if (level > 2) level = 2;
            this.level = level;
            if (to < 1) to = 1;
            this.to = to;
            rng = new Random();
            Trail = new List<P3>();
            Me = new Bat();
            Foe = new Bat();
            fly = new BallFly();
            info = new StepOut();
            Again();
        }

        int lets;
        public void Again()
        {
            Mine = 0;
            lets = 0;
            Yours = 0;
            MyServe = true;
            servesLeft = (to - 1 <= 0) ? 1 : 2;
            meBase = HomeMe;
            foeBase = HomeFoe;
            meAim = HomeMe;
            foeAim = HomeFoe;
            foeBadAim = HomeFoe;
            foeAnimDir = new P3(0, 0, 1);
            Me.At = HomeMe;
            Me.Face = new P3(0, 0, -1);
            Me.Up = new P3(0, 1, 0);
            Me.Speed = new P3(0, 0, 0);
            Me.Swing = 0;
            Foe.At = HomeFoe;
            Foe.Face = new P3(0, 0, 1);
            Foe.Up = new P3(0, 1, 0);
            Foe.Speed = new P3(0, 0, 0);
            Foe.Swing = 0;
            pause = 0;
            serveClock = 0;
            foeReact = 0;
            arm = 0;
            foeAnim = 0;
            tossY = 1;
            striker = 0;
            bounces = 0;
            bounceSide = 0;
            tossOwner = 0;
            foeKind = 0;
            flightLive = false;
            wasServe = false;
            clippedNet = false;
            blockDone = false;
            swingGate = false;
            swingUsed = false;
            foeSkip = false;
            foeBad = false;
            serveHeld = false;
            haveSweet = false;
            token = 0;
            sweetTok = -1;
            sweet = HomeMe;
            Rally1 = 0;
            Hint = 0;
            BallSpeed = new P3(0, 0, 0);
            Spin = new P3(0, 0, 0);
            BallShown = true;
            Phase = WaitPhase();
            Say = "Ваша подача";
            Ball = HomeMe + new P3(0, 0.05, -0.16);
            Trail.Clear();
            Trail.Add(Ball);
        }

        static Phase WaitPhase() { return Phase.Wait; }

        public void Step(double dt, Grip h)
        {
            if (h == null) h = new Grip();
            if (double.IsNaN(dt) || double.IsInfinity(dt) || dt < 0) dt = 0;
            if (dt > 0.1) dt = 0.1;
            if (!h.Serve) serveHeld = false;
            PrepareAims();
            if (dt <= 0)
            {
                ApplyPlayer(h, 0);
                ApplyFoe(0);
                UpdateHint();
                BallShown = true;
                return;
            }
            double left = dt;
            while (left > 1e-8)
            {
                double s = left > Hdt ? Hdt : left;
                Sub(s, h);
                left -= s;
            }
            UpdateHint();
            Trail.Add(Ball);
            while (Trail.Count > 14) Trail.RemoveAt(0);
            if (Bad(Ball)) Ball = new P3(0.2, 1.0, 1.4);
            if (Bad(BallSpeed)) BallSpeed = new P3(0, 0, 0);
            if (Bad(Spin)) Spin = new P3(0, 0, 0);
            BallShown = true;
        }

        void Sub(double dt, Grip h)
        {
            if (Phase == Phase.Point)
            {
                pause -= dt;
                if (pause <= 0) EnterWait();
            }
            if (Phase == Phase.Over)
            {
                ApplyPlayer(h, dt);
                ApplyFoe(dt);
                return;
            }

            bool airborne = Phase == Phase.Toss || Phase == Phase.Rally || Phase == Phase.Point;
            if (airborne)
            {
                fly.P = Ball;
                fly.V = BallSpeed;
                fly.W = Spin;
                fly.Advance(dt, info);
                Ball = fly.P;
                BallSpeed = fly.V;
                Spin = fly.W;
                if (info.table) OnTable();
                if (info.net && Phase != Phase.Point && Phase != Phase.Over) OnNet();
                if (info.floor && Phase != Phase.Over) OnFloor();
            }

            if (Phase == Phase.Toss)
            {
                double y = Ball.Y - 0.02;
                if (y < 0.75) y = 0.75;
                if (y > 1.55) y = 1.55;
                if (tossOwner == 1) meAim = new P3(Ball.X, y, Ball.Z + 0.12);
                else if (tossOwner == -1) foeAim = new P3(Ball.X, y, Ball.Z - 0.12);
            }

            ApplyPlayer(h, dt);
            ApplyFoe(dt);

            if (Phase == Phase.Wait)
            {
                StickBall();
                MaybeToss(h);
            }
            MaybePlayerHit(h);
            MaybeFoeHit();

            if (Phase == Phase.Toss && !flightLive && BallSpeed.Y <= 0 && Ball.Y <= tossY + 0.02)
                CancelToss();

            if (arm > 0) arm -= dt;
            if (foeReact > 0) foeReact -= dt;
            if (Phase == Phase.Wait && !MyServe) serveClock += dt;
        }

        void PrepareAims()
        {
            bool chaseMe = Phase == Phase.Rally && flightLive && striker < 0;
            if (chaseMe)
            {
                P3 pt;
                double when;
                if (Predict(true, out pt, out when))
                {
                    // Пока мяч ещё не дошёл, цель уточняется. Потом держим точку, чтобы был ранний и поздний удар.
                    if (sweetTok != token || when > 0.1)
                    {
                        sweet = pt;
                        sweetTok = token;
                        haveSweet = true;
                    }
                    if (haveSweet && sweetTok == token) meAim = sweet;
                    else meAim = pt;
                }
                else meAim = Fallback(true);
                double x = Clamp(meAim.X, -1.15, 1.15);
                double y = Clamp(meAim.Y, 0.85, 1.25);
                double z = Clamp(meAim.Z, 1.45, 1.9);
                meAim = new P3(x, y, z);
            }
            else if (!(Phase == Phase.Toss && tossOwner == 1))
                meAim = HomeMe;

            bool incoming = Phase == Phase.Rally && flightLive && striker > 0;
            if (Phase == Phase.Toss && tossOwner == -1)
                return;
            if (incoming && foeReact <= 0 && foeSkip)
                foeAim = foeBadAim;
            else if (incoming && foeReact <= 0 && !foeSkip)
            {
                P3 pt;
                double when;
                if (Predict(false, out pt, out when)) foeAim = pt;
                else foeAim = Fallback(false);
                double x = Clamp(foeAim.X, -1.2, 1.2);
                double y = Clamp(foeAim.Y, 0.8, 1.35);
                double z = Clamp(foeAim.Z, -1.9, -0.35);
                foeAim = new P3(x, y, z);
            }
            else if (!incoming)
                foeAim = HomeFoe;
        }

        void ApplyPlayer(Grip h, double dt)
        {
            P3 face = h.Face;
            if (!Bad(face) && face.Length > 1e-6)
            {
                P3 f = face * (1.0 / face.Length);
                P3 u = h.Up;
                if (Bad(u) || u.Length < 1e-6) u = new P3(0, 1, 0);
                else u = u * (1.0 / u.Length);
                P3 u2 = u - f * u.Dot(f);
                if (u2.Length < 1e-6)
                {
                    P3 tmp = Math.Abs(f.Y) < 0.8 ? new P3(0, 1, 0) : new P3(1, 0, 0);
                    u2 = tmp - f * tmp.Dot(f);
                }
                Me.Face = f;
                Me.Up = SafeUnit(u2, new P3(0, 1, 0));
            }
            if (h.Mouse) { Hand(h, dt); return; }
            MoveToward(ref meBase, meAim, 4.0, dt);
            P3 swing = h.Speed;
            if (Bad(swing)) swing = new P3(0, 0, 0);
            double sp = swing.Length;
            P3 shift = new P3(0, 0, 0);
            if (sp > 1e-6)
            {
                double mag = sp * 0.045;
                if (mag > 0.25) mag = 0.25;
                shift = swing * (mag / sp);
            }
            Me.At = meBase + shift;
            Me.Speed = swing;
            Me.Swing = sp;
        }

        // Игра с компьютера: ракетка идёт за мышью влево и вправо, а к высоте мяча подстраивается сама.
        double meAnim;
        double Reach { get { return level == 0 ? 0.30 : level == 1 ? 0.22 : 0.17; } }
        void Hand(Grip h, double dt)
        {
            P3 want = Bad(h.Hold) ? HomeMe : h.Hold;
            double wide = Phase == Phase.Wait && MyServe ? 0.7 : 1.3;
            want = new P3(Clamp(want.X, -wide, wide), Clamp(want.Y, 0.86, 1.45), meAim.Z);
            if (Phase == Phase.Toss && tossOwner == 1) want = meAim;
            else if (Phase == Phase.Rally && flightLive && striker < 0 && Math.Abs(Ball.X - want.X) < Reach * 1.6)
            {
                double near = 1.0 - Clamp(Eta() / 0.3, 0, 1);
                want.Y = want.Y + (Clamp(Ball.Y, 0.8, 1.6) - want.Y) * near;
            }
            meBase = meBase + (want - meBase) * (1.0 - Math.Exp(-dt * 32.0));
            if (Bad(meBase)) meBase = HomeMe;
            if (meAnim > 0) meAnim = Math.Max(0, meAnim - dt);
            Me.At = meBase + new P3(0, 0.04, -0.18) * (meAnim / 0.14);
            Me.Speed = new P3(0, 0, -5.0 * meAnim / 0.14);
            Me.Swing = Me.Speed.Length;
        }

        void MouseHit(Grip h)
        {
            if (!CanTouch() || Phase == Phase.Wait) return;
            double off = 0;
            if (Phase == Phase.Toss) { if (BallSpeed.Y >= 0 || Ball.Y > tossY + 0.17) return; }
            else
            {
                double e = Eta();
                off = Ball.X - Me.At.X;
                if (IsVolley() || e > 0.012 || e < -0.1 || Math.Abs(off) > Reach) return;
            }
            // Сторону выбирают ведением мыши и тем, каким краем ракетки встретили мяч.
            P3 s = Bad(h.Speed) ? new P3(0, 0, 0) : h.Speed;
            meAnim = 0.14;
            PlayerStroke(false, new P3(Clamp(s.X, -3, 3) + off / Reach * 1.2, 1.8 + Clamp(s.Y * 0.3, -0.8, 1.4), h.Hard ? -7.4 : -5.5));
        }

        void ApplyFoe(double dt)
        {
            MoveToward(ref foeBase, foeAim, FoeSpeed(), dt);
            P3 look = new P3(Ball.X - foeBase.X, (Ball.Y - foeBase.Y) * 0.3, 1.3);
            if (look.Z < 0.4) look.Z = 0.4;
            look.Y -= 0.25 + (foeAnim > 0 ? 0.3 * foeAnim / 0.12 : 0); // соперник тоже накрывает мяч
            Foe.Face = SafeUnit(look, new P3(0, 0, 1));
            P3 up = new P3(0, 1, 0) - Foe.Face * Foe.Face.Y;
            up = up + new P3(Clamp(foeBase.X * 1.1, -1.2, 1.2), 0, 0); // и заваливает ракетку в сторону мяча
            up = up - Foe.Face * up.Dot(Foe.Face);
            Foe.Up = SafeUnit(up, new P3(0, 1, 0));
            P3 off = new P3(0, 0, 0);
            if (foeAnim > 0)
            {
                foeAnim -= dt;
                if (foeAnim < 0) foeAnim = 0;
                double k = foeAnim / 0.12;
                Foe.Speed = foeAnimDir * (6.5 * k);
                off = foeAnimDir * (0.16 * k);
            }
            else Foe.Speed = new P3(0, 0, 0);
            Foe.Swing = Foe.Speed.Length;
            Foe.At = foeBase + off;
            if (Bad(Foe.At)) Foe.At = HomeFoe;
        }

        static void MoveToward(ref P3 pos, P3 aim, double cap, double dt)
        {
            P3 d = aim - pos;
            double dl = d.Length;
            if (dl < 1e-7 || dt <= 0) return;
            if (Bad(d)) return;
            double spd = dl * 5.0;
            if (spd > cap) spd = cap;
            double step = spd * dt;
            if (step > dl) step = dl;
            pos = pos + d * (step / dl);
            if (Bad(pos)) pos = aim;
        }

        void StickBall()
        {
            Bat b = MyServe ? Me : Foe;
            P3 fallback = MyServe ? new P3(0, 0, -1) : new P3(0, 0, 1);
            P3 f = SafeUnit(b.Face, fallback);
            Ball = b.At + f * (Bat.R + Table.Ball + 0.02) + new P3(0, 0.03, 0);
            if (Ball.Y < Table.Ball) Ball.Y = Table.Ball;
            BallSpeed = new P3(0, 0, 0);
            Spin = new P3(0, 0, 0);
            if (Bad(Ball)) Ball = MyServe ? new P3(0.25, 1.05, 1.5) : new P3(-0.25, 1.05, -1.5);
        }

        void MaybeToss(Grip h)
        {
            if (Phase != Phase.Wait) return;
            if (MyServe)
            {
                P3 s = h.Speed;
                if (Bad(s)) s = new P3(0, 0, 0);
                double sp = s.Length;
                bool forward = sp > 1.2 && -s.Z > 0.4;
                bool up = s.Y > 1.05 && s.Y > Math.Abs(s.X) && s.Y > Math.Abs(s.Z);
                if (!forward && h.Serve && !serveHeld)
                {
                    serveHeld = true;
                    StartToss(1);
                }
                else if (!forward && up) StartToss(1);
            }
            else if (serveClock >= 1.2) StartToss(-1);
        }

        void StartToss(int who)
        {
            tossOwner = who;
            Phase = Phase.Toss;
            flightLive = false;
            double up = Math.Sqrt(2.0 * G * 0.35);
            BallSpeed = new P3(0, up, 0);
            Spin = new P3(0, 0, 0);
            tossY = Ball.Y;
            if (double.IsNaN(tossY) || double.IsInfinity(tossY)) tossY = 1.0;
        }

        void CancelToss()
        {
            flightLive = false;
            tossOwner = 0;
            Phase = Phase.Wait;
            BallSpeed = new P3(0, 0, 0);
            Spin = new P3(0, 0, 0);
            if (MyServe) Say = "Ваша подача";
            else
            {
                Say = "";
                serveClock = 0.4; // соперник пробует ещё раз, без очка
            }
        }

        void MaybePlayerHit(Grip h)
        {
            if (Phase == Phase.Over || Phase == Phase.Point) return;
            if (arm > 0) return;
            if (h.Mouse) { MouseHit(h); return; }
            P3 spv = h.Speed;
            if (Bad(spv)) spv = new P3(0, 0, 0);
            double sp = spv.Length;
            bool swinging = sp > 1.2 && -spv.Z > 0.4;
            if (swingGate)
            {
                if (sp < 0.65 || -spv.Z < 0.12)
                {
                    swingGate = false;
                    swingUsed = false;
                }
            }
            else if (swinging)
            {
                swingGate = true;
                swingUsed = false;
            }
            double dist = (Ball - Me.At).Length;
            if (double.IsNaN(dist)) return;
            double reach = level == 0 ? 0.42 : 0.33;
            if (swingGate && !swingUsed && dist <= reach && CanTouch())
            {
                swingUsed = true;
                if (IsVolley())
                {
                    GivePoint(false, "Очко!");
                    return;
                }
                PlayerStroke(false, spv);
                return;
            }
            // Лёгкий уровень: неподвижная ракетка лицом к мячу чуть отбивает.
            if (level == 0 && !swingGate && !blockDone && !IsVolley() && CanTouch() && Phase == Phase.Rally)
            {
                double e = Eta();
                if (e <= 0.04 && e >= -0.06 && dist < 0.30 && dist > 1e-6 && sp < 0.8)
                {
                    P3 to = (Ball - Me.At) * (1.0 / dist);
                    if (Me.Face.Dot(to) > 0.5)
                    {
                        blockDone = true;
                        PlayerStroke(true, spv);
                    }
                }
            }
        }

        bool CanTouch()
        {
            if (Phase == Phase.Wait && MyServe) return true;
            if (Phase == Phase.Toss && tossOwner == 1) return true;
            if (Phase == Phase.Rally && flightLive && striker < 0) return true;
            return false;
        }

        bool IsVolley()
        {
            if (Phase != Phase.Rally) return false;
            if (!flightLive || striker >= 0) return false;
            if (wasServe) return true;
            if (bounces < 1 || bounceSide <= 0) return true;
            return false;
        }

        void MaybeFoeHit()
        {
            if (Phase == Phase.Toss && tossOwner == -1 && BallSpeed.Y < 0.4 && Ball.Y > tossY + 0.16)
            {
                FoeServe();
                return;
            }
            if (Phase != Phase.Rally || !flightLive || striker != 1 || wasServe) return;
            if (foeSkip || arm > 0) return;
            if (bounces != 1 || bounceSide >= 0) return;
            double dx = Ball.X - foeBase.X;
            double dy = Ball.Y - foeBase.Y;
            double dz = Ball.Z - foeBase.Z;
            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            bool plane = Ball.Z < foeBase.Z + 0.12 && Ball.Z > foeBase.Z - 0.3
                && Math.Abs(dx) < 0.4 && Ball.Y > 0.65 && Ball.Y < 1.5;
            if (dist < 0.32 || plane) FoeRallyHit();
        }

        void PlayerStroke(bool block, P3 swing)
        {
            bool serve = Phase == Phase.Wait || Phase == Phase.Toss;
            P3 vel;
            P3 spin;
            Stroke(Me.Face, swing, block, out vel, out spin);
            if (serve && spin.Length > 50) spin = spin * (50.0 / spin.Length); // с бешеным вращением подача уходит в сетку
            P3 helpV = HelpVelocity(serve, spin, vel);
            double mix = block ? 0.9 : serve ? 1 : HelpOf(); // подачу считаем точно: взмах выбирает её силу и сторону
            P3 v = vel * (1.0 - mix) + helpV * mix;
            if (!block && !serve)
            {
                double e = Eta();
                if (e > 0.30) e = 0.30;
                if (e < -0.30) e = -0.30;
                double side = e / 0.12; // >0 рано: влево
                if (side > 1) side = 1;
                if (side < -1) side = -1;
                side *= level <= 0 ? 0.12 : level == 1 ? 0.3 : 0.5; // чем легче уровень, тем меньше наказывает неточный момент
                double sp = swing.Length;
                v.X = v.X - side * (0.95 + 0.06 * sp);
                double weak = 1.0 - 0.48 * Math.Abs(side);
                if (weak < 0.35) weak = 0.35;
                v = v * weak;
                // Слишком сильный наклон, как в жизни: закрытая уводит мяч в сетку, открытая за стол. На лёгком уровне это прощается.
                // Закрытый удар с подкруткой сам ныряет вниз, поэтому рука ведёт его чуть выше.
                double lay = Lay(), over = Math.Abs(lay) - 0.5;
                if (lay < 0 && level > 0) v.Y = v.Y + Math.Min(0.5, -lay) * (level == 1 ? 0.6 : 1.1);
                if (over > 0 && level > 0) v.Y = v.Y + Math.Sign(lay) * over * (level == 1 ? 2.2 : 3.6);
            }
            if (Bad(v) || v.Length < 0.4) v = SafeUnit(Me.Face, new P3(0, 0, -1)) * 4.0;
            if (v.Length > 22) v = v * (22.0 / v.Length);
            BallSpeed = v;
            Spin = spin;
            if (Bad(Spin)) Spin = new P3(0, 0, 0);
            BeginFlight(1);
            Snd("bat", Clamp01(block ? 0.28 : swing.Length / 8.0));
        }

        void FoeRallyHit()
        {
            P3 spin;
            P3 v = FoePlan(out spin);
            if (Bad(v) || v.Length < 0.3) v = new P3(0, 1.1, 4.2);
            if (v.Z < 0.6) v.Z = 0.6;
            if (v.Length > 24) v = v * (24.0 / v.Length);
            BallSpeed = v;
            Spin = spin;
            BeginFlight(-1);
            Snd("bat", Clamp01(v.Length / 10.0));
            foeAnim = 0.12;
            foeAnimDir = SafeUnit(v, new P3(0, 0, 1));
        }

        void FoeServe()
        {
            double p = ErrOf() * 0.45;
            bool bad = rng.NextDouble() < p;
            int kind = rng.Next(3);
            double aimX = (rng.NextDouble() - 0.5) * 0.7;
            double aimZ = 0.4 + rng.NextDouble() * 0.65;
            P3 spin = new P3(40, 0, 0);
            P3 v;
            if (bad && kind == 1)
                v = SolveFlight(Ball, new P3(Clamp(aimX, -0.3, 0.3), Table.High + 0.05, 0), spin, 0.36);
            else if (bad && kind == 2)
            {
                v = PlanServe(Ball, -1, aimX, 1.85, spin);
                v = v * 1.2;
            }
            else if (bad)
                v = PlanServe(Ball, -1, aimX > 0 ? 1.15 : -1.15, aimZ, spin);
            else
                v = PlanServe(Ball, -1, aimX, aimZ, spin);
            if (Bad(v) || v.Length < 0.3) v = new P3(aimX * 0.3, 1.2, 3.2);
            if (v.Z < 0.9) v.Z = 0.9;
            if (v.Length > 22) v = v * (22.0 / v.Length);
            BallSpeed = v;
            Spin = spin;
            BeginFlight(-1);
            Snd("bat", 0.42);
            foeAnim = 0.12;
            foeAnimDir = SafeUnit(v, new P3(0, 0, 1));
        }

        // Отражение от резины, смешанное со взмахом. Вверх — верхнее вращение (ось x < 0 при полёте к −z).
        void Stroke(P3 face, P3 swing, bool block, out P3 vel, out P3 spin)
        {
            P3 n = SafeUnit(face, new P3(0, 0, -1));
            if (Bad(swing)) swing = new P3(0, 0, 0);
            double sp = swing.Length;
            P3 swDir = sp < 1e-6 ? n : swing * (1.0 / sp);
            P3 inc = BallSpeed;
            if (Bad(inc)) inc = new P3(0, 0, 0);
            double vn = inc.Dot(n);
            P3 reflV = inc - n * (2.0 * vn);
            P3 refl = reflV.Length < 0.2 ? n : SafeUnit(reflV, n);
            double swingW = block ? 0.18 : 0.58;
            P3 dir = SafeUnit(refl * (1.0 - swingW) + swDir * swingW, n);
            double power = block ? 3.5 : (3.1 + sp * 1.12);
            if (power > 15) power = 15;
            vel = dir * power;
            P3 tang = swing - n * swing.Dot(n);
            spin = tang.Cross(n) * (block ? 16.0 : 38.0);
            double sl = spin.Length;
            if (sl > 420) spin = spin * (420.0 / sl);
            if (Bad(vel)) vel = n * 4.0;
            if (Bad(spin)) spin = new P3(0, 0, 0);
        }

        // Наклон моей ракетки вперёд или назад, в радианах: меньше нуля закрыта, больше нуля открыта.
        double Lay()
        {
            double y = Bad(Me.Face) ? 0 : Me.Face.Y;
            return Math.Asin(Clamp(y, -0.85, 0.85));
        }

        P3 HelpVelocity(bool serve, P3 spin, P3 vReal)
        {
            if (Bad(vReal)) vReal = new P3(0, 1, -4);
            if (serve)
            {
                double depth = -vReal.Z;
                if (depth < 0) depth = 0;
                double az = -0.35 - Clamp(depth * 0.05, 0, 0.75);
                double ax = Clamp(Ball.X * 0.15 + vReal.X * 0.06, -0.5, 0.5);
                P3 v = PlanServe(Ball, 1, ax, az, spin);
                if (Bad(v)) v = vReal;
                return v;
            }
            double vz = vReal.Z;
            double vx = vReal.X;
            if (vz > -0.45) vz = -0.45;
            double depthR = 0.42 + 0.045 * vReal.Length;
            if (depthR > 1.15) depthR = 1.15;
            double tz = -depthR;
            double tGuess = (tz - Ball.Z) / vz;
            if (tGuess < 0.25) tGuess = 0.25;
            if (tGuess > 1.15) tGuess = 1.15;
            if (double.IsNaN(tGuess)) tGuess = 0.55;
            double tx = Clamp(Ball.X + vx * tGuess, -0.62, 0.62);
            P3 target = new P3(tx, Table.High + Table.Ball, tz);
            double dist = (target - Ball).Length;
            double spd = vReal.Length;
            if (spd < 3.5) spd = 3.5;
            double T = dist / spd;
            // Закрытая ракетка (верх вперёд) бьёт ниже и быстрее, открытая поднимает мяч медленной дугой и кладёт его короче.
            double lay = Lay();
            T = lay < 0 ? T * (1 + 0.30 * lay) : T * (1 + 0.55 * lay);
            if (lay > 0) target.Z = target.Z * (1 - 0.35 * lay);
            if (T < 0.36) T = 0.36;
            if (T > 1.15) T = 1.15;
            P3 hv = SolveClear(Ball, target, spin, T);
            if (Bad(hv)) hv = vReal;
            return hv;
        }

        P3 FoePlan(out P3 spin)
        {
            double tx = (rng.NextDouble() - 0.5) * 0.9;
            double tz = 0.36 + rng.NextDouble() * 0.78;
            spin = new P3(95.0 + rng.NextDouble() * 35.0, (rng.NextDouble() - 0.5) * 50.0, 0);
            if (foeBad && foeKind == 1)
            {
                P3 nt = new P3(Clamp(tx, -0.35, 0.35), Table.High + 0.05, 0);
                return SolveFlight(Ball, nt, spin, 0.33);
            }
            if (foeBad && foeKind == 2)
            {
                if (rng.NextDouble() < 0.5)
                {
                    P3 hi = new P3(Clamp(tx, -0.45, 0.45), 1.02, 1.9);
                    return SolveFlight(Ball, hi, spin, FlightOf());
                }
                tx = tx >= 0 ? 1.25 : -1.25;
                tz = 0.55 + rng.NextDouble() * 0.3;
            }
            P3 target = new P3(tx, Table.High + Table.Ball, tz);
            return SolveClear(Ball, target, spin, FlightOf());
        }

        // Подбор подачи: первый отскок на своей половине, второй близко к цели.
        P3 PlanServe(P3 from, int server, double aimX, double aimZ, P3 spin)
        {
            double own = server > 0 ? 1.0 : -1.0;
            double bestErr = 1e9;
            P3 best = new P3(0.1 * own, 1.15, -3.2 * own);
            int i, j;
            for (i = 0; i < 5; i++)
            {
                double z1 = (0.38 + 0.2 * i) * own;
                for (j = 0; j < 4; j++)
                {
                    double T = 0.22 + 0.08 * j;
                    P3 b1 = new P3(aimX * 0.22, Table.High + Table.Ball, z1);
                    P3 v = SolveFlight(from, b1, spin, T);
                    double err = ScoreServe(from, v, spin, server, aimX, aimZ);
                    if (err < bestErr && !Bad(v))
                    {
                        bestErr = err;
                        best = v;
                    }
                }
            }
            if (Bad(best)) best = new P3(0, 1.1, -3.0 * own);
            return best;
        }

        double ScoreServe(P3 from, P3 v, P3 w, int server, double aimX, double aimZ)
        {
            fly.P = from;
            fly.V = v;
            fly.W = w;
            if (Bad(fly.V)) return 40;
            int n = 0;
            int s1 = 0, s2 = 0;
            bool earlyNet = false;
            bool anyNet = false;
            P3 b2 = new P3(0, 0, 0);
            double t = 0;
            int guard = 0;
            while (t < 1.8 && guard < 460 && n < 2)
            {
                guard++;
                fly.Advance(Hdt, info);
                t += Hdt;
                if (Bad(fly.P)) return 40;
                if (info.net)
                {
                    anyNet = true;
                    if (n == 0) earlyNet = true;
                }
                if (info.table)
                {
                    n++;
                    if (n == 1) s1 = info.side;
                    if (n == 2) { s2 = info.side; b2 = fly.P; }
                }
                if (info.floor) break;
            }
            int own = server > 0 ? 1 : -1;
            if (n >= 2 && s1 == own && s2 == -own && !earlyNet)
            {
                double ex = b2.X - aimX; if (ex < 0) ex = -ex;
                double ez = b2.Z - aimZ; if (ez < 0) ez = -ez;
                return ex + ez + (anyNet ? 0.2 : 0);
            }
            if (n >= 1 && s1 == own && !earlyNet) return 3.2;
            if (earlyNet) return 4.5;
            return 6.5;
        }

        P3 SolveClear(P3 from, P3 target, P3 spin, double T)
        {
            P3 v = SolveFlight(from, target, spin, T);
            int k;
            for (k = 0; k < 3; k++)
            {
                if (ClearsNet(from, v, spin)) return v;
                T += 0.1;
                if (T > 1.35) T = 1.35;
                v = SolveFlight(from, target, spin, T);
            }
            return v;
        }

        bool ClearsNet(P3 from, P3 v, P3 w)
        {
            P3 p = from;
            P3 vv = v;
            P3 ww = w;
            double prevZ = p.Z;
            int i;
            for (i = 0; i < 520; i++)
            {
                Accel(ref vv, ref ww, Hdt);
                p = p + vv * Hdt;
                if (Bad(p) || Bad(vv)) return false;
                bool cross = (prevZ > 0 && p.Z <= 0) || (prevZ < 0 && p.Z >= 0);
                if (cross)
                {
                    double need = Table.High + Table.Net + Table.Ball + 0.015;
                    return p.Y > need;
                }
                if (p.Y < Table.High + Table.Ball && Math.Abs(p.Z) > 0.02) return false;
                prevZ = p.Z;
            }
            return false;
        }

        // Свободный полёт той же моделью воздуха, без стола. Не дольше ~2.5 с.
        P3 SolveFlight(P3 from, P3 target, P3 spin, double T)
        {
            if (T < 0.16) T = 0.16;
            if (T > 2.2) T = 2.2;
            if (Bad(from) || Bad(target)) return new P3(0, 1, -3);
            if (Bad(spin)) spin = new P3(0, 0, 0);
            P3 v = (target - from) * (1.0 / T) + new P3(0, G * T * 0.5, 0);
            int it;
            for (it = 0; it < 7; it++)
            {
                P3 p = from;
                P3 vv = v;
                P3 w = spin;
                double t = 0;
                int guard = 0;
                while (t < T - 1e-9 && guard < 560)
                {
                    guard++;
                    double d = T - t;
                    if (d > Hdt) d = Hdt;
                    Accel(ref vv, ref w, d);
                    p = p + vv * d;
                    t += d;
                    if (Bad(p) || Bad(vv)) break;
                }
                P3 err = target - p;
                double el = err.Length;
                if (double.IsNaN(el)) break;
                if (el < 0.025) break;
                if (el > 2.5) err = err * (2.5 / el);
                v = v + err * (1.0 / T);
                if (Bad(v)) break;
                double vl = v.Length;
                if (vl > 28) v = v * (28.0 / vl);
            }
            if (Bad(v) || v.Length < 0.05)
                v = (target - from) * (1.0 / T) + new P3(0, G * T * 0.5, 0);
            if (Bad(v)) v = new P3(0, 1, -3);
            return v;
        }

        bool Predict(bool player, out P3 point, out double when)
        {
            point = player ? HomeMe : HomeFoe;
            when = 0;
            fly.P = Ball;
            fly.V = BallSpeed;
            fly.W = Spin;
            if (Bad(fly.P) || Bad(fly.V)) return false;
            bool bounced = false;
            if (player && striker < 0 && bounces >= 1 && bounceSide > 0) bounced = true;
            if (!player && striker > 0 && bounces >= 1 && bounceSide < 0) bounced = true;
            double best = 1e12;
            bool any = false;
            double t = 0;
            int guard = 0;
            while (guard < 730 && t <= PredMax)
            {
                guard++;
                if (bounced && InZone(fly.P, player) && (player || FoeCanReach(fly.P, t)))
                {
                    double sc = ZoneScore(fly.P, player);
                    if (sc < best)
                    {
                        best = sc;
                        point = fly.P;
                        when = t;
                        any = true;
                    }
                }
                if (t >= PredMax) break;
                fly.Advance(Hdt, info);
                t += Hdt;
                if (Bad(fly.P)) break;
                if (info.table)
                {
                    if (player && info.side > 0) bounced = true;
                    if (!player && info.side < 0) bounced = true;
                }
                if (info.floor || fly.P.Y < 0) break;
                if (player && fly.P.Z > 2.35) break;
                if (!player && fly.P.Z < -2.35) break;
            }
            return any;
        }

        static double ZoneScore(P3 p, bool player)
        {
            double zc = player ? 1.67 : -1.6;
            double dx = p.X;
            double dy = p.Y - 1.02;
            double dz = p.Z - zc;
            return dx * dx + dy * dy + dz * dz;
        }

        static bool InZone(P3 p, bool player)
        {
            // Игроку — удобная точка за своей задней линией. Соперник может шагнуть к столу.
            if (player) return p.Z >= 1.45 && p.Z <= 1.9 && p.Y >= 0.85 && p.Y <= 1.25;
            return p.Z <= -0.35 && p.Z >= -1.9 && p.Y >= 0.8 && p.Y <= 1.35;
        }

        bool FoeCanReach(P3 p, double t)
        {
            double dx = p.X - foeBase.X;
            double dy = p.Y - foeBase.Y;
            double dz = p.Z - foeBase.Z;
            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (double.IsNaN(dist)) return false;
            if (t < 0.04) t = 0.04;
            return dist <= FoeSpeed() * t + 0.3;
        }

        P3 Fallback(bool player)
        {
            double z = player ? 1.65 : -1.65;
            double x = Ball.X;
            double y = 1.0;
            double vz = BallSpeed.Z;
            bool toward = player ? vz > 0.3 : vz < -0.3;
            if (toward)
            {
                double t = (z - Ball.Z) / vz;
                if (t < 0) t = 0;
                if (t > PredMax) t = PredMax;
                if (!double.IsNaN(t))
                {
                    x = Ball.X + BallSpeed.X * t;
                    y = Ball.Y + BallSpeed.Y * t - 0.5 * G * t * t;
                }
            }
            x = Clamp(x, -1.05, 1.05);
            y = Clamp(y, 0.85, 1.25);
            if (double.IsNaN(x) || double.IsNaN(y)) return player ? HomeMe : HomeFoe;
            return new P3(x, y, z);
        }

        void OnTable()
        {
            if (info.impact > 0.12) Snd("table", Clamp01(info.impact / 7.0));
            if (Phase == Phase.Toss && !flightLive) { CancelToss(); return; }
            if (!flightLive || Phase != Phase.Rally) return;
            int side = info.side;
            if (side == 0) side = Ball.Z >= 0 ? 1 : -1;
            bounces = bounces + 1;
            if (bounces == 1) bounceSide = side;
            if (wasServe)
            {
                if (bounces == 1)
                {
                    if (side != striker) GivePoint(striker < 0, "Аут");
                }
                else if (bounces == 2)
                {
                    if (side == striker) GivePoint(striker < 0, "Аут");
                    else if (clippedNet && lets < 2) DoLet(); // дважды подряд задела сетку: третью играем, иначе переигрывать можно без конца
                    else
                    {
                        // Подача прошла: этот отскок — первый для принимающего.
                        wasServe = false;
                        clippedNet = false;
                        bounces = 1;
                        bounceSide = side;
                    }
                }
                else GivePoint(striker > 0, "Очко!");
            }
            else
            {
                if (side == striker && bounces == 1) GivePoint(striker < 0, "Аут");
                else if (bounces >= 2) GivePoint(striker > 0, "Очко!");
            }
        }

        void OnNet()
        {
            Snd("net", Clamp01(info.impact / 6.0 + 0.15));
            if (Phase == Phase.Toss && !flightLive) { CancelToss(); return; }
            if (!flightLive || Phase != Phase.Rally) return;
            clippedNet = true;
            if (info.graze) return;
            GivePoint(striker < 0, "Сетка");
        }

        void OnFloor()
        {
            if (info.impact > 0.3) Snd("floor", Clamp01(info.impact / 6.5));
            if (Phase == Phase.Toss && !flightLive) { CancelToss(); return; }
            if (!flightLive || Phase != Phase.Rally) return;
            if (wasServe)
            {
                // До чужого стола не долетела.
                if (clippedNet) GivePoint(striker < 0, "Сетка");
                else GivePoint(striker < 0, "Аут");
            }
            else if (bounces <= 0)
                GivePoint(striker < 0, clippedNet ? "Сетка" : "Аут");
            else
                GivePoint(striker > 0, "Очко!");
        }

        void BeginFlight(int who)
        {
            wasServe = Phase == Phase.Wait || Phase == Phase.Toss;
            striker = who;
            flightLive = true;
            bounces = 0;
            bounceSide = 0;
            clippedNet = false;
            blockDone = false;
            Phase = Phase.Rally;
            Rally1 = Rally1 + 1.0;
            arm = 0.16;
            tossOwner = 0;
            token = token + 1;
            Say = "";
            if (who == 1)
            {
                foeReact = ReactOf();
                RollFoeError();
            }
            else
            {
                foeSkip = false;
                foeBad = false;
            }
        }

        void RollFoeError()
        {
            foeSkip = false;
            foeBad = false;
            double p = ErrOf();
            double sp = BallSpeed.Length;
            if (double.IsNaN(sp)) sp = 0;
            if (sp > 7) p = p + (sp - 7) / 25.0;
            if (Rally1 > 4) p = p + (Rally1 - 4) / 40.0;
            double turn = Bad(Spin) ? 0 : Spin.Length;
            if (turn > 100) p = p + Math.Min(0.14, (turn - 100) / 900.0); // сильную подкрутку принять труднее
            if (p < 0) p = 0;
            if (p > 0.8) p = 0.8;
            if (rng.NextDouble() >= p) return;
            foeKind = rng.Next(3);
            if (foeKind == 0)
            {
                foeSkip = true;
                double dir = rng.NextDouble() < 0.5 ? -0.72 : 0.72;
                foeBadAim = new P3(dir, 1.0, -1.72);
            }
            else foeBad = true;
        }

        void DoLet()
        {
            if (Phase == Phase.Point || Phase == Phase.Over) return;
            flightLive = false;
            wasServe = false;
            Phase = Phase.Point;
            Say = "Сетка";
            pause = 0.9;
            lets = lets + 1;
            foeSkip = false;
            foeBad = false;
            tossOwner = 0;
        }

        void GivePoint(bool toMe, string say)
        {
            if (Phase == Phase.Point || Phase == Phase.Over) return;
            if (toMe) Mine = Mine + 1;
            else Yours = Yours + 1;
            flightLive = false;
            wasServe = false;
            foeSkip = false;
            foeBad = false;
            lets = 0;
            tossOwner = 0;
            int lead = Mine - Yours;
            if (lead < 0) lead = -lead;
            bool over = (Mine >= to || Yours >= to) && lead >= 2;
            if (over)
            {
                Phase = Phase.Over;
                Say = Mine > Yours ? "Победа" : "Соперник победил";
                Snd(toMe ? "win" : "lost", 1);
            }
            else
            {
                Phase = Phase.Point;
                Say = say;
                Snd("point", 0.75);
                pause = 1.6;
                servesLeft = servesLeft - 1;
                if (servesLeft <= 0)
                {
                    MyServe = !MyServe;
                    bool deuce = Mine >= to - 1 && Yours >= to - 1;
                    servesLeft = deuce ? 1 : 2;
                }
            }
        }

        void EnterWait()
        {
            Phase = Phase.Wait;
            flightLive = false;
            wasServe = false;
            clippedNet = false;
            bounces = 0;
            bounceSide = 0;
            tossOwner = 0;
            blockDone = false;
            swingUsed = false;
            swingGate = false;
            foeSkip = false;
            foeBad = false;
            Rally1 = 0;
            Hint = 0;
            arm = 0;
            serveClock = 0;
            pause = 0;
            BallSpeed = new P3(0, 0, 0);
            Spin = new P3(0, 0, 0);
            meAim = HomeMe;
            foeAim = HomeFoe;
            Say = MyServe ? "Ваша подача" : "";
            Trail.Clear();
        }

        // >0 — бить рано (мяч ещё не дошёл), <0 — поздно.
        double Eta()
        {
            if (Phase == Phase.Wait) return 0;
            if (Phase == Phase.Toss && tossOwner == 1)
            {
                if (BallSpeed.Y > 0.08) return BallSpeed.Y / G;
                double leftH = tossY + 0.35 - Ball.Y;
                if (leftH < 0) leftH = 0;
                double spd = -BallSpeed.Y;
                if (spd < 0.25) spd = 0.25;
                return -leftH / spd;
            }
            if (BallSpeed.Z > 0.3)
            {
                double e = (meAim.Z - Ball.Z) / BallSpeed.Z;
                if (double.IsNaN(e) || double.IsInfinity(e)) return 1;
                return e;
            }
            return 1;
        }

        void UpdateHint()
        {
            bool show = (Phase == Phase.Toss && tossOwner == 1)
                || (Phase == Phase.Rally && flightLive && striker < 0);
            if (!show) { Hint = 0; return; }
            double e = Eta();
            if (e < 0) e = -e;
            double h = 1.0 - e / 0.40;
            if (h < 0) h = 0;
            if (h > 1) h = 1;
            if (double.IsNaN(h)) h = 0;
            Hint = h;
        }

        void Snd(string name, double power)
        {
            if (double.IsNaN(power) || double.IsInfinity(power)) power = 0;
            if (power < 0) power = 0;
            if (power > 1) power = 1;
            Action<string, double> ev = Sound;
            if (ev != null) ev(name, power);
        }

        double HelpOf()
        {
            if (level <= 0) return 0.95;
            if (level == 1) return 0.88;
            return 0.78;
        }

        double FoeSpeed()
        {
            if (level <= 0) return 1.4;
            if (level == 1) return 2.2;
            return 3.2;
        }

        double ReactOf()
        {
            if (level <= 0) return 0.28;
            if (level == 1) return 0.2;
            return 0.13;
        }

        double ErrOf()
        {
            if (level <= 0) return 0.22;
            if (level == 1) return 0.10;
            return 0.04;
        }

        double FlightOf()
        {
            if (level <= 0) return 0.75;
            if (level == 1) return 0.6;
            return 0.47;
        }

        static void Accel(ref P3 v, ref P3 w, double dt)
        {
            if (Bad(v)) v = new P3(0, 0, 0);
            if (Bad(w)) w = new P3(0, 0, 0);
            if (dt <= 0) return;
            double spd = v.Length;
            if (double.IsNaN(spd) || double.IsInfinity(spd)) { v = new P3(0, 0, 0); return; }
            if (spd > 40) { v = v * (40.0 / spd); spd = 40; }
            double wl = w.Length;
            if (wl > 700) w = w * (700.0 / wl);
            P3 a = new P3(0, -G, 0);
            if (spd > 1e-8) a = a + v * (-DragK * spd);
            a = a + w.Cross(v) * MagK;
            if (Bad(a)) a = new P3(0, -G, 0);
            v = v + a * dt;
            double damp = Math.Exp(-SpinDamp * dt);
            if (double.IsNaN(damp) || double.IsInfinity(damp)) damp = 1;
            w = w * damp;
            if (Bad(v)) v = new P3(0, 0, 0);
            if (Bad(w)) w = new P3(0, 0, 0);
        }

        // Нормаль вверх. e — восстановление, mu — трение, оно гасит проскальзывание и крутит мяч.
        static void BounceSurface(ref P3 v, ref P3 w, double e, double mu)
        {
            double vy = v.Y;
            if (vy >= 0 || Bad(v) || Bad(w)) return;
            double vyOut = -e * vy;
            double dVy = vyOut - vy;
            v.Y = vyOut;
            double rad = Table.Ball;
            double sx = v.X + rad * w.Z;
            double sz = v.Z - rad * w.X;
            double jx = -sx / 2.5;
            double jz = -sz / 2.5;
            double jl = Math.Sqrt(jx * jx + jz * jz);
            double maxJ = mu * dVy;
            if (jl > maxJ && jl > 1e-12)
            {
                jx = jx * (maxJ / jl);
                jz = jz * (maxJ / jl);
            }
            if (double.IsNaN(jx) || double.IsNaN(jz)) return;
            v.X = v.X + jx;
            v.Z = v.Z + jz;
            double kw = 3.0 / (2.0 * rad);
            w.X = w.X - jz * kw;
            w.Z = w.Z + jx * kw;
            if (Bad(v)) v = new P3(0, vyOut, 0);
            if (Bad(w)) w = new P3(0, 0, 0);
        }

        static bool Bad(P3 v)
        {
            return double.IsNaN(v.X) || double.IsNaN(v.Y) || double.IsNaN(v.Z)
                || double.IsInfinity(v.X) || double.IsInfinity(v.Y) || double.IsInfinity(v.Z);
        }

        static P3 SafeUnit(P3 v, P3 fallback)
        {
            if (Bad(v) || Bad(fallback)) return new P3(0, 0, 1);
            double l = v.Length;
            if (l < 1e-9 || double.IsNaN(l) || double.IsInfinity(l)) return fallback;
            return v * (1.0 / l);
        }

        static double Clamp(double x, double a, double b)
        {
            if (double.IsNaN(x)) return a;
            if (x < a) return a;
            if (x > b) return b;
            return x;
        }

        static double Clamp01(double x)
        {
            return Clamp(x, 0, 1);
        }

        // Результат одного шага столкновений.
        class StepOut
        {
            public bool table, floor, net, graze;
            public int side;
            public double impact;
            public void Clear()
            {
                table = false;
                floor = false;
                net = false;
                graze = false;
                side = 0;
                impact = 0;
            }
        }

        // Копия мяча: и живой шаг, и предсказание.
        class BallFly
        {
            public P3 P, V, W;
            public double HitU, HitX, HitY;

            public void Accelerate(double dt) { Accel(ref V, ref W, dt); }

            public void Advance(double dt, StepOut o)
            {
                o.Clear();
                if (dt <= 0) return;
                if (Bad(P)) P = new P3(0, 1, 0);
                if (Bad(V)) V = new P3(0, 0, 0);
                if (Bad(W)) W = new P3(0, 0, 0);
                Accelerate(dt);
                P3 p0 = P;
                P3 p1 = P + V * dt;
                if (Bad(p1)) { V = new P3(0, 0, 0); return; }
                int kind, side;
                if (!First(p0, p1, out kind, out side))
                {
                    P = p1;
                    return;
                }
                double u = HitU;
                if (u < 0) u = 0;
                if (u > 1) u = 1;
                P = p0 + (p1 - p0) * u;
                Resolve(kind, side, o);
                if (Bad(P)) P = p0;
                if (Bad(V)) V = new P3(0, 0, 0);
                if (Bad(W)) W = new P3(0, 0, 0);
            }

            bool First(P3 p0, P3 p1, out int kind, out int side)
            {
                kind = 0;
                side = 0;
                double best = 2;
                int bk = 0, bs = 0;
                double yT = Table.High + Table.Ball;
                if (p0.Y >= yT - 1e-6 && p1.Y < yT)
                {
                    double den = p0.Y - p1.Y;
                    if (den > 1e-12)
                    {
                        double u = (p0.Y - yT) / den;
                        if (u >= 0 && u <= 1)
                        {
                            P3 c = p0 + (p1 - p0) * u;
                            if (Math.Abs(c.X) <= Table.Wide * 0.5 && Math.Abs(c.Z) <= Table.Long * 0.5)
                            {
                                best = u;
                                bk = 1;
                                bs = c.Z >= 0 ? 1 : -1;
                                HitX = c.X;
                                HitY = c.Y;
                            }
                        }
                    }
                }
                if ((p0.Z > 0 && p1.Z <= 0) || (p0.Z < 0 && p1.Z >= 0))
                {
                    double den = p1.Z - p0.Z;
                    if (den > 1e-12 || den < -1e-12)
                    {
                        double u = (0 - p0.Z) / den;
                        if (u >= 0 && u <= 1 && u < best - 1e-9)
                        {
                            P3 c = p0 + (p1 - p0) * u;
                            double top = Table.High + Table.Net;
                            double hx = Table.Wide * 0.5 + 0.15;
                            if (Math.Abs(c.X) <= hx + Table.Ball && c.Y >= Table.High - Table.Ball && c.Y <= top + Table.Ball)
                            {
                                best = u;
                                bk = 2;
                                bs = p0.Z >= 0 ? 1 : -1;
                                HitX = c.X;
                                HitY = c.Y;
                            }
                        }
                    }
                }
                if (p1.Y < Table.Ball && p0.Y >= Table.Ball)
                {
                    double den = p0.Y - p1.Y;
                    if (den > 1e-12)
                    {
                        double u = (p0.Y - Table.Ball) / den;
                        if (u >= 0 && u <= 1 && u < best - 1e-9)
                        {
                            best = u;
                            bk = 3;
                            bs = 0;
                        }
                    }
                }
                if (bk == 0) return false;
                HitU = best;
                kind = bk;
                side = bs;
                return true;
            }

            void Resolve(int kind, int side, StepOut o)
            {
                if (kind == 1)
                {
                    double impact = -V.Y;
                    if (impact < 0) impact = 0;
                    P.Y = Table.High + Table.Ball + 0.0008;
                    BounceSurface(ref V, ref W, ETable, MuTable);
                    if (V.Y < 0.03) V.Y = 0.03;
                    o.table = true;
                    o.side = side;
                    o.impact = impact;
                }
                else if (kind == 2)
                {
                    double top = Table.High + Table.Net;
                    bool graze = HitY >= top - 0.012;
                    o.impact = Math.Abs(V.Z);
                    if (graze)
                    {
                        double dir = V.Z >= 0 ? 1 : -1;
                        if (Math.Abs(V.Z) < 1e-4) dir = side >= 0 ? -1 : 1;
                        P.Z = dir * 0.028;
                        double spd = Math.Abs(V.Z) * 0.40;
                        if (spd < 0.3) spd = 0.3;
                        V.Z = dir * spd;
                        V.X = V.X * 0.55;
                        if (V.Y < 0.2) V.Y = 0.2;
                        W = W * 0.4;
                        o.graze = true;
                    }
                    else
                    {
                        double back = side >= 0 ? 1.0 : -1.0;
                        P.Z = back * 0.03;
                        if (HitY > Table.Ball) P.Y = HitY;
                        double spd = Math.Abs(V.Z) * 0.22;
                        if (spd < 0.22) spd = 0.22;
                        V.Z = back * spd;
                        V.X = V.X * 0.5;
                        V.Y = V.Y * 0.45;
                        if (V.Y < 0.12) V.Y = 0.12;
                        W = W * 0.3;
                        o.graze = false;
                    }
                    o.net = true;
                    o.side = side;
                }
                else if (kind == 3)
                {
                    o.impact = -V.Y;
                    if (o.impact < 0) o.impact = 0;
                    P.Y = Table.Ball;
                    if (V.Y > -0.55)
                    {
                        V = new P3(0, 0, 0);
                        W = new P3(0, 0, 0);
                    }
                    else
                    {
                        BounceSurface(ref V, ref W, EFloor, MuFloor);
                        if (V.Y < 0) V.Y = 0;
                    }
                    o.floor = true;
                }
            }
        }
    }
}
