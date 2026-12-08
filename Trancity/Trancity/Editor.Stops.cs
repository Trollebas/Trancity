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
        "Остановка",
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
				Stops_Box.Items[selectedIndex] = Stops_Name_Box.Text;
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

		private void Stops_ShowLocation_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Stops_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				игрок.cameraPosition.XZPoint = мир.остановки[selectedIndex].road.НайтиКоординаты(мир.остановки[selectedIndex].distance, 0.0);
			}
		}

		private void TramwayBox_Click(object sender, EventArgs e)
		{
			int selectedIndex = Stops_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				мир.остановки[selectedIndex].typeOfTransport[0] = TramwayBox.Checked;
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
				TramwayBox.Checked = мир.остановки[selectedIndex].typeOfTransport[0];
				TrolleybusBox.Checked = мир.остановки[selectedIndex].typeOfTransport[1];
			}
		}

		private void StopsButton_Click(object sender, EventArgs e)
		{
			using StopListForm stopListForm = new StopListForm(выбранный_рейс);
			DialogResult dialogResult = stopListForm.ShowDialog();
			if (dialogResult == DialogResult.OK && stopListForm.Changed)
			{
				DoRegisterAction(new SetTripStopListAction(выбранный_рейс, stopListForm.TripStopList));
				modified = true;
			}
		}
	}
}