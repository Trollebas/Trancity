using Engine;
using Common;
using System;
using System.Windows.Forms;

namespace Trancity
{
	public partial class Editor
	{
		private void Stops_Add_Button_Click(object sender, EventArgs e)
{
    if (мир.ВсеДороги.Length == 0) return;

    var first = мир.ВсеДороги[0];

    строящаяся_остановка = new Stop(
        Stops_Model_Box.Items[Stops_Model_Box.SelectedIndex].ToString(),
        new TypeOfTransport(0),
        Localization.Ui("DefaultStop", "Остановка", "Stop"),
        first,
        0.0);

    // Дефолтные типы по материалу первого сплайна:
    //   рельс  → трамвай;
    //   дорога → троллейбус + автобус.
    if (first is Рельс)
    {
        строящаяся_остановка.typeOfTransport[0] = true;
        строящаяся_остановка.typeOfTransport[1] = false;
        строящаяся_остановка.typeOfTransport[2] = false;
    }
    else
    {
        строящаяся_остановка.typeOfTransport[0] = false;
        строящаяся_остановка.typeOfTransport[1] = true;
        строящаяся_остановка.typeOfTransport[2] = true;
    }

    строящаяся_остановка.CreateMesh();
    RegisterPendingAction(new AddStopAction(строящаяся_остановка));
    EnableControls(value: false);
}

		private void Stops_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
			Check_All_Stops_Boxes();
		}

		private void Check_All_Stops_Boxes()
		{
			bool flag = Stops_Box.SelectedIndex >= 0;
			Stops_Remove_Button.Enabled = flag;
            changeStop.Enabled = flag;
            if (!flag) stopTip.SetToolTip(Stops_Box, null);
			Stops_Name_label.Enabled = flag;
			Stops_Name_Box.Enabled = flag;
			Stops_Name_Box.Text = string.Empty;
			Stops_Name_Box.Modified = false;
			Stops_ChangeName_Button.Enabled = false;
			TypeOfTransportBox.Enabled = flag;
			Stops_Location_label.Enabled = flag;
			Stops_ShowLocation_Button.Enabled = flag;
			Stops_EditLocation_Button.Enabled = flag;
			ОбновитьРаскрашенныеСплайны();
			UpdateStatusBar();
			if (flag)
			{
				Stop stop = мир.остановки[Stops_Box.SelectedIndex];
                SelectModel(Stops_Model_Box, stop.model);
                stopTip.SetToolTip(Stops_Box, StopCaption(stop));
				Stops_Name_Box.Text = stop.название;
				TramwayBox.Checked = stop.typeOfTransport[0];
				TrolleybusBox.Checked = stop.typeOfTransport[1];
				BusBox.Checked = stop.typeOfTransport[2];
			}
		}

		private void Stops_ChangeName_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Stops_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				мир.остановки[selectedIndex].название = Stops_Name_Box.Text;
				Stops_Box.SelectedIndex = -1;
                string caption = StopCaption(мир.остановки[selectedIndex]);
                Stops_Box.Items[selectedIndex] = caption;


                Stops_Box.SelectedIndex = selectedIndex;
				Stops_Name_Box.Modified = false;
				modified = true;
			}
		}

		private void Stops_EditLocation_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Stops_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				строящаяся_остановка = мир.остановки[selectedIndex];
				RegisterPendingAction(new MoveStopAction(строящаяся_остановка), doNow: true);
				EnableControls(value: false);
				modified = true;
			}
		}

		private void Stops_Name_Box_ModifiedChanged(object sender, EventArgs e)
		{
			Stops_ChangeName_Button.Enabled = Stops_Name_Box.Modified;
		}

		private void Stops_Remove_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Stops_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				DoRegisterAction(new RemoveStopAction(selectedIndex));
				modified = true;
			}
		}

		private void CenterStop(Stop stop)
        {
            if (stop?.road == null) return;
            var matrix = stop.GetMatrix(0);
            CenterOn(stop.serviceStop ? stop.road.НайтиКоординаты(stop.distance, 0.0) : new DoublePoint(matrix.M41, matrix.M43));
        }

        private void Stops_ShowLocation_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Stops_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				CenterStop(мир.остановки[selectedIndex]);
			}
		}

		private void TramwayBox_Click(object sender, EventArgs e)
		{
			int selectedIndex = Stops_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				мир.остановки[selectedIndex].typeOfTransport[0] = TramwayBox.Checked;
                modified = true;
				TrolleybusBox.Checked = мир.остановки[selectedIndex].typeOfTransport[1];
				BusBox.Checked = мир.остановки[selectedIndex].typeOfTransport[2];
			}
		}

		private void TrolleybusBox_Click(object sender, EventArgs e)
		{
			int selectedIndex = Stops_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				мир.остановки[selectedIndex].typeOfTransport[1] = TrolleybusBox.Checked;
                modified = true;
				TramwayBox.Checked = мир.остановки[selectedIndex].typeOfTransport[0];
				BusBox.Checked = мир.остановки[selectedIndex].typeOfTransport[2];
			}
		}

		private void BusBox_Click(object sender, EventArgs e)
		{
			int selectedIndex = Stops_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				мир.остановки[selectedIndex].typeOfTransport[2] = BusBox.Checked;
                modified = true;
				TramwayBox.Checked = мир.остановки[selectedIndex].typeOfTransport[0];
				TrolleybusBox.Checked = мир.остановки[selectedIndex].typeOfTransport[1];
			}
		}

        private StopListForm _stopListForm;

        private void StopsButton_Click(object sender, EventArgs e)
        {
            // ★ Немодальный показ: телепорт виден сразу, список остаётся открытым.
            //   При повторном клике по кнопке поднимаем уже открытую форму,
            //   а не плодим новые.
            if (_stopListForm != null && !_stopListForm.IsDisposed)
            {
                _stopListForm.BringToFront();
                _stopListForm.Activate();
                return;
            }

            var form = new StopListForm(выбранный_рейс);

            form.StopDoubleClicked = st =>
            {
                if (st == null || st.road == null) return;
                if (игрок == null || игрок.cameraPosition == null) return;

                CenterStop(st);
            };

            // ★ Форма немодальная — по закрытию решаем, применять ли изменения.
            //   Owner == this: форма всегда выше редактора и закрывается вместе с ним.
            form.FormClosed += (s, ev) =>
            {
                if (form.DialogResult == DialogResult.OK && form.Changed && выбранный_рейс != null)
                {
                    DoRegisterAction(new SetTripStopListAction(выбранный_рейс, form.TripStopList));
                    modified = true;
                }
                if (ReferenceEquals(_stopListForm, form)) _stopListForm = null;
                form.Dispose();
            };

            _stopListForm = form;
            form.Show(this);   // ← Owner = редактор, форма висит поверх него
        }
    }
}