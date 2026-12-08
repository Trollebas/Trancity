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

		public bool включен = true;

		public bool включены_фары;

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
				return faultAlarm;
			}
			set
			{
				faultAlarm = value;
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
				return fуказатель_поворота;
			}
			set
			{
				fуказатель_поворота = value;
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

		public abstract Положение[] НайтиВсеПоложения(World мир);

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

        protected void ОбновитьРейс()
        {
            if (рейс == null) return;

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
        public void ИнициализироватьПорядокОстановок()
        {
            if (рейс == null || рейс.tripStopList == null || рейс.tripStopList.Count == 0) return;
            if (рейс.pathes == null || рейс.pathes.Length == 0) return;
            if (текущее_положение.Дорога == null) return;

            // 1) Позиция транспорта вдоль маршрута (в метрах от начала).
            double нашаПозиция = 0;
            bool нашлиСебя = false;
            for (int i = 0; i < рейс.pathes.Length; i++)
            {
                if (рейс.pathes[i] == текущее_положение.Дорога)
                {
                    нашаПозиция += текущее_положение.расстояние;
                    нашлиСебя = true;
                    break;
                }
                нашаПозиция += рейс.pathes[i].Длина;
            }
            if (!нашлиСебя) return;

            // 2) Ищем первую активную остановку, чья позиция > нашей.
            int bestIdx = 0;
            for (int i = 0; i < рейс.tripStopList.Count; i++)
            {
                var ts = рейс.tripStopList[i];
                if (!ts.active || ts.stop == null) continue;

                double sp = 0;
                bool foundStop = false;
                for (int j = 0; j < рейс.pathes.Length; j++)
                {
                    if (рейс.pathes[j] == ts.stop.road)
                    {
                        sp += ts.stop.distance;
                        foundStop = true;
                        break;
                    }
                    sp += рейс.pathes[j].Длина;
                }
                if (!foundStop) continue;

                if (sp > нашаПозиция)
                {
                    bestIdx = i;
                    break;
                }
            }
            stopIndex = bestIdx;
            nextStop = null;
            currentStop = null;
        }

        public abstract void Передвинуть(double расстояние, World мир);

        /// <summary>
        /// Транспорт, к которому привязан игрок. Используется только для диагностики —
        /// лог пишется, только когда this == DebugAttached.
        /// </summary>
        public static Transport DebugAttached = null;
        protected double _времяСтояния;
        private int _последняяПерестановкаTick = 0;

        protected const double МАКС_ВРЕМЯ_СТОЯНИЯ = 180.0;

        /// <summary>
        /// Переставить ПС по расписанию, если он ЗАСТРЯЛ (команда ехать есть,
        /// движения нет) больше 3х минут. Законные простои не трогаем:
        /// конечная, стоянка, светофор, очередь, парк, ожидание отправления, ручное управление.
        /// </summary>
        protected void ПроверитьСтояние(World мир)
        {
            if (мир == null) return;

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
            bool внеДороги = тек.Дорога == null;   // слетел со сплайна — надо вернуть

            if (стоит && !ждём && (командаЕхать || внеДороги))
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

            Road correctRoad = null;
            double correctDist = 0;
            Trip correctTrip = рейс;
            bool from_park = false;
            мир.Найти_положение_наряда(наряд, ref correctTrip, ref correctRoad, ref correctDist, ref from_park);
            if (correctRoad == null) { _времяСтояния = 0.0; return; }

            // ── 8. Не телепортируем «сами в себя» — это только сбросит прогресс рейса.
            if (correctRoad == тек.Дорога && Math.Abs(correctDist - тек.расстояние) < 15.0)
            {
                _времяСтояния = 0.0;
                return;
            }

            // ── 9. Сохраняем полосу: для дорог — правая, для рельсов shift не применяется.
            double shift = 0.0;
            if (!(correctRoad is Рельс))
            {
                double halfW = correctRoad.НайтиШирину(correctDist) / 2.0;
                double myHalf = Math.Max(0.8, Math.Min(1.6, width));
                double room = Math.Max(0.0, Math.Min(7.0, halfW - myHalf - 0.35));
                shift = -room;   // ВПРАВО = -1, подтверждено по HUD Offset
            }

            SetPosition(correctRoad, correctDist, shift, Double3DPoint.Zero, DoublePoint.Zero, мир);
            рейс = correctTrip;
            рейс_index = 0;
            stopIndex = 0;
            nextStop = null;
            currentStop = null;
            базоваяОстановка = null;
            осталось_стоять = 0.0;
            стоим_с_закрытыми_дверями = false;
            ИнициализироватьПорядокОстановок();
            _времяСтояния = 0.0;
            _последняяПерестановкаTick = now;

            Logger.Log("Transport.ПроверитьСтояние",
                "переставлен по расписанию: " + (correctRoad.name ?? "?")
                + " @ " + correctDist.ToString("0.0")
                + " shift=" + shift.ToString("0.00"));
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
			if (рейс == null || рейс.tripStopList == null || рейс.tripStopList.Count == 0)
			{
				return;
			}
			if (stopIndex < рейс.tripStopList.Count)
			{
				while (nextStop == null && stopIndex < рейс.tripStopList.Count)
				{
					if (!рейс.tripStopList[stopIndex].active)
					{
						stopIndex = Math.Min(stopIndex + 1, рейс.tripStopList.Count);
					}
					else
					{
						nextStop = рейс.tripStopList[stopIndex].stop;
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
