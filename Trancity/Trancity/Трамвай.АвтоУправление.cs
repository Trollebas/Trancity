using Common;
using Engine;
using System;
using System.Collections.Generic;

namespace Trancity
{
    public abstract partial class Трамвай
    {
        public partial class ОбычныйТрамвай
        {
            public override void АвтоматическиУправлять(World мир)
            {
                stand_brake = false;
                double num = 2000.0;
                double num2 = 2000.0;
                double num3 = 2000.0;    // ← ЭТО, расстояние до помехи впереди
                double num4 = 2000.0;
                double numSignal = 20000.0;

                // ★ Трамвай без маршрута — едет «как есть» по рельсам,
                //   не встаёт на ручник и не открывает двери на остановках.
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

                if (рейс != null && мир.time < рейс.время_отправления)
                {
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 0.0, 0);
                    return;
                }

                ОбновитьРейс();
                UpdateTripStops();
                // ★ Защита: если список остановок рейса опустел — пересобираем его.
                if (рейс != null && (рейс.tripStopList == null || рейс.tripStopList.Count == 0))
                {
                    Logger.Log("Tram.AI", "tripStopList пуст для маршрута "
                        + (маршрут != null ? маршрут.number : "?")
                        + " — пересборка");

                    try { рейс.InitTripStopList(); } catch { }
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
                }

                // ★ Выбор пера стрелки по маршруту
                int num8 = 0;
                if (rail.следующие_рельсы != null && rail.следующие_рельсы.Length > 1)
                {
                    Рельс target = null;
                    if (рейс != null && рейс.pathes != null)
                        for (int i = рейс_index; i < рейс.pathes.Length - 1; i++)
                            if (рейс.pathes[i] == rail) { target = рейс.pathes[i + 1] as Рельс; break; }

                    bool decisionMade = false;

                    // --- 1. Попытка через рейс ---
                    if (target != null)
                    {
                        for (int b = 0; b < rail.следующие_рельсы.Length; b++)
                        {
                            if (rail.следующие_рельсы[b] == target) { num8 = b; decisionMade = true; break; }
                        }
                    }

                    // --- 2. Fallback по геометрии, ТОЛЬКО если уверены ---
                    if (!decisionMade)
                    {
                        double bestDiff = double.MaxValue;
                        int bestIndex = -1;

                        // Целевое направление: направления следующего рельса маршрута
                        // (если известны), иначе — собственное направление.
                        double targetDir = direction;
                        if (рейс != null && рейс.pathes != null && рейс_index + 1 < рейс.pathes.Length)
                            targetDir = рейс.pathes[рейс_index + 1].направления[0];

                        for (int b = 0; b < rail.следующие_рельсы.Length; b++)
                        {
                            var br = rail.следующие_рельсы[b];
                            if (br == null) continue;
                            double diff = Math.Abs(new DoublePoint(br.направления[0] - targetDir).Angle);
                            if (diff < bestDiff) { bestDiff = diff; bestIndex = b; }
                        }

                        // ★ Соглашаемся только при отклонении < 45°. Иначе — не трогаем
                        //   стрелку: пусть остаётся как была (обычно это «прямо»).
                        if (bestIndex >= 0 && bestDiff < Math.PI / 4.0)
                        {
                            num8 = bestIndex;
                            decisionMade = true;
                        }
                    }

                    // --- 3. Применяем решение ---
                    if (decisionMade)
                    {
                        rail.следующий_рельс = num8;
                        if (rail.соседние_рельсы != null)
                            foreach (var r in rail.соседние_рельсы)
                                if (r != null) r.следующий_рельс = num8;
                    }
                }

                Рельс nextRail = null;
                if (rail.следующие_рельсы != null && rail.следующие_рельсы.Length > num8)
                    nextRail = rail.следующие_рельсы[num8];

                double dStop = РасстояниеДоОстановки(rail, pos);
                double dSignal = РасстояниеДоСигнала(rail, pos, nextRail);
                double dObstacle = РасстояниеДоПомехи(rail, pos);
                double dEndOfRail = rail.Длина - pos;

                // ────── Скорость ──────
                double v = AIHelpers.MaxSpeed;

                if (nextStop != null && dStop > -50.0 && dStop < 250.0)
                    v = Math.Min(v, AIHelpers.SpeedForBraking(dStop, AIHelpers.DecelStop, AIHelpers.BufferStop));

                if (dSignal < 250.0)
                    v = Math.Min(v, AIHelpers.SpeedForBraking(dSignal, AIHelpers.DecelSignal, AIHelpers.BufferSignal));

                if (dObstacle < 60.0)
                    v = Math.Min(v, AIHelpers.SpeedForBraking(dObstacle, AIHelpers.DecelObstacle, AIHelpers.BufferObstacle));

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

                if (rail.следующие_рельсы != null && rail.следующие_рельсы.Length > 1 && nextRail != null)
                {
                    double angJ = Math.Abs(new DoublePoint(
                        nextRail.направления[0] - rail.направления[1]).Angle);
                    if (angJ > 0.35)
                        v = Math.Min(v, AIHelpers.SpeedForJunction(dEndOfRail));
                }

                if (ПаркСодержитПуть(rail))
                    v = Math.Min(v, AIHelpers.MaxSpeedDepot);

                // ────── Стоянка ──────
                ОбработатьОстановку(dStop);

                // ────── Токоприёмник ──────
                if (ПаркСодержитПуть(rail) && скорость == 0)
                    токоприёмник.поднимается = false;
                else if (токоприёмник.Провод == null)
                    токоприёмник.НайтиПровод(мир.контактныеПровода2);
                else if (!токоприёмник.поднимается)
                    токоприёмник.поднимается = true;

                // ────── Отправка ──────
                double distSend = dEndOfRail;
                if (nextStop != null && dStop < distSend) distSend = dStop;
                if (dSignal < distSend) distSend = dSignal;
                if (dObstacle < distSend) distSend = dObstacle;
                if (distSend < 0) distSend = 0;

                if (v < -3.0) v = -3.0;

                // ────── Поворотники ──────
                const double TURN_RANGE = 30.0;

                if (nextStop != null && dStop > 0.0 && dStop < TURN_RANGE)
                {
                    // Подъезжаем к остановке — правый (остановка справа от пути).
                    указатель_поворота = 1;
                    аварийная_сигнализация = false;
                }
                else if (nextRail != null && dEndOfRail < TURN_RANGE)
                {
                    // Подъезжаем к развилке/повороту — по знаку угла между
                    // текущим рельсом и следующим.
                    double angJ = new DoublePoint(
                        nextRail.направления[0] - rail.направления[1]).Angle;

                    while (angJ > Math.PI) angJ -= 2 * Math.PI;
                    while (angJ < -Math.PI) angJ += 2 * Math.PI;

                    if (angJ > 0.35) { указатель_поворота = -1; аварийная_сигнализация = false; }  // влево
                    else if (angJ < -0.35) { указатель_поворота = 1; аварийная_сигнализация = false; }  // вправо
                    else { указатель_поворота = 0; }                                  // прямо
                }
                else
                {
                    указатель_поворота = 0;
                }

                система_управления.автоматически_управлять(v, distSend, num8);
            }

            private double РасстояниеДоОстановки(Рельс rail, double pos)
            {
                // ★ Защита от запуска без маршрута/наряда.
                //   Если рейса или остановки нет — считаем «остановка бесконечно далеко»,
                //   и ИИ просто едет, не пытаясь работать с null-структурами.
                if (рейс == null) return 20000;
                if (рейс.pathes == null || рейс.pathes.Length == 0) return 20000;
                if (nextStop == null) return 20000;
                if (rail == null) return 20000;

                bool started = false;
                double acc = 0;

                for (int i = 0; i < рейс.pathes.Length; i++)
                {
                    Road r = рейс.pathes[i];
                    if (r == null) continue;

                    if (!started && r == rail)
                    {
                        started = true;
                        acc = -pos;
                    }

                    if (started)
                    {
                        // ★ Stop на рельсе хранится в r.objects — перебираем с проверкой
                        //   типа и совпадения ссылок, без разыменования null.
                        if (r.objects != null)
                        {
                            foreach (object o in r.objects)
                            {
                                Stop s = o as Stop;
                                if (s == null) continue;
                                if (s == nextStop || (s.название != null && s.название == nextStop.название))
                                    return acc + nextStop.distance;
                            }
                        }
                        acc += r.Длина;
                    }
                }
                return 20000;
            }

            private double РасстояниеДоСигнала(Рельс rail, double pos, Рельс nextRail)
            {
                double best = 20000;

                foreach (object o in rail.objects)
                {
                    if (o is Светофорный_сигнал ss)
                    {
                        if (ss.сигнал != Сигналы.Красный && ss.сигнал != Сигналы.Жёлтый) continue;
                        double d = ss.расстояние - pos;
                        if (d > 0.5 && d < best) best = d;
                    }
                    else if (o is Visual_Signal vs)
                    {
                        if (vs.система.сигнал != Сигналы.Красный) continue;
                        double d = vs.положение.расстояние - pos;
                        if (d > 0.5 && d < best) best = d;
                    }
                }

                if (nextRail != null)
                {
                    double baseDist = rail.Длина - pos;
                    if (baseDist < best)
                    {
                        foreach (object o in nextRail.objects)
                        {
                            if (o is Светофорный_сигнал ss)
                            {
                                if (ss.сигнал != Сигналы.Красный && ss.сигнал != Сигналы.Жёлтый) continue;
                                double d = baseDist + ss.расстояние;
                                if (d < best) best = d;
                            }
                            else if (o is Visual_Signal vs)
                            {
                                if (vs.система.сигнал != Сигналы.Красный) continue;
                                double d = baseDist + vs.положение.расстояние;
                                if (d < best) best = d;
                            }
                        }
                    }
                }
                return best;
            }

            private double РасстояниеДоПомехи(Рельс rail, double pos)
            {
                double best = 20000;
                foreach (Положение item in rail.занятыеПоложения)
                {
                    double num3 = 2000.0;
                    if (item.comment == this) continue;
                    if (item.расстояние <= передняя_ось.пройденное_расстояние_по_рельсу) continue;

                    double gap = item.расстояние - передняя_ось.пройденное_расстояние_по_рельсу;

                    // ★ Учитываем габарит: реальный зазор = расстояние между
                    //   центрами минус вылеты обоих вагонов.
                    if (item.comment is Transport other)
                    {
                        gap -= other.length0;   // вылет встречного/попутного вперёд
                    }

                    if (gap < 60.0 && gap < num3)
                        num3 = gap;
                }
                return best;
            }

            private bool ПаркСодержитПуть(Рельс rail)
            {
                if (парк == null || парк.пути_стоянки == null) return false;
                foreach (var p in парк.пути_стоянки) if (p == rail) return true;
                return false;
            }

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
                }
            }
        }
    }
}