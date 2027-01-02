using Common;
using Engine;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Trancity
{
	public partial class Editor
	{
		private void UpdateNaradControls(Order наряд)
		{
			Narad_Runs_Box.Items.Clear();
			if (наряд != null)
			{
				for (int i = 0; i < наряд.рейсы.Length; i++)
				{
					int num = i + 1;
					Narad_Runs_Box.Items.Add(Localization.Ui("TripPrefix", "Рейс ", "Trip ") + num);
				}
			}
			Narad_Runs_Box_SelectedIndexChanged(null, new EventArgs());
		}

        private void UpdatePanels()
        {
            UpdateUndoRedoState();

            // Безопасные вызовы
            try { UpdateParksList(); } catch (Exception ex) { Logger.Log("UpdatePanels.UpdateParksList", ex.ToString()); }
            try { UpdateStopsList(); } catch (Exception ex) { Logger.Log("UpdatePanels.UpdateStopsList", ex.ToString()); }

            Route_Box.Items.Clear();
            if (мир != null && мир.маршруты != null)
            {
                foreach (Route route in мир.маршруты) Route_Box.Items.Add(FormatRouteListItem(route));
            }
            RouteBoxSelectedIndexChanged(null, new EventArgs());

            Signals_Box.Items.Clear();
            if (мир != null && мир.сигнальныеСистемы != null)
            {
                for (int j = 1; j < мир.сигнальныеСистемы.Length + 1; j++) Signals_Box.Items.Add(Localization.Ui("System", "Система ", "System ") + j);
            }
            Signals_Box_SelectedIndexChanged(null, new EventArgs());

            Svetofor_Box.Items.Clear();
            if (мир != null && мир.светофорныеСистемы != null)
            {
                for (int k = 1; k < мир.светофорныеСистемы.Length + 1; k++) Svetofor_Box.Items.Add(Localization.Ui("System", "Система ", "System ") + k);
            }
            Svetofor_Box_SelectedIndexChanged(null, new EventArgs());

            LoadModelList(Objects_Box, index: 0, "Objects");
            LoadModelList(Stops_Model_Box, index: 1, "Stops");
            LoadModelList(Svetofor_Model_Box, index: 2, "Svetofors");
            LoadModelList(Signals_Model_Box, index: 3, "Signals");

            if (Stops_Box.SelectedIndex >= 0) SelectModel(Stops_Model_Box, мир.остановки[Stops_Box.SelectedIndex].model);
            Stops_Add_Button.Enabled = Stops_Model_Box.Items.Count > 0;
            Signals_Element_AddSignal_Button.Enabled = Signals_Box.SelectedIndex >= 0 && Signals_Model_Box.Items.Count > 0;
            Svetofor_Svetofor_Add_Button.Enabled = Svetofor_Box.SelectedIndex >= 0 && Svetofor_Model_Box.Items.Count > 0;

            try { UpdateObjectsList(); } catch (Exception ex) { Logger.Log("UpdatePanels.UpdateObjectsList", ex.ToString()); }

            Splines_Models_Box.Items.Clear();
            if (SplineLoader.splines != null)
            {
                foreach (SplineModel spline in SplineLoader.splines) Splines_Models_Box.Items.Add(spline.name);
            }
            splines_aviable = Splines_Models_Box.Items.Count > 0;
            Splines_Models_Box.Enabled = splines_aviable;
            Splines_Models_Box.SelectedIndex = splines_aviable ? 0 : -1;

            try { UpdateSplinesList(); } catch (Exception ex) { Logger.Log("UpdatePanels.UpdateSplinesList", ex.ToString()); }
        }


        private void LoadModelList(ComboBox box, int index, string categoryName)
        {
            box.Items.Clear();
            box.SelectedIndex = -1;

            try
            {
                var objects = ObjectLoader.objects;
                if (objects == null)
                {
                    Logger.Log("Editor.LoadModelList",
                        $"ObjectLoader.objects == null (категория '{categoryName}')");
                    return;
                }
                if (index < 0 || index >= objects.Length)
                {
                    Logger.Log("Editor.LoadModelList",
                        $"ObjectLoader.objects.Length = {objects.Length}, нет индекса {index} ('{categoryName}')");
                    return;
                }
                var list = objects[index];
                if (list == null)
                {
                    Logger.Log("Editor.LoadModelList",
                        $"ObjectLoader.objects[{index}] == null ('{categoryName}')");
                    return;
                }

                int added = 0;
                foreach (ObjectModel item in list)
                {
                    if (item == null) continue;
                    if (string.IsNullOrEmpty(item.name))
                    {
                        Logger.Log("Editor.LoadModelList",
                            $"Модель без имени в категории '{categoryName}'");
                        continue;
                    }
                    box.Items.Add(item.name);
                    added++;
                }
                if (box.Items.Count > 0) box.SelectedIndex = 0;

                Logger.Log("Editor.LoadModelList",
                    $"'{categoryName}': загружено {added} моделей (индекс {index})");
            }
            catch (Exception ex)
            {
                Logger.Log("Editor.LoadModelList",
                    $"Ошибка загрузки категории '{categoryName}' (индекс {index}): {ex}");
            }
        }

        private static string InstanceModelCaption(MeshObject item, string name)
        {
            if (string.IsNullOrEmpty(name)) return "???";
            return item.HasEditorMesh ? name : "??? " + name;
        }

        private string ObjectCaption(int i)
        {
            return Localization.Ui("Object", "Obj", "Obj") + " " + (i + 1) + ", " + InstanceModelCaption(мир.объекты[i], мир.объекты[i].filename);
        }

        private MapGrid objectGrid;

        private List<int> ObjectsNear(DoublePoint cursor)
        {
            if (objectGrid == null)
            {
                var grid = new MapGrid(32);
                for (int i = 0; i < мир.объекты.Count; i++)
                {
                    var item = мир.объекты[i];
                    if (item == null) continue;
                    grid.Add(i, item.position, 4);
                    var sphere = item.bounding_sphere;
                    if (sphere != null) grid.Add(i, sphere.position.XZPoint, Math.Max(4, sphere.radius));
                }
                objectGrid = grid;
            }
            var hits = new List<int>();
            objectGrid.Collect(hits, cursor, 0);
            MapGrid.Unique(hits);
            return hits;
        }

        private void UpdateObjectsList(int start = 0)
        {
            objectGrid = null;
            var box = Objects_Instance_Box;
            box.BeginUpdate();
            try
            {
                if (мир == null || мир.объекты == null) { box.Items.Clear(); return; }
                int count = мир.объекты.Count;
                if (start < 0 || start > box.Items.Count || start > count) start = 0;
                if (start == 0) box.Items.Clear();
                while (box.Items.Count > count) box.Items.RemoveAt(box.Items.Count - 1);
                for (int i = start; i < count; i++)
                {
                    string caption = мир.объекты[i] == null ? "???" : ObjectCaption(i);
                    if (i == box.Items.Count) box.Items.Add(caption);
                    else if (!caption.Equals(box.Items[i])) box.Items[i] = caption;
                }
                if (count > 0) box.SelectedIndex = 0;
            }
            finally { box.EndUpdate(); }
            Check_All_Objects_Boxes();
        }

        private static string SplineCaption(Road item, int number)
        {
            string prefix = item is Рельс ? Localization.Ui("Rail", "Рельс ", "Rail ") : Localization.Ui("Road", "Дорога ", "Road ");
            return prefix + number + ", " + InstanceModelCaption(item, item.name);
        }

        // Rails precede roads in the combo even when appended last in the world.
        private void UpdateSplineTail(Road[] changed, bool append)
        {
            var box = Splines_Instance_Box;
            int railCount = мир.Рельсы.Length;
            int roadCount = мир.Дороги.Length;
            if (box.Items.Count != railCount + roadCount + (append ? -changed.Length : changed.Length))
            {
                UpdateSplinesList();
                return;
            }
            int railsChanged = 0;
            foreach (var item in changed) if (item is Рельс) railsChanged++;
            int roadsChanged = changed.Length - railsChanged;
            box.BeginUpdate();
            try
            {
                if (append)
                {
                    for (int i = railCount - railsChanged; i < railCount; i++)
                        box.Items.Insert(i, SplineCaption(мир.Рельсы[i], i + 1));
                    for (int i = roadCount - roadsChanged; i < roadCount; i++)
                        box.Items.Add(SplineCaption(мир.Дороги[i], i + 1));
                }
                else
                {
                    for (int i = 0; i < roadsChanged; i++) box.Items.RemoveAt(box.Items.Count - 1);
                    for (int i = 0; i < railsChanged; i++) box.Items.RemoveAt(railCount);
                }
                if (box.Items.Count > 0) box.SelectedIndex = 0;
            }
            finally { box.EndUpdate(); }
            Check_All_Splines_Boxes();
        }

        private void UpdateSplinesList()
        {
            var box = Splines_Instance_Box;
            box.BeginUpdate();
            try
            {
                if (мир == null) { box.Items.Clear(); return; }
                var rails = мир.Рельсы;
                var roads = мир.Дороги;
                box.Items.Clear();
                for (int i = 0; i < rails.Length; i++) box.Items.Add(SplineCaption(rails[i], i + 1));
                for (int i = 0; i < roads.Length; i++) box.Items.Add(SplineCaption(roads[i], i + 1));
                if (box.Items.Count > 0) box.SelectedIndex = 0;
            }
            finally { box.EndUpdate(); }
            Check_All_Splines_Boxes();
        }

        private static string StopCaption(Stop stop)
        {
            return stop.название + " (" + InstanceModelCaption(stop, stop.model?.name) + ")";
        }

        private static string SignalCaption(BaseSignal signal, string fallback, int number)
        {
            return (string.IsNullOrEmpty(signal.model?.name) ? fallback : signal.model.name) + " " + number;
        }

        private static string ContactCaption(int index, bool negative)
        {
            return Localization.Ui("Contact", "Контакт ", "Contact ") + (index + 1) + (negative ? " (−)" : " (+)");
        }

        private void UpdateStopsList()
        {
            Stops_Box.Items.Clear();

            if (мир == null) return;
            if (мир.остановки != null)
            {
                foreach (Stop item in мир.остановки) Stops_Box.Items.Add(StopCaption(item));

            }
            if (Stops_Box.Items.Count > 0) Stops_Box.SelectedIndex = 0;
            else Check_All_Stops_Boxes();
        }

        private void UpdateRouteControls(Route маршрут)
		{
			Route_Runs_Box.Items.Clear();
			if (маршрут != null)
			{
				for (int i = 0; i < маршрут.trips.Count; i++)
				{
					int num = i + 1;
					if (Route_Runs_Box != null) Route_Runs_Box.Items.Add(Localization.Ui("TripPrefix", "Рейс ", "Trip ") + num);
				}
				for (int j = 0; j < маршрут.parkTrips.Count; j++)
				{
					int num2 = j + 1;
					if (Route_Runs_Box != null) Route_Runs_Box.Items.Add(Localization.Ui("DepotTripPrefix", "Парковый рейс ", "Depot trip ") + num2);
				}
				if (Route_Runs_Box.Items.Count > 0) Route_Runs_Box.SelectedIndex = 0;
			}
			Route_Runs_Box_SelectedIndexChanged(null, new EventArgs());
			Narad_Box.Items.Clear();
			if (маршрут != null)
				for (int k = 0; k < маршрут.orders.Length; k++) Narad_Box.Items.Add(маршрут.orders[k].номер);
			Narad_Box_SelectedIndexChanged(null, new EventArgs());
		}

		private void UpdateSignalsControls(Сигнальная_система система)
		{
			Signals_Element_Box.Items.Clear();
			if (система != null)
			{
				for (int i = 0; i < система.vsignals.Count; i++) Signals_Element_Box.Items.Add(SignalCaption(система.vsignals[i], Localization.Ui("Signal", "Сигнал", "Signal"), i + 1));
				for (int j = 0; j < система.элементы.Count; j++) Signals_Element_Box.Items.Add(ContactCaption(j, система.элементы[j].минус));
				if (система.элементы.Count > 0) Signals_Element_Box.SelectedIndex = система.vsignals.Count;
			}
			Signals_Element_Box_SelectedIndexChanged(null, new EventArgs());
		}

		private void UpdateSvetoforControls(Светофорная_система система)
		{
			Svetofor_Element_Box.Items.Clear();
			if (система != null)
			{
				for (int i = 0; i < система.светофоры.Count; i++)
				{
					int num = i + 1;
					Svetofor_Element_Box.Items.Add(SignalCaption(система.светофоры[i], Localization.Ui("Light", "Светофор", "Traffic light"), num));
				}
				for (int j = 0; j < система.светофорные_сигналы.Count; j++)
				{
					int num2 = j + 1;
					Svetofor_Element_Box.Items.Add(Localization.Ui("SignalNumber", "Сигнал ", "Signal ") + num2);
				}
				if (система.светофорные_сигналы.Count > 0) Svetofor_Element_Box.SelectedIndex = система.светофоры.Count;
			}
			Svetofor_Element_Box_SelectedIndexChanged(null, new EventArgs());
		}

        private void UpdateParksList()
        {
            Park_Box.Items.Clear();
            if (мир == null) return;
            Парк[] парки = мир.парки;
            if (парки != null)
            {
                foreach (Парк парк in парки) Park_Box.Items.Add(парк.название);
            }
            if (Park_Box.Items.Count > 0) Park_Box.SelectedIndex = 0;
            else Check_All_Park_Boxes();

            RebuildNaradParkList();
        }

        /// <summary>
        /// Короткое локализованное имя типа транспорта — те же ключи, что
        /// в Options.cs → FormatStopType: stop_trams / stop_trol / stop_auto.
        /// </summary>
        private string GetRouteTypeSuffix(int typeOfTransport)
        {
            switch (typeOfTransport)
            {
                case 0: return Localization.current_.stop_trams ?? "трам";
                case 1: return Localization.current_.stop_trol ?? "тролл";
                case 2: return Localization.current_.stop_auto ?? "авт";
                default: return "?";
            }
        }

        /// <summary>
        /// Строка для ComboBox маршрутов: "номер (тип)".
        /// </summary>
        private string FormatRouteListItem(Route route)
        {
            if (route == null) return "";
            string suffix = GetRouteTypeSuffix(route.typeOfTransport);
            return (string.IsNullOrEmpty(route.number) ? "" : route.number) + " (" + suffix + ")";
        }

        /// <summary>
        /// Есть ли в парке хотя бы один путь (стоянки / выезд / въезд) нужного типа.
        /// Трамвай (0) — рельс; троллейбус (1) / автобус (2) — дорога.
        /// </summary>
        private static bool ParkSuitableForTransport(Парк park, int typeOfTransport)
        {
            if (park == null) return false;
            bool wantRail = (typeOfTransport == 0);
            bool hasAnyPath = false;

            if (park.пути_стоянки != null)
                for (int i = 0; i < park.пути_стоянки.Length; i++)
                {
                    Road r = park.пути_стоянки[i];
                    if (r == null) continue;
                    hasAnyPath = true;
                    if (wantRail && r is Рельс) return true;
                    if (!wantRail && !(r is Рельс)) return true;
                }

            if (park.выезд != null)
            {
                hasAnyPath = true;
                if (wantRail && park.выезд is Рельс) return true;
                if (!wantRail && !(park.выезд is Рельс)) return true;
            }
            if (park.въезд != null)
            {
                hasAnyPath = true;
                if (wantRail && park.въезд is Рельс) return true;
                if (!wantRail && !(park.въезд is Рельс)) return true;
            }

            // ★ Пустой парк — считаем подходящим: пользователь его только создал
            //   и ещё не назначил ни одного пути.
            if (!hasAnyPath) return true;

            return false;
        }

        /// <summary>
        /// Пересобирает список парков в Narad_Park_Box, оставляя только
        /// подходящие по типу транспорта выбранного маршрута, и синхронизирует
        /// выбранный_наряд.парк с тем, что реально показано в combo.
        /// </summary>
        private void RebuildNaradParkList(bool changeType = false)
        {
            if (Narad_Park_Box == null || мир == null || мир.парки == null) return;

            Парк currentPark = (выбранный_наряд != null) ? выбранный_наряд.парк : null;
            // ★ Безопасно: если Route_Box пуст или индекс вне массива, tt = 0.
            int tt = 0;
            int rIdx = Route_Box != null ? Route_Box.SelectedIndex : -1;
            if (rIdx >= 0 && мир.маршруты != null && rIdx < мир.маршруты.Length)
                tt = мир.маршруты[rIdx].typeOfTransport;

            Narad_Park_Box.SelectedIndexChanged -= Narad_Park_Box_SelectedIndexChanged;
            try
            {
                Narad_Park_Box.Items.Clear();
                _naradParkIndices.Clear();

                for (int i = 0; i < мир.парки.Length; i++)
                {
                    if (!ParkSuitableForTransport(мир.парки[i], tt)) continue;
                    Narad_Park_Box.Items.Add(мир.парки[i].название);
                    _naradParkIndices.Add(i);
                }

                // ★ Fallback: если подходящих нет — показываем все, чтобы поле не пустовало.
                if (_naradParkIndices.Count == 0)
                {
                    for (int i = 0; i < мир.парки.Length; i++)
                    {
                        Narad_Park_Box.Items.Add(мир.парки[i].название);
                        _naradParkIndices.Add(i);
                    }
                }

                int currentReal = мир.Найти_индекс(currentPark);
                int newIndex = _naradParkIndices.IndexOf(currentReal);
                if (changeType && newIndex < 0 && _naradParkIndices.Count > 0) newIndex = 0;
                Narad_Park_Box.SelectedIndex = newIndex;

                if (changeType && Narad_Box.SelectedIndex >= 0 && newIndex >= 0)
                    выбранный_наряд.парк = мир.парки[_naradParkIndices[newIndex]];
            }
            finally
            {
                Narad_Park_Box.SelectedIndexChanged += Narad_Park_Box_SelectedIndexChanged;
            }
        }

        private BaseSignal selectedSignal;

        private void UpdateSignalHighlight()
        {
            if (selectedSignal != null) selectedSignal.EditorSelected = false;
            selectedSignal = null;
            int i = Signals_Element_Box.SelectedIndex;
            int j = Svetofor_Element_Box.SelectedIndex;
            if (Signals_Button.Pushed && Signals_Box.SelectedIndex >= 0 && i >= 0 && i < выбранная_сигнальная_система.vsignals.Count)
                selectedSignal = выбранная_сигнальная_система.vsignals[i];
            else if (Svetofor_Button.Pushed && Svetofor_Box.SelectedIndex >= 0 && j >= 0 && j < выбранная_светофорная_система.светофоры.Count)
                selectedSignal = выбранная_светофорная_система.светофоры[j];
            if (selectedSignal != null) selectedSignal.EditorSelected = true;
        }

        private void ОбновитьРаскрашенныеСплайны()
		{
            UpdateSignalHighlight();
            if (мир == null || мир.ВсеДороги == null) return;
            if (раскрашены_рельсы)
            {
                foreach (Road дорога in мир.ВсеДороги)
                {
                    if (дорога == null) continue;
                    дорога.DrawOnTop = false;
                    дорога.Color = 0;
                }
                раскрашены_рельсы = false;
            }
            try
			{
				if (Rail_Button.Pushed && Splines_Instance_Box.SelectedIndex >= 0 && time_color > 0.0)
				{
					if (Splines_Instance_Box.SelectedIndex < мир.Рельсы.Length) мир.Рельсы[Splines_Instance_Box.SelectedIndex].Color = 255;
					else мир.Дороги[Splines_Instance_Box.SelectedIndex - мир.Рельсы.Length].Color = 255;
					раскрашены_рельсы = true;
				}
				if (Park_Button.Pushed && Park_Box.SelectedIndex >= 0)
				{
					Парк парк = мир.парки[Park_Box.SelectedIndex];
					if (парк.въезд != null) парк.въезд.Color = 65280;
					if (парк.выезд != null) парк.выезд.Color = 16711680;
					Road[] всеДороги = парк.пути_стоянки;
					for (int i = 0; i < всеДороги.Length; i++) всеДороги[i].Color = 255;
					раскрашены_рельсы = true;
				}
				if (Stops_Button.Pushed && Stops_Box.SelectedIndex >= 0)
				{
					var stop = мир.остановки[Stops_Box.SelectedIndex];
                    if (stop.road != null) stop.road.HighlightSpline();
                    if (stop.частьПути != null)
                        foreach (var road in stop.частьПути)
                            if (road != null) road.HighlightSpline();
                    раскрашены_рельсы = true;
				}
                if (Route_Button.Pushed && Route_Box.SelectedIndex >= 0 && Route_Runs_Box.SelectedIndex >= 0)
                {
                    Trip trip = выбранный_рейс;
                    if (trip != null && trip.pathes != null)
                    {
                        for (int j = 0; j < trip.pathes.Length; j++)
                        {
                            if (trip.pathes[j] == null) continue;
                        trip.pathes[j].DrawOnTop = true;
                        if (j == 0) trip.pathes[j].Color = 16711680;
                            else if (j == trip.pathes.Length - 1) trip.pathes[j].Color = 65280;   // конец — зелёный
                            else if (trip.inPark && j >= trip.inParkIndex) trip.pathes[j].Color = 16776960;  // парковая часть — жёлтый
                    else trip.pathes[j].HighlightSpline();
                        }
                        раскрашены_рельсы = true;
                    }
                }
                if (Signals_Button.Pushed && Signals_Box.SelectedIndex >= 0)
                {
                    var system = выбранная_сигнальная_система;
                    int contact = Signals_Element_Box.SelectedIndex - system.vsignals.Count;
                    if (contact >= 0 && contact < system.элементы.Count && system.элементы[contact].дорога != null)
                    {
                        system.элементы[contact].дорога.HighlightSpline();
                        раскрашены_рельсы = true;
                    }
                }
                if (Svetofor_Button.Pushed && Svetofor_Box.SelectedIndex >= 0 && Svetofor_Element_Box.SelectedIndex >= 0 && Svetofor_Element_Box.SelectedIndex >= выбранная_светофорная_система.светофоры.Count)
				{
					int index = Svetofor_Element_Box.SelectedIndex - выбранная_светофорная_система.светофоры.Count;
					if (выбранная_светофорная_система.светофорные_сигналы[index].дорога != null)
						выбранная_светофорная_система.светофорные_сигналы[index].дорога.HighlightSpline();
					раскрашены_рельсы = true;
				}
            }
			catch (Exception ex)
			{
				Engine.Logger.Log("Editor.ОбновитьРаскрашенныеСплайны", ex.ToString());
			}
		}
	}
}
