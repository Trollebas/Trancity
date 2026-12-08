using Engine;
using System;
using System.Globalization;
using System.Windows.Forms;
using System.ComponentModel; // Добавляем для атрибутов

namespace Common
{
    public class NumericBox : TextBox
    {
        // ★ 1. Запрещаем дизайнеру сохранять это свойство в InitializeComponent
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public double Value
        {
            get
            {
                // ★ 2. Если мы в дизайнере, не трогаем Xml.DoubleFormat и не грузим движок
                if (DesignMode || LicenseManager.UsageMode == LicenseUsageMode.Designtime)
                {
                    if (string.IsNullOrEmpty(base.Text) || base.Text.Trim().Length == 0) return 0.0;

                    // Пытаемся распарсить безопасно
                    double.TryParse(base.Text.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out double res);
                    return res;
                }

                try
                {
                    return double.Parse(base.Text, Xml.DoubleFormat);
                }
                catch
                {
                    Logger.Log("NumericBox", "Convert string -> double failed!");
                    base.Text = "0";
                    return 0.0;
                }
            }
            set
            {
                base.Text = value.ToString("#0.#");
            }
        }

        public event EventHandler EnterPressed;

        public NumericBox()
        {
            base.KeyPress += NumericBox_KeyPress;
        }

        private void NumericBox_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == '.' && !(sender as TextBox).Text.Contains("."))
            {
                e.KeyChar = '.';
            }
            else if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar))
            {
                e.Handled = true;
            }
            if (e.KeyChar == '\r' && this.EnterPressed != null)
            {
                this.EnterPressed(sender, null);
            }
        }
    }
}