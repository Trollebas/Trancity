using System;
using System.Windows.Forms;

namespace Trancity
{
	public partial class Editor
	{
		private Сигнальная_система выбранная_сигнальная_система
		{
			get
			{
				if (Signals_Box.SelectedIndex >= 0)
				{
					return мир.сигнальныеСистемы[Signals_Box.SelectedIndex];
				}
				return new Сигнальная_система(0, 0);
			}
		}

		private void Signals_Add_Button_Click(object sender, EventArgs e)
		{
			Сигнальная_система сигнальная_система = new Сигнальная_система(1, 0);
			сигнальная_система.CreateMesh();
			DoRegisterAction(new AddSignalSystemAction(сигнальная_система));
			modified = true;
		}

		private void Signals_Bound_UpDown_ValueChanged(object sender, EventArgs e)
		{
			выбранная_сигнальная_система.граница_переключения = (int)Signals_Bound_UpDown.Value;
			modified = true;
		}

		private void Signals_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
			bool flag = Signals_Box.SelectedIndex >= 0;
			Signals_Remove_Button.Enabled = flag;
			Signals_Bound_label.Enabled = flag;
			Signals_Bound_UpDown.Enabled = flag;
			Signals_Bound_UpDown.Value = (flag ? выбранная_сигнальная_система.граница_переключения : 0);
			Signals_Element_label.Enabled = flag;
			Signals_Element_Box.Enabled = flag;
			Signals_Element_AddContact_Button.Enabled = flag;
			Signals_Element_AddSignal_Button.Enabled = flag && Signals_Model_Box.Items.Count > 0;
			UpdateSignalsControls(flag ? мир.сигнальныеСистемы[Signals_Box.SelectedIndex] : null);
		}

		private void Signals_Element_AddContact_Button_Click(object sender, EventArgs e)
		{
			if (мир.ВсеДороги.Length != 0)
			{
				строящийся_элемент_сигнальной_системы = new Сигнальная_система.Контакт(выбранная_сигнальная_система, мир.ВсеДороги[0], 0.0, минус: false);
				RegisterPendingAction(new AddSignalSystemContactAction(выбранная_сигнальная_система, строящийся_элемент_сигнальной_системы));
				EnableControls(value: false);
			}
		}

		private void Signals_Element_AddSignal_Button_Click(object sender, EventArgs e)
		{
			if (мир.ВсеДороги.Length != 0)
			{
				строящийся_сигнал_сигнальной_системы = new Visual_Signal(выбранная_сигнальная_система, Signals_Model_Box.Items[Signals_Model_Box.SelectedIndex].ToString());
				строящийся_сигнал_сигнальной_системы.CreateMesh();
				RegisterPendingAction(new AddSignalSystemLightAction(выбранная_сигнальная_система, строящийся_сигнал_сигнальной_системы));
				EnableControls(value: false);
			}
		}

		private void Signals_Element_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
			bool flag = Signals_Element_Box.SelectedIndex >= 0 && Signals_Box.SelectedIndex >= 0;
			Signals_Element_Remove_Button.Enabled = flag;
			Signals_Element_Minus_Box.Enabled = flag;
			if (flag && Signals_Element_Box.SelectedIndex >= выбранная_сигнальная_система.vsignals.Count)
			{
				Signals_Element_Minus_Box.Visible = true;
				Signals_Element_Minus_Box.Checked = выбранная_сигнальная_система.элементы[Signals_Element_Box.SelectedIndex - выбранная_сигнальная_система.vsignals.Count].минус;
			}
			else
			{
				Signals_Element_Minus_Box.Visible = false;
			}
			Signals_Element_Location_label.Enabled = flag;
			Signals_Element_ShowLocation_Button.Enabled = flag;
			Signals_Element_EditLocation_Button.Enabled = flag;
		}

		private void Signals_Element_EditLocation_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Signals_Element_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				if (selectedIndex < выбранная_сигнальная_система.vsignals.Count)
				{
					строящийся_сигнал_сигнальной_системы = выбранная_сигнальная_система.vsignals[selectedIndex];
					RegisterPendingAction(new MoveSignalSystemLightAction(строящийся_сигнал_сигнальной_системы));
				}
				else
				{
					строящийся_элемент_сигнальной_системы = выбранная_сигнальная_система.элементы[selectedIndex - выбранная_сигнальная_система.vsignals.Count];
					RegisterPendingAction(new MoveSignalSystemContactAction(строящийся_элемент_сигнальной_системы));
				}
				EnableControls(value: false);
			}
		}

		private void Signals_Element_Minus_Box_CheckedChanged(object sender, EventArgs e)
		{
			int selectedIndex = Signals_Element_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				выбранная_сигнальная_система.элементы[selectedIndex - выбранная_сигнальная_система.vsignals.Count].минус = Signals_Element_Minus_Box.Checked;
				modified = true;
			}
		}

		private void Signals_Element_Remove_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Signals_Element_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				if (selectedIndex < выбранная_сигнальная_система.vsignals.Count)
				{
					DoRegisterAction(new RemoveSignalSystemLightAction(выбранная_сигнальная_система, выбранная_сигнальная_система.vsignals[selectedIndex], selectedIndex));
				}
				else
				{
					DoRegisterAction(new RemoveSignalSystemContactAction(выбранная_сигнальная_система, выбранная_сигнальная_система.элементы[selectedIndex - выбранная_сигнальная_система.vsignals.Count], selectedIndex - выбранная_сигнальная_система.vsignals.Count));
				}
				modified = true;
			}
		}

		private void Signals_Element_ShowLocation_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Signals_Element_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				if (selectedIndex < выбранная_сигнальная_система.vsignals.Count)
				{
					игрок.cameraPosition.XZPoint = выбранная_сигнальная_система.vsignals[selectedIndex].road.НайтиКоординаты(выбранная_сигнальная_система.vsignals[selectedIndex].положение.расстояние, 0.0);
				}
				else
				{
					игрок.cameraPosition.XZPoint = выбранная_сигнальная_система.элементы[selectedIndex - выбранная_сигнальная_система.vsignals.Count].дорога.НайтиКоординаты(выбранная_сигнальная_система.элементы[selectedIndex - выбранная_сигнальная_система.vsignals.Count].расстояние, 0.0);
				}
			}
		}

		private void Signals_Remove_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Signals_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				DoRegisterAction(new RemoveSignalSystemAction(selectedIndex));
				modified = true;
			}
		}
	}
}