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
            private int _forceAxisFrames;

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
                if (double.IsNaN(_lastTargetOffset)) _lastTargetOffset = bestOff;
                double latMax = Math.Max(0.4, скорость_abs * Math.Sin(0.30));
                double cap = Math.Max(0.005, latMax * World.прошлоВремени);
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
            /// Впереди в нашей полосе ПС на посадке (двери не закрыты) — ждём, не объезжаем.
            /// Узкие условия: только попутный автобус/троллейбус, не в парке, не трамвай.
            /// </summary>
            private bool ЕстьПосадкаВПолосе(Road road, double pos, double laneOff)
            {
                if (ПаркСодержитПуть(road)) return false;

                double myHalf = Math.Max(0.8, Math.Min(1.6, width));
                foreach (Положение item in road.занятыеПоложения)
                {
                    if (item.comment == this) continue;
                    double d = item.расстояние - pos;
                    if (d <= 0.0 || d > 25.0) continue;

                    // ★ Только автобус/троллейбус. Трамвай с рельса не уйдёт — ждать бессмысленно.
                    var other = item.comment as Троллейбус;
                    if (other == null) continue;

                    if (Math.Abs(other.скорость) > 0.3) continue;

                    // ★ КЛЮЧЕВОЕ: двери не закрыты = идёт посадка.
                    //   У зависшего/паркованного ПС двери закрыты → НЕ блокируем, объезжаем.
                    if (other.двери_закрыты) continue;

                    // Попутный, не встречный.
                    double dDir = Math.Abs(new DoublePoint(other.direction - direction).Angle);
                    if (dDir > Math.PI / 3.0) continue;

                    // ★ Считаем от ЗАФИКСИРОВАННОЙ полосы, не от факта — иначе мигание.
                    double otherHalf = Math.Max(0.8, Math.Min(1.6, other.width));
                    double gap = Math.Abs(item.отклонение - laneOff) - myHalf - otherHalf;
                    if (gap > 0.3) continue;

                    return true;
                }
                return false;
            }

            /// <summary>Есть ли впереди в нашей полосе стоящий ПС (его надо ждать, а не объезжать).</summary>
            private bool ЕстьСтоящийВПолосе(Road road, double pos)
            {
                double myHalf = Math.Max(0.8, Math.Min(1.6, width));
                foreach (Положение item in road.занятыеПоложения)
                {
                    if (item.comment == this) continue;
                    if (item.расстояние <= pos) continue;
                    if (item.расстояние - pos > 30.0) continue;
                    var other = item.comment as Transport;
                    if (other == null) continue;
                    if (Math.Abs(other.скорость) > 0.5) continue;      // едет — можно объехать
                    double otherHalf = Math.Max(0.8, Math.Min(1.6, other.width));
                    double gap = Math.Abs(item.отклонение - положение.отклонение) - myHalf - otherHalf;
                    if (gap <= 0.3) return true;
                }
                return false;
            }

            /// <summary>
            /// Расстояние до ближайшего препятствия, которое реально заденет
            /// ТС, если оно поедет по смещению off.
            /// Учитывает ширину и ТС, и самого препятствия.
            /// ЕДИНАЯ функция — используется и в выборе полосы, и в тормозе.
            /// </summary>
            private double ОценитьСмещение(Road road, double pos, double off)
            {
                // Полуширина нашего ТС
                double myHalf = width / 2.0;
                if (myHalf < 0.8) myHalf = 1.2;
                if (myHalf > 1.6) myHalf = 1.6;

                double minDist = 2000.0;

                foreach (Положение item in road.занятыеПоложения)
                {
                    if (item.comment == this) continue;
                    if (item.расстояние <= pos) continue;

                    double itemHalf = 1.2;
                    if (item.comment is Transport other)
                    {
                        itemHalf = other.width / 2.0;
                        if (itemHalf < 0.8) itemHalf = 0.8;
                        if (itemHalf > 1.6) itemHalf = 1.6;
                    }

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

                        double itemHalf = 1.2;
                        if (item.comment is Transport other)
                        {
                            itemHalf = other.width / 2.0;
                            if (itemHalf < 0.8) itemHalf = 0.8;
                            if (itemHalf > 1.6) itemHalf = 1.6;
                        }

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
                return minDist;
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

            /// <summary>
            /// Ближайший трамвай, движущийся В НАШЕМ НАПРАВЛЕНИИ впереди нас
            /// по пересекающемуся пути. Возвращает расстояние (м) или 20000, если чисто.
            /// </summary>
            private double РасстояниеДоТрамвая(World мир, Road road, double pos)
            {
                if (мир == null || мир.транспорты == null) return 20000;

                DoublePoint myPos = road.НайтиКоординаты(pos, 0);
                double myDir = road.НайтиНаправление(pos);
                double best = 20000;

                // ★ Перебираем ТОЛЬКО транспорт, а не все дороги
                foreach (Transport t in мир.транспорты)
                {
                    if (t == this) continue;
                    if (!(t is Трамвай tram)) continue;

                    // Стоящий трамвай не мешает
                    if (Math.Abs(tram.скорость) < 0.5) continue;

                    // Быстрая проверка дистанции (квадрат)
                    double dx = tram.position.x - myPos.x;
                    double dy = tram.position.y - myPos.y;
                    double distSq = dx * dx + dy * dy;
                    if (distSq > 40.0 * 40.0) continue; // Отсекаем всё, что дальше 40 м

                    double dist = Math.Sqrt(distSq);

                    // Раскладываем вектор на продольную и поперечную составляющие
                    double forward = dx * Math.Cos(myDir) + dy * Math.Sin(myDir);
                    double left = -dx * Math.Sin(myDir) + dy * Math.Cos(myDir);

                    if (forward <= 0.0) continue;       // трамвай сзади
                    if (Math.Abs(left) > 8.0) continue; // сбоку

                    if (dist < best) best = dist;
                }

                return best;
            }

            public override void АвтоматическиУправлять(World мир)
            {
                stand_brake = false;

                if (положение.Дорога == null)
                {
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 0.0, 0);
                    return;
                }
                

                Road road = положение.Дорога;
                double pos = положение.расстояние;

                // ★ Если стоим в парке — не рулим, не разгоняемся, ставим ручник.
                bool вПаркеСейчас = ПаркСодержитПуть(road);
                if (вПаркеСейчас && скорость_abs < 0.5)
                {
                    поворотРуля = 0.0;
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 0.0, 0);
                    return;
                }

                if (рейс != null && мир.time < рейс.время_отправления)
                {
                    stand_brake = true;
                    включен = false;
                    включены_фары = false;
                    поворотРуля = 0.0;
                    скорость = 0.0;   // мгновенная остановка при постановке в депо

                    if (штанги != null)
                    {
                        foreach (var s in штанги)
                        {
                            s.поднимается = false;
                            s.Провод = null;
                        }
                    }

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

                    if (_следующаяДорога == null)
                    {
                        _следующаяДорога = ВосстановитьМаршрутПоПозиции(road, pos);
                    }

                    // ★ Последний резерв: если и recovery не сработал, идём по
                    //   физическим следующихДороги текущей дороги в сторону,
                    //   ближайшую к направлению движения. Лучше ехать по одной из
                    //   физических веток, чем целиком потерять маршрут — иначе
                    //   _следующаяДорога == null, и автобус сходит со сплайна.
                    if (_следующаяДорога == null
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
                    nextStop = рейс.tripStopList[stopIndex].stop;
                    базоваяОстановка = nextStop;
                    currentStop = nextStop;
                    _lastSkippedStop = null;   // ← сброс, когда перешли к следующей остановке
                }

                // ★ Курс маршрута для стрелки КС. Если он задан — штанга на развилке
                //   возьмёт ветку, ближайшую к этому курсу. Если нет (NaN) — сработает
                //   классика Трансити (по ТЭД-состоянию).
                double wantBearing = double.NaN;

                if (_следующаяДорога != null)
                {
                    DoublePoint pEnd = road.НайтиКоординаты(road.Длина - 0.1, 0);
                    DoublePoint pNext = _следующаяДорога.НайтиКоординаты(0.5, 0);
                    DoublePoint v1 = pNext - pEnd;

                    double candidateBearing;
                    if (v1.Modulus > 0.5)
                        candidateBearing = v1.Angle;
                    else
                    {
                        double a0 = _следующаяДорога.направления[0];
                        double a1 = _следующаяДорога.направления[1] + Math.PI;
                        double d0 = Math.Abs(new DoublePoint(a0 - direction).Angle);
                        double d1 = Math.Abs(new DoublePoint(a1 - direction).Angle);
                        candidateBearing = (d0 < d1) ? a0 : a1;
                    }

                    // ★ Курс маршрута сообщаем штанге ТОЛЬКО когда маршрут реально
                    //   отклоняется (>20°). На прямых и на «стрелках прямо» — не
                    //   сообщаем, и стрелка решается по ТЭД (классика Трансити):
                    //     ТЭД > 0  → прямая ветка,
                    //     ТЭД ≤ 0  → ветка направо.
                    //   Без этого AI на прямом маршруте всегда заставляет штангу
                    //   идти прямо, даже когда ТЭД сброшен.
                    double deviation = Math.Abs(new DoublePoint(candidateBearing - direction).Angle);
                    //if (deviation > Math.PI / 9.0)
                        if (deviation > 0.05)
                            wantBearing = candidateBearing;
                }

                if (штанги != null)
                    foreach (var s in штанги)
                        if (s != null) s.желаемый_поворот = wantBearing;


                double dStop = РасстояниеДоОстановки(road, pos);
                double dSignal = РасстояниеДоСигнала(мир, road, pos, _следующаяДорога);
                double dTram = РасстояниеДоТрамвая(мир, road, pos);
                double dEndOfRoad = road.Длина - pos;


                // ★ ЕДИНЫЙ вызов ОценитьСмещение — тот же, что в ВыбратьЦелевуюПолосу.
                //   Используем ЦЕЛЕВОЕ смещение, чтобы тормозить перед тем, к чему
                //   реально едем. Если мы ещё не доехали — берём физическое.
                double checkOff = Math.Abs(положение.отклонение - _currentTargetOffset) < 1.0
                    ? _currentTargetOffset
                    : положение.отклонение;

                double dObstacleMyLane = ОценитьСмещение(road, pos, checkOff);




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

                if (dSignal > 0.0 && dSignal < 250.0)
                {
                    v = Math.Min(v, AIHelpers.SpeedForBraking(dSignal, AIHelpers.DecelSignal, AIHelpers.BufferSignal));

                    double safeSignalV = Math.Sqrt(2.0 * 0.9 * Math.Max(0.0, dSignal - 2.0));
                    if (v > safeSignalV) v = safeSignalV;
                }
                
                
                // ★ Если мы уже сместились в сторону (|off|>2) — значит мы в
                //   процессе объезда, препятствие в стороне, а не впереди.
                //   Тормозим позже — от 30 м, не от 60.

                //double obstDist = Math.Abs(положение.отклонение) > 2.0 ? 30.0 : 60.0;

                double obstDist = 60.0;   // было: |off|>2 ? 30 : 60
                if (dObstacleMyLane < obstDist)
                {
                    v = Math.Min(v, AIHelpers.SpeedForBraking(
                        dObstacleMyLane,
                        AIHelpers.DecelObstacle,
                        AIHelpers.BufferObstacle));
                }

                // ★ ОценитьСмещение УЖЕ учитывает поперечный зазор. Если он вернул
                //   малое расстояние — мы реально упираемся, независимо от того,
                //   насколько мы смещены от осевой. Никакого "!overtaking".
                if (dObstacleMyLane < 6.0)
                {
                    v = 0.0;
                    _filtered_v = 0.0;          // ★ иначе АКПП продолжает ползти
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 5.0, -1);
                    return;
                }

                // ★ Пропуск трамвая. Трамвай имеет приоритет на пересечениях.
                //   Логика:
                //     - до 40 м — плавно тормозим;
                //     - до 10 м — стоим и ждём.
                if (dTram < 40.0)
                {
                    v = Math.Min(v, AIHelpers.SpeedForBraking(
                        dTram, AIHelpers.DecelObstacle, AIHelpers.BufferObstacle));
                }
                if (dTram < 10.0)
                {
                    v = 0.0;
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 5.0, -1);
                    return;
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
                        v = Math.Min(v, AIHelpers.SpeedForTurn(ang, dEndOfRoad));
                }

                // ────── Тормоз у стыка сплайнов ──────
                // ★ Раньше условие было road.следующиеДороги.Length > 0,
                //   то есть тормозил у каждого одиночного коннектора — а
                //   длинная улица, разбитая на 20 сплайнов, гасила скорость
                //   20 раз. Теперь тормозим ТОЛЬКО перед настоящим
                //   многосторонним перекрёстком (Length > 1).
                // ★ На горке не тормозим вообще — троллейбус должен
                //   въехать на неё с запасом хода.
                if (!onHill && road.следующиеДороги.Length > 1)
                {
                    if (dEndOfRoad < 40.0 && v > 7.0) v = 7.0;   // ≈25 км/ч
                    if (dEndOfRoad < 20.0 && v > 5.0) v = 5.0;   // ≈18 км/ч
                    if (dEndOfRoad < 10.0 && v > 3.5) v = 3.5;   // ≈12 км/ч
                                                                 // ★ На стыке КС штанга переключается на следующий провод.
                                                                 //   Ей нужен запас времени, поэтому даже на одиночных стыках
                                                                 //   (следующиеДороги.Length == 1) ограничиваем скорость.
                                                                 //   Раньше ограничение работало только у развилок.
                    if (dEndOfRoad < 25.0 && v > 6.0) v = 6.0;   // ≈22 км/ч
                    if (dEndOfRoad < 10.0 && v > 4.0) v = 4.0;   // ≈14 км/ч

                }

                // ────── Тормоз у перекрёстка с реальным поворотом ──────
                if (!onHill && road.следующиеДороги.Length > 1 && _следующаяДорога != null)
                {
                    double angJ = Math.Abs(AIHelpers.ОтклонениеПродолжения(road, _следующаяДорога));
                    if (angJ > 0.5) v = Math.Min(v, AIHelpers.SpeedForJunction(dEndOfRoad));
                }

                if (ПаркСодержитПуть(road))
                    v = Math.Min(v, AIHelpers.MaxSpeedDepot);

                // ★ slope-буст — используем уже посчитанный slope.
                if (slope > 0.005 && dEndOfRoad > 40.0)
                {
                    double slopeBoost = 1.0 + slope * 6.0;
                    if (slopeBoost > 3.0) slopeBoost = 3.0;
                    v *= slopeBoost;
                }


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
                                    stopIndex++;
                                    nextStop = null;
                                    currentStop = null;
                                    базоваяОстановка = null;
                                    _timeSinceStopLeft = 0.0;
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
                            stand_brake = false;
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
                    if (_terminusLoggedTrip != рейс)
                    {
                        _terminusLoggedTrip = рейс;
                        Logger.Log("Trol.Term",
                            "конечная достигнута: road='" + (road.name ?? "?")
                            + "' idx=" + рейс_index + "/" + (рейс.pathes.Length - 1)
                            + " dEnd=" + dEndOfRoad.ToString("0.0"));
                    }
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

                // ────── Штанги ──────
                ОбновитьШтанги(мир, road);

                // ★ Если штанги слетели — ИИ не должен ехать, пока не вернём.
                //   Иначе ТС уходит от провода и поиск становится бессмысленным.
                if (!штанги_подняты)
                {
                    _wireLostFrames++;

                    // ★ Не реагируем на одиночный сбой — на изгибах штанга на 1–2 кадра
                    //   может «мигнуть» между проводами. Реагируем после 5 кадров подряд.
                    if (_wireLostFrames < 5)
                    {
                        // Продолжаем движение, но скорость сильно срезаем.
                        v = Math.Min(v, 3.0);
                    }
                    else
                    {
                        // ★ Всё, что нужно — уже сделано выше (перед UpdateTripStops).
                        //   Здесь только повторная страховка, без спама лога.
                        if (_следующаяДорога == null
                            && рейс != null
                            && road.следующиеДороги != null
                            && road.следующиеДороги.Length > 0)
                        {
                            Road best = null;
                            double bestDiff = double.MaxValue;

                            for (int k = 0; k < road.следующиеДороги.Length; k++)
                            {
                                Road r = road.следующиеДороги[k];
                                if (r == null) continue;

                                double diff = Math.Abs(new DoublePoint(
                                    r.направления[1] - road.направления[1]).Angle);
                            }

                            _следующаяДорога = best;
                        }
                        if (штанги != null)
                            foreach (var s in штанги) s.поднимается = false;

                        // ★ Даём троллейбусу ползти 0.5 м/с ВПЕРЁД,
                        //   пока штанга ищет провод. При движении вперёд
                        //   штанга быстрее находит параллельный провод,
                        //   чем стоя на месте.
                        //   Откат назад УБРАН — он давал «кручение колёс».
                        поворотРуля *= 0.9;
                        stand_brake = false;


                        if (_forceAxisFrames > 0)
                        {
                            _lastTargetOffset = 0.0;   // ★ сброс, чтобы после снятия
                                                       //   флага не рвануло к старой цели
                        }


                        система_управления.автоматически_управлять(0.5, 5.0, -1);
                        return;
                    }
                }
                else
                {
                    _wireLostFrames = 0;
                }

                // ────── Отправка ──────
                double distSend = dEndOfRoad;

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
                else if (nextStop != null && dStop > 0.0 && dStop < TURN_RANGE)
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
                if (v > 1.0 && Math.Abs(скорость) < 0.05)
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
                        stand_brake = false;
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
                if (slope > 0.01 && скорость_abs < v - 2.0)
                {
                    if (Environment.TickCount - _lastSlopeBoostTick > 400)
                    {
                        _lastSlopeBoostTick = Environment.TickCount;

                        if (система_управления is Система_управления.РКСУ_Троллейбус)
                        {
                            var р = (Система_управления.РКСУ_Троллейбус)система_управления;
                            if (р.позиция_контроллера < 4) р.позиция_контроллера++;
                        }
                        else if (система_управления is Система_управления.КП_Авто)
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
                if (Math.Abs(v - _filtered_v) > 5.0)
                    _filtered_v = v;   // большой скачок — принимаем сразу
                else if (v < _filtered_v)
                    _filtered_v = _filtered_v * 0.4 + v * 0.6;   // ★ тормозим резче
                else
                    _filtered_v = _filtered_v * 0.75 + v * 0.25; // газ — плавно

                if (stand_brake) _filtered_v = 0.0;
                ЛогДвижения(road, pos, dStop, dObstacleMyLane, _filtered_v);
                система_управления.автоматически_управлять(_filtered_v, distSend, -1);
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

            // ============================================================
            //  Расстояние до остановки через проход по маршруту
            // ============================================================
            private double РасстояниеДоОстановки(Road road, double pos)
            {
                if (nextStop == null) return 20000;
                if (рейс == null || рейс.pathes == null) return 20000;

                bool started = false;
                double acc = 0;

                for (int i = 0; i < рейс.pathes.Length; i++)
                {
                    Road r = рейс.pathes[i];
                    if (r == null) continue;

                    if (!started && r == road)
                    {
                        started = true;
                        acc = -pos;
                    }

                    if (started)
                    {
                        // Ищем nextStop на этой дороге.
                        foreach (object o in r.objects)
                        {
                            // ★ Только reference-equality. Сравнение по названию ловит чужую
                            //   одноимённую остановку на параллельной дороге и даёт dStop вроде -14,2.
                            if (o is Stop s && s == nextStop)
                            {
                                // direction — мировой курс ПС. Сравниваем с направлением
                                // дороги у остановки, чтобы понять, едем мы по ней
                                // «вперёд» или «назад» относительно направления[0].
                                double roadDir = r.НайтиНаправление(nextStop.distance);
                                double diff = Math.Abs(
                                    new DoublePoint(roadDir - direction).Angle);
                                bool forward = diff < Math.PI / 2.0;

                                double distAlong = forward
                                    ? nextStop.distance
                                    : (r.Длина - nextStop.distance);

                                double result = acc + distAlong;

                                // ★ Всё, что дальше −40 м за остановкой, — либо мусор от чужой дороги,
                                //   либо результат пересечения. Не даём такому значению управлять
                                //   тормозом: возвращаем «далеко», логика skip не сработает, и автобус
                                //   спокойно проедет дальше, а nextStop пересчитается на следующем кадре.
                                if (result < -40.0) return 20000;

                                return result;
                            }
                        }
                        acc += r.Длина;
                    }
                }
                return 20000;
            }

            // ============================================================
            //  Расстояние до красного/жёлтого сигнала
            // ============================================================
            private double РасстояниеДоСигнала(World мир, Road road, double pos, Road nextRoad)
            {
                double best = 20000;

                // ─── Сигналы на текущей дороге ───
                if (мир != null)
                {
                    if (мир.светофорныеСистемы != null)
                    {
                        foreach (var sys in мир.светофорныеСистемы)
                        {
                            if (sys == null || sys.светофорные_сигналы == null) continue;
                            foreach (var ss in sys.светофорные_сигналы)
                            {
                                if (ss == null || ss.дорога != road) continue;
                                if (ss.сигнал != Сигналы.Красный && ss.сигнал != Сигналы.Жёлтый) continue;

                                double d = ss.расстояние - pos;
                                if (d > 0.5 && d < best) best = d;
                            }
                        }
                    }

                    if (мир.сигнальныеСистемы != null)
                    {
                        foreach (var sys in мир.сигнальныеСистемы)
                        {
                            if (sys == null || sys.vsignals == null) continue;
                            foreach (var vs in sys.vsignals)
                            {
                                if (vs == null || vs.положение.Дорога != road) continue;
                                if (vs.система == null || vs.система.сигнал != Сигналы.Красный) continue;

                                double d = vs.положение.расстояние - pos;
                                if (d > -1.0 && d < best) best = d;
                            }
                        }
                    }
                }

                // ─── Сигналы на следующей дороге ───
                if (nextRoad != null)
                {
                    double baseDist = road.Длина - pos;
                    if (baseDist < best && baseDist < 250.0 && мир != null)
                    {
                        if (мир.светофорныеСистемы != null)
                        {
                            foreach (var sys in мир.светофорныеСистемы)
                            {
                                if (sys == null || sys.светофорные_сигналы == null) continue;
                                foreach (var ss in sys.светофорные_сигналы)
                                {
                                    if (ss == null || ss.дорога != nextRoad) continue;
                                    if (ss.сигнал != Сигналы.Красный && ss.сигнал != Сигналы.Жёлтый) continue;

                                    // ★ Если сигнал близко к началу следующей дороги (≤ 8 м) —
                                    //   тормозим ДО въезда на неё, т.е. в конце текущей.
                                    //   Иначе останавливаться «по ту сторону перекрёстка» — грубо.
                                    double d;
                                    if (ss.расстояние <= 8.0)
                                        d = baseDist - 2.0;                // за 2 м до конца текущей
                                    else
                                        d = baseDist + ss.расстояние;

                                    if (d < best) best = d;
                                }
                            }
                        }

                        if (мир.сигнальныеСистемы != null)
                        {
                            foreach (var sys in мир.сигнальныеСистемы)
                            {
                                if (sys == null || sys.vsignals == null) continue;
                                foreach (var vs in sys.vsignals)
                                {
                                    if (vs == null || vs.положение.Дорога != nextRoad) continue;
                                    if (vs.система == null || vs.система.сигнал != Сигналы.Красный) continue;

                                    double d = baseDist + vs.положение.расстояние;
                                    if (d < best) best = d;
                                    // ★ Если сигнал близко к началу следующей дороги (≤ 8 м) —
                                    //   тормозим ДО въезда на неё, т.е. в конце текущей.
                                    //   Иначе останавливаться «по ту сторону перекрёстка» — грубо.
                                    if (vs.положение.расстояние <= 8.0)
                                        d = baseDist - 2.0;                // за 2 м до конца текущей
                                    else
                                        d = baseDist + vs.положение.расстояние;

                                    if (d < best) best = d;
                                }
                            }
                        }
                    }
                }

                return best;
            }

            private bool ПаркСодержитПуть(Road road)
            {
                if (парк == null || парк.пути_стоянки == null) return false;
                foreach (var p in парк.пути_стоянки) if (p == road) return true;
                return false;
            }


            private int _curveLogTick = 0;
            private double _steerTargetFinal = 0.0;

            // ============================================================
            //  Руление с lookahead
            // ============================================================
            private void УправлятьРулём(Road road, double pos, double dEndOfRoad, double dStop)
            {
                // На стоянке руль не накручиваем.
                if (stand_brake && скорость_abs < 0.1)
                {
                    double rate0 = 1.0 * World.прошлоВремени;
                    if (поворотРуля > 0.0) { поворотРуля -= rate0; if (поворотРуля < 0.0) поворотРуля = 0.0; }
                    else if (поворотРуля < 0.0) { поворотРуля += rate0; if (поворотРуля > 0.0) поворотРуля = 0.0; }
                    _steerTargetFinal = _currentTargetOffset;
                    return;
                }

                double vehicleLength = length0 + length1;
                if (vehicleLength < 5.0) vehicleLength = 12.0;
                double lengthFactor = vehicleLength / 12.0;
                if (lengthFactor < 1.0) lengthFactor = 1.0;
                if (lengthFactor > 1.8) lengthFactor = 1.8;

                double targetOffset = ВыбратьЦелевуюПолосу(road, pos, dStop);

                // Прижим к остановке: 45 м, smoothstep.
                if (nextStop != null && dStop > -2.0 && dStop < 45.0)
                {
                    double right = ПраваяПолоса(road, pos);
                    double t = 1.0 - Math.Max(0.0, dStop) / 45.0;
                    t = t * t * (3.0 - 2.0 * t);
                    targetOffset += (right - targetOffset) * t;
                }

                double halfW = road.НайтиШирину(pos) / 2.0;

                // ═══ Мера сноса сочленений: Σ квадратов РЕАЛЬНЫХ пролётов ═══
                // ★ model.колёсныеПары[i].pos.x — ЛОКАЛЬНАЯ координата внутри своей секции
                //   (часть), поэтому разность pos.x соседних осей НЕ равна пролёту.
                //   Меряем по фактическим мировым центрам осей.
                double sumL2 = 36.0;
                double L = 6.0;
                {
                    int nPairs = _колёса.Length / 2;
                    if (nPairs >= 2)
                    {
                        DoublePoint[] ac = new DoublePoint[nPairs];
                        for (int i = 0; i < nPairs; i++)
                            ac[i] = (_колёса[2 * i].координаты + _колёса[2 * i + 1].координаты).XZPoint / 2.0;

                        double s = 0.0;
                        for (int i = 1; i < nPairs; i++)
                        {
                            double span = (ac[i] - ac[i - 1]).Modulus;
                            s += span * span;
                            if (i == 1) L = span;          // база головы — для feedforward
                        }
                        if (s > 16.0) sumL2 = s;
                        if (L < 2.0) L = 6.0;
                    }
                }

                // ═══ Кривизна с упреждением: смотрим и на следующий сплайн ═══
                double lookAhead = 18.0 * lengthFactor;
                double curvNow = AIHelpers.КривизнаНа(road, pos, Math.Min(15.0, lookAhead));
                double curv = curvNow;
                if (_следующаяДорога != null && dEndOfRoad < lookAhead)
                {
                    double curvNext = AIHelpers.КривизнаНа(_следующаяДорога, 0.0, Math.Min(15.0, lookAhead));
                    double w = 1.0 - Math.Max(0.0, dEndOfRoad) / lookAhead;
                    curv = curvNow * (1.0 - w) + curvNext * w;
                }

                // ═══ Вынос головы НАРУЖУ поворота, чтобы хвост остался на полотне ═══
                if (Math.Abs(curv) > 0.004 && vehicleLength > 13.0)
                {
                    double offTrack = sumL2 * Math.Abs(curv) * 0.5;
                    if (offTrack > 4.0) offTrack = 4.0;     // было 3.5
                    double bias = -Math.Sign(curv) * offTrack;
                    double cand = targetOffset + bias;
                    // Смещаем только К ЦЕНТРУ и не дальше осевой.
                    if (Math.Abs(cand) < Math.Abs(targetOffset))
                    {
                        if (targetOffset < 0.0 && cand > 0.0) cand = 0.0;
                        if (targetOffset > 0.0 && cand < 0.0) cand = 0.0;
                        targetOffset = cand;
                    }

                    if (this == DebugAttached && Environment.TickCount - _curveLogTick > 1500)
                    {
                        _curveLogTick = Environment.TickCount;
                        Logger.Log("Trol.Curve",
                            "R=" + (1.0 / Math.Abs(curv)).ToString("0")
                            + " L=" + L.ToString("0.0")
                            + " len=" + vehicleLength.ToString("0.0")
                            + " sumL2=" + sumL2.ToString("0")
                            + " offTrack=" + offTrack.ToString("0.00")
                            + " tgt=" + targetOffset.ToString("0.00")
                            + " off=" + положение.отклонение.ToString("0.00")
                            + " halfW=" + halfW.ToString("0.0"));
                    }
                }

                double myHalf = Math.Max(0.8, Math.Min(1.6, width));

                double laneLimit = Math.Max(0.0, halfW - (myHalf + 0.35));
                if (targetOffset > laneLimit) targetOffset = laneLimit;
                if (targetOffset < -laneLimit) targetOffset = -laneLimit;

                // Манёвр должен быть плавным: цель не убегает от факта больше 2.5 м.
                double errF = положение.отклонение - targetOffset;
                if (errF > 2.5) targetOffset = положение.отклонение - 2.5;
                if (errF < -2.5) targetOffset = положение.отклонение + 2.5;

                _steerTargetFinal = targetOffset;

                

                // ═══ Feedforward с учётом смещения: автобус едет по R−|d|, а не по осевой ═══
                double steerFF = 0.0;
                double curvAbs = Math.Abs(curv);
                if (curvAbs > 1e-6)
                {
                    double R = 1.0 / curvAbs;
                    double d = положение.отклонение;
                    // curv>0 (влево): центр слева → R_факт = R − d
                    // curv<0 (вправо): центр справа → R_факт = R + d
                    double Reff = R - Math.Sign(curv) * d;
                    if (Reff < 3.0) Reff = 3.0;
                    steerFF = -Math.Sign(curv) * Math.Atan(L / Reff);
                }
                if (steerFF > 0.55) steerFF = 0.55;   // было 0.28 — не хватало на R_факт≈11
                if (steerFF < -0.55) steerFF = -0.55;

                // ═══ Руление ═══
                // ★ Курс кузова — это хорда между 1-й и 2-й осями, то есть касательная
                //   в середине базы (на L/2 позади передней оси). Сравнение с касательной
                //   в передней оси даёт постоянную ошибку ≈ L/(2R), которая на дуге
                //   толкает ПС НАРУЖУ поворота. Берём опорную точку посередине базы.
                double refPos = Math.Max(0.0, pos - L * 0.5);
                double roadBearing = road.НайтиНаправление(refPos);
                double headErr = -new DoublePoint(roadBearing - direction).Angle;

                double offErr = положение.отклонение - targetOffset;

                double dt = Math.Max(1e-3, World.прошлоВремени);
                double raw = double.IsNaN(_prevOffErr) ? 0.0 : (offErr - _prevOffErr) / dt;
                _prevOffErr = offErr;
                if (double.IsNaN(raw) || double.IsInfinity(raw)) raw = 0.0;
                _offErrRate = _offErrRate * 0.7 + raw * 0.3;
                double steerDamp = +0.03 * _offErrRate;
                if (steerDamp > 0.20) steerDamp = 0.20;
                if (steerDamp < -0.20) steerDamp = -0.20;

                double k = 0.6 / lengthFactor;
                double steerOff = Math.Atan(k * offErr / Math.Max(2.0, скорость_abs));
                const double OFF_CAP = 0.30;
                if (steerOff > OFF_CAP) steerOff = OFF_CAP;
                if (steerOff < -OFF_CAP) steerOff = -OFF_CAP;

                
                double safeEdge = halfW - myHalf - 0.25;
                double over = Math.Abs(положение.отклонение) - safeEdge;

                if (over > 0.0)
                {
                    // ★ Мы уже за полотном. Гасим feedforward — сейчас важнее вернуться,
                    //   а не держать радиус. При over≥1 он обнуляется полностью.
                    steerFF *= Math.Max(0.0, 1.0 - over);
                }

                double steer = 0.85 * headErr + steerOff + steerDamp + steerFF;

                if (this == DebugAttached)
                    _dbgSteerParts =
                        "R=" + (Math.Abs(curv) > 1e-6 ? (1.0 / Math.Abs(curv)).ToString("0") : "inf")
                        + " ff=" + steerFF.ToString("0.00")
                        + " head=" + headErr.ToString("0.00")
                        + " soff=" + steerOff.ToString("0.00")
                        + " damp=" + steerDamp.ToString("0.00")
                        + " cmd=" + steer.ToString("0.00");

                if (over > 0.0)
                {
                    // ★ Возврат к полотну: ненулевая база + прогрессия.
                    double push = Math.Min(0.50, 0.12 + 0.40 * over);
                    steer += Math.Sign(положение.отклонение) * push;
                }

                if (steer > Math.PI / 4.0) steer = Math.PI / 4.0;
                if (steer < -Math.PI / 4.0) steer = -Math.PI / 4.0;

                LogSteerIfStuck(steer, 0.0, 0.0);

                double rate = 1.5 / lengthFactor;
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

            // ============================================================
            //  Штанги
            // ============================================================
            private void ОбновитьШтанги(World мир, Road road)
            {
                if (штанги == null || штанги.Length == 0) { включен = true; return; }

                bool inDepot = ПаркСодержитПуть(road);
                bool allGood = true;

                foreach (var s in штанги)
                {
                    if (inDepot)
                    {
                        s.поднимается = false;
                        s.Провод = null;
                        allGood = false;
                        continue;
                    }

                    // ★ Обесточенный провод НЕ сбрасываем — по нему надо физически ехать.
                    //   Питание проверяется отдельно через штанги_обесточены / обесточен.
                    if (s.Провод == null)
                    {
                        s.НайтиПровод(мир.контактныеПровода);
                    }

                    if (s.Провод == null)
                    {
                        s._wire_lost_frames++;

                        //  На изгибах
                        //   и стрелках КС провод может «пропасть» на 1–1.5 сек —
                        //   штанга не успевала его перехватить.
                        if (s._wire_lost_frames < 90)
                        {
                            allGood = false;
                            continue;
                        }

                        s._wire_lost_frames = 0;
                        s.поднимается = false;
                        allGood = false;
                        continue;
                    }
                    else
                    {
                        s._wire_lost_frames = 0;
                    }

                    // Провод есть — поднимаем, если ещё не поднята.
                    if (!s.Поднята)
                        s.поднимается = true;
                }

                включен = allGood;
            }
        }
    }
}