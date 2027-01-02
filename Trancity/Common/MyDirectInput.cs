using Engine;
using SlimDX.DirectInput;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Common
{
	public class MyDirectInput
	{
		public static bool alt_f4;

		public const int AxisRange = 1024;

		public static Guid[] DeviceGuids;

		public static string[] DeviceNames;

		public static FilteredJoystickState[] Joystick_FilteredStates;

		public static JoystickState[] Joystick_States;

		public static Joystick[] JoystickDevices;
        private static int[] retryJoystickAt;

		public static FilteredKeyboardState Key_State;

		public static Keyboard Keyboard_Device = null;

		public static byte[] last_buttons = new byte[5];

		public static Mouse Mouse_Device = null;

		public static MouseState Mouse_State;

		private static DirectInput dinput;

		public static bool Acquire()
		{
			try
			{
				Keyboard_Device.Acquire();
				Mouse_Device.Acquire();
				for (int i = 0; i < JoystickDevices.Length; i++)
				{
					JoystickDevices[i].Acquire();
				}
				return true;
			}
			catch
			{
				return false;
			}
		}

		public static bool Unacquire()
		{
			try
			{
				Keyboard_Device.Unacquire();
				Mouse_Device.Unacquire();
				for (int i = 0; i < JoystickDevices.Length; i++)
				{
					JoystickDevices[i].Unacquire();
				}
				return true;
			}
			catch
			{
				return false;
			}
		}

		public static void EnumerateDevices()
		{
			ReadDevices(out DeviceGuids, out DeviceNames);
        }

        public static void ReadDevices(out Guid[] ids, out string[] names)
        {
            using var input = new DirectInput();
			List<DeviceInstance> list = new List<DeviceInstance>(input.GetDevices(DeviceClass.Keyboard, DeviceEnumerationFlags.AttachedOnly));
			List<DeviceInstance> list2 = new List<DeviceInstance>(input.GetDevices(DeviceClass.GameController, DeviceEnumerationFlags.AttachedOnly));
			ids = new Guid[list2.Count + 1];
			names = new string[list2.Count + 1];
			int num = 0;
			foreach (DeviceInstance item in list2)
			{
				ids[num] = item.InstanceGuid;
				names[num] = item.InstanceName;
				num++;
			}
			foreach (DeviceInstance item2 in list)
			{
				if (item2.Type == DeviceType.Keyboard)
				{
					ids[num] = item2.InstanceGuid;
					names[num] = item2.InstanceName;
					num++;
					break;
				}
			}
		}

		public static void Free()
		{
			if (Keyboard_Device != null)
			{
				Keyboard_Device.Unacquire();
				Keyboard_Device.Dispose();
				Keyboard_Device = null;
			}
			if (Mouse_Device != null)
			{
				Mouse_Device.Unacquire();
				Mouse_Device.Dispose();
				Mouse_Device = null;
			}
			for (int i = 0; i < JoystickDevices.Length; i++)
			{
				if (JoystickDevices[i] != null)
				{
					JoystickDevices[i].Unacquire();
					JoystickDevices[i].Dispose();
					JoystickDevices[i] = null;
				}
			}
		}

		public static bool Initialize(Control control)
		{
			return Initialize(control, keyboard_exclusive: false, mouse_exclusive: false);
		}

		public static bool Initialize(Control control, bool keyboard_exclusive, bool mouse_exclusive)
		{
			try
			{
				if (dinput == null) dinput = new DirectInput();
                Keyboard_Device = new Keyboard(dinput);
				if (Key_State == null)
				{
					Key_State = new FilteredKeyboardState(Keyboard_Device, 200, -1);
				}
				else
				{
					Key_State.device = Keyboard_Device;
				}
				Mouse_Device = new Mouse(dinput);
				JoystickDevices = new Joystick[DeviceGuids.Length - 1];
				Joystick_FilteredStates = new FilteredJoystickState[JoystickDevices.Length];
				for (int i = 0; i < JoystickDevices.Length; i++)
				{
					JoystickDevices[i] = new Joystick(dinput, DeviceGuids[i]);
					Joystick_FilteredStates[i] = new FilteredJoystickState(JoystickDevices[i], 200, -1);
				}
				Joystick_States = new JoystickState[JoystickDevices.Length];
                retryJoystickAt = new int[JoystickDevices.Length];
				CooperativeLevel cooperativeLevel = CooperativeLevel.Foreground | CooperativeLevel.Exclusive;
				CooperativeLevel cooperativeLevel2 = CooperativeLevel.Foreground | CooperativeLevel.Nonexclusive;
				Keyboard_Device.SetCooperativeLevel(control, keyboard_exclusive ? cooperativeLevel : cooperativeLevel2);
				Mouse_Device.SetCooperativeLevel(control, mouse_exclusive ? cooperativeLevel : cooperativeLevel2);
				for (int j = 0; j < JoystickDevices.Length; j++)
				{
					ConfigureJoystick(JoystickDevices[j], control);
				}
			}
			catch (DirectInputException exception)
			{
				Logger.LogException(exception);
				Free();
				return false;
			}
			Acquire();
			return true;
		}

		public static void ConfigureJoystick(Joystick joystick, Control owner)
        {
            joystick.SetCooperativeLevel(owner, CooperativeLevel.Foreground | CooperativeLevel.Nonexclusive);
            joystick.Properties.SetRange(-AxisRange, AxisRange);
            joystick.Properties.DeadZone = 500;
            if (joystick.Information.InstanceName.IndexOf("G29", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                try { joystick.Properties.AutoCenter = true; }
                catch (DirectInputException ex) { Logger.Log("G29.AutoCenter", ex.Message); }
            }
        }

        public static bool Process()
		{
			try
			{
				Key_State.Refresh();
				Mouse_State = Mouse_Device.GetCurrentState();
				for (int i = 0; i < JoystickDevices.Length; i++)
				{
					try
                    {
                        if (retryJoystickAt[i] != 0)
                        {
                            if (unchecked(Environment.TickCount - retryJoystickAt[i]) < 0) continue;
                            JoystickDevices[i].Acquire();
                            retryJoystickAt[i] = 0;
                        }
                        Joystick_FilteredStates[i].Refresh();
                        Joystick_States[i] = Joystick_FilteredStates[i].InputState;
                    }
                    catch (DirectInputException)
                    {
                        Joystick_States[i] = null;
                        retryJoystickAt[i] = unchecked(Environment.TickCount + 500);
                    }
				}
			}
			catch
			{
				return false;
			}
			if ((Key_State.IsDirtyPressed(Key.LeftAlt) && Key_State.IsDirtyPressed(Key.F4)) || alt_f4)
			{
				alt_f4 = true;
				Application.Exit();
				return false;
			}
			return true;
		}
	}
}
