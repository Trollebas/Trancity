using Common;
using Engine;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Trancity
{
	public partial class Editor
	{
		private void Splines_Remove_ButtonClick(object sender, EventArgs e)
		{
			if (Splines_Instance_Box.SelectedIndex >= 0)
			{
				int selectedIndex = Splines_Instance_Box.SelectedIndex;
				DoRegisterAction(new RemoveRoadAction(selectedIndex));
				if (selectedIndex > 0)
				{
					Splines_Instance_Box.SelectedIndex = selectedIndex - 1;
				}
				modified = true;
			}
		}

		private void Check_All_Splines_Boxes()
		{
			Splines_Models_Box.Enabled = !Rail_Build_Curve_Button.Pushed && !Rail_Build_Direct_Button.Pushed && splines_aviable;
			Splines_Instance_Box.Enabled = !Rail_Build_Curve_Button.Pushed && !Rail_Build_Direct_Button.Pushed && Splines_Instance_Box.Items.Count != 0;
			Splines_Remove_Button.Enabled = !Rail_Build_Curve_Button.Pushed && !Rail_Build_Direct_Button.Pushed && Splines_Instance_Box.SelectedIndex >= 0;
			Splines_ChangeModel_Button.Enabled = Splines_Remove_Button.Enabled;
			Splines_ShowLocation_Button.Enabled = Splines_Remove_Button.Enabled;
			Splines_Location_label.Enabled = Splines_Remove_Button.Enabled;
			Splines_Instance_BoxSelectedIndexChanged(null, null);
		}

		private void Splines_Models_BoxSelectedIndexChanged(object sender, EventArgs e)
		{
			if (Splines_Models_Box.SelectedIndex < 0) return;
			foreach (SplineModel spline in SplineLoader.splines)
			{
				if (!(spline.name != Splines_Models_Box.Text))
				{
					Road_Button.Pushed = spline.type == 1;
					break;
				}
			}
		}

		private void Splines_ChangeModel_ButtonClick(object sender, EventArgs e)
		{
			foreach (SplineModel spline in SplineLoader.splines)
			{
				if (!(spline.name != Splines_Models_Box.Text))
				{
					if (spline.type == мир.ВсеДороги[Splines_Instance_Box.SelectedIndex].model.type)
					{
						Road obj = ((Splines_Instance_Box.SelectedIndex < мир.Рельсы.Length) ? мир.Рельсы[Splines_Instance_Box.SelectedIndex] : мир.Дороги[Splines_Instance_Box.SelectedIndex - мир.Рельсы.Length]);
						obj.name = spline.name;
						obj.model = null;
						obj.CreateMesh();
						modified = true;
					}
					break;
				}
			}
		}

		private void Splines_ShowLocation_ButtonClick(object sender, EventArgs e)
		{
			int selectedIndex = Splines_Instance_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				Road obj = ((selectedIndex < мир.Рельсы.Length) ? мир.Рельсы[selectedIndex] : мир.Дороги[selectedIndex - мир.Рельсы.Length]);
				DoublePoint doublePoint = obj.НайтиКоординаты(obj.Длина / 2.0, 0.0);
				игрок.cameraPosition.XZPoint = new DoublePoint(doublePoint.x, doublePoint.y);
				time_color = 2.0;
				ОбновитьРаскрашенныеСплайны();
			}
		}

		private void Rails_NumericBoxEnterPressed(object sender, EventArgs e)
		{
			((Рельс)мир.ВсеДороги[Splines_Instance_Box.SelectedIndex]).расстояние_добавочных_проводов = Rail_Box_NumericBox.Value;
		}

		private void Splines_Instance_BoxSelectedIndexChanged(object sender, EventArgs e)
		{
            if (мир == null || мир.Рельсы == null) return;
            Rail_Box_NumericBox.Text = string.Empty;
			int selectedIndex = Splines_Instance_Box.SelectedIndex;
			Rail_Box_NumericBox.Enabled = Splines_Instance_Box.Enabled && selectedIndex >= 0 && selectedIndex < мир.Рельсы.Length && мир.Рельсы[selectedIndex].следующие_рельсы.Length > 1;
			if (Rail_Box_NumericBox.Enabled)
			{
				Rail_Box_NumericBox.Value = ((Рельс)мир.ВсеДороги[selectedIndex]).расстояние_добавочных_проводов;
			}
		}
	}
}