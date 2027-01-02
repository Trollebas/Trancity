using System.Windows.Forms;
using Common;

namespace Trancity
{
    public partial class Editor
    {
        private ToolTip editorHints;

        private void Hint(string text, params Control[] targets)
        {
            foreach (Control target in targets)
            {
                editorHints.SetToolTip(target, text);
                // В TimeBox мышь находится над вложенным полем ввода.
                if (target is TimeBox || target is NumericUpDown)
                    foreach (Control child in target.Controls) editorHints.SetToolTip(child, text);
            }
        }

        private void ApplyEditorHints()
        {
            toolBar.ShowToolTips = !KeyBindings.DisableTooltips;
            if (editorHints == null)
                editorHints = new ToolTip(components) { InitialDelay = 500, ReshowDelay = 150, AutoPopDelay = 12000 };
            editorHints.Active = !KeyBindings.DisableTooltips;

            editorHints.SetToolTip(Spline_Select_mode_Box, Localization.Ui("HintDeleteSpline", "При включении щелчок по сплайну удаляет его. Снимите галочку для выбора.", "When checked, clicking a spline deletes it. Clear this box to select splines."));
            editorHints.SetToolTip(Stops_Multi_Spline_Box, Localization.Ui("HintStopPath", "Щёлкайте по сплайнам в порядке движения. Повторный щелчок снимает привязку.", "Click splines in travel order. Click a linked spline again to unlink it."));
            editorHints.SetToolTip(changeObject, Localization.Ui("HintReplaceObject", "Заменяет выбранный экземпляр моделью из верхнего списка. Положение и угол сохраняются.", "Replace the selected instance with the model from the top list, keeping its position and rotation."));
            editorHints.SetToolTip(changeLight, Localization.Ui("HintReplaceLight", "Стрелки, которых нет у новой модели, будут сброшены. Отмена вернёт их.", "Arrows unavailable on the new model are cleared. Undo restores them."));
            editorHints.SetToolTip(changeStop, Localization.Ui("HintReplaceStop", "Меняет модель остановки, сохраняя её название и привязки к сплайнам.", "Change the stop model while keeping its name and spline links."));
            Hint(Localization.Ui("HintStopTypes", "Отметьте виды транспорта, для которых эта остановка входит в рейс. Можно выбрать несколько.", "Select which vehicle types serve this stop. You can select more than one."), TypeOfTransportBox, BusBox, TrolleybusBox, TramwayBox);
            Hint(Localization.Ui("HintDepot", "Выберите парк. На верхней панели задайте въезд, выезд и пути стоянки, щёлкая по сплайнам.", "Select a depot. Use the toolbar to mark entrance, exit and parking tracks by clicking splines."), Park_Box, Park_label, Park_Add_Button);
            Hint(Localization.Ui("HintRouteType", "Вид транспорта определяет, какие остановки учитываются на маршруте и какие парки доступны для наряда.", "The vehicle type determines which stops the route serves and which depots are available for its duties."), Route_TransportType_Box, Route_TransportType_label);
            Hint(Localization.Ui("HintRun", "Добавьте рейс и выбирайте сплайны по ходу движения. Клавиша Z продлит путь до развилки.", "Add a trip and click splines in travel order. Press Z to extend the path to the next junction."), Route_Runs_Add_Button, Route_Runs_Box, Route_Runs_label);
            Hint(Localization.Ui("HintDepotRun", "Отметьте для рейса из парка или в парк. Для возврата дополнительно включите «В парк».", "Check for trips from or to the depot. For a return trip, also select the depot return option."), Route_Runs_Park_Box);
            Hint(Localization.Ui("HintDepotIndex", "Укажите номер сплайна, с которого начинается путь в парк.", "Enter the index of the first spline leading to the depot."), Route_Runs_ToParkIndex_label, Route_Runs_ToParkIndex_UpDown);
            Hint(Localization.Ui("HintShowTrip", "Перемещает камеру к началу выбранной трассы и подсвечивает её на карте.", "Centers the view on the start of the selected trip and highlights its path on the map."), Route_Runs_Show_Button);
            Hint(Localization.Ui("HintTripStops", "Открывает список остановок выбранного рейса для редактирования. Дважды щёлкните по остановке, чтобы увидеть её на карте.", "Opens the stop list for the selected trip so you can edit it. Double-click a stop to see it on the map."), StopsButton);
            Hint(Localization.Ui("HintDuration", "Рассчитайте длительность рейса по пути или задайте её вручную. От неё зависит время прибытия в наряде.", "Calculate the trip duration from its path or enter it manually. It determines arrival times on the duty."), Route_Runs_ComputeTime_Button, Route_Runs_Time_Box, Route_Runs_Time_label);
            Hint(Localization.Ui("HintDuty", "Наряд задаёт расписание одной машины. Выберите парк приписки и добавьте рейсы по порядку.", "A duty schedules one vehicle. Select its home depot and add trips in order."), Route_ShowNarads_Box, Narad_Add_Button, Narad_Box, Narad_label);
            Hint(Localization.Ui("HintHome", "Выберите парк, откуда машина выйдет на линию. Проверьте соответствие вида транспорта маршруту.", "Choose the depot dispatching this vehicle. Check that the vehicle type matches the route."), Narad_Park_Box, Narad_Park_label);
            Hint(Localization.Ui("HintDutyTrip", "Добавьте строку в расписание, выберите рейс маршрута и задайте отправление.", "Add a schedule entry, choose a trip on this route and set its departure time."), Narad_Runs_Add_Button, Narad_Runs_Run_Box, Narad_Runs_Run_label);
            Hint(Localization.Ui("HintDepart", "Задайте время отправления по игровым часам. Прибытие пересчитается автоматически.", "Enter the departure time on the game clock. Arrival is recalculated automatically."), Narad_Runs_Time1_Box, Narad_Runs_Time1_label);
            Hint(Localization.Ui("HintArrive", "Время прибытия равно времени отправления плюс длительность выбранного рейса.", "Arrival equals departure plus the selected trip duration."), Narad_Runs_Time2_Box, Narad_Runs_Time2_label);
            Hint(Localization.Ui("HintBlock", "Для одного трамвая на участке задайте порог 1. Поставьте сигнал перед входом, контакт «+» на входе и «−» на выходе.", "To allow one tram at a time, set the threshold to 1. Place a signal before the section, a + contact at entry and a − contact at exit."), Signals_Box, Signals_label, Signals_Add_Button);
            Hint(Localization.Ui("HintBlockSignal", "Выберите модель и щёлкните по рельсу перед входным контактом. Цвет сигнала зависит от счётчика этой системы.", "Choose a model and click the track before the entry contact. The system counter controls the signal colour."), Signals_Element_AddSignal_Button, Signals_Model_Box);
            Hint(Localization.Ui("HintBlockCount", "При достижении порога включается красный. Когда счётчик снова ниже порога, включается зелёный. Таймера нет.", "The signal is red at or above the threshold and green below it. There is no timer."), Signals_Bound_label, Signals_Bound_UpDown);
            Hint(Localization.Ui("HintBlockContact", "На входе оставьте галочку снятой (+1). На выходе включите её (−1), чтобы освободить участок после проезда.", "Leave unchecked at entry (+1). Check at exit (−1) to release the section when the tram passes."), Signals_Element_AddContact_Button, Signals_Element_Minus_Box);
            Hint(Localization.Ui("HintPhase", "Объедините в систему светофоры с общей фазой. Для поперечной дороги создайте другую систему с тем же циклом и сдвигом зелёного.", "Group lights that turn green together. For cross traffic, use another system with the same cycle and a different green offset."), Svetofor_Box, Svetofor_label, Svetofor_Add_Button);
            Hint(Localization.Ui("HintHours", "Слева задайте начало работы, справа окончание. Вне этого интервала мигает жёлтый.", "Enter operating hours, start on the left and end on the right. Outside these hours yellow flashes."), Svetofor_Work_label);
            Hint(Localization.Ui("HintStart", "Начало работы по игровым часам. От него отсчитываются циклы светофора.", "Game time when operation starts. Cycles are counted from this time."), Svetofor_Begin_Box);
            Hint(Localization.Ui("HintEnd", "Время перехода на мигающий жёлтый по игровым часам.", "Game time when the lights switch to flashing yellow."), Svetofor_End_Box);
            Hint(Localization.Ui("HintCycle", "Длительность полного цикла. При 00:01:00 зелёный включается раз в минуту.", "Length of one complete cycle. With 00:01:00, green begins once per minute."), Svetofor_Cycle_Box, Svetofor_Cycle_label);
            Hint(Localization.Ui("HintGreen", "Слева укажите задержку от начала цикла до зелёного, справа длительность зелёного.", "Left field sets the green offset from cycle start. Right field sets how long green lasts."), Svetofor_Green_label);
            Hint(Localization.Ui("HintOffset", "При 00:00:20 зелёный включится через 20 секунд после начала каждого цикла.", "With 00:00:20, green starts 20 seconds into each cycle."), Svetofor_ToGreen_Box);
            Hint(Localization.Ui("HintLength", "Сколько длится зелёный. При 00:00:16 он горит 16 секунд, включая мигание.", "How long green lasts. With 00:00:16, it lasts 16 seconds including flashing."), Svetofor_OfGreen_Box);
            Hint(Localization.Ui("HintLight", "Установите видимый светофор у дороги. Для остановки ботов добавьте сигнал на сплайн подхода.", "Place the visible traffic light beside the road. Add a signal on the approach spline to stop bots."), Svetofor_Svetofor_Add_Button, Svetofor_Model_Box);
            Hint(Localization.Ui("HintMarker", "Поставьте точку остановки ботов на их сплайне примерно за 5 м до светофора. Повторите для каждого направления.", "Place a stop marker on the bots’ approach spline about 5 m before the light. Repeat for each direction."), Svetofor_Signal_Add_Button);
            Hint(Localization.Ui("HintArrows", "Выберите стрелку модели для соответствующего цвета. Если стрелка не нужна, выберите «Нет».", "Select the model arrow shown for this colour. Choose None to hide it."), Svetofor_Svetofor_ArrowGreen_Box, Svetofor_Svetofor_ArrowYellow_Box, Svetofor_Svetofor_ArrowRed_Box);
            Hint(Localization.Ui("HintReturnTrip", "Включите для рейса с табличкой «В ПАРК». Укажите сплайн начала возврата.", "Show the depot destination on this trip. Specify where the return path starts."), Route_Runs_ToPark_Box);
            Ugol.Text = Localization.Ui("AngleLabel", "Угол: ", "Angle: ") + "0°";
            Maschtab.Text = Localization.Ui("ScaleLabel", "Масштаб: ", "Zoom: ") + MyDirect3D.масштаб.ToString("0.0");
        }
    }
}
