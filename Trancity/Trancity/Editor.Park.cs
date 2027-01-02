using System;
using System.Windows.Forms;

namespace Trancity
{
	public partial class Editor
	{
		private void Park_Add_Button_Click(object sender, EventArgs e)
		{
			DoRegisterAction(new AddDepotAction(new Парк(Localization.Ui("DepotName", "Парк", "Depot"))));
			modified = true;
		}

		private void Park_Box_SelectedIndexChanged(object sender, EventArgs e)
		{
			Check_All_Park_Boxes();
		}

        private void Check_All_Park_Boxes()
        {
            bool flag = Park_Box.SelectedIndex >= 0;
            Park_In_Button.Enabled = flag;
            Park_Out_Button.Enabled = flag;
            Park_Rails_Button.Enabled = flag;
            Park_Remove_Button.Enabled = flag;
            Park_Name_label.Enabled = flag;
            Park_Name_Box.Enabled = flag;
            Park_Name_Box.Text = (flag ? мир.парки[Park_Box.SelectedIndex].название : string.Empty);
            Park_Name_Box.Modified = false;
            Park_ChangeName_Button.Enabled = false;

            // Если парк не выбран, иконки, зависящие от него, скрываем полностью.
            if (!flag)
            {
                Park_Edit_Button.Visible = false;
                Park_In_Button.Visible = false;
                Park_Out_Button.Visible = false;
                Park_Rails_Button.Visible = false;

                // Возвращаем Pushed-флаги в исходное положение, чтобы
                // при следующем выборе парка открывался «Редактировать».
                Park_Edit_Button.Pushed = true;
                Park_In_Button.Pushed = false;
                Park_Out_Button.Pushed = false;
                Park_Rails_Button.Pushed = false;
            }

            ОбновитьРаскрашенныеСплайны();
            UpdateToolBarIcons();
        }

        private void Park_Show_Button_Click(object sender, EventArgs e)
        {
            int idx = Park_Box.SelectedIndex;
            if (idx < 0) return;

            Парк park = мир.парки[idx];
            if (park == null) return;

            // Приоритет: въезд → выезд → первый путь стоянки.
            Road r = park.въезд ?? park.выезд;
            if (r == null && park.пути_стоянки != null && park.пути_стоянки.Length > 0)
                r = park.пути_стоянки[0];

            if (r != null)
            {
                CenterOn(r.НайтиКоординаты(r.Длина / 2.0, 0.0));
            }

            ОбновитьРаскрашенныеСплайны();
        }

        private void Park_ChangeName_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Park_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				мир.парки[selectedIndex].название = Park_Name_Box.Text;
				UpdateParksList();
				Park_Box.SelectedIndex = selectedIndex;
				Park_Name_Box.Modified = false;
				Narad_Box_SelectedIndexChanged(sender, e);
				modified = true;
			}
		}

		private void Park_Name_Box_ModifiedChanged(object sender, EventArgs e)
		{
			Park_ChangeName_Button.Enabled = Park_Name_Box.Modified;
		}

		private void Park_Remove_Button_Click(object sender, EventArgs e)
		{
			int selectedIndex = Park_Box.SelectedIndex;
			if (selectedIndex >= 0)
			{
				DoRegisterAction(new RemoveDepotAction(selectedIndex));
				modified = true;
			}
		}
	}
}