using System;
using Engine;

namespace Trancity
{
    public static class AIHelpers
    {
        // Было 11.0 м/с (39.6 км/ч). В 0.6.4.4 базовая цель — 16 м/с.
        public const double MaxSpeed = 16.0;
        public const double MaxSpeedDepot = 3.0;
        public const double MaxSpeedJunction = 5.0;

        public const double DecelStop = 2.0;
        public const double DecelSignal = 2.5;
        public const double DecelObstacle = 3.0;
        public const double DecelCurve = 1.5;

        public const double BufferStop = 3.0;
        public const double BufferSignal = 2.0;
        public const double BufferObstacle = 2.0;

        public static double SpeedForBraking(double distance, double decel, double buffer)
        {
            double d = distance - buffer;
            if (d <= 0.0) return 0.0;
            return Math.Sqrt(2.0 * decel * d);
        }

        public static double SpeedForCurve(double radius)
        {
            if (radius <= 0.1) return MaxSpeed;
            return Math.Min(Math.Sqrt(radius * 2.0), MaxSpeed);
        }

        /// <summary>Скорость в поворот на угол angle, если до точки поворота осталось dist.</summary>
        public static double SpeedForTurn(double angle, double dist)
        {
            double a = Math.Abs(angle);
            if (a > Math.PI) a = 2 * Math.PI - a;

            if (a < 0.30) return MaxSpeed;          // почти прямо

            double vTurn;
            if (a > Math.PI * 0.75) vTurn = 5.5;    // было 3.5
            else if (a > Math.PI * 0.5) vTurn = 7.0; // было 5.0
            else if (a > Math.PI * 0.25) vTurn = 9.0; // было 7.0
            else vTurn = 10.0;

            // Разрешаем ехать быстрее, если до поворота ещё есть где тормозить:
            // a = 2.5 м/с² комфортное торможение.
            double vApproach = Math.Sqrt(vTurn * vTurn + 2.0 * 2.5 * Math.Max(0.0, dist));
            return Math.Min(vTurn, vApproach);
        }

        public static double SpeedForJunction(double distance)
        {
            if (distance < 8.0) return 5.0;        // было 4.5 при <15
            if (distance < 20.0) return 7.5;       // было 7.0 при <30
            if (distance < 40.0) return 9.5;       // было 9.5 при <50
            return MaxSpeed;
        }

        /// <summary>
        /// Реальное отклонение продолжения дороги, рад.
        /// &lt;0 — направо, &gt;0 — налево, ~0 — прямо.
        /// Меряется по точке впереди по next относительно ПЕРЕДНЕЙ касательной cur.
        /// </summary>
        public static double ОтклонениеПродолжения(Road cur, Road next, double probe = 20.0)
        {
            if (cur == null || next == null) return 0.0;
            DoublePoint j = cur.НайтиКоординаты(cur.Длина, 0.0);
            double fwd = cur.НайтиНаправление(cur.Длина);
            double L = Math.Max(1.0, Math.Min(probe, next.Длина));
            DoublePoint v = next.НайтиКоординаты(L, 0.0) - j;
            if (v.Modulus < 0.5)
                return new DoublePoint(next.НайтиНаправление(next.Длина) - fwd).Angle;
            return new DoublePoint(v.Angle - fwd).Angle;
        }

        /// <summary>Знаковая кривизна 1/м: &gt;0 налево, &lt;0 направо.</summary>
        public static double КривизнаНа(Road r, double pos, double probe)
        {
            if (r == null) return 0.0;
            double p0 = Math.Max(0.0, Math.Min(pos, r.Длина));
            double p1 = Math.Max(0.0, Math.Min(pos + probe, r.Длина));
            double ds = p1 - p0;
            if (ds < 0.5) return 0.0;
            return new DoublePoint(r.НайтиНаправление(p1) - r.НайтиНаправление(p0)).Angle / ds;
        }

        /// <summary>
        /// Ближайшая развилка ИЛИ заметный поворот по маршруту.
        /// Идёт по pathes вперёд, а не только по текущему сплайну.
        /// </summary>
        public static bool БлижайшийПоворот(Road cur, double pos, Road[] pathes, int idx,
                                            double maxDist, out double dist, out double angle)
        {
            dist = 0.0; angle = 0.0;
            if (cur == null) return false;
            double acc = cur.Длина - pos;
            Road a = cur;
            int guard = idx;
            for (int step = 0; step < 6 && acc <= maxDist; step++)
            {
                Road b = null;
                if (pathes != null)
                {
                    for (int i = Math.Max(0, guard); i < pathes.Length; i++)
                    {
                        if (pathes[i] != a) continue;
                        if (i + 1 < pathes.Length) b = pathes[i + 1];
                        guard = i + 1;
                        break;
                    }
                }
                if (b == null && a.следующиеДороги != null && a.следующиеДороги.Length == 1)
                    b = a.следующиеДороги[0];
                if (b == null) return false;

                double dev = ОтклонениеПродолжения(a, b);
                bool fork = a.следующиеДороги != null && a.следующиеДороги.Length > 1;
                if (fork || Math.Abs(dev) > 0.30) { dist = acc; angle = dev; return true; }

                acc += b.Длина;
                a = b;
            }
            return false;
        }

        /// <summary>Скорость в кривой с учётом длины ПС (поперечное ускорение).</summary>
        public static double SpeedForCurveLong(double radius, double lengthFactor)
        {
            if (radius <= 0.1) return MaxSpeed;
            double aLat = 2.0 / Math.Max(1.0, lengthFactor);
            return Math.Min(Math.Sqrt(aLat * radius), MaxSpeed);
        }
    }
}