using Common;
using Engine;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Xml;

namespace Trancity
{
	public class Options : Form
	{
		private Dictionary<string, int> _маршруты = new Dictionary<string, int>();

		private Dictionary<int, string> _routeFromIndex = new Dictionary<int, string>();

		private Dictionary<string, int> _транспорт = new Dictionary<string, int>();
        private bool _suppressSpawnSave = false;

        private int _видТранспорта;

		private bool city_ready;

		private Button Add_Button;

		private MainForm.НастройкиЗапуска настройки;

		private CheckBox AutoControl_Box;

		private Label City_label;

		private Label City_Name_label;

		private int current_player = -1;

		private DeviceOptionsDialog dialog;

		private TabPage DirectX_Page;

		private Button Editor_Button;

		private GroupBox DirectX_Box;

		private Button Exit_Button;

		private Label Transport_label;

		private Label Order_label;

		private Label Route_label;

		private Label Control_label;

		private Button Launch_Buttton;

		private Button LoadCity_Button;

		private OpenFileDialog LoadCity_Dialog;

		private TextBox Name_Box;

		private CheckBox NonExclusiveKeyboard_Box;

		private CheckBox NonExclusiveMouse_Box;

		private CheckBox NoStops_Box;

		private GroupBox Options_Group;

		private TabPage Options_Page;

		private GroupBox Players_Box;

		private CheckedListBox Players_List;

		private TabPage Players_Page;

		private TrackBar Rail_Box;

		private Button Remove_Button;

		private TimeBox StartTime_Box;

		private TabControl Tab_Control;

		private Label Time_label;

		private Label Vertex_label;

		private ComboBox VertexProcessing_Box;

		private ComboBox Маршрут_Box;

		private World world;

		private ComboBox Наряд_Box;

		private ComboBox ПодвижнойСостав_Box;

		private ComboBox Управление_Box;

		private CheckBox EnableShaders_Box;

		private Label Langugage_label;

		private ComboBox Lang_Box;

		private CheckBox InvArrows_Box;

		private CheckBox RotateCamera_Box;

		private Label OnRouteCount_label;

		private Label TransportCount_label;

		private Label InParkCount_label;

		private Label Compute_TCount_label;

		private Label Screen_Size_label;

		private Label Splines_Cond_label;

		private IContainer components;

		private TrackBar Volume_TrackBar;

		private CheckBox EnableSound_Box;

		private Button Control_button;
        private ComboBox comboBox_spawnCamera;
        private Label spawnCamera;
        private Button Screen_Button;

        private ComboBox Остановка_Box;
        private Label Остановка_Label;
        private NumericUpDown CoordX_UpDown;
        private NumericUpDown CoordY_UpDown;
        private Label CoordX_Label;
        private Label CoordY_Label;
        private TabPage Network_Page;
        private CheckBox Network_Enable_Box;
        private RadioButton Network_Host_Radio;
        private RadioButton Network_Client_Radio;
        private NumericUpDown Network_Port_UpDown;
        private TextBox Network_PlayerName_Box;
        private TextBox Network_ManualIp_Box;
        private ListBox Network_Games_List;
        private Button Network_Refresh_Button;
        private Button Network_Connect_Button;
        private Label Network_Status_Label;
        private System.Windows.Forms.Timer Network_Timer;
        private NetGame _discovery;
        private Label Network_Port_Label;
        private Label Network_PlayerName_Label;
        private Label Network_Games_Label;
        private Label Network_Ip_Label;

        public MainForm.НастройкиЗапуска Настройки => настройки;

		private int RouteIndex
		{
			set
			{
				if (value < 2 && Маршрут_Box.Items.Count >= 2)
				{
					Маршрут_Box.SelectedIndex = value;
					return;
				}
				int key = value - 2;
				if (!_routeFromIndex.ContainsKey(key))
				{
					Маршрут_Box.SelectedIndex = 0;
					return;
				}
				string selectedItem = _routeFromIndex[key];
				Маршрут_Box.SelectedItem = selectedItem;
			}
		}

		private void Add_Button_Click(object sender, EventArgs e)
		{
			MainForm.НастройкиЗапускаИгрока[] игроки = настройки.игроки;
			настройки.игроки = new MainForm.НастройкиЗапускаИгрока[игроки.Length + 1];
			настройки.количествоИгроков = игроки.Length + 1;
			for (int i = 0; i < игроки.Length; i++)
			{
				настройки.игроки[i] = игроки[i];
			}
			настройки.игроки[игроки.Length].inputGuid = Guid.Empty;
			настройки.игроки[игроки.Length].вИгре = true;
			настройки.игроки[игроки.Length].имя = Name_Box.Text;
			настройки.игроки[игроки.Length].маршрут = 0;
			настройки.игроки[игроки.Length].наряд = 0;
			настройки.игроки[игроки.Length].подвижнойСостав = "";
			Name_Box.Clear();
			Players_List.Items.Clear();
			for (int j = 0; j < настройки.количествоИгроков; j++)
			{
				Players_List.Items.Add(настройки.игроки[j].имя, настройки.игроки[j].вИгре);
			}
			UpdatePlayers(sender, e);
		}

		public Options(MainForm.НастройкиЗапуска настройки)
		{
			this.настройки = настройки;
			InitializeComponent();
		}

        private void LoadCity_Button_Click(object sender, EventArgs e)
        {
            if (LoadCity_Dialog.ShowDialog(this) == DialogResult.OK)
            {
                настройки.cityFilename = LoadCity_Dialog.FileName;

                try
                {
                    EditorConfig.LastGameCity = LoadCity_Dialog.FileName;
                    EditorConfig.LastGameDir = System.IO.Path.GetDirectoryName(LoadCity_Dialog.FileName);
                    EditorConfig.Save();
                }
                catch { }

                UpdateCity();
                UpdatePlayers(sender, e);
            }
        }

        private static readonly string DeviceOptionsPath =
    System.IO.Path.Combine(
        System.IO.Path.Combine(Application.StartupPath, "Data"),
        "DeviceOptions.xml");

        /// <summary>
        /// Гарантирует наличие Data\DeviceOptions.xml. Использует абсолютный путь
        /// от Application.StartupPath — не зависит от CWD. Возвращает тот же путь,
        /// чтобы вызывающий код не собирал его заново.
        /// </summary>
        private static string EnsureDeviceOptionsFile()
        {
            try
            {
                string dataDir = System.IO.Path.GetDirectoryName(DeviceOptionsPath);
                if (!System.IO.Directory.Exists(dataDir))
                    System.IO.Directory.CreateDirectory(dataDir);

                if (System.IO.File.Exists(DeviceOptionsPath))
                    return DeviceOptionsPath;

                int defScreenW = Screen.PrimaryScreen.Bounds.Width;
                int defScreenH = Screen.PrimaryScreen.Bounds.Height;

                MessageBox.Show(
                    "Device options settings not found.\nDefault settings will be applied",
                    "Trancity", MessageBoxButtons.OK, MessageBoxIcon.Information);

                XmlDocument newoptions = new XmlDocument();
                XmlElement node_options = Xml.AddElement(newoptions, "Options");
                Xml.AddElement(newoptions, node_options, "adapter_id", 0);
                Xml.AddElement(newoptions, node_options, "device_type", 0);
                Xml.AddElement(newoptions, node_options, "vertexProcessingMode", 1);
                Xml.AddElement(newoptions, node_options, "vSync", 0);
                Xml.AddElement(newoptions, node_options, "fullscreen_x", defScreenW);
                Xml.AddElement(newoptions, node_options, "fullscreen_y", defScreenH);
                Xml.AddElement(newoptions, node_options, "windowed_x", defScreenW);
                Xml.AddElement(newoptions, node_options, "windowed_y", defScreenH);
                Xml.AddElement(newoptions, node_options, "windowed", 1);
                newoptions.Save(DeviceOptionsPath);

                Logger.Log("Options", "DeviceOptions.xml created at " + DeviceOptionsPath);
            }
            catch (Exception ex)
            {
                Logger.Log("Options.EnsureDeviceOptionsFile", ex.ToString());
            }
            return DeviceOptionsPath;
        }

        private void Name_Box_Enter(object sender, EventArgs e)
		{
			base.AcceptButton = Add_Button;
		}

		private void Name_Box_Leave(object sender, EventArgs e)
		{
			base.AcceptButton = Launch_Buttton;
		}

		private void Options_Form_Closing(object sender, CancelEventArgs e)
		{
            SaveSpawnDataForCurrentPlayer();
            настройки.начальноеВремя = StartTime_Box.Time_Seconds;
			настройки.качествоРельсов = (double)(Rail_Box.Maximum + Rail_Box.Minimum - Rail_Box.Value) / 100.0;
			настройки.количествоИгроков = Players_List.Items.Count;
			настройки.автоматическоеУправление = AutoControl_Box.Checked;
			настройки.поворачиватьКамеру = RotateCamera_Box.Checked;
			настройки.стрелкиНаоборот = InvArrows_Box.Checked;
			настройки.noSound = !EnableSound_Box.Checked;
			настройки.soundVolume = Volume_TrackBar.Value;
			настройки.noStops = NoStops_Box.Checked;
			настройки.nonExclusiveKeyboard = NonExclusiveKeyboard_Box.Checked;
			настройки.nonExclusiveMouse = NonExclusiveMouse_Box.Checked;
			настройки.enableShaders = EnableShaders_Box.Checked;
            // ★ Если пользователь поправил имя именно в сетевой вкладке —
            //   подтянем его в настройки игрока, чтобы обе части остались согласованы.
            if (current_player >= 0 && current_player < настройки.игроки.Length
                && Network_PlayerName_Box != null)
            {
                string netName = Network_PlayerName_Box.Text.Trim();
                if (!string.IsNullOrEmpty(netName))
                {
                    var p = настройки.игроки[current_player];
                    p.имя = netName;
                    настройки.игроки[current_player] = p;
                }
            }
            настройки.networkEnabled = Network_Enable_Box.Checked;
            настройки.networkRole = Network_Host_Radio.Checked ? 1
                                        : Network_Client_Radio.Checked ? 2 : 0;
            настройки.networkPort = (int)Network_Port_UpDown.Value;

            string chosenIp = Network_ManualIp_Box.Text.Trim();

            // ★ Если играем клиентом, а IP явно не выбран (пусто или loopback),
            //   попробуем автоматически взять первую найденную в LAN игру.
            if (настройки.networkRole == 2
                && (string.IsNullOrEmpty(chosenIp) || chosenIp == "127.0.0.1" || chosenIp == "localhost")
                && _discovery != null)
            {
                try
                {
                    var games = _discovery.GetDiscoveredGames();
                    if (games.Count > 0)
                    {
                        chosenIp = games[0].Host;
                        Network_ManualIp_Box.Text = chosenIp;
                        Logger.Log("Options", "Auto-selected host IP from LAN: " + chosenIp
                            + " (game '" + games[0].Name + "')");
                    }
                    else
                    {
                        Logger.Log("Options", "Client mode, but no LAN hosts discovered. IP stays 127.0.0.1 — connect will fail.");
                    }
                }
                catch (Exception ex)
                {
                    Logger.Log("Options", "auto-pick IP fail: " + ex.Message);
                }
            }
            настройки.networkIp = chosenIp;

            настройки.networkPlayerName = Network_PlayerName_Box.Text.Trim();

            if (_discovery != null) { _discovery.Stop(); _discovery.Dispose(); _discovery = null; }
            UpdatePlayers(sender, e);
		}

        private void RebuildSpawnCameraList()
        {
            if (comboBox_spawnCamera == null) return;

            int prev = comboBox_spawnCamera.SelectedIndex;

            comboBox_spawnCamera.Items.Clear();
            comboBox_spawnCamera.Items.Add(Localization.current_.Transport ?? "Транспорт");
            comboBox_spawnCamera.Items.Add(Localization.current_.Stops_spisok ?? "Остановки");
            comboBox_spawnCamera.Items.Add(Localization.current_.by_coordinates ?? "по координатам");

            comboBox_spawnCamera.SelectedIndex = prev >= 0 ? prev : 0;
        }

        private void Options_Form_Load(object sender, EventArgs e)
        {
            try
            {
                // ─── 1. Гарантируем наличие конфига устройств (создаём при отсутствии) ───
                string deviceOptsPath = EnsureDeviceOptionsFile();

                // ─── 2. Диалог настроек — уже с существующим файлом ───
                dialog = new DeviceOptionsDialog(deviceOptsPath);
                if (components == null) components = new Container();
                components.Add(dialog);

                // ─── 3. Восстанавливаем сетевые настройки ВСЕГДА ───
                Network_Enable_Box.Checked = настройки.networkEnabled;
                Network_Host_Radio.Checked = настройки.networkRole == 1;
                Network_Client_Radio.Checked = настройки.networkRole == 2 || настройки.networkRole == 0;
                Network_Port_UpDown.Value = настройки.networkPort > 0
                    ? настройки.networkPort : NetGame.DefaultGamePort;

                // ★ Имя игрока для сети: если пользователь уже задавал — берём сохранённое,
                //   иначе подставляем имя текущего (выбранного) игрока, иначе первого,
                //   иначе дефолт из локализации.
                Network_PlayerName_Box.Text = !string.IsNullOrEmpty(настройки.networkPlayerName)
                    ? настройки.networkPlayerName
                    : GetPlayerNameFromListOrDefault();

                Network_ManualIp_Box.Text = string.IsNullOrEmpty(настройки.networkIp)
                    ? "127.0.0.1" : настройки.networkIp;

                // ─── 4. Дальше всё как было ───
                RebuildSpawnCameraList();
                UpdateLocalization();
                this.Text = Localization.current_.name_game ?? "Trancity";
                StartTime_Box.Time_Seconds = настройки.начальноеВремя;
			if (настройки.качествоРельсов > 0.0)
			{
				Rail_Box.Value = Rail_Box.Maximum + Rail_Box.Minimum - (int)(настройки.качествоРельсов * 100.0);
			}
			AutoControl_Box.Checked = настройки.автоматическоеУправление;
			RotateCamera_Box.Checked = настройки.поворачиватьКамеру;
			InvArrows_Box.Checked = настройки.стрелкиНаоборот;
			EnableSound_Box.Checked = !настройки.noSound;
			Volume_TrackBar.Value = настройки.soundVolume;
			NoStops_Box.Checked = настройки.noStops;
			NonExclusiveKeyboard_Box.Checked = настройки.nonExclusiveKeyboard;
			NonExclusiveMouse_Box.Checked = настройки.nonExclusiveMouse;
			EnableShaders_Box.Checked = настройки.enableShaders;
			Name_Box.Clear();
			Players_List.Items.Clear();
            for (int i = 0; i < настройки.количествоИгроков; i++)
            {
                string nm = string.IsNullOrEmpty(настройки.игроки[i].имя)
                    ? ("Player " + (i + 1))
                    : настройки.игроки[i].имя;
                Players_List.Items.Add(nm, настройки.игроки[i].вИгре);
            }
            Управление_Box.Items.Clear();
            string[] deviceNames = MyDirectInput.DeviceNames;
            if (deviceNames != null)
            {
                foreach (string item in deviceNames)
                {
                    Управление_Box.Items.Add(string.IsNullOrEmpty(item)
                        ? "(no controls)"
                        : item);
                }
            }
            foreach (МодельТранспорта item2 in Модели.Трамваи)
            {
                string nm = string.IsNullOrEmpty(item2.name) ? "(Tramways)" : item2.name;
                ПодвижнойСостав_Box.Items.Add(nm);
                _транспорт[nm] = 0;
            }
            foreach (МодельТранспорта item3 in Модели.Троллейбусы)
            {
                string nm = string.IsNullOrEmpty(item3.name) ? "(Trolleybuses)" : item3.name;
                ПодвижнойСостав_Box.Items.Add(nm);
                _транспорт[nm] = 1;
            }
            foreach (МодельТранспорта item4 in Модели.Автобусы)
            {
                string nm = string.IsNullOrEmpty(item4.name) ? "(Buses)" : item4.name;
                ПодвижнойСостав_Box.Items.Add(nm);
                _транспорт[nm] = 2;
            }
            comboBox_spawnCamera.Items.Clear();
            comboBox_spawnCamera.Items.Add(string.IsNullOrEmpty(Localization.current_.Transport)
    ? "Транспорт" : Localization.current_.Transport);
            comboBox_spawnCamera.Items.Add(string.IsNullOrEmpty(Localization.current_.Stops_spisok)
                ? "Остановки" : Localization.current_.Stops_spisok);
            comboBox_spawnCamera.Items.Add(string.IsNullOrEmpty(Localization.current_.by_coordinates)
                ? "по координатам" : Localization.current_.by_coordinates);
            //comboBox_spawnCamera.Items.Add("Транспорт");
            //comboBox_spawnCamera.Items.Add("Остановки");
            //comboBox_spawnCamera.Items.Add("по координатам");
            comboBox_spawnCamera.SelectedIndex = 0;
            UpdateCity();
            try
            {
                EditorConfig.Load();

                string startDir = System.IO.Path.Combine(Application.StartupPath, "Cities");
                if (!string.IsNullOrEmpty(EditorConfig.LastGameDir) &&
                    System.IO.Directory.Exists(EditorConfig.LastGameDir))
                    startDir = EditorConfig.LastGameDir;
                else if (!string.IsNullOrEmpty(EditorConfig.LastGameCity))
                {
                    string dir = System.IO.Path.GetDirectoryName(EditorConfig.LastGameCity);
                    if (!string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir))
                        startDir = dir;
                }

                LoadCity_Dialog.InitialDirectory = startDir;
                LoadCity_Dialog.RestoreDirectory = true;   // важно: иначе WinForms сам подставит «последнюю папку системы»
            }
            catch { }
            if (ПодвижнойСостав_Box.SelectedIndex == -1 && ПодвижнойСостав_Box.Items.Count > 0)
			{
				ПодвижнойСостав_Box.SelectedIndex = 0;
			}
			UpdatePlayers(sender, e);
	      	}
         catch (Exception ex)
         {
             Logger.Log("Options.Load", "crash: " + ex.ToString());
              throw;
         }
        }

private void RefreshScreenOptions()
        {
            RefreshScreenOptions(dialog);
        }

        /// <summary>
        /// Возвращает имя для сетевой вкладки: сначала имя выбранного игрока в
        /// Players_List, затем первого игрока в списке, затем дефолт из локализации.
        /// </summary>
        private string GetPlayerNameFromListOrDefault()
        {
            try
            {
                // 1) Выбранный игрок в списке.
                if (Players_List != null && Players_List.SelectedIndex >= 0
                    && Players_List.SelectedIndex < настройки.игроки.Length)
                {
                    string nm = настройки.игроки[Players_List.SelectedIndex].имя;
                    if (!string.IsNullOrEmpty(nm)) return nm;
                }

                // 2) Первый непустой игрок в массиве.
                if (настройки.игроки != null)
                {
                    for (int i = 0; i < настройки.игроки.Length; i++)
                    {
                        if (!string.IsNullOrEmpty(настройки.игроки[i].имя))
                            return настройки.игроки[i].имя;
                    }
                }
            }
            catch { }

            // 3) Дефолт.
            return Localization.current_.net_default_name ?? "Player";
        }

        private void RefreshScreenOptions(DeviceOptionsDialog dialog)
		{
			if (this.dialog.subj.windowed)
			{
                Screen_Button.Text = $"{this.dialog.subj.windowedX}x{this.dialog.subj.windowedY}, {Localization.current_.windowed}";
			}
			else
			{
                Screen_Button.Text = $"{dialog.subj.fullscreenX}x{this.dialog.subj.fullscreenY}";
			}
		}

		private void Remove_Button_Click(object sender, EventArgs e)
		{
			if (current_player < 0)
			{
				return;
			}
			MainForm.НастройкиЗапускаИгрока[] игроки = настройки.игроки;
			настройки.игроки = new MainForm.НастройкиЗапускаИгрока[игроки.Length - 1];
			настройки.количествоИгроков = игроки.Length - 1;
			int i = 0;
			int num = 0;
			for (; i < игроки.Length; i++)
			{
				if (i != current_player)
				{
					настройки.игроки[num] = игроки[i];
					num++;
				}
			}
			Players_List.Items.Clear();
			for (int j = 0; j < настройки.количествоИгроков; j++)
			{
				Players_List.Items.Add(настройки.игроки[j].имя, настройки.игроки[j].вИгре);
			}
			current_player = -1;
			UpdatePlayers(sender, e);
		}

		private void Screen_ButtonClick(object sender, EventArgs e)
		{
			dialog.ShowDialog(this);
			RefreshScreenOptions();
		}

		private void StartTime_Box_TimeChanged(object sender, EventArgs e)
		{
			UpdateTramsCount();
		}

		private void UpdateCity()
		{
			world = new World();
			if (!string.IsNullOrEmpty(настройки.cityFilename) && File.Exists(настройки.cityFilename))
			{
				City_Name_label.Text = Path.GetFileNameWithoutExtension(настройки.cityFilename);
				world.LoadCitySimple(настройки.cityFilename);
				city_ready = true;
			}
			else
			{
				MessageBox.Show("Current city wasn't found!\nPress OK and select another city.", "Trancity", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				city_ready = false;
			}
			UpdateRoutes(_видТранспорта);
			UpdateМаршрутBox();
			UpdateTramsCount();
		}

        private void UpdatePlayers(object sender, EventArgs e)
        {
            Remove_Button.Enabled = Players_List.SelectedIndex >= 0;
            Add_Button.Enabled = Name_Box.Text.Length > 0;
            Launch_Buttton.Enabled = city_ready
                && Players_List.CheckedIndices.Count >= 1
                && Players_List.CheckedIndices.Count <= 4;

            // ─── Сохраняем настройки текущего игрока ───
            if (current_player >= 0 && current_player < настройки.игроки.Length)
            {
                var p = настройки.игроки[current_player];

                if (Управление_Box.SelectedIndex >= 0)
                    p.inputGuid = MyDirectInput.DeviceGuids[Управление_Box.SelectedIndex];

                p.подвижнойСостав = (string)ПодвижнойСостав_Box.SelectedItem;
                if (p.подвижнойСостав == null) p.подвижнойСостав = "";

                switch (Маршрут_Box.SelectedIndex)
                {
                    case 0: p.маршрут = 0; break;
                    case 1: p.маршрут = 1; break;
                    default:
                        p.маршрут = _маршруты.ContainsKey((string)Маршрут_Box.SelectedItem)
                                      ? _маршруты[(string)Маршрут_Box.SelectedItem] + 2 : 0;
                        break;
                }

                p.наряд = Наряд_Box.SelectedIndex;

                // ★ Только режим спавна — какие именно координаты/индекс остановки
                //   сохранять, решает SaveSpawnDataForCurrentPlayer() по этому режиму.
                p.spawnMode = comboBox_spawnCamera.SelectedIndex;

                настройки.игроки[current_player] = p;

                // ★ Централизованное сохранение spawnStopIndex / spawnX / spawnY.
                //   Прямые присваивания убраны — иначе при переключении режима
                //   сохранялись бы «мусорные» значения из скрытых полей (0,0 / -1).
                SaveSpawnDataForCurrentPlayer();
            }

            // ─── Переключаемся на нового выбранного игрока ───
            current_player = Players_List.SelectedIndex;
            if (current_player < 0 || current_player >= настройки.игроки.Length)
            {
                Players_Box.Visible = false;
                return;
            }

            var player = настройки.игроки[current_player];
            Players_Box.Visible = true;

            // Восстанавливаем Управление (input device).
            int selectedIndex = -1;
            for (int i = 0; i < MyDirectInput.DeviceGuids.Length; i++)
            {
                if (player.inputGuid == MyDirectInput.DeviceGuids[i]) { selectedIndex = i; break; }
            }
            Управление_Box.SelectedIndex = selectedIndex;

            // Восстанавливаем ПС / маршрут / наряд.
            if (!string.IsNullOrEmpty(player.подвижнойСостав))
                ПодвижнойСостав_Box.SelectedItem = player.подвижнойСостав;

            RouteIndex = player.маршрут;
            Наряд_Box.SelectedIndex = (player.наряд < Наряд_Box.Items.Count) ? player.наряд : 0;

            // ★ Восстанавливаем режим спавна камеры.
            int spawnMode = (player.spawnMode >= 0 && player.spawnMode <= 2) ? player.spawnMode : 0;

            // ★ Программный Set не должен писать в структуру — поля ещё старые.
            _suppressSpawnSave = true;
            comboBox_spawnCamera.SelectedIndex = spawnMode;
            _suppressSpawnSave = false;

            // Восстановление UI делаем явно — handler уже отработал (без save/restore).
            RestoreSpawnUIForCurrentPlayer(spawnMode);

            // ★ Синхронизируем имя игрока в сетевой вкладке с именем выбранного игрока.
            //   Не перезаписываем, если пользователь вручную что-то вписал и поле не пустое
            //   и не совпадает с именами в списке — это его осознанный ввод.
            if (Network_PlayerName_Box != null && current_player >= 0
                && current_player < настройки.игроки.Length)
            {
                string selectedName = настройки.игроки[current_player].имя;
                if (!string.IsNullOrEmpty(selectedName))
                {
                    string cur = Network_PlayerName_Box.Text.Trim();
                    bool matchesAnyPlayer = false;
                    for (int i = 0; i < настройки.игроки.Length; i++)
                    {
                        if (cur == настройки.игроки[i].имя) { matchesAnyPlayer = true; break; }
                    }

                    // обновляем: либо поле пусто, либо оно было именем другого игрока
                    if (string.IsNullOrEmpty(cur) || matchesAnyPlayer)
                        Network_PlayerName_Box.Text = selectedName;
                }
            }
        }

        private void UpdateTramsCount()
		{
			if (world == null)
			{
				return;
			}
			int num = StartTime_Box.Time_Seconds;
			if (num < 10800)
			{
				num += 86400;
			}
			int num2 = 0;
			int num3 = 0;
			Route[] маршруты = world.маршруты;
			for (int i = 0; i < маршруты.Length; i++)
			{
				Order[] orders = маршруты[i].orders;
				foreach (Order order in orders)
				{
					if (order.рейсы.Length == 0 || order.рейсы[order.рейсы.Length - 1].время_прибытия <= (double)num)
					{
						continue;
					}
					bool flag = false;
					for (int k = 0; k < order.рейсы.Length; k++)
					{
						if (!((double)num >= order.рейсы[k].время_прибытия))
						{
							flag = (double)num < order.рейсы[k].время_отправления && order.рейсы[k].дорога_отправления == order.парк.выезд;
							break;
						}
					}
					if (flag)
					{
						num3++;
					}
					else
					{
						num2++;
					}
				}
			}
			Compute_TCount_label.Text = num2 + "\n" + num3;
		}

		private void Маршрут_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
			Наряд_Box.Items.Clear();
			Наряд_Box.Items.Add(Localization.current_.empty);
			if (Маршрут_Box.SelectedIndex > 0)
			{
				if (Маршрут_Box.SelectedIndex == 1)
				{
					Наряд_Box.Items.Add(Localization.current_.random);
				}
				else if (world.маршруты[_маршруты[(string)Маршрут_Box.SelectedItem]].orders.Length != 0)
				{
					Наряд_Box.Items.Add(Localization.current_.random);
					Order[] orders = world.маршруты[_маршруты[(string)Маршрут_Box.SelectedItem]].orders;
					foreach (Order order in orders)
					{
						string text = order.номер + " (";
						if (order.рейсы.Length != 0)
						{
							string text2 = text;
							text = text2 + order.рейсы[0].str_время_отправления + " - " + order.рейсы[order.рейсы.Length - 1].str_время_прибытия + ", ";
						}
						text = text + order.парк.название + ")";
						Наряд_Box.Items.Add(text);
					}
				}
			}
			Наряд_Box.SelectedIndex = 0;
		}

		private void ПодвижнойСостав_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
			_видТранспорта = _транспорт[(string)ПодвижнойСостав_Box.SelectedItem];
			UpdateRoutes(_видТранспорта);
			UpdateМаршрутBox();
		}

		private void UpdateМаршрутBox()
		{
			Маршрут_Box.Items.Clear();
			Маршрут_Box.Items.Add(Localization.current_.empty);
			foreach (string key in _маршруты.Keys)
			{
				Маршрут_Box.Items.Add(key);
			}
			if (Маршрут_Box.Items.Count > 1)
			{
				Маршрут_Box.Items.Insert(1, Localization.current_.random);
			}
			Маршрут_Box.SelectedIndex = 0;
		}

		private void UpdateRoutes(int видТранспорта)
		{
			_маршруты.Clear();
			_routeFromIndex.Clear();
			for (int i = 0; i < world.маршруты.Length; i++)
			{
				Route route = world.маршруты[i];
				if (route.typeOfTransport == видТранспорта)
				{
					_маршруты[route.number] = i;
					_routeFromIndex[i] = route.number;
				}
			}
		}

		private void UpdateLocalization()
		{
			Lang_Box.Items.Clear();
			Lang_Box.SelectedIndex = -1;
			for (int i = 0; i < Localization.localizations.Count; i++)
			{
				Lang_Box.Items.Add(Localization.localizations[i].name);
				if (Localization.localizations[i].name == настройки.language)
				{
					Lang_Box.SelectedIndex = i;
				}
			}
			if (Localization.localizations.Count > 0 && Lang_Box.SelectedIndex == -1)
			{
				Lang_Box.SelectedIndex = 0;
			}
		}

		private void Lang_BoxSelectedIndexChanged(object sender, EventArgs e)
		{
			if (Lang_Box.SelectedIndex < 0)
			{
				return;
			}
			Localization.current_ = Localization.localizations[Lang_Box.SelectedIndex];
			настройки.language = Localization.current_.name;
			Localization.ApplyLocalization(this);
            // Динамические строки сети пересоберутся при следующем тике таймера
            // или при следующем клике пользователя — здесь только сбрасываем статус,
            // чтобы не висел текст на старом языке.
            if (Network_Status_Label != null)
                Network_Status_Label.Text = "";
            // ★ Новые строки — после ApplyLocalization.
            RebuildSpawnCameraList();
            if (Остановка_Box != null && Остановка_Box.Visible)
                PopulateStops();
            if (dialog != null)
			{
				Localization.ApplyLocalization(dialog);
				RefreshScreenOptions();
			}
			if (Маршрут_Box.Items.Count > 0)
			{
				Маршрут_Box.Items[0] = Localization.current_.empty;
				if (Маршрут_Box.Items.Count > 2)
				{
					Маршрут_Box.Items[1] = Localization.current_.random;
				}
			}
            this.Text = Localization.current_.name_game ?? "Trancity";
        }

		private void Control_buttonClick(object sender, EventArgs e)
		{
            int playerIndex = current_player >= 0 ? current_player : 0;
            int playerCount = Math.Max(1, настройки.игроки.Length);
            using (var form = new UserControlForm(playerIndex, playerCount))
                form.ShowDialog(this);
        }

		protected override void Dispose(bool disposing)
		{
			if (disposing && components != null)
			{
				components.Dispose();
			}
			base.Dispose(disposing);
		}

        private void spawnCamera_Click(object sender, EventArgs e)
        {

        }

        private void comboBox_spawnCamera_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (comboBox_spawnCamera.SelectedIndex < 0) return;

            // ★ Сохраняем только когда пользователь САМ кликнул по combo.
            //   Программный Set из UpdatePlayers не должен ничего писать —
            //   в этот момент поля ещё показывают данные другого игрока.
            if (!_suppressSpawnSave)
                SaveSpawnDataForCurrentPlayer();

            int mode = comboBox_spawnCamera.SelectedIndex;

            bool showTransport = (mode == 0);
            bool showStop = (mode == 1);
            bool showCoords = (mode == 2);

            ПодвижнойСостав_Box.Visible = showTransport;
            Transport_label.Visible = showTransport;
            Маршрут_Box.Visible = showTransport;
            Route_label.Visible = showTransport;
            Наряд_Box.Visible = showTransport;
            Order_label.Visible = showTransport;

            Остановка_Box.Visible = showStop;
            Остановка_Label.Visible = showStop;

            CoordX_UpDown.Visible = showCoords;
            CoordX_Label.Visible = showCoords;
            CoordY_UpDown.Visible = showCoords;
            CoordY_Label.Visible = showCoords;

            Управление_Box.Visible = true;
            Control_label.Visible = true;

            if (!_suppressSpawnSave)
                RestoreSpawnUIForCurrentPlayer(mode);
        }

        private void SaveSpawnDataForCurrentPlayer()
        {
            if (current_player < 0 || current_player >= настройки.игроки.Length) return;
            if (CoordX_UpDown == null || CoordY_UpDown == null) return;
            if (comboBox_spawnCamera == null || comboBox_spawnCamera.SelectedIndex < 0) return;

            var p = настройки.игроки[current_player];
            int mode = comboBox_spawnCamera.SelectedIndex;

            if (mode == 1 && Остановка_Box != null && Остановка_Box.SelectedIndex >= 0)
                p.spawnStopIndex = Остановка_Box.SelectedIndex;

            if (mode == 2)
            {
                p.spawnX = (double)CoordX_UpDown.Value;
                p.spawnY = (double)CoordY_UpDown.Value;
            }
            // для mode == 0 ничего не трогаем — у игрока сохранены его прошлые значения
            // от режимов 1 и 2, и они должны пережить переключение.

            настройки.игроки[current_player] = p;
        }

        private void RestoreSpawnUIForCurrentPlayer(int mode)
        {
            if (current_player < 0 || current_player >= настройки.игроки.Length) return;
            var p = настройки.игроки[current_player];

            if (mode == 1)
            {
                PopulateStops();
                if (p.spawnStopIndex >= 0 && p.spawnStopIndex < Остановка_Box.Items.Count)
                    Остановка_Box.SelectedIndex = p.spawnStopIndex;
                else if (Остановка_Box.Items.Count > 0)
                    Остановка_Box.SelectedIndex = 0;
            }
            else if (mode == 2)
            {
                decimal x = (decimal)p.spawnX;
                decimal y = (decimal)p.spawnY;
                if (x < CoordX_UpDown.Minimum) x = CoordX_UpDown.Minimum;
                if (x > CoordX_UpDown.Maximum) x = CoordX_UpDown.Maximum;
                if (y < CoordY_UpDown.Minimum) y = CoordY_UpDown.Minimum;
                if (y > CoordY_UpDown.Maximum) y = CoordY_UpDown.Maximum;
                CoordX_UpDown.Value = x;
                CoordY_UpDown.Value = y;
            }
        }

        private void Network_Enable_Changed(object sender, EventArgs e)
        {
            bool on = Network_Enable_Box.Checked;
            Network_Host_Radio.Enabled = on;
            Network_Client_Radio.Enabled = on;
            Network_Port_UpDown.Enabled = on;
            Network_PlayerName_Box.Enabled = on;
            Network_Games_List.Enabled = on;
            Network_Refresh_Button.Enabled = on;
            Network_Connect_Button.Enabled = on;
            Network_ManualIp_Box.Enabled = on;

            if (on)
            {
                if (!Network_Host_Radio.Checked && !Network_Client_Radio.Checked)
                    Network_Client_Radio.Checked = true;
                if (_discovery == null)
                    _discovery = new NetGame();
                _discovery.StartDiscoveryOnly();
                Network_Timer.Start();
            }
            else
            {
                Network_Timer.Stop();
                if (_discovery != null) { _discovery.Stop(); }
                Network_Games_List.Items.Clear();
                Network_Status_Label.Text = "";
            }
        }

        private void Network_Mode_Changed(object sender, EventArgs e)
        {
            bool isClient = Network_Client_Radio.Checked;
            Network_Games_List.Enabled = isClient;
            Network_Refresh_Button.Enabled = isClient;
            Network_Connect_Button.Enabled = isClient;
            Network_ManualIp_Box.Enabled = isClient;
            Network_Port_UpDown.Enabled = !isClient || true; // порт нужен и клиенту — там он свой
        }

        private void Network_Refresh_Click(object sender, EventArgs e)
        {
            if (_discovery == null) return;
            Network_Games_List.Items.Clear();
            var games = _discovery.GetDiscoveredGames();
            foreach (var g in games) Network_Games_List.Items.Add(g);
            Network_Status_Label.Text = games.Count > 0
               ? (Localization.current_.net_status_found + " " + games.Count)
                 : Localization.current_.net_status_empty;
        }

        private void Network_Timer_Tick(object sender, EventArgs e)
        {
            if (_discovery == null) return;
            // Автообновление, чтобы не приходилось жать кнопку.
            var games = _discovery.GetDiscoveredGames();
            int oldSel = Network_Games_List.SelectedIndex;
            Network_Games_List.BeginUpdate();
            Network_Games_List.Items.Clear();
            foreach (var g in games) Network_Games_List.Items.Add(g);
            if (oldSel >= 0 && oldSel < Network_Games_List.Items.Count)
                Network_Games_List.SelectedIndex = oldSel;
            Network_Games_List.EndUpdate();
        }

        private void Network_Connect_Click(object sender, EventArgs e)
        {
            string ip = null;
            var sel = Network_Games_List.SelectedItem as NetGame.DiscoveredGame;
            if (sel != null) ip = sel.Host;

            // ★ Fallback: если пользователь ничего не выбрал, но список не пуст —
            //   берём первую же найденную игру.
            if (string.IsNullOrEmpty(ip) && Network_Games_List.Items.Count > 0)
            {
                var g0 = Network_Games_List.Items[0] as NetGame.DiscoveredGame;
                if (g0 != null) ip = g0.Host;
            }

            if (string.IsNullOrEmpty(ip)) ip = Network_ManualIp_Box.Text.Trim();
            if (string.IsNullOrEmpty(ip))
            {
                MessageBox.Show(Localization.current_.net_ip_required,
                 Localization.current_.name_game ?? "Trancity",
                  MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Network_ManualIp_Box.Text = ip;
            Network_Status_Label.Text = Localization.current_.net_target + " " + ip + ":" +
                            (int)Network_Port_UpDown.Value;

            настройки.networkEnabled = true;
            настройки.networkRole = 2;
            настройки.networkIp = ip;
            настройки.networkPort = (int)Network_Port_UpDown.Value;
            настройки.networkPlayerName = Network_PlayerName_Box.Text.Trim();
        }

        /// <summary>
        /// Формирует строку типа остановки: "трам", "тролл", "авт" или через дефис.
        /// </summary>
        private string FormatStopType(Stop s)
        {
            if (s == null || s.typeOfTransport == null) return "?";

            bool tram = false;
            bool troll = false;
            bool bus = false;

            // TypeOfTransport имеет индексатор [0..2] и не имеет Length.
            // По коду загрузки города там всегда 3 слота.
            try { tram = s.typeOfTransport[0]; } catch { }
            try { troll = s.typeOfTransport[1]; } catch { }
            try { bus = s.typeOfTransport[2]; } catch { }

            System.Collections.Generic.List<string> parts =
                new System.Collections.Generic.List<string>();
            if (tram) parts.Add(Localization.current_.stop_trams);
            if (troll) parts.Add(Localization.current_.stop_trol);
            if (bus) parts.Add(Localization.current_.stop_auto);

            if (parts.Count == 0) return "?";

            string res = parts[0];
            for (int i = 1; i < parts.Count; i++) res += "-" + parts[i];
            return res;
        }

        private void PopulateStops()
        {
            Остановка_Box.Items.Clear();
            if (world == null || world.остановки == null) return;

            for (int i = 0; i < world.остановки.Count; i++)
            {
                Stop s = world.остановки[i];

                // ★ Индекс в ComboBox ДОЛЖЕН совпадать с индексом в world.остановки,
                //   иначе спавн окажется на чужой остановке. Даже null-элемент пишем.
                if (s == null)
                {
                    Остановка_Box.Items.Add("<пустая " + i + ">");
                    continue;
                }

                string name = string.IsNullOrEmpty(s.название) ? ("Остановка " + i) : s.название;
                string type = FormatStopType(s);
                Остановка_Box.Items.Add(name + " (" + type + ")");
            }

            if (Остановка_Box.Items.Count > 0 && Остановка_Box.SelectedIndex < 0)
                Остановка_Box.SelectedIndex = 0;
        }

        private void InitializeComponent()
		{
            this.components = new System.ComponentModel.Container();
            this.Launch_Buttton = new System.Windows.Forms.Button();
            this.Exit_Button = new System.Windows.Forms.Button();
            this.AutoControl_Box = new System.Windows.Forms.CheckBox();
            this.Time_label = new System.Windows.Forms.Label();
            this.TransportCount_label = new System.Windows.Forms.Label();
            this.RotateCamera_Box = new System.Windows.Forms.CheckBox();
            this.Tab_Control = new System.Windows.Forms.TabControl();
            this.Options_Page = new System.Windows.Forms.TabPage();
            this.Options_Group = new System.Windows.Forms.GroupBox();
            this.Lang_Box = new System.Windows.Forms.ComboBox();
            this.Compute_TCount_label = new System.Windows.Forms.Label();
            this.InParkCount_label = new System.Windows.Forms.Label();
            this.OnRouteCount_label = new System.Windows.Forms.Label();
            this.City_Name_label = new System.Windows.Forms.Label();
            this.LoadCity_Button = new System.Windows.Forms.Button();
            this.StartTime_Box = new Trancity.TimeBox();
            this.InvArrows_Box = new System.Windows.Forms.CheckBox();
            this.City_label = new System.Windows.Forms.Label();
            this.Langugage_label = new System.Windows.Forms.Label();
            this.Players_Page = new System.Windows.Forms.TabPage();
            this.Players_Box = new System.Windows.Forms.GroupBox();
            this.comboBox_spawnCamera = new System.Windows.Forms.ComboBox();
            this.spawnCamera = new System.Windows.Forms.Label();
            this.Управление_Box = new System.Windows.Forms.ComboBox();
            this.Control_label = new System.Windows.Forms.Label();
            this.Order_label = new System.Windows.Forms.Label();
            this.Route_label = new System.Windows.Forms.Label();
            this.Наряд_Box = new System.Windows.Forms.ComboBox();
            this.Маршрут_Box = new System.Windows.Forms.ComboBox();
            this.ПодвижнойСостав_Box = new System.Windows.Forms.ComboBox();
            this.Transport_label = new System.Windows.Forms.Label();
            this.Остановка_Box = new System.Windows.Forms.ComboBox();
            this.Остановка_Label = new System.Windows.Forms.Label();
            this.CoordX_UpDown = new System.Windows.Forms.NumericUpDown();
            this.CoordY_UpDown = new System.Windows.Forms.NumericUpDown();
            this.CoordX_Label = new System.Windows.Forms.Label();
            this.CoordY_Label = new System.Windows.Forms.Label();
            this.Remove_Button = new System.Windows.Forms.Button();
            this.Name_Box = new System.Windows.Forms.TextBox();
            this.Add_Button = new System.Windows.Forms.Button();
            this.Players_List = new System.Windows.Forms.CheckedListBox();
            this.DirectX_Page = new System.Windows.Forms.TabPage();
            this.DirectX_Box = new System.Windows.Forms.GroupBox();
            this.Screen_Button = new System.Windows.Forms.Button();
            this.Control_button = new System.Windows.Forms.Button();
            this.EnableShaders_Box = new System.Windows.Forms.CheckBox();
            this.Screen_Size_label = new System.Windows.Forms.Label();
            this.NonExclusiveMouse_Box = new System.Windows.Forms.CheckBox();
            this.Splines_Cond_label = new System.Windows.Forms.Label();
            this.NonExclusiveKeyboard_Box = new System.Windows.Forms.CheckBox();
            this.Vertex_label = new System.Windows.Forms.Label();
            this.NoStops_Box = new System.Windows.Forms.CheckBox();
            this.VertexProcessing_Box = new System.Windows.Forms.ComboBox();
            this.EnableSound_Box = new System.Windows.Forms.CheckBox();
            this.Volume_TrackBar = new System.Windows.Forms.TrackBar();
            this.Rail_Box = new System.Windows.Forms.TrackBar();
            this.Network_Page = new System.Windows.Forms.TabPage();
            this.Network_Enable_Box = new System.Windows.Forms.CheckBox();
            this.Network_Host_Radio = new System.Windows.Forms.RadioButton();
            this.Network_Client_Radio = new System.Windows.Forms.RadioButton();
            this.Network_Port_Label = new System.Windows.Forms.Label();
            this.Network_Port_UpDown = new System.Windows.Forms.NumericUpDown();
            this.Network_PlayerName_Label = new System.Windows.Forms.Label();
            this.Network_PlayerName_Box = new System.Windows.Forms.TextBox();
            this.Network_Games_Label = new System.Windows.Forms.Label();
            this.Network_Games_List = new System.Windows.Forms.ListBox();
            this.Network_Refresh_Button = new System.Windows.Forms.Button();
            this.Network_Connect_Button = new System.Windows.Forms.Button();
            this.Network_Ip_Label = new System.Windows.Forms.Label();
            this.Network_ManualIp_Box = new System.Windows.Forms.TextBox();
            this.Network_Status_Label = new System.Windows.Forms.Label();
            this.Editor_Button = new System.Windows.Forms.Button();
            this.LoadCity_Dialog = new System.Windows.Forms.OpenFileDialog();
            this.Network_Timer = new System.Windows.Forms.Timer(this.components);
            this.Tab_Control.SuspendLayout();
            this.Options_Page.SuspendLayout();
            this.Options_Group.SuspendLayout();
            this.Players_Page.SuspendLayout();
            this.Players_Box.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.CoordX_UpDown)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.CoordY_UpDown)).BeginInit();
            this.DirectX_Page.SuspendLayout();
            this.DirectX_Box.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.Volume_TrackBar)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.Rail_Box)).BeginInit();
            this.Network_Page.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.Network_Port_UpDown)).BeginInit();
            this.SuspendLayout();
            // 
            // Launch_Buttton
            // 
            this.Launch_Buttton.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left)));
            this.Launch_Buttton.DialogResult = System.Windows.Forms.DialogResult.OK;
            this.Launch_Buttton.Location = new System.Drawing.Point(45, 360);
            this.Launch_Buttton.Name = "Launch_Buttton";
            this.Launch_Buttton.Size = new System.Drawing.Size(115, 35);
            this.Launch_Buttton.TabIndex = 0;
            this.Launch_Buttton.Text = "Запустить!";
            // 
            // Exit_Button
            // 
            this.Exit_Button.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right)));
            this.Exit_Button.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            this.Exit_Button.Location = new System.Drawing.Point(315, 360);
            this.Exit_Button.Name = "Exit_Button";
            this.Exit_Button.Size = new System.Drawing.Size(115, 35);
            this.Exit_Button.TabIndex = 1;
            this.Exit_Button.Text = "Выход";
            // 
            // AutoControl_Box
            // 
            this.AutoControl_Box.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.AutoControl_Box.Location = new System.Drawing.Point(30, 213);
            this.AutoControl_Box.Name = "AutoControl_Box";
            this.AutoControl_Box.Size = new System.Drawing.Size(320, 17);
            this.AutoControl_Box.TabIndex = 3;
            this.AutoControl_Box.Text = "Начать с автоматическим управлением";
            // 
            // Time_label
            // 
            this.Time_label.AutoSize = true;
            this.Time_label.Location = new System.Drawing.Point(30, 65);
            this.Time_label.Name = "Time_label";
            this.Time_label.Size = new System.Drawing.Size(115, 13);
            this.Time_label.TabIndex = 0;
            this.Time_label.Text = "Начальное время:";
            // 
            // TransportCount_label
            // 
            this.TransportCount_label.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left)));
            this.TransportCount_label.AutoSize = true;
            this.TransportCount_label.Location = new System.Drawing.Point(30, 93);
            this.TransportCount_label.Name = "TransportCount_label";
            this.TransportCount_label.Size = new System.Drawing.Size(101, 13);
            this.TransportCount_label.TabIndex = 0;
            this.TransportCount_label.Text = "Количество ПС:";
            // 
            // RotateCamera_Box
            // 
            this.RotateCamera_Box.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.RotateCamera_Box.Location = new System.Drawing.Point(30, 243);
            this.RotateCamera_Box.Name = "RotateCamera_Box";
            this.RotateCamera_Box.Size = new System.Drawing.Size(320, 17);
            this.RotateCamera_Box.TabIndex = 3;
            this.RotateCamera_Box.Text = "Поворачивать камеру вместе с ПС";
            // 
            // Tab_Control
            // 
            this.Tab_Control.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.Tab_Control.Appearance = System.Windows.Forms.TabAppearance.Buttons;
            this.Tab_Control.Controls.Add(this.Options_Page);
            this.Tab_Control.Controls.Add(this.Players_Page);
            this.Tab_Control.Controls.Add(this.DirectX_Page);
            this.Tab_Control.Controls.Add(this.Network_Page);
            this.Tab_Control.ItemSize = new System.Drawing.Size(96, 21);
            this.Tab_Control.Location = new System.Drawing.Point(35, 17);
            this.Tab_Control.Name = "Tab_Control";
            this.Tab_Control.SelectedIndex = 0;
            this.Tab_Control.Size = new System.Drawing.Size(404, 325);
            this.Tab_Control.SizeMode = System.Windows.Forms.TabSizeMode.Fixed;
            this.Tab_Control.TabIndex = 3;
            // 
            // Options_Page
            // 
            this.Options_Page.Controls.Add(this.Options_Group);
            this.Options_Page.Location = new System.Drawing.Point(4, 25);
            this.Options_Page.Name = "Options_Page";
            this.Options_Page.Size = new System.Drawing.Size(396, 296);
            this.Options_Page.TabIndex = 0;
            this.Options_Page.Text = "Общие настройки";
            // 
            // Options_Group
            // 
            this.Options_Group.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.Options_Group.BackColor = System.Drawing.Color.Transparent;
            this.Options_Group.Controls.Add(this.Lang_Box);
            this.Options_Group.Controls.Add(this.Compute_TCount_label);
            this.Options_Group.Controls.Add(this.InParkCount_label);
            this.Options_Group.Controls.Add(this.OnRouteCount_label);
            this.Options_Group.Controls.Add(this.City_Name_label);
            this.Options_Group.Controls.Add(this.LoadCity_Button);
            this.Options_Group.Controls.Add(this.StartTime_Box);
            this.Options_Group.Controls.Add(this.InvArrows_Box);
            this.Options_Group.Controls.Add(this.AutoControl_Box);
            this.Options_Group.Controls.Add(this.City_label);
            this.Options_Group.Controls.Add(this.Langugage_label);
            this.Options_Group.Controls.Add(this.Time_label);
            this.Options_Group.Controls.Add(this.TransportCount_label);
            this.Options_Group.Controls.Add(this.RotateCamera_Box);
            this.Options_Group.Font = new System.Drawing.Font("Verdana", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
            this.Options_Group.Location = new System.Drawing.Point(6, 4);
            this.Options_Group.Name = "Options_Group";
            this.Options_Group.Size = new System.Drawing.Size(385, 283);
            this.Options_Group.TabIndex = 2;
            this.Options_Group.TabStop = false;
            // 
            // Lang_Box
            // 
            this.Lang_Box.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.Lang_Box.FormattingEnabled = true;
            this.Lang_Box.Location = new System.Drawing.Point(217, 165);
            this.Lang_Box.Name = "Lang_Box";
            this.Lang_Box.Size = new System.Drawing.Size(138, 21);
            this.Lang_Box.TabIndex = 11;
            this.Lang_Box.SelectedIndexChanged += new System.EventHandler(this.Lang_BoxSelectedIndexChanged);
            // 
            // Compute_TCount_label
            // 
            this.Compute_TCount_label.Location = new System.Drawing.Point(308, 88);
            this.Compute_TCount_label.Name = "Compute_TCount_label";
            this.Compute_TCount_label.Size = new System.Drawing.Size(42, 26);
            this.Compute_TCount_label.TabIndex = 10;
            this.Compute_TCount_label.Text = "0";
            this.Compute_TCount_label.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // InParkCount_label
            // 
            this.InParkCount_label.Location = new System.Drawing.Point(217, 101);
            this.InParkCount_label.Name = "InParkCount_label";
            this.InParkCount_label.Size = new System.Drawing.Size(85, 13);
            this.InParkCount_label.TabIndex = 10;
            this.InParkCount_label.Text = "в парке:";
            this.InParkCount_label.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // OnRouteCount_label
            // 
            this.OnRouteCount_label.Location = new System.Drawing.Point(217, 88);
            this.OnRouteCount_label.Name = "OnRouteCount_label";
            this.OnRouteCount_label.Size = new System.Drawing.Size(85, 13);
            this.OnRouteCount_label.TabIndex = 10;
            this.OnRouteCount_label.Text = "на линии:";
            this.OnRouteCount_label.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            // 
            // City_Name_label
            // 
            this.City_Name_label.AutoSize = true;
            this.City_Name_label.Location = new System.Drawing.Point(83, 35);
            this.City_Name_label.Name = "City_Name_label";
            this.City_Name_label.Size = new System.Drawing.Size(80, 13);
            this.City_Name_label.TabIndex = 9;
            this.City_Name_label.Text = "не загружен";
            // 
            // LoadCity_Button
            // 
            this.LoadCity_Button.Location = new System.Drawing.Point(217, 30);
            this.LoadCity_Button.Name = "LoadCity_Button";
            this.LoadCity_Button.Size = new System.Drawing.Size(138, 23);
            this.LoadCity_Button.TabIndex = 8;
            this.LoadCity_Button.Text = "Загрузить...";
            this.LoadCity_Button.UseVisualStyleBackColor = true;
            this.LoadCity_Button.Click += new System.EventHandler(this.LoadCity_Button_Click);
            // 
            // StartTime_Box
            // 
            this.StartTime_Box.Font = new System.Drawing.Font("Verdana", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
            this.StartTime_Box.Hours = 0;
            this.StartTime_Box.Location = new System.Drawing.Point(217, 62);
            this.StartTime_Box.MinimumSize = new System.Drawing.Size(40, 21);
            this.StartTime_Box.Minutes = 0;
            this.StartTime_Box.Name = "StartTime_Box";
            this.StartTime_Box.Seconds = 0;
            this.StartTime_Box.Size = new System.Drawing.Size(138, 21);
            this.StartTime_Box.TabIndex = 6;
            this.StartTime_Box.Time = new System.DateTime(((long)(0)));
            this.StartTime_Box.Time_Minutes = 0;
            this.StartTime_Box.Time_Seconds = 0;
            this.StartTime_Box.ViewSeconds = true;
            this.StartTime_Box.TimeChanged += new System.EventHandler(this.StartTime_Box_TimeChanged);
            // 
            // InvArrows_Box
            // 
            this.InvArrows_Box.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.InvArrows_Box.Location = new System.Drawing.Point(30, 123);
            this.InvArrows_Box.Name = "InvArrows_Box";
            this.InvArrows_Box.Size = new System.Drawing.Size(320, 17);
            this.InvArrows_Box.TabIndex = 3;
            this.InvArrows_Box.Text = "Переключение стрелок под током налево";
            // 
            // City_label
            // 
            this.City_label.AutoSize = true;
            this.City_label.Location = new System.Drawing.Point(30, 35);
            this.City_label.Name = "City_label";
            this.City_label.Size = new System.Drawing.Size(47, 13);
            this.City_label.TabIndex = 0;
            this.City_label.Text = "Город:";
            // 
            // Langugage_label
            // 
            this.Langugage_label.AutoSize = true;
            this.Langugage_label.Location = new System.Drawing.Point(30, 168);
            this.Langugage_label.Name = "Langugage_label";
            this.Langugage_label.Size = new System.Drawing.Size(42, 13);
            this.Langugage_label.TabIndex = 0;
            this.Langugage_label.Text = "Язык:";
            // 
            // Players_Page
            // 
            this.Players_Page.BackColor = System.Drawing.Color.Transparent;
            this.Players_Page.Controls.Add(this.Players_Box);
            this.Players_Page.Controls.Add(this.Remove_Button);
            this.Players_Page.Controls.Add(this.Name_Box);
            this.Players_Page.Controls.Add(this.Add_Button);
            this.Players_Page.Controls.Add(this.Players_List);
            this.Players_Page.Location = new System.Drawing.Point(4, 25);
            this.Players_Page.Name = "Players_Page";
            this.Players_Page.Size = new System.Drawing.Size(396, 296);
            this.Players_Page.TabIndex = 1;
            this.Players_Page.Text = "Настройки игроков";
            // 
            // Players_Box
            // 
            this.Players_Box.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.Players_Box.Controls.Add(this.comboBox_spawnCamera);
            this.Players_Box.Controls.Add(this.spawnCamera);
            this.Players_Box.Controls.Add(this.Управление_Box);
            this.Players_Box.Controls.Add(this.Control_label);
            this.Players_Box.Controls.Add(this.Order_label);
            this.Players_Box.Controls.Add(this.Route_label);
            this.Players_Box.Controls.Add(this.Наряд_Box);
            this.Players_Box.Controls.Add(this.Маршрут_Box);
            this.Players_Box.Controls.Add(this.ПодвижнойСостав_Box);
            this.Players_Box.Controls.Add(this.Transport_label);
            this.Players_Box.Controls.Add(this.Остановка_Box);
            this.Players_Box.Controls.Add(this.Остановка_Label);
            this.Players_Box.Controls.Add(this.CoordX_UpDown);
            this.Players_Box.Controls.Add(this.CoordY_UpDown);
            this.Players_Box.Controls.Add(this.CoordX_Label);
            this.Players_Box.Controls.Add(this.CoordY_Label);
            this.Players_Box.Font = new System.Drawing.Font("Verdana", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
            this.Players_Box.Location = new System.Drawing.Point(6, 59);
            this.Players_Box.Name = "Players_Box";
            this.Players_Box.Size = new System.Drawing.Size(385, 228);
            this.Players_Box.TabIndex = 3;
            this.Players_Box.TabStop = false;
            // 
            // comboBox_spawnCamera
            // 
            this.comboBox_spawnCamera.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.comboBox_spawnCamera.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.comboBox_spawnCamera.Location = new System.Drawing.Point(166, 18);
            this.comboBox_spawnCamera.Name = "comboBox_spawnCamera";
            this.comboBox_spawnCamera.Size = new System.Drawing.Size(189, 21);
            this.comboBox_spawnCamera.TabIndex = 3;
            this.comboBox_spawnCamera.SelectedIndexChanged += new System.EventHandler(this.comboBox_spawnCamera_SelectedIndexChanged);
            // 
            // spawnCamera
            // 
            this.spawnCamera.AutoSize = true;
            this.spawnCamera.Location = new System.Drawing.Point(30, 21);
            this.spawnCamera.Name = "spawnCamera";
            this.spawnCamera.Size = new System.Drawing.Size(97, 13);
            this.spawnCamera.TabIndex = 2;
            this.spawnCamera.Text = "Спавн камеры:";
            this.spawnCamera.Click += new System.EventHandler(this.spawnCamera_Click);
            // 
            // Управление_Box
            // 
            this.Управление_Box.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.Управление_Box.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.Управление_Box.Location = new System.Drawing.Point(166, 61);
            this.Управление_Box.Name = "Управление_Box";
            this.Управление_Box.Size = new System.Drawing.Size(189, 21);
            this.Управление_Box.TabIndex = 1;
            // 
            // Control_label
            // 
            this.Control_label.AutoSize = true;
            this.Control_label.Location = new System.Drawing.Point(30, 64);
            this.Control_label.Name = "Control_label";
            this.Control_label.Size = new System.Drawing.Size(83, 13);
            this.Control_label.TabIndex = 0;
            this.Control_label.Text = "Управление:";
            // 
            // Order_label
            // 
            this.Order_label.AutoSize = true;
            this.Order_label.Location = new System.Drawing.Point(30, 154);
            this.Order_label.Name = "Order_label";
            this.Order_label.Size = new System.Drawing.Size(49, 13);
            this.Order_label.TabIndex = 0;
            this.Order_label.Text = "Наряд:";
            // 
            // Route_label
            // 
            this.Route_label.AutoSize = true;
            this.Route_label.Location = new System.Drawing.Point(30, 124);
            this.Route_label.Name = "Route_label";
            this.Route_label.Size = new System.Drawing.Size(63, 13);
            this.Route_label.TabIndex = 0;
            this.Route_label.Text = "Маршрут:";
            // 
            // Наряд_Box
            // 
            this.Наряд_Box.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.Наряд_Box.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.Наряд_Box.Items.AddRange(new object[] {
            "Нет",
            "Случайный",
            "1",
            "2",
            "3",
            "4",
            "5"});
            this.Наряд_Box.Location = new System.Drawing.Point(166, 151);
            this.Наряд_Box.Name = "Наряд_Box";
            this.Наряд_Box.Size = new System.Drawing.Size(189, 21);
            this.Наряд_Box.TabIndex = 1;
            // 
            // Маршрут_Box
            // 
            this.Маршрут_Box.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.Маршрут_Box.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.Маршрут_Box.Items.AddRange(new object[] {
            "Нет",
            "Случайный",
            "А",
            "1",
            "2",
            "3",
            "4",
            "5",
            "6",
            "7",
            "8",
            "9"});
            this.Маршрут_Box.Location = new System.Drawing.Point(166, 121);
            this.Маршрут_Box.Name = "Маршрут_Box";
            this.Маршрут_Box.Size = new System.Drawing.Size(189, 21);
            this.Маршрут_Box.TabIndex = 1;
            this.Маршрут_Box.SelectedIndexChanged += new System.EventHandler(this.Маршрут_Box_SelectedIndexChanged);
            // 
            // ПодвижнойСостав_Box
            // 
            this.ПодвижнойСостав_Box.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.ПодвижнойСостав_Box.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.ПодвижнойСостав_Box.Location = new System.Drawing.Point(166, 91);
            this.ПодвижнойСостав_Box.Name = "ПодвижнойСостав_Box";
            this.ПодвижнойСостав_Box.Size = new System.Drawing.Size(189, 21);
            this.ПодвижнойСостав_Box.TabIndex = 1;
            this.ПодвижнойСостав_Box.SelectedIndexChanged += new System.EventHandler(this.ПодвижнойСостав_Box_SelectedIndexChanged);
            // 
            // Transport_label
            // 
            this.Transport_label.AutoSize = true;
            this.Transport_label.Location = new System.Drawing.Point(30, 94);
            this.Transport_label.Name = "Transport_label";
            this.Transport_label.Size = new System.Drawing.Size(121, 13);
            this.Transport_label.TabIndex = 0;
            this.Transport_label.Text = "Подвижной состав:";
            // 
            // Остановка_Box
            // 
            this.Остановка_Box.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.Остановка_Box.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.Остановка_Box.Location = new System.Drawing.Point(166, 121);
            this.Остановка_Box.Name = "Остановка_Box";
            this.Остановка_Box.Size = new System.Drawing.Size(189, 21);
            this.Остановка_Box.TabIndex = 4;
            this.Остановка_Box.Visible = false;
            // 
            // Остановка_Label
            // 
            this.Остановка_Label.AutoSize = true;
            this.Остановка_Label.Location = new System.Drawing.Point(30, 124);
            this.Остановка_Label.Name = "Остановка_Label";
            this.Остановка_Label.Size = new System.Drawing.Size(74, 13);
            this.Остановка_Label.TabIndex = 5;
            this.Остановка_Label.Text = "Остановка:";
            this.Остановка_Label.Visible = false;
            // 
            // CoordX_UpDown
            // 
            this.CoordX_UpDown.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.CoordX_UpDown.Increment = new decimal(new int[] {
            100,
            0,
            0,
            0});
            this.CoordX_UpDown.Location = new System.Drawing.Point(166, 121);
            this.CoordX_UpDown.Maximum = new decimal(new int[] {
            1000000,
            0,
            0,
            0});
            this.CoordX_UpDown.Minimum = new decimal(new int[] {
            1000000,
            0,
            0,
            -2147483648});
            this.CoordX_UpDown.Name = "CoordX_UpDown";
            this.CoordX_UpDown.Size = new System.Drawing.Size(189, 21);
            this.CoordX_UpDown.TabIndex = 6;
            this.CoordX_UpDown.Visible = false;
            // 
            // CoordY_UpDown
            // 
            this.CoordY_UpDown.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.CoordY_UpDown.Increment = new decimal(new int[] {
            100,
            0,
            0,
            0});
            this.CoordY_UpDown.Location = new System.Drawing.Point(166, 151);
            this.CoordY_UpDown.Maximum = new decimal(new int[] {
            1000000,
            0,
            0,
            0});
            this.CoordY_UpDown.Minimum = new decimal(new int[] {
            1000000,
            0,
            0,
            -2147483648});
            this.CoordY_UpDown.Name = "CoordY_UpDown";
            this.CoordY_UpDown.Size = new System.Drawing.Size(189, 21);
            this.CoordY_UpDown.TabIndex = 7;
            this.CoordY_UpDown.Visible = false;
            // 
            // CoordX_Label
            // 
            this.CoordX_Label.AutoSize = true;
            this.CoordX_Label.Location = new System.Drawing.Point(30, 124);
            this.CoordX_Label.Name = "CoordX_Label";
            this.CoordX_Label.Size = new System.Drawing.Size(63, 13);
            this.CoordX_Label.TabIndex = 8;
            this.CoordX_Label.Text = "X, метры:";
            this.CoordX_Label.Visible = false;
            // 
            // CoordY_Label
            // 
            this.CoordY_Label.AutoSize = true;
            this.CoordY_Label.Location = new System.Drawing.Point(30, 154);
            this.CoordY_Label.Name = "CoordY_Label";
            this.CoordY_Label.Size = new System.Drawing.Size(60, 13);
            this.CoordY_Label.TabIndex = 9;
            this.CoordY_Label.Text = "Y, метры:";
            this.CoordY_Label.Visible = false;
            // 
            // Remove_Button
            // 
            this.Remove_Button.Location = new System.Drawing.Point(200, 25);
            this.Remove_Button.Name = "Remove_Button";
            this.Remove_Button.Size = new System.Drawing.Size(96, 27);
            this.Remove_Button.TabIndex = 2;
            this.Remove_Button.Text = "Удалить";
            this.Remove_Button.Click += new System.EventHandler(this.Remove_Button_Click);
            // 
            // Name_Box
            // 
            this.Name_Box.Location = new System.Drawing.Point(200, 0);
            this.Name_Box.Name = "Name_Box";
            this.Name_Box.Size = new System.Drawing.Size(196, 21);
            this.Name_Box.TabIndex = 1;
            this.Name_Box.Text = "Игрок 3";
            this.Name_Box.TextChanged += new System.EventHandler(this.UpdatePlayers);
            this.Name_Box.Enter += new System.EventHandler(this.Name_Box_Enter);
            this.Name_Box.Leave += new System.EventHandler(this.Name_Box_Leave);
            // 
            // Add_Button
            // 
            this.Add_Button.Location = new System.Drawing.Point(300, 25);
            this.Add_Button.Name = "Add_Button";
            this.Add_Button.Size = new System.Drawing.Size(96, 27);
            this.Add_Button.TabIndex = 2;
            this.Add_Button.Text = "Добавить";
            this.Add_Button.Click += new System.EventHandler(this.Add_Button_Click);
            // 
            // Players_List
            // 
            this.Players_List.Items.AddRange(new object[] {
            "Игрок 1",
            "Игрок 2"});
            this.Players_List.Location = new System.Drawing.Point(0, 0);
            this.Players_List.Name = "Players_List";
            this.Players_List.ScrollAlwaysVisible = true;
            this.Players_List.Size = new System.Drawing.Size(196, 52);
            this.Players_List.TabIndex = 2;
            this.Players_List.ThreeDCheckBoxes = true;
            this.Players_List.SelectedIndexChanged += new System.EventHandler(this.UpdatePlayers);
            this.Players_List.DoubleClick += new System.EventHandler(this.UpdatePlayers);
            // 
            // DirectX_Page
            // 
            this.DirectX_Page.Controls.Add(this.DirectX_Box);
            this.DirectX_Page.Location = new System.Drawing.Point(4, 25);
            this.DirectX_Page.Name = "DirectX_Page";
            this.DirectX_Page.Padding = new System.Windows.Forms.Padding(3);
            this.DirectX_Page.Size = new System.Drawing.Size(396, 296);
            this.DirectX_Page.TabIndex = 2;
            this.DirectX_Page.Text = "Настройки DirectX";
            this.DirectX_Page.UseVisualStyleBackColor = true;
            // 
            // DirectX_Box
            // 
            this.DirectX_Box.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.DirectX_Box.Controls.Add(this.Screen_Button);
            this.DirectX_Box.Controls.Add(this.Control_button);
            this.DirectX_Box.Controls.Add(this.EnableShaders_Box);
            this.DirectX_Box.Controls.Add(this.Screen_Size_label);
            this.DirectX_Box.Controls.Add(this.NonExclusiveMouse_Box);
            this.DirectX_Box.Controls.Add(this.Splines_Cond_label);
            this.DirectX_Box.Controls.Add(this.NonExclusiveKeyboard_Box);
            this.DirectX_Box.Controls.Add(this.Vertex_label);
            this.DirectX_Box.Controls.Add(this.NoStops_Box);
            this.DirectX_Box.Controls.Add(this.VertexProcessing_Box);
            this.DirectX_Box.Controls.Add(this.EnableSound_Box);
            this.DirectX_Box.Controls.Add(this.Volume_TrackBar);
            this.DirectX_Box.Controls.Add(this.Rail_Box);
            this.DirectX_Box.Font = new System.Drawing.Font("Verdana", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
            this.DirectX_Box.Location = new System.Drawing.Point(6, 4);
            this.DirectX_Box.Name = "DirectX_Box";
            this.DirectX_Box.Size = new System.Drawing.Size(385, 283);
            this.DirectX_Box.TabIndex = 12;
            this.DirectX_Box.TabStop = false;
            // 
            // Screen_Button
            // 
            this.Screen_Button.Location = new System.Drawing.Point(217, 33);
            this.Screen_Button.Name = "Screen_Button";
            this.Screen_Button.Size = new System.Drawing.Size(138, 23);
            this.Screen_Button.TabIndex = 14;
            this.Screen_Button.Text = "<Screen>";
            this.Screen_Button.UseVisualStyleBackColor = true;
            this.Screen_Button.Click += new System.EventHandler(this.Screen_ButtonClick);
            // 
            // Control_button
            // 
            this.Control_button.Location = new System.Drawing.Point(30, 62);
            this.Control_button.Name = "Control_button";
            this.Control_button.Size = new System.Drawing.Size(325, 21);
            this.Control_button.TabIndex = 13;
            this.Control_button.Text = "Управление";
            this.Control_button.UseVisualStyleBackColor = true;
            this.Control_button.Click += new System.EventHandler(this.Control_buttonClick);
            // 
            // EnableShaders_Box
            // 
            this.EnableShaders_Box.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.EnableShaders_Box.Location = new System.Drawing.Point(30, 243);
            this.EnableShaders_Box.Name = "EnableShaders_Box";
            this.EnableShaders_Box.Size = new System.Drawing.Size(320, 17);
            this.EnableShaders_Box.TabIndex = 12;
            this.EnableShaders_Box.Text = "Рисовать скайбокс";
            // 
            // Screen_Size_label
            // 
            this.Screen_Size_label.AutoSize = true;
            this.Screen_Size_label.Location = new System.Drawing.Point(30, 35);
            this.Screen_Size_label.Name = "Screen_Size_label";
            this.Screen_Size_label.Size = new System.Drawing.Size(129, 13);
            this.Screen_Size_label.TabIndex = 7;
            this.Screen_Size_label.Text = "Разрешение экрана:";
            // 
            // NonExclusiveMouse_Box
            // 
            this.NonExclusiveMouse_Box.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.NonExclusiveMouse_Box.Location = new System.Drawing.Point(30, 213);
            this.NonExclusiveMouse_Box.Name = "NonExclusiveMouse_Box";
            this.NonExclusiveMouse_Box.Size = new System.Drawing.Size(320, 17);
            this.NonExclusiveMouse_Box.TabIndex = 11;
            this.NonExclusiveMouse_Box.Text = "Не захватывать мышь";
            // 
            // Splines_Cond_label
            // 
            this.Splines_Cond_label.AutoSize = true;
            this.Splines_Cond_label.Location = new System.Drawing.Point(30, 95);
            this.Splines_Cond_label.Name = "Splines_Cond_label";
            this.Splines_Cond_label.Size = new System.Drawing.Size(166, 13);
            this.Splines_Cond_label.TabIndex = 6;
            this.Splines_Cond_label.Text = "Качество кривых рельсов:";
            // 
            // NonExclusiveKeyboard_Box
            // 
            this.NonExclusiveKeyboard_Box.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.NonExclusiveKeyboard_Box.Location = new System.Drawing.Point(30, 183);
            this.NonExclusiveKeyboard_Box.Name = "NonExclusiveKeyboard_Box";
            this.NonExclusiveKeyboard_Box.Size = new System.Drawing.Size(320, 17);
            this.NonExclusiveKeyboard_Box.TabIndex = 11;
            this.NonExclusiveKeyboard_Box.Text = "Не захватывать клавиатуру";
            // 
            // Vertex_label
            // 
            this.Vertex_label.AutoSize = true;
            this.Vertex_label.Location = new System.Drawing.Point(30, 65);
            this.Vertex_label.Name = "Vertex_label";
            this.Vertex_label.Size = new System.Drawing.Size(114, 13);
            this.Vertex_label.TabIndex = 5;
            this.Vertex_label.Text = "Vertex processing:";
            this.Vertex_label.Visible = false;
            // 
            // NoStops_Box
            // 
            this.NoStops_Box.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.NoStops_Box.Location = new System.Drawing.Point(30, 153);
            this.NoStops_Box.Name = "NoStops_Box";
            this.NoStops_Box.Size = new System.Drawing.Size(320, 17);
            this.NoStops_Box.TabIndex = 11;
            this.NoStops_Box.Text = "Не рисовать текст на значках остановок";
            // 
            // VertexProcessing_Box
            // 
            this.VertexProcessing_Box.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.VertexProcessing_Box.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.VertexProcessing_Box.Location = new System.Drawing.Point(217, 62);
            this.VertexProcessing_Box.Name = "VertexProcessing_Box";
            this.VertexProcessing_Box.Size = new System.Drawing.Size(138, 21);
            this.VertexProcessing_Box.TabIndex = 9;
            this.VertexProcessing_Box.Visible = false;
            // 
            // EnableSound_Box
            // 
            this.EnableSound_Box.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.EnableSound_Box.Location = new System.Drawing.Point(30, 123);
            this.EnableSound_Box.Name = "EnableSound_Box";
            this.EnableSound_Box.Size = new System.Drawing.Size(166, 17);
            this.EnableSound_Box.TabIndex = 11;
            this.EnableSound_Box.Text = "Звук";
            // 
            // Volume_TrackBar
            // 
            this.Volume_TrackBar.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.Volume_TrackBar.AutoSize = false;
            this.Volume_TrackBar.LargeChange = 10;
            this.Volume_TrackBar.Location = new System.Drawing.Point(217, 121);
            this.Volume_TrackBar.Maximum = 100;
            this.Volume_TrackBar.Name = "Volume_TrackBar";
            this.Volume_TrackBar.Size = new System.Drawing.Size(138, 24);
            this.Volume_TrackBar.SmallChange = 5;
            this.Volume_TrackBar.TabIndex = 10;
            this.Volume_TrackBar.Value = 80;
            // 
            // Rail_Box
            // 
            this.Rail_Box.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.Rail_Box.AutoSize = false;
            this.Rail_Box.Location = new System.Drawing.Point(217, 91);
            this.Rail_Box.Maximum = 400;
            this.Rail_Box.Minimum = 100;
            this.Rail_Box.Name = "Rail_Box";
            this.Rail_Box.Size = new System.Drawing.Size(138, 24);
            this.Rail_Box.TabIndex = 10;
            this.Rail_Box.Value = 400;
            // 
            // Network_Page
            // 
            this.Network_Page.Controls.Add(this.Network_Enable_Box);
            this.Network_Page.Controls.Add(this.Network_Host_Radio);
            this.Network_Page.Controls.Add(this.Network_Client_Radio);
            this.Network_Page.Controls.Add(this.Network_Port_Label);
            this.Network_Page.Controls.Add(this.Network_Port_UpDown);
            this.Network_Page.Controls.Add(this.Network_PlayerName_Label);
            this.Network_Page.Controls.Add(this.Network_PlayerName_Box);
            this.Network_Page.Controls.Add(this.Network_Games_Label);
            this.Network_Page.Controls.Add(this.Network_Games_List);
            this.Network_Page.Controls.Add(this.Network_Refresh_Button);
            this.Network_Page.Controls.Add(this.Network_Connect_Button);
            this.Network_Page.Controls.Add(this.Network_Ip_Label);
            this.Network_Page.Controls.Add(this.Network_ManualIp_Box);
            this.Network_Page.Controls.Add(this.Network_Status_Label);
            this.Network_Page.Location = new System.Drawing.Point(4, 25);
            this.Network_Page.Name = "Network_Page";
            this.Network_Page.Size = new System.Drawing.Size(396, 296);
            this.Network_Page.TabIndex = 3;
            this.Network_Page.Text = "Сеть";
            this.Network_Page.UseVisualStyleBackColor = true;
            // 
            // Network_Enable_Box
            // 
            this.Network_Enable_Box.Location = new System.Drawing.Point(30, 20);
            this.Network_Enable_Box.Name = "Network_Enable_Box";
            this.Network_Enable_Box.Size = new System.Drawing.Size(320, 20);
            this.Network_Enable_Box.TabIndex = 0;
            this.Network_Enable_Box.Text = "Включить сетевую игру";
            this.Network_Enable_Box.CheckedChanged += new System.EventHandler(this.Network_Enable_Changed);
            // 
            // Network_Host_Radio
            // 
            this.Network_Host_Radio.Location = new System.Drawing.Point(50, 50);
            this.Network_Host_Radio.Name = "Network_Host_Radio";
            this.Network_Host_Radio.Size = new System.Drawing.Size(320, 20);
            this.Network_Host_Radio.TabIndex = 1;
            this.Network_Host_Radio.Text = "Открыть игру для подключения (хост)";
            this.Network_Host_Radio.CheckedChanged += new System.EventHandler(this.Network_Mode_Changed);
            // 
            // Network_Client_Radio
            // 
            this.Network_Client_Radio.Location = new System.Drawing.Point(50, 74);
            this.Network_Client_Radio.Name = "Network_Client_Radio";
            this.Network_Client_Radio.Size = new System.Drawing.Size(320, 20);
            this.Network_Client_Radio.TabIndex = 2;
            this.Network_Client_Radio.Text = "Подключиться к открытой игре (клиент)";
            this.Network_Client_Radio.CheckedChanged += new System.EventHandler(this.Network_Mode_Changed);
            // 
            // Network_Port_Label
            // 
            this.Network_Port_Label.AutoSize = true;
            this.Network_Port_Label.Location = new System.Drawing.Point(30, 108);
            this.Network_Port_Label.Name = "Network_Port_Label";
            this.Network_Port_Label.Size = new System.Drawing.Size(75, 13);
            this.Network_Port_Label.TabIndex = 3;
            this.Network_Port_Label.Text = "Порт хоста:";
            // 
            // Network_Port_UpDown
            // 
            this.Network_Port_UpDown.Location = new System.Drawing.Point(166, 105);
            this.Network_Port_UpDown.Maximum = new decimal(new int[] {
            65535,
            0,
            0,
            0});
            this.Network_Port_UpDown.Minimum = new decimal(new int[] {
            1024,
            0,
            0,
            0});
            this.Network_Port_UpDown.Name = "Network_Port_UpDown";
            this.Network_Port_UpDown.Size = new System.Drawing.Size(189, 21);
            this.Network_Port_UpDown.TabIndex = 4;
            this.Network_Port_UpDown.Value = new decimal(new int[] {
            25567,
            0,
            0,
            0});
            // 
            // Network_PlayerName_Label
            // 
            this.Network_PlayerName_Label.AutoSize = true;
            this.Network_PlayerName_Label.Location = new System.Drawing.Point(30, 140);
            this.Network_PlayerName_Label.Name = "Network_PlayerName_Label";
            this.Network_PlayerName_Label.Size = new System.Drawing.Size(78, 13);
            this.Network_PlayerName_Label.TabIndex = 5;
            this.Network_PlayerName_Label.Text = "Имя игрока:";
            // 
            // Network_PlayerName_Box
            // 
            this.Network_PlayerName_Box.Location = new System.Drawing.Point(166, 137);
            this.Network_PlayerName_Box.Name = "Network_PlayerName_Box";
            this.Network_PlayerName_Box.Size = new System.Drawing.Size(189, 21);
            this.Network_PlayerName_Box.TabIndex = 6;
            // 
            // Network_Games_Label
            // 
            this.Network_Games_Label.AutoSize = true;
            this.Network_Games_Label.Location = new System.Drawing.Point(30, 175);
            this.Network_Games_Label.Name = "Network_Games_Label";
            this.Network_Games_Label.Size = new System.Drawing.Size(218, 13);
            this.Network_Games_Label.TabIndex = 7;
            this.Network_Games_Label.Text = "Найденные игры в локальной сети:";
            // 
            // Network_Games_List
            // 
            this.Network_Games_List.Location = new System.Drawing.Point(30, 195);
            this.Network_Games_List.Name = "Network_Games_List";
            this.Network_Games_List.Size = new System.Drawing.Size(230, 56);
            this.Network_Games_List.TabIndex = 8;
            // 
            // Network_Refresh_Button
            // 
            this.Network_Refresh_Button.Location = new System.Drawing.Point(266, 195);
            this.Network_Refresh_Button.Name = "Network_Refresh_Button";
            this.Network_Refresh_Button.Size = new System.Drawing.Size(100, 25);
            this.Network_Refresh_Button.TabIndex = 9;
            this.Network_Refresh_Button.Text = "Обновить";
            this.Network_Refresh_Button.UseVisualStyleBackColor = true;
            this.Network_Refresh_Button.Click += new System.EventHandler(this.Network_Refresh_Click);
            // 
            // Network_Connect_Button
            // 
            this.Network_Connect_Button.Location = new System.Drawing.Point(266, 228);
            this.Network_Connect_Button.Name = "Network_Connect_Button";
            this.Network_Connect_Button.Size = new System.Drawing.Size(100, 25);
            this.Network_Connect_Button.TabIndex = 10;
            this.Network_Connect_Button.Text = "Подключиться";
            this.Network_Connect_Button.UseVisualStyleBackColor = true;
            this.Network_Connect_Button.Click += new System.EventHandler(this.Network_Connect_Click);
            // 
            // Network_Ip_Label
            // 
            this.Network_Ip_Label.AutoSize = true;
            this.Network_Ip_Label.Location = new System.Drawing.Point(30, 267);
            this.Network_Ip_Label.Name = "Network_Ip_Label";
            this.Network_Ip_Label.Size = new System.Drawing.Size(60, 13);
            this.Network_Ip_Label.TabIndex = 11;
            this.Network_Ip_Label.Text = "IP хоста:";
            // 
            // Network_ManualIp_Box
            // 
            this.Network_ManualIp_Box.Location = new System.Drawing.Point(166, 264);
            this.Network_ManualIp_Box.Name = "Network_ManualIp_Box";
            this.Network_ManualIp_Box.Size = new System.Drawing.Size(189, 21);
            this.Network_ManualIp_Box.TabIndex = 12;
            // 
            // Network_Status_Label
            // 
            this.Network_Status_Label.AutoSize = true;
            this.Network_Status_Label.Location = new System.Drawing.Point(30, 295);
            this.Network_Status_Label.Name = "Network_Status_Label";
            this.Network_Status_Label.Size = new System.Drawing.Size(0, 13);
            this.Network_Status_Label.TabIndex = 13;
            // 
            // Editor_Button
            // 
            this.Editor_Button.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right)));
            this.Editor_Button.DialogResult = System.Windows.Forms.DialogResult.Ignore;
            this.Editor_Button.Location = new System.Drawing.Point(180, 360);
            this.Editor_Button.Name = "Editor_Button";
            this.Editor_Button.Size = new System.Drawing.Size(115, 35);
            this.Editor_Button.TabIndex = 1;
            this.Editor_Button.Text = "Редактор";
            // 
            // LoadCity_Dialog
            // 
            this.LoadCity_Dialog.DefaultExt = "city";
            this.LoadCity_Dialog.Filter = "City files (*.city)|*.city|Все файлы (*.*)|*.*";
            this.LoadCity_Dialog.InitialDirectory = "..\\Cities";
            this.LoadCity_Dialog.Title = "Загрузить город";
            // 
            // Network_Timer
            // 
            this.Network_Timer.Interval = 800;
            this.Network_Timer.Tick += new System.EventHandler(this.Network_Timer_Tick);
            // 
            // Options
            // 
            this.AutoScaleBaseSize = new System.Drawing.Size(6, 14);
            this.ClientSize = new System.Drawing.Size(469, 427);
            this.Controls.Add(this.Tab_Control);
            this.Controls.Add(this.Exit_Button);
            this.Controls.Add(this.Launch_Buttton);
            this.Controls.Add(this.Editor_Button);
            this.Font = new System.Drawing.Font("Verdana", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(204)));
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Name = "Options";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "Trancity";
            this.Closing += new System.ComponentModel.CancelEventHandler(this.Options_Form_Closing);
            this.Load += new System.EventHandler(this.Options_Form_Load);
            this.Tab_Control.ResumeLayout(false);
            this.Tab_Control.PerformLayout();
            this.Options_Page.ResumeLayout(false);
            this.Options_Group.ResumeLayout(false);
            this.Options_Group.PerformLayout();
            this.Players_Page.ResumeLayout(false);
            this.Players_Page.PerformLayout();
            this.Players_Box.ResumeLayout(false);
            this.Players_Box.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.CoordX_UpDown)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.CoordY_UpDown)).EndInit();
            this.DirectX_Page.ResumeLayout(false);
            this.DirectX_Box.ResumeLayout(false);
            this.DirectX_Box.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.Volume_TrackBar)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.Rail_Box)).EndInit();
            this.Network_Page.ResumeLayout(false);
            this.Network_Page.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.Network_Port_UpDown)).EndInit();
            this.ResumeLayout(false);

        }
    }
}
