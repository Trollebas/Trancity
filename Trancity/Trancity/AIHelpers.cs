using System;

namespace Trancity
{
    public static class AIHelpers
    {
        public const double MaxSpeed = 11.0;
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
    }
}