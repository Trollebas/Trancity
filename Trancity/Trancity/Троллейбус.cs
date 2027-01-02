using Common;
using Engine;
using SlimDX;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace Trancity
{
	public abstract partial class Троллейбус : Безрельсовый_Транспорт
	{
        public bool _игрокОткрылДвериВручную;
        public class АХ
		{
			private const double r = 0.68;

			private const double z = 0.17;

			public bool включён;

			public double полная_ёмкость;

			public double текущая_ёмкость;

			public double ускорение;

			public Троллейбус троллейбус;

            
            public bool заряжается
			{
				get
				{
					if (!включён && троллейбус.включен && троллейбус.система_управления is Система_управления.РКСУ_Троллейбус && троллейбус.штанги_подняты && !троллейбус.штанги_обесточены)
					{
						return текущая_ёмкость < полная_ёмкость;
					}
					return false;
				}
			}

			public АХ(Троллейбус троллейбус, double полная_ёмкость, double ускорение)
			{
				this.троллейбус = троллейбус;
				this.ускорение = ускорение;
				this.полная_ёмкость = полная_ёмкость;
				текущая_ёмкость = полная_ёмкость;
				if (this.ускорение > 0.0)
				{
					this.ускорение = Math.Min(1.0, this.ускорение);
				}
				else
				{
					this.ускорение = Cheats._random.NextDouble();
				}
			}

			public void Simulation()
			{
				if (включён && (троллейбус.штанги_подняты || !троллейбус.штанги_обесточены))
				{
					включён = false;
				}
				if (включён && полная_ёмкость > 0.0)
				{
					текущая_ёмкость -= 0.68 * Math.Abs(троллейбус.система_управления.ускорение) * World.прошлоВремени;
					if (текущая_ёмкость <= 0.0)
					{
						текущая_ёмкость = 0.0;
						включён = false;
					}
				}
				else if (заряжается)
				{
					текущая_ёмкость += 0.17 * World.прошлоВремени;
					текущая_ёмкость = Math.Min(текущая_ёмкость, полная_ёмкость);
				}
			}
		}

        // helper рядом с другими static-полями класса Троллейбус
        protected static bool ЕстьNaN(Double3DPoint p)
        {
            return double.IsNaN(p.x) || double.IsNaN(p.y) || double.IsNaN(p.z)
                || double.IsInfinity(p.x) || double.IsInfinity(p.y) || double.IsInfinity(p.z);
        }
        protected double _времяПростоя;

        private double _cachedKsCap = double.MaxValue;
        private int _ksCapCooldown = 0;
        private int _обратныйХод = 0;   // кадры, оставшиеся для отката
        public static class BotSettings
        {
            /// <summary>Полностью отключить все лимиты (для тестов).</summary>
            public static bool NoLimits = false;

            /// <summary>Отключить ограничения на стрелках и пересечениях КС.</summary>
            public static bool NoKsLimits = false;

            /// <summary>Отключить ограничение по кривым дороги.</summary>
            public static bool NoCurveLimits = false;

            /// <summary>Отключить общий потолок скорости (40 км/ч).</summary>
            public static bool NoTopSpeedCap = false;

            /// <summary>Потолок скорости в м/с при включённых лимитах. 11.0 ≈ 40 км/ч.</summary>
            public static double MaxSpeed = 11.0;

            /// <summary>Потолок при отключённых лимитах — 77 км/ч (21.4 м/с).</summary>
            public static double MaxSpeedNoCap = 21.4;
        }


        public class Колесо : MeshObject, MeshObject.IFromFile, IMatrixObject
		{
			private string _file = "";

			public DoublePoint базовоеНаправление;

			public Double3DPoint координаты;

			public bool левое;

			public double поворот;

			public double пройденноеРасстояние;

			public double радиус = 0.628;

			public Положение текущееПоложение;

			public string Filename => _file;

			public int MatricesCount => 1;

			public DoublePoint Направление => new DoublePoint(базовоеНаправление.x + поворот, базовоеНаправление.y);

			public Колесо(bool левое, string dir, string filename, double радиус)
			{
				this.левое = левое;
				meshDir = dir;
				_file = filename;
				this.радиус = радиус;
			}

			public Matrix GetMatrix(int index)
			{
				Matrix matrix = (левое ? (Matrix.RotationZ((float)(GameSettings.StaticDetails ? 0 : пройденноеРасстояние / радиус)) * Matrix.RotationY(0f - (float)(GameSettings.StaticDetails ? 0 : поворот)) * Matrix.RotationZ((float)базовоеНаправление.y) * Matrix.RotationY(0f - (float)(базовоеНаправление.x + Math.PI))) : (Matrix.RotationZ(0f - (float)(GameSettings.StaticDetails ? 0 : пройденноеРасстояние / радиус)) * Matrix.RotationY(0f - (float)(GameSettings.StaticDetails ? 0 : поворот)) * Matrix.RotationZ((float)базовоеНаправление.y) * Matrix.RotationY(0f - (float)базовоеНаправление.x)));
				return matrix * Matrix.Translation((float)координаты.x, (float)координаты.y, (float)координаты.z);
			}
		}
        private int _busDiagTick = 0;
        public static class StopSimulation
        {
            /// <summary>Сознательный пропуск остановок ботами.</summary>
            public static bool РазрешитьПропускОстановок = false;

            /// <summary>Вероятность пропуска одной остановки [0..1].</summary>
            public static double ШансПропускаОстановки = 0.15;

            /// <summary>Имитация отсутствия пассажиров: не открывать двери, ехать сразу.</summary>
            public static bool ИмитироватьОтсутствиеПассажиров = false;
        }


        public partial class ОбычныйТроллейбус : Троллейбус, IОбъектПривязки3D, IVector
		{


            private int _mvWinTick = 0, _mvLines = 0;
            private Road _mvRoad = null;
            private double _mvDir = double.NaN, _mvOff = double.NaN, _mvTgt = double.NaN;
            private int _mvSteer = 0, _mvPhase = -1;

            private void ЛогДвижения(Road road, double pos, double dStop, double dObs, double v)
            {
                if (this != DebugAttached) return;

                int now = Environment.TickCount;
                if (now - _mvWinTick >= 1000) { _mvWinTick = now; _mvLines = 0; }
                if (_mvLines >= 6) return;

                // Фаза подъезда к остановке
                int phase;
                if (nextStop == null) phase = 0;
                else if (dStop > 45) phase = 1;   // далеко
                else if (dStop > 6) phase = 2;   // прижим к правому краю
                else if (dStop > -5) phase = скорость_abs < 0.3 ? 4 : 3;  // 3=доезд, 4=стоянка
                else phase = 5;   // перелёт

                double dir = direction, off = положение.отклонение, tgt = _currentTargetOffset;
                double dDir = double.IsNaN(_mvDir) ? 0.0 : Math.Abs(new DoublePoint(dir - _mvDir).Angle);
                int st = Math.Abs(поворотРуля) < 0.03 ? 0 : Math.Sign(поворотРуля);

                bool chRoad = road != _mvRoad;
                bool chDir = dDir > 0.26;                                        // >15°
                bool chOff = double.IsNaN(_mvOff) || Math.Abs(off - _mvOff) > 1.0;
                bool chTgt = double.IsNaN(_mvTgt) || Math.Abs(tgt - _mvTgt) > 0.5;
                bool chPh = phase != _mvPhase;
                bool chSt = st != _mvSteer && st != 0;                          // смена знака руля
                if (!(chRoad || chDir || chOff || chTgt || chPh || chSt)) return;

                _mvRoad = road; _mvDir = dir; _mvOff = off; _mvTgt = tgt;
                _mvSteer = st; _mvPhase = phase; _mvLines++;

                string tags = (chRoad ? "R" : "") + (chDir ? "D" : "") + (chOff ? "O" : "")
                            + (chTgt ? "T" : "") + (chPh ? "P" : "") + (chSt ? "S" : "");

                Logger.Log("Bus.Move",
                    tags
                    + " road=" + (road != null ? road.name : "?")
                    + " pos=" + pos.ToString("0")
                    + " dir=" + (dir * 180.0 / Math.PI).ToString("0")
                    + " off=" + off.ToString("0.00")
                    + " tgt=" + tgt.ToString("0.00")
                    + " tgtS=" + _steerTargetFinal.ToString("0.00")
                    + " steer=" + поворотРуля.ToString("0.00")
                    + " dStop=" + (nextStop != null ? dStop.ToString("0") : "-")
                    + " ph=" + phase
                    + " obs=" + (dObs < 150 ? dObs.ToString("0") : "-")
                    + " v=" + скорость_abs.ToString("0.0") + "→" + v.ToString("0.0")
                    + " halfW=" + (road != null ? (road.НайтиШирину(pos) / 2.0).ToString("0.0") : "?")
                    + (stand_brake ? " SB" : ""));
            }

            // ─── Диагностика съезда с полотна ───
            private int _offState = 0;        // 0 = на дороге, 1 = съехал
            private int _offLogTick = 0;
            private int _offWinTick = 0;
            private int _offLinesThisSec = 0;
            private double _offWorstOver = 0.0;
            private int _offWheelMask = 0;
            private string _dbgSteerParts = "";

            /// <summary>
            /// Логирует съезд с полотна ПО СОБЫТИЮ: переход «на дороге → съехал»,
            /// «съехал → вернулся», и не чаще 1 строки в секунду пока съехавший.
            /// Только для ПС игрока (DebugAttached). Максимум 4 строки/с.
            /// over = насколько кромка кузова вышла за край дороги (>0 — уже трава).
            /// wheels = битовая маска колёс, потерявших сплайн.
            /// </summary>
            internal void ЛогСъезда(World мир, string where)
            {
                if (this != DebugAttached) return;
                Road road = положение.Дорога;
                if (road == null) return;

                double halfW = road.НайтиШирину(положение.расстояние) / 2.0;
                double myHalf = Math.Max(0.8, Math.Min(1.6, width));   // width — уже ПОЛУширина
                double off = положение.отклонение;
                double over = Math.Abs(off) + myHalf - halfW;

                int mask = 0;
                if (_колёса != null)
                    for (int i = 0; i < _колёса.Length && i < 16; i++)
                        if (_колёса[i] != null && _колёса[i].текущееПоложение.Дорога == null)
                            mask |= (1 << i);

                bool bad = over > 0.0 || (mask != 0 && скорость_abs > 0.5);
                int state = bad ? 1 : 0;

                if (over > _offWorstOver) _offWorstOver = over;
                _offWheelMask |= mask;

                int now = Environment.TickCount;
                if (now - _offWinTick >= 1000) { _offWinTick = now; _offLinesThisSec = 0; }

                bool edge = state != _offState;
                if (!edge)
                {
                    if (state == 0) { _offWorstOver = 0.0; _offWheelMask = 0; return; }
                    if (now - _offLogTick < 1000) return;      // копим worst, но не пишем
                }
                if (_offLinesThisSec >= 4) return;
                _offLinesThisSec++;
                _offLogTick = now;
                _offState = state;

                Logger.Log("Trol.Leave",
                    (edge ? (state == 1 ? "LEAVE " : "BACK  ") : "off   ")
                    + where
                    + " road#" + (мир != null ? мир.Найти_индекс(road) : -1)
                    + " pos=" + положение.расстояние.ToString("0")
                    + " halfW=" + halfW.ToString("0.00")
                    + " off=" + off.ToString("0.00")
                    + " over=" + over.ToString("0.00")
                    + " maxOver=" + _offWorstOver.ToString("0.00")
                    + " wheels=" + _offWheelMask
                    + " lane=" + _committedLaneOffset.ToString("0.00")
                    + " tgt=" + _lastTargetOffset.ToString("0.00")
                    + " tgtS=" + _steerTargetFinal.ToString("0.00")
                    + " steer=" + поворотРуля.ToString("0.00")
                    + " v=" + скорость_abs.ToString("0.0")
                    + " | " + _dbgSteerParts);

                if (state == 0) { _offWorstOver = 0.0; _offWheelMask = 0; }
            }

            public class Дополнение : MeshObject, MeshObject.IFromFile, IMatrixObject
			{
				public string file;

				public Тип_дополнения тип;

				public ЧастьТроллейбуса частьТроллейбуса;

				public string Filename
				{
					get
					{
						meshDir = частьТроллейбуса.meshDir;
						return file;
					}
				}

				public int MatricesCount => 1;
                
                public Дополнение(ЧастьТроллейбуса частьТроллейбуса, string filename, Тип_дополнения тип)
				{
					this.частьТроллейбуса = частьТроллейбуса;
					file = filename;
					this.тип = тип;
				}

				public Matrix GetMatrix(int index)
				{
					return частьТроллейбуса.last_matrix;
				}
			}

            public class Кузов : ЧастьТроллейбуса, MeshObject.IFromFile, IMatrixObject
			{
				public string Filename
				{
					get
					{
						meshDir = троллейбус.модель.dir;
						return троллейбус.модель.filename;
					}
				}

				public Кузов(ОбычныйТроллейбус троллейбус)
				{
					base.троллейбус = троллейбус;
				}
			}

			public class Сочленение : ЧастьТроллейбуса, MeshObject.IFromFile, IMatrixObject
			{
				public string Filename
				{
					get
					{
						meshDir = троллейбус.модель.dir;
						int num = 0;
						for (int i = 0; i < троллейбус.сочленения.Length; i++)
						{
							if (троллейбус.сочленения[i] == this)
							{
								num = i;
								break;
							}
						}
						return троллейбус.модель.сочленениеFilename[num];
					}
				}

				public Сочленение(ОбычныйТроллейбус троллейбус)
				{
					base.троллейбус = троллейбус;
				}
			}

			public class Хвост : ЧастьТроллейбуса, MeshObject.IFromFile, IMatrixObject
			{
				public string Filename
				{
					get
					{
						meshDir = троллейбус.модель.dir;
						int num = 0;
						for (int i = 0; i < троллейбус.хвосты.Length; i++)
						{
							if (троллейбус.хвосты[i] == this)
							{
								num = i;
								break;
							}
						}
						return троллейбус.модель.хвостFilename[num];
					}
				}

				public Хвост(ОбычныйТроллейбус троллейбус)
				{
					base.троллейбус = троллейбус;
				}
			}

			public class ЧастьТроллейбуса : MeshObject, IОбъектПривязки3D, IVector, IMatrixObject
			{
				public Double3DPoint координаты;

				public DoublePoint направление;

				public ОбычныйТроллейбус троллейбус;

				public int MatricesCount => 1;

				public DoublePoint position => координаты.XZPoint;

				public double direction => направление.x;

				public Double3DPoint Координаты3D => координаты;

				public double НаправлениеY => направление.y;


				public Matrix GetMatrix(int index)
				{
					Matrix matrix = Matrix.RotationZ((float)НаправлениеY) * Matrix.RotationY(0f - (float)direction);
					last_matrix = matrix * Matrix.Translation((float)координаты.x, (float)координаты.y, (float)координаты.z);
					return last_matrix;
				}

                
                public void ОбновитьМаршрутныйУказатель(string маршрут, string наряд)
				{
					if (_meshTextureFilenames == null)
					{
						return;
					}
					for (int i = 0; i < _meshTextureFilenames.Length; i++)
					{
						if (string.IsNullOrEmpty(_meshTextureFilenames[i]))
						{
							continue;
						}
						string text = _meshTextureFilenames[i];
						string text2 = "";
						string text3 = "";
						string text4 = "";
						int num = text.LastIndexOf('.');
						if (num > 0)
						{
							text3 = text.Substring(num);
							text = text.Substring(0, num);
							num = text.LastIndexOf('\\');
							text2 = text.Substring(num);
							text = text.Substring(0, num);
							num = text.LastIndexOf('\\');
							text4 = text.Substring(num);
						}
						bool flag = true;
						string[] array = extraMeshDirs;
						foreach (string text5 in array)
						{
							if (File.Exists(text5 + text4 + text2 + маршрут + "-" + наряд + text3))
							{
								flag = false;
								LoadTexture(i, text4 + text2 + маршрут + "-" + наряд + text3);
								break;
							}
							if (File.Exists(text5 + text4 + text2 + маршрут + text3))
							{
								flag = false;
								LoadTexture(i, text4 + text2 + маршрут + text3);
								break;
							}
						}
                        // ★ Проверка 3: общий переопределитель карты (см. аналог в Трамвай.cs).
                        if (flag)
                        {
                            foreach (string text5 in array)
                            {
                                if (File.Exists(text5 + text4 + text2 + text3))
                                {
                                    flag = false;
                                    LoadTexture(i, text4 + text2 + text3);
                                    break;
                                }
                            }
                        }
                        if (flag)
                        {
                            LoadTexture(i, _meshTextureFilenames[i]);
                        }
                    }
				}
			}

			public Дополнение[] дополнения = new Дополнение[0];

			public Кузов кузов;

			public Сочленение[] сочленения = new Сочленение[0];

			public Хвост[] хвосты = new Хвост[0];

			public override DoublePoint position => кузов.координаты.XZPoint;

			public override Double3DPoint Координаты3D => кузов.координаты;

			public override double direction => кузов.направление.x;

			public override double НаправлениеY => кузов.направление.y;

			public override Положение текущее_положение => положение;


			public ОбычныйТроллейбус(МодельТранспорта модель, Double3DPoint координаты, DoublePoint направление, Управление управление, Парк парк, Route маршрут, Order наряд)
			{
				base.модель = модель;
				основная_папка = модель.dir;
				кузов = new Кузов(this)
				{
					координаты = координаты,
					направление = направление
				};
				base.управление = управление;
				base.маршрут = маршрут;
				base.наряд = наряд;
				base.парк = парк;
				хвосты = new Хвост[(модель.хвостDist1.Length + модель.хвостDist2.Length) / 2];
				сочленения = new Сочленение[хвосты.Length];
				double num = 0.0;
				for (int i = 0; i < хвосты.Length; i++)
				{
					num -= модель.хвостDist1[i] + модель.хвостDist2[i];
					хвосты[i] = new Хвост(this)
					{
						координаты = кузов.координаты + new Double3DPoint(кузов.направление) * num,
						направление = кузов.направление
					};
					сочленения[i] = new Сочленение(this);
				}
				for (int j = 0; j < модель.занятыеПоложения.Length; j++)
				{
					width = Math.Max(width, Math.Abs(модель.занятыеПоложения[j].y));
					length0 = Math.Max(length0, Math.Abs(модель.занятыеПоложения[j].x));
					length1 = Math.Min(length1, модель.занятыеПоложения[j].x);
				}
				length1 = 0.0 - length1;
				if (модель.занятыеПоложенияХвостов.Length != 0)
				{
					length1 = 0.0;
					for (int k = 0; k < модель.занятыеПоложенияХвостов[модель.занятыеПоложенияХвостов.Length - 1].Length; k++)
					{
						length1 = Math.Max(length1, Math.Abs(модель.занятыеПоложенияХвостов[модель.занятыеПоложенияХвостов.Length - 1][k].x));
					}
					length1 -= num;
				}
				дополнения = new Дополнение[модель.дополнения.Length];
				for (int l = 0; l < модель.дополнения.Length; l++)
				{
					дополнения[l] = new Дополнение(Найти_часть(модель.дополнения[l].часть), модель.дополнения[l].filename, модель.дополнения[l].тип);
				}
				_радиусКолёс = модель.радиусКолёс;
				_колёса = new Колесо[2 * модель.колёсныеПары.Length];
				for (int m = 0; m < модель.колёсныеПары.Length; m++)
				{
					_колёса[2 * m] = new Колесо(левое: true, модель.колёсныеПары[m].dir, модель.колёсныеПары[m].filename, _радиусКолёс);
					_колёса[2 * m + 1] = new Колесо(левое: false, модель.колёсныеПары[m].dir, модель.колёсныеПары[m].filename, _радиусКолёс);
				}
                штанги = new Штанга[модель.штанги.Length];
                for (int n = 0; n < штанги.Length; n++)
                {
                    штанги[n] = new Штанга(n == 0, модель.штангиDir, модель.штангиFilename,
                                            модель.штангиПолнаяДлина, модель.штангиУголMin, this);
                }
                if (модель.руль != null)
				{
					руль = new Руль(модель.руль.dir, модель.руль.filename, модель.руль.pos, модель.руль.angle, кузов);
                //   Logger.Log("Trol.Init",
				//	 "model=" + (модель != null ? модель.name : "null") +
				//	 " wheel_in_model=" + (модель != null && модель.руль != null ? "yes" : "no") +
				//	 " field_created=" + (руль != null ? "yes" : "no"));
                }
				if (модель.ах != null)
				{
					ах = new АХ(this, модель.ах.полная_ёмкость, модель.ах.ускорение);
				}
				if (модель.табличка != null)
				{
					табличка_в_парк = new ТабличкаВПарк(this);
				}
				ОбновитьКолёсаШтангиРуль();
				Штанга[] array = штанги;
				foreach (Штанга obj in array)
				{
					obj.направление = obj.базовоеНаправление;
				}
				_количествоДверей = модель.количествоДверей;
				_двери = new Двери[модель.двери.Length];
				for (int num3 = 0; num3 < модель.двери.Length; num3++)
				{
					_двери[num3] = Двери.Построить(модель.двери[num3].модель, Найти_часть(модель.двери[num3].часть), модель.двери[num3].p1, модель.двери[num3].p2, модель.двери[num3].правые);
					_двери[num3].дверьВодителя = модель.двери[num3].дверьВодителя;
					_двери[num3].номер = модель.двери[num3].номер;
				}
				указатель_наряда = new УказательНаряда();
				система_управления = Система_управления.Parse(модель.системаУправления, this);
				if (!модель.hasnt_bbox)
				{
					кузов.bounding_sphere = new Sphere(модель.bsphere.pos, модель.bsphere.radius);
					for (int num4 = 0; num4 < хвосты.Length; num4++)
					{
						хвосты[num4].bounding_sphere = new Sphere(модель.tails_bsphere[num4].pos, модель.tails_bsphere[num4].radius);
					}
				}
				else
				{
					кузов.bounding_sphere = new Sphere(Double3DPoint.Zero, 18.0);
					for (int num5 = 0; num5 < хвосты.Length; num5++)
					{
						хвосты[num5].bounding_sphere = new Sphere(Double3DPoint.Zero, 18.0);
					}
				}
				LoadCameras();
                включены_фары = !управление.ручное;
            }

			public override void CreateMesh(World мир)
			{
				Хвост[] array;
				Сочленение[] array2;
				Колесо[] колёса;
				Штанга[] array3;
				Двери[] двери;
				if (мир.filename != null)
				{
					string[] extraMeshDirs = new string[2]
					{
						CityPackage.CityDir(мир.filename) + "\\" + парк.название + "\\",
						CityPackage.CityDir(мир.filename) + "\\"
					};
					кузов.extraMeshDirs = extraMeshDirs;
					array = хвосты;
					for (int i = 0; i < array.Length; i++)
					{
						array[i].extraMeshDirs = extraMeshDirs;
					}
					array2 = сочленения;
					for (int i = 0; i < array2.Length; i++)
					{
						array2[i].extraMeshDirs = extraMeshDirs;
					}
					колёса = _колёса;
					for (int i = 0; i < колёса.Length; i++)
					{
						колёса[i].extraMeshDirs = extraMeshDirs;
					}
					array3 = штанги;
					for (int i = 0; i < array3.Length; i++)
					{
						array3[i].extraMeshDirs = extraMeshDirs;
					}
					двери = _двери;
					for (int i = 0; i < двери.Length; i++)
					{
						двери[i].ExtraMeshDirs = extraMeshDirs;
					}
					указатель_наряда.extraMeshDirs = extraMeshDirs;
				}
				кузов.CreateMesh();
				кузов.ОбновитьМаршрутныйУказатель(base.маршрут.number, наряд.номер);
				array = хвосты;
				foreach (Хвост obj in array)
				{
					obj.CreateMesh();
					obj.ОбновитьМаршрутныйУказатель(base.маршрут.number, наряд.номер);
				}
				array2 = сочленения;
				for (int i = 0; i < array2.Length; i++)
				{
					array2[i].CreateMesh();
				}
				Дополнение[] array4 = дополнения;
				for (int i = 0; i < array4.Length; i++)
				{
					array4[i].CreateMesh();
				}
				колёса = _колёса;
				for (int i = 0; i < колёса.Length; i++)
				{
					колёса[i].CreateMesh();
				}
				array3 = штанги;
				for (int i = 0; i < array3.Length; i++)
				{
					array3[i].CreateMesh();
				}
				двери = _двери;
				for (int i = 0; i < двери.Length; i++)
				{
					двери[i].CreateMesh();
				}
				указатель_наряда.CreateMesh();
				if (наряд != null)
				{
					указатель_наряда.ОбновитьКартинку(наряд);
				}
				if (руль != null)
				{
					руль.CreateMesh();
				}
				if (табличка_в_парк != null)
				{
					табличка_в_парк.CreateMesh();
				}
			}

			protected override void CheckCondition()
			{
				bool flag = !base.condition;
				кузов.IsNear = flag;
				Хвост[] array = хвосты;
				for (int i = 0; i < array.Length; i++)
				{
					array[i].IsNear = flag;
				}
				if (flag)
				{
					Сочленение[] array2 = сочленения;
					for (int i = 0; i < array2.Length; i++)
					{
						array2[i].IsNear = true;
					}
					Колесо[] колёса = _колёса;
					for (int i = 0; i < колёса.Length; i++)
					{
						колёса[i].IsNear = true;
					}
					Штанга[] array3 = штанги;
					for (int i = 0; i < array3.Length; i++)
					{
						array3[i].IsNear = true;
					}
					if (руль != null)
					{
						руль.IsNear = true;
					}
					Двери[] двери = _двери;
					for (int i = 0; i < двери.Length; i++)
					{
						двери[i].CheckCondition();
					}
					Дополнение[] array4 = дополнения;
					for (int i = 0; i < array4.Length; i++)
					{
						array4[i].IsNear = true;
					}
					if (наряд != null)
					{
						указатель_наряда.IsNear = true;
					}
					if (табличка_в_парк != null)
					{
						табличка_в_парк.IsNear = true;
					}
				}
			}

			public override void Render()
			{
				CheckCondition();

                double dx = position.x - MyDirect3D.Camera_Position.x;
                double dy = position.y - MyDirect3D.Camera_Position.z;
                double dist = Math.Sqrt(dx * dx + dy * dy);

                // Матрицы деталей вычисляются при постановке в очередь отрисовки.
                bool details = GameSettings.ShowDetails(dist);
                bool previousMode = GameSettings.StaticDetails;
                GameSettings.StaticDetails = dist > 500.0;
                try { RenderVehicle(details); }
                finally { GameSettings.StaticDetails = previousMode; }
            }

            private void RenderVehicle(bool details)
            {
                bool flag = false;

				if (MyDirect3D.SphereInFrustum(кузов.bounding_sphere))
				{
					flag = true;

					кузов.Render();
				}
				Хвост[] array = хвосты;
				foreach (Хвост хвост in array)
				{
					if (MyDirect3D.SphereInFrustum(хвост.bounding_sphere))
					{
						flag = true;

						хвост.Render();
					}
				}
                // Штанги следуют той же дальности детализации, что и колёса.
                if (flag && details && штанги != null)
                {
                    for (int i = 0; i < штанги.Length; i++)
                        штанги[i].Render();
                }

                if (!flag || !details)
				{
					return;
				}
				Сочленение[] array2 = сочленения;
				for (int i = 0; i < array2.Length; i++)
				{
					array2[i].Render();
				}
				Колесо[] колёса = _колёса;
				for (int i = 0; i < колёса.Length; i++)
				{
					колёса[i].Render();
				}
				if (руль != null)
				{
					руль.Render();
				}
				Двери[] двери = _двери;
				for (int i = 0; i < двери.Length; i++)
				{
					двери[i].Render();
				}
				foreach (Дополнение дополнение in дополнения)
				{
					if (СветВключен(дополнение.тип)) дополнение.Render();
				}
				if (наряд != null)
				{
					указатель_наряда.matrix = Matrix.Translation((float)модель.нарядPos.x, (float)модель.нарядPos.y, (float)модель.нарядPos.z) * кузов.last_matrix;
					указатель_наряда.Render();
				}
				if (табличка_в_парк != null)
				{
					табличка_в_парк.matrix = Matrix.Translation((float)модель.табличка.pos.x, (float)модель.табличка.pos.y, (float)модель.табличка.pos.z) * кузов.last_matrix;
					табличка_в_парк.Render();
				}
			}

			public override void UpdateBoundigBoxes(World world)
			{
				кузов.bounding_sphere.Update(кузов.координаты, кузов.направление);
				Хвост[] array = хвосты;
				foreach (Хвост хвост in array)
				{
					хвост.bounding_sphere.Update(хвост.координаты, хвост.направление);
				}
			}

			public override Положение[] НайтиВсеПоложения(World мир)
			{
				найденные_положения.Clear();
				Double3DPoint double3DPoint = new Double3DPoint(кузов.направление);
				Double3DPoint double3DPoint2 = Double3DPoint.Rotate(кузов.направление, Math.PI / 2.0);
				int num = модель.занятыеПоложения.Length;
				for (int i = 0; i < модель.занятыеПоложенияХвостов.Length; i++)
				{
					num += модель.занятыеПоложенияХвостов[i].Length;
				}
				Double3DPoint[] array = new Double3DPoint[num];
				int num2 = 0;
				int num3 = 0;
				while (num3 < модель.занятыеПоложения.Length)
				{
					array[num2] = кузов.координаты + double3DPoint * модель.занятыеПоложения[num3].x + double3DPoint2 * модель.занятыеПоложения[num3].y;
					num3++;
					num2++;
				}
				for (int j = 0; j < модель.занятыеПоложенияХвостов.Length; j++)
				{
					double3DPoint = new Double3DPoint(хвосты[j].направление);
					double3DPoint2 = Double3DPoint.Rotate(хвосты[j].направление, Math.PI / 2.0);
					int num4 = 0;
					while (num4 < модель.занятыеПоложенияХвостов[j].Length)
					{
						array[num2] = хвосты[j].координаты + double3DPoint * модель.занятыеПоложенияХвостов[j][num4].x + double3DPoint2 * модель.занятыеПоложенияХвостов[j][num4].y;
						num4++;
						num2++;
					}
				}
				Положение[] array2 = мир.Найти_все_положения(array);
				for (int k = 0; k < array2.Length; k++)
				{
					array2[k].comment = this;
				}
				найденные_положения.AddRange(array2);
				return найденные_положения.ToArray();
			}

			public ЧастьТроллейбуса Найти_часть(int index)
			{
				if (index > 0)
				{
					return хвосты[index - 1];
				}
				if (index < 0)
				{
					return сочленения[-index - 1];
				}
				return кузов;
			}

			public override void Обновить(World мир, Игрок[] игроки_в_игре)
			{
                // ★ Frustum cull: если троллейбус стоит и вне кадра — пропускаем
                //   тяжёлое обновление рельсов/тележек/дверей.
                if (!управление.автоматическое && Math.Abs(скорость) < 0.01
                    && MyDirect3D.device != null
                    && кузов.bounding_sphere != null
                    && !MyDirect3D.SphereInFrustum(кузов.bounding_sphere))
                {
                    bool playerAttached = false;
                    for (int ci = 0; ci < игроки_в_игре.Length; ci++)
                    {
                        if (игроки_в_игре[ci].объектПривязки == this)
                        {
                            playerAttached = true;
                            break;
                        }
                    }

                    if (!playerAttached)
                    {
                        // Только минимум — время поворотников, чтобы не «залипал» мигающий сигнал.
                        времяПоворотников += World.прошлоВремени;
                        return;
                    }
                }
                ArrayList arrayList = new ArrayList();
				double num = direction;
				поворотРуля = Math.Min(Math.Max(поворотРуля, -Math.PI / 4.0), Math.PI / 4.0); //руль
				if (игроки_в_игре != null)
				{
					for (int i = 0; i < игроки_в_игре.Length; i++)
					{
						if (игроки_в_игре[i].объектПривязки == this)
						{
							arrayList.Add(игроки_в_игре[i]);
						}
					}
				}
				if (arrayList.Count > 0)
				{
					IОбъектПривязки3D[] array = new IОбъектПривязки3D[arrayList.Count];
					int num2 = 0;
					int j;
					foreach (Игрок item in arrayList)
					{
						double[] array2 = new double[хвосты.Length];
						for (j = 0; j < хвосты.Length; j++)
						{
							array2[j] = (item.cameraPosition.XZPoint - хвосты[j].координаты.XZPoint).Modulus;
						}
						double[] array3 = new double[сочленения.Length];
						for (j = 0; j < сочленения.Length; j++)
						{
							_ = item.cameraPosition.XZPoint - сочленения[j].координаты.XZPoint;
							array3[j] = (item.cameraPosition.XZPoint - сочленения[j].координаты.XZPoint).Modulus;
						}
						bool flag = false;
						for (j = 0; j < сочленения.Length; j++)
						{
							if (array3[j] < 1.3)
							{
								array[num2] = сочленения[j];
								flag = true;
								break;
							}
						}
						if (!flag)
						{
							array[num2] = кузов;
							double num3 = (item.cameraPosition.XZPoint - кузов.координаты.XZPoint).Modulus;
							for (j = 0; j < хвосты.Length; j++)
							{
								if (!(array2[j] >= num3))
								{
									num3 = array2[j];
									array[num2] = хвосты[j];
								}
							}
						}
						num2++;
					}
					Double3DPoint[] array4 = new Double3DPoint[arrayList.Count];
					Double3DPoint[] array5 = new Double3DPoint[arrayList.Count];
					Double3DPoint[] array6 = new Double3DPoint[arrayList.Count];
					DoublePoint[] array7 = new DoublePoint[arrayList.Count];
					DoublePoint[] array8 = new DoublePoint[arrayList.Count];
					j = 0;
					foreach (Игрок item2 in arrayList)
					{
						array4[j] = item2.cameraPosition - array[j].Координаты3D;
						array4[j].XZPoint = array4[j].XZPoint.Multyply(new DoublePoint(0.0 - array[j].direction));
						array4[j].XYPoint = array4[j].XYPoint.Multyply(new DoublePoint(0.0 - array[j].НаправлениеY));
						array5[j] = (item2.поворачиватьКамеру ? item2.cameraPosition : array[j].Координаты3D);
						array7[j] = new DoublePoint(array[j].direction, array[j].НаправлениеY);
						j++;
					}
					Передвинуть(скорость * World.прошлоВремени, мир);
					j = 0;
					foreach (Игрок item3 in arrayList)
					{
						array4[j].XYPoint = array4[j].XYPoint.Multyply(new DoublePoint(array[j].НаправлениеY));
						array4[j].XZPoint = array4[j].XZPoint.Multyply(new DoublePoint(array[j].direction));
						array4[j].Add(array[j].Координаты3D);
						array6[j] = (item3.поворачиватьКамеру ? array4[j] : array[j].Координаты3D);
						array8[j] = new DoublePoint(array[j].direction, array[j].НаправлениеY);
						item3.cameraPosition.Add(array6[j] - array5[j]);
						if (item3.поворачиватьКамеру)
						{
							item3.cameraRotation.Add(array8[j] - array7[j]);
						}
						j++;
					}
				}
				else
				{
					Передвинуть(скорость * World.прошлоВремени, мир);
				}
                
                времяПоворотников += World.прошлоВремени;
				while (времяПоворотников > времяПоворотниковMax)
				{
					времяПоворотников -= времяПоворотниковMax;
				}
				if (base.указатель_поворота != _бывшийУказательПоворота || base.аварийная_сигнализация != _былаАварийнаяСигнализация)
				{
					времяПоворотников = 0.0;
				}
				_бывшийУказательПоворота = base.указатель_поворота;
				_былаАварийнаяСигнализация = base.аварийная_сигнализация;
				_soundУскоряется = система_управления.ход_или_тормоз > 0 && !base.обесточен;
				_soundЗамедляется = система_управления.ход_или_тормоз < 0 && !base.обесточен;
				if (ах != null)
				{
					ах.Simulation();
				}
				if (Math.Abs(скорость) < 1E-06)
				{
					скорость = 0.0;
				}
				double num6 = скорость;
				скорость += ускорение * World.прошлоВремени;
                if (управление.автоматическое && скорость > _wireLimit)
                {
                    // На спуске компенсируем разгон, при смене ограничения тормозим плавно.
                    скорость = Math.Min(скорость, Math.Max(_wireLimit, num6 - 1.6 * World.прошлоВремени));
                    скорость = Math.Min(скорость, 57.0 / 3.6);
                }
				if (ускорение * скорость < 0.0 && скорость * num6 < 0.0)
				{
					скорость = 0.0;
				}
				ОбновитьПоложение(мир);
				Двери[] двери = _двери;
				for (int k = 0; k < двери.Length; k++)
				{
					двери[k].Обновить();
				}
				ОбновитьКолёсаШтангиРуль();
                
                Штанга[] array9 = штанги;
                foreach (Штанга штанга in array9)
                {
                    if (!штанга.поднимается) штанга.направление += direction - num;

                    try {
                        bool подТоком = система_управления.ход_или_тормоз > 0;
                        штанга.Обновить(подТоком);
                    }
                    catch (Exception ex)
                    {
                        Logger.Log("Троллейбус.Штанга.Обновить", ex.Message);
                        штанга.Провод = null;
                        штанга.поднимается = false;
                    }
                }
                base.скорость_abs -= 0.1 * World.прошлоВремени;
				ОбновитьРейс();
				UpdateBoundigBoxes(мир);
                ПроверитьСтояние(мир);
            }

			public override void SetPosition(Road road, double distance, double shift, Double3DPoint pos, DoublePoint rot, World world)
			{
				if (road != null)
				{
					Double3DPoint double3DPoint = default(Double3DPoint);
					double3DPoint.XZPoint = road.НайтиКоординаты(distance, shift);
					double3DPoint.y = road.НайтиВысоту(distance);
					pos = double3DPoint;
					double3DPoint = default(Double3DPoint);
					double3DPoint.XZPoint = road.НайтиКоординаты(distance + модель.колёсныеПары[0].pos.x, shift);
					double3DPoint.y = road.НайтиВысоту(distance + модель.колёсныеПары[0].pos.x);
					rot = (double3DPoint - pos).Angle;
				}
				// При расчёте сочленений переменная road может перейти на предыдущий сплайн.
				// Для повторной привязки передних колёс нужен исходный участок головной секции.
				Road headRoad = road;
                кузов.координаты = pos;
				кузов.направление = rot;
				for (int i = 0; i < хвосты.Length; i++)
				{
					distance -= модель.хвостDist1[i] + модель.хвостDist2[i];
					while (distance < 0.0 && road.предыдущиеДороги.Length != 0)
					{
						road = road.предыдущиеДороги[Cheats._random.Next(0, road.предыдущиеДороги.Length)];
						distance += road.Длина;
					}
					Double3DPoint double3DPoint = default(Double3DPoint);
					double3DPoint.XZPoint = road.НайтиКоординаты(distance + модель.хвостDist2[i], shift);
					double3DPoint.y = road.НайтиВысоту(distance + модель.хвостDist2[i]);
					Double3DPoint double3DPoint2 = double3DPoint;
					double3DPoint = default(Double3DPoint);
					double3DPoint.XZPoint = road.НайтиКоординаты(distance, shift);
					double3DPoint.y = road.НайтиВысоту(distance);
					Double3DPoint double3DPoint3 = double3DPoint;
					pos = ((i == 0) ? кузов.координаты : хвосты[i - 1].координаты) + new Double3DPoint((i == 0) ? кузов.направление : хвосты[i - 1].направление) * (0.0 - модель.хвостDist1[i]);
					хвосты[i].координаты = pos + new Double3DPoint((double3DPoint2 - double3DPoint3).Angle) * (0.0 - модель.хвостDist2[i]);
					хвосты[i].направление = (pos - хвосты[i].координаты).Angle;
				}
				ОбновитьКолёсаШтангиРуль();
				// При повторном размещении нельзя ждать 10 кадров до перепривязки.
                _framesSinceRelocate = 30;
                _wireFork = _wireExit = null;
                // После перестановки прежнее положение головок относится к другой КС.
                if (управление.автоматическое && штанги != null)
                    foreach (var pole in штанги)
                    {
                        pole.Провод = null;
                        pole.направление = pole.базовоеНаправление;

                    }
                _следующаяДорога = headRoad;
                if (положение.Дорога != null) положение.Дорога.objects.Remove(this);
                положение = default(Положение);
                ОбновитьПоложение(world);
			}

			private void ОбновитьКолёсаШтангиРуль()
			{
                Double3DPoint double3DPoint = new Double3DPoint(кузов.направление);
				double3DPoint.AngleY += Math.PI / 2.0;
				for (int i = 0; i < модель.колёсныеПары.Length; i++)
				{
					ЧастьТроллейбуса частьТроллейбуса = Найти_часть(модель.колёсныеПары[i].часть);
					double3DPoint.CopyFromAngle(частьТроллейбуса.направление);
					double3DPoint.AngleY += Math.PI / 2.0;
					double3DPoint.Multyply(_радиусКолёс);
					Double3DPoint double3DPoint2 = new Double3DPoint(частьТроллейбуса.направление).Multyply(модель.колёсныеПары[i].pos.x);
					_колёса[2 * i].координаты = частьТроллейбуса.координаты + double3DPoint2 + Double3DPoint.Rotate(частьТроллейбуса.направление, -Math.PI / 2.0).Multyply(модель.колёсныеПары[i].pos.y) + double3DPoint;
					_колёса[2 * i].базовоеНаправление = частьТроллейбуса.направление;
					_колёса[2 * i + 1].координаты = частьТроллейбуса.координаты + double3DPoint2 + Double3DPoint.Rotate(частьТроллейбуса.направление, Math.PI / 2.0).Multyply(модель.колёсныеПары[i].pos.y) + double3DPoint;
					_колёса[2 * i + 1].базовоеНаправление = частьТроллейбуса.направление;
				}
				_колёса[0].поворот = 0.0 - поворотРуля;
				_колёса[1].поворот = 0.0 - поворотРуля;
				if (руль != null)
				{
					руль.поворот = поворотРуля;
				}
				if (штанги.Length > 1)
				{
					Double3DPoint координаты = кузов.координаты;
					DoublePoint направление = кузов.направление;
					if (хвосты.Length != 0)
					{
						координаты = хвосты[хвосты.Length - 1].координаты;
						направление = хвосты[хвосты.Length - 1].направление;
					}
					double3DPoint = new Double3DPoint(направление);
					double3DPoint.AngleY += Math.PI / 2.0;
					штанги[0].основание = координаты + new Double3DPoint(направление).Multyply(модель.штанги[0].pos.x) + Double3DPoint.Rotate(направление, -Math.PI / 2.0).Multyply(модель.штанги[0].pos.z) + double3DPoint.Multyply(модель.штанги[0].pos.y);
					штанги[1].основание = Double3DPoint.Multiply(модель.штанги[1].pos, координаты, направление);
					штанги[0].базовоеНаправление = направление.x + Math.PI;
					штанги[0].направлениеY = 0.0 - направление.y;
					штанги[1].базовоеНаправление = направление.x + Math.PI;
					штанги[1].направлениеY = 0.0 - направление.y;
				}
			}

			protected override void ОбновитьМаршрутныеУказатели()
			{
				кузов.ОбновитьМаршрутныйУказатель(base.маршрут.number, (наряд == null) ? "" : наряд.номер);
				Хвост[] array = хвосты;
				for (int i = 0; i < array.Length; i++)
				{
					array[i].ОбновитьМаршрутныйУказатель(base.маршрут.number, (наряд == null) ? "" : наряд.номер);
				}
			}

            private int _framesSinceRelocate = 30;   // поле класса
            private int _lastRouteRecovery = 0;

            public void ОбновитьПоложение(World мир)
            {
                Double3DPoint pos = (_колёса[0].координаты + _колёса[1].координаты) / 2.0;
                if (ЕстьNaN(pos)) return;
                DoublePoint posXZ = pos.XZPoint;

                // 1) Своя дорога — держимся, пока внутри.
                if (положение.Дорога != null && !(положение.Дорога is Рельс))
                {
                    Положение p = мир.Найти_положение(pos, положение.Дорога);
                    if (p.Дорога != null && !(p.Дорога is Рельс))
                    {
                        положение = p;
                        _framesSinceRelocate = 0;
                        return;
                    }
                }

                // 2) Следующая по маршруту.
                if (_следующаяДорога != null && !(_следующаяДорога is Рельс))
                {
                    Положение p = мир.Найти_положение(pos, _следующаяДорога);
                    if (p.Дорога != null && !(p.Дорога is Рельс))
                    {
                        if (положение.Дорога != null) положение.Дорога.objects.Remove(this);
                        положение = p;
                        положение.Дорога.objects.Add(this);
                        _следующаяДорога = null;
                        _framesSinceRelocate = 0;
                        return;
                    }
                }

                // 3) Полный скан. ★ Приоритет — дороге ИЗ МАРШРУТА, ближайшей
                //    впереди по рейс_index. Иначе ПС садится на совпадающий
                //    «двойник» (обратное направление / разметка) и dStop скачет.
                _framesSinceRelocate++;
                if (_framesSinceRelocate < 10) return;
                _framesSinceRelocate = 0;

                if (положение.Дорога != null) положение.Дорога.objects.Remove(this);

                int n = (рейс != null && рейс.pathes != null) ? рейс.pathes.Length : 0;
                Положение best = default(Положение);
                double bestScore = double.MaxValue;
                double myAngle = direction;

                foreach (Road r in мир.Дороги)
                {
                    if (r == null || r is Рельс) continue;
                    Положение p = мир.Найти_положение(pos, r);
                    if (p.Дорога == null) continue;
                    double roadAngle = r.НайтиНаправление(p.расстояние);
                    if (Math.Abs(НормУгл(roadAngle - myAngle)) > Math.PI * 0.5) continue;

                    int idx = -1;
                    for (int i = 0; i < n; i++) if (рейс.pathes[i] == r) { idx = i; break; }

                    double penalty;
                    if (idx < 0) penalty = 1000.0;                 // не наш маршрут — почти запрет
                    else
                    {
                        int d = idx - рейс_index;
                        if (d < 0) d += n;
                        penalty = d * 2.0;                          // впереди по маршруту — дешевле
                    }
                    double score = penalty + Math.Abs(p.отклонение);
                    if (score < bestScore) { bestScore = score; best = p; }
                }

                if (best.Дорога == null)
                {
                    Положение p = мир.Найти_ближайшее_положение(posXZ, мир.Дороги);
                    if (p.Дорога != null && !(p.Дорога is Рельс)) best = p;
                }
                if (best.Дорога != null)
                {
                    положение = best;
                    положение.Дорога.objects.Add(this);
                }
            }

            /// <summary>
            /// Аварийный сброс ПС в текущую позицию. Используется, когда
            /// внутренняя геометрия дала NaN и её уже не спасти вычислениями.
            /// </summary>
            private void СбросПозицииВТекущую(World мир)
{
    try
    {
        // 1) Пробуем восстановить по текущему положению на дороге.
        Road road = положение.Дорога;
        double dist = положение.расстояние;

        if (road != null
            && !double.IsNaN(dist) && !double.IsInfinity(dist)
            && dist >= 0.0 && dist <= road.Длина)
        {
            SetPosition(road, dist, 0.0, Double3DPoint.Zero, DoublePoint.Zero, мир);
            return;
        }

        // 2) Положение.Дорога невалидно — ищем ближайшую дорогу
        //    к текущим координатам кузова.
        DoublePoint pos = кузов.координаты.XZPoint;
        if (!double.IsNaN(pos.x) && !double.IsNaN(pos.y)
            && !double.IsInfinity(pos.x) && !double.IsInfinity(pos.y))
        {
            Положение p = мир.Найти_ближайшее_положение(pos);
            if (p.Дорога != null)
            {
                SetPosition(p.Дорога, p.расстояние, 0.0,
                            Double3DPoint.Zero, DoublePoint.Zero, мир);
                положение = p;
                return;
            }
        }

        // 3) Совсем крайний случай — на первую дорогу мира.
        if (мир.Дороги.Length > 0)
        {
            Road r0 = мир.Дороги[0];
            SetPosition(r0, 5.0, 0.0, Double3DPoint.Zero, DoublePoint.Zero, мир);
            положение = new Положение(r0, 5.0);
        }
    }
    catch (Exception ex)
    {
        Logger.Log("Trol.СбросПозиции", "reset fail: " + ex.Message);
    }
}
            public override void Передвинуть(double расстояние, World мир)
            {
                if (double.IsNaN(расстояние) || double.IsInfinity(расстояние))
                    расстояние = 0.0;

                // ─── Валидация входа ───
                if (_колёса == null || _колёса.Length < 4)
                {
                    Logger.Log("Троллейбус.Передвинуть", "колёс меньше 4 — reset");
                    СбросПозицииВТекущую(мир);
                    return;
                }

                if (ЕстьNaN(кузов.координаты))
                {
                    Logger.Log("Троллейбус.Передвинуть", "NaN кузова — reset");
                    СбросПозицииВТекущую(мир);
                    return;
                }

                // ★ Проверяем ВСЕ колёса, а не только 0/1. Ранее проблемные 2/3
                //   спокойно пропускались, что давало NaN дальше по цепочке.
                for (int wi = 0; wi < _колёса.Length; wi++)
                {
                    if (_колёса[wi] == null || ЕстьNaN(_колёса[wi].координаты))
                    {
                        Logger.Log("Троллейбус.Передвинуть",
                            "NaN в колесе " + wi + " — reset");
                        СбросПозицииВТекущую(мир);
                        return;
                    }
                }
				
				//гдкто был руль

                Double3DPoint point = default(Double3DPoint);
                Double3DPoint[] array = new Double3DPoint[1 + хвосты.Length];
                Double3DPoint[] array2 = new Double3DPoint[1 + хвосты.Length];
                double[] array3 = new double[1 + хвосты.Length];

                _колёса[2].координаты.CopyTo(ref array[0]);
                array[0].Add(_колёса[3].координаты);
                array[0].Divide(2.0);

                _колёса[0].координаты.CopyTo(ref array2[0]);
                array2[0].Add(_колёса[1].координаты);
                array2[0].Divide(2.0);

                Double3DPoint point2 = default(Double3DPoint);
                Double3DPoint point3 = default(Double3DPoint);
                array2[0].CopyTo(ref point2);
                point2.Subtract(array[0]);
                array3[0] = point2.Modulus;

                for (int i = 1; i < array.Length; i++)
                {
                    _колёса[2 * i + 2].координаты.CopyTo(ref array[i]);
                    array[i].Add(_колёса[2 * i + 3].координаты);
                    array[i].Divide(2.0);
                    array[i - 1].CopyTo(ref array2[i]);

                    if (ЕстьNaN(point2))
                    {
                        Logger.Log("Троллейбус.Передвинуть", "NaN point2 (i=" + i + ")");
                        СбросПозицииВТекущую(мир);
                        return;
                    }

                    point3.CopyFromAngle(point2.Angle.x, point2.Angle.y);
                    point3.Multyply(0.0 - модель.хвостDist1[i - 1]);
                    array2[i].Add(point3);
                    array2[i].CopyTo(ref point2);
                    point2.Subtract(array[i]);
                    array3[i] = point2.Modulus;
                }

                double[] array4 = new double[_колёса.Length / 2];
                for (int j = 0; j < _колёса.Length; j++)
                {
                    DoublePoint направление = _колёса[j].Направление;
                    point.CopyFromAngle(направление);
                    point.Multyply(расстояние);
                    _колёса[j].координаты.Add(point);
                    _колёса[j].пройденноеРасстояние += расстояние;
                    _колёса[j].координаты.CopyTo(ref point);
                    point.y -= _колёса[j].радиус;

                    if (_колёса[j].текущееПоложение.Дорога != null)
                    {
                        _колёса[j].текущееПоложение =
                            мир.Найти_положение(point, _колёса[j].текущееПоложение.Дорога);
                    }
                    if (_колёса[j].текущееПоложение.Дорога == null)
                    {
                        Положение[] array5 = мир.Найти_все_положения(point);
                        if (array5.Length != 0)
                        {
                            int bestI = -1;
                            double bestD = double.MaxValue;
                            for (int pi = 0; pi < array5.Length; pi++)
                            {
                                if (array5[pi].Дорога == null) continue;
                                if (array5[pi].Дорога is Рельс) continue;      // ★ автобус не ездит по рельсам
                                double dd = Math.Abs(array5[pi].отклонение);
                                if (dd < bestD) { bestD = dd; bestI = pi; }
                            }
                            if (bestI >= 0) _колёса[j].текущееПоложение = array5[bestI];
                        }
                    }

                    if (_колёса[j].текущееПоложение.Дорога != null)
                    {
                        array4[j / 2] = Math.Max(array4[j / 2],
                            _колёса[j].координаты.y - _колёса[j].текущееПоложение.высота);

                        double num = _колёса[j].текущееПоложение.Дорога
                            .НайтиНаправлениеY(_колёса[j].текущееПоложение.расстояние);
                        if (num != 0.0)
                        {
                            скорость -= Math.Sin(num)
                                * Math.Cos(_колёса[j].текущееПоложение.Дорога
                                    .НайтиНаправление(_колёса[j].текущееПоложение.расстояние)
                                    - (_колёса[j].базовоеНаправление.x + _колёса[j].поворот))
                                * 2.2 * World.прошлоВремени;
                        }
                    }
                    else
                    {
                        double h0 = мир.GetHeight(_колёса[j].координаты.XZPoint);
                        if (double.IsNaN(h0) || double.IsInfinity(h0)) h0 = 0.0;
                        array4[j / 2] = Math.Max(array4[j / 2], _колёса[j].радиус + h0);
                    }

                    _колёса[j].координаты.y = array4[j / 2];

                    double h = мир.GetHeight(_колёса[j].координаты.XZPoint);
                    if (double.IsNaN(h) || double.IsInfinity(h)) h = 0.0;
                    array4[j / 2] = Math.Max(array4[j / 2], _колёса[j].радиус + h);
                }

                // Если задняя ось сорвалась с края настила, ищем опору к середине дороги.
                for (int j = 4; j < _колёса.Length; j += 2)
                {
                    double previousY = (_колёса[j - 2].координаты.y + _колёса[j - 1].координаты.y) * 0.5;
                    if (Math.Min(_колёса[j].координаты.y, _колёса[j + 1].координаты.y) >= previousY - 1.5) continue;
                    var support = _колёса[j - 2].текущееПоложение;
                    if (support.Дорога == null) support = _колёса[j - 1].текущееПоложение;
                    if (support.Дорога == null) continue;
                    double bearing = support.Дорога.НайтиНаправление(support.расстояние);
                    for (int n = 0; n <= 24; n++)
                    {
                        double shift = (n % 2 == 0 ? 1 : -1) * ((n + 1) / 2) * 0.25;
                        var left = _колёса[j].координаты;
                        var right = _колёса[j + 1].координаты;
                        left.x -= shift * Math.Sin(bearing);
                        right.x -= shift * Math.Sin(bearing);
                        left.z += shift * Math.Cos(bearing);
                        right.z += shift * Math.Cos(bearing);
                        left.y = right.y = previousY - _колёса[j].радиус;
                        Road deck = support.Дорога;
                        var a = мир.Найти_положение(left, deck);
                        if (a.Дорога == null && deck.предыдущиеДороги != null)
                            foreach (Road prev in deck.предыдущиеДороги)
                            {
                                if (prev == null || prev is Рельс) continue;
                                a = мир.Найти_положение(left, prev);
                                if (a.Дорога != null) break;
                            }
                        if (a.Дорога == null) continue;
                        var b = мир.Найти_положение(right, a.Дорога);

                        if (a.Дорога == null || b.Дорога == null || Math.Abs(a.высота) > 1.4 || Math.Abs(b.высота) > 1.4) continue;
                        left.y = right.y = previousY - (a.высота + b.высота) * 0.5;
                        _колёса[j].координаты = left;
                        _колёса[j + 1].координаты = right;
                        _колёса[j].текущееПоложение = a;
                        _колёса[j + 1].текущееПоложение = b;
                        break;
                    }
                }
                ЛогСъезда(мир, "wheel");

                Double3DPoint[] array6 = new Double3DPoint[1 + хвосты.Length];
                Double3DPoint[] array7 = new Double3DPoint[1 + хвосты.Length];
                array6[0] = (_колёса[2].координаты + _колёса[3].координаты) / 2.0;
                array7[0] = (_колёса[0].координаты + _колёса[1].координаты) / 2.0;

                DoublePoint point4 = default(DoublePoint);
                Double3DPoint point5 = default(Double3DPoint);
                Double3DPoint double3DPoint = default(Double3DPoint);

                for (int k = 0; k < array.Length; k++)
                {
                    if (k > 0)
                    {
                        _колёса[2 * k + 2].координаты.CopyTo(ref array6[k]);
                        array6[k].Add(_колёса[2 * k + 3].координаты);
                        array6[k].Divide(2.0);
                        array6[k - 1].CopyTo(ref array7[k]);
                        double3DPoint.CopyFromAngle(point4);
                        double3DPoint.Multyply(0.0 - модель.хвостDist1[k - 1]);
                        array7[k].Add(double3DPoint);
                    }

                    array7[k].CopyTo(ref point5);
                    point5.Subtract(array6[k]);

                    // ★ Проверяем point5 ДО обращения к .Angle, иначе DoublePoint
                    //   кинет исключение на NaN.
                    if (ЕстьNaN(point5))
                    {
                        Logger.Log("Троллейбус.Передвинуть",
                            "NaN point5 (k=" + k + ") — reset");
                        СбросПозицииВТекущую(мир);
                        return;
                    }

                    if (Math.Abs(point5.Modulus - array3[k]) > 0.001)
                    {
                        Double3DPoint double3DPoint2 = array7[k] - array2[k];
                        double modulus = double3DPoint2.Modulus;

                        if (double.IsNaN(modulus) || modulus < 0.001)
                        {
                            Logger.Log("Троллейбус.Передвинуть",
                                "NaN/0 modulus (k=" + k + ") — reset");
                            СбросПозицииВТекущую(мир);
                            return;
                        }

                        Double3DPoint double3DPoint3 = array6[k] - array2[k];
                        DoublePoint angle = double3DPoint3.Angle;
                        Double3DPoint double3DPoint4 = new Double3DPoint(double3DPoint2.Angle - angle);
                        double x = double3DPoint4.x;
                        double3DPoint4.x = 0.0;
                        double angle2 = new DoublePoint(x, double3DPoint4.Modulus).Angle;

                        // ★ КЛЮЧЕВОЙ ФИКС: sqrt из отрицательного = NaN.
                        //   Обрезаем подкоренное выражение в 0.
                        double под = array3[k] * array3[k]
                                   - modulus * modulus
                                     * Math.Sin(angle2) * Math.Sin(angle2);
                        if (под < 0.0) под = 0.0;

                        double num2 = modulus * Math.Cos(angle2) + Math.Sqrt(под);

                        if (double.IsNaN(num2) || double.IsInfinity(num2))
                        {
                            Logger.Log("Троллейбус.Передвинуть",
                                "NaN num2 (k=" + k + ") — reset");
                            СбросПозицииВТекущую(мир);
                            return;
                        }

                        double modulus2 = double3DPoint3.Modulus;
                        array2[k].CopyTo(ref array6[k]);
                        array6[k].Add(new Double3DPoint(angle).Multyply(num2));

                        _колёса[2 * k + 2].пройденноеРасстояние += modulus2 - num2;
                        _колёса[2 * k + 3].пройденноеРасстояние += modulus2 - num2;

                        array7[k].CopyTo(ref point5);
                        point5.Subtract(array6[k]);
                    }

                    if (ЕстьNaN(point5))
                    {
                        Logger.Log("Троллейбус.Передвинуть",
                            "NaN point5 после коррекции (k=" + k + ") — reset");
                        СбросПозицииВТекущую(мир);
                        return;
                    }

                    point5.Angle.CopyTo(ref point4);
                    double3DPoint.CopyFromAngle(point4);

                    if (k == 0)
                    {
                        кузов.координаты = array6[k]
                            + new Double3DPoint(point4).Multyply(0.0 - модель.колёсныеПары[k + 1].pos.x);
                        кузов.направление = point4;
                        Double3DPoint double3DPoint5 = double3DPoint;
                        double3DPoint5.AngleY += Math.PI / 2.0;
                        кузов.координаты.Subtract(double3DPoint5.Multyply(_радиусКолёс));

                        if (ЕстьNaN(кузов.координаты))
                        {
                            Logger.Log("Троллейбус.Передвинуть", "NaN кузова после k=0 — reset");
                            СбросПозицииВТекущую(мир);
                            return;
                        }
                        continue;
                    }

                    array6[k] = array7[k]
                        + new Double3DPoint(point4).Multyply(0.0 - модель.хвостDist2[k - 1]);
                    хвосты[k - 1].координаты = array6[k]
                        + new Double3DPoint(point4).Multyply(0.0 - модель.колёсныеПары[k + 1].pos.x);
                    хвосты[k - 1].направление = point4;

                    double3DPoint.CopyFromAngle(хвосты[k - 1].направление);
                    double3DPoint.AngleY += Math.PI / 2.0;
                    хвосты[k - 1].координаты.Subtract(double3DPoint.Multyply(_радиусКолёс));

                    сочленения[k - 1].координаты = array7[k];

                    Double3DPoint dfx = array7[k - 1] - array7[k];
                    if (ЕстьNaN(dfx))
                    {
                        Logger.Log("Троллейбус.Передвинуть",
                            "NaN сочленения (k=" + k + ") — reset");
                        СбросПозицииВТекущую(мир);
                        return;
                    }
                    DoublePoint angle3 = dfx.Angle;
                    DoublePoint doublePoint = point4;
                    сочленения[k - 1].направление.x = (angle3.x + doublePoint.x) / 2.0;
                    сочленения[k - 1].направление.y = (angle3.y + doublePoint.y) / 2.0;
                    if (Math.Abs(angle3.x - doublePoint.x) >= Math.PI)
                        сочленения[k - 1].направление.x += Math.PI;
                    if (Math.Abs(angle3.y - doublePoint.y) >= Math.PI)
                        сочленения[k - 1].направление.y += Math.PI;

                    double3DPoint.CopyFromAngle(сочленения[k - 1].направление);
                    double3DPoint.AngleY += Math.PI / 2.0;
                    сочленения[k - 1].координаты.Subtract(double3DPoint.Multyply(_радиусКолёс));
                }
            }
        }

		public class Штанга : MeshObject, MeshObject.IFromFile, IMatrixObject, IVector
		{
			private string _file = "";
            public Троллейбус владелец;

            private Контактный_провод _fпровод;
            // ★ Сколько кадров подряд провод не находится. Используется, чтобы
            //   не ронять штангу из-за единичного «мигания» на пересечении КС.

            public double базовоеНаправление;

			public double длина = 6.066;

			public double направление;

			public double направлениеY;

			public Double3DPoint _основание;

			public DoublePoint _основаниеXZ;

			public bool поднимается;

			public double полнаяДлина = 6.46;

			public bool правая;

			public double скоростьПодъёма;

			public double угол;

			public double уголMax = 0.3;

			public double уголMin = -0.351;

			public double уголNormal;

			public string Filename => _file;

			public int MatricesCount => 1;

			public Double3DPoint основание
			{
				get
				{
					return _основание;
				}
				set
				{
					value.CopyTo(ref _основание);
					value.XZPoint.CopyTo(ref _основаниеXZ);
				}
			}

			public DoublePoint position => new DoublePoint(направление).Multyply(длина).Add(ref _основаниеXZ);

			public double direction => направление;

			public bool Опущена
			{
				get
				{
					if (угол == уголMin)
					{
						return направление == базовоеНаправление;
					}
					return false;
				}
			}

			public bool Поднята
			{
				get
				{
					if (Провод != null)
					{
						return угол == уголNormal;
					}
					return false;
				}
			}

			public Контактный_провод Провод
			{
				get
				{
					return _fпровод;
				}
				set
				{
					if (_fпровод != null)
					{
						_fпровод.objects.Remove(this);
					}
					_fпровод = value;
					value?.objects.Add(this);
				}
			}

			public double ПройденноеРасстояниеПоПроводу
			{
				get
				{
					if (Провод != null)
					{
						DoublePoint left = position;
						return DoublePoint.Distance(ref left, ref Провод.начало);
					}
					return 0.0;
				}
			}

            public Штанга(bool правая, string dir, string filename, double полнаяДлина, double уголMin,
              Троллейбус owner = null)
            {
                this.правая = правая;
                meshDir = dir;
                _file = filename;
                this.полнаяДлина = полнаяДлина;
                this.уголMin = уголMin;
                угол = уголMin;
                владелец = owner;
            }

            public Matrix GetMatrix(int index)
			{
                
                return Matrix.RotationZ((float)(GameSettings.StaticDetails ? уголMin : угол)) * Matrix.RotationY(GameSettings.StaticDetails ? 0f : (float)(базовоеНаправление - направление)) * Matrix.RotationZ((float)направлениеY) * Matrix.RotationY(0f - (float)базовоеНаправление) * Matrix.Translation((float)основание.x, (float)основание.y, (float)основание.z);
			}

			public void НайтиПровод(Контактный_провод[] контактныеПровода)
            {
                var wire = НайтиКонтакт(контактныеПровода, _основаниеXZ, базовоеНаправление, position);
                if (wire != null) Провод = wire;
            }

            // Поиск вызывается и для пробных положений при возврате на дорогу.
            // Используем переданные основание и головку штанги. Присваивание свойства Провод
            // меняет список объектов КС, поэтому здесь только возвращаем найденный провод.
            internal Контактный_провод НайтиКонтакт(Контактный_провод[] контактныеПровода, DoublePoint _основаниеXZ, double baseAngle, DoublePoint head)
            {
                Контактный_провод found = null;
				double num = 1000.0;
				DoublePoint основаниеXZ = _основаниеXZ;
				foreach (Контактный_провод контактный_провод in контактныеПровода)
				{
                    // ★ Обесточенный провод физически есть — по нему надо ехать.
                    //   Питание — отдельное состояние, оно проверяется в штанги_обесточены.
                    if (контактный_провод.правый != правая)
                    {
                        continue;
                    }
                    основаниеXZ = _основаниеXZ - контактный_провод.начало;
					основаниеXZ.Angle -= контактный_провод.направление;
                    // ★ Уже ищем — штанга не должна цеплять провод через 2 полосы.
                    //   1.0 длины штанги — это ~6 м, реально разумный радиус.
                    double searchRadius = владелец is ОбычныйТроллейбус bot && bot.управление.автоматическое
                        ? длина : длина * 1.5;
                    if (!(Math.Abs(основаниеXZ.y) <= searchRadius))
                    {
                        continue;
                    }
                    double inner = searchRadius * searchRadius - основаниеXZ.y * основаниеXZ.y;
                    if (inner < 0.0) inner = 0.0;
                    double num2 = Math.Sqrt(inner);
                    if (основаниеXZ.x + num2 >= 0.0 && основаниеXZ.x + num2 < контактный_провод.длина)
					{
						DoublePoint doublePoint = контактный_провод.начало + new DoublePoint(контактный_провод.направление) * (основаниеXZ.x + num2);
						DoublePoint doublePoint2 = doublePoint - _основаниеXZ;
						doublePoint2.Angle -= baseAngle;
						if (Math.Abs(doublePoint2.Angle) <= Math.PI / 3.0 && (doublePoint - head).Modulus < num) //угол захвата кс
						{
							found = контактный_провод;
							num = (doublePoint - head).Modulus;
							continue;
						}
					}
					if (основаниеXZ.x - num2 >= 0.0 && основаниеXZ.x - num2 < контактный_провод.длина)
					{
						DoublePoint doublePoint3 = контактный_провод.начало + new DoublePoint(контактный_провод.направление) * (основаниеXZ.x - num2);
						DoublePoint doublePoint4 = doublePoint3 - _основаниеXZ;
						doublePoint4.Angle -= baseAngle;
						if (Math.Abs(doublePoint4.Angle) <= Math.PI / 3.0 && (doublePoint3 - head).Modulus < num) //угол захвата кс
                        {
							found = контактный_провод;
							num = (doublePoint3 - head).Modulus;
						}
					}
				}
                return found;
            }

            public void Обновить(bool включенТэд)
            {
                double num = 0.5 * World.прошлоВремени;

                // Защита от мусорных состояний — если что-то уже NaN, обнуляемся.
                if (double.IsNaN(направление) || double.IsInfinity(направление))
                    направление = базовоеНаправление;
                if (double.IsNaN(базовоеНаправление) || double.IsInfinity(базовоеНаправление))
                {
                    Провод = null;
                    return;
                }

                if (Провод != null)
                {
                    if (Провод.начало == null ||
                        double.IsNaN(Провод.начало.x) || double.IsNaN(Провод.начало.y) ||
                        double.IsNaN(Провод.направление) || double.IsInfinity(Провод.направление) ||
                        Провод.длина <= 0.001)
                    {
                        Провод = null;
                        return;
                    }

                    bool поднята = Поднята;
                    double num2 = угол;
                    угол = уголNormal;
                    Double3DPoint double3DPoint = MyFeatures.ToDouble3DPoint(
                        Vector3.TransformCoordinate(new Vector3(6.65928f, 2.2f, 0f), GetMatrix(0)));
                    угол = num2;

                    if (double.IsNaN(double3DPoint.x) || double.IsNaN(double3DPoint.y) || double.IsNaN(double3DPoint.z))
                    {
                        Провод = null;
                        return;
                    }

                    double modulus = (double3DPoint.XZPoint - Провод.начало).Modulus;
                    double num3 = Провод.FindHeight(modulus) + Контактный_провод.высота_контактной_сети;
                    double num4 = полнаяДлина * Math.Sin(уголNormal - уголMin);
                    num4 += num3 - double3DPoint.y;
                    if (num4 < 0.0) num4 = 0.0;
                    if (num4 > полнаяДлина) num4 = полнаяДлина;

                    double ratio = num4 / полнаяДлина;
                    if (double.IsNaN(ratio)) ratio = 0.0;
                    if (ratio < 0.0) ratio = 0.0;
                    if (ratio > 1.0) ratio = 1.0;

                    уголNormal = Math.Asin(ratio) + уголMin;
                    if (double.IsNaN(уголNormal)) { Провод = null; return; }

                    длина = полнаяДлина * Math.Cos(уголNormal - уголMin);
                    if (double.IsNaN(длина) || длина < 0.001)
                    {
                        Провод = null;
                        return;
                    }
                    if (поднята) угол = уголNormal;
                }

                DoublePoint doublePoint = new DoublePoint(направление - базовоеНаправление);
                if (double.IsNaN(doublePoint.Angle)) { Провод = null; return; }
                if (doublePoint.Angle > Math.PI / 2.0) направление = базовоеНаправление + Math.PI / 2.0;
                else if (doublePoint.Angle < -Math.PI / 2.0) направление = базовоеНаправление - Math.PI / 2.0;

                if (поднимается)
                {
                    if (Провод != null && угол > уголNormal) угол = уголNormal;
                    if (угол < уголNormal || Провод == null)
                    {
                        if (угол < уголNormal) скоростьПодъёма = num;
                        else
                        {
                            скоростьПодъёма += (уголMax - угол) * num;
                            скоростьПодъёма *= Math.Max(1.0 - num, 0.0);
                        }
                        угол += скоростьПодъёма;
                        if (угол > уголNormal && Провод != null) угол = уголNormal;
                    }

                    if (Провод == null) return;

                    DoublePoint doublePoint2 = _основаниеXZ - Провод.начало;
                    doublePoint2.Angle -= Провод.направление;

                    if (Math.Abs(doublePoint2.y) > длина * 1.5)
                    {
                        Провод = null;
                        return;
                    }

                    double inner = длина * длина - doublePoint2.y * doublePoint2.y;
                    if (inner < 0.0) inner = 0.0;
                    double num5 = Math.Sqrt(inner);

                    DoublePoint left = Провод.начало + new DoublePoint(Провод.направление) * (doublePoint2.x + num5);
                    DoublePoint left2 = Провод.начало + new DoublePoint(Провод.направление) * (doublePoint2.x - num5);
                    if (double.IsNaN(left.x) || double.IsNaN(left2.x)) { Провод = null; return; }

                    double num6 = doublePoint2.x + num5;
                    DoublePoint right = position;
                    double num7 = DoublePoint.Distance(ref left2, ref right);
                    double num8 = DoublePoint.Distance(ref left, ref right);
                    if (num7 < num8) { left = left2; num6 = doublePoint2.x - num5; }

                    left2 = left - _основаниеXZ;
                    left2.Angle -= базовоеНаправление;
                    if (Math.Abs(left2.Angle) > Math.PI / 2.0) { Провод = null; return; }

                    double angle = new DoublePoint(left2.Angle + базовоеНаправление - направление).Angle;
                    if (double.IsNaN(angle)) { Провод = null; return; }

                    if (угол < уголNormal)
                        направление += angle * скоростьПодъёма / (уголNormal - угол + скоростьПодъёма);
                    else
                        направление += angle;

                    if (double.IsNaN(направление) || double.IsInfinity(направление))
                        направление = базовоеНаправление;

                    // ═══════════════════════════════════════════════════════════════
                    // На разветвлении бот выбирает выход по трассе рейса.
                    if (num6 >= Провод.длина)
                    {
                        if (Провод.следующие_провода != null && Провод.следующие_провода.Length > 1)
                        {
                            Контактный_провод best = null;
                            if (владелец is ОбычныйТроллейбус vehicle && vehicle.управление.автоматическое)
                                best = vehicle.ВыбратьВеткуКС(Провод);
                            // У водителя выбор по-прежнему определяется тягой.
                            if (best == null)
                                best = Провод.следующие_провода[включенТэд ? 0 : Провод.следующие_провода.Length - 1];
                            Провод = best;
                        }
                        else if (Провод.следующие_провода != null && Провод.следующие_провода.Length == 1)
                        {
                            Провод = Провод.следующие_провода[0];
                        }
                        else
                        {
                            Провод = null;
                        }
                    }
                    else if (num6 < 0.0)
                    {
                        if (Провод.предыдущие_провода != null && Провод.предыдущие_провода.Length != 0)
                        {
                            int num10 = Cheats._random.Next(Провод.предыдущие_провода.Length);
                            Провод = Провод.предыдущие_провода[num10];
                        }
                        else
                        {
                            Провод = null;
                        }
                    }
                }
                else
                {
                    угол -= num;
                    if (угол < уголMin) { угол = уголMin; направление = базовоеНаправление; }
                    else направление += (базовоеНаправление - направление) * num / (угол + num - уголMin);
                }
            }
        }

		public class Руль : MeshObject, MeshObject.IFromFile, IMatrixObject
		{
            private string _filename;

			public double angle;

			public Double3DPoint point;

			public double поворот;

			private MeshObject obj;

			public int MatricesCount => 1;

			public string Filename => _filename;

			public Руль(string dir, string filename, Double3DPoint pos, double ang, MeshObject obj)
			{
				meshDir = dir;
				_filename = filename;
				angle = ang;
				point = pos;
				this.obj = obj;
			}

			public Matrix GetMatrix(int index)
			{
				Matrix matrix = Matrix.RotationY(GameSettings.StaticDetails ? 0f : (float)поворот * 16f) * Matrix.RotationZ((float)angle);
				Matrix matrix2 = Matrix.Translation((float)point.x, (float)point.y, (float)point.z);
				return matrix * matrix2 * obj.last_matrix;
			}
		}

		private Колесо[] _колёса;

        public double поворотРуля; //руль 

        //   private double _поворотРуля;
        //   public double поворотРуля
        //   {
        //       get { return _поворотРуля; }
        //       set
        //       {
        //           // Ловим любое понижение модуля в 10 раз — значит, кто-то сбрасывает.
        //           if (Math.Abs(_поворотРуля) > 0.05
        //               && Math.Abs(value) < Math.Abs(_поворотРуля) * 0.1)
        //           {
        //               Logger.Log("Trol.RotReset",
        //                   "from " + _поворотРуля + " to " + value + "\n" +
        //                   Environment.StackTrace);
        //           }
        //           _поворотРуля = value;
        //       }
        //   }

        public Положение положение;

		private double _радиусКолёс;

		private Road _следующаяДорога;

		public Штанга[] штанги;

		public Руль руль;

		public АХ ах;

		private double abs_r;

		private double nr_abs_r;
        private double _времяВнеДороги;
        private double _времяПростояНаМесте;
        private const double stop = 20.0;

		private const double spd = 4.0;

		private const double tg = 0.1;

		public bool обесточен
		{
			get
			{
				if (!штанги_подняты || штанги_обесточены)
				{
					if (включен && ах != null)
					{
						return !ах.включён;
					}
					return true;
				}
				return !включен;
			}
		}

		public override double ускорение => система_управления.ускорение;

		public bool штанги_подняты
		{
			get
			{
				Штанга[] array = штанги;
				for (int i = 0; i < array.Length; i++)
				{
					if (!array[i].Поднята)
					{
						return false;
					}
				}
				return true;
			}
		}

		public bool штанги_обесточены
		{
			get
			{
				if (!штанги_подняты)
				{
					return true;
				}
				Штанга[] array = штанги;
				for (int i = 0; i < array.Length; i++)
				{
					if (array[i].Провод.обесточенный)
					{
						return true;
					}
				}
				return false;
			}
		}
        
        
        

        private static bool ОтрезкиПересекаются(DoublePoint a1, DoublePoint a2, DoublePoint b1, DoublePoint b2)
        {
            double d1 = Cross(b2 - b1, a1 - b1);
            double d2 = Cross(b2 - b1, a2 - b1);
            double d3 = Cross(a2 - a1, b1 - a1);
            double d4 = Cross(a2 - a1, b2 - a1);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) &&
                   ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        private static double Cross(DoublePoint a, DoublePoint b)
        {
            return a.x * b.y - a.y * b.x;
        }
        private static int _lastStopLogTick = 0;
        
    }

}
