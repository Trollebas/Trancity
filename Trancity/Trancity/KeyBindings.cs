using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Common;
using Engine;
using SlimDX.DirectInput;

namespace Trancity
{
	/// <summary>
	/// Одна привязка клавиши.
	/// </summary>
	public class KeyBinding
	{
		public readonly string Name;        // ключ для сохранения в ini
		public readonly string Description; // отображаемое имя в UI
		public readonly Key Default;        // значение по умолчанию
		public Key Current;                 // текущее
        public readonly int DefaultJoystick; // джостик

        public KeyBinding(string name, string description, Key def, int defJoy)
        {
            Name = name;
            Description = description;
            Default = def;
            Current = def;
            DefaultJoystick = defJoy;
        }



        public void Reset() { Current = Default; }
	}

	/// <summary>
	/// Централизованное хранилище привязок клавиш.
	/// Публичные статические свойства сохранены с прежними именами,
	/// чтобы Game.cs не пришлось менять.
	/// </summary>
	public static class KeyBindings
	{
        public static bool DisableTooltips { get; private set; }
        public static bool DisableZipConfirmation { get; private set; }
        private const string FileName = "options.ini";

        private static readonly List<KeyBinding> _all = new List<KeyBinding>();
		private static readonly Dictionary<string, KeyBinding> _byName =
			new Dictionary<string, KeyBinding>(StringComparer.OrdinalIgnoreCase);

		public static IList<KeyBinding> All { get { return _all; } }

		public static KeyBinding ByName(string name)
		{
			KeyBinding b;
			return _byName.TryGetValue(name, out b) ? b : null;
		}

        private static KeyBinding Reg(string name, string desc, Key def, int defJoy)
        {
            var b = new KeyBinding(name, desc, def, defJoy);
            _all.Add(b);
            _byName[name] = b;
            return b;
        }

        // Для старых записей — перегрузка без джойстик-дефолта
        private static KeyBinding Reg(string name, string desc, Key def)
        {
            return Reg(name, desc, def, -1);
        }

        // ---------- Управление транспортом ----------
        private static readonly KeyBinding _bToggleAuto   = Reg("ToggleAuto",        "Автоматический режим",      Key.A);
		private static readonly KeyBinding _bToggleManual = Reg("ToggleManual",      "Ручной режим",             Key.M);
		private static readonly KeyBinding _bPower        = Reg("Power",             "Питание (вкл/выкл)",       Key.Y);
		private static readonly KeyBinding _bDoorsDriver  = Reg("DoorsDriver",       "Двери водителя",           Key.S);
		private static readonly KeyBinding _bDoorsAll     = Reg("DoorsAll",          "Все двери",                Key.D);
		private static readonly KeyBinding _bReturnToRoad = Reg("ReturnToRoad", "Возврат на дорогу", Key.R);
        private static readonly KeyBinding _bStandBrake   = Reg("StandBrake",        "Стояночный тормоз",        Key.B);
		private static readonly KeyBinding _bHeadlights   = Reg("Headlights",        "Фары",                     Key.F);

		// ---------- Трамвай ----------
		private static readonly KeyBinding _bPantograph   = Reg("Pantograph",        "Токоприёмник",             Key.T);
		private static readonly KeyBinding _bReverser     = Reg("Reverser",          "Реверсор",                 Key.Backspace);
		private static readonly KeyBinding _bControllerUp = Reg("ControllerUp",      "Контроллер: вверх",        Key.UpArrow);
		private static readonly KeyBinding _bControllerDn = Reg("ControllerDown",    "Контроллер: вниз",         Key.DownArrow);
		private static readonly KeyBinding _bHazard       = Reg("Hazard",            "Аварийная сигнализация",   Key.E);

		// ---------- Троллейбус / автобус ----------
		private static readonly KeyBinding _bAirBrakeUp   = Reg("AirBrakeUp",        "Ход",  Key.UpArrow);
		private static readonly KeyBinding _bAirBrakeDown = Reg("AirBrakeDown",      "Тормоз",     Key.DownArrow);
        private static readonly KeyBinding _btransmissionUp = Reg("TransmissionUp", "ПоВЫШЕние позиции передачи АКП", Key.Z);
        private static readonly KeyBinding _btransmissionDown = Reg("TransmissionDown", "ПоНИЖЕниепозиции передачи АКП", Key.X);
        private static readonly KeyBinding _bTurnSignalLeft = Reg("TurnSignalLeft", "Поворотник налево", Key.Q);
        private static readonly KeyBinding _bTurnSignalRight =	Reg("TurnSignalRight", "Поворотник направо", Key.W);
        private static readonly KeyBinding _bTurnLeft = Reg("TurnLeft", "Влево", Key.LeftArrow);
        private static readonly KeyBinding _bTurnRight = Reg("TurnRight", "Вправо", Key.RightArrow);
        private static readonly KeyBinding _bBattery      = Reg("BatteryPower",      "АХ (аккумулятор)",         Key.O);
        private static readonly KeyBinding _bNeutral = Reg("Neutral", "Выбег", Key.LeftAlt);

        // ---------- Камера и сервис ----------
        private static readonly KeyBinding _bToggleCamera = Reg("ToggleCamera",      "Вид сверху",               Key.Tab);
		private static readonly KeyBinding _bDetach       = Reg("DetachTransport",   "Открепиться от ТС",        Key.F9);
		private static readonly KeyBinding _bToggleTrans  = Reg("ToggleTransportHUD","Показать HUD ТС",          Key.F8);
		private static readonly KeyBinding _bToggleTime   = Reg("ToggleTimeHUD",     "Показать часы",            Key.F7);
		private static readonly KeyBinding _bToggleDebug  = Reg("ToggleDebug",       "Отладка",                  Key.F1);
        private static readonly KeyBinding _bToggletext_outline = Reg("ToggleTextOutline", "Обводка текста HUD", Key.F6);
        private static readonly KeyBinding _bScreenshot   = Reg("Screenshot",        "Скриншот",                 Key.F10);
        private static readonly KeyBinding _bLightUp = Reg("LightUp", "Свет: ярче", Key.PageUp);
        private static readonly KeyBinding _bLightDown = Reg("LightDown", "Свет: темнее", Key.PageDown);

        // ---------- Джойстик: сервисные кнопки ----------
        private static readonly KeyBinding _bJoyAttach =
            Reg("JoystickAttach", "Джойстик: привязка к ТС", Key.Unknown, -1);
        private static readonly KeyBinding _bJoyLookMod =
            Reg("JoystickLookModifier", "Джойстик: модификатор обзора", Key.Unknown, -1);
        private static readonly KeyBinding _bJoyLookAct =
            Reg("JoystickLookActivate", "Джойстик: активировать обзор", Key.Unknown, -1);

        // ---------- Публичные свойства (для Game.cs) ----------
        public static Key ToggleAuto         { get { return _bToggleAuto.Current; }   set { _bToggleAuto.Current = value; } }
		public static Key ToggleManual       { get { return _bToggleManual.Current; } set { _bToggleManual.Current = value; } }
		public static Key Power              { get { return _bPower.Current; }        set { _bPower.Current = value; } }
		public static Key DoorsDriver        { get { return _bDoorsDriver.Current; }  set { _bDoorsDriver.Current = value; } }
		public static Key DoorsAll           { get { return _bDoorsAll.Current; }     set { _bDoorsAll.Current = value; } }
		public static Key StandBrake         { get { return _bStandBrake.Current; }   set { _bStandBrake.Current = value; } }
		public static Key Headlights         { get { return _bHeadlights.Current; }   set { _bHeadlights.Current = value; } }

		public static Key Pantograph         { get { return _bPantograph.Current; }   set { _bPantograph.Current = value; } }
		public static Key Reverser           { get { return _bReverser.Current; }     set { _bReverser.Current = value; } }
		public static Key ControllerUp       { get { return _bControllerUp.Current; } set { _bControllerUp.Current = value; } }
		public static Key ControllerDown     { get { return _bControllerDn.Current; } set { _bControllerDn.Current = value; } }
		public static Key TurnLeft           { get { return _bTurnLeft.Current; }     set { _bTurnLeft.Current = value; } }
		public static Key TurnRight          { get { return _bTurnRight.Current; }    set { _bTurnRight.Current = value; } }
        public static Key TransmissionUp { get { return _btransmissionUp.Current; } set { _btransmissionUp.Current = value; } }
        public static Key TransmissionDown { get { return _btransmissionDown.Current; } set { _btransmissionDown.Current = value; } }
        public static Key Hazard             { get { return _bHazard.Current; }       set { _bHazard.Current = value; } }

		public static Key AirBrakeUp         { get { return _bAirBrakeUp.Current; }   set { _bAirBrakeUp.Current = value; } }
		public static Key AirBrakeDown       { get { return _bAirBrakeDown.Current; } set { _bAirBrakeDown.Current = value; } }
        public static Key TurnSignalLeft	{ get { return _bTurnSignalLeft.Current; } set { _bTurnSignalLeft.Current = value; } }
        public static Key TurnSignalRight	 { get { return _bTurnSignalRight.Current; } set { _bTurnSignalRight.Current = value; } }

        public static Key Neutral			{ get { return _bNeutral.Current; } set { _bNeutral.Current = value; } }
        public static Key BatteryPower       { get { return _bBattery.Current; }      set { _bBattery.Current = value; } }

		public static Key ToggleCamera       { get { return _bToggleCamera.Current; } set { _bToggleCamera.Current = value; } }
		public static Key DetachTransport    { get { return _bDetach.Current; }       set { _bDetach.Current = value; } }
		public static Key ToggleTransportHUD { get { return _bToggleTrans.Current; }  set { _bToggleTrans.Current = value; } }
		public static Key ToggleTimeHUD      { get { return _bToggleTime.Current; }   set { _bToggleTime.Current = value; } }
		public static Key ToggleDebug        { get { return _bToggleDebug.Current; }  set { _bToggleDebug.Current = value; } }
        public static Key ToggleTextOutline { get { return _bToggletext_outline.Current; } set { _bToggletext_outline.Current = value; } }
        public static Key Screenshot         { get { return _bScreenshot.Current; }   set { _bScreenshot.Current = value; } }
        public static Key LightUp { get { return _bLightUp.Current; } set { _bLightUp.Current = value; } }
        public static Key LightDown { get { return _bLightDown.Current; } set { _bLightDown.Current = value; } }

        public static Key JoyAttach { get { return _bJoyAttach.Current; } set { _bJoyAttach.Current = value; } }
        public static Key JoyLookModifier { get { return _bJoyLookMod.Current; } set { _bJoyLookMod.Current = value; } }
        public static Key JoyLookActivate { get { return _bJoyLookAct.Current; } set { _bJoyLookAct.Current = value; } }

        public static void ResetToDefaults()
		{
			foreach (var b in _all) b.Reset();
		}

		public static void SaveToIni(Ini ini)
		{
			foreach (var b in _all) ini.Write("Keys", b.Name, b.Current.ToString());
		}

		public static void LoadFromIni(Ini ini)
		{
			foreach (var b in _all)
			{
				string s = ini.Read("Keys", b.Name, "");
				if (string.IsNullOrEmpty(s)) continue;
				try { b.Current = (Key)Enum.Parse(typeof(Key), s, true); }
				catch { /* неизвестная клавиша — оставляем дефолт */ }
			}
		}

		public static int IndexOf(string name)
		{
			var b = ByName(name);
			return b != null ? _all.IndexOf(b) : -1;
		}

		/// <summary>Клавиша конкретного игрока. Для индекса &lt; 0 берётся глобальная.</summary>
		public static Key For(int playerIndex, string actionName)
		{
			int idx = IndexOf(actionName);
			if (idx < 0) return Key.Unknown;
			if (playerIndex < 0 || playerIndex >= PlayerBindingsStore.Count)
				return _all[idx].Current;
			return PlayerBindingsStore.Get(playerIndex).Keyboard[idx];
		}

		/// <summary>Кнопка джойстика конкретного игрока (-1 = не назначена).</summary>
		public static int JoyButtonFor(int playerIndex, string actionName)
		{
			int idx = IndexOf(actionName);
			if (idx < 0 || playerIndex < 0 || playerIndex >= PlayerBindingsStore.Count) return -1;
			return PlayerBindingsStore.Get(playerIndex).JoystickButtons[idx];
		}

		/// <summary>
		/// Загружает привязки из options.ini в папке приложения.
		/// Вызывается при старте игры и при открытии формы управления.
		/// </summary>
		public static void Load()
		{
			try
			{
				string path = System.IO.Path.Combine(Application.StartupPath, FileName);
                DisableTooltips = DisableZipConfirmation = false;
                if (!System.IO.File.Exists(path)) return;
				using (var ini = new Ini(path, StreamWorkMode.Read))
				{
                    DisableTooltips = ini.ReadBool("Common", "DisableTooltips", false);
                    DisableZipConfirmation = ini.ReadBool("Common", "DisableZipConfirmation", false);
					// глобальные клавиши (старый формат, [Keys])
					foreach (var b in _all)
					{
						string s = ini.Read("Keys", b.Name, "");
						if (string.IsNullOrEmpty(s)) continue;
						try { b.Current = (Key)Enum.Parse(typeof(Key), s, true); } catch { }
					}
					// ★ персональные привязки игроков ([PlayerN.Keys], [PlayerN.Axes])
					PlayerBindingsStore.LoadFromIni(ini);
				}
			}
			catch (Exception ex) { Logger.Log("KeyBindings", "Load failed: " + ex.Message); }
		}

		/// <summary>
		/// Сохраняет привязки в options.ini.
		/// </summary>
		public static bool Save() => Save(DisableTooltips);

        public static bool Save(bool disableTooltips) => Save(disableTooltips, DisableZipConfirmation);
        public static bool Save(bool disableTooltips, bool disableZipConfirmation)
		{
			try
			{
				string path = System.IO.Path.Combine(Application.StartupPath, FileName);
				using (var ini = new Ini(path, StreamWorkMode.Write))
				{
					foreach (var b in _all) ini.Write("Keys", b.Name, b.Current.ToString());
					// ★ персональные привязки игроков
					PlayerBindingsStore.SaveToIni(ini);
                    if (!ini.WriteFailed) ini.Write("Common", "DisableTooltips", disableTooltips);
                    if (!ini.WriteFailed) ini.Write("Common", "DisableZipConfirmation", disableZipConfirmation);
                    if (ini.WriteFailed) throw new System.IO.IOException(path);
                    DisableZipConfirmation = disableZipConfirmation;
                    DisableTooltips = disableTooltips;
                    return true;
				}
			}
			catch (Exception ex) { Logger.Log("KeyBindings", "Save failed: " + ex.Message); return false; }
		}
	}
}
