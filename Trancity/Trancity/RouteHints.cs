using System;
using Engine;

namespace Trancity
{
    public static class RouteHints
    {
        private static double Норм(double a)
        {
            while (a >  Math.PI) a -= 2 * Math.PI;
            while (a < -Math.PI) a += 2 * Math.PI;
            return a;
        }

        /// <summary>Отклонение продолжения, рад: &lt;0 направо, &gt;0 налево.</summary>
        public static double ОтклонениеПродолжения(Road cur, Road next, double probe = 20.0)
        {
            if (cur == null || next == null) return 0.0;
            DoublePoint j = cur.НайтиКоординаты(cur.Длина, 0.0);
            double fwd = cur.НайтиНаправление(cur.Длина);
            double L = Math.Max(1.0, Math.Min(probe, next.Длина));
            DoublePoint v = next.НайтиКоординаты(L, 0.0) - j;
            if (v.Modulus < 0.5)
                return Норм(next.НайтиНаправление(next.Длина) - fwd);
            return Норм(v.Angle - fwd);
        }

        /// <summary>Знаковая кривизна 1/м по факту геометрии, а не по флагу карты.</summary>
        public static double КривизнаНа(Road r, double pos, double probe)
        {
            if (r == null) return 0.0;
            double p0 = Math.Max(0.0, Math.Min(pos, r.Длина));
            double p1 = Math.Max(0.0, Math.Min(pos + probe, r.Длина));
            double ds = p1 - p0;
            if (ds < 0.5) return 0.0;
            return Норм(r.НайтиНаправление(p1) - r.НайтиНаправление(p0)) / ds;
        }

        /// <summary>Изгиб самого сплайна от начала до конца, рад.</summary>
        public static double ИзгибСплайна(Road r)
        {
            if (r == null) return 0.0;
            return Норм(r.НайтиНаправление(r.Длина) - r.НайтиНаправление(0.0));
        }

        public static double SpeedForCurveLong(double radius, double lengthFactor)
        {
            if (radius <= 0.1) return AIHelpers.MaxSpeed;
            double aLat = 1.8 / Math.Max(1.0, lengthFactor);
            return Math.Min(Math.Sqrt(aLat * radius), AIHelpers.MaxSpeed);
        }

        private static Road СледующийСегмент(Road a, Road[] pathes, ref int guard)
        {
            if (a == null) return null;
            if (pathes != null)
            {
                for (int i = Math.Max(0, guard); i < pathes.Length; i++)
                {
                    if (pathes[i] != a) continue;
                    guard = i + 1;
                    return (i + 1 < pathes.Length) ? pathes[i + 1] : null;
                }
            }
            if (a.следующиеДороги != null && a.следующиеДороги.Length == 1)
                return a.следующиеДороги[0];
            return null;
        }

        /// <summary>
        /// Куда ведёт маршрут, с учётом ДВУХ следующих сплайнов.
        /// Ловит «кривой сплайн в том же направлении»: стык прямо (dev≈0),
        /// но сам следующий сплайн загибается — раньше это давало ложное «прямо».
        /// dist — метров до точки, где начинается поворот.
        /// </summary>
        public static bool БлижайшийПоворот(Road cur, double pos, Road[] pathes, int idx,
                                            double maxDist, out double dist, out double angle)
        {
            dist = 0.0; angle = 0.0;
            if (cur == null) return false;

            double acc = cur.Длина - pos;
            if (acc > maxDist) return false;

            int guard = idx;
            Road b = СледующийСегмент(cur, pathes, ref guard);
            if (b == null) return false;
            Road c = СледующийСегмент(b, pathes, ref guard);

            double dev1  = ОтклонениеПродолжения(cur, b);
            double bendB = ИзгибСплайна(b);
            double dev2  = (c != null) ? ОтклонениеПродолжения(b, c) : 0.0;
            double bendC = (c != null) ? ИзгибСплайна(c) : 0.0;

            bool fork1 = cur.следующиеДороги != null && cur.следующиеДороги.Length > 1;
            bool fork2 = b.следующиеДороги   != null && b.следующиеДороги.Length   > 1;

            const double ПОРОГ = 0.30;   // ≈17°

            // 1) Поворот прямо на ближайшем стыке.
            if (Math.Abs(dev1) > ПОРОГ)
            {
                dist = acc;
                angle = dev1 + (Math.Sign(bendB) == Math.Sign(dev1) ? bendB : 0.0);
                return true;
            }
            // 2) Стык «прямо», но следующий сплайн сам загибается.
            if (Math.Abs(bendB) > ПОРОГ)
            {
                dist = acc;
                angle = bendB + (Math.Sign(dev2) == Math.Sign(bendB) ? dev2 : 0.0);
                return true;
            }
            // 3) Следующий сплайн прямой — поворот на втором стыке.
            if (Math.Abs(dev2) > ПОРОГ && acc + b.Длина <= maxDist)
            {
                dist = acc + b.Длина;
                angle = dev2 + (Math.Sign(bendC) == Math.Sign(dev2) ? bendC : 0.0);
                return true;
            }
            // 4) Развилка есть, маршрут идёт прямо.
            if (fork1) { dist = acc; angle = 0.0; return true; }
            if (fork2 && acc + b.Длина <= maxDist) { dist = acc + b.Длина; angle = 0.0; return true; }

            return false;
        }
    }
}
