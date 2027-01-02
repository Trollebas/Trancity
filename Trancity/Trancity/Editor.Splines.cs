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
            bool editing = !Rail_Build_Curve_Button.Pushed && !Rail_Build_Direct_Button.Pushed;
            bool selected = editing && Splines_Instance_Box.SelectedIndex >= 0;
            Splines_Models_Box.Enabled = editing && splines_aviable;
            Splines_Instance_Box.Enabled = editing && Splines_Instance_Box.Items.Count != 0;
            Splines_Remove_Button.Enabled = selected;
            Splines_ChangeModel_Button.Enabled = selected && splines_aviable;
            Splines_ShowLocation_Button.Enabled = selected;
            Splines_Location_label.Enabled = selected;
            RefreshRailDistance();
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
            int i = Splines_Instance_Box.SelectedIndex;
            if (i < 0 || SplineLoader.splines == null) return;
            Road road = i < мир.Рельсы.Length ? мир.Рельсы[i] : мир.Дороги[i - мир.Рельсы.Length];
            foreach (SplineModel spline in SplineLoader.splines)
            {
                if (spline.name != Splines_Models_Box.Text || spline.name == road.name ||
                    (spline.type == 1) != !(road is Рельс)) continue;
                string name = spline.name;
                DoRegisterAction(new ModelChange(delegate {
                    string old = road.name;
                    road.name = name;
                    name = old;
                    road.model = null;
                    road.CreateMesh();
                    int index = FindSplinesComboIndex(road);
                    if (index >= 0 && index < Splines_Instance_Box.Items.Count)
                    {
                        bool rail = road is Рельс;
                        Splines_Instance_Box.Items[index] = SplineCaption(road, index + 1 - (rail ? 0 : мир.Рельсы.Length));
                    }
                    Splines_Instance_Box.SelectedIndex = index;
                    ОбновитьРаскрашенныеСплайны();
                }));
                break;
            }
		}

		private void Splines_ShowLocation_ButtonClick(object sender, EventArgs e)
		{
			int selectedIndex = Splines_Instance_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				Road obj = ((selectedIndex < мир.Рельсы.Length) ? мир.Рельсы[selectedIndex] : мир.Дороги[selectedIndex - мир.Рельсы.Length]);
				DoublePoint doublePoint = obj.НайтиКоординаты(obj.Длина / 2.0, 0.0);
				CenterOn(new DoublePoint(doublePoint.x, doublePoint.y));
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
            Check_All_Splines_Boxes();
        }

        private void RefreshRailDistance()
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
