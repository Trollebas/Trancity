using Common;
using Engine;
using System;
using System.Collections.Generic;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.TextBox;

namespace Trancity
{
    public abstract partial class Трамвай
    {
        public partial class ОбычныйТрамвай
        {
            private const double GradeAcceleration = 2.2;
            private Рельс _lastSwitchRail = null;
            private int _lastSwitchIndex = 0;

            private int _turnLatch = 0;
            private double _turnHoldTime = 0.0;
            private double LimitSignalSpeed(double limit, double distance)
            {
                // На зелёный distance уже относится к следующему запрещающему сигналу.
                if (distance >= 250) return limit;
                if (ТормозитьПередСигналом(distance) || distance < 10)
                {
                    stand_brake = true;
                    return 0;
                }
                return Math.Min(limit, AIHelpers.SpeedForBraking(distance, 1.1, AIHelpers.BufferSignal));
            }

            private double forwardClearance = double.PositiveInfinity;

            private static double SafeForwardSpeed(double speed, double gap, double dt)
            {
                // Последний рубеж, если рабочее торможение запоздало.
                return Math.Min(speed, Math.Max(0, gap - 1.0) / dt);
            }

            public override void АвтоматическиУправлять(World мир)
            {
                forwardClearance = double.PositiveInfinity;
                stand_brake = false;
                double num = 2000.0;
                double num2 = 2000.0;
                double num3 = 2000.0;
                double num4 = 2000.0;
                double numSignal = 20000.0;

                if (рейс == null)
                {
                    осталось_стоять = 0.0;
                    стоим_с_закрытыми_дверями = false;
                    stand_brake = false;
                }

                if (передняя_ось == null || передняя_ось.текущий_рельс == null)
                {
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 0.0, 0);
                    return;
                }

                Рельс rail = передняя_ось.текущий_рельс;
                double pos = передняя_ось.пройденное_расстояние_по_рельсу;

                bool waiting = рейс != null && мир.time < рейс.время_отправления;
                bool parked = ПаркСодержитПуть(rail) && скорость_abs < 0.3 &&
                    (waiting || рейс == null || в_парк || рейс_index == рейс.pathes.Length - 1);
                if (parked)
                {
                    СтоянкаВДепо();
                    токоприёмник.поднимается = false;
                    система_управления.автоматически_управлять(0, 0, 0);
                    return;
                }
                if (!ЗакрытьДверьДепо() || waiting)
                {
                    включены_фары = false;
                    stand_brake = true;
                    система_управления.автоматически_управлять(0, 0, 0);
                    return;
                }
                if (токоприёмник.Провод == null)
                    токоприёмник.НайтиПровод(мир.контактныеПровода2);
                токоприёмник.поднимается = true;
                включен = true;
                включены_фары = true;

                ОбновитьРейс();
                UpdateTripStops();

                if (рейс != null && рейс.tripStopList != null && рейс.tripStopList.Count > 0
                    && stopIndex >= рейс.tripStopList.Count)
                {
                    stopIndex = рейс.tripStopList.Count;
                    nextStop = null;
                    currentStop = null;
                    базоваяОстановка = null;
                }

                if (рейс != null && рейс.tripStopList != null
                    && nextStop == null && stopIndex < рейс.tripStopList.Count)
                {
                    nextStop = рейс.tripStopList[stopIndex].stop;
                    базоваяОстановка = nextStop;
                }

                // ============================================================
                //  ★ ИСПРАВЛЕНИЕ ВЫБОРА СТРЕЛКИ
                // ============================================================
                int num8 = 0;
                bool decisionMade = false;
                Рельс target = null;

                if (rail.следующие_рельсы != null && rail.следующие_рельсы.Length > 1)
                {
                    // --- Поиск требуемого рельса: сначала от рейс_index вперёд, потом с начала ---
                    if (рейс != null && рейс.pathes != null)
                    {
                        int start = (рейс_index >= 0 && рейс_index < рейс.pathes.Length) ? рейс_index : 0;
                        for (int i = start; i < рейс.pathes.Length; i++)
                        {
                            if (рейс.pathes[i] == rail)
                            {
                                if (i + 1 < рейс.pathes.Length) target = рейс.pathes[i + 1] as Рельс;
                                break;
                            }
                        }
                        if (target == null)
                        {
                            for (int i = 0; i < рейс.pathes.Length; i++)
                            {
                                if (рейс.pathes[i] == rail)
                                {
                                    if (i + 1 < рейс.pathes.Length) target = рейс.pathes[i + 1] as Рельс;
                                    break;
                                }
                            }
                        }
                    }

                    // --- 1. Прямое совпадение ---
                    if (target != null)
                    {
                        for (int b = 0; b < rail.следующие_рельсы.Length; b++)
                        {
                            if (rail.следующие_рельсы[b] == target)
                            { num8 = b; decisionMade = true; break; }
                        }
                    }

                    // --- 2. Достижимость: какая ветка приводит к рельсу маршрута ---
                    if (!decisionMade && target != null)
                    {
                        int best = -1, bestHops = int.MaxValue, ties = 0;
                        for (int b = 0; b < rail.следующие_рельсы.Length; b++)
                        {
                            int h = ХоповДоЦели(rail.следующие_рельсы[b], target, 3);
                            if (h < 0) continue;
                            if (h < bestHops) { bestHops = h; best = b; ties = 1; }
                            else if (h == bestHops) ties++;
                        }
                        if (best >= 0 && ties == 1)
                        { num8 = best; decisionMade = true; }
                    }

                    // Прогноз сигналов, препятствий и поворота должен следовать ручному выбору.
                    if (rail.РучнойПеревод && rail.ВладелецСтрелки == this)
                    {
                        num8 = rail.следующий_рельс;
                        decisionMade = true;
                    }
                }

                Рельс nextRail = null;
                if (rail.следующие_рельсы != null && rail.следующие_рельсы.Length > num8)
                    nextRail = rail.следующие_рельсы[num8];

                double dStop = РасстояниеДоОстановки(rail, pos);
                double dSignal = РасстояниеДоСигнала(rail, pos, nextRail);

                double berth = TerminalClearance(мир, rail, pos);
                if (berth <= 0.5 && скорость_abs < 0.3)
                {
                    включены_фары = false;
                    stand_brake = true;
                    система_управления.автоматически_управлять(0, 0, 0);
                    return;
                }
                forwardClearance = РасстояниеДоПомехи(rail, pos, nextRail);
                forwardClearance = Math.Min(forwardClearance, ДоКонфликта(мир));
                double dObstacle = Math.Min(berth + AIHelpers.BufferObstacle, forwardClearance);
                double dEndOfRail = rail.Длина - pos;


                // ★ ПРИНУДИТЕЛЬНЫЙ ПЕРЕВОД СТРЕЛКИ (ТОЛЬКО НА ПОДХОДЕ)

                bool waitForSwitch = false;
                double switchWindow = Math.Max(50.0, rail.расстояние_добавочных_проводов + 10.0);

                if (decisionMade && dEndOfRail > 0 && dEndOfRail < switchWindow)
                {
                    if (ЯБлижайшийКСтрелке(мир, rail, pos) && rail.ЗахватитьСтрелку(this, num8))
                    {
                        _aiSwitchTarget = num8;
                        _aiSwitchTargetTick = Environment.TickCount;


                    }
                    else waitForSwitch = true;
                }

                // ────── Скорость ──────
                // Раньше использовались общие 16 м/с и 2 м/с². РКСУ начинает с Т1 (0,7 м/с²),
                // поэтому планируем подход по Т2 с запасом до максимального торможения.
                const double tramSpeed = 52.0 / 3.6;
                const double stopDeceleration = 1.1;
                double v = tramSpeed;
                // Чужая стрелка может увести вагон на более позднюю часть рейса.
                // Ждём перед развилкой до освобождения последней осью предыдущего вагона.
                if (waitForSwitch)
                {
                    v = AIHelpers.SpeedForBraking(dEndOfRail, stopDeceleration, 4.0);
                    v = Math.Min(v, tramSpeed);
                    if (dEndOfRail <= 5.0 || скорость_abs * скорость_abs >= 3.6 * (dEndOfRail - 2.0))
                        stand_brake = true;
                }



                if (nextStop != null && dStop > -5.0 && dStop < 250.0)
                {
                    // На спуске часть тормозного усилия уходит на компенсацию перепада высоты.
                    double drop = rail.НайтиВысоту(pos) - nextStop.road.НайтиВысоту(nextStop.distance);
                    double downhill = GradeAcceleration * Math.Max(0.0, drop) / Math.Max(1.0, dStop);
                    double deceleration = Math.Max(0.6, stopDeceleration - downhill);
                    v = Math.Min(v, AIHelpers.SpeedForBraking(dStop, deceleration, AIHelpers.BufferStop));
                }

                v = LimitSignalSpeed(v, dSignal);

                if (dObstacle < 100.0)
                    v = Math.Min(v, AIHelpers.SpeedForBraking(dObstacle, 1.05, 1.35));

                if (rail.кривая && rail.АбсолютныйРадиус > 0.1)
                    v = Math.Min(v, AIHelpers.SpeedForCurve(rail.АбсолютныйРадиус));

                if (nextRail != null && nextRail.кривая && nextRail.АбсолютныйРадиус > 0.1)
                {
                    double vc = AIHelpers.SpeedForCurve(nextRail.АбсолютныйРадиус);
                    double va = Math.Sqrt(vc * vc + 2.0 * 2.0 * Math.Max(0.0, dEndOfRail));
                    v = Math.Min(v, va);
                }

                if (nextRail != null)
                {
                    DoublePoint endOfRail = rail.НайтиКоординаты(rail.Длина - 0.1, 0);
                    DoublePoint startNext = nextRail.НайтиКоординаты(0.5, 0);
                    DoublePoint vec = startNext - endOfRail;

                    double ang;
                    if (vec.Modulus < 0.1)
                        ang = new DoublePoint(nextRail.направления[0] - direction).Angle;
                    else
                    {
                        ang = vec.Angle - direction;
                        while (ang > Math.PI) ang -= 2 * Math.PI;
                        while (ang < -Math.PI) ang += 2 * Math.PI;
                    }

                    v = Math.Min(v, AIHelpers.SpeedForTurn(ang, dEndOfRail));
                }

                v = LimitSwitchSpeed(v, rail, nextRail, pos);

                if (ПаркСодержитПуть(rail))
                    v = Math.Min(v, AIHelpers.MaxSpeedDepot);

                // ────── Стоянка ──────
                ОбработатьОстановку(dStop);

                // ★ Если ОбработатьОстановку включила ручник (из-за дверей или красного света),
                // принудительно обнуляем скорость для системы управления.
                if (stand_brake)
                {
                    v = 0.0;
                }

                // ────── Отправка ──────
                double distSend = dEndOfRail;
                if (nextStop != null && dStop < distSend) distSend = dStop;
                if (dSignal < distSend) distSend = dSignal;
                if (dObstacle < distSend) distSend = dObstacle;
                if (distSend < 0) distSend = 0;

                if (v < -3.0) v = -3.0;

                // ────── Поворотники ──────
                const double TURN_RANGE = 30.0;
                const double CURV_ON = 0.010;
                const double CURV_OFF = 0.005;
                const double BEND_HOLD = 0.8;

                double curvAhead = 0.0;
                {
                    double probe = Math.Min(15.0, rail.Длина - pos);
                    if (probe >= 3.0)
                    {
                        double d = new DoublePoint(
                            rail.НайтиНаправление(pos + probe) - rail.НайтиНаправление(pos)).Angle;
                        curvAhead = d / probe;
                    }
                }

                int bendDir = 0;
                if (curvAhead > CURV_ON) bendDir = -1;
                else if (curvAhead < -CURV_ON) bendDir = 1;

                if (bendDir != 0) { _turnLatch = bendDir; _turnHoldTime = BEND_HOLD; }
                else if (_turnLatch != 0)
                {
                    if (Math.Abs(curvAhead) > CURV_OFF) _turnHoldTime = BEND_HOLD;
                    else _turnHoldTime -= World.прошлоВремени;
                    if (_turnHoldTime <= 0.0) { _turnLatch = 0; _turnHoldTime = 0.0; }
                }

                // Реальное отклонение продолжения — по пробе точки, не по направления[1].
                double angK = 0.0;
                if (nextRail != null)
                {
                    DoublePoint j = rail.НайтиКоординаты(rail.Длина, 0.0);
                    double fwd = rail.НайтиНаправление(rail.Длина);
                    double Lp = Math.Max(1.0, Math.Min(20.0, nextRail.Длина));
                    DoublePoint g = nextRail.НайтиКоординаты(Lp, 0.0) - j;
                    angK = (g.Modulus < 0.5)
                        ? new DoublePoint(nextRail.НайтиНаправление(nextRail.Длина) - fwd).Angle
                        : new DoublePoint(g.Angle - fwd).Angle;
                }

                bool turningNow = _turnLatch != 0 && Math.Abs(curvAhead) > CURV_OFF;

                int want = 0;
                if (turningNow) want = _turnLatch;
                else if (nextStop != null && dStop > 0.0 && dStop < TURN_RANGE) want = 1;
                else if (_turnLatch != 0) want = _turnLatch;
                else if (nextRail != null && dEndOfRail < TURN_RANGE)
                {
                    if (angK > 0.35) want = -1;
                    else if (angK < -0.35) want = 1;
                }

                if (want != 0) аварийная_сигнализация = false;
                указатель_поворота = want;

                система_управления.автоматически_управлять(v, distSend, num8);
            }

            private static bool IsTurnout(Рельс from, Рельс to)
            {
                return from != null && to != null &&
                    (from.следующие_рельсы.Length > 1 || to.предыдущие_рельсы.Length > 1);
            }

            private static double TurnoutSpeed(Рельс from, Рельс to)
            {
                double radius = Math.Min(from.кривая ? from.АбсолютныйРадиус : double.MaxValue,
                                         to.кривая ? to.АбсолютныйРадиус : double.MaxValue);
                if (radius < 100.0)
                    return Math.Max(14.0 / 3.6, Math.Min(22.0 / 3.6, Math.Sqrt(radius * 0.9)));
                return Math.Abs(ОтклонениеВетки(from, to)) > 0.15 ? 20.0 / 3.6 : 30.0 / 3.6;
            }

            private double LimitSwitchSpeed(double limit, Рельс rail, Рельс next, double pos)
            {
                // Проверяем и короткие звенья перед стрелкой, пока есть запас для служебного торможения.
                var path = рейс?.pathes;
                int i = рейс_index;
                bool onRoute = path != null && i >= 0 && i < path.Length && path[i] == rail;
                if (onRoute && i > 0)
                {
                    var previous = path[i - 1] as Рельс;
                    if ((pos < 15.0 || rail.кривая) && IsTurnout(previous, rail))
                        limit = Math.Min(limit, TurnoutSpeed(previous, rail));
                }

                double distance = rail.Длина - pos;
                while (next != null && distance <= 150.0)
                {
                    if (IsTurnout(rail, next))
                    {
                        double speed = TurnoutSpeed(rail, next);
                        // Выходим на заданную скорость за 6 м до стыка, замедление 0,9 м/с².
                        limit = Math.Min(limit, Math.Sqrt(speed * speed + 1.8 * Math.Max(0, distance - 6.0)));
                    }
                    if (!onRoute || ++i >= path.Length - 1 || path[i] != next) break;
                    rail = next;
                    distance += rail.Длина;
                    next = path[i + 1] as Рельс;
                }
                return limit;
            }

            /// <summary>Реальное отклонение ветки, рад. &lt;0 направо, &gt;0 налево.</summary>
            internal static double ОтклонениеВетки(Рельс rail, Рельс br, double probe = 20.0)
            {
                if (rail == null || br == null) return 0.0;
                DoublePoint j = rail.НайтиКоординаты(rail.Длина, 0);
                double fwd = rail.НайтиНаправление(rail.Длина);   // ПЕРЕДНЯЯ касательная
                double L = Math.Min(probe, br.Длина);
                double a = (br.НайтиКоординаты(L, 0) - j).Angle - fwd;
                while (a > Math.PI) a -= 2 * Math.PI;
                while (a < -Math.PI) a += 2 * Math.PI;
                return a;
            }

            private bool ЯБлижайшийКСтрелке(World мир, Рельс rail, double pos)
            {
                foreach (Transport t in мир.транспорты)
                {
                    if (t == this) continue;
                    var tr = t as Трамвай;
                    if (tr == null || tr.передняя_ось == null) continue;
                    if (tr.передняя_ось.текущий_рельс != rail) continue;
                    if (tr.передняя_ось.пройденное_расстояние_по_рельсу > pos) return false;
                }
                return true;
            }

            // Координаты помехи уже относятся к контуру кузова, включая хвост состава.
            private double ЗапасДоКузова()
            {
                var axle = текущее_положение;
                if (axle.Дорога == null) return length0;
                var delta = axle.Дорога.НайтиКоординаты(axle.расстояние, 0) - position;
                return Math.Max(0, length0 - delta.x * Math.Cos(direction) - delta.y * Math.Sin(direction));
            }

            private double РасстояниеДоПомехи(Рельс rail, double pos, Рельс nextRail)
            {
                double best = 20000;
                double nose = ЗапасДоКузова();
                double offset = -pos;
                var path = рейс?.pathes;
                int index = рейс_index;
                for (int step = 0; rail != null && step < 32 && offset < Math.Min(100, best + nose); step++)
                {
                    foreach (Положение item in rail.занятыеПоложения)
                    {
                        if (item.comment == this || Math.Abs(item.отклонение) > width + 0.15) continue;
                        double distance = offset + item.расстояние;
                        if (step == 0 && item.comment is Трамвай other &&
                            other.передняя_ось.текущий_рельс == rail &&
                            other.передняя_ось.в_обратную_сторону == передняя_ось.в_обратную_сторону)
                        {
                            // При наложении попутных вагонов выехать первым должен передний.
                            double front = other.передняя_ось.пройденное_расстояние_по_рельсу;
                            if (front < pos) continue;
                            if (front > pos && distance <= 0) return 0;
                        }
                        if (distance <= 0) continue;
                        double gap = distance - (item.comment is Transport ? nose + item.rearOverhang : 0);
                        best = Math.Min(best, gap);
                    }
                    offset += rail.Длина;
                    var exits = rail.следующиеДороги;
                    if (exits == null || exits.Length == 0) break;
                    Рельс target = step == 0 ? nextRail : null;
                    if (target == null && path != null && index >= 0 && index + 1 < path.Length && path[index] == rail)
                        target = path[index + 1] as Рельс;
                    if (target == null && exits.Length == 1) target = exits[0] as Рельс;
                    if (target == null || target == rail || Array.IndexOf(exits, target) < 0) break;
                    rail = target;
                    index++;
                }
                return best;
            }

            private bool ПаркСодержитПуть(Рельс rail)
            {
                if (парк == null || парк.пути_стоянки == null) return false;
                foreach (var p in парк.пути_стоянки) if (p == rail) return true;
                return false;
            }

            /// <summary>За сколько рельсов из branch достижим target. -1 = не достижим за maxHops.</summary>
            private static int ХоповДоЦели(Рельс branch, Рельс target, int maxHops)
            {
                if (branch == null || target == null) return -1;
                if (branch == target) return 0;
                var q = new Queue<Рельс>();
                var depth = new Dictionary<Рельс, int>();
                q.Enqueue(branch); depth[branch] = 0;
                while (q.Count > 0)
                {
                    var cur = q.Dequeue();
                    int d = depth[cur];
                    if (d >= maxHops) continue;
                    var nx = cur.следующие_рельсы;
                    if (nx == null) continue;
                    foreach (var n in nx)
                    {
                        if (n == null || depth.ContainsKey(n)) continue;
                        if (n == target) return d + 1;
                        depth[n] = d + 1;
                        q.Enqueue(n);
                    }
                }
                return -1;
            }

            private void ОбработатьОстановку(double dStop)
            {
                if (nextStop == null) return;
                // При смене рейса передняя ось стоящего вагона может быть за отметкой начальной остановки.
                bool atTerminus = stopIndex == 0 && рейс_index == 0 && скорость_abs < 0.1 &&
                                  nextStop.road == передняя_ось.текущий_рельс && dStop >= -7.0;
                if (dStop <= -5.0 && !atTerminus)
                {
                    stopIndex++;
                    nextStop = currentStop = null;
                    базоваяОстановка = null;
                    осталось_стоять = 0.0;
                    ОткрытьДвери(false);
                    UpdateTripStops();
                    return;
                }

                bool уОстановки = dStop <= 6.0;
                if (!уОстановки)
                {
                    if (скорость_abs > 0.5) ОткрытьДвери(false);
                    return;
                }
                if (скорость_abs > 0.3) return;

                stand_brake = true;   // ← держим трамвай на стоянке. НЕ УДАЛЯТЬ

                // ★ 3. Начало стоянки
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

                // ★ 4. Отсчёт стоянки
                if (стоим_с_закрытыми_дверями)
                {
                    осталось_стоять -= World.прошлоВремени;
                }
                else
                {
                    ОткрытьДвери(true);
                    if (двери_открыты) осталось_стоять -= World.прошлоВремени;
                }

                // ★ 5. ОТПРАВЛЕНИЕ — этот блок терялся при удалении isRedLight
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
        }
    }
}
