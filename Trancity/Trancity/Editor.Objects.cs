using System;
using System.Windows.Forms;
using Engine;

namespace Trancity
{
	public partial class Editor
	{
		private void Objects_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
			Check_All_Objects_Boxes();
		}

		private void Check_All_Objects_Boxes()
		{
			changeObject.Enabled = Objects_Instance_Box.SelectedIndex >= 0 && Objects_Box.SelectedIndex >= 0;
            Objects_Instance_Box.Enabled = Objects_Instance_Box.Items.Count != 0;
			Objects_Remove_Button.Enabled = Objects_Instance_Box.SelectedIndex >= 0;
			Objects_Location_label.Enabled = Objects_Instance_Box.SelectedIndex >= 0;
			Objects_ShowLocation_Button.Enabled = Objects_Instance_Box.SelectedIndex >= 0;
			Objects_EditLocation_Button.Enabled = Objects_Instance_Box.SelectedIndex >= 0;
		}

        private static DoublePoint ObjectPlacementPoint(DoublePoint cursor, bool snap)
        {
            return snap ? cursor.RoundPoint : cursor;
        }

        private void Objects_Add_Button_Click(object sender, EventArgs e)
		{
            var start = ObjectPlacementPoint(cursor_pos, shift);
            строящийся_объект = new Объект(Objects_Box.Text, start.x, start.y, 0.0, 0.0);
			строящийся_объект.CreateMesh();
			RegisterPendingAction(new AddObjectAction(строящийся_объект));
			EnableControls(value: false);
		}

		private void Object_Instance_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
			Check_All_Objects_Boxes();
		}

		private void ObjectsRemoveButtonClick(object sender, EventArgs e)
		{
			int selectedIndex = Objects_Instance_Box.SelectedIndex;
			DoRegisterAction(new RemoveObjectAction(selectedIndex));
			if (selectedIndex > 0)
			{
				Objects_Instance_Box.SelectedIndex = selectedIndex - 1;
			}
			modified = true;
		}

		private void Objects_EditLocation_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Objects_Instance_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				строящийся_объект = мир.объекты[selectedIndex];
				RegisterPendingAction(new MoveObjectAction(строящийся_объект), doNow: true);
				EnableControls(value: false);
			}
		}

		private void Objects_ShowLocation_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Objects_Instance_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				CenterOn(мир.объекты[selectedIndex].position);
			}
		}
	}
}
