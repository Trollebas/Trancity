using System;
using System.Windows.Forms;

namespace Trancity
{
	public partial class Editor
	{
		private bool loadingLights;

        private Светофорная_система выбранная_светофорная_система
		{
			get
			{
				if (Svetofor_Box.SelectedIndex >= 0)
				{
					return мир.светофорныеСистемы[Svetofor_Box.SelectedIndex];
				}
				return new Светофорная_система();
			}
		}

		private void Svetofor_Add_Button_Click(object sender, EventArgs e)
		{
			Светофорная_система s = new Светофорная_система();
			DoRegisterAction(new AddLightSystemAction(s));
			modified = true;
		}

		private void Svetofor_Begin_Box_TimeChanged(object sender, EventArgs e)
		{
            if (loadingLights || Svetofor_Box.SelectedIndex < 0) return;
			выбранная_светофорная_система.начало_работы = Svetofor_Begin_Box.Time_Seconds;
			modified = true;
		}

		private void Svetofor_Box_SelectedIndexChanged(object sender, EventArgs e)
        {
            bool previous = loadingLights;
            loadingLights = true;
            try { PopulateSvetofor_Box(); }
            finally { loadingLights = previous; }
        }

        private void PopulateSvetofor_Box()
		{
			bool flag = Svetofor_Box.SelectedIndex >= 0;
			Svetofor_Remove_Button.Enabled = flag;
			Svetofor_Work_label.Enabled = flag;
			Svetofor_Begin_Box.Enabled = flag;
			Svetofor_Begin_Box.Time_Seconds = (int)выбранная_светофорная_система.начало_работы;
			Svetofor_End_Box.Enabled = flag;
			Svetofor_End_Box.Time_Seconds = (int)выбранная_светофорная_система.окончание_работы;
			Svetofor_Cycle_label.Enabled = flag;
			Svetofor_Cycle_Box.Enabled = flag;
			Svetofor_Cycle_Box.Time_Seconds = (int)выбранная_светофорная_система.цикл;
			Svetofor_Green_label.Enabled = flag;
			Svetofor_ToGreen_Box.Enabled = flag;
			Svetofor_ToGreen_Box.Time_Seconds = (int)выбранная_светофорная_система.время_переключения_на_зелёный;
			Svetofor_OfGreen_Box.Enabled = flag;
			Svetofor_OfGreen_Box.Time_Seconds = (int)выбранная_светофорная_система.время_зелёного;
			Svetofor_Element_label.Enabled = flag;
			Svetofor_Element_Box.Enabled = flag;
			Svetofor_Svetofor_Add_Button.Enabled = flag && Svetofor_Model_Box.Items.Count > 0;
			Svetofor_Signal_Add_Button.Enabled = flag;
			UpdateSvetoforControls(flag ? мир.светофорныеСистемы[Svetofor_Box.SelectedIndex] : null);
		}

		private void Svetofor_Cycle_Box_TimeChanged(object sender, EventArgs e)
		{
            if (loadingLights || Svetofor_Box.SelectedIndex < 0) return;
			выбранная_светофорная_система.цикл = Svetofor_Cycle_Box.Time_Seconds;
			modified = true;
		}

		private void Svetofor_Element_Box_SelectedIndexChanged(object sender, EventArgs e)
        {
            bool previous = loadingLights;
            loadingLights = true;
            try { PopulateSvetofor_Element_Box(); }
            finally { loadingLights = previous; }
        }

        private void PopulateSvetofor_Element_Box()
		{
			bool flag = Svetofor_Element_Box.SelectedIndex >= 0 && Svetofor_Box.SelectedIndex >= 0;
			bool flag2 = flag && Svetofor_Element_Box.SelectedIndex < выбранная_светофорная_система.светофоры.Count;
			changeLight.Enabled = flag2;
            if (flag2) SelectModel(Svetofor_Model_Box, выбранная_светофорная_система.светофоры[Svetofor_Element_Box.SelectedIndex].model);
            Svetofor_Element_Remove_Button.Enabled = flag;
			Svetofor_Svetofor_ArrowGreen_label.Enabled = flag2;
			Svetofor_Svetofor_ArrowGreen_Box.Enabled = flag2;
			Svetofor_Svetofor_ArrowYellow_label.Enabled = flag2;
			Svetofor_Svetofor_ArrowYellow_Box.Enabled = flag2;
			Svetofor_Svetofor_ArrowRed_label.Enabled = flag2;
			Svetofor_Svetofor_ArrowRed_Box.Enabled = flag2;
			Svetofor_Svetofor_ArrowRed_Box.Items.Clear();
			Svetofor_Svetofor_ArrowYellow_Box.Items.Clear();
			Svetofor_Svetofor_ArrowGreen_Box.Items.Clear();
			if (flag2)
			{
				Svetofor_Svetofor_ArrowRed_Box.Items.Add(Localization.current_.empty);
				Svetofor_Svetofor_ArrowYellow_Box.Items.Add(Localization.current_.empty);
				Svetofor_Svetofor_ArrowGreen_Box.Items.Add(Localization.current_.empty);
				for (int i = 0; i < выбранная_светофорная_система.светофоры[Svetofor_Element_Box.SelectedIndex].tex_count; i++)
				{
					Svetofor_Svetofor_ArrowRed_Box.Items.Add(выбранная_светофорная_система.светофоры[Svetofor_Element_Box.SelectedIndex].model.FindStringArg("tex" + i, string.Empty));
					Svetofor_Svetofor_ArrowYellow_Box.Items.Add(выбранная_светофорная_система.светофоры[Svetofor_Element_Box.SelectedIndex].model.FindStringArg("tex" + i, string.Empty));
					Svetofor_Svetofor_ArrowGreen_Box.Items.Add(выбранная_светофорная_система.светофоры[Svetofor_Element_Box.SelectedIndex].model.FindStringArg("tex" + i, string.Empty));
				}
			}
			Svetofor_Svetofor_ArrowGreen_Box.SelectedIndex = (flag2 ? выбранная_светофорная_система.светофоры[Svetofor_Element_Box.SelectedIndex].зелёная_стрелка : (-1));
			Svetofor_Svetofor_ArrowYellow_Box.SelectedIndex = (flag2 ? выбранная_светофорная_система.светофоры[Svetofor_Element_Box.SelectedIndex].жёлтая_стрелка : (-1));
			Svetofor_Svetofor_ArrowRed_Box.SelectedIndex = (flag2 ? выбранная_светофорная_система.светофоры[Svetofor_Element_Box.SelectedIndex].красная_стрелка : (-1));
			Svetofor_Element_Location_label.Enabled = flag;
			Svetofor_Element_ShowLocation_Button.Enabled = flag;
			Svetofor_Element_EditLocation_Button.Enabled = flag;
			ОбновитьРаскрашенныеСплайны();
		}

		private void Svetofor_Element_EditLocation_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Svetofor_Element_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				if (selectedIndex < выбранная_светофорная_система.светофоры.Count)
				{
					строящийся_светофор = выбранная_светофорная_система.светофоры[selectedIndex];
					RegisterPendingAction(new MoveLightSystemLightAction(строящийся_светофор));
				}
				else
				{
					selectedIndex -= выбранная_светофорная_система.светофоры.Count;
					строящийся_светофорный_сигнал = выбранная_светофорная_система.светофорные_сигналы[selectedIndex];
					RegisterPendingAction(new MoveLightSystemSignalAction(строящийся_светофорный_сигнал));
				}
				EnableControls(value: false);
			}
		}

		private void Svetofor_Element_Remove_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Svetofor_Element_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				if (selectedIndex < выбранная_светофорная_система.светофоры.Count)
				{
					DoRegisterAction(new RemoveLightSystemLightAction(выбранная_светофорная_система, selectedIndex, selectedIndex));
				}
				else
				{
					DoRegisterAction(new RemoveLightSystemSignalAction(выбранная_светофорная_система, selectedIndex - выбранная_светофорная_система.светофоры.Count, selectedIndex));
				}
				modified = true;
			}
		}

		private void Svetofor_Element_ShowLocation_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Svetofor_Element_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				if (selectedIndex < выбранная_светофорная_система.светофоры.Count)
				{
					CenterOn(выбранная_светофорная_система.светофоры[selectedIndex].положение.Координаты.XZPoint);
					return;
				}
				selectedIndex -= выбранная_светофорная_система.светофоры.Count;
				CenterOn(выбранная_светофорная_система.светофорные_сигналы[selectedIndex].дорога.НайтиКоординаты(выбранная_светофорная_система.светофорные_сигналы[selectedIndex].расстояние, 0.0));
			}
		}

		private void Svetofor_End_Box_TimeChanged(object sender, EventArgs e)
		{
            if (loadingLights || Svetofor_Box.SelectedIndex < 0) return;
			выбранная_светофорная_система.окончание_работы = Svetofor_End_Box.Time_Seconds;
			modified = true;
		}

		private void Svetofor_OfGreen_Box_TimeChanged(object sender, EventArgs e)
		{
            if (loadingLights || Svetofor_Box.SelectedIndex < 0) return;
			выбранная_светофорная_система.время_зелёного = Svetofor_OfGreen_Box.Time_Seconds;
			modified = true;
		}

		private void Svetofor_Remove_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Svetofor_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				DoRegisterAction(new RemoveLightSystemAction(selectedIndex));
				modified = true;
			}
		}

		private void Svetofor_Signal_Add_Button_Click(object sender, EventArgs e)
		{
			if (мир.ВсеДороги.Length != 0)
			{
				строящийся_светофорный_сигнал = new Светофорный_сигнал(мир.ВсеДороги[0], 0.0);
				RegisterPendingAction(new AddLightSystemSignalAction(выбранная_светофорная_система, строящийся_светофорный_сигнал));
				EnableControls(value: false);
			}
		}

		private void Svetofor_Svetofor_Add_Button_Click(object sender, EventArgs e)
		{
			if (мир.ВсеДороги.Length != 0)
			{
				строящийся_светофор = new Светофор(Svetofor_Model_Box.Items[Svetofor_Model_Box.SelectedIndex].ToString());
				строящийся_светофор.CreateMesh();
				RegisterPendingAction(new AddLightSystemLightAction(выбранная_светофорная_система, строящийся_светофор));
				EnableControls(value: false);
			}
		}

		private void Svetofor_Svetofor_ArrowGreen_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
            if (loadingLights || Svetofor_Box.SelectedIndex < 0) return;
			int selectedIndex = Svetofor_Element_Box.SelectedIndex;
			if (selectedIndex >= 0 && selectedIndex < выбранная_светофорная_система.светофоры.Count && Svetofor_Svetofor_ArrowGreen_Box.SelectedIndex >= 0)
			{
				выбранная_светофорная_система.светофоры[selectedIndex].зелёная_стрелка = Svetofor_Svetofor_ArrowGreen_Box.SelectedIndex;
				modified = true;
			}
		}

		private void Svetofor_Svetofor_ArrowRed_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
            if (loadingLights || Svetofor_Box.SelectedIndex < 0) return;
			int selectedIndex = Svetofor_Element_Box.SelectedIndex;
			if (selectedIndex >= 0 && selectedIndex < выбранная_светофорная_система.светофоры.Count && Svetofor_Svetofor_ArrowRed_Box.SelectedIndex >= 0)
			{
				выбранная_светофорная_система.светофоры[selectedIndex].красная_стрелка = Svetofor_Svetofor_ArrowRed_Box.SelectedIndex;
				modified = true;
			}
		}

		private void Svetofor_Svetofor_ArrowYellow_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
            if (loadingLights || Svetofor_Box.SelectedIndex < 0) return;
			int selectedIndex = Svetofor_Element_Box.SelectedIndex;
			if (selectedIndex >= 0 && selectedIndex < выбранная_светофорная_система.светофоры.Count && Svetofor_Svetofor_ArrowYellow_Box.SelectedIndex >= 0)
			{
				выбранная_светофорная_система.светофоры[selectedIndex].жёлтая_стрелка = Svetofor_Svetofor_ArrowYellow_Box.SelectedIndex;
				modified = true;
			}
		}

		private void Svetofor_ToGreen_Box_TimeChanged(object sender, EventArgs e)
		{
            if (loadingLights || Svetofor_Box.SelectedIndex < 0) return;
			выбранная_светофорная_система.время_переключения_на_зелёный = Svetofor_ToGreen_Box.Time_Seconds;
			modified = true;
		}
	}
}