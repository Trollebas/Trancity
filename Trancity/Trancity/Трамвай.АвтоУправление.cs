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
            private Рельс _lastSwitchRail = null;
            private int _lastSwitchIndex = 0;
            private double _signalWaitTime = 0.0;
            private int _switchLogTick = 0;
            private string how;
            private int _turnLatch = 0;
            private double _turnHoldTime = 0.0;

            public override void АвтоматическиУправлять(World мир)
            {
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

                if (рейс != null && мир.time < рейс.время_отправления)
                {
                    stand_brake = true;
                    система_управления.автоматически_управлять(0.0, 0.0, 0);
                    return;
                }

                ОбновитьРейс();
                UpdateTripStops();

                if (рейс != null && (рейс.tripStopList == null || рейс.tripStopList.Count == 0))
                {
                    try { рейс.InitTripStopList(); } catch { }
                }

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
                string how = "none";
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
                            { num8 = b; decisionMade = true; how = "direct"; break; }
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
                        { num8 = best; decisionMade = true; how = "reach" + bestHops; }
                    }

                    // --- ДИАГНОСТИКА (самодостаточная, ничего внешнего не требует) ---
                   // double dEndDbg = rail.Длина - pos;
                   // if (dEndDbg < 60.0 && Environment.TickCount - _switchLogTick > 1000)
                   // {
                   //     _switchLogTick = Environment.TickCount;
                   //     var sb = new System.Text.StringBuilder();
                   //     sb.Append("rail#" + мир.Найти_индекс(rail));
                   //     sb.Append(" dEnd=" + dEndDbg.ToString("0.0"));
                   //     sb.Append(" CUR=" + rail.следующий_рельс);
                   //     sb.Append(" PICK=" + num8 + " by=" + how);
                   //     sb.Append(" decided=" + (decisionMade ? "Y" : "N"));
                   //     sb.Append(" target=" + (target != null ? "#" + мир.Найти_индекс(target) : "null"));
                   //     sb.Append(" ri=" + рейс_index);
                   //
                   //     sb.Append(" occ=[");
                   //     if (рейс != null && рейс.pathes != null)
                   //         for (int i = 0; i < рейс.pathes.Length; i++)
                   //             if (рейс.pathes[i] == rail) sb.Append(i + " ");
                   //     sb.Append("]");
                   //
                   //     if (рейс != null && рейс.pathes != null)
                   //     {
                   //         sb.Append(" route:");
                   //         int from = Math.Max(0, рейс_index - 1);
                   //         int to = Math.Min(рейс.pathes.Length - 1, рейс_index + 4);
                   //         for (int i = from; i <= to; i++)
                   //             sb.Append(" " + i + "=" + (рейс.pathes[i] != null
                   //                 ? "#" + мир.Найти_индекс(рейс.pathes[i]) : "null"));
                   //     }
                   //
                   //     DoublePoint j = rail.НайтиКоординаты(rail.Длина, 0);
                   //     double fwd = rail.НайтиНаправление(rail.Длина);
                   //     for (int b = 0; b < rail.следующие_рельсы.Length; b++)
                   //     {
                   //         var br = rail.следующие_рельсы[b];
                   //         if (br == null) { sb.Append(" b" + b + "=null"); continue; }
                   //         double L = Math.Min(20.0, br.Длина);
                   //         double dev = (br.НайтиКоординаты(L, 0) - j).Angle - fwd;
                   //         while (dev > Math.PI) dev -= 2 * Math.PI;
                   //         while (dev < -Math.PI) dev += 2 * Math.PI;
                   //         string nx = (br.следующие_рельсы != null && br.следующие_рельсы.Length > 0
                   //                      && br.следующие_рельсы[0] != null)
                   //             ? "#" + мир.Найти_индекс(br.следующие_рельсы[0]) : "end";
                   //         sb.Append(" b" + b + "=#" + мир.Найти_индекс(br)
                   //                 + " L" + br.Длина.ToString("0")
                   //                 + " dev" + (dev * 180.0 / Math.PI).ToString("0")
                   //                 + (br.кривая ? "C" : "S") + " -> " + nx);
                   //     }
                   //     Logger.Log("AI.Switch", sb.ToString());
                   // }
                }

                Рельс nextRail = null;
                if (rail.следующие_рельсы != null && rail.следующие_рельсы.Length > num8)
                    nextRail = rail.следующие_рельсы[num8];

                double dStop = РасстояниеДоОстановки(rail, pos);
                double dSignal = РасстояниеДоСигнала(rail, pos, nextRail);
                double dObstacle = РасстояниеДоПомехи(rail, pos);
                double dEndOfRail = rail.Длина - pos;

                if (dSignal == 20000.0 && _signalWaitTime > 0.0)
                {
                    _signalWaitTime = 0.0;
                }


                // ★ ПРИНУДИТЕЛЬНЫЙ ПЕРЕВОД СТРЕЛКИ (ТОЛЬКО НА ПОДХОДЕ)
                bool forceAcceleration = false;
                double switchWindow = Math.Max(50.0, rail.расстояние_добавочных_проводов + 10.0);

                if (decisionMade && dEndOfRail > 0 && dEndOfRail < switchWindow)
                {
                    if (rail.ЗахватитьСтрелку(this, num8))
                    {
                        _aiSwitchTarget = num8;
                        _aiSwitchTargetTick = Environment.TickCount;

                        bool isBrakingForStop = nextStop != null && dStop > -10.0 && dStop < 30.0;
                        bool isBrakingForSignal = dSignal > -10.0 && dSignal < 30.0;
                        if (!isBrakingForStop && !isBrakingForSignal)
                        {
                            forceAcceleration = true;
                            if (система_управления is Система_управления.РКСУ_Трамвай tramCtrl)
                                if (tramCtrl.позиция_контроллера < 1) tramCtrl.позиция_контроллера = 1;
                        }
                    }
                    // не захватили — стрелкой владеет другой, просто едем/ждём. Ничего не пишем.
                }

                // ────── Скорость ──────
                double v = AIHelpers.MaxSpeed;

                // Если мы принудительно переводим стрелку, не даем скорости упасть до 0
                if (forceAcceleration)
                {
                    v = Math.Max(v, 2.0);
                }

                if (nextStop != null && dStop > -50.0 && dStop < 250.0)
                    v = Math.Min(v, AIHelpers.SpeedForBraking(dStop, AIHelpers.DecelStop, AIHelpers.BufferStop));

                // ★ Тормозим перед светофором (с проверкой на красный)
                if (dSignal < 250.0)
                    v = Math.Min(v, AIHelpers.SpeedForBraking(dSignal, AIHelpers.DecelSignal, AIHelpers.BufferSignal));

                // ★ ЛОГИКА ОЖИДАНИЯ 5 СЕКУНД ПЕРЕД СВЕТОФОРОМ
                if (dSignal > 0 && dSignal < 10.0)
                {
                    // Если мы вплотную к светофору (и он красный/желтый) — сбрасываем таймер
                    _signalWaitTime = 5.0;
                    v = 0.0;
                    stand_brake = true;
                }
                else if (_signalWaitTime > 0.0)
                {
                    // Если светофор стал зеленым, но таймер еще тикает — стоим
                    _signalWaitTime -= World.прошлоВремени;
                    v = 0.0;
                    stand_brake = true;
                }

                // ★ Если мы вплотную к красному светофору — стоп.
                if (dSignal < 10.0 && dSignal > -10.0)
                {
                    v = 0.0;
                    stand_brake = true;
                }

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
                    double angJ = Math.Abs(ОтклонениеВетки(rail, nextRail));
                    if (angJ > 0.35)
                        v = Math.Min(v, AIHelpers.SpeedForJunction(dEndOfRail));
                }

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

            private double РасстояниеДоОстановки(Рельс rail, double pos)
            {
                if (рейс == null || рейс.pathes == null || nextStop == null || rail == null) return 20000;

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
                        // Ищем nextStop на этой дороге.
                        if (r.objects != null)
                        {
                            foreach (object o in r.objects)
                            {
                                Stop s = o as Stop;
                                if (s == null) continue;
                                if (s == nextStop || (s.название != null && s.название == nextStop.название))
                                {
                                    // ★ ОСТАНОВКА ЗА 5 МЕТРОВ ДО КОНЦА
                                    double stopDist = nextStop.distance;
                                    if (stopDist > r.Длина - 5.0)
                                    {
                                        stopDist = r.Длина - 5.0;
                                    }
                                    return acc + stopDist;
                                }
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
                        if (d > -10.0 && d < best) best = d;
                    }
                    else if (o is Visual_Signal vs)
                    {
                        if (vs.система.сигнал != Сигналы.Красный) continue;
                        double d = vs.положение.расстояние - pos;
                        if (d > -10.0 && d < best) best = d;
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
                if (rail == null) return best;

                foreach (Положение item in rail.занятыеПоложения)
                {
                    if (item.comment == this) continue;
                    if (item.расстояние <= pos) continue;

                    double gap = item.расстояние - pos;
                    if (item.comment is Transport other)
                    {
                        gap -= other.length0; // вылет вперёд встречного/попутного
                    }

                    // ★ ИСПРАВЛЕНИЕ БАГА: теперь меняем best, а не num3
                    if (gap < 60.0 && gap < best)
                        best = gap;
                }

                // ★ Проверка следующего рельса (за перекрёстком)
                Рельс nextRail = null;
                if (rail.следующие_рельсы != null && rail.следующие_рельсы.Length > 0)
                    nextRail = rail.следующие_рельсы[rail.следующий_рельс < rail.следующие_рельсы.Length ? rail.следующий_рельс : 0];

                if (nextRail != null)
                {
                    double baseDist = rail.Длина - pos;
                    if (baseDist < 80.0)
                    {
                        foreach (Положение item in nextRail.занятыеПоложения)
                        {
                            if (item.comment == this) continue;
                            double gap = baseDist + item.расстояние;
                            if (item.comment is Transport other) gap -= other.length0;
                            if (gap < 60.0 && gap < best) best = gap;
                        }
                    }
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

                bool уОстановки = dStop <= 6.0 && dStop > -5.0;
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