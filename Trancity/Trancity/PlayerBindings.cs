using System;
using Common;
using SlimDX.DirectInput;

namespace Trancity
{
    /// <summary>
    /// Привязки одного игрока: клавиатура, кнопки джойстика и оси
    /// (руль / газ / тормоз). Параллельны KeyBindings.All.
    /// </summary>
    public class PlayerBindings
    {
        public Key[] Keyboard;
        public int[] JoystickButtons;   // -1 = не назначено

        // Оси. 0=X, 1=Y, 2=Z, 3=RotationX, 4=RotationY, 5=RotationZ,
        //      6=Slider0, 7=Slider1.  -1 = не назначена.
        public int  SteerAxis      = 0;
        public bool SteerInvert    = false;
        public int  ThrottleAxis   = 2;
        public bool ThrottleInvert = true;
        public int  BrakeAxis      = 4;
        public bool BrakeInvert    = false;

        public PlayerBindings(int actionCount)
        {
            Keyboard = new Key[actionCount];
            JoystickButtons = new int[actionCount];
            for (int i = 0; i < actionCount; i++)
            {
                Keyboard[i] = KeyBindings.All[i].Default;
                // ★ Берём дефолт джойстика из KeyBindings, а не жёсткий -1.
                JoystickButtons[i] = KeyBindings.All[i].DefaultJoystick;
            }
        }

        public bool Pressed(string action, FilteredKeyboardState keyboard, FilteredJoystickState pad, bool held = false)
        {
            int index = KeyBindings.IndexOf(action);
            if (index < 0) return false;
            int button = JoystickButtons[index];
            if (pad != null && button >= 0 && pad[button, !held]) return true;
            Key key = Keyboard[index];
            return keyboard != null && key != Key.Unknown &&
                   (held ? keyboard.IsDirtyPressed(key) : keyboard[key]);
        }

        public void AssignButton(int index, int button)
        {
            for (int i = 0; i < JoystickButtons.Length; i++)
                if (JoystickButtons[i] == button) JoystickButtons[i] = -1;
            JoystickButtons[index] = button;
        }

        public void ResetToDefaults()
        {
            for (int i = 0; i < KeyBindings.All.Count; i++)
            {
                Keyboard[i] = KeyBindings.All[i].Default;
                // ★ То же самое: дефолт из KeyBindings.
                JoystickButtons[i] = KeyBindings.All[i].DefaultJoystick;
            }
            SteerAxis = 0; SteerInvert = false;
            ThrottleAxis = 2; ThrottleInvert = true;
            BrakeAxis = 4; BrakeInvert = false;
        }

        public PlayerBindings Clone()
        {
            var c = new PlayerBindings(Keyboard.Length);
            Array.Copy(Keyboard, c.Keyboard, Keyboard.Length);
            Array.Copy(JoystickButtons, c.JoystickButtons, JoystickButtons.Length);
            c.SteerAxis = SteerAxis; c.SteerInvert = SteerInvert;
            c.ThrottleAxis = ThrottleAxis; c.ThrottleInvert = ThrottleInvert;
            c.BrakeAxis = BrakeAxis; c.BrakeInvert = BrakeInvert;
            return c;
        }
    }

    public static class PlayerBindingsStore
    {
        private static PlayerBindings[] _players = new PlayerBindings[4];

        static PlayerBindingsStore()
        {
            for (int i = 0; i < _players.Length; i++)
                _players[i] = new PlayerBindings(KeyBindings.All.Count);
        }

        public static int Count => _players.Length;

        public static PlayerBindings Get(int idx)
        {
            if (idx < 0) idx = 0;
            if (idx >= _players.Length) idx = _players.Length - 1;
            return _players[idx];
        }

        public static void EnsureCount(int count)
        {
            if (count <= _players.Length) return;
            var old = _players;
            _players = new PlayerBindings[count];
            for (int i = 0; i < count; i++)
                _players[i] = (i < old.Length)
                    ? old[i]
                    : new PlayerBindings(KeyBindings.All.Count);
        }

        // ---------- INI ----------

        public static void LoadFromIni(Ini ini)
        {
            for (int p = 0; p < _players.Length; p++)
            {
                string sect  = "Player" + p + ".Keys";
                string sectA = "Player" + p + ".Axes";
                for (int i = 0; i < KeyBindings.All.Count; i++)
                {
                    var b = KeyBindings.All[i];
                    string k = ini.Read(sect, b.Name, "");
                    _players[p].Keyboard[i] = b.Current;
                    if (!string.IsNullOrEmpty(k))
                    {
                        try { _players[p].Keyboard[i] = (Key)Enum.Parse(typeof(Key), k, true); }
                        catch { }
                    }
                    string j = ini.Read(sect, b.Name + "_JS", "");
                    int btn;
                    _players[p].JoystickButtons[i] = int.TryParse(j, out btn) &&
                        btn >= 0 && btn < FilteredJoystickState.Max_Available_Buttons ? btn : -1;
                }
                // Старые профили могли назначать обзор и привязку поверх кнопок транспорта.
                foreach (string action in new[] { "JoystickAttach", "JoystickLookModifier", "JoystickLookActivate" })
                {
                    int i = KeyBindings.IndexOf(action);
                    int[] buttons = _players[p].JoystickButtons;
                    if (buttons[i] >= 0 && Array.IndexOf(buttons, buttons[i]) != i) buttons[i] = -1;
                }
                _players[p].SteerAxis      = ini.ReadInt (sectA, "SteerAxis", 0);
                _players[p].SteerInvert    = ini.ReadBool(sectA, "SteerInvert", false);
                _players[p].ThrottleAxis   = ini.ReadInt (sectA, "ThrottleAxis", 2);
                _players[p].ThrottleInvert = ini.ReadBool(sectA, "ThrottleInvert", true);
                _players[p].BrakeAxis      = ini.ReadInt (sectA, "BrakeAxis", 4);
                _players[p].BrakeInvert    = ini.ReadBool(sectA, "BrakeInvert", false);
            }
        }

        public static void SaveToIni(Ini ini)
        {
            for (int p = 0; p < _players.Length; p++)
            {
                string sect  = "Player" + p + ".Keys";
                string sectA = "Player" + p + ".Axes";
                for (int i = 0; i < KeyBindings.All.Count; i++)
                {
                    var b = KeyBindings.All[i];
                    ini.Write(sect, b.Name, _players[p].Keyboard[i].ToString());
                    // ★ Пишем всегда, включая -1, чтобы отменённый бинд сохранялся как отменённый.
                    ini.Write(sect, b.Name + "_JS", _players[p].JoystickButtons[i].ToString());
                }
                ini.Write(sectA, "SteerAxis",      _players[p].SteerAxis.ToString());
                ini.Write(sectA, "SteerInvert",    _players[p].SteerInvert.ToString());
                ini.Write(sectA, "ThrottleAxis",   _players[p].ThrottleAxis.ToString());
                ini.Write(sectA, "ThrottleInvert", _players[p].ThrottleInvert.ToString());
                ini.Write(sectA, "BrakeAxis",      _players[p].BrakeAxis.ToString());
                ini.Write(sectA, "BrakeInvert",    _players[p].BrakeInvert.ToString());
            }
        }

        /// <summary>Возвращает значение оси по её индексу из JoystickState.</summary>
        internal static double SteeringAngle(double axis)
        {
            double x = Math.Max(-1, Math.Min(1, axis));
            return x * (0.65 + 0.35 * x * x) * (Math.PI / 4);
        }

        internal static void Pedals(PlayerBindings pb, double gas, double stop, out double throttle, out double brake)
        {
            if (pb.ThrottleAxis >= 0 && pb.ThrottleAxis == pb.BrakeAxis)
            {
                // На общей оси направление задаёт инверсия газа.
                throttle = Math.Max(0, gas);
                brake = Math.Max(0, -gas);
                return;
            }
            throttle = pb.ThrottleAxis < 0 ? 0 : (gas + 1) / 2;
            brake = pb.BrakeAxis < 0 ? 0 : (stop + 1) / 2;
        }

        internal static void ReadPedals(JoystickState js, PlayerBindings pb, out double throttle, out double brake)
        {
            Pedals(pb, GetAxisValue(js, pb.ThrottleAxis, pb.ThrottleInvert) / (double)MyDirectInput.AxisRange,
                GetAxisValue(js, pb.BrakeAxis, pb.BrakeInvert) / (double)MyDirectInput.AxisRange, out throttle, out brake);
        }

        public static int GetAxisValue(JoystickState js, int axisIndex, bool invert)
        {
            int v;
            switch (axisIndex)
            {
                case 0: v = js.X; break;
                case 1: v = js.Y; break;
                case 2: v = js.Z; break;
                case 3: v = js.RotationX; break;
                case 4: v = js.RotationY; break;
                case 5: v = js.RotationZ; break;
                case 6:
                case 7:
                    // ★ SlimDX: слайдеры берутся через метод GetSliders().
                    //   На большинстве рулей/педалей ось тормоза висит на Slider 0.
                    int[] sliders = js.GetSliders();
                    v = (sliders != null && sliders.Length > (axisIndex - 6))
                        ? sliders[axisIndex - 6]
                        : 0;
                    break;
                default: return 0;
            }
            return invert ? -v : v;
        }
    }
}