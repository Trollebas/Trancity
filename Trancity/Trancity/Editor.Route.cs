using Common;
using Engine;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Trancity
{
	public partial class Editor
	{
        // ★ Подавление программной синхронизации чекбоксов панели маршрутов.
        private bool _suppressRouteRunsSync;
        // ★ Соответствие: индекс в Narad_Park_Box → индекс в мир.парки.
        //   Заполняется при фильтрации списка парков по типу транспорта.
        private List<int> _naradParkIndices = new List<int>();



        public Route выбранный_маршрут
        {
            get
            {
                int idx = Route_Box.SelectedIndex;
                if (idx >= 0
                    && мир != null
                    && мир.маршруты != null
                    && idx < мир.маршруты.Length)
                {
                    return мир.маршруты[idx];
                }
                return new Route(0, "-");
            }
        }

        private Order выбранный_наряд
		{
			get
			{
				if (Narad_Box.SelectedIndex >= 0 && Narad_Box.SelectedIndex < выбранный_маршрут.orders.Length)
				{
					return выбранный_маршрут.orders[Narad_Box.SelectedIndex];
				}
				return new Order(new Парк(""), new Route(0, ""), "", "");
			}
		}

		private Trip выбранный_рейс
		{
			get
			{
				if (Route_Runs_Box.SelectedIndex >= выбранный_маршрут.trips.Count)
				{
					return выбранный_маршрут.parkTrips[Route_Runs_Box.SelectedIndex - выбранный_маршрут.trips.Count];
				}
				if (Route_Runs_Box.SelectedIndex >= 0)
				{
					return выбранный_маршрут.trips[Route_Runs_Box.SelectedIndex];
				}
				return null;
			}
		}

        private bool IsRoadCompatibleWithTransport(Road road, int typeOfTransport)
        {
            if (road == null) return true;
            bool wantRail = (typeOfTransport == 0);
            return wantRail ? (road is Рельс) : !(road is Рельс);
        }

        private static string TripTypeError(int type)
        {
            return type == 0 ? Localization.Ui("TramTrackRequired", "Для трамвайного рейса выберите рельсы или смените вид транспорта.", "Select a rail spline for a tram trip or change the vehicle type.")
                : Localization.Ui("RoadRequired", "Для автобусного или троллейбусного рейса выберите дорогу или смените вид транспорта.", "Select a road spline for a bus or trolleybus trip or change the vehicle type.");
        }

        /// <summary>
        /// Возвращает тип парка по первому назначенному сплайну:
        ///   0 = трамвайный (есть рельсовый путь),
        ///   2 = автомобильный (есть дорожный путь),
        ///  -1 = тип ещё не определён (парк пустой).
        /// </summary>
        private static int GetParkTransportType(Парк park)
        {
            if (park == null) return -1;
            if (park.пути_стоянки != null)
                for (int i = 0; i < park.пути_стоянки.Length; i++)
                {
                    Road r = park.пути_стоянки[i];
                    if (r == null) continue;
                    return (r is Рельс) ? 0 : 2;
                }
            if (park.въезд != null) return (park.въезд is Рельс) ? 0 : 2;
            if (park.выезд != null) return (park.выезд is Рельс) ? 0 : 2;
            return -1;
        }

        

        private void Route_Runs_Show_Button_Click(object sender, EventArgs e)
        {
            if (Route_Box.SelectedIndex < 0) return;
            if (Route_Runs_Box.SelectedIndex < 0) return;

            Trip trip = выбранный_рейс;
            if (trip == null) return;

            // Перемещаем камеру в начало трассы.
            if (trip.pathes != null && trip.pathes.Length > 0 && trip.pathes[0] != null)
            {
                CenterOn(trip.pathes[0].НайтиКоординаты(0.0, 0.0));
            }
            else if (trip.дорога_прибытия != null)
            {
                CenterOn(trip.дорога_прибытия.НайтиКоординаты(0.0, 0.0));
            }

            time_color = 2.0;
            ОбновитьРаскрашенныеСплайны();
        }
        private void Narad_Add_Button_Click(object sender, EventArgs e)
        {
            int rIdx = Route_Box.SelectedIndex;
            if (rIdx < 0 || мир == null || мир.маршруты == null || rIdx >= мир.маршруты.Length)
                return;

            Route route = мир.маршруты[rIdx];
            string номер = (route.orders.Length + 1).ToString();
            var park = _naradParkIndices.Count > 0 ? мир.парки[_naradParkIndices[0]] : new Парк("");
            Order order = new Order(park, route, номер, "");
            DoRegisterAction(new AddRouteOrderAction(route, order));
            modified = true;
        }

        private void Narad_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
			bool flag = Narad_Box.SelectedIndex >= 0 && Route_Box.SelectedIndex >= 0;
			Narad_Remove_Button.Enabled = flag;
			Narad_Name_label.Enabled = flag;
			Narad_Name_Box.Enabled = flag;
			Narad_Name_Box.Text = выбранный_наряд.номер;
			Narad_Name_Box.Modified = false;
			Narad_ChangeName_Button.Enabled = false;
			Narad_Park_label.Enabled = flag;
			Narad_Park_Box.Enabled = flag;
			Transport_label.Enabled = flag;
			RollingStockBox.Enabled = flag;
            RebuildNaradParkList();
            Narad_Runs_label.Enabled = flag;
			Narad_Runs_Box.Enabled = flag;
			Narad_Runs_Add_Button.Enabled = flag;
			UpdateNaradControls(flag ? выбранный_наряд : null);
			RollingStockUpdate(выбранный_наряд);
		}

		private void Narad_ChangeName_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Narad_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				выбранный_маршрут.orders[selectedIndex].номер = Narad_Name_Box.Text;
				Narad_Box.Items[selectedIndex] = Narad_Name_Box.Text;
				Narad_Name_Box.Modified = false;
				modified = true;
			}
		}

		private void Narad_Name_Box_ModifiedChanged(object sender, EventArgs e)
		{
			Narad_ChangeName_Button.Enabled = Narad_Name_Box.Modified;
		}

        private void Narad_Park_Box_SelectedIndexChanged(object sender, EventArgs e)
        {
            int idx = Narad_Park_Box.SelectedIndex;
            if (idx >= 0 && idx < _naradParkIndices.Count)
            {
                int real = _naradParkIndices[idx];
                if (real >= 0 && real < мир.парки.Length && Narad_Box.SelectedIndex >= 0 && выбранный_наряд.парк != мир.парки[real])
                {
                    выбранный_наряд.парк = мир.парки[real];
                    modified = true;
                }
            }
        }

		private void Narad_Remove_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Narad_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				DoRegisterAction(new RemoveRouteOrderAction(выбранный_маршрут, selectedIndex));
				modified = true;
			}
		}

        private void Narad_Runs_Add_Button_Click(object sender, EventArgs e)
        {
            Trip trip = new Trip { route = выбранный_маршрут };
            DoRegisterAction(new AddOrderTripAction(выбранный_наряд, trip));
            modified = true;

            // ★ Пересобираем список рейсов наряда и ставим выделение на новый.
            UpdateNaradControls(выбранный_наряд);

            int newIdx = выбранный_наряд.рейсы.Length - 1;
            if (newIdx >= 0 && newIdx < Narad_Runs_Box.Items.Count)
                Narad_Runs_Box.SelectedIndex = newIdx;

            Narad_Runs_Box_SelectedIndexChanged(null, new EventArgs());
            Narad_Runs_Run_Box_SelectedIndexChanged(sender, e);
        }

        private void Narad_Runs_Box_SelectedIndexChanged(object sender, EventArgs e)
        {
            bool flag = Narad_Runs_Box.SelectedIndex >= 0 && Narad_Box.SelectedIndex >= 0 && Route_Box.SelectedIndex >= 0;
            int selectedIndex = Narad_Runs_Box.SelectedIndex;
            Narad_Runs_Remove_Button.Enabled = flag;
            Narad_Runs_Run_label.Enabled = flag;
            Narad_Runs_Run_Box.Enabled = flag;
            Narad_Runs_Run_Box.Items.Clear();
            Narad_Runs_Run_Box.SelectedIndexChanged -= Narad_Runs_Run_Box_SelectedIndexChanged;

            int selectedIndex2 = -1;
            if (flag)
            {
                var narad = выбранный_наряд;
                Trip naradTrip = (narad != null && narad.рейсы != null && selectedIndex < narad.рейсы.Length)
                    ? narad.рейсы[selectedIndex]
                    : null;

                // Сначала ищем совпадение в той же секции, что и inPark у нарядного рейса.
                // Это переживает Clone()/save-load, когда ссылки на pathes не совпадают.
                for (int i = 0; i < выбранный_маршрут.trips.Count; i++)
                {
                    Narad_Runs_Run_Box.Items.Add(Localization.Ui("TripPrefix", "Рейс ", "Trip ") + (i + 1));
                    if (selectedIndex2 < 0 && naradTrip != null
                        && !naradTrip.inPark
                        && выбранный_маршрут.trips[i].pathes == naradTrip.pathes)
                        selectedIndex2 = i;
                }
                for (int j = 0; j < выбранный_маршрут.parkTrips.Count; j++)
                {
                    Narad_Runs_Run_Box.Items.Add(Localization.Ui("DepotTripPrefix", "Парковый рейс ", "Depot trip ") + (j + 1));
                    if (selectedIndex2 < 0 && naradTrip != null
                        && naradTrip.inPark
                        && выбранный_маршрут.parkTrips[j].pathes == naradTrip.pathes)
                        selectedIndex2 = j + выбранный_маршрут.trips.Count;
                }

                // Фолбэк — ищем по pathes в любой секции.
                if (selectedIndex2 < 0 && naradTrip != null)
                {
                    for (int i = 0; i < выбранный_маршрут.trips.Count; i++)
                        if (выбранный_маршрут.trips[i].pathes == naradTrip.pathes)
                        { selectedIndex2 = i; break; }
                    if (selectedIndex2 < 0)
                        for (int j = 0; j < выбранный_маршрут.parkTrips.Count; j++)
                            if (выбранный_маршрут.parkTrips[j].pathes == naradTrip.pathes)
                            { selectedIndex2 = j + выбранный_маршрут.trips.Count; break; }
                }

                if (selectedIndex2 < 0)
                {
                    if (выбранный_маршрут.trips.Count > 0) selectedIndex2 = 0;
                    else if (выбранный_маршрут.parkTrips.Count > 0) selectedIndex2 = выбранный_маршрут.trips.Count;
                }
            }

            Narad_Runs_Run_Box.SelectedIndex = selectedIndex2;
            Narad_Runs_Run_Box.SelectedIndexChanged += Narad_Runs_Run_Box_SelectedIndexChanged;

            Narad_Runs_Time1_label.Enabled = flag;
            Narad_Runs_Time1_Box.Enabled = flag;
            if (flag)
            {
                Narad_Runs_Time1_Box.Time_Seconds = (int)выбранный_наряд.рейсы[selectedIndex].время_отправления;
                Narad_Runs_Time2_Box.Time_Seconds = (int)выбранный_наряд.рейсы[selectedIndex].время_прибытия;
            }
            else
            {
                Narad_Runs_Time1_Box.Time_Seconds = 0;
                Narad_Runs_Time2_Box.Time_Seconds = 0;
            }
            Narad_Runs_Time2_label.Enabled = flag;

        }

        private void Narad_Runs_Remove_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Narad_Runs_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				DoRegisterAction(new RemoveOrderTripAction(выбранный_наряд, selectedIndex));
				modified = true;
			}
		}

        private void Narad_Runs_Run_Box_SelectedIndexChanged(object sender, EventArgs e)
        {
            int selectedIndex = Narad_Runs_Box.SelectedIndex;
            if (selectedIndex < 0) return;

            int runIndex = Narad_Runs_Run_Box.SelectedIndex;
            if (runIndex < 0) return;

            var narad = выбранный_наряд;
            if (narad == null || narad.рейсы == null) return;
            if (selectedIndex >= narad.рейсы.Length) return;

            Trip naradTrip = narad.рейсы[selectedIndex];
            if (naradTrip == null) return;

            int regularCount = выбранный_маршрут.trips.Count;
            if (runIndex < regularCount)
            {
                // Обычный рейс → снимаем «парковость».
                Trip src = выбранный_маршрут.trips[runIndex];
                naradTrip.pathes = src.pathes;
                naradTrip.inPark = false;
                naradTrip.inParkIndex = 0;
            }
            else
            {
                int pi = runIndex - regularCount;
                if (pi >= 0 && pi < выбранный_маршрут.parkTrips.Count)
                {
                    // Парковый рейс → переносим и флаг, и индекс.
                    Trip src = выбранный_маршрут.parkTrips[pi];
                    naradTrip.pathes = src.pathes;
                    naradTrip.inPark = src.inPark;
                    naradTrip.inParkIndex = src.inParkIndex;
                }
            }

            Narad_Runs_Time1_Box_TimeChanged(sender, e);
        }

        private void Narad_Runs_Time1_Box_TimeChanged(object sender, EventArgs e)
		{
			int selectedIndex = Narad_Runs_Box.SelectedIndex;
			if (selectedIndex < 0) return;
			modified = true;
            выбранный_наряд.рейсы[selectedIndex].время_отправления = Narad_Runs_Time1_Box.Time_Seconds;
			if (выбранный_наряд.рейсы[selectedIndex].время_отправления < 10800.0)
				выбранный_наряд.рейсы[selectedIndex].время_отправления += 86400.0;
			double num = 0.0;
			foreach (Trip allTrip in выбранный_маршрут.AllTrips)
			{
				if (allTrip.pathes == выбранный_наряд.рейсы[selectedIndex].pathes)
				{
					num = allTrip.время_прибытия;
					break;
				}
			}
			выбранный_наряд.рейсы[selectedIndex].время_прибытия = выбранный_наряд.рейсы[selectedIndex].время_отправления + num;
			Narad_Runs_Time2_Box.Time_Seconds = (int)выбранный_наряд.рейсы[selectedIndex].время_прибытия;
		}

        private Положение FindTripSpline(DoublePoint cursor, Trip trip, int transport)
        {
            Road last = trip.дорога_прибытия;
            if (last == null)
                return World.NearestSpline(cursor, transport == 0 ? мир.Рельсы : мир.Дороги, editorTolerance: 4);

            // Повторный щелчок по последнему участку снимает его.
            var candidates = new List<Road> { last };
            if (last.следующиеДороги != null)
                foreach (Road road in last.следующиеДороги)
                    if (road != null && IsRoadCompatibleWithTransport(road, transport))
                        candidates.Add(road);
            return World.NearestSpline(cursor, candidates, editorTolerance: 4);
        }

        private void ChangeTripPath(Trip trip, Road[] replacement)
        {
            Route route = выбранный_маршрут;
            int parkIndex = Math.Min(trip.inParkIndex, replacement.Length);
            DoRegisterAction(new ModelChange(delegate {
                var old = trip.pathes;
                int oldIndex = trip.inParkIndex;
                trip.pathes = replacement;
                trip.inParkIndex = parkIndex;
                foreach (var order in route.orders)
                    foreach (var run in order.рейсы)
                        if (run.pathes == old)
                        {
                            run.pathes = replacement;
                            run.inParkIndex = parkIndex;
                        }
                replacement = old;
                parkIndex = oldIndex;
                if (Route_Box.SelectedIndex >= 0 && Route_Runs_Box.SelectedIndex >= 0 && выбранный_рейс == trip)
                {
                    Route_Runs_ToParkIndex_UpDown.Maximum = trip.pathes.Length;
                    Route_Runs_ToParkIndex_UpDown.Value = trip.inParkIndex;
                }
                ОбновитьРаскрашенныеСплайны();
            }));
        }

        private void Route_Add_Button_Click(object sender, EventArgs e)
        {
            string number = (мир.маршруты.Length + 1).ToString();
            DoRegisterAction(new AddRouteAction(new Route(0, number)));
            modified = true;

            // ★ Выделяем только что добавленный маршрут.
            int newIdx = мир.маршруты.Length - 1;
            if (newIdx >= 0 && newIdx < Route_Box.Items.Count)
                Route_Box.SelectedIndex = newIdx;
        }

        private void RouteBoxSelectedIndexChanged(object sender, EventArgs e)
        {
            int idx = Route_Box.SelectedIndex;
            Route route = (idx >= 0
                           && мир != null
                           && мир.маршруты != null
                           && idx < мир.маршруты.Length)
                ? мир.маршруты[idx]
                : null;

            bool flag = route != null;

            Route_Remove_Button.Enabled = flag;
            Route_Name_label.Enabled = flag;
            Route_Name_Box.Enabled = flag;
            Route_Name_Box.Text = flag ? route.number : "";
            Route_Name_Box.Modified = false;
            Route_ChangeName_Button.Enabled = false;
            Route_TransportType_label.Enabled = flag;
            Route_TransportType_Box.Enabled = flag;
            Route_TransportType_Box.SelectedIndex = flag ? route.typeOfTransport : -1;
            Route_Runs_label.Enabled = flag;
            Route_Runs_Box.Enabled = flag;
            Route_Runs_Add_Button.Enabled = flag;
            StopsButton.Enabled = flag;
            Narad_label.Enabled = flag;
            Narad_Box.Enabled = flag;
            Narad_Add_Button.Enabled = flag;

            UpdateRouteControls(route);
            ОбновитьРаскрашенныеСплайны();
        }

        private void RouteChangeNameButtonClick(object sender, EventArgs e)
		{
			int selectedIndex = Route_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				мир.маршруты[selectedIndex].number = Route_Name_Box.Text;
                Route_Box.Items[selectedIndex] = FormatRouteListItem(мир.маршруты[selectedIndex]);
                Route_Name_Box.Modified = false;
				modified = true;
			}
		}

		private void RouteNameBoxModifiedChanged(object sender, EventArgs e)
		{
			Route_ChangeName_Button.Enabled = Route_Name_Box.Modified;
		}

		private void RouteRemoveButtonClick(object sender, EventArgs e)
		{
			int selectedIndex = Route_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				DoRegisterAction(new RemoveRouteAction(selectedIndex));
				modified = true;
			}
		}

        private void RouteRunsAddButtonClick(object sender, EventArgs e)
        {
            int rIdx = Route_Box.SelectedIndex;
            if (rIdx < 0 || мир == null || мир.маршруты == null || rIdx >= мир.маршруты.Length)
                return;

            Route route = мир.маршруты[rIdx];
            Trip trip = new Trip { route = route };
            DoRegisterAction(new AddRouteTripAction(route, trip));
            modified = true;

            UpdateRouteControls(route);

            int newIdx = route.trips.Count - 1;
            if (newIdx >= 0 && newIdx < Route_Runs_Box.Items.Count)
                Route_Runs_Box.SelectedIndex = newIdx;

            Route_Runs_Box_SelectedIndexChanged(null, new EventArgs());
            ОбновитьРаскрашенныеСплайны();
        }

        private void Route_Runs_Box_SelectedIndexChanged(object sender, EventArgs e)
        {
            bool flag = Route_Runs_Box.SelectedIndex >= 0 && Route_Box.SelectedIndex >= 0;
            Route_Runs_Remove_Button.Enabled = flag;
            Route_Runs_Park_Box.Enabled = flag;

            // ★ Программная синхронизация чекбоксов НЕ должна выглядеть как
            //   пользовательская смена типа рейса. Иначе выбор «Паркового рейса»
            //   в списке тут же конвертирует его в обычный.
            _suppressRouteRunsSync = true;
            try
            {
                Route_Runs_Park_Box.Checked =
                    flag && Route_Runs_Box.SelectedIndex >= выбранный_маршрут.trips.Count;

                Route_Runs_ToPark_Box.Enabled = flag && Route_Runs_Park_Box.Checked;
                Route_Runs_ToPark_Box.Checked = flag && выбранный_рейс.inPark;

                Route_Runs_ToParkIndex_label.Enabled = flag && Route_Runs_ToPark_Box.Checked;
                Route_Runs_ToParkIndex_UpDown.Enabled = flag && Route_Runs_ToPark_Box.Checked;
                Route_Runs_ToParkIndex_UpDown.Maximum = (flag
                    ? Math.Max(Route_Runs_ToParkIndex_UpDown.Value, выбранный_рейс.pathes.Length)
                    : 0m);
                Route_Runs_ToParkIndex_UpDown.Value = (flag ? выбранный_рейс.inParkIndex : 0);
                Route_Runs_ToParkIndex_UpDown.Maximum = (flag ? выбранный_рейс.pathes.Length : 0);

                Route_Runs_Time_label.Enabled = flag;
                Route_Runs_Time_Box.Enabled = flag;
                Route_Runs_Time_Box.Time_Seconds = (flag ? ((int)выбранный_рейс.время_прибытия) : 0);
                Route_Runs_ComputeTime_Button.Enabled = flag;
            }
            finally
            {
                _suppressRouteRunsSync = false;
            }

            ОбновитьРаскрашенныеСплайны();
            if (Route_Runs_Show_Button != null)
                Route_Runs_Show_Button.Enabled = flag;
        }

        private void Route_Runs_ComputeTime_Button_Click(object sender, EventArgs e)
        {
            Trip trip = выбранный_рейс;
            if (trip == null)
            {
                MessageBox.Show(this, Localization.Ui("NoTrip", "Рейс не выбран.", "No trip selected."), "Transedit",
                    MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }

            int tt = выбранный_маршрут.typeOfTransport;

            // 1) Трасса должна быть непустой.
            if (trip.pathes == null || trip.pathes.Length == 0)
            {
                MessageBox.Show(this,
                    Localization.Ui("NoPath", "У рейса нет трассы — расчёт времени невозможен.", "Cannot calculate travel time because the trip has no path."),
                    "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }

            // 2) Все сплайны трассы — валидные и совпадают по типу с ПС.
            for (int i = 0; i < trip.pathes.Length; i++)
            {
                Road r = trip.pathes[i];
                if (r == null)
                {
                    MessageBox.Show(this,
                        Localization.Ui("EmptySpline", "Трасса рейса содержит пустой сплайн — расчёт времени невозможен.", "Cannot calculate travel time because the trip contains an empty spline."),
                        "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                    return;
                }
                if (!IsRoadCompatibleWithTransport(r, tt))
                {
                    MessageBox.Show(this,
                        TripTypeError(tt),
                        "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                    return;
                }
            }

            // 3) Остановки рейса: если пусто — пересобираем; если всё ещё пусто — не считаем.
            if (trip.tripStopList == null || trip.tripStopList.Count == 0)
            {
                try { trip.InitTripStopList(); }
                catch (Exception ex)
                { Engine.Logger.Log("Route_Runs_ComputeTime.InitStops", ex.ToString()); }
            }
            if (trip.tripStopList == null || trip.tripStopList.Count == 0)
            {
                MessageBox.Show(this,
                    Localization.Ui("NoStops", "На трассе рейса нет остановок. Добавьте остановки и повторите попытку.", "No stops on this trip. Add stops and try again."),
                    "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }

            // 4) Внутри tripStopList не должно быть null-элементов и остановок без дороги.
            for (int i = 0; i < trip.tripStopList.Count; i++)
            {
                TripStop ts = trip.tripStopList[i];
                if (ts == null || ts.stop == null || ts.stop.road == null)
                {
                    MessageBox.Show(this,
                        string.Format(Localization.Ui("UnlinkedStop", "Остановка № {0} в рейсе не привязана к сплайну. Расчёт времени невозможен.", "Stop {0} on this trip is not linked to a spline. Cannot calculate travel time."), i + 1),
                        "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                    return;
                }
            }

            мир.time = 0.0;
            ComputeTimeDialog dlg;
            try
            {
                dlg = new ComputeTimeDialog(мир, tt, trip, игрок);
            }
            catch (Exception ex)
            {
                Engine.Logger.Log("Route_Runs_ComputeTime.Dialog", ex.ToString());
                MessageBox.Show(this,
                    Localization.Ui("TimeDialogError", "Не удалось открыть диалог расчёта времени.\n", "Could not open the travel time dialog.\n") + ex.Message,
                    "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                return;
            }

            Refresh_Timer.Enabled = false;
            if (dlg.ShowDialog(this) != DialogResult.Cancel)
            {
                trip.время_прибытия = мир.time;
                Route_Runs_Box_SelectedIndexChanged(null, new EventArgs());
                modified = true;
            }
            мир.time = 0.0;
            Refresh_Timer.Enabled = true;
        }

        private void Route_Runs_Park_Box_CheckedChanged(object sender, EventArgs e)
        {
            // ★ Сработало от программной синхронизации при выборе в списке — игнорируем.
            if (_suppressRouteRunsSync) return;

            Trip trip = выбранный_рейс;
            if (trip != null)
            {
                bool @checked = Route_Runs_Park_Box.Checked;
                if (trip.inPark != @checked)
                {
                    DoRegisterAction(new ChangeRouteTripTypeAction(выбранный_маршрут, trip));
                    modified = true;
                }
            }
        }

        private void RouteRunsToParkBoxCheckedChanged(object sender, EventArgs e)
        {
            // ★ Тот же принцип: при выборе рейса мы просто отражаем его inPark
            //   в чекбоксе, а не меняем сам рейс.
            if (_suppressRouteRunsSync) return;

            if (выбранный_рейс != null)
            {
                выбранный_рейс.inPark = Route_Runs_ToPark_Box.Checked;
                Route_Runs_ToParkIndex_label.Enabled =
                    Route_Runs_ToPark_Box.Enabled && Route_Runs_ToPark_Box.Checked;
                Route_Runs_ToParkIndex_UpDown.Enabled =
                    Route_Runs_ToPark_Box.Enabled && Route_Runs_ToPark_Box.Checked;
                ОбновитьРаскрашенныеСплайны();
                modified = true;
            }
        }

        private void Route_Runs_Remove_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Route_Runs_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				DoRegisterAction(new RemoveRouteTripAction(выбранный_маршрут, selectedIndex));
				modified = true;
			}
		}

		private void RouteRunsToParkIndexUpDownValueChanged(object sender, EventArgs e)
		{
			if (_suppressRouteRunsSync || выбранный_рейс == null ||
                выбранный_рейс.inParkIndex == (int)Route_Runs_ToParkIndex_UpDown.Value) return;
            выбранный_рейс.inParkIndex = (int)Route_Runs_ToParkIndex_UpDown.Value;
			ОбновитьРаскрашенныеСплайны();
			modified = true;
		}

		private void RouteShowNaradsBoxCheckedChanged(object sender, EventArgs e)
		{
			narad_panel.Visible = Route_ShowNarads_Box.Checked;
		}

        private void RouteTransportTypeBoxSelectedIndexChanged(object sender, EventArgs e)
        {
            if (Route_TransportType_Box.SelectedIndex >= 0 && Route_Box.SelectedIndex >= 0 &&
                выбранный_маршрут.typeOfTransport != Route_TransportType_Box.SelectedIndex)
            {
                выбранный_маршрут.typeOfTransport = Route_TransportType_Box.SelectedIndex;

                // ★ Обновляем подпись выбранного маршрута в списке ("номер (тип)").
                if (Route_Box.SelectedIndex >= 0)
                    Route_Box.Items[Route_Box.SelectedIndex] = FormatRouteListItem(выбранный_маршрут);

                RollingStockUpdate(выбранный_наряд);

                // ★ Тип ПС сменился — парки в наряде надо перефильтровать.
                RebuildNaradParkList(true);

                modified = true;
            }
        }

        private void Route_Runs_Time_Box_Validated(object sender, EventArgs e)
		{
			if (_suppressRouteRunsSync || выбранный_рейс == null ||
                (int)выбранный_рейс.время_прибытия % 86400 == Route_Runs_Time_Box.Time_Seconds) return;
            выбранный_рейс.время_прибытия = Route_Runs_Time_Box.Time_Seconds;
            modified = true;
		}

		private void RollingStockUpdate(Order наряд)
		{
			RollingStockBox.Items.Clear();
			if (Narad_Box.Items.Count <= 0 || Narad_Box.SelectedIndex < 0) return;
			RollingStockBox.Items.Add(Localization.current_.random ?? "Случайный");
			switch (наряд.маршрут.typeOfTransport)
			{
			case 0:
				foreach (МодельТранспорта item in Модели.Трамваи) RollingStockBox.Items.Add(item.name);
				break;
			case 1:
				foreach (МодельТранспорта item2 in Модели.Троллейбусы) RollingStockBox.Items.Add(item2.name);
				break;
			case 2:
				foreach (МодельТранспорта item3 in Модели.Автобусы) RollingStockBox.Items.Add(item3.name);
				break;
			}
			RollingStockBox.Text = string.IsNullOrEmpty(наряд.transport) || наряд.transport == "Случайный"
                ? (string)RollingStockBox.Items[0] : наряд.transport;
			if (!RollingStockBox.Items.Contains(RollingStockBox.Text))
				RollingStockBox.Text = (string)RollingStockBox.Items[0];
		}

		private void RollingStockBox_SelectionChangeCommitted(object sender, EventArgs e)
		{
			if (Narad_Box.SelectedIndex < 0 || RollingStockBox.SelectedIndex < 0) return;
            string model = RollingStockBox.SelectedIndex == 0 ? "Случайный" : RollingStockBox.Text;
            if (выбранный_наряд.transport == model) return;
            выбранный_наряд.transport = model;
            modified = true;
		}
	}
}
