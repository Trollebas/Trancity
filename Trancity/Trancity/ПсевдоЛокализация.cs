using System.Collections.Generic;

namespace Trancity
{
	public struct ПсевдоЛокализация
	{
		public string name;
        public Dictionary<string, string> UiStrings;
        public Dictionary<string, string> HudStrings;
        public string Hint_select;
        public string Hint_select_action;
        public string Hint_press_key;
        public string Hint_press_btn;
        public string Hint_key_unsupported;
        public string Hint_no_joystick;
        public string Axis_not_assigned;
        public string AxisInvert_Label;
        public string skybox_off;
        public string skybox_default;
        public string Current_city_not_found;

        // Для окна управления
        public string Player_word; // "Игрок" / "Player"
        public string Tab_Keyboard;
        public string Tab_Joystick;
        public string ActionColumn;
        public string KeyColumn;
        public string JoyBtnColumn;
        public string Axes_Group;
        public string AxisSteer_Label;
        public string AxisThrottle_Label;
        public string AxisBrake_Label;
        public string Assign_Button;
        public string AssignJoy_Button;
        public string Defaults_Button;
        public string Reset_Button;
        public string Save_Button;
        public string Close_Button;

        public string skybox;         
        public string sound;          
        public string control_settings;

        // --- Меню паузы (MyMenu) ---
        public string Menu_Continue;
        public string Menu_Settings;
        public string Menu_Exit;
        public string Menu_Graphics;
        public string Menu_DistPlus;
        public string Menu_DistMinus;
        public string Menu_ResetDist;
        public string Menu_FovPlus;
        public string Menu_FovMinus;
        public string Menu_ResetFov;
        public string Menu_ToggleLOD;
        public string Menu_TimeSpeed;
        public string Menu_TimePlus;
        public string Menu_TimeMinus;
        public string Menu_SpeedToggle;
        public string Menu_CurrentTime;
        public string Menu_Controls;
        public string Menu_ExpSteering;
        public string Menu_Back;

        // Меню игровых настроек
        public string Menu_DistLabel;
        public string Menu_FovLabel;
        public string Menu_LodLabel;
        public string Menu_VolumeUp, Menu_VolumeDown, Menu_VolumeReset;
        public string Menu_SpeedLabel;
        public string Menu_ExpSteerLabel;
        public string Menu_LodOn;
        public string Menu_LodOff;
        public string Menu_SteerOn;
        public string Menu_SteerOff;



        public string tram;

		public string trol;

        public string net_status_empty;   // «Игр в сети не найдено...»
        public string net_status_found;   // «Найдено игр:»
        public string net_target;         // «Цель:»
        public string net_ip_required;    // «Укажите IP хоста или выберите игру из списка.»
        public string net_default_name;   // «Player» — имя по умолчанию

        public string rename_player_prompt;   // «Player» — имя по умолчанию
        public string rename_player_title;   // «Player» — имя по умолчанию

        public string bus;
        public string name_game;
        public string load_city_title;
        public string name_editor;
        public string tram_control;

		public string trol_control;

		public string bus_control;

		public string ctrl_a;

		public string ctrl_m;

		public string ctrl_s;

		public string ctrl_pos;

		public string reverse;

		public string parking_brake;

		public string speed;

		public string speed_km;

		public string route;

		public string order;

		public string departure_time;

		public string arrival_time;

		public string route_in_park;

		public string nr_pryamo;

		public string nr_left;

		public string nr_right;

		public string nr;

		public string sterling;

		public string ster_l;

		public string ster_r;

		public string forward;

		public string back;

		public string enable;

		public string disable;

		public string engine;

		public string pedal_pos;

		public string gmod;

		public string cur_pos;

		public string gas;

		public string brake;

		public string st_on;

		public string st_off;

		public string tk_on;

		public string tk_off;

		public string air_brake;

		public string ax;

		public string ax_power;

		public string windowed;

		public string empty;

        public string Transport;

        public string Stops_spisok;

        public string by_coordinates;

        public string stop_trams;
        public string stop_trol;
        public string stop_auto;


        public string random;
        public string random_tram;
        public string random_trol; 
		public string random_bus;
        public string shtangi_loosed;

        public string edit;

		public string of;

		public string load_city;

		public string load_models;

		public string load_shaders;

		public string load_objects;

		public string load_stops;

		public string load_sounds;

		public string save_city;

		public string joints_begin_end;

		public string joints_begin;

		public string joints_end;

		public string joints_checked;

		public string routes_computed;

		public string route_failed;

		public string save_quit;

		public string save_run;

		public string save_only;

		public string save_failed;

		public string min_radius;

		public string no_curves;

		public List<TextListStruct> controllist;

		public List<TextListStruct> menulist;

		public List<TextListStruct> tipslist;

        public Dictionary<string, string> ControlActions;
    }
}
