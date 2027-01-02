using Common;
using Engine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using System.Xml;

namespace Trancity
{
	public static class Localization
	{
		public static ПсевдоЛокализация current_;

        internal static string Hud(string key, string ru, string en)
        {
            string value;
            if (current_.HudStrings != null && current_.HudStrings.TryGetValue(key, out value)) return value;
            return string.Equals(current_.name, "English", StringComparison.OrdinalIgnoreCase) ? en : ru;
        }

        internal static string Ui(string key, string ru, string en)
        {
            string value;
            if (current_.UiStrings != null && current_.UiStrings.TryGetValue(key, out value)) return value;
            return string.Equals(current_.name, "English", StringComparison.OrdinalIgnoreCase) ? en : ru;
        }

		public static readonly List<ПсевдоЛокализация> localizations;

        static Localization()
        {
            localizations = new List<ПсевдоЛокализация>();

            // ★ 1. Инициализируем current_ по умолчанию, чтобы не было null при отсутствии файлов
            current_ = new ПсевдоЛокализация();
            current_.controllist = new List<TextListStruct>();
            current_.menulist = new List<TextListStruct>();
            current_.tipslist = new List<TextListStruct>();
            current_.ControlActions = new Dictionary<string, string>();

            string text = Application.StartupPath + "\\Data\\Localization\\";
            if (!Directory.Exists(text))
            {
                Logger.Log("Localization", "Directory " + text + " not found!");
                return;
            }
            string[] files = Directory.GetFiles(text);
            foreach (string text2 in files)
            {
                if (!string.Equals(Path.GetExtension(text2), ".xml", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                try
                {
                    XmlDocument xmlDocument = Xml.TryOpenDocument(text2);
                    if (xmlDocument == null)
                    {
                        Logger.Log("Localization", "Cannot read XML: " + text2);
                        continue;
                    }

                    // ★ 2. Безопасный поиск корня
                    XmlElement root = xmlDocument.DocumentElement;
                    if (root == null) continue;
                    XmlElement xmlElement = root.Name == "Localization" ? root : root["Localization"];
                    if (xmlElement == null)
                    {
                        Logger.Log("Localization", "Missing Localization section: " + text2);
                        continue;
                    }

                    ПсевдоЛокализация item = new ПсевдоЛокализация
                    {
                        name = Path.GetFileNameWithoutExtension(text2),
                        controllist = new List<TextListStruct>(),
                        menulist = new List<TextListStruct>(),
                        tipslist = new List<TextListStruct>(),
                        ControlActions = new Dictionary<string, string>()
                    };

                    item.UiStrings = new Dictionary<string, string>();
                    item.HudStrings = new Dictionary<string, string>();
                    // Старые файлы содержат все строки в Interface. Новые разделы имеют приоритет.
                    foreach (string section in new[] { "Interface", "CommonText", "OptionsText", "CityFiles",
                        "ZipArchive", "EditorText", "EditorHints", "EditorMessages", "StopBoard", "NetworkText", "StartupText", "GameDebug", "GameHUD" })
                    {
                        XmlElement group = xmlElement[section];
                        if (group == null) continue;
                        foreach (XmlNode node in group.ChildNodes)
                        {
                            if (!(node is XmlElement)) continue;
                            bool hud = section == "GameHUD" || section == "GameDebug" || (section == "Interface" &&
                                node.Name.StartsWith("Hud", StringComparison.Ordinal));
                            var target = hud ? item.HudStrings : item.UiStrings;
                            target[node.Name] = node.InnerText;
                        }
                    }

                    // ★ 3. Если секции нет — создаем пустую заглушку
                    XmlElement xmlElement2 = xmlElement["Reserve"] ?? xmlDocument.CreateElement("Reserve");
                    XmlElement xmlElement3 = xmlElement["Messages"] ?? xmlDocument.CreateElement("Messages");

                    XmlElement xmlElement5 = xmlElement["Menu_Editor"];
                    XmlElement xmlElement6 = xmlElement["Tips"];
                    XmlElement xmlElement7 = xmlElement["General"] ?? xmlDocument.CreateElement("General");
                    XmlElement xmlElement8 = xmlElement["Tramway"] ?? xmlDocument.CreateElement("Tramway");
                    XmlElement xmlElement9 = xmlElement["Trolleybus"] ?? xmlDocument.CreateElement("Trolleybus");
                    XmlElement xmlElement10 = xmlElement["Bus"] ?? xmlDocument.CreateElement("Bus");

                    XmlElement controlsEl = xmlElement["Controls"] ?? xmlDocument.CreateElement("Controls");
                    XmlElement GameMenu = xmlElement["GameMenu"] ?? xmlDocument.CreateElement("GameMenu");

                    // --- Заполнение Reserve ---
                    item.windowed = Xml.GetString(xmlElement2["Windowed"], "в окне");
                    item.empty = Xml.GetString(xmlElement2["Empty"], "Нет");
                    item.random = Xml.GetString(xmlElement2["Random"], "Случайный");
                    item.random_tram = Xml.GetString(xmlElement2["Random_tram"], "Случайный трамвай");
                    item.random_trol = Xml.GetString(xmlElement2["Random_trol"], "Случайный троллейбус");
                    item.random_bus = Xml.GetString(xmlElement2["Random_bus"], "Случайный автобус");

                    // --- Заполнение General ---
                    item.name_game = System.Text.RegularExpressions.Regex.Replace(
                        Xml.GetString(xmlElement7["Name_game"], "Trancity"),
                        @"(?i)\b(64x|32x|86x|x64|x86)\s*$", System.IntPtr.Size == 8 ? "x64" : "x86");
                    item.load_city_title = Xml.GetString(xmlElement7["Load_city_title"], "Загружается карта");
                    item.name_editor = Xml.GetString(xmlElement7["Name_editor"], "Transedit");

                    // --- Сеть ---
                    item.net_status_empty = Xml.GetString(xmlElement2["Network_status_empty"], "Игр в сети не найдено. Убедитесь, что хост запущен и в одной подсети.");
                    item.net_status_found = Xml.GetString(xmlElement2["Network_status_found"], "Найдено игр:");
                    item.net_target = Xml.GetString(xmlElement2["Network_target"], "Цель:");
                    item.net_ip_required = Xml.GetString(xmlElement2["Network_ip_required"], "Укажите IP хоста или выберите игру из списка.");
                    item.net_default_name = Xml.GetString(xmlElement2["Network_default_name"], "Player");

                    item.rename_player_prompt = Xml.GetString(xmlElement2["Rename_player_prompt"], "Новое имя игрока");
                    item.rename_player_title = Xml.GetString(xmlElement2["Rename_player_title"], "Переименовать игрока");

                    item.Transport = Xml.GetString(xmlElement2["Transport"], "Транспорт");
                    item.Stops_spisok = Xml.GetString(xmlElement2["Stops_spisok"], "Остановки");
                    item.by_coordinates = Xml.GetString(xmlElement2["By_coordinates"], "по координатам");
                    item.stop_trams = Xml.GetString(xmlElement2["Stop_trams"], "трам");
                    item.stop_trol = Xml.GetString(xmlElement2["Stop_trol"], "тролл");
                    item.stop_auto = Xml.GetString(xmlElement2["Stop_auto"], "авт");
                    item.shtangi_loosed = Xml.GetString(xmlElement2["Shtangi_loosed"], "штанги слетели!");
                    item.of = Xml.GetString(xmlElement2["Of"], "из");
                    item.edit = Xml.GetString(xmlElement2["Edit"], "Настроить...");
                    item.load_city = Xml.GetString(xmlElement2["Load_city"], "Загрузка города...");
                    item.load_models = Xml.GetString(xmlElement2["Load_models"], "Загрузка моделей...");
                    item.load_shaders = Xml.GetString(xmlElement2["Load_shaders"], "Загрузка шейдеров...");
                    item.load_objects = Xml.GetString(xmlElement2["Load_objects"], "Загрузка объектов...");
                    item.load_stops = Xml.GetString(xmlElement2["Load_stops"], "Загрузка остановок...");
                    item.load_sounds = Xml.GetString(xmlElement2["Load_sounds"], "Загрузка звуков...");
                    item.save_city = Xml.GetString(xmlElement2["Save_city"], "Сохранене города...");
                    item.skybox_off = Xml.GetString(xmlElement2["Skybox_off"], "Не рисовать");
                    item.skybox_default = Xml.GetString(xmlElement2["Skybox_default"], "Стандартный");
                    item.sound = Xml.GetString(xmlElement2["Sound"], "Звук");
                    item.skybox = Xml.GetString(xmlElement2["Skybox"], "Скайбокс");
                    item.control_settings = Xml.GetString(xmlElement2["Control_settings"], "Управление");
                    item.Hint_select = Xml.GetString(xmlElement2["Hint_select"], "Игрок {0}. Выберите действие...");
                    item.Hint_select_action = Xml.GetString(xmlElement2["Hint_select_action"], "Сначала выберите действие.");
                    item.Hint_press_key = Xml.GetString(xmlElement2["Hint_press_key"], "Нажмите нужную клавишу...");
                    item.Hint_press_btn = Xml.GetString(xmlElement2["Hint_press_btn"], "Нажмите кнопку...");
                    item.Hint_key_unsupported = Xml.GetString(xmlElement2["Hint_key_unsupported"], "Эта клавиша не поддерживается...");
                    item.Hint_no_joystick = Xml.GetString(xmlElement2["Hint_no_joystick"], "Джойстик не найден...");
                    item.Axis_not_assigned = Xml.GetString(xmlElement2["Axis_not_assigned"], "— не назначена —");
                    XmlElement controlsForm = xmlElement["ControlForms"] ?? xmlDocument.CreateElement("ControlForms");
                    item.AxisInvert_Label = Xml.GetString(controlsForm["AxisInvert_Label"] ?? xmlElement2["AxisInvert_Label"], "Инвертировать");

                    item.Player_word = Xml.GetString(xmlElement2["Player_word"], "Игрок");
                    item.Tab_Keyboard = Xml.GetString(controlsForm["Tab_Keyboard"] ?? xmlElement2["Tab_Keyboard"], "Клавиатура");
                    item.Tab_Joystick = Xml.GetString(controlsForm["Tab_Joystick"] ?? xmlElement2["Tab_Joystick"], "Джойстик / Руль");
                    item.ActionColumn = Xml.GetString(controlsForm["ActionColumn"] ?? xmlElement2["ActionColumn"], "Действие");
                    item.KeyColumn = Xml.GetString(controlsForm["KeyColumn"] ?? xmlElement2["KeyColumn"], "Клавиша");
                    item.JoyBtnColumn = Xml.GetString(controlsForm["JoyBtnColumn"] ?? xmlElement2["JoyBtnColumn"], "Кнопка");
                    item.Axes_Group = Xml.GetString(controlsForm["Axes_Group"] ?? xmlElement2["Axes_Group"], "Оси (руль / педали)");
                    item.AxisSteer_Label = Xml.GetString(controlsForm["AxisSteer_Label"] ?? xmlElement2["AxisSteer_Label"], "Руль:");
                    item.AxisThrottle_Label = Xml.GetString(controlsForm["AxisThrottle_Label"] ?? xmlElement2["AxisThrottle_Label"], "Газ:");
                    item.AxisBrake_Label = Xml.GetString(controlsForm["AxisBrake_Label"] ?? xmlElement2["AxisBrake_Label"], "Тормоз:");
                    item.Assign_Button = Xml.GetString(controlsForm["Assign_Button"] ?? xmlElement2["Assign_Button"], "Назначить клавишу");
                    item.AssignJoy_Button = Xml.GetString(controlsForm["AssignJoy_Button"] ?? xmlElement2["AssignJoy_Button"], "Назначить кнопку");
                    item.Defaults_Button = Xml.GetString(controlsForm["Defaults_Button"] ?? xmlElement2["Defaults_Button"], "По умолчанию");
                    item.Reset_Button = Xml.GetString(controlsForm["Reset_Button"] ?? xmlElement2["Reset_Button"], "Отменить");
                    item.Save_Button = Xml.GetString(controlsForm["Save_Button"] ?? xmlElement2["Save_Button"], "Сохранить");
                    item.Close_Button = Xml.GetString(controlsForm["Close_Button"] ?? xmlElement2["Close_Button"], "Закрыть");

                    // --- Messages ---
                    item.joints_begin_end = Xml.GetString(xmlElement3["Joints_no_begin_no_end"]);
                    item.joints_begin = Xml.GetString(xmlElement3["Joints_no_begin"]);
                    item.joints_end = Xml.GetString(xmlElement3["Joints_no_end"]);
                    item.joints_checked = Xml.GetString(xmlElement3["Joints_checked"]);
                    item.routes_computed = Xml.GetString(xmlElement3["Routes_already_computed"]);
                    item.route_failed = Xml.GetString(xmlElement3["Route_failed"]);
                    item.save_quit = Xml.GetString(xmlElement3["Save_city_quit"]);
                    item.save_run = Xml.GetString(xmlElement3["Save_city_run"]);
                    item.save_only = Xml.GetString(xmlElement3["Save_city"]);
                    item.save_failed = Xml.GetString(xmlElement3["Save_city_failed"]);
                    item.min_radius = Xml.GetString(xmlElement3["Min_curve_radius"]);
                    item.no_curves = Xml.GetString(xmlElement3["Curve_not_found"]);
                    item.Current_city_not_found = Xml.GetString(xmlElement3["Current_city_not_found"], "Текущий город не найден!\nНажмите OK и выберите другой город.");

                    // --- GameMenu ---
                    item.Menu_Continue = Xml.GetString(GameMenu["Menu_Continue"], "Continue");
                    item.Menu_Settings = Xml.GetString(GameMenu["Menu_Settings"], "Settings");
                    item.Menu_Exit = Xml.GetString(GameMenu["Menu_Exit"], "Exit");
                    item.Menu_Graphics = Xml.GetString(GameMenu["Menu_Graphics"], "GRAPHICS");
                    item.Menu_DistPlus = Xml.GetString(GameMenu["Menu_DistPlus"], "Draw Distance +");
                    item.Menu_DistMinus = Xml.GetString(GameMenu["Menu_DistMinus"], "Draw Distance -");
                    item.Menu_ResetDist = Xml.GetString(GameMenu["Menu_ResetDist"], "Reset Distance");
                    item.Menu_FovPlus = Xml.GetString(GameMenu["Menu_FovPlus"], "FOV +");
                    item.Menu_FovMinus = Xml.GetString(GameMenu["Menu_FovMinus"], "FOV -");
                    item.Menu_ResetFov = Xml.GetString(GameMenu["Menu_ResetFov"], "Reset FOV");
                    item.Menu_ToggleLOD = Xml.GetString(GameMenu["Menu_ToggleLOD"], "Toggle LOD");
                    item.Menu_TimeSpeed = Xml.GetString(GameMenu["Menu_TimeSpeed"], "TIME & SPEED");
                    item.Menu_TimePlus = Xml.GetString(GameMenu["Menu_TimePlus"], "Time +1 Hour");
                    item.Menu_TimeMinus = Xml.GetString(GameMenu["Menu_TimeMinus"], "Time -1 Hour");
                    item.Menu_SpeedToggle = Xml.GetString(GameMenu["Menu_SpeedToggle"], "Speed ×1–×5");
                    item.Menu_CurrentTime = Xml.GetString(GameMenu["Menu_CurrentTime"], "Current Time:");
                    item.Menu_Controls = Xml.GetString(GameMenu["Menu_Controls"], "CONTROLS");
                    item.Menu_ExpSteering = Xml.GetString(GameMenu["Menu_ExpSteering"], "Exp. Steering");
                    item.Menu_Back = Xml.GetString(GameMenu["Menu_Back"], "Back");
                    item.Menu_DistLabel = Xml.GetString(GameMenu["Menu_DistLabel"], "Dist:");
                    item.Menu_FovLabel = Xml.GetString(GameMenu["Menu_FovLabel"], "FOV:");
                    item.Menu_VolumeUp = Xml.GetString(GameMenu["Menu_VolumeUp"], "Volume +");
                    item.Menu_VolumeDown = Xml.GetString(GameMenu["Menu_VolumeDown"], "Volume -");
                    item.Menu_VolumeReset = Xml.GetString(GameMenu["Menu_VolumeReset"], "Reset to 80%");
                    item.Menu_LodLabel = Xml.GetString(GameMenu["Menu_LodLabel"], "LOD:");
                    item.Menu_SpeedLabel = Xml.GetString(GameMenu["Menu_SpeedLabel"], "Speed:");
                    item.Menu_ExpSteerLabel = Xml.GetString(GameMenu["Menu_ExpSteerLabel"], "Exp. Steer:");
                    item.Menu_LodOn = Xml.GetString(GameMenu["Menu_LodOn"], "ON");
                    item.Menu_LodOff = Xml.GetString(GameMenu["Menu_LodOff"], "OFF");
                    item.Menu_SteerOn = Xml.GetString(GameMenu["Menu_SteerOn"], "ON");
                    item.Menu_SteerOff = Xml.GetString(GameMenu["Menu_SteerOff"], "OFF");

                    // --- Controls ---
                    if (controlsEl != null)
                    {
                        foreach (XmlElement actionNode in controlsEl.ChildNodes)
                        {
                            item.ControlActions[actionNode.Name] = actionNode.InnerText;
                        }
                    }

                    // --- Формы, меню редактора и подсказки ---
                    foreach (string section in new[] { "Forms", "OptionsForms", "DeviceForms", "ControlForms", "EditorForms" })
                    {
                        XmlElement group = xmlElement[section];
                        if (group == null) continue;
                        foreach (XmlNode child in group.ChildNodes)
                            if (child is XmlElement)
                                item.controllist.Add(new TextListStruct { name = child.Name, text = child.InnerText });
                    }
                    if (xmlElement5 != null)
                    {
                        foreach (XmlElement childNode2 in xmlElement5.ChildNodes)
                        {
                            item.menulist.Add(new TextListStruct { name = childNode2.Name, text = childNode2.InnerText });
                        }
                    }
                    if (xmlElement6 != null)
                    {
                        foreach (XmlElement childNode3 in xmlElement6.ChildNodes)
                        {
                            item.tipslist.Add(new TextListStruct { name = childNode3.Name, text = childNode3.InnerText });
                        }
                    }

                    // --- Дополнительные поля General ---
                    item.ctrl_a = Xml.GetString(xmlElement7["Control_auto"], "автоматическое");
                    item.ctrl_s = Xml.GetString(xmlElement7["Control_semiauto"], "полуавтоматическое");
                    item.ctrl_m = Xml.GetString(xmlElement7["Control_manual"], "ручное");
                    item.ctrl_pos = Xml.GetString(xmlElement7["Controller_position"], "Позиция контроллера");
                    item.reverse = Xml.GetString(xmlElement7["Reverse"], "Реверсор");
                    item.parking_brake = Xml.GetString(xmlElement7["Parking_brake"], "Стояночный тормоз");
                    item.speed = Xml.GetString(xmlElement7["Speed"], "Скорость");
                    item.speed_km = Xml.GetString(xmlElement7["Speed_kmh"], "км/ч");
                    item.route = Xml.GetString(xmlElement7["Route"], "Маршрут");
                    item.order = Xml.GetString(xmlElement7["Order"], "Наряд");
                    item.route_in_park = Xml.GetString(xmlElement7["To_park"], "в парк");
                    item.nr = Xml.GetString(xmlElement7["Next_road"], "Далее по маршруту");
                    item.nr_pryamo = Xml.GetString(xmlElement7["Nr_forward"], "прямо");
                    item.nr_right = Xml.GetString(xmlElement7["Nr_right"], "направо");
                    item.nr_left = Xml.GetString(xmlElement7["Nr_left"], "налево");
                    item.departure_time = Xml.GetString(xmlElement7["Departure_time"], "Время отправления");
                    item.arrival_time = Xml.GetString(xmlElement7["Arrival_time"], "Время прибытия");
                    item.sterling = Xml.GetString(xmlElement7["Steering"], "Руль");
                    item.ster_l = Xml.GetString(xmlElement7["Steering_left"], "влево");
                    item.ster_r = Xml.GetString(xmlElement7["Steering_right"], "вправо");
                    item.forward = Xml.GetString(xmlElement7["Forward"], "вперёд");
                    item.back = Xml.GetString(xmlElement7["Back"], "назад");
                    item.enable = Xml.GetString(xmlElement7["Enabled"], "включен");
                    item.disable = Xml.GetString(xmlElement7["Disabled"], "выключен");

                    item.tram = Xml.GetString(xmlElement8["Tramway"], "Трамвай");
                    item.tram_control = Xml.GetString(xmlElement8["Control"], "Управление трамваем");
                    item.tk_on = Xml.GetString(xmlElement8["Pantograph_raised"], "Токоприёмник поднят");
                    item.tk_off = Xml.GetString(xmlElement8["Pantograph_omitted"], "Токоприёмник опущен");

                    item.trol = Xml.GetString(xmlElement9["Trolleybus"], "Троллейбус");
                    item.trol_control = Xml.GetString(xmlElement9["Control"], "Управление троллейбусом");
                    item.st_on = Xml.GetString(xmlElement9["Shtangi_raised"], "Токоприёмники подняты");
                    item.st_off = Xml.GetString(xmlElement9["Shtangi_omitted"], "Токоприёмники опущены");
                    item.air_brake = Xml.GetString(xmlElement9["Air_brake"], "Пневматический тормоз");
                    item.ax = Xml.GetString(xmlElement9["Standalone_motion"], "Автономный ход");
                    item.ax_power = Xml.GetString(xmlElement9["Battery_power"], "Заряд аккумуляторов");

                    item.engine = Xml.GetString(xmlElement10["Engine"], "Двигатель");
                    item.bus_control = Xml.GetString(xmlElement10["Control"], "Управление автобусом");
                    item.gmod = Xml.GetString(xmlElement10["Gearbox_mode"], "Режим КПП");
                    item.cur_pos = Xml.GetString(xmlElement10["Current_gear"], "Текущая передача");
                    item.pedal_pos = Xml.GetString(xmlElement10["Pedals_position"], "Положение педалей");
                    item.gas = Xml.GetString(xmlElement10["Gas"], "Газ");
                    item.brake = Xml.GetString(xmlElement10["Brake"], "Тормоз");

                    localizations.Add(item);
                    Logger.Log("Localization", "Loaded " + item.name);
                }
                catch (Exception exception)
                {
                    Logger.LogException(exception, "Localization");
                    Logger.Log("Localization", "Error in file " + text2);
                }
            }
            // ★ Если current_ никто не выбрал, ставим первый доступный
            if (localizations.Count > 0 && string.IsNullOrEmpty(current_.name))
            {
                current_ = localizations[0];
            }
        }

        /// <summary>
        /// ★ Устанавливает current_ по имени языка. Используется при прямом
        ///   запуске (-play / -editor), когда Options пропускается и
        ///   Lang_BoxSelectedIndexChanged не вызывается.
        /// Возвращает true, если язык найден и применён.
        /// </summary>
        public static bool ApplyLanguageByName(string name)
        {
            // ★ Если файлов нет, инициализируем пустыми списками, чтобы не было NullReference
            if (localizations == null || localizations.Count == 0)
            {
                current_ = new ПсевдоЛокализация();
                current_.controllist = new List<TextListStruct>();
                current_.menulist = new List<TextListStruct>();
                current_.tipslist = new List<TextListStruct>();
                current_.ControlActions = new Dictionary<string, string>();
                return false;
            }

            if (!string.IsNullOrEmpty(name))
            {
                for (int i = 0; i < localizations.Count; i++)
                {
                    if (localizations[i].name == name)
                    {
                        current_ = localizations[i];
                        return true;
                    }
                }
            }

            current_ = localizations[0];
            return false;
        }

        /// <summary>
        /// Пытается определить язык операционной системы и сопоставить его
        /// с именами файлов локализации.
        /// Охватывает весь мир, где эксплуатируется трамвай или троллейбус.
        /// </summary>
        public static string DetectSystemLanguage()
        {
            try
            {
                string sysLang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLower();
                string sysLangFull = System.Globalization.CultureInfo.CurrentUICulture.EnglishName.ToLower();
                string sysLangNative = System.Globalization.CultureInfo.CurrentUICulture.NativeName.ToLower();

                // ★ Словарь: Код языка -> Массив возможных имен файлов
                var langMap = new System.Collections.Generic.Dictionary<string, string[]>
                {
                    // ==========================================================
                    // СНГ и постсоветское пространство (Трамвай + Троллейбус)
                    // ==========================================================
                    { "ru", new[] { "russian", "русский" } },
                    { "uk", new[] { "ukrainian", "українська", "украинский" } },
                    { "be", new[] { "belarusian", "беларуская", "белорусский" } },
                    { "kk", new[] { "kazakh", "қазақша", "казахский" } },
                    { "uz", new[] { "uzbek", "o'zbek", "узбекский" } },
                    { "az", new[] { "azerbaijani", "azərbaycan", "азербайджанский" } },
                    { "hy", new[] { "armenian", "հայերեն", "армянский" } },
                    { "ka", new[] { "georgian", "ქართული", "грузинский" } },
                    { "ky", new[] { "kyrgyz", "кыргызча", "киргизский" } },
                    { "tg", new[] { "tajik", "тоҷикӣ", "таджикский" } },
                    { "ro", new[] { "romanian", "moldovan", "română", "молдавский", "румынский" } },

                    // ==========================================================
                    // Восточная Европа (Трамвай + Троллейбус)
                    // ==========================================================
                    { "pl", new[] { "polish", "polski", "польский" } },
                    { "cs", new[] { "czech", "čeština", "чешский" } },
                    { "sk", new[] { "slovak", "slovenčina", "словацкий" } },
                    { "hu", new[] { "hungarian", "magyar", "венгерский" } },
                    { "bg", new[] { "bulgarian", "български", "болгарский" } },
                    { "sr", new[] { "serbian", "српски", "сербский" } },
                    { "hr", new[] { "croatian", "hrvatski", "хорватский" } },
                    { "sl", new[] { "slovenian", "slovenščina", "словенский" } },
                    { "bs", new[] { "bosnian", "bosanski", "боснийский" } },
                    { "lt", new[] { "lithuanian", "lietuvių", "литовский" } },
                    { "lv", new[] { "latvian", "latviešu", "латышский" } },
                    { "et", new[] { "estonian", "eesti", "эстонский" } },

                    // ==========================================================
                    // Западная и Северная Европа (Трамвай + Троллейбус)
                    // ==========================================================
                    { "en", new[] { "english", "английский" } },
                    { "de", new[] { "german", "deutsch", "немецкий" } },
                    { "fr", new[] { "french", "français", "французский" } },
                    { "es", new[] { "spanish", "español", "испанский" } },
                    { "pt", new[] { "portuguese", "português", "португальский" } },
                    { "it", new[] { "italian", "italiano", "итальянский" } },
                    { "nl", new[] { "dutch", "nederlands", "голландский" } },
                    { "sv", new[] { "swedish", "svenska", "шведский" } },
                    { "fi", new[] { "finnish", "suomi", "финский" } },
                    { "no", new[] { "norwegian", "norsk", "норвежский" } },
                    { "da", new[] { "danish", "dansk", "датский" } },
                    { "is", new[] { "icelandic", "íslenska", "исландский" } },
                    { "ga", new[] { "irish", "gaeilge", "ирландский" } },

                    // ==========================================================
                    // Азия и Ближний Восток (Трамвай + Троллейбус)
                    // ==========================================================
                    { "tr", new[] { "turkish", "türkçe", "турецкий" } },
                    { "zh", new[] { "chinese", "中文", "китайский" } },
                    { "ja", new[] { "japanese", "日本語", "японский" } },
                    { "ko", new[] { "korean", "한국어", "корейский" } },
                    { "hi", new[] { "hindi", "हिन्दी", "хинди" } },
                    { "fa", new[] { "persian", "فارسی", "персидский" } },
                    { "ar", new[] { "arabic", "العربية", "арабский" } },
                    { "he", new[] { "hebrew", "עברית", "иврит" } },
                    { "id", new[] { "indonesian", "bahasa indonesia", "индонезийский" } },
                    { "ms", new[] { "malay", "bahasa melayu", "малайский" } },
                    { "th", new[] { "thai", "ไทย", "тайский" } },
                    { "vi", new[] { "vietnamese", "tiếng việt", "вьетнамский" } },

                    // ==========================================================
                    // Америка (Трамвай + Троллейбус)
                    // ==========================================================
                    { "es", new[] { "spanish", "español", "испанский" } }, // Мексика, Аргентина, Чили, Колумбия и др.
                    { "pt", new[] { "portuguese", "português", "португальский" } }, // Бразилия
                    { "en", new[] { "english", "английский" } }, // США, Канада
                    { "fr", new[] { "french", "français", "французский" } }, // Канада (Квебек)

                    // ==========================================================
                    // Африка (Трамвай + Троллейбус)
                    // ==========================================================
                    { "ar", new[] { "arabic", "العربية", "арабский" } }, // Египет, Марокко, Алжир, Тунис
                    { "fr", new[] { "french", "français", "французский" } }, // Марокко, Алжир, Тунис
                    { "am", new[] { "amharic", "አማርኛ", "амхарский" } }, // Эфиопия
                    { "en", new[] { "english", "английский" } }, // ЮАР, Нигерия, Кения
                    { "af", new[] { "afrikaans", "африкаанс" } }, // ЮАР

                    // ==========================================================
                    // Океания (Трамвай)
                    // ==========================================================
                    { "en", new[] { "english", "английский" } }, // Австралия, Новая Зеландия
                };

                // ★ 1. Ищем совпадение по коду языка
                if (langMap.ContainsKey(sysLang))
                {
                    string[] possibleNames = langMap[sysLang];
                    foreach (var loc in localizations)
                    {
                        if (string.IsNullOrEmpty(loc.name)) continue;
                        string locName = loc.name.ToLower();

                        // Прямое совпадение (ru.xml)
                        if (locName == sysLang) return loc.name;

                        // Совпадение по имени (Russian.xml, русский.xml)
                        foreach (string pName in possibleNames)
                        {
                            if (locName == pName || locName.Contains(pName))
                                return loc.name;
                        }
                    }
                }

                // ★ 2. Нечеткий поиск по полному имени, если код не помог
                foreach (var loc in localizations)
                {
                    if (string.IsNullOrEmpty(loc.name)) continue;
                    string locName = loc.name.ToLower();

                    if (sysLangFull.Contains(locName) ||
                        sysLangNative.Contains(locName) ||
                        locName.Contains(sysLang))
                    {
                        return loc.name;
                    }
                }
            }
            catch { }

            return null;
        }

        public static void ApplyLocalization(Control basecontrol)
        {
            if (basecontrol == null) return;

            // ★ current_ — это struct; при прямом запуске редактора без Options
            //   у него все поля = null. Защищаемся от этого.
            if (current_.controllist != null)
            {
                foreach (TextListStruct item in current_.controllist)
                {
                    if (string.IsNullOrEmpty(item.name)) continue;

                    foreach (Control item2 in MyGUI.FindControl(basecontrol, item.name))
                    {
                        if (item2 != null) item2.Text = item.text;
                    }
                }
            }

            Form form = basecontrol as Form;
            if (form == null || form.Menu == null) return;

            if (current_.menulist != null)
            {
                foreach (TextListStruct item3 in current_.menulist)
                {
                    if (string.IsNullOrEmpty(item3.name)) continue;

                    foreach (MenuItem item4 in MyGUI.FindMenuItems(form.Menu, item3.name))
                    {
                        if (item4 != null) item4.Text = item3.text;
                    }
                }
            }
        }

        public static void ApplyLocalizationToolBar(ToolBar toolbar)
        {
            if (toolbar == null) return;
            if (current_.tipslist == null) return;

            foreach (TextListStruct item in current_.tipslist)
            {
                if (string.IsNullOrEmpty(item.name)) continue;

                foreach (ToolBarButton button in toolbar.Buttons)
                {
                    if (button != null && button.Name == item.name)
                    {
                        button.ToolTipText = item.text;
                    }
                }
            }
        }
    }
}
