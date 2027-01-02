using Engine;
using System;
using System.Collections.Generic;

namespace Trancity
{
	public abstract class Transport : IControlledObject, IVector, IОбъектПривязки3D
	{
		public enum Тип_дополнения
		{
			фары,
			влево,
			вправо,
			тормоз,
			назад
		}

		private bool faultAlarm;

		private Route route;

		private int fуказатель_поворота;

		private Управление fуправление;

		private bool nosound;

        private bool powered = true;
        private bool headlights;
        protected bool СветВключен(Тип_дополнения тип)
        {
            if (!powered) return false;
            switch (тип)
            {
                case Тип_дополнения.фары:
                    return headlights;
                case Тип_дополнения.влево:
                case Тип_дополнения.вправо:
                    return !GameSettings.StaticDetails && времяПоворотников < времяПоворотниковВыкл
                        && (faultAlarm || (тип == Тип_дополнения.влево ? fуказатель_поворота < 0 : fуказатель_поворота > 0));
                case Тип_дополнения.тормоз:
                    return система_управления != null && система_управления.ход_или_тормоз < 0;
                case Тип_дополнения.назад:
                    return система_управления != null && система_управления.направление < 0;
                default:
                    return false;
            }
        }

        public bool включен
        {
            get => powered;
            set
            {
                powered = value;
                if (!powered)
                {
                    headlights = faultAlarm = false;
                    fуказатель_поворота = 0;
                }
            }
        }

        public bool включены_фары
        {
            get => headlights && powered;
            set => headlights = value && powered;
        }

		public List<Положение> найденные_положения = new List<Положение>();

		public Order наряд;

		public string основная_папка = "";

		public double осталось_стоять;

		public Парк парк;

		public Trip рейс;

		public int рейс_index;

		public Система_управления система_управления;

		public double скорость;

		protected bool стоим_с_закрытыми_дверями;

		public bool _soundЗамедляется;

		public bool _soundУскоряется;

		public УказательНаряда указатель_наряда;

		public ТабличкаВПарк табличка_в_парк;

		public МодельТранспорта модель;

		protected BaseStop базоваяОстановка;

		public Stop nextStop;

		public Stop currentStop;

		public int stopIndex;

		protected Двери[] _двери;

		protected int _количествоДверей = 1;

		protected double времяПоворотников;

		protected double времяПоворотниковMax = 1.0;

		protected double времяПоворотниковВыкл = 0.5;

		protected int _бывшийУказательПоворота;

		protected bool _былаАварийнаяСигнализация;

		public bool stand_brake;

		public double length0;

		public double length1;

		public double width;

		public MyCamera[] cameras = new MyCamera[0];

		public bool аварийная_сигнализация
		{
			get
			{
				return faultAlarm && powered;
			}
			set
			{
				faultAlarm = value && powered;
			}
		}

		public bool в_парк
		{
			get
			{
				if (рейс != null && рейс.inPark)
				{
					return рейс_index >= рейс.inParkIndex;
				}
				return false;
			}
		}

		public abstract DoublePoint position { get; }

		public abstract Double3DPoint Координаты3D { get; }

		public Route маршрут
		{
			get
			{
				return route;
			}
			protected set
			{
				if (route != value)
				{
					route = value;
					ОбновитьМаршрутныеУказатели();
				}
			}
		}

		public abstract double direction { get; }

		public abstract double НаправлениеY { get; }

		public double скорость_abs
		{
			get
			{
				return Math.Abs(скорость);
			}
			set
			{
				if (value <= 0.0)
				{
					скорость = 0.0;
					return;
				}
				if (скорость == 0.0)
				{
					скорость = value;
					return;
				}
				try
				{
					скорость = (double)Math.Sign(скорость) * value;
				}
				catch
				{
				}
			}
		}

		public abstract Положение текущее_положение { get; }

		public int указатель_поворота
		{
			get
			{
				return powered ? fуказатель_поворота : 0;
			}
			set
			{
				fуказатель_поворота = powered ? value : 0;
			}
		}

		public Управление управление
		{
			get
			{
				return fуправление;
			}
			set
			{
				fуправление = value;
			}
		}

		public abstract double ускорение { get; }

		public bool двери_водителя_закрыты
		{
			get
			{
				Двери[] двери = _двери;
				foreach (Двери двери2 in двери)
				{
					if (двери2.дверьВодителя && !двери2.Закрыты)
					{
						return false;
					}
				}
				return true;
			}
		}

		public bool двери_водителя_открыты
		{
			get
			{
				Двери[] двери = _двери;
				foreach (Двери двери2 in двери)
				{
					if (двери2.дверьВодителя && !двери2.Открыты)
					{
						return false;
					}
				}
				return true;
			}
		}

		public bool двери_закрыты
		{
			get
			{
				Двери[] двери = _двери;
				foreach (Двери двери2 in двери)
				{
					if (двери2.номер >= 0 && !двери2.Закрыты)
					{
						return false;
					}
				}
				return true;
			}
		}

		public bool двери_открыты
		{
			get
			{
				Двери[] двери = _двери;
				foreach (Двери двери2 in двери)
				{
					if (двери2.номер >= 0 && !двери2.Открыты)
					{
						return false;
					}
				}
				return true;
			}
		}

		public bool condition
		{
			get
			{
				if (!(Math.Abs(Math.Floor(position.x / (double)Ground.grid_size) - (double)Game.col) > 1.0))
				{
					return Math.Abs(Math.Floor(position.y / (double)Ground.grid_size) - (double)Game.row) > 1.0;
				}
				return true;
			}
		}

		public abstract void CreateMesh(World мир);

		public abstract void Render();

		public abstract void UpdateBoundigBoxes(World world);

		public abstract void АвтоматическиУправлять(World мир);

        // Стоп-линия может находиться сразу за несколькими короткими сплайнами.
        // На развилке учитываем только выбранный выход, а не соседнюю ветку.
        // Проверяем прогноз по касательной на реальных рельсах маршрута.
        private bool ПроходитЧерез(DoublePoint crossing, double ahead)
        {
            if (!(this is Трамвай) || ahead < length0) return true;
            var here = текущее_положение;
            var path = рейс?.pathes;
            if (path == null || рейс_index < 0 || рейс_index >= path.Length || path[рейс_index] != here.Дорога)
                return true;
            double distance = here.расстояние;
            for (int i = рейс_index; i < path.Length && distance > -ahead - 12; i++)
            {
                Road road = path[i];
                if (road == null) break;
                double from = Math.Max(0, distance - 10);
                double to = Math.Min(road.Длина, distance + ahead + 12);
                for (double p = from; p <= to; p += 2)
                    if ((road.НайтиКоординаты(p, 0) - crossing).Modulus < 3) return true;
                distance -= road.Длина;
            }
            return false;
        }

        // Проверяем прогноз по касательной вдоль фактической полосы на повороте.
        internal static bool LaneReaches(Положение here, Road next, DoublePoint target,
            double ahead, double clearance)
        {
            var road = here.Дорога;
            if (road == null || (!road.кривая && (next == null || !next.кривая))) return true;
            double remaining = ahead + clearance + 4;
            double start = here.расстояние;
            for (int step = 0; step < 2 && road != null; step++)
            {
                double end = Math.Min(road.Длина, start + remaining);
                for (double p = start; p <= end; p += 1)
                    if ((road.НайтиКоординаты(p, here.отклонение) - target).Modulus <= clearance)
                        return true;
                if ((road.НайтиКоординаты(end, here.отклонение) - target).Modulus <= clearance)
                    return true;
                remaining -= end - start;
                if (remaining <= 0) return false;
                road = next;
                start = 0;
            }
            // За пределами известного маршрута оставляем исходную проверку.
            return true;
        }

        // Пересечение траекторий в локальных координатах машины.
        // Ищем пересечение с маршрутом трамвая, включая кривую за стрелкой.
        private double ДоПутей(Transport tram, double c, double s, Road next)
        {
            var head = tram.текущее_положение;
            var route = tram.рейс?.pathes;
            int index = tram.рейс_index;
            if (route == null || index < 0 || index >= route.Length || route[index] != head.Дорога)
                return 20000;
            double offset = -head.расстояние;
            double horizon = Math.Min(110, tram.length0 + width + Math.Max(6, tram.скорость_abs * 8));
            double best = 20000;
            for (int i = index; i < route.Length && offset <= horizon && i < index + 20; i++)
            {
                Road rail = route[i];
                if (rail == null) break;
                double from = Math.Max(0, -offset);
                double end = Math.Min(rail.Длина, horizon - offset);
                for (double p = from; p <= end; p += 1.5)
                {
                    var delta = rail.НайтиКоординаты(p, 0) - position;
                    double side = delta.y * c - delta.x * s;
                    if (Math.Abs(side) > width + 0.8 || Math.Abs(rail.НайтиВысоту(p) - Координаты3D.y) > 3) continue;
                    double sin = Math.Abs(Math.Sin(rail.НайтиНаправление(p) - direction));
                    if (sin < 0.25) continue;
                    double gap = delta.x * c + delta.y * s - length0 - tram.width / sin;
                    if (gap < -1 || gap > 90) continue;
                    double approach = offset + p - tram.length0 - width;
                    double eta = gap / Math.Max(3, скорость_abs);
                    double clearTime = (length0 + Math.Abs(length1) + 2 * tram.width) / Math.Max(3, скорость_abs);
                    if (approach > 0 && (tram.скорость_abs < 0.15 || approach > tram.скорость_abs * (eta + Math.Max(4, clearTime + 1)))) continue;
                    if (offset + p + Math.Abs(tram.length1) + 8 < tram.скорость_abs * (eta - 1)) continue;
                if (!LaneReaches(текущее_положение, next, position + delta,
                    gap + tram.width / sin, width + tram.width + 0.4)) continue;
                best = Math.Min(best, Math.Max(0, gap));
                }
                offset += rail.Длина;
            }
            return best;
        }

        protected double railClearance = 20000;

        // До края габарита по направлению движения с учётом ближнего угла бампера.
        private static double RailMargin(double busHalfWidth, double tramHalfWidth, double angle)
        {
            return (tramHalfWidth + busHalfWidth * Math.Abs(Math.Cos(angle))) /
                Math.Max(0.25, Math.Abs(Math.Sin(angle)));
        }

        private readonly Double3DPoint[] railProbe = new Double3DPoint[21];
        private double ДоБлижнегоРельса(World world, double gap, double c, double s, Road next)
        {
            if (gap > 35 || gap <= 0) return gap;
            var origin = Координаты3D;
            for (int i = 0; i < railProbe.Length; i++)
            {
                double d = length0 + Math.Max(0, gap + 2 - i * 0.75);
                railProbe[i] = new Double3DPoint(origin.x + c * d, origin.y, origin.z + s * d);
            }
            foreach (var hit in world.Найти_все_положения(railProbe))
            {
                if (!(hit.Дорога is Рельс) || Math.Abs(hit.высота) > 1.5) continue;
                double angle = hit.Дорога.НайтиНаправление(hit.расстояние) - direction;
                double sin = Math.Sin(angle);
                if (Math.Abs(sin) < 0.35) continue;
                var delta = hit.Дорога.НайтиКоординаты(hit.расстояние, 0) - position;
                double side = delta.y * c - delta.x * s;
                double along = delta.x * c + delta.y * s - side * Math.Cos(angle) / sin;
                double distance = along - length0 - RailMargin(width, 1.35, angle);
                if (along >= length0 && distance < gap &&
                    LaneReaches(текущее_положение, next, position + new DoublePoint(direction) * along,
                        along - length0, width + 1.0))
                    gap = Math.Max(0, distance);
            }
            return gap;
        }

        // Проверяем занятый габарит каждой секции, даже если голова уже ушла за поворот.
        private double TramBodyGap(Трамвай.ОбычныйТрамвай tram, Road next)
        {
            double best = 20000;
            var here = текущее_положение;
            for (int i = -1; i < (tram.хвосты?.Length ?? 0); i++)
            {
                var body = i < 0 ? (Трамвай.ОбычныйТрамвай.БазовыйВагон)tram.вагон : tram.хвосты[i];
                var outline = i < 0 ? tram.модель?.занятыеПоложения : tram.модель?.занятыеПоложенияХвостов[i];
                if (body == null || Math.Abs(body.Координаты3D.y - Координаты3D.y) > 2.5) continue;
                double front = 0, rear = 0;
                if (outline != null)
                    foreach (var corner in outline)
                    {
                        front = Math.Max(front, corner.x);
                        rear = Math.Max(rear, -corner.x);
                    }
                if (front + rear == 0) { front = tram.length0; rear = Math.Abs(tram.length1); }
                double c = Math.Cos(body.direction), s = Math.Sin(body.direction);
                double distance = (body.position - position).Modulus;
                double radius = Math.Max(front, rear) + tram.width + width + 1;
                if (distance > 90 + length0 + radius) continue;
                var road = here.Дорога;
                double start = here.расстояние;
                double offset = -length0;
                for (int part = 0; part < 2 && road != null; part++)
                {
                    double end = Math.Min(road.Длина - start + offset, Math.Min(best, 90));
                    double begin = Math.Max(0, offset);
                    if (!road.кривая)
                    {
                        var origin = road.НайтиКоординаты(start, here.отклонение);
                        var heading = road.НайтиНаправление(start);
                        if (Math.Abs(Math.Sin(heading - body.direction)) < 0.15)
                            end = -1;
                        var toBody = body.position - origin;
                        double center = offset + toBody.x * Math.Cos(heading) + toBody.y * Math.Sin(heading);
                        begin = Math.Max(begin, center - radius);
                        end = Math.Min(end, center + radius);
                    }
                    for (double gap = begin; gap <= end; gap += 0.5)
                    {
                        double p = start + gap - offset;
                        var delta = road.НайтиКоординаты(p, here.отклонение) - body.position;
                        if (Math.Abs(delta.x) > radius || Math.Abs(delta.y) > radius) continue;
                        double angle = road.НайтиНаправление(p) - body.direction;
                        double sin = Math.Abs(Math.Sin(angle));
                        if (sin < 0.15) continue;
                        double along = delta.x * c + delta.y * s;
                        double margin = width * sin + 0.25;
                        if (along < -rear - margin || along > front + margin) continue;
                        if (Math.Abs(delta.y * c - delta.x * s) > tram.width + width * Math.Abs(Math.Cos(angle)) + 0.25) continue;
                        best = Math.Min(best, gap);
                        break;
                    }
                    offset += road.Длина - start;
                    start = 0;
                    road = next;
                }
            }
            return best;
        }

        private struct TrackSegment
        {
            public Road rail;
            public DoublePoint a, vector;
            public double start, length, gap;
        }

        private List<TrackSegment> trackAhead;
        private double trackTime;
        // Несколько проверок пересечений за один момент игрового времени используют
        // один список отрезков. При следующем расчёте тот же список заполняется заново.
        private List<TrackSegment> TrackAhead(double time)
        {
            if (trackAhead != null && trackTime == time) return trackAhead;
            if (trackAhead == null) trackAhead = new List<TrackSegment>();
            trackAhead.Clear();
            trackTime = time;
            var here = текущее_положение;
            Road rail = here.Дорога;
            if (rail == null) return trackAhead;
            double p = here.расстояние;
            var axle = rail.НайтиКоординаты(p, 0) - position;
            // Положение на рельсе отсчитывается от передней оси, а зазор до препятствия —
            // от переднего края вагона. Поэтому начало первого отрезка может иметь отрицательный gap.
            double gap = axle.x * Math.Cos(direction) + axle.y * Math.Sin(direction) - length0;
            var path = рейс?.pathes;
            int index = рейс_index;
            if (path != null && (index < 0 || index >= path.Length || path[index] != rail))
                index = Array.IndexOf(path, rail, Math.Max(0, Math.Min(path.Length, index - 1)));
            for (int step = 0; rail != null && step < 32 && gap < 100; step++)
            {
                while (p < rail.Длина && gap < 100)
                {
                    double end = Math.Min(rail.Длина, p + (rail.кривая ? 2 : 110));
                    if (end <= p) break;
                    var a = rail.НайтиКоординаты(p, 0);
                    trackAhead.Add(new TrackSegment { rail = rail, a = a, start = p, gap = gap,
                        vector = rail.НайтиКоординаты(end, 0) - a, length = end - p });
                    gap += end - p;
                    p = end;
                }
                var exits = rail.следующиеДороги;
                if (exits == null || exits.Length == 0) break;
                Road next = path != null && index >= 0 && index + 1 < path.Length ? path[index + 1] : null;
                if (next == null || Array.IndexOf(exits, next) < 0)
                    next = exits.Length == 1 ? exits[0] : null;
                rail = next;
                index++;
                p = 0;
            }
            return trackAhead;
        }

        private double TramCrossing(World world, Transport other)
        {
            // Попутную очередь на общем пути регулирует дистанция до хвоста состава.
            var here = текущее_положение;
            var there = other.текущее_положение;
            if (here.Дорога != null && here.Дорога == there.Дорога &&
                Math.Cos(direction - other.direction) > 0) return 20000;
            var ours = TrackAhead(world.time);
            var theirs = other.TrackAhead(world.time);
            double best = 20000;
            foreach (var a in ours)
            foreach (var b in theirs)
            {
                if (a.rail == b.rail) continue;

                double dx = b.a.x - a.a.x, dy = b.a.y - a.a.y;
                if (dx > Math.Max(0, a.vector.x) - Math.Min(0, b.vector.x) ||
                    dx < Math.Min(0, a.vector.x) - Math.Max(0, b.vector.x) ||
                    dy > Math.Max(0, a.vector.y) - Math.Min(0, b.vector.y) ||
                    dy < Math.Min(0, a.vector.y) - Math.Max(0, b.vector.y)) continue;
                double det = a.vector.x * b.vector.y - a.vector.y * b.vector.x;
                double sin = Math.Abs(det) / (a.length * b.length);
                if (sin < 0.05) continue;
                double u = (dx * b.vector.y - dy * b.vector.x) / det;
                double v = (dx * a.vector.y - dy * a.vector.x) / det;
                if (u < 0 || u > 1 || v < 0 || v > 1) continue;
                // Общий стык последовательных рельсов не является пересечением.
                if (u > 0.99999 && v < 0.00001 && a.rail.следующиеДороги != null &&
                    Array.IndexOf(a.rail.следующиеДороги, b.rail) >= 0) continue;
                if (v > 0.99999 && u < 0.00001 && b.rail.следующиеДороги != null &&
                    Array.IndexOf(b.rail.следующиеДороги, a.rail) >= 0) continue;
                if (Math.Abs(a.rail.НайтиВысоту(a.start + u * a.length) -
                    b.rail.НайтиВысоту(b.start + v * b.length)) > 2.5) continue;
                double margin = (width + other.width) / sin;
                double left = a.gap + u * a.length - margin;
                double right = b.gap + v * b.length - margin;
                // Вошедший в габарит освобождает узел первым. При равных условиях уступаем справа.
                if (left <= 0 && right <= 0)
                {
                    if (left < right || (left == right && world.транспорты.IndexOf(this) < world.транспорты.IndexOf(other))) continue;
                }
                else if (right > 0)
                {
                    if (left <= 0 || det < 0) continue;
                    if (other.скорость_abs < 0.15 && (right > 5 || скорость_abs > 0.5)) continue;
                    double eta = left / Math.Max(3, скорость_abs);
                    if (right > Math.Max(3, other.скорость_abs) * (eta + 4)) continue;
                }
                best = Math.Min(best, Math.Max(0, left));
            }
            return best;
        }
        private List<Transport> nearbyTraffic;
        protected double ДоКонфликта(World world, Road next = null)
        {
            double c = Math.Cos(direction), s = Math.Sin(direction);
            railClearance = 20000;
            double best = 20000;
            if (nearbyTraffic == null) nearbyTraffic = new List<Transport>();
            world.CollectTraffic(position, nearbyTraffic);
            foreach (Transport other in nearbyTraffic)
            {
                if (this is Трамвай && !(other is Трамвай)) continue;
                if (other == this || Math.Abs(other.Координаты3D.y - Координаты3D.y) > 3) continue;
                DoublePoint delta = other.position - position;
                if (Math.Abs(delta.x) > 110 || Math.Abs(delta.y) > 110) continue;
                if (this is Трамвай)
                {
                    best = Math.Min(best, TramCrossing(world, other));
                    continue;
                }
                if (this is Троллейбус && other is Трамвай)
                {
                    double trackGap = ДоПутей(other, c, s, next);
                    if (other is Трамвай.ОбычныйТрамвай tram)
                        trackGap = Math.Min(trackGap, TramBodyGap(tram, next));
                    if (trackGap < 20000)
                        railClearance = Math.Min(railClearance, ДоБлижнегоРельса(world, trackGap, c, s, next));
                }
                double angle = other.direction - direction;
                double sin = Math.Sin(angle);
                if (Math.Abs(sin) < 0.15) continue;
                double side = delta.y * c - delta.x * s;
                double theirs = -side / sin;
                double ours = delta.x * c + delta.y * s + theirs * Math.Cos(angle);
                double gap = ours - length0 - other.width;
                if (gap < -2 || gap > 90 || theirs < -Math.Abs(other.length1) - width) continue;
                double approach = theirs - other.length0 - width;
                if (approach > 0)
                {
                    if ((this is Трамвай || !(other is Трамвай)) && side >= 0) continue;
                    if (other.скорость < 0.2 || approach > other.скорость * 7) continue;
                    double eta = Math.Max(0, gap) / Math.Max(3, скорость_abs);
                    if (approach / other.скорость > eta + 2.5 ||
                        (theirs + Math.Abs(other.length1) + width) / other.скорость < eta - 1) continue;
                }
                var crossing = position + new DoublePoint(direction) * ours;
                if (this is Троллейбус && other is Трамвай)
                {
                    if (!LaneReaches(текущее_положение, next, crossing, ours - length0, width + other.width + 0.4))
                        continue;
                    gap = ДоБлижнегоРельса(world, Math.Max(0, ours - length0 -
                        RailMargin(width, other.width, angle)), c, s, next);
                }
                if (!ПроходитЧерез(crossing, ours) || !other.ПроходитЧерез(crossing, theirs)) continue;
                if (other is Трамвай) railClearance = Math.Min(railClearance, Math.Max(0, gap));
                else best = Math.Min(best, Math.Max(0, gap));
            }
            // Базовый регулятор оставляет ещё метр до препятствия.
            return railClearance < 20000 ? Math.Min(best, Math.Max(0, railClearance - 0.75)) : best;
        }

        internal string DebugStopName(bool following)
        {
            if (!following) return currentStop?.название ?? "";
            if (nextStop != null && nextStop != currentStop) return nextStop.название;
            var stops = рейс?.tripStopList;
            if (stops == null) return "—";
            int first = stopIndex + (currentStop != null ? 1 : 0);
            for (int i = first; i >= 0 && i < stops.Count; i++)

                if (stops[i]?.stop != null && stops[i].active && (i >= _stopRoads.Length || _stopRoads[i] >= 0))
                    return stops[i].stop.название;
            return "—";
        }

        protected double РасстояниеДоСигнала(Road road, double pos, Road next)
        {
            Road[] path = рейс?.pathes;
            int index = рейс_index;
            double offset = -pos;
            double best = 20000;
            for (int step = 0; road != null && step < 64 && offset < Math.Min(best, 250); step++)
            {
                foreach (object obj in road.objects)
                {
                    double distance;
                    if (obj is Светофорный_сигнал light &&
                        (light.сигнал == Сигналы.Красный || light.сигнал == Сигналы.Жёлтый))
                {
                    distance = offset + light.расстояние;
                    if (this is Троллейбус && distance >= 0)
                        distance = Math.Max(0, offset + light.StopPosition(road));
                }
                    else if (obj is Visual_Signal signal && signal.система?.сигнал == Сигналы.Красный)
                        distance = offset + signal.положение.расстояние;
                    else continue;
                    if (distance >= 0 && distance < best) best = distance;
                }

                offset += road.Длина;
                if (offset >= best) break;
                Road[] exits = road.следующиеДороги;
                if (exits == null || exits.Length == 0) break;
                if (path != null && (index < 0 || index >= path.Length || path[index] != road))
                    index = Array.IndexOf(path, road, Math.Max(0, Math.Min(path.Length, рейс_index - 1)));
                Road target = step == 0 ? next : null;
                if (target == null && index >= 0 && path != null && index + 1 < path.Length)
                    target = path[index + 1];
                if (target == null || Array.IndexOf(exits, target) < 0)
                    target = exits.Length == 1 ? exits[0] : null;
                if (target == road) break;
                road = target;
                index++;
            }
            return best < 250 ? Math.Max(0.01, best) : 20000;
        }

        protected bool ТормозитьПередСигналом(double distance)
        {
            if (distance >= 250) return false;

            // Тормозной путь с запасом на шаг физики. Удерживаем тормоз до
            // разрешающей фазы даже при нулевой дистанции до сигнала.
            double v = Math.Max(0, скорость);
            double travel = v * World.прошлоВремени;
            if (скорость >= 0 && distance <= travel + 0.1) скорость = 0;
            return distance <= AIHelpers.BufferSignal + travel + v * v / (2 * 1.45);
        }

        public abstract Положение[] НайтиВсеПоложения(World мир);

        private World occupancyWorld;
        private DoublePoint occupancyPosition;
        private double occupancyHeading;
        private bool occupancyStopped;

        // Сетка World хранит центр машины для поиска соседей. Здесь отдельно отмечаем
        // все занятые кузовом участки дороги. При остановке и трогании обновляем их,
        // даже если машина ещё не прошла порог перемещения.
        internal void RefreshOccupancy(World world)
        {
            var center = position;
            bool stopped = скорость_abs < 0.05;
            if (world == occupancyWorld && stopped == occupancyStopped &&
                Math.Abs(direction - occupancyHeading) < 0.015 &&
                (center - occupancyPosition).Modulus < 0.4) return;

            foreach (var point in найденные_положения)
                point.Дорога?.занятыеПоложения.Remove(point);
            НайтиВсеПоложения(world);
            foreach (var point in найденные_положения)
                point.Дорога?.занятыеПоложения.Add(point);
            occupancyWorld = world;
            occupancyPosition = center;
            occupancyHeading = direction;
            occupancyStopped = stopped;
        }

		public abstract void Обновить(World мир, Игрок[] игроки);

		protected abstract void ОбновитьМаршрутныеУказатели();

        /// <summary>
        /// Присваивает маршрут и наряд из сетевого пакета.
        /// Обходит protected setter у маршрут — специально для синхронизации.
        /// </summary>
        public void SetRouteAndOrderForNetwork(Route r, Order o)
        {
            if (r != null) маршрут = r;
            наряд = o;
            try { ОбновитьМаршрутныеУказатели(); } catch { }
        }

        public abstract void SetPosition(Road road, double distance, double shift, Double3DPoint pos, DoublePoint rot, World world);

        private Trip _waitingTrip;
        protected bool TerminalQueue { get; private set; }

        protected bool НаУчасткеОтстоя(Road road)
        {
            return рейс != null && рейс.pathes.Length > 0 && рейс_index == рейс.pathes.Length - 1 &&
                рейс.дорога_прибытия == road && nextStop == null && currentStop == null &&
                (рейс.tripStopList == null || stopIndex >= рейс.tripStopList.Count);
        }

        // Измеряем свободный участок до хвоста предыдущего ПС на той же полосе.
        protected double TerminalClearance(World world, Road road, double pos)
        {
            TerminalQueue = false;
            if (!НаУчасткеОтстоя(road)) return double.PositiveInfinity;

            double room = double.PositiveInfinity;
            foreach (Transport leader in world.транспорты)
            {
                if (leader == this || leader.рейс == null || leader.скорость_abs > 0.3) continue;
                var front = leader.текущее_положение;
                if (front.Дорога != road || front.расстояние <= pos ||
                    Math.Abs(front.отклонение - текущее_положение.отклонение) > width + leader.width + 0.3) continue;
                bool waiting = world.time < leader.рейс.время_отправления ||
                    leader._waitingTrip == leader.рейс ||
                    (leader.рейс.дорога_прибытия == road && road.Длина - front.расстояние <= 5);
                if (!waiting) continue;
                double occupied = leader.length0 + Math.Abs(leader.length1);
                if (leader is Троллейбус.ОбычныйТроллейбус bus && bus.хвосты.Length > 0)
                    occupied += (bus.Найти_часть(bus.хвосты.Length).координаты.XZPoint - bus.position).Modulus;
                else if (leader is Трамвай.ОбычныйТрамвай tram && tram.хвосты.Length > 0)
                    occupied += (tram.Найти_часть(tram.хвосты.Length).Координаты3D.XZPoint - tram.position).Modulus;
                room = Math.Min(room, Math.Max(0, front.расстояние - pos - occupied - 4));
            }
            TerminalQueue = !double.IsInfinity(room);
            if (room <= 1 && скорость_abs < 0.3) _waitingTrip = рейс;
            if (_waitingTrip == рейс)
            {
                int i = наряд == null ? -1 : Array.IndexOf(наряд.рейсы, рейс);
                if (i < 0 || i + 1 >= наряд.рейсы.Length || world.time < наряд.рейсы[i + 1].время_отправления)
                    return 0;
                if (скорость_abs > 0.3) _waitingTrip = null;
            }
            return room;
        }

        internal void ПроверитьИндексРейса()
        {
            var path = рейс?.pathes;
            if (path == null || path.Length == 0 || (рейс_index >= 0 && рейс_index < path.Length)) return;
            Road road = текущее_положение.Дорога;
            рейс_index = road == null ? 0 : Math.Max(0, Array.IndexOf(path, road));
        }

        protected void ОбновитьРейс()
        {
            if (рейс?.pathes == null || рейс.pathes.Length == 0) return;
            ПроверитьИндексРейса();

            Road myRoad = текущее_положение.Дорога;

            if (рейс_index != рейс.pathes.Length - 1 || наряд == null)
            {
                bool synced = myRoad != null
                    && рейс_index >= 0 && рейс_index < рейс.pathes.Length
                    && рейс.pathes[рейс_index] == myRoad;

                if (!synced && myRoad != null)
                {
                    // 1) Обычный случай — ПС продвинулся вперёд. Ищем от рейс_index к концу.
                    for (int i = рейс_index; i < рейс.pathes.Length; i++)
                    {
                        if (рейс.pathes[i] == myRoad) { рейс_index = i; synced = true; break; }
                    }

                    // 2) Не нашли вперёд — значит ПС откатился назад или переставился.
                    //    Ищем от рейс_index-1 к началу.
                    if (!synced)
                    {
                        int start = рейс_index - 1;
                        if (start >= рейс.pathes.Length) start = рейс.pathes.Length - 1;
                        for (int i = start; i >= 0; i--)
                        {
                            if (рейс.pathes[i] == myRoad) { рейс_index = i; synced = true; break; }
                        }
                    }

                    // ★ 3) myRoad вообще не в pathes — НЕ СБРАСЫВАЕМ в 0.
                    //    Это рельс, парковый путь, съезд или «слетевшая» дорога.
                    //    Оставляем рейс_index как есть, чтобы:
                    //      - НайтиСледующуюДорогу не находил ложных совпадений;
                    //      - ВосстановитьМаршрутПоПозиции мог установить корректный
                    //        индекс, и он не был перезаписан на 0 в следующем кадре.
                }
            }

            if (наряд == null || рейс_index != рейс.pathes.Length - 1) return;
            if (this is Троллейбус && currentStop != null && !двери_закрыты) return;

            // ★ Переключаем рейс только у КОНЦА последнего трека, а не при въезде на него.
            //   Иначе последний трек рейса никогда не проезжается до торца.
            Road lastRoad = рейс.pathes[рейс_index];
            if (lastRoad != null)
            {
                var tp = текущее_положение;
                if (tp.Дорога == lastRoad && lastRoad.Длина - tp.расстояние > 5.0) return;
            }

            for (int j = 0; j < наряд.рейсы.Length - 1; j++)
            {
                if (наряд.рейсы[j] == рейс)
                {
                    рейс = наряд.рейсы[j + 1];
                    nextStop = null;
                    currentStop = null;
                    stopIndex = 0;
                    рейс_index = 0;
                    break;
                }
            }
        }

        /// <summary>
        /// При спавне в середине маршрута — установить stopIndex на первую
        /// остановку, которая находится ВПЕРЕДИ нас по пути.
        /// </summary>
        public void ИнициализироватьПорядокОстановок(double time = double.NaN)
        {
            nextStop = currentStop = null;
            базоваяОстановка = null;
            stopIndex = 0;
            if (рейс == null || рейс.pathes == null || рейс.pathes.Length == 0) return;
            var roads = рейс.pathes;
            var here = текущее_положение;
            double duration = рейс.время_прибытия - рейс.время_отправления;
            double target = !double.IsNaN(time) && duration > 0
                ? рейс.длина_пути * (time - рейс.время_отправления) / duration : double.NaN;
            double best = double.MaxValue, along = 0;
            int index = -1;
            for (int i = 0; i < roads.Length; i++)
            {
                if (roads[i] == null) continue;
                if (roads[i] == here.Дорога)
                {
                    double error = double.IsNaN(target) ? Math.Abs(i - рейс_index)
                        : Math.Abs(along + here.расстояние - target);
                    if (error < best) { best = error; index = i; }
                }
                along += roads[i].Длина;
            }
            рейс_index = Math.Max(0, index);
            ПодготовитьОстановки();
            while (stopIndex < _stopRoads.Length)
            {
                int j = _stopRoads[stopIndex];
                if (j >= 0 && (j > index || (j == index &&
                    рейс.tripStopList[stopIndex].stop.distance >= here.расстояние - 2.0))) break;
                stopIndex++;
            }
            UpdateTripStops();
        }

        private Trip _stopTrip;
        private int[] _stopRoads = new int[0];

        private void ПодготовитьОстановки()
        {
            _stopTrip = рейс;
            if ((рейс.tripStopList == null || рейс.tripStopList.Count == 0) && рейс.route != null)
                рейс.InitTripStopList();
            _stopRoads = new int[рейс.tripStopList?.Count ?? 0];
            // Повторные прохождения одной дороги сопоставляем в порядке рейса.
            int cursor = 0;
            Stop previous = null;
            for (int i = 0; i < _stopRoads.Length; i++)
            {
                _stopRoads[i] = -1;
                Stop stop = рейс.tripStopList[i]?.stop;
                if (stop?.road == null) continue;
                int j = cursor;
                // На одном сплайне могут быть две остановки подряд. Пока расстояние растёт,
                // ищем на том же участке. Возврат к меньшей отметке означает следующий проезд.
                if (previous != null && previous.road == stop.road && previous.distance >= stop.distance) j++;
                while (j < рейс.pathes.Length && рейс.pathes[j] != stop.road) j++;
                if (j == рейс.pathes.Length) continue;
                _stopRoads[i] = cursor = j;
                previous = stop;
            }
        }

        protected double РасстояниеДоОстановки(Road road, double pos)
        {
            if (nextStop == null || рейс == null || road == null || stopIndex >= _stopRoads.Length) return 20000;
            int end = _stopRoads[stopIndex];
            int start = рейс_index;
            if (start < 0 || start >= рейс.pathes.Length || рейс.pathes[start] != road) return 20000;
            if (end < start) return -100;
            double distance = nextStop.distance;
            if (road is Рельс) distance = Math.Min(distance, Math.Max(0, nextStop.road.Длина - 5.0));
            for (int j = start; j < end; j++) distance += рейс.pathes[j]?.Длина ?? 0;
            return distance - pos;
        }

        public abstract void Передвинуть(double расстояние, World мир);

        /// <summary>
        /// Транспорт, к которому привязан игрок. Используется только для диагностики —
        /// лог пишется, только когда this == DebugAttached.
        /// </summary>
        public static Transport DebugAttached = null;
        // Точка возврата и индекс образуют пару. На кольце по одной ссылке на дорогу
        // нельзя определить, на каком проходе по ней остановился транспорт.
        private Положение _lastSafe;
        private Trip _safeTrip;
        private int _safeIndex;

        private bool БезКонтакта()
        {
            if (this is Трамвай tram) return tram.токоприемник_обесточен;
            return this is Троллейбус bus && bus.штанги.Length > 0 && bus.штанги_обесточены;
        }

        private bool НаДороге(Положение p)
        {
            Road road = p.Дорога;
            return road != null && (road is Рельс) == (this is Трамвай)
                && p.расстояние >= 0 && p.расстояние <= road.Длина
                && Math.Abs(p.отклонение) <= road.НайтиШирину(p.расстояние) * 0.5
                && (road.НайтиКоординаты(p.расстояние, p.отклонение) - position).Modulus <= Math.Max(10, length0 + 2);
        }

        private Положение БлижайшаяТочка(World world, Road[] roads)
        {
            Положение best = default;
            double min = double.MaxValue;
            if (roads == null) return best;
            var origin = position;
            double height = Координаты3D.y;
            foreach (Road road in roads)
            {
                if (road == null || (road is Рельс) != (this is Трамвай) || !(road.Длина > 0)) continue;
                var p = world.Найти_положение(Координаты3D, road);
                // Вне границ сплайна проекция может отсутствовать.
                int steps = p.Дорога == null ? Math.Max(1, (int)Math.Min(4096, Math.Ceiling(road.Длина / 4))) : 0;
                for (int i = 0; i <= steps; i++)
                {
                    double d = steps == 0 ? p.расстояние : road.Длина * i / steps;
                    double distance = (road.НайтиКоординаты(d, 0) - origin).Modulus
                        + Math.Abs(road.НайтиВысоту(d) - height);
                    if (distance < min)
                    {
                        min = distance;
                        best = new Положение(road, d);
                    }
                }
            }
            return best;
        }

        // Проверяем питание до перемещения, чтобы поиск не двигал оси и не снимал замки стрелок.
        private bool ЕстьПитаниеВТочке(World world, DoublePoint point, double angle)
        {
            if (this is Трамвай tram)
            {
                var delta = tram.координаты_токоприёмника.XZPoint - tram.передняя_ось.position;
                delta.Angle += angle - tram.передняя_ось.direction;
                return tram.токоприёмник.НайтиКонтакт(world.контактныеПровода2, point + delta) != null;
            }
            if (this is Троллейбус bus)
            {
                foreach (var pole in bus.штанги)
                {
                    var delta = pole._основаниеXZ - position;
                    delta.Angle += angle - direction;
                    var origin = point + delta;
                    double back = angle + Math.PI;
                    var wire = pole.НайтиКонтакт(world.контактныеПровода, origin, back,
                        origin + new DoublePoint(back) * pole.длина);
                    if (wire == null || wire.обесточенный) return false;
                }
            }
            return true;
        }

        // Общий путь для клавиши возврата в Game и таймера в ПроверитьСтояние.
        // Сначала выбираем один сплайн, затем проверяем места на нём без перемещения машины.
        // Успех означает, что SetPosition выполнен. Номер остановки и расписание не пересчитываем.
        internal bool ВернутьНаДорогу(World world)
        {
            if (world == null) return false;
            bool saved = _safeTrip == рейс && _lastSafe.Дорога != null;
            Положение target = saved ? _lastSafe : БлижайшаяТочка(world, рейс?.pathes);
            if (target.Дорога == null)
                target = БлижайшаяТочка(world, this is Трамвай ? world.Рельсы : world.Дороги);
            Road road = target.Дорога;
            if (road == null || !(road.Длина > 0)) return false;

            double shift = this is Трамвай ? 0 : target.отклонение;
            double room = Math.Max(0, road.НайтиШирину(target.расстояние) / 2 - width - 0.25);
            shift = Math.Max(-room, Math.Min(room, shift));
            if (!saved && !(this is Трамвай)) shift = -Math.Min(7, room);
            // Смещения в метрах вдоль выбранного сплайна. Ищем только назад,
            // чтобы при возврате не перескочить через сигнал или остановку впереди.
            double[] offsets = { 0, -3, -6, -10, -15, -20 };
            // На широких дорогах провода могут проходить ближе к оси.
            double[] lanes = this is Троллейбус trolley && trolley.штанги.Length > 0
                ? new[] { shift, -Math.Min(4, room), 0.0 } : new[] { shift };
            foreach (double offset in offsets)
            foreach (double lane in lanes)
            {
                double d = target.расстояние + offset;
                if (!(d >= 0 && d <= road.Длина)) continue;
                double limit = Math.Max(0, road.НайтиШирину(d) / 2 - width - 0.25);
                shift = Math.Max(-limit, Math.Min(limit, lane));
                DoublePoint point = road.НайтиКоординаты(d, shift);
                double angle = road.НайтиНаправление(d);
                var axis = new DoublePoint(angle);
                bool occupied = false;
                foreach (Transport other in world.транспорты)
                {
                    if (other == null || other == this || Math.Abs(other.Координаты3D.y - road.НайтиВысоту(d)) > 4) continue;
                    DoublePoint delta = other.position - point;
                    double along = delta.x * axis.x + delta.y * axis.y;
                    double side = Math.Abs(delta.x * axis.y - delta.y * axis.x);
                    double radius = Math.Max(other.length0, Math.Abs(other.length1)) + 1;
                    if (side < width + other.width + radius * Math.Abs(Math.Sin(other.direction - angle))
                        && along > -Math.Abs(length1) - radius && along < length0 + radius)
                    { occupied = true; break; }
                }
                if (occupied || !ЕстьПитаниеВТочке(world, point, angle)) continue;
                скорость = 0;
                SetPosition(road, d, shift, Double3DPoint.Zero, DoublePoint.Zero, world);
                if (this is Троллейбус bus)
                {
                    foreach (var pole in bus.штанги)
                    {
                        pole.Провод = null;
                        pole.направление = pole.базовоеНаправление;
                        pole.поднимается = true;
                        pole.НайтиПровод(world.контактныеПровода);
                        if (pole.Провод != null) pole.угол = pole.уголNormal;
                    }
                }
                else if (this is Трамвай tram)
                {
                    var pan = tram.токоприёмник;
                    pan.Провод = null;
                    pan.position = tram.координаты_токоприёмника;
                    pan.поднимается = true;
                    pan.НайтиПровод(world.контактныеПровода2);
                    if (pan.Провод != null) pan.высота = pan.обычная_высота_max;
                }
                if (saved) рейс_index = _safeIndex;
                else if (рейс?.pathes != null && Array.IndexOf(рейс.pathes, road) >= 0)
                    рейс_index = Array.IndexOf(рейс.pathes, road);
                UpdateBoundigBoxes(world);
                _времяСтояния = 0;
                _последняяПерестановкаTick = Environment.TickCount;
                return true;
            }
            return false;
        }

        protected double _времяСтояния;
        private int _последняяПерестановкаTick = 0;

        protected const double МАКС_ВРЕМЯ_СТОЯНИЯ = 180.0;

        /// <summary>
        /// Вернуть ПС на дорогу, если он ЗАСТРЯЛ (команда ехать есть,
        /// движения нет) больше 3х минут. Законные простои не трогаем:
        /// конечная, стоянка, светофор, очередь, парк, ожидание отправления, ручное управление.
        /// </summary>
        protected void ПроверитьСтояние(World мир)
        {
            if (мир == null) return;

            // Запоминаем положение до проверки режима управления. Игроку тоже нужна
            // последняя пригодная точка, хотя таймер автоматического возврата у него отключён.
            var here = текущее_положение;
            bool onRoad = НаДороге(here);
            bool lostPower = БезКонтакта();
            if (onRoad && !lostPower && (_safeTrip != рейс || _lastSafe.Дорога != here.Дорога || скорость_abs > 0))
            {
                // У автобуса положение измерено по передним колёсам, SetPosition ставит центр кузова.
                var center = this is Трамвай ? here : мир.Найти_положение(Координаты3D, here.Дорога);
                if (center.Дорога != null && НаДороге(center))
                {
                    _lastSafe = center;
                    _safeTrip = рейс;
                    _safeIndex = рейс_index;
                }
            }

            // ── 1. Ручное управление: игрок сам решает, где и сколько стоять.
            if (управление != null && (!управление.автоматическое || управление.ручное))
            {
                _времяСтояния = 0.0;
                return;
            }

            if (наряд == null || рейс == null) { _времяСтояния = 0.0; return; }

            // ── 2. Время отправления ещё не наступило — ПС обязан стоять.
            if (мир.time < рейс.время_отправления) { _времяСтояния = 0.0; return; }

            // ── 3. КОНЕЧНАЯ: все остановки рейса обслужены и мы всё ещё на маршруте.
            //       Это не «застрял», это конец рейса. Ждём следующий рейс наряда.
            bool всеОстановкиОбслужены = рейс.tripStopList != null
                                      && рейс.tripStopList.Count > 0
                                      && stopIndex >= рейс.tripStopList.Count;
            if (всеОстановкиОбслужены && ТекущаяДорогаВМаршруте())
            {
                _времяСтояния = 0.0;
                return;
            }

            // ── 4. Парк: ПС на пути стоянки не трогаем.
            Положение тек = текущее_положение;
            if (парк != null && парк.пути_стоянки != null && тек.Дорога != null)
            {
                foreach (var путь in парк.пути_стоянки)
                    if (путь == тек.Дорога) { _времяСтояния = 0.0; return; }
            }

            // ── 5. Идёт посадка/высадка, служебная стоянка или двери не закрыты.
            bool ждём = осталось_стоять > 0.0
                     || стоим_с_закрытыми_дверями
                     || (_двери != null && !двери_закрыты);

            // ── 6. Таймер идёт ТОЛЬКО на реальное застревание.
            bool стоит = Math.Abs(скорость) < 0.3;
            bool командаЕхать = !stand_brake
                             && система_управления != null
                             && система_управления.ход_или_тормоз > 0;
            bool внеДороги = !onRoad;   // слетел со сплайна — надо вернуть

            if (стоит && !ждём && (командаЕхать || внеДороги || (lostPower && включен)))
                _времяСтояния += World.прошлоВремени;
            else
                _времяСтояния = 0.0;

            if (_времяСтояния < МАКС_ВРЕМЯ_СТОЯНИЯ) return;

            // ── 7. Не чаще одной перестановки в 30 с реального времени.
            int now = Environment.TickCount;
            if (_последняяПерестановкаTick != 0 && now - _последняяПерестановкаTick < 30000)
            {
                _времяСтояния = 0.0;
                return;
            }

            _времяСтояния = 0;
            ВернутьНаДорогу(мир);
        }

        /// <summary>Текущая дорога входит в pathes рейса?</summary>
        private bool ТекущаяДорогаВМаршруте()
        {
            if (рейс == null || рейс.pathes == null) return false;
            Road cur = текущее_положение.Дорога;
            if (cur == null) return false;
            for (int i = 0; i < рейс.pathes.Length; i++)
                if (рейс.pathes[i] == cur) return true;
            return false;
        }

        private int? _depotDoor;

        protected void СтоянкаВДепо()
        {
            включен = включены_фары = аварийная_сигнализация = false;
            указатель_поворота = 0;
            stand_brake = true;
            if (!_depotDoor.HasValue)
            {
                // На некоторых ЛиАЗах у водительской двери номер -1.
                double front = double.MinValue;
                foreach (var door in модель.двери)
                {
                    if (door.часть != 0 || door.p1.z + door.p2.z >= 0) continue;
                    double x = door.p1.x + door.p2.x;
                    if (x <= front) continue;
                    front = x;
                    _depotDoor = door.номер;
                }
            }
            foreach (var door in _двери)
                door.открываются = door.номер == _depotDoor;
        }

        protected bool ЗакрытьДверьДепо()
        {
            if (!_depotDoor.HasValue) return true;
            ОткрытьДвери(_depotDoor.Value, false);
            if (!ДверьЗакрыта(_depotDoor.Value)) return false;
            _depotDoor = null;
            return true;
        }

        public bool ДверьЗакрыта(int номер)
		{
			Двери[] двери = _двери;
			foreach (Двери двери2 in двери)
			{
				if (двери2.номер == номер && !двери2.Закрыты)
				{
					return false;
				}
			}
			return true;
		}

		public bool ДверьОткрыта(int номер)
		{
			Двери[] двери = _двери;
			foreach (Двери двери2 in двери)
			{
				if (двери2.номер == номер && !двери2.Открыты)
				{
					return false;
				}
			}
			return true;
		}

		public void ОткрытьДвери(bool открыть)
		{
			for (int i = 0; i < _количествоДверей; i++)
			{
				ОткрытьДвери(i, открыть);
			}
		}

		public void ОткрытьДвери(int номер, bool открыть)
		{
			Двери[] двери = _двери;
			foreach (Двери двери2 in двери)
			{
				if (двери2.номер == номер)
				{
					двери2.открываются = открыть;
				}
			}
		}

		public void ОткрытьДвериВодителя(bool открыть)
		{
			Двери[] двери = _двери;
			foreach (Двери двери2 in двери)
			{
				if (двери2.дверьВодителя)
				{
					двери2.открываются = открыть;
				}
			}
		}

		protected void UpdateTripStops()
		{
			if (рейс != null && (_stopTrip != рейс || _stopRoads.Length != (рейс.tripStopList?.Count ?? 0))) ПодготовитьОстановки();
            if (рейс == null || рейс.tripStopList == null || рейс.tripStopList.Count == 0)
			{
				return;
			}
			if (stopIndex < рейс.tripStopList.Count)
			{
				while (nextStop == null && stopIndex < рейс.tripStopList.Count)
				{
					if (_stopRoads[stopIndex] < 0 || !рейс.tripStopList[stopIndex].active)
					{
						stopIndex = Math.Min(stopIndex + 1, рейс.tripStopList.Count);
					}
					else
					{
						nextStop = рейс.tripStopList[stopIndex].stop;
                        базоваяОстановка = nextStop;
					}
				}
			}
			else
			{
				stopIndex = рейс.tripStopList.Count;
				nextStop = null;
			}
		}

		protected void SearchForCurrentStop(Stop stop)
		{
			if (рейс == null || рейс.tripStopList == null || nextStop == null || stop == nextStop || stopIndex != 0)
			{
				return;
			}
			for (int i = 0; i < рейс.tripStopList.Count; i++)
			{
				if (рейс.tripStopList[i].stop == stop && рейс.tripStopList[i].active)
				{
					stopIndex = i;
					nextStop = рейс.tripStopList[i].stop;
					break;
				}
			}
		}

		public void CreateSoundBuffers()
		{
			система_управления.CreateSoundBuffers();
		}

		public void UpdateSound(Игрок[] игроки, bool игра_активна)
		{
			if (!nosound)
			{
				система_управления.UpdateSound(игроки, игра_активна);
			}
		}

		public void LoadCameras()
		{
			if (модель.cameras != null)
			{
				cameras = new MyCamera[модель.cameras.Length];
				for (int i = 0; i < cameras.Length; i++)
				{
					cameras[i] = new MyCamera();
					cameras[i].position = модель.cameras[i].pos;
					cameras[i].rotation = модель.cameras[i].rot;
				}
			}
		}

		public bool SetCamera(int index, Игрок player)
		{
			if (index >= cameras.Length)
			{
				return false;
			}
			player.cameraPositionChange = Double3DPoint.Zero;
			player.cameraRotationChange = DoublePoint.Zero;
			player.cameraPosition = Double3DPoint.Multiply(direction: new DoublePoint(direction, НаправлениеY), _point: cameras[index].position, body: Координаты3D);
			player.cameraRotation.x = direction + cameras[index].rotation.x;
			player.cameraRotation.y = НаправлениеY + cameras[index].rotation.y;
			return true;
		}

		protected abstract void CheckCondition();
	}
}
