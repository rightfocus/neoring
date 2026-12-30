using System;

namespace NeoRing
{
    // Метры. x вправо, y вверх от пола, z к игроку. Середина стола (0, .76, 0), игрок стоит при z > 0, соперник при z < 0.
    struct P3
    {
        public double X, Y, Z; public P3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static P3 operator +(P3 a, P3 b) { return new P3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); } public static P3 operator -(P3 a, P3 b) { return new P3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); } public static P3 operator *(P3 a, double k) { return new P3(a.X * k, a.Y * k, a.Z * k); }
        public double Dot(P3 b) { return X * b.X + Y * b.Y + Z * b.Z; } public P3 Cross(P3 b) { return new P3(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X); } public double Length { get { return Math.Sqrt(Dot(this)); } } public P3 Unit { get { double l = Length; return l < 1e-9 ? new P3(0, 0, 1) : this * (1 / l); } }
    }
    // Ракетка: At середина резины, Face куда смотрит резина, Up от ручки к верху. Swing: скорость замаха, м/с.
    class Bat { public P3 At, Face = new P3(0, 0, -1), Up = new P3(0, 1, 0), Speed; public double Swing; public const double R = .085; }
    static class Table { public const double Long = 2.74, Wide = 1.525, High = .76, Net = .1525, Ball = .02; }
    // Что телефон прислал: поворот ракетки (Face, Up, уже в координатах стола) и скорость её середины от взмаха, м/с.
    class Grip { public P3 Face = new P3(0, 0, -1), Up = new P3(0, 1, 0), Speed; public bool Serve, Mouse, Hard; public P3 Hold; } // Mouse: играют с компьютера, ракетка стоит в Hold и отбивает сама; Hard: удар сильнее
    enum Phase { Wait, Toss, Rally, Point, Over } // Wait: ждём подачи; Toss: мяч подброшен; Rally: розыгрыш; Point: очко, пауза; Over: партия кончилась
}
