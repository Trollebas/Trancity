using Common;
using Engine;
using System;
using System.Collections.Generic;

namespace Trancity
{
    public abstract partial class Троллейбус
    {
        public partial class ОбычныйТроллейбус
        {
            private Trip _terminusLoggedTrip = null;
            private int _stuckFrames = 0;
            private int _lastSlopeBoostTick = 0;
            private double _timeSinceStopLeft = 999.0;
            private double _filtered_v = 0.0;   // сглаженное v
            private Stop _lastSkippedStop = null;
            private double _currentTargetOffset = 0.0;
            private double _prevOffErr = double.NaN;
            private double _offErrRate = 0.0;
            private Dictionary<Road, bool> _bfsVisited = new Dictionary<Road, bool>();
            private Queue<KeyValuePair<Road, int>> _bfsQueue = new Queue<KeyValuePair<Road, int>>();

            /// <summary>
            /// ПС сошёл с маршрута. Ищем ближайший по позиции сегмент pathes
            /// и продолжаем с него. Не угадываем ветку по геометрии — иначе
            /// бот прыгает на параллельную полосу.
            /// </summary>
            private int _lastRecoverBestIdx = -1;
            private int _lastLaneIdx = -1;

            // ─── Диагностика (только для Transport.DebugAttached) ───
            private int _dbgLastLaneIdx = -1;
            private double _dbgLastTarget = double.NaN;
            private int _dbgLastObstacle = 0;      // 0=нет, 1=есть
            private int _dbgLastSteer45 = 0;      // 0=нет, 1=уперся
            private int _dbgLaneTick = 0;


            private double _committedLaneOffset = 0.0;
            private int _committedLaneTick;
            private Road _lastLaneRoad = null;

            private int _turnLatch = 0;          // -1 влево, +1 вправо, 0 нет
            private double _turnHoldTime = 0.0;  // сколько ещё держать после выхода из дуги
            private double _lastTargetOffset = double.NaN;

            /// <summary>
            /// Логирует руль, только когда он встал в упор (|steer| > 0.7)
            /// или вышел из упора. Только для DebugAttached.
            /// </summary>
            private void LogSteerIfStuck(double steer, double forward, double left)
            {
                if (this != DebugAttached) return;

                int stuck = Math.Abs(steer) > 0.7 ? 1 : 0;
                if (stuck == _dbgLastSteer45) return;

                _dbgLastSteer45 = stuck;

                Logger.Log("Trol.Steer",
                    (stuck == 1 ? "STUCK " : "release")
                    + " steer=" + steer.ToString("0.00")
                    + " fwd=" + forward.ToString("0.0")
                    + " left=" + left.ToString("0.0")
                    + " off=" + положение.отклонение.ToString("0.0")
                    + " v=" + скорость_abs.ToString("0.00"));
            }

            private Road ВосстановитьМаршрутПоПозиции(Road road, double pos)
            {
                if (рейс == null || рейс.pathes == null || рейс.pathes.Length == 0) return null;
                if (road == null) return null;

                DoublePoint myPos = road.НайтиКоординаты(pos, 0);

                int bestIdx = -1;
                double bestDist = double.MaxValue;

                for (int i = 0; i < рейс.pathes.Length; i++)
                {
                    Road r = рейс.pathes[i];
                    if (r == null) continue;

                    // Настоящее расстояние до отрезка, а не до его концов.
                    DoublePoint a = r.НайтиКоординаты(0, 0);
                    DoublePoint b = r.НайтиКоординаты(r.Длина, 0);
                    DoublePoint ab = b - a;
                    double abLen2 = ab.x * ab.x + ab.y * ab.y;
                    double t = abLen2 > 1e-6
                        ? ((myPos.x - a.x) * ab.x + (myPos.y - a.y) * ab.y) / abLen2
                        : 0.0;
                    if (t < 0.0) t = 0.0; if (t > 1.0) t = 1.0;
                    DoublePoint proj = a + ab.Multyply(t);
                    double d = (proj - myPos).Modulus;
                    d += Math.Abs(i - рейс_index) * 2.0;

                    // Штраф за удалённость по индексу — но мягче (2 м на шаг).
                    int idxDiff = Math.Abs(i - рейс_index);
                    d += idxDiff * 2.0;

                    if (d < bestDist) { bestDist = d; bestIdx = i; }
                }

                if (bestIdx < 0) return null;

                // ★ Если ближайший сегмент маршрута дальше 15 м — не восстанавливаемся,
                //   это не наш сегмент. Пусть ПС лучше остановится, чем уедет в стену.
                if (bestDist > 15.0)
                {
                    // Опционально: раз в 2 секунды — одна строчка для диагностики.
                    return null;
                }

                int oldIdx = рейс_index;
                рейс_index = bestIdx;

                if (_lastRecoverBestIdx != bestIdx)
                {
                    _lastRecoverBestIdx = bestIdx;
                    Logger.Log("Trol.Route.Recover",
                        "восстановление: road='" + (road.name ?? "?") +
                        "' → pathes[" + bestIdx + "]='" +
                        (рейс.pathes[bestIdx].name ?? "?") + "' (было " + oldIdx + ")");
                }

                return (bestIdx + 1 < рейс.pathes.Length) ? рейс.pathes[bestIdx + 1] : null;
            }

            /// <summary>Знак смещения «вправо от осевой». Определён тестом по HUD Offset.</summary>
            private const double ВПРАВО = -1.0;
            /// <summary>Отступ габарита от края дороги, м.</summary>
            private const double ПРАВЫЙ_ОТСТУП = 1.6;

            private double ПраваяПолоса(Road road, double pos)
            {
                double halfW = road.НайтиШирину(pos) / 2.0;
                double room = Math.Max(0.0, Math.Min(7.0, halfW - ПРАВЫЙ_ОТСТУП));
                return ВПРАВО * room;
            }

            private double _queueWaitTime = 0.0;
            private double _clearSmoothed = 2000.0;
            private int _laneDbgTick = 0;
            private double ВыбратьЦелевуюПолосу(Road road, double pos, double dStop)
            {
                if (road == null || road.Длина < 0.1) return 0.0;

                double right = ПраваяПолоса(road, pos);

                double halfW = road.НайтиШирину(pos) / 2.0;
                double myHalf = Math.Max(0.8, Math.Min(1.6, width));
                double lim = Math.Max(0.0, halfW - myHalf - 0.35);
                if (_committedLaneOffset > lim) _committedLaneOffset = lim;
                if (_committedLaneOffset < -lim) _committedLaneOffset = -lim;

                if (_lastLaneRoad != road)
                {
                    _lastLaneRoad = road;
                    // Цель не сбрасываем — иначе на каждом стыке tgt телепортируется.
                    if (double.IsNaN(_lastTargetOffset)) _lastTargetOffset = положение.отклонение;
                    _committedLaneOffset = _lastTargetOffset;
                    _committedLaneTick = 0;
                    _clearSmoothed = 2000.0;
                }

                // Очередь только у СВОЕЙ остановки. Чужие стоящие ПС не проверяем.
                bool queueAtStop = nextStop != null && dStop > -6.0 && dStop < 60.0;

                double bestOff = _committedLaneOffset;   // ★ объявляется ВСЕГДА

                if (queueAtStop)
                {
                    bestOff = right;
                    _committedLaneOffset = right;
                    _committedLaneTick = Environment.TickCount;
                    _clearSmoothed = 2000.0;
                }
                else
                {
                    const int COMMIT_MS = 3000;
                    bool maneuvering = !double.IsNaN(_lastTargetOffset)
                                    && Math.Abs(положение.отклонение - _lastTargetOffset) > 1.0;

                    double clearC = ОценитьСмещение(road, pos, _committedLaneOffset);
                    _clearSmoothed = _clearSmoothed * 0.85 + clearC * 0.15;   // против мигания помех

                    bool canRethink = (Environment.TickCount - _committedLaneTick) > COMMIT_MS;
                    if (!canRethink && _committedLaneTick != 0 && _clearSmoothed < 20.0) canRethink = true;
                    // Не разворачиваем маневр, но не дольше 8 с без пересмотра.
                    if (maneuvering && _clearSmoothed > 8.0
                        && (Environment.TickCount - _committedLaneTick) < 8000) canRethink = false;

                    if (canRethink)
                    {
                        double halfWt = road.НайтиШирину(pos) / 2.0;
                        double maxOff = Math.Max(0.0, Math.Min(7.0, halfWt - ПРАВЫЙ_ОТСТУП));
                        const double STEP = 0.25;
                        int n = (int)(2.0 * maxOff / STEP) + 1;
                        double bestScore = double.MinValue;
                        for (int i = 0; i < n; i++)
                        {
                            double off = -maxOff + i * STEP;
                            double clear = ОценитьСмещение(road, pos, off);
                            if (clear > 150.0) clear = 150.0;                    // ★ насыщение
                            double score = clear - 4.0 * Math.Abs(off - right);  // ★ приоритет правой
                            if (score > bestScore + 0.5) { bestScore = score; bestOff = off; }
                        }
                        _committedLaneOffset = bestOff;
                        _committedLaneTick = Environment.TickCount;
                    }
                }

                // Рампа в м/с, ограничена реальной поперечной скоростью ПС.
                bestOff = ПодПроводом(bestOff);
                if (double.IsNaN(_lastTargetOffset)) _lastTargetOffset = bestOff;
                double latMax = Math.Max(0.4, скорость_abs * Math.Sin(0.30));
                double cap = latMax * World.прошлоВремени;
                double d = bestOff - _lastTargetOffset;
                if (d > cap) d = cap; else if (d < -cap) d = -cap;
                _lastTargetOffset += d;

                // Цель не отстаёт от факта больше чем на 1.2 м.
                const double MAX_ERR = 1.2;
                double errNow = положение.отклонение - _lastTargetOffset;
                if (errNow > MAX_ERR) _lastTargetOffset = положение.отклонение - MAX_ERR;
                else if (errNow < -MAX_ERR) _lastTargetOffset = положение.отклонение + MAX_ERR;

                if (_lastTargetOffset > lim) _lastTargetOffset = lim;
                if (_lastTargetOffset < -lim) _lastTargetOffset = -lim;
                _currentTargetOffset = _lastTargetOffset;

                // Диагностика знака — раз в 2 с, только для ПС игрока.
                if (this == DebugAttached && Environment.TickCount - _laneDbgTick > 2000)
                {
                    _laneDbgTick = Environment.TickCount;
                    Logger.Log("Trol.LaneDbg",
                        "halfW=" + (road.НайтиШирину(pos) / 2.0).ToString("0.0")
                        + " right=" + right.ToString("0.00")
                        + " committed=" + _committedLaneOffset.ToString("0.00")
                        + " tgt=" + _lastTargetOffset.ToString("0.00")
                        + " off=" + положение.отклонение.ToString("0.00")
                        + " queue=" + queueAtStop);
                }

                return _lastTargetOffset;
            }


            /// <summary>
            /// Расстояние до ближайшего препятствия, которое реально заденет
            /// ТС, если оно поедет по смещению off.
            /// Учитывает ширину и ТС, и самого препятствия.
            /// ЕДИНАЯ функция — используется и в выборе полосы, и в тормозе.
            /// </summary>
            private double ОценитьСмещение(Road road, double pos, double off)
            {
                // width уже хранит полуширину. На дороге записаны точки контура.
                double myHalf = Math.Max(width, 0.8);
                double minDist = 2000.0;

                foreach (Положение item in road.занятыеПоложения)
                {
                    if (item.comment == this) continue;
                    if (item.расстояние <= pos) continue;

                    double itemHalf = item.comment is Transport ? 0.0 : 1.2;

                    // Зазор между краями двух ТС.
                    double edgeGap = Math.Abs(item.отклонение - off) - myHalf - itemHalf;
                    if (edgeGap > 0.1) continue;  // не заденем

                    double d = item.расстояние - pos;
                    if (d < minDist) minDist = d;
                }

                if (_следующаяДорога != null && road.Длина - pos < 120.0)
                {
                    double baseDist = road.Длина - pos;
                    foreach (Положение item in _следующаяДорога.занятыеПоложения)
                    {
                        if (item.comment == this) continue;

                        double itemHalf = item.comment is Transport ? 0.0 : 1.2;

                        double edgeGap = Math.Abs(item.отклонение - off) - myHalf - itemHalf;
                        if (edgeGap > 0.1) continue;

                        double d = baseDist + item.расстояние;
                        if (d < minDist) minDist = d;
                    }
                }
               // if (this == DebugAttached && Environment.TickCount - _dbgLaneTick > 1000)
               // {
               //     _dbgLaneTick = Environment.TickCount;
               //     Logger.Log("Trol.Obst",
               //         "off=" + off.ToString("0.00")
               //         + " minDist=" + minDist.ToString("0.0"));
               // }
                return Math.Max(0.0, minDist - ПереднийСвес());
            }

            // Координаты model.xml заданы относительно начала соответствующей секции.
            private double ПереднийСвес()
            {
                double axle = модель.колёсныеПары[0].pos.x;
                double front = axle;
                foreach (DoublePoint p in модель.занятыеПоложения) front = Math.Max(front, p.x);
                return front - axle;
            }
            internal static double SignalSpeedLimit(double clearance, double dt)
            {
                // За шаг проходим v*dt, после него должен оставаться тормозной путь.
                const double decel = 1.8;
                double reaction = decel * Math.Max(0, dt);
                return Math.Sqrt(reaction * reaction + 2 * decel * Math.Max(0, clearance - 1.25)) - reaction;
            }

            internal static double SignalClearance(double distance, double overhang, double halfWidth, double angle)
            {
                // На повороте один из углов кузова выступает дальше середины бампера.
                double nose = overhang * Math.Cos(angle) + halfWidth * Math.Abs(Math.Sin(angle));
                return Math.Max(0.01, distance - Math.Max(overhang, nose));
            }

            // Проверяем живые координаты секций независимо от обновления дорожного
            // списка в Process_Input. Это также работает на стыках разных дорог.
            private double ЗазорВпереди(World world)
            {
                double c = Math.Cos(direction), s = Math.Sin(direction);
                double nose = модель.колёсныеПары[0].pos.x + ПереднийСвес();
                double gap = 2000.0;
                foreach (Transport t in world.транспорты)
                {
                    if (!(t is ОбычныйТроллейбус other) || other == this) continue;
                    for (int i = 0; i <= other.хвосты.Length; i++)
                    {
                        ЧастьТроллейбуса part = other.Найти_часть(i);
                        Double3DPoint delta = part.координаты - кузов.координаты;
                        double x = delta.x * c + delta.z * s - nose;
                        double y = delta.z * c - delta.x * s;
                        if (Math.Abs(delta.y) > 3.0 || x < -20 || x > 100 || Math.Abs(y) > 20) continue;
                        double angle = part.направление.x - direction;
                        double ca = Math.Cos(angle), sa = Math.Sin(angle);
                        if (ca < 0.5) continue;
                        DoublePoint[] points = i == 0 ? other.модель.занятыеПоложения
                            : other.модель.занятыеПоложенияХвостов[i - 1];
                        double left = double.MinValue, right = double.MaxValue;
                        double rear = double.MaxValue, front = double.MinValue;
                        foreach (DoublePoint p in points)
                        {
                            double along = x + ca * p.x - sa * p.y;
                            double lateral = y + sa * p.x + ca * p.y;
                            rear = Math.Min(rear, along);
                            front = Math.Max(front, along);
                            left = Math.Max(left, lateral);
                            right = Math.Min(right, lateral);
                        }
                        if (front < 0 || left < -width - 0.2 || right > width + 0.2) continue;
                        gap = Math.Min(gap, Math.Max(0.0, rear));
                    }
                }
                return gap;
            }

            private bool ДорогиСмежные(Road a, Road b)
            {
                if (a == null || b == null) return false;

                if (a.следующиеДороги != null)
                    foreach (Road r in a.следующиеДороги)
                        if (r == b) return true;

                if (b.предыдущиеДороги != null)
                    foreach (Road r in b.предыдущиеДороги)
                        if (r == a) return true;

                // Геометрический fallback — если связи не заполнены.
                DoublePoint endA = a.НайтиКоординаты(a.Длина, 0);
                DoublePoint startA = a.НайтиКоординаты(0, 0);
                DoublePoint endB = b.НайтиКоординаты(b.Длина, 0);
                DoublePoint startB = b.НайтиКоординаты(0, 0);

                return (endA - startB).Modulus < 8.0
                    || (startA - endB).Modulus < 8.0;
            }

            private Контактный_провод _speedFork;
            private double _forkSpeed;
            private double _wireLimit = 57.0 / 3.6;
            private double ОграничениеКС(double available, out double waitDistance, out bool coast, out bool leftSwitch)
            {
                waitDistance = double.PositiveInfinity;
                bool inside = false;
                coast = false;
                leftSwitch = false;
                const double cruise = 57.0 / 3.6;
                Контактный_провод fork = null;
                double nearest = 150;
                if (штанги != null)
                foreach (var pole in штанги)
                {
                    var wire = pole.Провод;
                    if (wire == null) continue;
                    double start = -(pole.position - wire.начало).Modulus;
                    double entry = double.PositiveInfinity;
                    for (int i = 0; wire != null && i < 64 && start < nearest; i++)
                    {
                        var exits = wire.следующие_провода;
                        bool split = exits != null && exits.Length > 1;
                        bool merge = wire.предыдущие_провода != null && wire.предыдущие_провода.Length > 1;
                        if (merge && (i > 0 || start >= -2))
                        {
                            nearest = start;
                            fork = wire;
                            break;
                        }
                        if (!split && !merge && wire.обесточенный)
                        {
                            entry = Math.Min(entry, start);
                            if (i == 0) inside = true;
                            // Оставляем запас для разгона на питаемом проводе.
                            if (available < start + wire.длина + 2.0)
                                waitDistance = Math.Min(waitDistance, Math.Max(0, entry - 5.0));
                            if (start <= Math.Max(2, скорость_abs * 0.65) &&
                                (i == 0 || скорость_abs > 1.8)) coast = true;
                        }
                        else entry = double.PositiveInfinity;
                        start += wire.длина;
                        if (split && start < nearest) { nearest = start; fork = wire; }
                        if (exits == null || exits.Length != 1) break;
                        wire = exits[0];
                    }
                }
                if (inside) waitDistance = double.PositiveInfinity;
                if (fork == null) { _speedFork = null; return cruise; }
                if (_speedFork == null || (_speedFork != fork &&
                    (_speedFork.начало - fork.начало).Modulus > 2 && (_speedFork.конец - fork.конец).Modulus > 2))
                    _forkSpeed = Cheats._random.Next(5, 21) / 3.6;
                _speedFork = fork;
                // Ветка под током идёт первой, как при ручном управлении.
                // Оставляем время на ступенчатый переход с торможения или тяги на М.
                if (fork.следующие_провода.Length > 1 && nearest <= Math.Max(2, скорость_abs * 1.8)
                    && скорость_abs <= _forkSpeed + 0.3)
                    leftSwitch = ВыбратьВеткуКС(fork) == fork.следующие_провода[0];
                return Math.Min(cruise, Math.Sqrt(_forkSpeed * _forkSpeed + 1.6 * Math.Max(0, nearest - 7)));
            }

            private Trip _parkingTrip;
            private double _parkingOffset;

            private void ВыбратьМестоОтстоя(World world, Road road, double pos)
            {
                if (штанги == null || штанги.Length == 0 || road.кривая || !НаУчасткеОтстоя(road))
                {
                    _parkingTrip = null;
                    return;
                }
                if (_parkingTrip == рейс) return;

                double limit = Math.Min(road.НайтиШирину(pos), road.НайтиШирину(road.Длина)) / 2
                    - width - 0.35;
                double step = Math.Max(3.6, 2 * width + 0.8);
                if (limit < step + width || road.Длина - pos < 15) return;

                // Выбираем ряд один раз при въезде. Оставляем встречную половину свободной.
                double bestRoom = -1;
                double outer = ПодПроводом(-Math.Min(7, limit));
                for (double offset = outer; offset <= -width; offset += step)
                {
                    double target = ПодПроводом(offset);
                    if (target < -limit || target > -width) continue;
                    double room = road.Длина - pos;
                    bool blocked = false;
                    foreach (Transport vehicle in world.транспорты)
                    {
                        if (vehicle == this || !(vehicle is ОбычныйТроллейбус other)) continue;
                        var front = other.текущее_положение;
                        if (front.Дорога != road) continue;
                        double ahead = front.расстояние - pos;
                        double clearance = width + other.width + 0.55;
                        if (ahead <= 0)
                        {
                            if (ahead > -6 && Math.Abs(front.отклонение - target) < clearance)
                                blocked = true;
                            continue;
                        }
                        double lane = other._parkingTrip != null && other._parkingTrip == other.рейс
                            ? other._parkingOffset : front.отклонение;
                        if (Math.Abs(lane - target) < clearance || Math.Abs(front.отклонение - target) < clearance)
                            room = Math.Min(room, ahead);
                    }
                    if (blocked || room <= bestRoom) continue;
                    bestRoom = room;
                    _parkingOffset = target;
                }
                if (bestRoom >= 0) _parkingTrip = рейс;
            }

            private double ПодПроводом(double target)
            {
                if (штанги == null) return target;
                double sum = 0;
                int count = 0;
                foreach (var pole in штанги)
                {
                    if (pole.Провод == null) continue;
                    DoublePoint span = pole.position - pole._основаниеXZ;
                    sum += span.y * Math.Cos(direction) - span.x * Math.Sin(direction);
                    count++;
                }
                if (count == 0) return target;
                double center = положение.отклонение + sum / count;
                return Math.Max(center - 2.7, Math.Min(center + 2.7, target));
            }

            private double _blockedTime, _retreatLeft, _retreatTime;
            private Трамвай _yieldTram;
            private DoublePoint _retreatStart;

            private bool СвободноСзади(World world, double distance)
            {
                var tail = Найти_часть(хвосты.Length);
                var points = хвосты.Length == 0 ? модель.занятыеПоложения : модель.занятыеПоложенияХвостов[хвосты.Length - 1];
                double rear = 0;
                foreach (var p in points) rear = Math.Min(rear, p.x);
                double heading = tail.направление.x;
                if (Math.Abs(НормУгл(heading - direction)) > 0.25) return false;
                var origin = tail.координаты;
                double c = Math.Cos(heading), s = Math.Sin(heading);
                for (int side = -1; side <= 1; side += 2)
                {
                    var corner = new Double3DPoint(origin.x + (rear - distance) * c - side * width * s,
                        origin.y, origin.z + (rear - distance) * s + side * width * c);
                    bool supported = false;
                    foreach (var hit in world.Найти_все_положения(corner))
                        if (hit.Дорога != null && !(hit.Дорога is Рельс) && Math.Abs(hit.высота) < 1.5)
                            supported = true;
                    if (!supported) return false;
                }
                foreach (Transport t in world.транспорты)
                {
                    if (t == this || (t.position - origin.XZPoint).Modulus > 80) continue;
                    var bus = t as ОбычныйТроллейбус;
                    var tram = t as Трамвай.ОбычныйТрамвай;
                    int count = bus != null ? bus.хвосты.Length : tram != null ? tram.хвосты.Length : 0;
                    for (int i = 0; i <= count; i++)
                    {
                        var center = bus != null ? bus.Найти_часть(i).координаты :
                            tram != null ? tram.Найти_часть(i).Координаты3D : t.Координаты3D;
                        var delta = center - origin;
                        if (Math.Abs(delta.y) > 3) continue;
                        double angle = bus != null ? bus.Найти_часть(i).направление.x :
                            tram != null ? tram.Найти_часть(i).направление.x : t.direction;
                        double ca = Math.Cos(angle - heading), sa = Math.Sin(angle - heading);
                        double x = delta.x * c + delta.z * s - rear, y = delta.z * c - delta.x * s;
                        double minX = 1e6, maxX = -1e6, minY = 1e6, maxY = -1e6;
                        foreach (var pt in i == 0 ? t.модель.занятыеПоложения : t.модель.занятыеПоложенияХвостов[i - 1])
                        {
                            double a = x + ca * pt.x - sa * pt.y, b = y + sa * pt.x + ca * pt.y;
                            minX = Math.Min(minX, a); maxX = Math.Max(maxX, a);
                            minY = Math.Min(minY, b); maxY = Math.Max(maxY, b);
                        }
                        if (minX <= 0.3 && maxX >= -distance - 0.6 - t.скорость_abs &&
                            minY <= width + 0.35 && maxY >= -width - 0.35) return false;
                    }
                }
                return true;
            }

            private bool ОсвободитьПути(World world)
            {
                if (!(система_управления is Система_управления.КП_Авто box)) return false;
                if (_yieldTram == null)
                {
                    if (скорость_abs > 0.1 || currentStop != null || !двери_закрыты || box.режим != 3)
                    { _blockedTime = 0; return false; }
                    _blockedTime += World.прошлоВремени;
                    if (_blockedTime < 2) return false;
                    _blockedTime = 1.5;
                    foreach (Transport t in world.транспорты)
                    {
                        if (!(t is Трамвай tram) || tram.скорость_abs > 0.2 || Math.Abs(t.Координаты3D.y - Координаты3D.y) > 2) continue;
                        var delta = t.position - position;
                        if (delta.Modulus > 28) continue;
                        double sin = Math.Sin(t.direction - direction);
                        if (Math.Abs(sin) < 0.35) continue;
                        double along = (delta.x * Math.Sin(direction) - delta.y * Math.Cos(direction)) / sin;
                        if (along < 0 || along > t.length0 + 7) continue;
                        double crossing = delta.x * Math.Cos(direction) + delta.y * Math.Sin(direction)
                            + along * Math.Cos(t.direction - direction);
                        double nose = модель.колёсныеПары[0].pos.x + ПереднийСвес();
                        double shift = nose + (t.width + width * Math.Abs(Math.Cos(t.direction - direction)) + 0.65) / Math.Abs(sin) - crossing;
                        if (shift < 0.45 || shift > 3 || !СвободноСзади(world, shift)) continue;
                        _yieldTram = tram;
                        _retreatStart = position;
                        _retreatTime = 0;
                        _retreatLeft = shift;
                        break;
                    }
                    if (_yieldTram == null) return false;
                }
                ClearTurn();
                поворотРуля = 0;
                _filtered_v = 0;
                double left = _retreatLeft - (position - _retreatStart).Modulus;
                _retreatTime += World.прошлоВремени;
                if (_retreatTime < 6 && left > 0.08 && двери_закрыты && СвободноСзади(world, left))
                {
                    box.режим = 1;
                    box.положение_педалей = скорость_abs < Math.Min(0.8, Math.Sqrt(2 * left)) ? 0.4 : -0.75;
                    return true;
                }
                _retreatLeft = 0;
                stand_brake = true;
                box.положение_педалей = -1;
                if (скорость_abs < 0.08)
                {
                    скорость = 0;
                    box.режим = 3;
                    var delta = position - _yieldTram.position;
                    double along = delta.x * Math.Cos(_yieldTram.direction) + delta.y * Math.Sin(_yieldTram.direction);
                    if (along < -Math.Abs(_yieldTram.length1) - 5 || delta.Modulus > 32 ||
                        !world.транспорты.Contains(_yieldTram) ||
                        (_retreatTime > 12 && _yieldTram.скорость_abs < 0.1 && along > _yieldTram.length0 + width + 1))
                    { _yieldTram = null; _blockedTime = 0; }
                }
                return true;
            }

            private bool _closingAtStop;
            private void ClearTurn()
            {
                _turnLatch = 0;
                _turnHoldTime = 0;
                указатель_поворота = 0;
            }
            private int _lastHoldLog;

            private void LogHold(double signal, double obstacle, double conflict, double stop, double wire)
            {
                if (this != DebugAttached || unchecked((uint)(Environment.TickCount - _lastHoldLog)) < 2000) return;
                _lastHoldLog = Environment.TickCount;
                Logger.Log("Bus.Hold", string.Format("signal={0:F1} obstacle={1:F1} conflict={2:F1} stop={3:F1} wire={4:F1}",
                    signal, obstacle, conflict, stop, wire));
            }

            public override void АвтоматическиУправлять(World мир)
            {
                stand_brake = false;
                указатель_поворота = 0;
                if (_closingAtStop)
                {
                    if (!двери_закрыты)
                    {
                        stand_brake = true;
                        система_управления.автоматически_управлять(0, 0, -1);
                        return;
                    }
                    _closingAtStop = false;
                    if (currentStop != null && nextStop == currentStop)
                    {
                        stopIndex++;
                        nextStop = null;
                        базоваяОстановка = null;
                    }
                    currentStop = null;
                    _timeSinceStopLeft = 0;
                }

                if (положение.Дорога == null)
                {
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 0.0, 0);
                    return;
                }
                

                Road road = положение.Дорога;
                double pos = положение.расстояние;

                bool вПаркеСейчас = ПаркСодержитПуть(road);
                bool проезд = вПаркеСейчас && СквознойРейс(мир, road);
                if (вПаркеСейчас && !проезд && скорость_abs < 0.5)
                {
                    ClearTurn();
                    СтоянкаВДепо();
                    if (штанги != null)
                        foreach (var pole in штанги)
                        {
                            pole.поднимается = false;
                            pole.Провод = null;
                        }
                    поворотРуля = 0;
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 0.0, 0);
                    return;
                }
                if (!ЗакрытьДверьДепо())
                {
                    stand_brake = true;
                    система_управления.автоматически_управлять(0, 0, 0);
                    return;
                }
                // Не прерываем подъём штанг при ожидании сигнала, очереди или отправления.
                ОбновитьШтанги(мир, road);
                включены_фары = включен;
                if (рейс != null && мир.time < рейс.время_отправления)
                {
                    // После загрузки на отстое цель по умолчанию указывает на ось дороги.
                    // При отправлении проверяем зазор в своём ряду.
                    if (!вПаркеСейчас)
                        _currentTargetOffset = _committedLaneOffset = _lastTargetOffset = положение.отклонение;
                    ClearTurn();
                    stand_brake = true;
                    поворотРуля = 0.0;
                    включены_фары = false;

                    система_управления.автоматически_управлять(0.0, 0.0, 0);
                    return;
                }

                ОбновитьРейс();
                UpdateTripStops();
                // На первом кадре после появления рейса — таймер «далеко от остановки».
                if (_timeSinceStopLeft < 0.0) _timeSinceStopLeft = 100.0;

                // ★ Обновляем _следующаяДорога из маршрута — раз в кадр.
                //   Без этого весь дальнейший расчёт (курс КС, руль, поворотники,
                //   торможение у поворота) идёт по устаревшему или пустому значению.
                //
                //   Логика:
                //     1) Пытаемся получить следующий сегмент маршрута.
                //     2) Если пат не найден и ПС не в тупике — берём геометрически
                //        ближайшую ветку (fallback). Это нужно для случаев, когда
                //        рейс «сбился» (ПС случайно уехал не туда из-за столкновения).
                //     3) Если и это не удалось — оставляем null: блок «тупик» ниже
                //        остановит ПС.
                _следующаяДорога = НайтиСледующуюДорогу(road);

                // ★ Если recovery вернул сегмент, физически не примыкающий к нашему —
                //   НЕ используем его для руля. Иначе автобус уедет в газон.
                if (_следующаяДорога != null)
                {
                    bool adjacent = false;

                    if (road.следующиеДороги != null)
                        for (int i = 0; i < road.следующиеДороги.Length; i++)
                            if (road.следующиеДороги[i] == _следующаяДорога) { adjacent = true; break; }

                    if (!adjacent)
                    {
                        DoublePoint endCur = road.НайтиКоординаты(road.Длина - 0.5, 0);
                        DoublePoint startNext = _следующаяДорога.НайтиКоординаты(0.5, 0);
                        if ((startNext - endCur).Modulus > 25.0)
                        {
                            _следующаяДорога = null;
                        }
                    }
                }

                // ★ Если маршрут внезапно «прыгнул» на несмежный сегмент — не доверяем
                //   ему ни для руля, ни для тормозов, ни для поворотников. Лучше ехать
                //   прямо по текущей дороге, чем крутить руль в упор.
                if (_следующаяДорога != null && !ДорогиСмежные(road, _следующаяДорога))
                    _следующаяДорога = null;

                // ★ Если рейса нет — ИИ не ищет маршрут. Пустая _следующаяДорога
                //   включит «тупиковую» защиту, и ПС либо поедет по свободной ветке,
                //   либо остановится.
                if (рейс == null || рейс.pathes == null || рейс.pathes.Length == 0)
                {
                    _следующаяДорога = null;
                }
                else
                {
                    _следующаяДорога = НайтиСледующуюДорогу(road);

                    bool terminus = рейс_index == рейс.pathes.Length - 1 && рейс.pathes[рейс_index] == road;
                    if (!terminus && _следующаяДорога == null)
                    {
                        _следующаяДорога = ВосстановитьМаршрутПоПозиции(road, pos);
                    }

                    // ★ Последний резерв: если и recovery не сработал, идём по
                    //   физическим следующихДороги текущей дороги в сторону,
                    //   ближайшую к направлению движения. Лучше ехать по одной из
                    //   физических веток, чем целиком потерять маршрут — иначе
                    //   _следующаяДорога == null, и автобус сходит со сплайна.
                    if (!terminus && _следующаяДорога == null
                        && road.следующиеДороги != null
                        && road.следующиеДороги.Length > 0)
                    {
                        Road bestPhys = null;
                        double bestDiff = double.MaxValue;

                        for (int k = 0; k < road.следующиеДороги.Length; k++)
                        {
                            Road cand = road.следующиеДороги[k];
                            if (cand == null) continue;

                            double d = Math.Abs(new DoublePoint(
                                cand.направления[0] - direction).Angle);
                            if (d < bestDiff) { bestDiff = d; bestPhys = cand; }
                        }

                        _следующаяДорога = bestPhys;
                    }
                }

                // ★ Тупик: нет ни маршрутного, ни физического продолжения.
                //   НО если это последний трек рейса — доезжаем до его конца,
                //   остановку у торца делает блок «конечная» ниже.
                bool последнийТрекРейса = рейс != null
                    && рейс.pathes != null
                    && рейс.pathes.Length > 0
                    && рейс_index == рейс.pathes.Length - 1
                    && рейс.pathes[рейс_index] == road;

                if (_следующаяДорога == null
                    && (road.следующиеДороги == null || road.следующиеДороги.Length == 0)
                    && !последнийТрекРейса)
                {
                    stand_brake = true;
                    скорость = 0.0;
                    система_управления.автоматически_управлять(0.0, 5.0, -1);
                    return;
                }

                // ★ Если stopIndex ушёл за пределы списка — не оставляем маршрут
                //   «без остановок»: либо ставим на последнюю, либо сразу обнуляем.
                if (рейс != null && рейс.tripStopList != null && рейс.tripStopList.Count > 0
                    && stopIndex >= рейс.tripStopList.Count)
                {
                    stopIndex = рейс.tripStopList.Count;
                    nextStop = null;
                    currentStop = null;
                    базоваяОстановка = null;
                }

                // ★ Если nextStop == null, но маршрут ещё не закончился — восстанавливаем
                //   указатель из tripStopList по stopIndex.
                if (рейс != null && рейс.tripStopList != null
                    && nextStop == null && stopIndex < рейс.tripStopList.Count)
                {
                    UpdateTripStops();


                    _lastSkippedStop = null;   // ← сброс, когда перешли к следующей остановке
                }


                double dStop = РасстояниеДоОстановки(road, pos);
                double dSignal = РасстояниеДоСигнала(road, pos, _следующаяДорога);
                if (dSignal < 250)
                    dSignal = SignalClearance(dSignal, ПереднийСвес(), width, direction - road.НайтиНаправление(pos));
                // Не позволяем переднему углу пересечь линию даже при поздней смене фазы.
                if (dSignal < 250 && скорость > 0 && World.прошлоВремени > 0)
                    скорость = Math.Min(скорость, SignalSpeedLimit(dSignal, World.прошлоВремени));
                bool signalBrake = ТормозитьПередСигналом(dSignal);
                if (signalBrake) stand_brake = true;
                if (ОсвободитьПути(мир)) return;
                double conflict = ДоКонфликта(мир, _следующаяДорога);
                if (railClearance < 20000 && скорость > 0 && World.прошлоВремени > 0)
                    скорость = Math.Min(скорость, SignalSpeedLimit(railClearance, World.прошлоВремени));
                double dEndOfRoad = road.Длина - pos;

                ВыбратьМестоОтстоя(мир, road, pos);
                if (_parkingTrip != null) _currentTargetOffset = ПодПроводом(_parkingOffset);
                double berth = TerminalClearance(мир, road, pos);
                if (berth <= 0.5 && скорость_abs < 0.3)
                {
                    включены_фары = false;
                    ClearTurn();
                    stand_brake = true;
                    _filtered_v = 0;
                    система_управления.автоматически_управлять(0, 0, -1);
                    return;
                }
                if (проезд)
                    _currentTargetOffset = ПроездВПарке(road, pos);
                double dObstacleMyLane = Math.Min(ЗазорВпереди(мир),
                    Math.Min(ОценитьСмещение(road, pos, положение.отклонение),
                             ОценитьСмещение(road, pos, _currentTargetOffset)));

                // Резерв на отпускание газа и нарастание тормозного усилия.
                double free = Math.Max(0.0, dObstacleMyLane - 3.0 - 0.65 * скорость_abs);
                double obstacleCap = Math.Sqrt(2.0 * 1.5 * free);
                // ────── Целевая скорость ──────
                double v = AIHelpers.MaxSpeed;

                // ★ safeV работаем только пока остановка ВПЕРЕДИ (dStop > 0).
                //   Иначе при малейшем перелёте (dStop < 0) v навсегда становится 0,
                //   и автобус застревает.
                // ★ Снижаем скорость только пока остановка ВПЕРЕДИ. safeV гасит ход
                //   за 1 м до знака, чтобы не проскочить. Всё остальное — по общей логике.
                if (nextStop != null && dStop > 0.0 && dStop < 400.0)
                {
                    v = Math.Min(v, AIHelpers.SpeedForBraking(dStop, AIHelpers.DecelStop, AIHelpers.BufferStop));

                    double safeV = Math.Sqrt(2.0 * 0.7 * Math.Max(0.0, dStop - 1.0));
                    if (v > safeV) v = safeV;
                }

                double signalCap = double.PositiveInfinity;
                if (dSignal < 250)
                {
                    double room = Math.Max(0, dSignal - AIHelpers.BufferSignal);
                    // Запас на отпускание тяги и нарастание тормозного усилия.
                    signalCap = Math.Sqrt(0.45 * 0.45 + 1.8 * room) - 0.45;
                    v = Math.Min(v, signalCap);
                }
                
                
                v = Math.Min(v, obstacleCap);
                if (free <= 0.0 || dObstacleMyLane <= 3.2)
                {
                    _filtered_v = 0.0;
                    _stuckFrames = 0;
                    stand_brake = true;
                    LogHold(dSignal, dObstacleMyLane, conflict, dStop, double.PositiveInfinity);
                    система_управления.автоматически_управлять(0.0, 5.0, -1);
                    if (система_управления is Система_управления.КП_Авто gearbox)
                        gearbox.положение_педалей = -1.0;
                    return;
                }
                // Учитываем время сброса тяги и набора тормозных позиций.
                double crossingRoom = Math.Min(berth, Math.Max(0, conflict - 1.0));
                double crossingCap = Math.Sqrt(0.65 * 0.65 + 2 * crossingRoom) - 0.65;
                if (conflict <= 1.05 && скорость_abs < 0.2)
                    stand_brake = true;
                // Последний рубеж, только если уже на этом шаге будет занят габарит.
                if (conflict <= скорость_abs * World.прошлоВремени && скорость > 0)
                {
                    stand_brake = true;
                    скорость = 0;
                }


                double vLen = length0 + length1;
                if (vLen < 5.0) vLen = 12.0;
                double lenF = Math.Max(1.0, Math.Min(1.8, vLen / 12.0));

                // ★ Меряем кривизну фактически, флаг карты может врать.
                double curvMeas = RouteHints.КривизнаНа(road, pos, 20.0);
                if (Math.Abs(curvMeas) > 0.004)          // R < 250 м
                {
                    double Rm = 1.0 / Math.Abs(curvMeas);
                    v = Math.Min(v, RouteHints.SpeedForCurveLong(Rm, lenF));
                }

                if (_следующаяДорога != null)
                {
                    double curvNext = RouteHints.КривизнаНа(_следующаяДорога, 0.0, 20.0);
                    if (Math.Abs(curvNext) > 0.004)
                    {
                        double Rn = 1.0 / Math.Abs(curvNext);
                        double vc = RouteHints.SpeedForCurveLong(Rn, lenF);
                        double va = Math.Sqrt(vc * vc + 2.0 * 2.0 * Math.Max(0.0, dEndOfRoad));
                        v = Math.Min(v, va);
                    }
                }

                // ═══════════════════════════════════════════════════════════════
                // ★ Уклон считаем ЗАРАНЕЕ — до тормозных блоков. Он нужен,
                //   чтобы решить, можно ли вообще тормозить у стыка/перекрёстка.
                //   На подъёме тормозить нельзя: теряется инерция, и
                //   троллейбус вязнет на середине горки.
                // ═══════════════════════════════════════════════════════════════
                double slopeCur = road.НайтиНаправлениеY(pos);
                double slopeNext = 0.0;
                if (_следующаяДорога != null && dEndOfRoad < 30.0)
                    slopeNext = _следующаяДорога.НайтиНаправлениеY(0.0);
                double slope = Math.Max(slopeCur, slopeNext);

                // ★ Порог «мы на горке». 0.008 рад ≈ 0.8 % уклона —
                //   на подъёме выше этого тормозить у стыка бессмысленно.
                bool onHill = slope > 0.008;

                // ────── Тормоз у поворота ──────
                // На горке тормозим только у ОЧЕНЬ резких поворотов (>60°),
                // иначе теряем скорость, которую потом не вернём.
                if (_следующаяДорога != null)
                {
                    double ang = AIHelpers.ОтклонениеПродолжения(road, _следующаяДорога);
                    bool sharpTurn = Math.Abs(ang) > Math.PI / 3.0;
                    if (!onHill || sharpTurn)
                        {
                        double turnSpeed = AIHelpers.SpeedForTurn(ang, 0);
                        v = Math.Min(v, Math.Sqrt(turnSpeed * turnSpeed + 2.4 * Math.Max(0, dEndOfRoad - 5)));
                    }
                }

                // ────── Тормоз у перекрёстка с реальным поворотом ──────
                if (!onHill && road.следующиеДороги.Length > 1 && _следующаяДорога != null)
                {
                    double angJ = Math.Abs(AIHelpers.ОтклонениеПродолжения(road, _следующаяДорога));
                    if (angJ > 0.5) v = Math.Min(v, AIHelpers.SpeedForJunction(dEndOfRoad));
                }

                if (ПаркСодержитПуть(road))
                    v = Math.Min(v, AIHelpers.MaxSpeedDepot);

                // ────── Стоянка ──────

                // ★ Ручное управление дверьми игроком имеет приоритет.
                //   Пока игрок не закроет двери сам, AI не трогает их и не
                //   продвигает stopIndex. Иначе после ручного вмешательства
                //   автобус уезжает со «зажатой» стоянкой и уходит со сплайна.
                if (_игрокОткрылДвериВручную)
                {
                    v = 0;
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 5.0, -1);

                    if (двери_закрыты)
                    {
                        _игрокОткрылДвериВручную = false;

                        // Прогресс по остановке — только если мы всё ещё
                        // находимся рядом с ней (в зоне ±15 м).
                        if (nextStop != null && dStop > -15.0 && dStop < 8.0)
                        {
                            stopIndex++;
                            nextStop = null;
                            currentStop = null;
                            базоваяОстановка = null;
                            _timeSinceStopLeft = 0.0;
                        }
                    }
                    return;
                }

                if (nextStop != null)
                {
                    // ★ Зона остановки расширена: от +6 м до −12 м.
                    //   Внутри неё мы ещё считаем, что «на остановке».
                    //   За −12 — остановка пропущена.
                    const double STOP_ZONE_NEAR = 6.0;
                    const double STOP_ZONE_FAR = -12.0;

                    if (dStop <= STOP_ZONE_NEAR && dStop > STOP_ZONE_FAR)
                    {
                        // ★ Порог остановки: либо скорость совсем мала,
                        //   либо мы уже почти у знака и еле ползём.
                        //   Раньше было жёсткое `< 0.3`, из-за чего автобус
                        //   на 0.44 м/с проскакивал всю зону и скипал остановку.
                        bool shouldStop = скорость_abs < 0.5
                                       || (dStop < 2.0 && скорость_abs < 1.8);

                        if (shouldStop)
                        {
                            stand_brake = true;
                            v = 0;

                            if (осталось_стоять <= 0.0)
                            {
                                осталось_стоять = 8.0 + Cheats._random.NextDouble() * 5.0;
                                if (базоваяОстановка != null && базоваяОстановка.serviceStop)
                                {
                                    осталось_стоять = 1.0 + Cheats._random.NextDouble() * 3.0;
                                    стоим_с_закрытыми_дверями = true;
                                }
                                currentStop = nextStop;      // ★ для HUD: мы реально стоим на этой остановке
                            }
                            else
                            {
                                if (стоим_с_закрытыми_дверями)
                                    осталось_стоять -= World.прошлоВремени;
                                else
                                {
                                    ОткрытьДвери(true);
                                    if (двери_открыты) осталось_стоять -= World.прошлоВремени;
                                }

                                if (осталось_стоять <= 0.0)
                                {
                                    ОткрытьДвери(false);
                                    осталось_стоять = 0;
                                    стоим_с_закрытыми_дверями = false;
                                    _closingAtStop = true;
                                    ClearTurn();

                                }
                            }
                        }
                        else
                        {
                            // ★ Тормозная кривая к точке +0.3 м до знака.
                            //   Коэффициент 1.8 (был 1.2) — тормозим резче,
                            //   чтобы успеть до конца зоны.
                            double vStop = Math.Sqrt(2.0 * 1.8 * Math.Max(0.0, dStop - 0.3));
                            v = Math.Min(v, vStop);
                            stand_brake |= signalBrake;
                        }
                    }
                    else if (dStop < STOP_ZONE_FAR)
                    {
                        if (!ReferenceEquals(_lastSkippedStop, nextStop))
                        {
                            _lastSkippedStop = nextStop;
                            Logger.Log("Trol.AI",
                                "перелёт остановки на dStop=" + dStop.ToString("0.0") +
                                " м, скорость=" + скорость_abs.ToString("0.00"));
                        }

                        ОткрытьДвери(false);
                        осталось_стоять = 0;
                        стоим_с_закрытыми_дверями = false;
                        stopIndex++;
                        nextStop = null;
                        currentStop = null;
                        базоваяОстановка = null;
                        _timeSinceStopLeft = 0.0;
                    }
                }

                // ★ Все остановки рейса обслужены — это конечная. Стоим и ждём
                //   следующий рейс наряда, а не едем дальше по физическим веткам.
                // ═══════════════════════════════════════════════════════════════
                //  ★ КОНЕЧНАЯ = ПОСЛЕДНИЙ ТРЕК РЕЙСА.
                //    После последней остановки ПС ОБЯЗАН доехать до конца маршрута.
                //    Встаём только когда одновременно:
                //      • все остановки обслужены,
                //      • мы физически на последнем сплайне рейса,
                //      • до его конца ≤ 3 м.
                // ═══════════════════════════════════════════════════════════════
                bool всеОстановкиОбслужены = рейс != null
                    && рейс.tripStopList != null
                    && рейс.tripStopList.Count > 0
                    && stopIndex >= рейс.tripStopList.Count
                    && nextStop == null;

                bool наПоследнемТреке = рейс != null
                    && рейс.pathes != null
                    && рейс.pathes.Length > 0
                    && рейс_index >= 0
                    && рейс_index == рейс.pathes.Length - 1
                    && рейс.pathes[рейс_index] == road;

                if (всеОстановкиОбслужены && наПоследнемТреке && dEndOfRoad <= 3.0
                    && !ПаркСодержитПуть(road))
                {
                    включены_фары = false;
                    if (_terminusLoggedTrip != рейс)
                    {
                        _terminusLoggedTrip = рейс;
                        Logger.Log("Trol.Term",
                            "конечная достигнута: road='" + (road.name ?? "?")
                            + "' idx=" + рейс_index + "/" + (рейс.pathes.Length - 1)
                            + " dEnd=" + dEndOfRoad.ToString("0.0"));
                    }
                    ClearTurn();
                    ОткрытьДвери(false);
                    поворотРуля = 0.0;
                    v = 0.0;
                    _filtered_v = 0.0;
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 5.0, -1);
                    return;
                }

                // ★ Ещё едем по последнему треку — тормозная кривая к его торцу,
                //   чтобы не влететь в газон за концом сплайна.
                if (всеОстановкиОбслужены && наПоследнемТреке)
                {
                    double vEnd = Math.Sqrt(2.0 * 1.2 * Math.Max(0.0, dEndOfRoad - 2.5));
                    v = Math.Min(v, Math.Max(0.8, vEnd));
                }

                // ────── Руль ──────
                УправлятьРулём(road, pos, dEndOfRoad, dStop);

                // При повторном захвате провода не отменяем подъём исправной штанги.
                // Без тяги продолжаем учитывать сигнал, помехи и остановки.
                if (!штанги_подняты) v = Math.Min(v, 3.0);

                // ────── Отправка ──────
                double distSend = Math.Min(conflict, 250);

                // ★ ВАЖНО: включаем dStop в distSend не только пока он положительный,
                //   но и пока мы внутри зоны остановки (до -5 м). Иначе, едва переехав
                //   знак, контроллер получает «расстояние = длина дороги» и отпускает
                //   тормоза — автобус катится мимо павильона и скипает остановку.
                if (nextStop != null && dStop > -5.0 && dStop < distSend) distSend = dStop;
                if (dSignal > 0.0 && dSignal < distSend) distSend = dSignal;

                // ★ distSend берём из dObstacleMyLane, а не из dObstacle.
                //   dObstacle игнорировал поперечное смещение и возвращал расстояние
                //   до машин, стоящих на 8–10 м сбоку. Контроллер получал «5 м до стопа»
                //   и вставал в пол. dObstacleMyLane учитывает, что мы уже сместились
                //   от этих машин и они нам не мешают.
                if (dObstacleMyLane > 1.0 && dObstacleMyLane < distSend) distSend = dObstacleMyLane;

                // ★ Нижняя граница — не 5 м, а 0.5 м. КП_Авто внутри сам ограничивает
                //   знаменатель через Math.Max(..., 0.6), так что 0.5 м — безопасно.
                //   Пятиметровый пол сдвигал тормозную кривую на целую остановку вперёд.
                if (distSend < 0.5) distSend = 0.5;

                if (v < -3.0) v = -3.0;

                // ────── Поворотники ──────
                // Логика:
                //   - за 30 м до остановки — правый;
                //   - за 30 м до поворота на другую дорогу — по стороне;
                //   - иначе выключены.
                const double TURN_RANGE = 30.0;
                const double CURV_ON = 0.010;   // 1/м → R ≤ 100 м: включаем
                const double CURV_OFF = 0.005;   // 1/м → R ≥ 200 м: гасим (гистерезис)
                const double BEND_HOLD = 0.8;    // с — удержание между соседними дугами

                // ★ Кривизна ТЕКУЩЕГО сплайна впереди. Меряем по геометрии дороги,
                //   а не по курсу кузова — иначе сигнал мигал бы от рыскания руля.
                double curvAhead = 0.0;
                {
                    double probe = Math.Min(15.0, road.Длина - pos);
                    if (probe >= 3.0)
                    {
                        double d = new DoublePoint(
                            road.НайтиНаправление(pos + probe) - road.НайтиНаправление(pos)).Angle;
                        curvAhead = d / probe;
                    }
                }

                // Знак: >0 — влево, <0 — вправо (та же конвенция, что у ОтклонениеПродолжения).
                int bendDir = 0;
                if (curvAhead > CURV_ON) bendDir = -1;
                else if (curvAhead < -CURV_ON) bendDir = 1;

                if (bendDir != 0)
                {
                    _turnLatch = bendDir;
                    _turnHoldTime = BEND_HOLD;
                }
                else if (_turnLatch != 0)
                {
                    // Дуга кончилась — держим ещё немного, чтобы не мигало на стыке
                    // двух последовательных кривых сплайнов.
                    if (Math.Abs(curvAhead) > CURV_OFF) _turnHoldTime = BEND_HOLD;
                    else _turnHoldTime -= World.прошлоВремени;
                    if (_turnHoldTime <= 0.0) { _turnLatch = 0; _turnHoldTime = 0.0; }
                }

                bool turningNow = _turnLatch != 0 && Math.Abs(curvAhead) > CURV_OFF;

                int want = 0;
                if (turningNow)
                {
                    want = _turnLatch;                 // ★ идём по дуге — сигнал держится
                }
                else if (nextStop != null && dStop > 0 && dStop < TURN_RANGE &&
                    _currentTargetOffset < положение.отклонение - 0.35)
                {
                    want = 1;                          // остановка справа
                }
                else if (_turnLatch != 0)
                {
                    want = _turnLatch;                 // короткое удержание после дуги
                }
                else if (_следующаяДорога != null && dEndOfRoad < TURN_RANGE)
                {
                    double angJ = AIHelpers.ОтклонениеПродолжения(road, _следующаяДорога);
                    if (angJ > 0.35) want = -1;
                    else if (angJ < -0.35) want = 1;
                }

                if (currentStop != null || (скорость_abs < 0.1 && (stand_brake || conflict < 4)))
                {
                    ClearTurn();
                    want = 0;
                }
                else if (!turningNow && Math.Abs(_currentTargetOffset - положение.отклонение) > 0.5)
                    want = _currentTargetOffset > положение.отклонение ? -1 : 1;
                if (want != 0) аварийная_сигнализация = false;
                указатель_поворота = want;

                if (_следующаяДорога != null && !ДорогиСмежные(road, _следующаяДорога))
                {
                    // Не используем неадъяцентную дорогу для руля/обгонов/поворотников —
                    // это «мусорный» сегмент после восстановления.
                    _следующаяДорога = null;
                }

                // ★ Обновляем таймер «после остановки».
                _timeSinceStopLeft += World.прошлоВремени;


                // ★ Минимальный «ползучий» ход. Если AI посчитал v близко к нулю из-за
                //   кривой/поворота, но мы НЕ у остановки/сигнала/помехи — не даём
                //   автобусу замереть навсегда. Он должен хотя бы медленно катиться.
                bool criticalStop = nextStop != null && dStop <= 6.0 && dStop > -5.0;
                bool criticalSignal = dSignal > 0.0 && dSignal < 5.0;
                bool criticalObstacle = dObstacleMyLane < 8.0;

                // ★ В течение 2 секунд после отхода от остановки не применяем
                //   crawl-минимум. Иначе ПС трогается с остановки, в том же кадре
                //   получает v = 1.5, и вместо спокойного старта дёргается.
                bool justLeftStop = _timeSinceStopLeft < 2.0;

                if (!criticalStop && !criticalSignal && !criticalObstacle && !justLeftStop)
                {
                    double crawlMin = (slope > 0.01) ? 3.5 : 1.5;
                    if (v < crawlMin) v = crawlMin;
                }

                double halfW = road.НайтиШирину(pos) / 2.0;
                double myHalfV = Math.Max(0.8, Math.Min(1.6, width));
                double overV = Math.Abs(положение.отклонение) - (halfW - myHalfV - 0.25);
                if (overV > 0.0) v = Math.Min(v, 3.0);   // ≤11 км/ч пока возвращаемся

                // ★ Если ПС отклонился от осевой больше, чем на ширину дороги — мы уже
                //   не на проезжей части. Глушим ход, чтобы не «уезжать» дальше.
                ЛогСъезда(мир, "ai");
                if (Math.Abs(положение.отклонение) > halfW + 1.0)
                {
                    v = 0.0;
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 5.0, -1);
                    Logger.Log("Trol.OffRoad", "отклонение=" + положение.отклонение.ToString("0.0")
                        + " > " + (halfW + 1.0).ToString("0.0")
                        + " road='" + (road.name ?? "?") + "'");
                    return;
                }

                v = Math.Min(v, Math.Min(_curveSpeedCap, obstacleCap));

                double vBase = v;    // для лога — что было в самом начале
                // ★ Раз в 2 секунды пишем состояние AI. Если что-то застряло — по логу
                //   сразу видно, где именно: в зоне стоянки, в перелёте, у сигнала и т.д.
              //  if (Environment.TickCount - _busAiDiagTick > 2000)
              //  {
              //      _busAiDiagTick = Environment.TickCount;
              //      Logger.Log("Bus.AI",
              //          "dStop=" + dStop.ToString("0.0") +
              //           " dSignal=" + dSignal.ToString("0.0") +
              //           " dObs=" + dObstacle.ToString("0.0") +
              //           " nextStop=" + (nextStop != null ? "yes" : "null") +
              //           " vBase=" + vBase.ToString("0.00") +
              //           " vEnd=" + v.ToString("0.00") +
              //           " режим=" + (система_управления is Система_управления.КП_Авто
              //                           ? ((Система_управления.КП_Авто)система_управления).текущий_режим
              //                           : "-") +
              //           " пед=" + (система_управления is Система_управления.КП_Авто
              //                           ? ((Система_управления.КП_Авто)система_управления).положение_педалей.ToString("0.00")
              //                           : "-") +
              //           " ост_ст=" + осталось_стоять.ToString("0.00") +
              //           " двери=" + двери_открыты +
              //           " скор=" + скорость.ToString("0.00"));
              //  }

                // ★ Аварийный выход: если скорость == 0 > 3 секунд при v > 1,
                //   сбрасываем режим контроллера в D и даём короткий импульс газа.
                if (!criticalObstacle && v > 1.0 && Math.Abs(скорость) < 0.05)
                {
                    _stuckFrames++;
                    if (_stuckFrames > 90)   // ~3 сек при 30 FPS
                    {
                      //  Logger.Log("Bus.Unstick",
                      //      "Принудительный старт: v=" + v.ToString("0.00") +
                      //      " dStop=" + dStop.ToString("0.0") +
                      //      " режим=" + (система_управления is Система_управления.КП_Авто
                      //                      ? ((Система_управления.КП_Авто)система_управления).текущий_режим
                      //                      : "-"));
                      
                        if (система_управления is Система_управления.КП_Авто)
                        {
                            var к = (Система_управления.КП_Авто)система_управления;
                            к.режим = 3;              // D
                            к.положение_педалей = 0.5; // лёгкий газ
                        }
                        stand_brake |= signalBrake;
                        _stuckFrames = 0;
                    }
                }
                else
                {
                    _stuckFrames = 0;
                }

                // ★ На подъёме поднимаем позицию контроллера, но НЕ каждый кадр —
                //   иначе 0→T1→T2 мелькают с частотой 30–60 Гц. Шаг раз в 0.4 сек
                //   и плавное ступенчатое возрастание.
                if (!criticalObstacle && slope > 0.01 && скорость_abs < v - 2.0)
                {
                    if (Environment.TickCount - _lastSlopeBoostTick > 400)
                    {
                        _lastSlopeBoostTick = Environment.TickCount;

                        if (система_управления is Система_управления.КП_Авто)

                        {
                            var к = (Система_управления.КП_Авто)система_управления;
                            if (к.положение_педалей < 1.0) к.положение_педалей += 0.05;
                        }
                    }
                }

                // ★ Сглаживаем v между кадрами: 0.25 новой + 0.75 старой.
                //   Иначе любые мелкие колебания dStop/dSignal/dEndOfRoad немедленно
                //   превращаются в скачки контроллера. На выходе — плавный набор
                //   и сброс позиций (Х1 → Х2 → Х3 без мельканий).
                double available = Math.Min(dObstacleMyLane - 3.0, conflict - 1.0);
                if (dSignal < 250) available = Math.Min(available, dSignal - AIHelpers.BufferSignal);
                if (nextStop != null && dStop > 0 && dStop < 250) available = Math.Min(available, dStop - 1);
                double wireCap = _wireLimit = ОграничениеКС(available, out double waitDistance, out bool coast, out bool leftSwitch);
                if (!double.IsInfinity(waitDistance))
                {
                    distSend = Math.Min(distSend, Math.Max(0.5, waitDistance));
                    double brakingRoom = Math.Max(0, waitDistance - 0.65 * скорость_abs);
                    crossingCap = Math.Min(crossingCap, Math.Sqrt(2 * brakingRoom));
                    if (waitDistance < 0.5 && скорость_abs < 0.3) stand_brake = true;
                }
                v = Math.Min(v, Math.Min(wireCap, crossingCap));
                if (Math.Abs(v - _filtered_v) > 5.0)
                    _filtered_v = v;   // большой скачок — принимаем сразу
                else if (v < _filtered_v)
                    _filtered_v = _filtered_v * 0.4 + v * 0.6;   // ★ тормозим резче
                else
                    _filtered_v = _filtered_v * 0.75 + v * 0.25; // газ — плавно

                _filtered_v = Math.Min(signalCap, Math.Min(_filtered_v, Math.Min(obstacleCap, Math.Min(wireCap, crossingCap))));
                // Удерживаем остановившийся ПС до смены фазы. В начале следующего
                // шага stand_brake сбрасывается, поэтому зелёный сразу разрешает ход.
                if (dSignal <= AIHelpers.BufferSignal && скорость_abs < 0.2)
                    stand_brake = true;
                if (stand_brake) _filtered_v = 0.0;
                if (_filtered_v < 0.1) LogHold(dSignal, dObstacleMyLane, conflict, dStop, waitDistance);
                ЛогДвижения(road, pos, dStop, dObstacleMyLane, _filtered_v);
                система_управления.автоматически_управлять(_filtered_v, distSend, leftSwitch ? 0 : coast && скорость_abs > 0.3 ? 1 : -1);

                if (система_управления is Система_управления.КП_Авто bus && скорость_abs >= 56.7 / 3.6)
                    bus.положение_педалей = Math.Min(0, bus.положение_педалей);
            }

            // ============================================================
            //  Поиск следующей дороги маршрута
            // ============================================================
            private Road НайтиСледующуюДорогу(Road road)
            {

                if (рейс == null || рейс.pathes == null || рейс.pathes.Length == 0)
                    return null;

                if (рейс_index >= 0 && рейс_index < рейс.pathes.Length
                    && рейс.pathes[рейс_index] == road)
                {
                    int next = рейс_index + 1;
                    return (next < рейс.pathes.Length) ? рейс.pathes[next] : null;
                }

                int nextIdx = рейс_index + 1;
                if (nextIdx < рейс.pathes.Length && рейс.pathes[nextIdx] == road)
                {
                    рейс_index = nextIdx;
                    int next2 = рейс_index + 1;
                    return (next2 < рейс.pathes.Length) ? рейс.pathes[next2] : null;
                }

                for (int i = 0; i < рейс.pathes.Length; i++)
                {
                    if (рейс.pathes[i] == road)
                    {
                        рейс_index = i;
                        int next = i + 1;
                        return (next < рейс.pathes.Length) ? рейс.pathes[next] : null;
                    }
                }

                // ★ ПС на коннекторе/съезде, которого нет в pathes.
                //   Ищем следующий сегмент маршрута через BFS по следующихДороги
                //   до 4 уровней вглубь. Это ловит стыки, где между
                //   pathes[N] и pathes[N+1] стоит 1–3 промежуточных дороги.
                Road viaBfs = НайтиСледующуюДорогуЧерезBFS(road);
                if (viaBfs != null) return viaBfs;

                // ★ ПС вне маршрута. Ничего не выбираем — пусть fallback сработает
                //   в другом месте (там, где это действительно нужно).
                return null;
            }

            /// <summary>
            /// Ищет ближайший сегмент маршрута, достижимый от startRoad через
            /// цепочку road.следующиеДороги (BFS, до 4 уровней вглубь).
            /// Это нужно, когда между pathes[N] и pathes[N+1] стоит коннектор,
            /// которого нет в pathes (типичный стык сплайнов на перекрёстке).
            /// </summary>
            private Road НайтиСледующуюДорогуЧерезBFS(Road startRoad)
            {
                if (startRoad == null) return null;
                if (рейс == null || рейс.pathes == null || рейс.pathes.Length == 0)
                    return null;

                const int maxDepth = 4;

                // ★ Очищаем вместо создания новых
                _bfsVisited.Clear();
                _bfsQueue.Clear();

                _bfsQueue.Enqueue(new KeyValuePair<Road, int>(startRoad, 0));
                _bfsVisited[startRoad] = true;

                int bestIdx = -1;

                while (_bfsQueue.Count > 0)
                {
                    var pair = _bfsQueue.Dequeue();
                    Road cur = pair.Key;
                    int depth = pair.Value;

                    for (int i = рейс_index + 1; i < рейс.pathes.Length; i++)
                    {
                        if (рейс.pathes[i] == cur) { if (bestIdx < 0 || i < bestIdx) bestIdx = i; break; }
                    }
                    if (bestIdx < 0)
                    {
                        for (int i = Math.Min(рейс_index, рейс.pathes.Length) - 1; i >= 0; i--)
                        {
                            if (рейс.pathes[i] == cur) { bestIdx = i; break; }
                        }
                    }

                    if (depth >= maxDepth) continue;

                    if (cur.следующиеДороги != null)
                    {
                        for (int j = 0; j < cur.следующиеДороги.Length; j++)
                        {
                            Road next = cur.следующиеДороги[j];
                            if (next == null) continue;
                            if (_bfsVisited.ContainsKey(next)) continue;
                            _bfsVisited[next] = true;
                            _bfsQueue.Enqueue(new KeyValuePair<Road, int>(next, depth + 1));
                        }
                    }
                }

                if (bestIdx < 0) return null;

                рейс_index = bestIdx;
                int nextIdx = bestIdx + 1;
                return (nextIdx < рейс.pathes.Length) ? рейс.pathes[nextIdx] : null;
            }

            
            private static double НормУгл(double a)
            {
                while (a > Math.PI) a -= 2 * Math.PI;
                while (a < -Math.PI) a += 2 * Math.PI;
                return a;
            }

            // ============================================================
            private bool СквознойРейс(World world, Road road)
            {
                return рейс != null && world.time >= рейс.время_отправления && !в_парк &&
                    рейс_index >= 0 && рейс_index + 1 < рейс.pathes.Length && рейс.pathes[рейс_index] == road;
            }

            // Проверяем только достижимые под проводом полосы. При равном
            // просвете держимся ближе к оси сквозного проезда.
            private double ПроездВПарке(Road road, double pos)
            {
                double limit = Math.Max(0, Math.Min(7, road.НайтиШирину(pos) / 2 - width - 0.35));
                double best = ПодПроводом(0);
                if (Math.Abs(best) <= limit && ОценитьСмещение(road, pos, best) >= 100)
                    return best;
                double score = double.MinValue;
                for (double offset = -limit; offset <= limit; offset += 0.5)
                {
                    double lane = ПодПроводом(offset);
                    if (Math.Abs(lane) > limit) continue;
                    double value = Math.Min(100, ОценитьСмещение(road, pos, lane))
                        - Math.Abs(lane) - 0.5 * Math.Abs(lane - положение.отклонение);
                    if (value > score) { score = value; best = lane; }
                }
                return best;
            }

            private bool ПаркСодержитПуть(Road road)
            {
                if (парк == null || парк.пути_стоянки == null) return false;
                foreach (var p in парк.пути_стоянки) if (p == road) return true;
                return false;
            }

            private void ОграничитьПоДуге(double k, double limit, double sumL2, double wheelbase,
                double rearOverhang, double distance, ref double lo, ref double hi)
            {
                if (Math.Abs(k) < 1e-5) return;
                double radius = 1.0 / Math.Abs(k);
                // На дуге Rзад² = Rперед² - база². Для нескольких осей
                // последовательно учитываем пролёты. Максимальный угол колёс 45°.
                double inner = Math.Max(0.0, radius - limit);
                double minFront = Math.Max(Math.Sqrt(inner * inner + sumL2), wheelbase * Math.Sqrt(2.0));
                double bound = Math.Max(-limit, Math.Min(limit, radius - minFront));
                // Ограничиваем вынос заднего и переднего углов кузова.
                double outer = radius + limit;
                double maxFront = Math.Sqrt(Math.Max(0.0, outer * outer + sumL2 - rearOverhang * rearOverhang));
                // Наружный угол переднего свеса идёт по большей дуге, чем ось.
                double f = ПереднийСвес();
                maxFront = Math.Min(maxFront, Math.Sqrt(Math.Max(0.0, outer * outer - f * (2.0 * wheelbase + f))));
                double lower = Math.Max(-limit, Math.Min(bound, radius - maxFront));
                if (k > 0.0) lo = Math.Max(lo, lower);
                else hi = Math.Min(hi, -lower);
                if (k > 0.0) hi = Math.Min(hi, bound);
                else lo = Math.Max(lo, -bound);

                // Боковое ускорение до 2 м/с², на подходе торможение 1.5 м/с².
                // На пологой дуге малая ширина полосы сама по себе не требует
                // ползучего хода. Плавно снимаем ограничение с ростом радиуса.
                double speed2 = 2.0 * (radius - bound);
                if (bound - lower < 0.8)
                    speed2 = Math.Min(speed2, 9.0 + 2.5 * Math.Max(0, radius - 25.0));
                _curveSpeedCap = Math.Min(_curveSpeedCap, Math.Sqrt(speed2 + 3.0 * distance));
            }

            private static double КривизнаУч(Road r, double p, double probe)
            {
                if (r == null) return 0.0;

                double p1 = Math.Max(0.0, Math.Min(p + probe, r.Длина));
                double p0 = Math.Max(0.0, p1 - probe);
                double ds = p1 - p0;
                if (ds < 0.5) return 0.0;
                return НормУгл(r.НайтиНаправление(p1) - r.НайтиНаправление(p0)) / ds;
            }

            private double _axWorstOver = -99.0;
            private int _axWorstSign = 0;

            private int _curveLogTick = 0;

            private double _steerTargetFinal = 0.0;
            private double _curveSpeedCap = 99.0;
            private int _axLogTick = 0;

            // ============================================================
            //  Руление с lookahead
            // ============================================================
            private void УправлятьРулём(Road road, double pos, double dEndOfRoad, double dStop)
            {
                // При высокой частоте кадров системный таймер иногда не меняется.
                if (World.прошлоВремени <= 0.0) return;
                if (_lastLaneRoad != road || (stand_brake && скорость_abs < 0.1))
                {
                    _prevOffErr = double.NaN;
                    _offErrRate = 0.0;
                }
                if (stand_brake && скорость_abs < 0.1)
                {
                    double rate0 = 1.0 * World.прошлоВремени;
                    if (поворотРуля > 0.0) { поворотРуля -= rate0; if (поворотРуля < 0.0) поворотРуля = 0.0; }
                    else if (поворотРуля < 0.0) { поворотРуля += rate0; if (поворотРуля > 0.0) поворотРуля = 0.0; }
                    _steerTargetFinal = _currentTargetOffset;
                    _curveSpeedCap = 99.0;
                    _dbgSteerParts = "hold";
                    return;
                }

                double vLen = length0 + length1;
                if (vLen < 5.0) vLen = 12.0;
                double lenF = Math.Max(1.0, Math.Min(1.8, vLen / 12.0));

                double halfW = road.НайтиШирину(pos) / 2.0;

                // ── реальные пролёты и колея (мировые координаты, не model.pos.x) ──
                int nPairs = _колёса.Length / 2;
                int np = Math.Max(1, nPairs);
                DoublePoint[] ac = new DoublePoint[np];
                double[] span = new double[np];
                double sumL2 = 36.0, L = 6.0, halfTrack = 0.0;
                for (int i = 0; i < nPairs; i++)
                {
                    ac[i] = (_колёса[2 * i].координаты + _колёса[2 * i + 1].координаты).XZPoint / 2.0;
                    double tr = (_колёса[2 * i].координаты - _колёса[2 * i + 1].координаты).XZPoint.Modulus * 0.5;
                    if (tr > halfTrack) halfTrack = tr;
                }
                double s2 = 0.0;
                for (int i = 1; i < nPairs; i++)
                {
                    span[i] = Math.Max(0.5, (ac[i] - ac[i - 1]).Modulus);
                    s2 += span[i] * span[i];


                    if (i == 1) L = span[i];
                }
                if (s2 > 16.0) sumL2 = s2;
                if (L < 2.0) L = 6.0;
                if (halfTrack < 0.6) halfTrack = 1.0;
                double myHalf = Math.Max(1.0, Math.Min(1.6, width));
                double gauge = Math.Max(halfTrack, myHalf);
                double targetOffset = ПаркСодержитПуть(road) ? _currentTargetOffset
                    : _parkingTrip != null ? ПодПроводом(_parkingOffset)
                    : ВыбратьЦелевуюПолосу(road, pos, dStop);
                if (TerminalQueue && _parkingTrip == null) targetOffset = ПодПроводом(положение.отклонение);

                // Упреждение нужно для выбора полосы и скорости. Руль следует
                // касательной в точке передней оси даже на стыке двух дуг.
                double rearOverhang = 0.0;
                DoublePoint[] rearPoints = хвосты.Length == 0 ? модель.занятыеПоложения
                    : модель.занятыеПоложенияХвостов[хвосты.Length - 1];
                double rearX = модель.колёсныеПары[nPairs - 1].pos.x;
                foreach (DoublePoint p in rearPoints) rearOverhang = Math.Max(rearOverhang, rearX - p.x);
                double k = КривизнаУч(road, pos, 3.0);
                double look = 18.0 * lenF;
                double limit = Math.Max(0.0, halfW - gauge - 0.35);
                double lo = -limit, hi = limit;
                _curveSpeedCap = 99.0;
                ОграничитьПоДуге(k, limit, sumL2, L, rearOverhang, 0.0, ref lo, ref hi);
                if (_следующаяДорога != null && dEndOfRoad < look)
                {
                    double nextK = КривизнаУч(_следующаяДорога, 0.0, 3.0);
                    double nextLimit = Math.Max(0.0, _следующаяДорога.НайтиШирину(0.0) / 2.0 - gauge - 0.35);
                    double nextLo = -nextLimit, nextHi = nextLimit;
                    ОграничитьПоДуге(nextK, nextLimit, sumL2, L, rearOverhang, Math.Max(0.0, dEndOfRoad), ref nextLo, ref nextHi);
                    double w = Math.Min(1.0, (look - dEndOfRoad) / Math.Max(1.0, look - L - ПереднийСвес()));
                    lo = Math.Max(lo, -limit + w * (nextLo + limit));
                    hi = Math.Min(hi, limit + w * (nextHi - limit));
                }

                bool tight = hi - lo < 0.8 && (lo > -limit || hi < limit);
                if (lo > hi)
                {
                    lo = hi = Math.Max(-limit, Math.Min(limit, (lo + hi) * 0.5));
                    _curveSpeedCap = 3.0;
                }
                targetOffset = Math.Max(lo, Math.Min(hi, targetOffset));
                // Сохраняем намерение сменить полосу, но продолжаем плавное
                // перестроение от той цели, по которой действительно рулили.
                _lastTargetOffset = _currentTargetOffset = _steerTargetFinal = targetOffset;

                // Направление колёс = направление кузова минус поворотРуля.
                // Разность уже включает угол между кузовом и касательной дуги.
                double headErr = НормУгл(direction - road.НайтиНаправление(pos));
                double offErr = положение.отклонение - targetOffset;

                double dt = Math.Max(1e-3, World.прошлоВремени);
                double raw = double.IsNaN(_prevOffErr) ? 0.0 : (offErr - _prevOffErr) / dt;
                _prevOffErr = offErr;
                if (double.IsNaN(raw) || double.IsInfinity(raw)) raw = 0.0;
                // На прямой измеряем поперечную скорость по направлению колёс.
                // Разность координат за прошлый кадр нельзя делить на время текущего.
                bool straight = !road.кривая && dEndOfRoad > look && Math.Abs(offErr) < 0.25;
                if (straight)
                    raw = скорость_abs * Math.Sin(headErr - поворотРуля);
                double alpha = 1.0 - Math.Exp(-dt / 0.055);
                _offErrRate += alpha * (raw - _offErrRate);
                double damp = 0.03 * _offErrRate;
                if (damp > 0.20) damp = 0.20;
                if (damp < -0.20) damp = -0.20;

                double soff = Math.Atan((0.6 / lenF) * offErr / Math.Max(2.0, скорость_abs));
                if (soff > 0.30) soff = 0.30;
                if (soff < -0.30) soff = -0.30;

                double over = Math.Abs(положение.отклонение) + gauge - halfW + 0.10;
                double steer = headErr + soff + damp;
                if (over > 0.0)
                {
                    double push = Math.Min(0.50, 0.10 + 0.35 * over);
                    steer += Math.Sign(положение.отклонение) * push;
                }

                // Убираем мелкие перекладки только при устойчивом движении по полосе.
                // На дуге, при перестроении и у края дороги сохраняем полную реакцию.
                if (straight && over <= 0.0 && Math.Abs(steer) < 2.0 * Math.PI / 180.0
                    && Math.Abs(поворотРуля) < 2.0 * Math.PI / 180.0)
                {
                    if (Math.Abs(offErr) < 0.05 && Math.Abs(headErr) < 0.0015
                        && Math.Abs(_committedLaneOffset - targetOffset) < 0.05)
                    {
                        steer = 0.0;
                        _offErrRate = 0.0;
                    }
                    else
                        steer = поворотРуля + (steer - поворотРуля) * (1.0 - Math.Exp(-dt / 0.06));
                }

                if (steer > Math.PI / 4.0) steer = Math.PI / 4.0;
                if (steer < -Math.PI / 4.0) steer = -Math.PI / 4.0;

                LogSteerIfStuck(steer, 0.0, 0.0);

                if (this == DebugAttached)
                {
                    _dbgSteerParts =
                        "R=" + (Math.Abs(k) > 1e-6 ? (1.0 / Math.Abs(k)).ToString("0") : "inf")
                        + " tgt=" + targetOffset.ToString("0.00")
                        + " head=" + headErr.ToString("0.00")
                        + " soff=" + soff.ToString("0.00")
                        + " damp=" + damp.ToString("0.00")
                        + " cmd=" + steer.ToString("0.00");

                    if (Math.Abs(k) > 0.01 && Environment.TickCount - _axLogTick > 1500)
                    {
                        _axLogTick = Environment.TickCount;
                        var sb = new System.Text.StringBuilder();
                        sb.Append("R=" + (1.0 / Math.Abs(k)).ToString("0")
                            + " s=" + Math.Sign(k)
                            + " L=" + L.ToString("0.0")
                            + " sumL2=" + sumL2.ToString("0")
                            + " gauge=" + gauge.ToString("0.00")
                            + " halfW=" + halfW.ToString("0.0")
                            + " win=[" + lo.ToString("0.00") + "," + hi.ToString("0.00") + "]"
                            + (tight ? " TIGHT" : ""));
                        double along = pos;
                        for (int i = 0; i < nPairs; i++)
                        {
                            if (i > 0) along -= span[i];
                            if (along < 0.0) { sb.Append(" a" + i + "=prev"); continue; }
                            DoublePoint rp = road.НайтиКоординаты(along, 0.0);
                            double bear = road.НайтиНаправление(along);
                            DoublePoint v = ac[i] - rp;
                            double lat = -v.x * Math.Sin(bear) + v.y * Math.Cos(bear);
                            sb.Append(" a" + i + "=" + lat.ToString("0.00")
                                + "/e" + (Math.Abs(lat) + gauge - halfW).ToString("0.00"));
                        }
                        Logger.Log("Trol.Axle", sb.ToString());
                    }
                }

                double rate = 1.8 / lenF;
                if (поворотРуля < steer)
                {
                    поворотРуля += rate * World.прошлоВремени;
                    if (поворотРуля > steer) поворотРуля = steer;
                }
                else if (поворотРуля > steer)
                {
                    поворотРуля -= rate * World.прошлоВремени;
                    if (поворотРуля < steer) поворотРуля = steer;
                }
            }

            /// <summary>
            /// Поперечное смещение точки относительно осевой той дороги, на которой
            /// она реально находится. along &lt; 0 — уходим назад по предыдущиеДороги.
            /// Это ключ: хвостовые оси на стыке ещё сидят на ПРЕДЫДУЩЕМ сплайне.
            /// </summary>
            private static double СмещениеОси(Road road, double along, DoublePoint pt, out double halfWAt)
            {
                halfWAt = 6.0;
                Road r = road;
                double a = along;
                int guard = 0;
                while (a < 0.0 && r != null && r.предыдущиеДороги != null
                       && r.предыдущиеДороги.Length > 0 && guard < 4)
                {
                    DoublePoint st = r.НайтиКоординаты(0.0, 0.0);
                    Road best = null; double bd = double.MaxValue;
                    for (int i = 0; i < r.предыдущиеДороги.Length; i++)
                    {
                        var p = r.предыдущиеДороги[i];
                        if (p == null) continue;
                        double d = (p.НайтиКоординаты(p.Длина, 0.0) - st).Modulus;
                        if (d < bd) { bd = d; best = p; }
                    }
                    if (best == null) break;
                    r = best; a += r.Длина; guard++;
                }
                if (r == null) return 0.0;
                if (a < 0.0) a = 0.0;
                if (a > r.Длина) a = r.Длина;
                halfWAt = r.НайтиШирину(a) / 2.0;
                DoublePoint rp = r.НайтиКоординаты(a, 0.0);
                double bear = r.НайтиНаправление(a);
                DoublePoint v = pt - rp;
                return -v.x * Math.Sin(bear) + v.y * Math.Cos(bear);
            }

            // ============================================================
            //  Штанги
            // ============================================================
            // Обе головки проходят парную стрелку в разные моменты. Запоминаем
            // направление выхода, а не индекс, зависящий от порядка проводов.
            private Контактный_провод _wireFork, _wireExit;
            private Trip _wireTrip;
            private int _wirePathIndex;

            // При смене сплайна положение оси и счётчик рейса обновляются не одновременно.
            // Привязка штанг не должна менять прогресс рейса или список остановок.
            private int УчастокРейсаКС(Road[] path, DoublePoint axle, out double along)
            {
                along = положение.расстояние;
                if (path == null || path.Length == 0) return -1;
                int current = Math.Max(0, Math.Min(path.Length - 1, рейс_index));
                Road road = положение.Дорога;
                // На кольцевой трассе одна дорога может встречаться несколько раз.
                if (road != null)
                {
                    for (int step = 0; step <= 4; step++)
                    {
                        if (current + step < path.Length && path[current + step] == road) return current + step;
                        if (current >= step && path[current - step] == road) return current - step;
                    }
                }

                // На соединителе вне трассы ориентируемся на вход в ближайший
                // следующий сплайн. Отрицательная координата учитывает путь до него.
                double best = 45;
                int index = -1;
                for (int i = current; i < path.Length && i <= current + 4; i++)
                {
                    if (path[i] == null) continue;
                    DoublePoint delta = path[i].НайтиКоординаты(0, 0) - axle;
                    double distance = delta.Modulus;
                    if (distance >= best || delta.x * Math.Cos(direction) + delta.y * Math.Sin(direction) < -2) continue;
                    best = distance;
                    index = i;
                }
                if (index >= 0) along = -best;
                return index;
            }

            internal Контактный_провод ВыбратьВеткуКС(Контактный_провод fork)
            {
                var branches = fork.следующие_провода;
                Road[] path = рейс?.pathes;
                DoublePoint axle = (_колёса[0].координаты + _колёса[1].координаты).XZPoint / 2.0;
                int index = УчастокРейсаКС(path, axle, out double along);
                bool onRoute = index >= 0;
                if (onRoute && _wireTrip == рейс && Math.Abs(index - _wirePathIndex) <= 1 && _wireFork != null && _wireExit != null)
                {
                    if (_wireFork == fork) return _wireExit;
                    if (fork.правый != _wireFork.правый &&
                        (fork.конец - _wireFork.конец).Modulus < 2.0 &&
                        Math.Abs(НормУгл(fork.направление - _wireFork.направление)) < 0.3)
                    {
                        Контактный_провод pair = null;
                        double error = 0.25;
                        foreach (var b in branches)
                        {
                            if (b == null || b.правый != fork.правый) continue;
                            double delta = Math.Abs(НормУгл(b.направление - _wireExit.направление));
                            if (delta < error) { error = delta; pair = b; }
                        }
                        if (pair != null) return pair;
                    }
                }

                // Головка штанги позади передней оси. Сравниваем трассы с учётом
                // этого расстояния, в том числе когда ось уже вошла в поворот.
                double lead = Math.Min(22.0, (axle - fork.конец).Modulus);
                Контактный_провод best = null;
                double bestScore = double.MaxValue;
                foreach (var branch in branches)
                {
                    if (branch == null || branch.правый != fork.правый) continue;
                    var wire = branch;
                    double start = 0.0, score = 0.0, weight = 0.0;
                    int hops = 0, j = index;
                    double pos = along - lead;
                    // Короткое перо стрелки часто направлено в сторону даже на
                    // прямом ходе. Смотрим продолжение до следующего разветвления.
                    // На затяжных подходах ветки могут идти параллельно более 60 м.
                    for (int d = 3; d <= 114; d += 3)
                    {
                        pos += 3.0;
                        while (wire != null && start + wire.длина < d)
                        {
                            var next = wire.следующие_провода;
                            if (++hops > 48 || next == null || next.Length != 1) { wire = null; break; }
                            start += wire.длина;
                            wire = next[0];
                        }
                        if (wire == null) break;
                        double bearing = direction;
                        double lateral = 0;
                        if (onRoute)
                        {
                            while (j < path.Length && path[j] != null && pos > path[j].Длина)
                                pos -= path[j++].Длина;
                            if (j >= path.Length || path[j] == null) break;
                            if (pos < 0) continue;
                            bearing = path[j].НайтиНаправление(pos);
                            DoublePoint point = wire.начало + new DoublePoint(wire.направление) * (d - start);
                            DoublePoint delta = point - path[j].НайтиКоординаты(pos, положение.отклонение);
                            lateral = Math.Abs(delta.y * Math.Cos(bearing) - delta.x * Math.Sin(bearing));
                        }
                        double w = d < 12 ? 0.25 : 1.0;
                        score += w * (Math.Abs(НормУгл(wire.направление - bearing)) + 0.04 * Math.Min(12, lateral));
                        weight += w;
                    }
                    double value = weight > 0 ? score / weight : Math.Abs(НормУгл(branch.направление - direction));
                    if (value < bestScore) { bestScore = value; best = branch; }
                }
                _wireTrip = рейс;
                _wirePathIndex = index;
                _wireFork = fork;
                _wireExit = best;
                return best;
            }

            private void ОбновитьШтанги(World мир, Road road)
            {
                if (штанги == null || штанги.Length == 0) { включен = true; return; }

                bool allGood = true;

                foreach (var s in штанги)
                {
                    // ★ Обесточенный провод НЕ сбрасываем — по нему надо физически ехать.
                    //   Питание проверяется отдельно через штанги_обесточены / обесточен.
                    if (s.Провод == null)
                    {
                        s.НайтиПровод(мир.контактныеПровода);
                    }

                    if (s.Провод == null)
                    {
                        allGood = false;
                        continue;
                    }
                    s.поднимается = true;
                }

                включен = allGood;
            }
        }
    }
}
