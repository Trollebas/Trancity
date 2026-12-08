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
            private int _stuckFrames = 0;
            private int _lastSlopeBoostTick = 0;
            private double _timeSinceStopLeft = 999.0;
            private double _filtered_v = 0.0;   // сглаженное v
            private Stop _lastSkippedStop = null;
            private double _currentTargetOffset = 0.0;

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

            private double _lastTargetOffset = double.NaN;

            /// <summary>
            /// Логирует выбранную полосу, только когда она реально изменилась
            /// (или раз в 2 сек для контроля). Только для DebugAttached.
            /// </summary>
            private void LogLaneIfChanged(int laneIdx, double target, double obstacleDist)
            {
                if (this != DebugAttached) return;

                bool laneChanged = laneIdx != _dbgLastLaneIdx;
                bool targetChanged = double.IsNaN(_dbgLastTarget)
                                  || Math.Abs(target - _dbgLastTarget) > 0.5;
                bool obstacleNow = obstacleDist < 100.0;
                bool obstacleEdge = obstacleNow && _dbgLastObstacle == 0;
                bool obstacleGone = !obstacleNow && _dbgLastObstacle == 1;

                // Раз в 2 сек — даже если ничего не менялось.
                bool tick = Environment.TickCount - _dbgLaneTick > 2000;

                if (!laneChanged && !targetChanged && !obstacleEdge && !obstacleGone && !tick)
                    return;

                _dbgLaneTick = Environment.TickCount;
                _dbgLastLaneIdx = laneIdx;
                _dbgLastTarget = target;
                _dbgLastObstacle = obstacleNow ? 1 : 0;

                Logger.Log("Trol.Lane",
                    "off=" + положение.отклонение.ToString("0.00")
                    + " lane=" + laneIdx
                    + " target=" + target.ToString("0.00")
                    + " obst=" + (obstacleNow ? obstacleDist.ToString("0.0") : "—")
                    + " v=" + скорость_abs.ToString("0.00")
                    + (laneChanged ? " [LANE→]" : "")
                    + (targetChanged ? " [TGT→]" : "")
                    + (obstacleEdge ? " [OBST+]" : "")
                    + (obstacleGone ? " [OBST-]" : ""));
            }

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



            private double ВыбратьЦелевуюПолосу(Road road, double pos)
            {
                if (road == null || road.Длина < 0.1) return 0.0;

                if (_lastLaneRoad != road)
                {
                    _lastLaneRoad = road;
                    _lastTargetOffset = double.NaN;
                    _committedLaneOffset = 0.0;
                    _committedLaneTick = 0;
                }

                double widthAtPos = road.НайтиШирину(pos);
                double halfW = widthAtPos / 2.0;
                double maxOff = halfW - 1.5;
                if (maxOff > 7.0) maxOff = 7.0;
                if (maxOff < 0.0) maxOff = 0.0;

                // ★ Раз в 1.5 сек пересматриваем решение. Между пересмотрами
                //   держим уже выбранный offset — иначе при движении через
                //   плотный ряд препятствий bestOff меняется каждый кадр,
                //   и target не может определиться.
                const int COMMIT_MS = 1500;
                bool canRethink = (Environment.TickCount - _committedLaneTick) > COMMIT_MS;

                // Форсированный пересмотр — если в зафиксированном offset'е
                // появилось препятствие ближе 30 м.
                if (!canRethink && _committedLaneTick != 0)
                {
                    double clearC = ОценитьСмещение(road, pos, _committedLaneOffset);
                    if (clearC < 30.0) canRethink = true;
                }

                double bestOff = _committedLaneOffset;

                if (canRethink)
                {
                    const double STEP = 0.25;
                    int n = (int)(2.0 * maxOff / STEP) + 1;

                    double bestClear = -1.0;

                    for (int i = 0; i < n; i++)
                    {
                        double off = -maxOff + i * STEP;
                        double clear = ОценитьСмещение(road, pos, off);

                        // ★ Требуем минимум +3 м разницы, чтобы переключиться.
                        //   Без этого порога микро-разница в 0.2 м заставляет
                        //   алгоритм прыгать между двумя почти одинаковыми offset'ами.
                        if (clear > bestClear + 3.0)
                        {
                            bestClear = clear;
                            bestOff = off;
                        }
                    }

                    _committedLaneOffset = bestOff;
                    _committedLaneTick = Environment.TickCount;
                }

                // Плавное смещение к bestOff — 0.15 м/кадр.
                if (double.IsNaN(_lastTargetOffset)) _lastTargetOffset = bestOff;
                const double DELTA_CAP = 0.15;
                double dt = bestOff - _lastTargetOffset;
                if (dt > DELTA_CAP) bestOff = _lastTargetOffset + DELTA_CAP;
                else if (dt < -DELTA_CAP) bestOff = _lastTargetOffset - DELTA_CAP;

                _lastTargetOffset = bestOff;
                _currentTargetOffset = bestOff;

                return bestOff;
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
                if (this == DebugAttached && Environment.TickCount - _dbgLaneTick > 1000)
                {
                    _dbgLaneTick = Environment.TickCount;
                    Logger.Log("Trol.Obst",
                        "off=" + off.ToString("0.00")
                        + " minDist=" + minDist.ToString("0.0"));
                }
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
                if (мир == null || мир.Дороги == null) return 20000;

                DoublePoint myPos = road.НайтиКоординаты(pos, 0);
                double myDir = road.НайтиНаправление(pos);

                double best = 20000;

                foreach (Road r in мир.Дороги)
                {
                    if (!(r is Рельс)) continue;

                    // Грубый отсев по bounding sphere — не считаем рельсы за 100+ м.
                    if (r.bounding_sphere != null)
                    {
                        DoublePoint mid = r.НайтиКоординаты(r.Длина * 0.5, 0);
                        if ((mid - myPos).Modulus > 60.0 + r.Длина * 0.5) continue;
                    }

                    foreach (Положение item in r.занятыеПоложения)
                    {
                        if (item.comment == this) continue;
                        if (!(item.comment is Трамвай tram)) continue;

                        // Стоящий трамвай не мешает.
                        if (Math.Abs(tram.скорость) < 0.5) continue;

                        DoublePoint tramPos = r.НайтиКоординаты(item.расстояние, item.отклонение);
                        DoublePoint delta = tramPos - myPos;
                        double dist = delta.Modulus;
                        if (dist > 40.0) continue;

                        // Раскладываем вектор на продольную и поперечную составляющие
                        // относительно НАШЕГО курса.
                        double forward = delta.x * Math.Cos(myDir) + delta.y * Math.Sin(myDir);
                        double left = -delta.x * Math.Sin(myDir) + delta.y * Math.Cos(myDir);

                        if (forward <= 0.0) continue;              // трамвай сзади — не мешает
                        if (Math.Abs(left) > 8.0) continue;        // сбоку — не пересекается

                        if (dist < best) best = dist;
                    }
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

                // ★ Защита: если список остановок рейса опустел — пересобираем его.
                if (рейс != null && (рейс.tripStopList == null || рейс.tripStopList.Count == 0))
                {
                    Logger.Log("Trol.AI", "tripStopList пуст для маршрута "
                        + (маршрут != null ? маршрут.number : "?")
                        + " — пересборка");

                    try { рейс.InitTripStopList(); } catch { }
                }

                // Пусть стоит, а не едет по инерции в стену
                if (_следующаяДорога == null
                    && (road.следующиеДороги == null || road.следующиеДороги.Length == 0))
                {
                    stand_brake = true;
                    скорость = 0.0;
                    система_управления.автоматически_управлять(0.0, 5.0, -1);
                    Logger.Log("Trol.Route.Next",
                        "тупик: road='" + (road.name ?? "?") + "' — стоим");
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
                double targetOffset = _currentTargetOffset;
                _currentTargetOffset = targetOffset;
                
                // ★ Если мы уже сместились в сторону (|off|>2) — значит мы в
                //   процессе объезда, препятствие в стороне, а не впереди.
                //   Тормозим позже — от 30 м, не от 60.
                double obstDist = Math.Abs(положение.отклонение) > 2.0 ? 30.0 : 60.0;
                if (dObstacleMyLane < obstDist)
                {
                    v = Math.Min(v, AIHelpers.SpeedForBraking(
                        dObstacleMyLane,
                        AIHelpers.DecelObstacle,
                        AIHelpers.BufferObstacle));
                }

                // ★ В пол глушим только если obstacle вплотную И мы ещё на осевой.
                //   Если сместились — препятствие в стороне, не глушим.
                bool overtaking = Math.Abs(положение.отклонение) > 2.0;
                if (dObstacleMyLane < 4.0 && !overtaking)
                {
                    v = 0.0;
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

                if (road.кривая && road.АбсолютныйРадиус > 0.1)
                    v = Math.Min(v, AIHelpers.SpeedForCurve(road.АбсолютныйРадиус));

                if (_следующаяДорога != null && _следующаяДорога.кривая
    && _следующаяДорога.АбсолютныйРадиус > 0.1
    && _следующаяДорога.АбсолютныйРадиус < 30.0)   // ★ только реальные кривые
                {
                    double vc = AIHelpers.SpeedForCurve(_следующаяДорога.АбсолютныйРадиус);
                    double va = Math.Sqrt(vc * vc + 2.0 * 2.0 * Math.Max(0.0, dEndOfRoad));
                    v = Math.Min(v, va);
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
                    DoublePoint endOfRoad = road.НайтиКоординаты(road.Длина - 0.1, 0);
                    DoublePoint startNext = _следующаяДорога.НайтиКоординаты(0.5, 0);
                    DoublePoint vec = startNext - endOfRoad;

                    double ang;
                    if (vec.Modulus < 0.1)
                    {
                        ang = new DoublePoint(_следующаяДорога.направления[0] - direction).Angle;
                    }
                    else
                    {
                        ang = vec.Angle - direction;
                        while (ang > Math.PI) ang -= 2 * Math.PI;
                        while (ang < -Math.PI) ang += 2 * Math.PI;
                    }

                    double absAng = Math.Abs(ang);
                    bool sharpTurn = absAng > Math.PI / 3.0;   // >60°

                    if (!onHill || sharpTurn)
                    {
                        v = Math.Min(v, AIHelpers.SpeedForTurn(ang, dEndOfRoad));
                    }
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
                    double angJ = Math.Abs(new DoublePoint(
                        _следующаяДорога.направления[0] - road.направления[1]).Angle);
                    if (angJ > 0.5)   // ~30° — только реальные повороты
                        v = Math.Min(v, AIHelpers.SpeedForJunction(dEndOfRoad));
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

                if (nextStop != null && dStop > 0.0 && dStop < TURN_RANGE)
                {
                    указатель_поворота = 1;   // правый (остановка справа)
                    аварийная_сигнализация = false;
                }
                else if (_следующаяДорога != null && dEndOfRoad < TURN_RANGE)
                {
                    double angJ = new DoublePoint(
                        _следующаяДорога.направления[0] - road.направления[1]).Angle;

                    if (angJ > 0.35)               // заметный поворот «против часовой»
                    {
                        указатель_поворота = -1;   // левый
                        аварийная_сигнализация = false;
                    }
                    else if (angJ < -0.35)         // заметный поворот «по часовой»
                    {
                        указатель_поворота = 1;    // правый
                        аварийная_сигнализация = false;
                    }
                    else
                    {
                        указатель_поворота = 0;    // едем прямо
                    }
                }
                else
                {
                    указатель_поворота = 0;
                }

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

                // ★ Если ПС отклонился от осевой больше, чем на ширину дороги — мы уже
                //   не на проезжей части. Глушим ход, чтобы не «уезжать» дальше.
                double halfW = road.НайтиШирину(pos) / 2.0;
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

                // ★ HashSet<T> в .NET 2.0 недоступен — используем Dictionary<Road,bool>.
                var visited = new Dictionary<Road, bool>();
                var queue = new Queue<KeyValuePair<Road, int>>();

                queue.Enqueue(new KeyValuePair<Road, int>(startRoad, 0));
                visited[startRoad] = true;

                int bestIdx = -1;

                while (queue.Count > 0)
                {
                    var pair = queue.Dequeue();
                    Road cur = pair.Key;
                    int depth = pair.Value;

                    // Ищем cur в pathes. Сначала вперёд от рейс_index, потом назад.
                    // Без обратного прохода BFS не находит маршрут, когда автобус
                    // по ошибке оказался на сегменте ПОЗАДИ рейс_index — и тогда
                    // _следующаяДорога становится null, а автобус уходит со сплайна.
                    for (int i = рейс_index + 1; i < рейс.pathes.Length; i++)
                    {
                        if (рейс.pathes[i] == cur)
                        {
                            if (bestIdx < 0 || i < bestIdx) bestIdx = i;
                            break;
                        }
                    }
                    if (bestIdx < 0)
                    {
                        for (int i = Math.Min(рейс_index, рейс.pathes.Length) - 1; i >= 0; i--)
                        {
                            if (рейс.pathes[i] == cur)
                            {
                                bestIdx = i;
                                break;
                            }
                        }
                    }

                    if (depth >= maxDepth) continue;

                    if (cur.следующиеДороги != null)
                    {
                        for (int j = 0; j < cur.следующиеДороги.Length; j++)
                        {
                            Road next = cur.следующиеДороги[j];
                            if (next == null) continue;
                            if (visited.ContainsKey(next)) continue;
                            visited[next] = true;
                            queue.Enqueue(new KeyValuePair<Road, int>(next, depth + 1));
                        }
                    }
                }

                if (bestIdx < 0) return null;

                рейс_index = bestIdx;
                int nextIdx = bestIdx + 1;
                return (nextIdx < рейс.pathes.Length) ? рейс.pathes[nextIdx] : null;
            }


            // <summary>
            //  Возвращает желаемое смещение от центра дороги,
            /// чтобы обойти попутное ТС.
            // </summary>
            /// <summary>
            /// Целевое смещение от центра дороги: остановка → правый край,
            /// помеха → обход, иначе центр.
            /// </summary>
            private double ЖелаемоеОтклонение(Road road, double pos, double dStop)
            {
                double halfWidth = road.НайтиШирину(pos) / 2.0;

                // ─── 1) Остановка впереди — тянемся к правому краю ───
                if (nextStop != null && dStop >= -1.0 && dStop < 45.0)
                {
                    // t: 0 на 45 м, 1 у самой остановки.
                    double t = 1.0 - Math.Max(0.0, dStop) / 45.0;
                    if (t < 0.0) t = 0.0;
                    if (t > 1.0) t = 1.0;

                    // Полное смещение — к тротуару минус габарит.
                    double fullSideOffset = halfWidth - 1.9;
                    if (fullSideOffset < 0.0) fullSideOffset = 0.0;

                    return fullSideOffset * t;
                }

                // ─── 2) Помеха впереди — обходим ───
                Положение blocker = default(Положение);
                double bestGap = 999;
                foreach (Положение item in road.занятыеПоложения)
                {
                    if (item.comment == this) continue;
                    if (item.расстояние <= pos) continue;
                    if (item.comment is Transport other)
                    {
                        double diffDir = Math.Abs(new DoublePoint(other.direction - direction).Angle);
                        if (diffDir > Math.PI * 0.6) continue;
                    }
                    double gap = item.расстояние - pos;
                    if (gap < bestGap) { bestGap = gap; blocker = item; }
                }
                if (bestGap < 30.0
                    && Math.Abs(blocker.отклонение - положение.отклонение) <= 2.0)
                {
                    double myOffset = положение.отклонение;
                    double roomLeft = myOffset + halfWidth;
                    double roomRight = halfWidth - myOffset;
                    double target = (roomLeft > roomRight)
                        ? -halfWidth + 1.8
                        : halfWidth - 1.8;
                    if (target < -halfWidth + 0.8) target = -halfWidth + 0.8;
                    if (target > halfWidth - 0.8) target = halfWidth - 0.8;
                    return target;
                }

                // ─── 3) Свободно — по центру ───
                return 0.0;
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

            // ============================================================
            //  Ближайшая помеха (попутное ТС)
            // ============================================================
            // ============================================================
            //  Ближайшая помеха (попутное ТС) — на текущей и следующей дороге.
            // ============================================================
            private double РасстояниеДоПомехи(Road road, double pos, Road nextRoad)
            {
                double best = 20000;

                // ─── Помехи на текущей дороге ───
                foreach (Положение item in road.занятыеПоложения)
                {
                    if (item.comment == this) continue;
                    if (item.расстояние <= pos) continue;

                    if (item.comment is Transport other)
                    {
                        double diffDir = Math.Abs(new DoublePoint(other.direction - direction).Angle);
                        // ★ Не отсеиваем встречные — если препятствие в нашей полосе,
                        //   его угол будет маленьким, а встречные обычно идут по другой
                        //   полосе (отклонение отличается). Оставляем только грубый
                        //   фильтр на 150°.
                        if (diffDir > Math.PI * 5.0 / 6.0) continue;
                    }

                    double d = item.расстояние - pos;

                    // ★ Убираем отсев d < 3 — если препятствие близко, его надо видеть.
                    //   Нижнюю границу даёт сам контроллер (тормоз в пол).
                    if (d < best) best = d;
                }

                // ─── Помехи на следующей дороге (за перекрёстком/стыком) ───
                // ★ Если ПС уже уехал за стык и стоит там, на текущей дороге его
                //   позиций нет. Проверяем следующую — иначе автобус влетает в него.
                if (nextRoad != null)
                {
                    double baseDist = road.Длина - pos;
                    if (baseDist < 80.0)
                    {
                        foreach (Положение item in nextRoad.занятыеПоложения)
                        {
                            if (item.comment == this) continue;

                            if (item.comment is Transport other)
                            {
                                double diffDir = Math.Abs(new DoublePoint(other.direction - direction).Angle);
                                if (diffDir > Math.PI * 5.0 / 6.0) continue;
                            }

                            double d = baseDist + item.расстояние;
                            if (d < best) best = d;
                        }
                    }
                }

                // ★ Никакого обрезания на 20 м. Вызывающий блок сам решает,
                //   с какого расстояния тормозить (60 м).
                return best;
            }

            private bool ПаркСодержитПуть(Road road)
            {
                if (парк == null || парк.пути_стоянки == null) return false;
                foreach (var p in парк.пути_стоянки) if (p == road) return true;
                return false;
            }

            // ============================================================
            //  Стоянка на остановке
            // ============================================================
            private void ОбработатьОстановку(double dStop)
            {
                if (nextStop == null) return;

                bool уОстановки = dStop <= 6.0 && dStop > -5.0;
                if (!уОстановки)
                {
                    if (скорость_abs > 0.5) ОткрытьДвери(false);
                    return;
                }

                if (скорость_abs > 0.3) return;

                stand_brake = true;

                if (осталось_стоять <= 0.0)
                {
                    осталось_стоять = 8.0 + Cheats._random.NextDouble() * 5.0;
                    if (базоваяОстановка != null && базоваяОстановка.serviceStop)
                    {
                        осталось_стоять = 1.0 + Cheats._random.NextDouble() * 3.0;
                        стоим_с_закрытыми_дверями = true;
                    }
                    return;
                }

                if (стоим_с_закрытыми_дверями)
                {
                    осталось_стоять -= World.прошлоВремени;
                }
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
                }
            }



            // ============================================================
            //  Руление с lookahead
            // ============================================================
            private void УправлятьРулём(Road road, double pos, double dEndOfRoad, double dStop)
            {
                // ★ Длина конкретного ТС: одиночка ~10–12 м, ЗиУ-683 ~17–18 м.
                //   Длинный ПС должен смотреть дальше — иначе задняя секция
                //   срезает поворот по короткому радиусу.
                double vehicleLength = length0 + length1;
                if (vehicleLength < 5.0) vehicleLength = 12.0;
                double lengthFactor = vehicleLength / 12.0;
                if (lengthFactor < 1.0) lengthFactor = 1.0;
                if (lengthFactor > 1.8) lengthFactor = 1.8;

                // ═══════════════════════════════════════════════════════════════
                //  1. Целевое смещение от осевой.
                //     положительное = вправо (правостороннее движение).
                //     Остановка → плавно смещаемся к правому краю.
                // ═══════════════════════════════════════════════════════════════
                // ★ Выбор полосы по препятствиям — на основе старой рабочей логики.
                double targetOffset = ВыбратьЦелевуюПолосу(road, pos);

                // Прижим к остановке — поверх выбора полосы. Остановка справа,
                // значит targetOffset смещается вправо (то есть в минус).
                if (nextStop != null)
                {
                    double dStopSteer = dStop;
                    if (dStopSteer > -1.0 && dStopSteer < 20.0)
                    {
                        double halfWidth = road.НайтиШирину(pos) / 2.0;
                        double stopOffset = -(halfWidth - 1.5);

                        double t = 1.0 - Math.Max(0.0, dStopSteer) / 20.0;
                        if (t < 0.0) t = 0.0;
                        if (t > 1.0) t = 1.0;

                        targetOffset = targetOffset + (stopOffset - targetOffset) * t;
                    }
                }

                // ═══════════════════════════════════════════════════════════════
                //  2. Формула руления из оригинальной Trancity.
                //     Не используем «целевую точку в мире» — это давало
                //     резкие ±45° при малой forward-компоненте.
                // ═══════════════════════════════════════════════════════════════
                double roadBearing = road.НайтиНаправление(pos);
                double steer = -new DoublePoint(roadBearing - direction).Angle;

                // ★ Мёртвая зона 0.30 не пропускала сигнал при offErr=0.25,
                //   и троллейбус застревал в 25 см от полосы. Уменьшаем до
                //   0.05 (только против шума), коэффициент 0.08 → 0.20.
                //   При offErr = 0.25 получим steer = 0.05 рад ≈ 3° —
                //   этого хватает, чтобы сместить машину.
                double offErr = положение.отклонение - targetOffset;
                const double STEER_DEADZONE = 0.05;
                if (Math.Abs(offErr) > STEER_DEADZONE)
                {
                    steer += 0.20 * offErr;
                }

                // Удержание от съезда за края дороги.
                double halfWidthSteer = road.НайтиШирину(pos) / 2.0;
                if (положение.отклонение < -halfWidthSteer + 1.0)
                {
                    steer -= 0.3;
                }
                else if (положение.отклонение > halfWidthSteer - 1.0)
                {
                    steer += 0.3;
                }

                // Ограничение руля физическим диапазоном (π/4 = 45°).
                if (steer > Math.PI / 4.0) steer = Math.PI / 4.0;
                if (steer < -Math.PI / 4.0) steer = -Math.PI / 4.0;

                LogSteerIfStuck(steer, 0.0, 0.0);

                const double rate = 1.5;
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