using Common;
using SlimDX.DirectInput;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace Trancity
{
    public class UserControlForm : Form
    {
        private string[] _playerNames;
        private IContainer components;

        // Селектор игрока
        private Label  Player_Label;
        private ComboBox Player_Box;

        // Табы
        private TabControl Tab_Main;
        private TabPage    Tab_Keyboard;
        private TabPage    Tab_Joystick;

        // Вкладка «Клавиатура»
        private ListView KeysListView;
        private ColumnHeader ActionColumn;
        private ColumnHeader KeyColumn;

        // Вкладка «Джойстик»
        private ListView JoyListView;
        private ColumnHeader JoyActionColumn;
        private ColumnHeader JoyBtnColumn;
        private GroupBox Axes_Group;
        private Label AxisSteer_Label, AxisThrottle_Label, AxisBrake_Label;
        private ComboBox AxisSteer_Box, AxisThrottle_Box, AxisBrake_Box;
        private CheckBox AxisSteer_Inv, AxisThrottle_Inv, AxisBrake_Inv;

        // Общие
        private Label  Hint_Label;
        private Button Assign_Button;      // назначить клавишу
        private readonly CheckBox disableTooltips = new CheckBox { Left = 12, Top = 525, AutoSize = true };
        private ToolTip bindingHints;
        private readonly CheckBox disableZipConfirmation = new CheckBox { Left = 12, Top = 548, AutoSize = true };
        private readonly Button clearBinding = new Button { Left = 456, Top = 448, Width = 156, Height = 30 };
        private readonly Button clearBoth = new Button { Left = 456, Top = 484, Width = 156, Height = 30 };
        private Button AssignJoy_Button;   // назначить кнопку джойстика
        private Button Defaults_Button;
        private Button Reset_Button;
        private Button Save_Button;
        private Button Close_Button;

        // Состояние
        private int _playerCount;
        private int _currentPlayer;
        private PlayerBindings[] _snapshot;

        private bool _captureKey;
        private bool _captureJoy;
        private int  _captureIndex = -1;

        private Timer   _joyTimer;
        private bool[]  _prevJoyButtons;

        private static readonly string[] AxisNames =
        {
            "X", "Y", "Z", "RotationX", "RotationY", "RotationZ",
            "Slider 0", "Slider 1", "— не назначена —"
        };

        // ★ Словарь связывает хардкод из KeyBindings с тегами в XML
        private static readonly Dictionary<string, string> _actionXmlKeys = new Dictionary<string, string>
        {
            { "Автоматический режим", "AutoMode" },
            { "Ручной режим", "ManualMode" },
            { "Питание (вкл/выкл)", "Power" },
            { "Двери водителя", "DriverDoors" },
            { "Все двери", "AllDoors" },
            { "Возврат на дорогу", "ReturnToRoad" },
            { "Стояночный тормоз", "StandBrake" },
            { "Фары", "Headlights" },
            { "Токоприёмник", "Pantograph" },
            { "Реверсор", "Reverser" },
            { "Контроллер: вверх", "ControllerUp" },
            { "Контроллер: вниз", "ControllerDown" },
            { "Аварийная сигнализация", "Hazard" },
            { "Ход", "Throttle" },
            { "Тормоз", "Brake" },
            
            // ★ ТОЧНО КАК В KeyBindings.cs (с ошибками в регистре и пробелах)
            { "ПоВЫШЕние позиции передачи АКП", "GearUp" },
            { "ПоНИЖЕниепозиции передачи АКП", "GearDown" },

            { "Поворотник налево", "TurnLeft" },
            { "Поворотник направо", "TurnRight" },
            { "Влево", "Left" },
            { "Вправо", "Right" },
            
            // ★ "АХ" написано кириллицей
            { "АХ (аккумулятор)", "Battery" },
            // ★ В коде написано "Выбег", а не "Выбор"
            { "Выбег", "Neutral" },

            { "Вид сверху", "TopView" },
            { "Открепиться от ТС", "Detach" },
            { "Показать HUD ТС", "ShowVehicleHUD" },
            { "Показать часы", "ShowClock" },
            { "Отладка", "Debug" },
            { "Обводка текста HUD", "HUDOutline" },
            { "Скриншот", "Screenshot" },
            { "Свет: ярче", "LightUp" },
            { "Свет: темнее", "LightDown" },
            
            // ★ Привязки для джойстика (без клавиатуры)
            { "Джойстик: привязка к ТС", "JoystickAttach" },
            { "Джойстик: модификатор обзора", "JoystickLookModifier" },
            { "Джойстик: активировать обзор", "JoystickLookActivate" }
        };

        public UserControlForm() : this(0, new string[] { "Игрок 1" }) { }

        internal readonly ComboBox DeviceBox = new ComboBox { Left = 282, Top = 9, Width = 330, DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Guid[] _devices;
        private Guid[] _originalDevices;
        private bool _loadingAxes;
        private DirectInput _input;
        private Joystick _joystick;
        private int _retryAt;
        private readonly Label[] _levels = new Label[3];

        public UserControlForm(int playerIndex, string[] playerNames, Guid[] devices = null)
        {
            InitializeComponent();
            Localization.ApplyLocalization(this);
            this.Text = Localization.current_.control_settings ?? "Управление";

            // ★ РУЧНАЯ ЛОКАЛИЗАЦИЯ ЭЛЕМЕНТОВ УПРАВЛЕНИЯ
            Player_Label.Text = (Localization.current_.Player_word ?? "Игрок") + ":";

            Tab_Keyboard.Text = Localization.current_.Tab_Keyboard ?? "Клавиатура";
            Tab_Joystick.Text = Localization.current_.Tab_Joystick ?? "Джойстик / Руль";

            // Заголовки таблиц
            ActionColumn.Text = Localization.current_.ActionColumn ?? "Действие";
            KeyColumn.Text = Localization.current_.KeyColumn ?? "Клавиша";
            JoyActionColumn.Text = Localization.current_.ActionColumn ?? "Действие";
            JoyBtnColumn.Text = Localization.current_.JoyBtnColumn ?? "Кнопка";

            // Группа осей
            Axes_Group.Text = Localization.current_.Axes_Group ?? "Оси (руль / педали)";
            AxisSteer_Label.Text = Localization.current_.AxisSteer_Label ?? "Руль:";
            AxisThrottle_Label.Text = Localization.current_.AxisThrottle_Label ?? "Газ:";
            AxisBrake_Label.Text = Localization.current_.AxisBrake_Label ?? "Тормоз:";

            // Кнопки
            clearBinding.Text = Localization.Ui("ClearBinding", "Снять назначение", "Clear binding");
            clearBoth.Text = Localization.Ui("ClearBoth", "Снять оба назначения", "Clear both bindings");
            clearBinding.Click += delegate { ClearSelected(false); };
            clearBoth.Click += delegate { ClearSelected(true); };
            Controls.Add(clearBinding);
            Controls.Add(clearBoth);
            Assign_Button.Text = Localization.current_.Assign_Button ?? "Назначить клавишу";
            AssignJoy_Button.Text = Localization.current_.AssignJoy_Button ?? "Назначить кнопку";
            Defaults_Button.Text = Localization.current_.Defaults_Button ?? "По умолчанию";
            Reset_Button.Text = Localization.current_.Reset_Button ?? "Отменить";
            Save_Button.Text = Localization.current_.Save_Button ?? "Сохранить";
            Close_Button.Text = Localization.current_.Close_Button ?? "Закрыть";




            _playerNames = playerNames;
            if (_playerNames == null || _playerNames.Length == 0)
                _playerNames = new string[] { "Игрок 1" };

            _playerCount = Math.Max(1, _playerNames.Length);
            _devices = devices ?? new Guid[_playerCount];
            PlayerBindingsStore.EnsureCount(_playerCount);
            KeyBindings.Load();
            disableTooltips.Text = Localization.Ui("DisableTooltips", "Отключить всплывающие подсказки в меню и редакторе", "Disable tooltips in menus and the editor");
            disableTooltips.Checked = KeyBindings.DisableTooltips;
            Controls.Add(disableTooltips);
            disableZipConfirmation.Text = Localization.Ui("DisableZipConfirmation", "Не спрашивать о загрузке карты из ZIP при запуске", "Skip ZIP map confirmation at startup");
            disableZipConfirmation.Checked = KeyBindings.DisableZipConfirmation;
            Controls.Add(disableZipConfirmation);
            bindingHints = new ToolTip(components) { Active = !disableTooltips.Checked, AutoPopDelay = 12000 };
            bindingHints.SetToolTip(clearBinding, Localization.Ui("HintClearBinding", "Удаляет назначение на текущей вкладке. На другой вкладке оно сохранится.", "Clears the selected binding on this tab. The binding on the other tab stays unchanged."));
            bindingHints.SetToolTip(clearBoth, Localization.Ui("HintClearBoth", "Снимает и клавишу, и кнопку руля или джойстика для выбранного действия.", "Clears both the keyboard key and the wheel or joystick button for the selected action."));
            disableTooltips.CheckedChanged += delegate { bindingHints.Active = !disableTooltips.Checked; };
            Controls.Add(DeviceBox);
            DeviceBox.SelectionChangeCommitted += delegate {
                int index = DeviceBox.SelectedIndex;
                if (index < 0) return;
                _devices[_currentPlayer] = MyDirectInput.DeviceGuids[index];
                ReleaseJoystick();
                UpdateHint();
            };
            Tab_Main.SelectedIndexChanged += delegate { ReleaseJoystick(); UpdateHint(); UpdateAssignmentButtons(); };
            DeviceBox.SelectedIndexChanged += delegate { UpdateAssignmentButtons(); };
            KeysListView.SelectedIndexChanged += delegate { UpdateAssignmentButtons(); };
            JoyListView.SelectedIndexChanged += delegate { UpdateAssignmentButtons(); };
            Shown += delegate { UpdateAssignmentButtons(); };
            UpdateAssignmentButtons();
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i] = new Label { Left = 455, Top = 23 + 30 * i, Width = 110 };
                Axes_Group.Controls.Add(_levels[i]);
            }

            Snapshot();

            Player_Box.Items.Clear();
            string defaultPrefix = Localization.current_.Player_word ?? "Игрок";
            for (int i = 0; i < _playerCount; i++)
            {
                string nm = _playerNames[i];
                // Если имя дефолтное, переводим его (например, "Игрок 1" -> "Player 1")
                if (string.IsNullOrEmpty(nm) || nm == "Игрок " + (i + 1) || nm == "Player " + (i + 1))
                    nm = defaultPrefix + " " + (i + 1);

                Player_Box.Items.Add(nm);
            }

            _currentPlayer = (playerIndex >= 0 && playerIndex < _playerCount) ? playerIndex : 0;
            Player_Box.SelectedIndex = _currentPlayer;

            // Таймер опроса джойстика
            _joyTimer = new Timer { Interval = 30 };
            _joyTimer.Tick += JoyTimer_Tick;
            _joyTimer.Start();

            RefreshLists();
            UpdateAxesControls();
            UpdateHint();
            Hint_Label.Invalidate();
        }

        // ---------------- снапшот ----------------

        private void Snapshot()
        {
            _originalDevices = (Guid[])_devices.Clone();
            _snapshot = new PlayerBindings[_playerCount];
            for (int p = 0; p < _playerCount; p++)
                _snapshot[p] = PlayerBindingsStore.Get(p).Clone();
        }

        private void RestoreSnapshot()
        {
            for (int p = 0; p < _playerCount; p++)
            {
                _devices[p] = _originalDevices[p];
                var src = _snapshot[p];
                var dst = PlayerBindingsStore.Get(p);
                Array.Copy(src.Keyboard, dst.Keyboard, src.Keyboard.Length);
                Array.Copy(src.JoystickButtons, dst.JoystickButtons, src.JoystickButtons.Length);
                dst.SteerAxis = src.SteerAxis; dst.SteerInvert = src.SteerInvert;
                dst.ThrottleAxis = src.ThrottleAxis; dst.ThrottleInvert = src.ThrottleInvert;
                dst.BrakeAxis = src.BrakeAxis; dst.BrakeInvert = src.BrakeInvert;
            }
        }

        // ---------------- списки ----------------

        private void RefreshLists()
        {
            var pb = PlayerBindingsStore.Get(_currentPlayer);

            KeysListView.BeginUpdate();
            KeysListView.Items.Clear();
            JoyListView.BeginUpdate();
            JoyListView.Items.Clear();

            for (int i = 0; i < KeyBindings.All.Count; i++)
            {
                var b = KeyBindings.All[i];

                // ★ ПОЛУЧАЕМ НАЗВАНИЕ ИЗ СЛОВАРЯ ЛОКАЛИЗАЦИИ
                string actionName = b.Description;
                string xmlKey;
                if (_actionXmlKeys.TryGetValue(b.Description, out xmlKey) &&
                    Localization.current_.ControlActions != null &&
                    Localization.current_.ControlActions.ContainsKey(xmlKey))
                {
                    actionName = Localization.current_.ControlActions[xmlKey];
                }

                var kItem = new ListViewItem(actionName);
                kItem.SubItems.Add(KeyCaption(pb.Keyboard[i]));
                KeysListView.Items.Add(kItem);

                var jItem = new ListViewItem(actionName);

                // ★ Переводим слово "Кнопка" (оно уже есть в ваших файлах XML)
                string btnWord = (Localization.current_.name != "Russian") ? "Button " : "Кнопка ";

                jItem.SubItems.Add(pb.JoystickButtons[i] >= 0
                                   ? (btnWord + pb.JoystickButtons[i])
                                   : "—");
                JoyListView.Items.Add(jItem);
            }
            if (KeysListView.Items.Count > 0) KeysListView.Items[0].Selected = true;
            if (JoyListView.Items.Count > 0) JoyListView.Items[0].Selected = true;

            KeysListView.EndUpdate();
            JoyListView.EndUpdate();
        }

        private void RefreshKeyItem(int index)
        {
            if (index < 0 || index >= KeysListView.Items.Count) return;
            KeysListView.Items[index].SubItems[1].Text =
                KeyCaption(PlayerBindingsStore.Get(_currentPlayer).Keyboard[index]);
        }

        private void RefreshJoyItem(int index)
        {
            if (index < 0 || index >= JoyListView.Items.Count) return;
            int btn = PlayerBindingsStore.Get(_currentPlayer).JoystickButtons[index];
            JoyListView.Items[index].SubItems[1].Text = btn >= 0 ? ((Localization.current_.JoyBtnColumn ?? "Кнопка") + " " + btn) : "—";
        }

        private void UpdateAxesControls()
        {
            var pb = PlayerBindingsStore.Get(_currentPlayer);
            _loadingAxes = true;
            AxisSteer_Box.SelectedIndex      = AxisIndexToCombo(pb.SteerAxis);
            AxisSteer_Inv.Checked            = pb.SteerInvert;
            AxisThrottle_Box.SelectedIndex   = AxisIndexToCombo(pb.ThrottleAxis);
            AxisThrottle_Inv.Checked         = pb.ThrottleInvert;
            AxisBrake_Box.SelectedIndex      = AxisIndexToCombo(pb.BrakeAxis);
            AxisBrake_Inv.Checked            = pb.BrakeInvert;
            _loadingAxes = false;
            AxisBrake_Inv.Enabled = pb.ThrottleAxis != pb.BrakeAxis;
        }

        private static int AxisIndexToCombo(int axis)
        {
            if (axis < 0) return 8;    // «не назначена»
            if (axis > 7) axis = 7;
            return axis;
        }
        private static int ComboToAxisIndex(int comboIndex)
        {
            if (comboIndex < 0 || comboIndex >= 8) return -1;
            return comboIndex;
        }

        private void UpdateHint()
        {
            string nm = Player_Box.SelectedItem as string;
            if (string.IsNullOrEmpty(nm)) nm = (Localization.current_.Player_word ?? "Игрок") + " " + (_currentPlayer + 1);

            Hint_Label.Text = string.Format(Localization.current_.Hint_select ?? "Игрок {0}. Выберите действие и нажмите «Назначить».", nm);
            Hint_Label.Invalidate(); // Принудительно перерисовать
        }

        private void Hint_Label_Paint(object sender, PaintEventArgs e)
        {
            // Очищаем фон
            if (Hint_Label.BackColor == Color.Transparent)
                e.Graphics.Clear(Hint_Label.Parent.BackColor);
            else
                e.Graphics.Clear(Hint_Label.BackColor);

            string nm = Player_Box.SelectedItem as string;
            if (string.IsNullOrEmpty(nm)) nm = (Localization.current_.Player_word ?? "Игрок") + " " + (_currentPlayer + 1);

            string template = Localization.current_.Hint_select ?? "Игрок {0}. Выберите действие и нажмите «Назначить».";
            string defaultText = string.Format(template, nm);

            // Если это стандартная подсказка (с именем игрока) — рисуем имя жирным
            if (Hint_Label.Text == defaultText)
            {
                string[] parts = template.Split(new string[] { "{0}" }, StringSplitOptions.None);
                if (parts.Length == 2)
                {
                    Font normalFont = Hint_Label.Font;
                    using (Font boldFont = new Font(normalFont, FontStyle.Bold))
                    {
                        float x = 0;
                        e.Graphics.DrawString(parts[0], normalFont, Brushes.Black, x, 0);
                        x += e.Graphics.MeasureString(parts[0], normalFont).Width;

                        e.Graphics.DrawString(nm, boldFont, Brushes.Black, x, 0);
                        x += e.Graphics.MeasureString(nm, boldFont).Width;

                        e.Graphics.DrawString(parts[1], normalFont, Brushes.Black, x, 0);
                    }
                    return;
                }
            }

            // Для других сообщений (Нажмите клавишу и т.д.) — обычный шрифт
            e.Graphics.DrawString(Hint_Label.Text, Hint_Label.Font, Brushes.Black, 0, 0);
        }

        // ---------------- захват клавиши ----------------

        private static string KeyCaption(Key key) => key == Key.Unknown ? "—" : key.ToString();

        private void ClearSelected(bool both)
        {
            bool keyboard = Tab_Main.SelectedTab == Tab_Keyboard;
            var list = keyboard ? KeysListView : JoyListView;
            if (list.SelectedIndices.Count == 0) return;
            int row = list.SelectedIndices[0];
            var pb = PlayerBindingsStore.Get(_currentPlayer);
            if (keyboard || both) pb.Keyboard[row] = Key.Unknown;
            if (!keyboard || both) pb.JoystickButtons[row] = -1;
            RefreshKeyItem(row);
            RefreshJoyItem(row);
            list.Focus();
        }

        private void BindingListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Delete) return;
            ClearSelected(false);
            e.SuppressKeyPress = true;
        }

        private void UpdateAssignmentButtons()
        {
            Assign_Button.Visible = Tab_Main.SelectedTab == Tab_Keyboard;
            AssignJoy_Button.Visible = Tab_Main.SelectedTab == Tab_Joystick;
            bool ready = !_captureKey && !_captureJoy;
            Assign_Button.Enabled = ready && Tab_Main.SelectedTab == Tab_Keyboard &&
                KeysListView.SelectedIndices.Count == 1;
            // Последний элемент списка устройств — клавиатура.
            AssignJoy_Button.Enabled = ready && Tab_Main.SelectedTab == Tab_Joystick &&
                DeviceBox.SelectedIndex >= 0 && DeviceBox.SelectedIndex < DeviceBox.Items.Count - 1 &&
                JoyListView.SelectedIndices.Count == 1;
        }

        private void Assign_ButtonClick(object sender, EventArgs e)
        {
            if (!Assign_Button.Enabled) return;
            _captureIndex = KeysListView.SelectedIndices[0];
            _captureKey = true;
            _captureJoy = false;

            Hint_Label.Text = Localization.current_.Hint_press_key;
            SetButtonsEnabled(false);
            Focus();
        }

        private void AssignJoy_ButtonClick(object sender, EventArgs e)
        {
            if (!AssignJoy_Button.Enabled) return;
            _captureIndex = JoyListView.SelectedIndices[0];
            _captureKey = false;
            _captureJoy = true;
            _prevJoyButtons = null;

            // ★ Локализация подсказки
            Hint_Label.Text = Localization.current_.Hint_press_btn ?? "Нажмите кнопку на джойстике (Esc — отмена)...";
            SetButtonsEnabled(false);
            Focus();
        }

        private void SetButtonsEnabled(bool v)
        {
            UpdateAssignmentButtons();
            clearBinding.Enabled = clearBoth.Enabled = v;
            Defaults_Button.Enabled  = v;
            Reset_Button.Enabled     = v;
            KeysListView.Enabled     = v;
            JoyListView.Enabled      = v;
            Player_Box.Enabled       = v;
            DeviceBox.Enabled = Save_Button.Enabled = v;
            Tab_Main.Enabled         = v;

            AxisSteer_Box.Enabled    = v;
            AxisThrottle_Box.Enabled = v;
            AxisBrake_Box.Enabled    = v;
            AxisSteer_Inv.Enabled    = v;
            AxisThrottle_Inv.Enabled = v;
            AxisBrake_Inv.Enabled    = v && AxisThrottle_Box.SelectedIndex != AxisBrake_Box.SelectedIndex;
        }

        private void ExitCaptureMode()
        {
            _captureKey = _captureJoy = false;
            _captureIndex = -1;
            SetButtonsEnabled(true);
            UpdateHint();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_captureJoy && e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                ExitCaptureMode();
                return;
            }
            if (!_captureKey) return;
            e.Handled = true;
            e.SuppressKeyPress = true;

            if (e.KeyCode == Keys.Escape) { ExitCaptureMode(); return; }

            Key dik;
            if (!TryTranslateKey(e.KeyCode, out dik))
            {
                // ★ Локализация сообщения об ошибке клавиши
                Hint_Label.Text = Localization.current_.Hint_key_unsupported ?? "Эта клавиша не поддерживается (Esc — отмена)...";
                return;
            }

            PlayerBindingsStore.Get(_currentPlayer).Keyboard[_captureIndex] = dik;
            RefreshKeyItem(_captureIndex);
            ExitCaptureMode();
        }

        // ---------------- захват кнопки джойстика ----------------

        private void JoyTimer_Tick(object sender, EventArgs e)
        {
            if (Tab_Main.SelectedTab != Tab_Joystick || !ContainsFocus || _captureKey) return;
            int index = DeviceBox.SelectedIndex;
            if (index < 0 || index >= DeviceBox.Items.Count - 1)
            {
                Hint_Label.Text = _captureJoy ? Localization.current_.Hint_no_joystick :
                    Localization.Ui("SelectWheel", "Выберите джойстик или руль в списке справа от имени игрока.", "Select a joystick or wheel next to the player name.");
                return;
            }
            if (_retryAt != 0 && unchecked(Environment.TickCount - _retryAt) < 0) return;
            JoystickState js;
            try
            {
                if (_joystick == null)
                {
                    _input = new DirectInput();
                    _joystick = new Joystick(_input, _devices[_currentPlayer]);
                    MyDirectInput.ConfigureJoystick(_joystick, this);
                    _joystick.Acquire();
                    if (_captureJoy) Hint_Label.Text = Localization.current_.Hint_press_btn;
                    else UpdateHint();
                }
                _joystick.Poll();
                js = _joystick.GetCurrentState();
            }
            catch (DirectInputException)
            {
                ReleaseJoystick();
                _retryAt = unchecked(Environment.TickCount + 1000);
                Hint_Label.Text = Localization.current_.Hint_no_joystick;
                return;
            }
            var pb = PlayerBindingsStore.Get(_currentPlayer);
            double wheel = PlayerBindingsStore.GetAxisValue(js, pb.SteerAxis, pb.SteerInvert) / (double)MyDirectInput.AxisRange;
            PlayerBindingsStore.ReadPedals(js, pb, out double gas, out double brake);
            _levels[0].Text = pb.SteerAxis < 0 ? "—" : wheel.ToString("P0");
            _levels[1].Text = pb.ThrottleAxis < 0 ? "—" : gas.ToString("P0");
            _levels[2].Text = pb.BrakeAxis < 0 ? "—" : brake.ToString("P0");
            if (_captureJoy) CaptureButtons(js.GetButtons());
        }

        private void CaptureButtons(bool[] now)
        {
            if (_prevJoyButtons == null || _prevJoyButtons.Length != now.Length)
            {
                _prevJoyButtons = now;
                return;
            }

            for (int i = 0; i < now.Length; i++)
            {
                if (now[i] && !_prevJoyButtons[i])
                {
                    var pb = PlayerBindingsStore.Get(_currentPlayer);
                    pb.AssignButton(_captureIndex, i);
                    for (int row = 0; row < JoyListView.Items.Count; row++) RefreshJoyItem(row);
                    ExitCaptureMode();
                    return;
                }
            }
            _prevJoyButtons = now;
        }

        internal void SelectPlayerDevice()
        {
            ReleaseJoystick();
            int index = MyDirectInput.DeviceGuids == null ? -1 : Array.IndexOf(MyDirectInput.DeviceGuids, _devices[_currentPlayer]);
            DeviceBox.SelectedIndex = index < DeviceBox.Items.Count ? index : -1;
        }

        private void ReleaseJoystick()
        {
            if (_joystick != null) _joystick.Dispose();
            if (_input != null) _input.Dispose();
            _joystick = null;
            _input = null;
            _retryAt = 0;
            _prevJoyButtons = null;
            foreach (Label level in _levels) if (level != null) level.Text = "";
        }

        // ---------------- кнопки ----------------

        private void Defaults_ButtonClick(object sender, EventArgs e)
        {
            PlayerBindingsStore.Get(_currentPlayer).ResetToDefaults();
            RefreshLists();
            UpdateAxesControls();
        }

        private void Reset_ButtonClick(object sender, EventArgs e)
        {
            RestoreSnapshot();
            disableTooltips.Checked = KeyBindings.DisableTooltips;
            disableZipConfirmation.Checked = KeyBindings.DisableZipConfirmation;
            SelectPlayerDevice();
            RefreshLists();
            UpdateAxesControls();
        }

        private void Save_ButtonClick(object sender, EventArgs e)
        {
            if (!KeyBindings.Save(disableTooltips.Checked, disableZipConfirmation.Checked))
            {
                MessageBox.Show(this, Localization.Ui("BindingsWriteError", "Не удалось записать настройки управления в options.ini. Проверьте права на запись.", "Could not save controls to options.ini. Check write permissions."), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Snapshot();
            DialogResult = DialogResult.OK;
            Close();
        }

        private void Close_ButtonClick(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void Player_Box_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (Player_Box.SelectedIndex < 0) return;
            _currentPlayer = Player_Box.SelectedIndex;
            SelectPlayerDevice();
            RefreshLists();
            UpdateAxesControls();
            UpdateHint();
        }

        private void Axis_Changed(object sender, EventArgs e)
        {
            var pb = PlayerBindingsStore.Get(_currentPlayer);
            if (_loadingAxes) return;
            pb.SteerAxis      = ComboToAxisIndex(AxisSteer_Box.SelectedIndex);
            pb.SteerInvert    = AxisSteer_Inv.Checked;
            pb.ThrottleAxis   = ComboToAxisIndex(AxisThrottle_Box.SelectedIndex);
            pb.ThrottleInvert = AxisThrottle_Inv.Checked;
            pb.BrakeAxis      = ComboToAxisIndex(AxisBrake_Box.SelectedIndex);
            pb.BrakeInvert    = AxisBrake_Inv.Checked;
            AxisBrake_Inv.Enabled = pb.ThrottleAxis != pb.BrakeAxis;
        }

        private void KeysListView_DoubleClick(object sender, EventArgs e)
            => Assign_ButtonClick(sender, e);

        private void JoyListView_DoubleClick(object sender, EventArgs e)
            => AssignJoy_ButtonClick(sender, e);

        // ---------------- VK → DIK ----------------

        private static readonly Dictionary<Keys, Key> _vk2dik = new Dictionary<Keys, Key>
        {
            { Keys.A, Key.A }, { Keys.B, Key.B }, { Keys.C, Key.C }, { Keys.D, Key.D },
            { Keys.E, Key.E }, { Keys.F, Key.F }, { Keys.G, Key.G }, { Keys.H, Key.H },
            { Keys.I, Key.I }, { Keys.J, Key.J }, { Keys.K, Key.K }, { Keys.L, Key.L },
            { Keys.M, Key.M }, { Keys.N, Key.N }, { Keys.O, Key.O }, { Keys.P, Key.P },
            { Keys.Q, Key.Q }, { Keys.R, Key.R }, { Keys.S, Key.S }, { Keys.T, Key.T },
            { Keys.U, Key.U }, { Keys.V, Key.V }, { Keys.W, Key.W }, { Keys.X, Key.X },
            { Keys.Y, Key.Y }, { Keys.Z, Key.Z },
            { Keys.D0, Key.D0 }, { Keys.D1, Key.D1 }, { Keys.D2, Key.D2 }, { Keys.D3, Key.D3 },
            { Keys.D4, Key.D4 }, { Keys.D5, Key.D5 }, { Keys.D6, Key.D6 }, { Keys.D7, Key.D7 },
            { Keys.D8, Key.D8 }, { Keys.D9, Key.D9 },
            { Keys.F1, Key.F1 }, { Keys.F2, Key.F2 }, { Keys.F3, Key.F3 }, { Keys.F4, Key.F4 },
            { Keys.F5, Key.F5 }, { Keys.F6, Key.F6 }, { Keys.F7, Key.F7 }, { Keys.F8, Key.F8 },
            { Keys.F9, Key.F9 }, { Keys.F10, Key.F10 }, { Keys.F11, Key.F11 }, { Keys.F12, Key.F12 },
            { Keys.NumPad0, Key.NumberPad0 }, { Keys.NumPad1, Key.NumberPad1 },
            { Keys.NumPad2, Key.NumberPad2 }, { Keys.NumPad3, Key.NumberPad3 },
            { Keys.NumPad4, Key.NumberPad4 }, { Keys.NumPad5, Key.NumberPad5 },
            { Keys.NumPad6, Key.NumberPad6 }, { Keys.NumPad7, Key.NumberPad7 },
            { Keys.NumPad8, Key.NumberPad8 }, { Keys.NumPad9, Key.NumberPad9 },
            { Keys.Up, Key.UpArrow }, { Keys.Down, Key.DownArrow },
            { Keys.Left, Key.LeftArrow }, { Keys.Right, Key.RightArrow },
            { Keys.Space, Key.Space }, { Keys.Enter, Key.Return }, { Keys.Back, Key.Backspace },
            { Keys.Tab, Key.Tab }, { Keys.Insert, Key.Insert }, { Keys.Delete, Key.Delete },
            { Keys.Home, Key.Home }, { Keys.End, Key.End },
            { Keys.PageUp, Key.PageUp }, { Keys.PageDown, Key.PageDown },
            { Keys.OemMinus, Key.Minus }, { Keys.Oemplus, Key.Equals },
            { Keys.OemOpenBrackets, Key.LeftBracket }, { Keys.OemCloseBrackets, Key.RightBracket },
            { Keys.OemPipe, Key.Backslash }, { Keys.OemSemicolon, Key.Semicolon },
            { Keys.OemQuotes, Key.Apostrophe }, { Keys.Oemcomma, Key.Comma },
            { Keys.OemPeriod, Key.Period }, { Keys.OemQuestion, Key.Slash },
            { Keys.Oemtilde, Key.Grave },
            { Keys.Add, Key.NumberPadPlus }, { Keys.Subtract, Key.NumberPadMinus },
            { Keys.Multiply, Key.NumberPadStar }, { Keys.Divide, Key.NumberPadSlash },
            { Keys.Decimal, Key.NumberPadPeriod },
        };

        private static bool TryTranslateKey(Keys vk, out Key dik)
            => _vk2dik.TryGetValue(vk, out dik);

        // ---------------- Dispose / InitializeComponent ----------------

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (DialogResult != DialogResult.OK) RestoreSnapshot();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ReleaseJoystick();
                if (_joyTimer != null) { _joyTimer.Stop(); _joyTimer.Dispose(); }
                if (components != null) components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.components         = new Container();
            this.Player_Label       = new Label();
            this.Player_Box         = new ComboBox();
            this.Tab_Main           = new TabControl();
            this.Tab_Keyboard       = new TabPage();
            this.Tab_Joystick       = new TabPage();

            this.KeysListView       = new ListView();
            this.ActionColumn       = new ColumnHeader();
            this.KeyColumn          = new ColumnHeader();

            this.JoyListView        = new ListView();
            this.JoyActionColumn    = new ColumnHeader();
            this.JoyBtnColumn       = new ColumnHeader();

            this.Axes_Group         = new GroupBox();
            this.AxisSteer_Label    = new Label();
            this.AxisThrottle_Label = new Label();
            this.AxisBrake_Label    = new Label();
            this.AxisSteer_Box      = new ComboBox();
            this.AxisThrottle_Box   = new ComboBox();
            this.AxisBrake_Box      = new ComboBox();
            this.AxisSteer_Inv      = new CheckBox();
            this.AxisThrottle_Inv   = new CheckBox();
            this.AxisBrake_Inv      = new CheckBox();

            this.Hint_Label         = new Label();
            this.Assign_Button      = new Button();
            this.AssignJoy_Button   = new Button();
            this.Defaults_Button    = new Button();
            this.Reset_Button       = new Button();
            this.Save_Button        = new Button();
            this.Close_Button       = new Button();

            this.SuspendLayout();
            this.Tab_Main.SuspendLayout();
            this.Tab_Keyboard.SuspendLayout();
            this.Tab_Joystick.SuspendLayout();
            this.Axes_Group.SuspendLayout();

            // ----- селектор игрока -----
            this.Player_Label.AutoSize = true;
            this.Player_Label.Location = new System.Drawing.Point(12, 12);
            this.Player_Label.Text = "Игрок:";

            this.Player_Box.DropDownStyle = ComboBoxStyle.DropDownList;
            this.Player_Box.Location = new System.Drawing.Point(70, 9);
            this.Player_Box.Size = new System.Drawing.Size(200, 21);
            this.Player_Box.SelectedIndexChanged += Player_Box_SelectedIndexChanged;

            // ----- TabControl -----
            this.Tab_Main.Location = new System.Drawing.Point(12, 38);
            this.Tab_Main.Size = new System.Drawing.Size(600, 380);
            this.Tab_Main.Controls.Add(this.Tab_Keyboard);
            this.Tab_Main.Controls.Add(this.Tab_Joystick);

            // ----- вкладка «Клавиатура» -----
            this.Tab_Keyboard.Text = "Клавиатура";
            this.Tab_Keyboard.Controls.Add(this.KeysListView);

            this.KeysListView.Location = new System.Drawing.Point(6, 6);
            this.KeysListView.Size = new System.Drawing.Size(586, 340);
            this.KeysListView.View = View.Details;
            this.KeysListView.FullRowSelect = true;
            this.KeysListView.MultiSelect = false;
            this.KeysListView.HideSelection = false;
            this.KeysListView.Columns.AddRange(new[] { ActionColumn, KeyColumn });
            this.KeysListView.DoubleClick += KeysListView_DoubleClick;
            this.ActionColumn.Text = "Действие"; this.ActionColumn.Width = 420;
            this.KeyColumn.Text    = "Клавиша";  this.KeyColumn.Width    = 140;

            // ----- вкладка «Джойстик» -----
            this.Tab_Joystick.Text = "Джойстик / Руль";
            this.Tab_Joystick.Controls.Add(this.JoyListView);
            this.Tab_Joystick.Controls.Add(this.Axes_Group);

            this.JoyListView.Location = new System.Drawing.Point(6, 6);
            this.JoyListView.Size = new System.Drawing.Size(586, 210);
            this.JoyListView.View = View.Details;
            this.JoyListView.FullRowSelect = true;
            this.JoyListView.MultiSelect = false;
            this.JoyListView.HideSelection = false;
            this.JoyListView.Columns.AddRange(new[] { JoyActionColumn, JoyBtnColumn });
            KeysListView.KeyDown += BindingListKeyDown;
            JoyListView.KeyDown += BindingListKeyDown;
            this.JoyListView.DoubleClick += JoyListView_DoubleClick;
            this.JoyActionColumn.Text = "Действие";  this.JoyActionColumn.Width = 420;
            this.JoyBtnColumn.Text    = "Кнопка";    this.JoyBtnColumn.Width    = 140;

            // Оси
            this.Axes_Group.Text = "Оси (руль / педали)";
            this.Axes_Group.Location = new System.Drawing.Point(6, 222);
            this.Axes_Group.Size = new System.Drawing.Size(586, 120);
            this.Axes_Group.Controls.Add(AxisSteer_Label);
            this.Axes_Group.Controls.Add(AxisSteer_Box);
            this.Axes_Group.Controls.Add(AxisSteer_Inv);
            this.Axes_Group.Controls.Add(AxisThrottle_Label);
            this.Axes_Group.Controls.Add(AxisThrottle_Box);
            this.Axes_Group.Controls.Add(AxisThrottle_Inv);
            this.Axes_Group.Controls.Add(AxisBrake_Label);
            this.Axes_Group.Controls.Add(AxisBrake_Box);
            this.Axes_Group.Controls.Add(AxisBrake_Inv);

            SetupAxisRow(AxisSteer_Label,    AxisSteer_Box,    AxisSteer_Inv,    20, "Руль:");
            SetupAxisRow(AxisThrottle_Label, AxisThrottle_Box, AxisThrottle_Inv, 50, "Газ:");
            SetupAxisRow(AxisBrake_Label,    AxisBrake_Box,    AxisBrake_Inv,    80, "Тормоз:");

            // ----- нижняя строка -----
            this.Hint_Label.Location = new System.Drawing.Point(12, 424);
            this.Hint_Label.Size = new System.Drawing.Size(600, 20);
            this.Hint_Label.Paint += Hint_Label_Paint;

            this.Assign_Button.Location = new System.Drawing.Point(12, 448);
            this.Assign_Button.Size = new System.Drawing.Size(288, 30);
            this.Assign_Button.Text = "Назначить клавишу";
            this.Assign_Button.Click += Assign_ButtonClick;

            this.AssignJoy_Button.Bounds = this.Assign_Button.Bounds;
            this.AssignJoy_Button.Text = "Назначить кнопку";
            this.AssignJoy_Button.Click += AssignJoy_ButtonClick;

            this.Defaults_Button.Location = new System.Drawing.Point(308, 448);
            this.Defaults_Button.Size = new System.Drawing.Size(140, 30);
            this.Defaults_Button.Text = "По умолчанию";
            this.Defaults_Button.Click += Defaults_ButtonClick;

            this.Reset_Button.Location = new System.Drawing.Point(12, 484);
            this.Reset_Button.Size = new System.Drawing.Size(140, 30);
            this.Reset_Button.Text = "Отменить";
            this.Reset_Button.Click += Reset_ButtonClick;

            this.Save_Button.Location = new System.Drawing.Point(160, 484);
            this.Save_Button.Size = new System.Drawing.Size(140, 30);
            this.Save_Button.Text = "Сохранить";
            this.Save_Button.Click += Save_ButtonClick;

            this.Close_Button.Location = new System.Drawing.Point(308, 484);
            this.Close_Button.Size = new System.Drawing.Size(140, 30);
            this.Close_Button.Text = "Закрыть";
            this.Close_Button.Click += Close_ButtonClick;

            // ----- форма -----
            this.AutoScaleMode = AutoScaleMode.None;
            this.ClientSize = new System.Drawing.Size(625, 577);
            this.Controls.Add(this.Player_Label);
            this.Controls.Add(this.Player_Box);
            this.Controls.Add(this.Tab_Main);
            this.Controls.Add(this.Hint_Label);
            this.Controls.Add(this.Assign_Button);
            this.Controls.Add(this.AssignJoy_Button);
            this.Controls.Add(this.Defaults_Button);
            this.Controls.Add(this.Reset_Button);
            this.Controls.Add(this.Save_Button);
            this.Controls.Add(this.Close_Button);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false; this.MinimizeBox = false;
            this.Name = "UserControlForm";
            this.ShowIcon = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.Text = "Управление";
            this.KeyPreview = true;

            this.Tab_Main.ResumeLayout(false);
            this.Tab_Keyboard.ResumeLayout(false);
            this.Tab_Joystick.ResumeLayout(false);
            this.Axes_Group.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        private void SetupAxisRow(Label label, ComboBox box, CheckBox inv, int y, string title)
        {
            label.AutoSize = true;
            label.Location = new System.Drawing.Point(15, y + 4);
            label.Text = title;

            box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.Location = new System.Drawing.Point(90, y);
            box.Size = new System.Drawing.Size(180, 21);
            box.Items.AddRange(new object[]
            {
                "X", "Y", "Z", "RotationX", "RotationY", "RotationZ",
                "Slider 0", "Slider 1", 
                Localization.current_.Axis_not_assigned ?? "— не назначена —"
            });
            box.SelectedIndexChanged += Axis_Changed;

            inv.AutoSize = true;
            inv.Location = new System.Drawing.Point(290, y + 3);
            inv.Text = Localization.current_.AxisInvert_Label ?? "Инвертировать";
            inv.CheckedChanged += Axis_Changed;
        }
    }
}
