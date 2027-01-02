using Common;
using Engine;
using Engine.Sound;
using System;

namespace Trancity
{
	public abstract class Система_управления
	{
		public abstract class Автобусная : Система_управления { }

		public class КП_Авто : Автобусная
		{
            private int _kpDiagTick = 0;
            private int _kpResultTick = 0;
            private int _brakeLockFrames = 0;
            private int fрежим;
			private Троллейбус автобус;
			public int передача;
			public double положение_педалей = -1.0;
			public string[] режимы = new string[6] { "P", "R", "N", "D", "2", "1" };

			public override int направление => Math.Sign(передача);
			public override bool переключение => false;

			internal bool ДопустимыйРежим(int index) => режимы != null && index >= 0 && index < режимы.Length;

			public int режим
			{
				get => fрежим;
				set
				{
					if (!ДопустимыйРежим(value)) return;
					fрежим = value;
					string text = текущий_режим;
					if (text == null) return;
					if (text != "P" && text != "N")
					{
						if (text != "R")
						{
							if (text != "D")
							{
								if (text != "2") { if (text == "1") передача = 1; }
								else передача = 2;
							}
							else if (передача <= 0) передача = 1;
						}
						else передача = -1;
					}
					else передача = 0;
				}
			}

			public string текущая_передача => передача > 0 ? передача.ToString() : передача == 0 ? "-" : "R";
			public string текущий_режим => режимы[fрежим];

			public override double ускорение
			{
				get
				{
					if (режим == 0 || автобус.stand_brake) return -2 * Math.Sign(автобус.скорость);
					double num = 0.0;
					double num2 = 0.0;
					double num3 = автобус.скорость * направление;
					if (автобус.включен && режим != 2)
					{
						if (num3 < 2.0) { num = 1.0; if (num3 > 0.4) num *= Math.Pow(0.4 / num3, 2.0); }
						if (положение_педалей > 0.0)
						{
							double num4 = Math.Abs(передача);
							num = 2.0 * положение_педалей / num4;
							double num5 = (World.прошлоВремени > 1e-6)
								? (4.3 * num4 - автобус.скорость_abs) / World.прошлоВремени
								: double.MaxValue;
							if (num > num5)
							{
								num = num5;
								if (текущий_режим == "D" && передача < 5) передача++;
								else if (текущий_режим == "2" && передача < 2) передача++;
							}
							if (передача > 1 && автобус.скорость_abs < 4.0 * (передача - 1)) передача--;
						}
					}
                    if (положение_педалей < 0.0)
                    {
                        // ★ 1.8 → 2.4. Хватает, чтобы погасить 40 км/ч на 30 м.
                        num2 += (0.0 - положение_педалей) * 2.4;
                        if (передача > 1 && автобус.скорость_abs < 4.0 * (передача - 1)) передача--;
                    }
                    if (Math.Abs(автобус.скорость) < 0.1) { num -= num2; if (num < 0.0) num = 0.0; }
					try { return num * направление - num2 * Math.Sign(автобус.скорость); }
					catch { return 0.0; }
				}
			}

			public override int ход_или_тормоз
			{
				get
				{
					if (режим == 0 || автобус.stand_brake) return -1;
					if (положение_педалей < 0.0 && Math.Abs(автобус.скорость) < 2.0) return 0;
					return Math.Sign(положение_педалей);
				}
			}

			public КП_Авто(Троллейбус автобус) { this.автобус = автобус; }

			public override void CreateSoundBuffers()
			{
				SoundBuffers = new ISound3D[5];
				for (int i = 0; i < SoundBuffers.Length; i++)
				{
					try { SoundBuffers[i] = MyXAudio2.Device.CreateEmitter(60f, автобус.основная_папка + "engine.wav"); if (SoundBuffers[i] != null) SoundBuffers[i].Volume = 1f; }
					catch { SoundBuffers[i] = null; }
				}
				if (SoundBuffers[3] != null) SoundBuffers[3].Volume = 0.5f;
				if (SoundBuffers[4] != null) SoundBuffers[4].Volume = 0.5f;
			}

			public override void UpdateSound(Игрок[] игроки, bool игра_активна)
			{
				// При выключении двигателя остановить все пять зацикленных дорожек.
				if (!PreUpdateSound(автобус, игра_активна && автобус.включен)) return;
				for (int i = 0; i < SoundBuffers.Length; i++) if (SoundBuffers[i] == null) return;

				int num = Math.Max(1, Math.Abs(передача));
				double num2 = (ход_или_тормоз > 0) ? ((num + 0.5) / 5.0) : 1.0;
				double num3 = 4.3 - (4.3 - автобус.скорость_abs / num) * num2;
				double num4 = 400.0 * автобус.скорость_abs + 1000.0;
				double num5 = 400.0 * num3 + 1000.0;
				if (автобус.скорость_abs < 2.0) num4 = Math.Max(1800.0 * автобус.скорость_abs / 2.0, 1.0);
				if (num3 < 2.0) num5 = ((положение_педалей > 0.0 || автобус.скорость_abs >= 2.0) ? (90.0 * num3) : 0.0);
				if (передача == 0) num5 = 0.0;
				SoundBuffers[0].Frequency = (float)Math.Max(num4 * 2.8, 100.0) / 10000f;
				SoundBuffers[1].Frequency = (float)Math.Max(num4 * 4.2, 100.0) / 10000f;
				SoundBuffers[2].Frequency = (float)((автобус._soundУскоряется || автобус._soundЗамедляется) ? Math.Max(num5 * 6.0, 8000.0) : 8000.0) / 10000f;
				SoundBuffers[3].Frequency = (float)Math.Max(num5 * 10.5, 100.0) / 10000f;
				SoundBuffers[4].Frequency = (float)Math.Max(num5 * 15.0, 100.0) / 10000f;
			}

			public override void автоматически_управлять(double рекомендуемая_скорость, double оставшееся_расстояние, int переключение)
			{
				double num = World.прошлоВремени * 5.0 / 3.0;
                // ★ Если цель — ехать, а мы в P и стоим — принудительно D.
                if (режим == 0 && рекомендуемая_скорость > 0.5 && Math.Abs(автобус.скорость) < 0.5)
                {
                    режим = 3;
                    положение_педалей = 0.0;
                }
                // ★ Аварийный выход из P/N, если режим по какой-то причине застрял в 0 или 2,
                //   а AI уже отдаёт > 0.5 м/с. Не ждём, пока педаль уползёт в -1.
                if ((режим == 0 || режим == 2)
                    && рекомендуемая_скорость > 0.5
                    && Math.Abs(автобус.скорость) < 0.1)
                {
                    режим = 3;              // D
                    положение_педалей = 0.3; // лёгкий газ
                }
                if (режим == 0 || режим == 2)
                {
                    if (положение_педалей > -1.0)
                        положение_педалей = Math.Max(положение_педалей - num, -1.0);

                    // ★ Немедленный выход в D, если уже можно ехать.
                    if (положение_педалей <= -1.0 || рекомендуемая_скорость > 0.5)
                    {
                        режим = (рекомендуемая_скорость < 0.0) ? 1 : 3;
                    }
                    else
                    {
                        return;
                    }
                }
                if (режим > 3) режим = 3;
				if (рекомендуемая_скорость * направление < 0.0)
				{
					if (положение_педалей != -1.0 || автобус.скорость != 0.0)
					{
						положение_педалей = положение_педалей > -1.0 + num ? положение_педалей - num : -1.0;
						return;
					}
					режим = (направление >= 0) ? 1 : 3;
				}
				рекомендуемая_скорость *= направление;
				double num2 = автобус.скорость * направление;
				double num3 = рекомендуемая_скорость - num2;
                // ★ Раньше было единое 5.0/3.0 — тормоз запаздывал.
                //   Для торможения берём 20/3 (в ~4 раза быстрее), для газа оставляем 5/3.
                double numSlow = World.прошлоВремени * 5.0 / 3.0;   // газ
                double numFast = World.прошлоВремени * 20.0 / 3.0;  // тормоз
                if (num2 < 0.0) num3 = 0.0 - num3;
				if (рекомендуемая_скорость <= 0.0) num3 -= 2.0;
				double num4 = 0.0;
				if (Math.Abs(num3) < 0.5 && num2 > 0.5) { num4 = 0.0; if (num3 > 0.1 && num2 < 4.0) num4 = 0.2; }
				else if (num2 == 0.0 && рекомендуемая_скорость <= 0.0) num4 = -1.0;
                else if (num3 > 0.0)
                {
                    if (num2 < 2.3) num4 = 0.5;
                    else if (num2 < 5.0) num4 = 0.7;
                    else if (num2 < 10.0) num4 = 0.9;
                    else num4 = 1.0;
                }
                else if (num3 < 0.0)
				{
                    num4 = (num3 - 1.0) * ((num2 + рекомендуемая_скорость) / 2.0) / Math.Max(оставшееся_расстояние - 5.0, 0.6) / 1.8;
                    if (num4 > 0.0) num4 = 0.0;
					if (num4 < -1.0 || num2 < 0.3) num4 = -1.0;
				}
                // ★ Тормоз выходит быстрее, чем газ — иначе ТС проскакивает остановки.
                double step = (num4 < 0.0) ? World.прошлоВремени * 20.0 / 3.0
                                           : World.прошлоВремени * 5.0 / 3.0;

                if (положение_педалей > num4 + step) положение_педалей -= step;
                else if (положение_педалей < num4 - step) положение_педалей += step;
                else положение_педалей = num4;

                // ★ Если AI хочет ехать, а мы стоим с полностью выжатым тормозом
                //   больше секунды — снимаем тормоз и даём импульс газа.
                if (рекомендуемая_скорость > 0.5
                    && Math.Abs(автобус.скорость) < 0.1
                    && положение_педалей <= -0.9)
                {
                    _brakeLockFrames++;
                    if (_brakeLockFrames > 30)   // ~1 сек при 30 FPS
                    {
                        положение_педалей = 0.4;
                        режим = 3;
                        _brakeLockFrames = 0;
                    }
                }
                else
                {
                    _brakeLockFrames = 0;
                }

            }
		}

		public class РКСУ_Трамвай : Система_управления
		{
			public readonly int позиция_max = 4;
			public readonly int позиция_min = -5;
			public int позиция_контроллера;
			public int позиция_реверсора = 1;
			private readonly Трамвай трамвай;

			public override int ход_или_тормоз => трамвай.stand_brake ? -1 : Math.Sign(позиция_контроллера);

			public override double ускорение
			{
				get
				{
					double num = 0.0;
					double num2 = трамвай.скорость * позиция_реверсора;
					switch (позиция_контроллера)
					{
					case -5: num = -2.1; break;
					case -4: num = -2.0; break;
					case -3: num = -1.5; break;
					case -2: num = -1.1; break;
					case -1: num = -0.7; break;
					case 1: num = 0.8; if (num2 > 2.0) num *= Math.Pow(2.0 / num2, 4.0); break;
					case 2: num = 1.1; if (num2 > 8.0) num *= Math.Pow(8.0 / num2, 4.0); break;
					case 3: num = 1.3; if (num2 > 8.0) num *= Math.Pow(8.0 / num2, 4.0); break;
					case 4: num = 1.5; if (num2 > 6.0) num *= 6.0 / num2; if (num2 > 15.0) num *= Math.Pow(15.0 / num2, 4.0); break;
					}
					if (трамвай.stand_brake) num -= 2.1;
					if (позиция_контроллера < 0 || трамвай.stand_brake) return num * Math.Sign(трамвай.скорость);
					return num * позиция_реверсора;
				}
			}

			public override int направление => позиция_реверсора;

			public override bool переключение
			{
				get
				{
					if (трамвай.токоприёмник.поднят && трамвай.передняя_ось.текущий_рельс.следующие_рельсы.Length > 1)
						return (трамвай.токоприёмник.position.XZPoint - трамвай.передняя_ось.текущий_рельс.добавочные_провода.координаты).Modulus < 0.5;
					return false;
				}
			}

			public РКСУ_Трамвай(Трамвай трамвай) { this.трамвай = трамвай; }

			public override void CreateSoundBuffers()
			{
				SoundBuffers = new ISound3D[3];
				string path = трамвай.основная_папка + "Sound 1.wav";
				SoundBuffers[0] = TryCreateEmitter(60f, path);
				SoundBuffers[1] = TryCreateEmitter(60f, path);
				SoundBuffers[2] = TryCreateEmitter(40f, path);
				for (int i = 0; i < SoundBuffers.Length; i++) if (SoundBuffers[i] != null) SoundBuffers[i].Volume = 1f;
			}

			public override void UpdateSound(Игрок[] игроки, bool игра_активна)
			{
				if (SoundBuffers == null) return;
				for (int i = 0; i < SoundBuffers.Length; i++) 
					if (SoundBuffers[i] == null) return;
				if (!PreUpdateSound(трамвай, игра_активна)) return;

				float num = 600f * (float)трамвай.скорость_abs + 1000f;
				if (трамвай.скорость_abs < 1.0) num = Math.Max(1600f * (float)трамвай.скорость_abs, 1f);
				num /= 20000f;

				if (!трамвай.обесточен)
				{
					SoundBuffers[0].Frequency = num * ((трамвай.скорость_abs > 1.0) ? ((float)(1000.0 * трамвай.скорость_abs) + 500f) : 0f) / 10000f;
					SoundBuffers[1].Frequency = num * 1.3f;
					SoundBuffers[2].Frequency = num * 1.5f;
				}
				else { for (int i = 0; i < SoundBuffers.Length - 1; i++) SoundBuffers[i].Frequency = 0.01f; }

				if (трамвай.скорость_abs < 0.1) SoundBuffers[2].Volume = 0f;
				else if (трамвай._soundУскоряется || трамвай._soundЗамедляется) SoundBuffers[2].Volume = Math.Min(SoundBuffers[2].Volume + 0.2f, 1f);
				else SoundBuffers[2].Volume = Math.Max(SoundBuffers[2].Volume - 0.2f, 0f);

				SoundBuffers[0].Volume = 1f;
				SoundBuffers[1].Volume = 1f;
			}

			public override void автоматически_управлять(double рекомендуемаяСкорость, double оставшеесяРасстояние, int переключение)
			{
				double num = трамвай.скорость * позиция_реверсора;
				double num2 = рекомендуемаяСкорость - num;
				if (num + num2 < 0.0) num2 -= num + num2;

                // На уже замкнутой стрелке даём вагону тронуться из-под контакта.
                if (трамвай.скорость > 0 && this.переключение &&
                    !(трамвай.скорость < 1.0 && рекомендуемаяСкорость > 0 &&
                      трамвай.передняя_ось.текущий_рельс.ВладелецСтрелки == трамвай))
				{
					if (переключение == 0 != Рельс.стрелки_наоборот)
					{
						if (позиция_контроллера > 0) позиция_контроллера = 0;
						else if (позиция_контроллера <= -5) позиция_контроллера = -4;
					}
					else if (позиция_контроллера <= 0 && позиция_контроллера > -5) позиция_контроллера = 1;
				}
				 // При разгоне на Х4 отключаем тягу за один шаг до цели. Для выбега и торможения сохраняем допуск 0,5 м/с.
                else if (трамвай.скорость_abs > 0.5 && Math.Abs(num2) < 0.5 &&
                         !(позиция_контроллера == 4 && num2 > Math.Max(0.03, ускорение * World.прошлоВремени)))
					позиция_контроллера = (num2 > 0.1 && трамвай.скорость_abs < 2.8) ? 1 : 0;
				else if (Math.Abs(трамвай.скорость_abs) < 0.1 && рекомендуемаяСкорость <= 0.0)
					позиция_контроллера = 0;
				else if (num2 > 0.0)
				{
					if (трамвай.скорость_abs > 5.0 && позиция_контроллера == 0) позиция_контроллера = 0;
					else if (трамвай.скорость_abs >= 0.0 && трамвай.скорость_abs < 2.3) позиция_контроллера = 1;
					else if (трамвай.скорость_abs >= 2.3 && трамвай.скорость_abs < 5.0) позиция_контроллера = 2;
					else if (трамвай.скорость_abs >= 5.0 && трамвай.скорость_abs < 10.0) позиция_контроллера = 3;
					else if (трамвай.скорость_abs >= 10.0) позиция_контроллера = 4;
				}
                else
                {
                    if (!(num2 < 0.0)) return;

                    // ★ Проверяем, успеем ли остановиться. Если нет — сразу берём максимум.
                    double требуемое = Math.Abs(num2);
                    double максимальное = 2.1;   // ТР даёт 2.1 м/с²
                    double оставшееся_время = оставшеесяРасстояние / Math.Max(0.1, num + рекомендуемаяСкорость);
                    if (требуемое / максимальное > оставшееся_время * 0.9)
                    {
                        позиция_контроллера = -5;   // сразу максимум
                        return;
                    }

                    // ★ Нужно тормозить, но текущая позиция даёт 0 ускорения
                    //   (например, контроллер в нейтрали 0). Берём минимальный
                    //   ход торможения заведомо, чтобы не «прокатиться».
                    double у = ускорение;
                    if (Math.Abs(у) < 1e-6) у = -0.7;   // Т1 по умолчанию
                    позиция_контроллера = -1;

                    double времяОстанова = оставшеесяРасстояние / (num + рекомендуемаяСкорость);
                    if (времяОстанова < num2 / у) позиция_контроллера = -2;

                    if (времяОстанова < num2 / у) позиция_контроллера = -3;
                    if (времяОстанова < num2 / у) позиция_контроллера = -4;
                    if (времяОстанова < num2 / у) позиция_контроллера = -5;
                }
            }
		}

		public class РКСУ_Троллейбус : Система_управления
		{
			public double пневматический_тормоз;
			public readonly int позиция_max = 4;
			public readonly int позиция_min = -2;
			public int позиция_контроллера;
			public int позиция_реверсора = 1;
			private Троллейбус троллейбус;

			public override int направление => позиция_реверсора;
			public override bool переключение => позиция_контроллера > 0;

			public override double ускорение
			{
				get
				{
					double num = 0.0;
					double num2 = троллейбус.скорость * позиция_реверсора;
					double num3 = (троллейбус.ах != null && троллейбус.ах.включён) ? троллейбус.ах.ускорение : 1.0;
					if (!троллейбус.обесточен)
					{
						switch (позиция_контроллера)
						{
						case -2: num = -1.1 * num3; break;
						case -1: num = -0.7 * num3; break;
						case 1: num = 0.8 * num3; if (num2 > 2.0 * num3) num *= Math.Pow(2.0 * num3 / num2, 4.0); break;
						case 2: num = 1.1 * num3; if (num2 > 8.0 * num3) num *= Math.Pow(8.0 * num3 / num2, 4.0); break;
						case 3: num = 1.3 * num3; if (num2 > 8.0 * num3) num *= Math.Pow(8.0 * num3 / num2, 4.0); break;
						case 4: num = 1.5; if (num2 > 6.0 * num3) num *= 6.0 * num3 / num2; if (num2 > 15.0 * num3) num *= Math.Pow(15.0 * num3 / num2, 4.0); break;
						}
					}
					num -= пневматический_тормоз * 1.5;
					if (троллейбус.stand_brake) num -= (1.0 - пневматический_тормоз) * 1.8;
					if (позиция_контроллера < 0 || троллейбус.stand_brake) return num * Math.Sign(троллейбус.скорость);
					return num * позиция_реверсора;
				}
			}

			public override int ход_или_тормоз => троллейбус.stand_brake ? -1 : Math.Sign(позиция_контроллера);

			public РКСУ_Троллейбус(Троллейбус троллейбус) { this.троллейбус = троллейбус; }

			public override void CreateSoundBuffers()
			{
				SoundBuffers = new ISound3D[6];
				SoundBuffers[0] = TryCreateEmitter(60f, троллейбус.основная_папка + "Sound 1.wav");
				SoundBuffers[1] = TryCreateEmitter(60f, троллейбус.основная_папка + "Sound 1.wav");
				SoundBuffers[2] = TryCreateEmitter(40f, троллейбус.основная_папка + "Sound 1.wav");
				SoundBuffers[3] = TryCreateEmitter(60f, троллейбус.основная_папка + "Sound 2.wav");
				SoundBuffers[4] = TryCreateEmitter(40f, троллейбус.основная_папка + "Sound 2.wav");
				SoundBuffers[5] = TryCreateEmitter(30f, троллейбус.основная_папка + "Sound 3.wav");
				if (SoundBuffers[5] != null) { SoundBuffers[5].Volume = 0.5f; SoundBuffers[5].Frequency = 0.5f; }
			}

			public override void UpdateSound(Игрок[] игроки, bool игра_активна)
			{
				if (SoundBuffers == null) return;
				for (int i = 0; i < SoundBuffers.Length; i++) if (SoundBuffers[i] == null) return;
				if (!PreUpdateSound(троллейбус, игра_активна)) return;

				float num = 600f * (float)троллейбус.скорость_abs + 1000f;
				if (троллейбус.скорость_abs < 1.0) num = Math.Max(1600f * (float)троллейбус.скорость_abs, 1f);
				num /= 20000f;

				if (троллейбус.скорость_abs > 0)

                {
					SoundBuffers[0].Frequency = num * 2f;
					SoundBuffers[1].Frequency = num * 3f;
					SoundBuffers[2].Frequency = num * 5f;
					SoundBuffers[3].Frequency = num * 7f;
					SoundBuffers[4].Frequency = num * 10f;
				}
				else for (int i = 0; i < SoundBuffers.Length - 1; i++) SoundBuffers[i].Frequency = 0.01f;

				if (Math.Abs(троллейбус.скорость) < 0.1) SoundBuffers[2].Volume = 0f;
				else if (троллейбус._soundУскоряется || троллейбус._soundЗамедляется) SoundBuffers[2].Volume = Math.Min(SoundBuffers[2].Volume + 0.2f, 1f);
				else SoundBuffers[2].Volume = Math.Max(SoundBuffers[2].Volume - 0.2f, 0f);
				SoundBuffers[0].Volume = 1f;
				SoundBuffers[1].Volume = 1f;

				SoundBuffers[3].Volume = 0.8f;
				if (троллейбус.скорость_abs > 2.5) SoundBuffers[3].Volume = 1f - (float)Math.Pow(2.0, троллейбус.скорость_abs / 180000.0) / 1000f;
				SoundBuffers[4].Volume = SoundBuffers[3].Volume;
				for (int j = 0; j < SoundBuffers.Length; j++)
					if (SoundBuffers[j].Frequency <= 0.05) SoundBuffers[j].Volume = 0f;

				if (троллейбус.обесточен && троллейбус.включен) SoundBuffers[5].Play();
				else SoundBuffers[5].Stop();
			}

            private double notchTime;
            public override void автоматически_управлять(double рекомендуемаяСкорость, double оставшеесяРасстояние, int переключение)
            {
                double dt = World.прошлоВремени;
                notchTime += dt;
                if (Math.Abs(троллейбус.скорость) < 0.1 && рекомендуемаяСкорость * позиция_реверсора < 0)
                    позиция_реверсора = -позиция_реверсора;
                double speed = троллейбус.скорость_abs;
                double target = Math.Max(0, рекомендуемаяСкорость * позиция_реверсора);
                double excess = speed - target;
                bool stopping = target < 0.05 || троллейбус.stand_brake;
                bool urgent = stopping && speed > 0.5 && speed * speed > 2.8 * Math.Max(0, оставшеесяРасстояние - 1);
                int old = позиция_контроллера;
                int wanted = 0;
                if (stopping && speed < 0.15)
                    wanted = 0;
                else if (stopping || excess > 0.55 || (old < 0 && excess > 0.08))
                    wanted = stopping || excess > (old == -2 ? 0.55 : 1.15) ? -2 : -1;
                else if (переключение == 0 && speed > 0)
                    wanted = 1;
                else if (переключение != 1 && (excess < (old > 0 ? -0.12 : -0.55) || (speed < 0.4 && target > 0.1)))
                    wanted = speed < 2.3 ? 1 : speed < 5 ? 2 : speed < 10 ? 3 : 4;

                // Сначала снять тягу, затем собирать тормозную схему и наоборот.
                int next = old;
                if (stopping && speed < 0.15) next = 0;
                else if (old > 0 && wanted <= 0) next = 0;
                else if (wanted != old && (urgent || notchTime >= (old == 0 ? 0.35 : 0.45)))
                    next += Math.Sign(wanted - old);
                if (next != old) notchTime = 0;
                позиция_контроллера = next;
                double pressure = next < 0 ? Math.Min(1, Math.Max(0, (excess - 0.6) * 0.45)) : 0;
                if (urgent) pressure = 1;
                double step = dt * (urgent ? 4 : 1.2);
                пневматический_тормоз += Math.Max(-step, Math.Min(step, pressure - пневматический_тормоз));
                if (next > 0) пневматический_тормоз = 0;
            }

		}

		protected ISound3D[] SoundBuffers;
		protected int[] SoundBuffers_Volume;
		protected int[] frequency = new int[6];
		protected int[] last_frequency = new int[6];
		protected int[] volume = new int[6];
		protected int volume_muting;
		private bool isPlaying;

		public abstract int направление { get; }
		public abstract bool переключение { get; }
		public abstract double ускорение { get; }
		public abstract int ход_или_тормоз { get; }
		public abstract void CreateSoundBuffers();

		public static Система_управления Parse(string text, Transport transport)
		{
			return text switch
			{
				"РКСУ_Трамвай" => new РКСУ_Трамвай((Трамвай)transport),
				"РКСУ_Троллейбус" => new РКСУ_Троллейбус((Троллейбус)transport),
				"КП_Авто" => new КП_Авто((Троллейбус)transport),
				_ => null,
			};
		}

		public abstract void UpdateSound(Игрок[] игроки, bool игра_активна);
		public abstract void автоматически_управлять(double рекомендуемая_скорость, double оставшееся_расстояние, int переключение);

		protected static ISound3D TryCreateEmitter(float dist, string path)
		{
			try { return MyXAudio2.Device.CreateEmitter(dist, path); }
			catch { return null; }
		}

		protected bool PreUpdateSound(Transport transport, bool gameActive)
		{
			if (SoundBuffers == null || SoundBuffers.Length == 0) return false;

			bool flag = !transport.condition;
			if (gameActive)
			{
				if (flag && !isPlaying)
				{
					for (int i = 0; i < SoundBuffers.Length; i++)
						if (SoundBuffers[i] != null) SoundBuffers[i].Play();
					isPlaying = true;
				}
				else if (!flag && isPlaying)
				{
					for (int i = 0; i < SoundBuffers.Length; i++)
						if (SoundBuffers[i] != null) SoundBuffers[i].Stop();
					isPlaying = false;
				}
			}
			else if (isPlaying)
			{
				for (int i = 0; i < SoundBuffers.Length; i++)
					if (SoundBuffers[i] != null) SoundBuffers[i].Stop();
				isPlaying = false;
			}
			if (isPlaying)
			{
				Double3DPoint position = transport.Координаты3D;
				for (int i = 0; i < SoundBuffers.Length; i++)
					if (SoundBuffers[i] != null) SoundBuffers[i].Update(ref position);
			}
			return isPlaying;
		}
	}
}
