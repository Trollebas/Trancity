using Common;
using Engine;
using SlimDX.Direct3D9;
using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Trancity
{
	public partial class Editor
	{
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter && _editorReady && !loadingCity && !savingZip)
            {
                // Ignore auto-repeat so holding Enter cannot place the new preview.
                bool repeat = (msg.LParam.ToInt64() & (1L << 30)) != 0;
                if (TryBuildWithEnter(repeat)) return true;
            }
            if (keyData == (Keys.Control | Keys.Y) && !loadingCity &&
                Edit_Item.Enabled && Redo_Item.Enabled)
            {
                Redo_Item.PerformClick();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private System.Drawing.Bitmap _editorSplashBg;
        private void Editor_Form_Closing(object sender, CancelEventArgs e)
		{
            if (loadingCity) { e.Cancel = true; return; }
            if (modified)
            {
                var choice = MessageBox.Show(Localization.current_.save_quit, "Transedit",
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Exclamation);
                if (choice == DialogResult.Cancel || (choice == DialogResult.Yes && !SaveCity(false)))
                {
                    e.Cancel = true;
                    return;
                }
            }
            Refresh_Timer.Enabled = false;
            try
            {
                EditorConfig.LastEditorCity = filename ?? "";
                EditorConfig.LastEditorDir = string.IsNullOrEmpty(filename)
                    ? EditorConfig.LastEditorDir
                    : System.IO.Path.GetDirectoryName(filename);
                EditorConfig.Save();
            }
            catch { }
            if (_wheelFilter != null)
            {
                Application.RemoveMessageFilter(_wheelFilter);
                _wheelFilter = null;
            }
        }
        /// <summary>
        /// Нажатые кнопки в редакторе
        /// </summary>
        private static DoublePoint HalfTurn(DoublePoint point, DoublePoint pivot)
        {
            return new DoublePoint(2 * pivot.x - point.x, 2 * pivot.y - point.y);
        }

        private static bool CloseOpenList(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (!child.Visible) continue;
                if (child is ComboBox box && box.DroppedDown)
                {
                    box.DroppedDown = false;
                    return true;
                }
                if (child.HasChildren && CloseOpenList(child)) return true;
            }
            return false;
        }

        private void Editor_Form_KeyDown(object sender, KeyEventArgs e)
		{
            if (loadingCity) { e.SuppressKeyPress = true; return; }
            e.SuppressKeyPress = !edit_panel.Enabled;
            if (e.KeyData == Keys.R && Object_Button.Pushed && !(ActiveControl is TextBoxBase))
            {
                e.SuppressKeyPress = true;
                if (rotateHeld) return;
                rotateHeld = true;
                if (строящийся_объект != null)
                {
                    строящийся_объект.angle0 += Math.PI;
                    process_mouse(mouse_args, click: false);
                }
                else if (Objects_Instance_Box.SelectedIndex >= 0)
                {
                    var item = мир.объекты[Objects_Instance_Box.SelectedIndex];
                    if (!renderPanel.ClientRectangle.Contains(renderPanel.PointToClient(Control.MousePosition))) return;
                    var pivot = cursor_pos;
                    var position = HalfTurn(item.position, pivot);
                    double angle = WrapAngle(item.angle0 + Math.PI);
                    DoRegisterAction(new ModelChange(delegate {
                        var oldPosition = item.position;
                        double oldAngle = item.angle0;
                        objectGrid = null;
                        item.angle0 = angle;
                        item.position = position;
                        position = oldPosition;
                        angle = oldAngle;
                    }));
                }
                return;
            }
			if (e.KeyCode == Keys.W && e.Control)
			{
				MyDirect3D.карта = !MyDirect3D.карта;
				MyDirect3D.масштаб = (MyDirect3D.карта ? 1.0 : 10.0);

                foreach (Road дорога in мир.ВсеДороги)
                {
                    if (дорога is Рельс)
                        ((Рельс)дорога).InvalidateMatrixCache();
                }
            }
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = false;
                e.Handled = true;
                if (escapeHeld) return;
                escapeHeld = true;
                // Первое нажатие закрывает список, сохраняя режим и выделение.
                if (CloseOpenList(this)) return;
                ResetBuildKeys();
                HandleEscapeKey();
                return;
            }
            // Controls that treat Enter as an input key can bypass ProcessCmdKey.
            if (e.KeyCode == Keys.Enter && _editorReady && !savingZip &&
                (e.Modifiers == Keys.None || IsBuilding()) && TryBuildWithEnter(false))
            {
                e.SuppressKeyPress = true;
                return;
            }
            // ★ Пункт 2: Delete / Del — удалить выбранный элемент.
            if (e.KeyCode == Keys.Delete)
            {
                if (DeleteSelectedItem())
                {
                    e.SuppressKeyPress = true;
                    return;
                }
            }
            if (e.Control && (e.KeyCode == Keys.Add || e.KeyCode == Keys.Subtract)) ChangeEditorZoom(e.KeyCode == Keys.Add);
			if (e.KeyCode == Keys.Menu && строящиеся_провода != null)
            {
                e.SuppressKeyPress = false;
                e.Handled = true;
                RefreshWirePreview(true);
                return;
            }
            if (e.KeyCode == Keys.ShiftKey) UpdatePlacementShift(true);
			if (e.KeyCode == Keys.ControlKey) ctrl = true;
			if (строящаяся_дорога != null && (строящаяся_дорога.кривая || строительство_дороги == Стадия_стоительства.Нет))
			{
				if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Z)
				{
					switch (строительство_дороги)
					{
					case Стадия_стоительства.Нет:
					case Стадия_стоительства.Первый_конец:
						строящаяся_дорога.направления[0] -= Math.PI / 36.0;
						if (строящаяся_дорога.направления[0] <= -Math.PI) строящаяся_дорога.направления[0] += Math.PI * 2.0;
						break;
					case Стадия_стоительства.Второй_конец:
						строящаяся_дорога.направления[1] -= Math.PI / 36.0;
						if (строящаяся_дорога.направления[1] <= -Math.PI) строящаяся_дорога.направления[1] += Math.PI * 2.0;
						break;
					}
                    _splineUserRotated = true;
                    process_mouse(mouse_args, click: false);
				}
				if (e.KeyCode == Keys.Up || e.KeyCode == Keys.A)
				{
					switch (строительство_дороги)
					{
					case Стадия_стоительства.Нет:
					case Стадия_стоительства.Первый_конец:
						строящаяся_дорога.направления[0] += Math.PI / 36.0;
						if (строящаяся_дорога.направления[0] > Math.PI) строящаяся_дорога.направления[0] -= Math.PI * 2.0;
						break;
					case Стадия_стоительства.Второй_конец:
						строящаяся_дорога.направления[1] += Math.PI / 36.0;
						if (строящаяся_дорога.направления[1] > Math.PI) строящаяся_дорога.направления[1] -= Math.PI * 2.0;
						break;
					}
                    _splineUserRotated = true;
                    process_mouse(mouse_args, click: false);
				}
			}
			if (строящаяся_дорога != null)
			{
				if (e.KeyCode == Keys.Left || e.KeyCode == Keys.X)
				{
					if (строительство_дороги == Стадия_стоительства.Первый_конец || строительство_дороги == Стадия_стоительства.Нет) { строящаяся_дорога.ширина[0] -= 0.5; if (строящаяся_дорога.ширина[0] < 0.5) строящаяся_дорога.ширина[0] = 0.5; }
					if (строительство_дороги == Стадия_стоительства.Второй_конец || строительство_дороги == Стадия_стоительства.Нет) { строящаяся_дорога.ширина[1] -= 0.5; if (строящаяся_дорога.ширина[1] < 0.5) строящаяся_дорога.ширина[1] = 0.5; }
					process_mouse(mouse_args, click: false);
				}
				if (e.KeyCode == Keys.Right || e.KeyCode == Keys.S)
				{
					if (строительство_дороги == Стадия_стоительства.Первый_конец || строительство_дороги == Стадия_стоительства.Нет) строящаяся_дорога.ширина[0] += 0.5;
					if (строительство_дороги == Стадия_стоительства.Второй_конец || строительство_дороги == Стадия_стоительства.Нет) строящаяся_дорога.ширина[1] += 0.5;
					process_mouse(mouse_args, click: false);
				}
				if (e.KeyCode == Keys.Next || e.KeyCode == Keys.C)
				{
					if (строительство_дороги == Стадия_стоительства.Первый_конец || строительство_дороги == Стадия_стоительства.Нет) { строящаяся_дорога.высота[0] -= 0.5; if (строящаяся_дорога.высота[0] < 0.0) строящаяся_дорога.высота[0] = 0.0; }
					if (строительство_дороги == Стадия_стоительства.Второй_конец || строительство_дороги == Стадия_стоительства.Нет) { строящаяся_дорога.высота[1] -= 0.5; if (строящаяся_дорога.высота[1] < 0.0) строящаяся_дорога.высота[1] = 0.0; }
					process_mouse(mouse_args, click: false);
				}
				if (e.KeyCode == Keys.Prior || e.KeyCode == Keys.D)
				{
					if (строительство_дороги == Стадия_стоительства.Первый_конец || строительство_дороги == Стадия_стоительства.Нет) строящаяся_дорога.высота[0] += 0.5;
					if (строительство_дороги == Стадия_стоительства.Второй_конец || строительство_дороги == Стадия_стоительства.Нет) строящаяся_дорога.высота[1] += 0.5;
					process_mouse(mouse_args, click: false);
				}
			}
			if (строящиеся_провода != null)
			{
				if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Z)
				{
					RotateWire(строящиеся_провода, -Math.PI / 36.0);
                    process_mouse(mouse_args, click: false);
				}
				if (e.KeyCode == Keys.Up || e.KeyCode == Keys.A)
				{
					RotateWire(строящиеся_провода, +Math.PI / 36.0);
                    process_mouse(mouse_args, click: false);
				}
                if (e.KeyCode == Keys.Next || e.KeyCode == Keys.C)
                {
                    double minH = -Максимальная_глубина_провода;
                    if (строящиеся_провода.стадия == Стадия_стоительства.Первый_конец || строящиеся_провода.стадия == Стадия_стоительства.Нет)
                    {
                        строящиеся_провода.высота[0] -= 0.5;
                        if (строящиеся_провода.высота[0] < minH) строящиеся_провода.высота[0] = minH;
                    }
                    if (строящиеся_провода.стадия == Стадия_стоительства.Второй_конец || строящиеся_провода.стадия == Стадия_стоительства.Нет)
                    {
                        строящиеся_провода.высота[1] -= 0.5;
                        if (строящиеся_провода.высота[1] < minH) строящиеся_провода.высота[1] = minH;
                    }
                    process_mouse(mouse_args, click: false);
                }
                if (e.KeyCode == Keys.Prior || e.KeyCode == Keys.D)
				{
					if (строящиеся_провода.стадия == Стадия_стоительства.Первый_конец || строящиеся_провода.стадия == Стадия_стоительства.Нет) строящиеся_провода.высота[0] += 0.5;
					if (строящиеся_провода.стадия == Стадия_стоительства.Второй_конец || строящиеся_провода.стадия == Стадия_стоительства.Нет) строящиеся_провода.высота[1] += 0.5;
					process_mouse(mouse_args, click: false);
				}
			}

			if (строящийся_сигнал_сигнальной_системы != null)
			{
				if (e.KeyCode == Keys.Left || e.KeyCode == Keys.X) { строящийся_сигнал_сигнальной_системы.положение.отклонение = Math.Round(строящийся_сигнал_сигнальной_системы.положение.отклонение + 0.2, 1); process_mouse(mouse_args, click: false); }
				if (e.KeyCode == Keys.Right || e.KeyCode == Keys.S) { строящийся_сигнал_сигнальной_системы.положение.отклонение = Math.Round(строящийся_сигнал_сигнальной_системы.положение.отклонение - 0.2, 1); process_mouse(mouse_args, click: false); }
				if (e.KeyCode == Keys.Up || e.KeyCode == Keys.D) { строящийся_сигнал_сигнальной_системы.положение.высота += 0.2; process_mouse(mouse_args, click: false); }
				if (e.KeyCode == Keys.Down || e.KeyCode == Keys.C) { строящийся_сигнал_сигнальной_системы.положение.высота = Math.Max(строящийся_сигнал_сигнальной_системы.положение.высота - 0.2, 0.0); process_mouse(mouse_args, click: false); }
			}
			if (строящийся_светофор != null)
			{
				if (e.KeyCode == Keys.Left || e.KeyCode == Keys.X) { строящийся_светофор.положение.отклонение += 0.2; process_mouse(mouse_args, click: false); }
				if (e.KeyCode == Keys.Right || e.KeyCode == Keys.S) { строящийся_светофор.положение.отклонение -= 0.2; process_mouse(mouse_args, click: false); }
				if (e.KeyCode == Keys.Up || e.KeyCode == Keys.D) { строящийся_светофор.положение.высота += 0.2; process_mouse(mouse_args, click: false); }
				if (e.KeyCode == Keys.Down || e.KeyCode == Keys.C) { строящийся_светофор.положение.высота = Math.Max(строящийся_светофор.положение.высота - 0.2, 0.0); process_mouse(mouse_args, click: false); }
			}
			if (строящийся_объект != null)
			{
				switch (e.KeyCode)
				{

                    case Keys.Z: строящийся_объект.angle0 -= Math.PI / 36.0; break;
				case Keys.A: строящийся_объект.angle0 += Math.PI / 36.0; break;
				case Keys.D: строящийся_объект.height0 += 0.5; break;
				case Keys.C: строящийся_объект.height0 = Math.Max(строящийся_объект.height0 - 0.5, 0.0); break;
				}
				if (строящийся_объект.angle0 > Math.PI) строящийся_объект.angle0 -= Math.PI * 2.0;
				else if (строящийся_объект.angle0 < -Math.PI) строящийся_объект.angle0 += Math.PI * 2.0;
			}
            if (e.KeyData != Keys.Z || !Route_Button.Pushed || Route_Box.SelectedIndex < 0 || Route_Runs_Box.SelectedIndex < 0) return;
			Trip trip = выбранный_рейс;
			System.Collections.Generic.List<Road> list = new System.Collections.Generic.List<Road>(trip.pathes);
			if (list.Count <= 0) return;
            var used = new System.Collections.Generic.Dictionary<Road, bool>();
            foreach (Road road in list) if (road != null) used[road] = true;
            while (list[list.Count - 1]?.следующиеДороги?.Length == 1)
            {
                Road next = list[list.Count - 1].следующиеДороги[0];
                if (next == null || used.ContainsKey(next) ||
                    !IsRoadCompatibleWithTransport(next, выбранный_маршрут.typeOfTransport)) break;
                used.Add(next, true);
                list.Add(next);
            }
            if (list.Count == trip.pathes.Length) return;
            ChangeTripPath(trip, list.ToArray());
            игрок.cameraPosition.XZPoint = trip.дорога_прибытия.концы[1];
		}

		private void Editor_Form_KeyUp(object sender, KeyEventArgs e)
		{
			e.SuppressKeyPress = false;
            if (e.KeyCode == Keys.R) rotateHeld = false;
            if (e.KeyCode == Keys.Escape) escapeHeld = false;
            if (e.KeyCode == Keys.Menu) RefreshWirePreview(false);
            if (e.KeyCode == Keys.ShiftKey) UpdatePlacementShift(false);
			if (e.KeyCode == Keys.ControlKey) ctrl = false;
		}

        private void UpdatePlacementShift(bool down)
        {
            if (shift == down) return;
            shift = down;
            if (строящийся_объект != null && mouse_args != null)
                process_mouse(mouse_args, click: false);
        }

        private void RefreshWirePreview(bool down)
        {
            var line = строящиеся_провода;
            if (line == null || line.стадия != Стадия_стоительства.Нет) return;
            line.ReversePreview(down);
            if (mouse_args != null) process_mouse(mouse_args, click: false);
        }

        // Splash-форма для редактора
        private Form _editorSplash;
        private Form _editorSplashBack;

        private void ShowEditorSplash()
        {
            if (_editorSplash != null && !_editorSplash.IsDisposed) return;

            // Загружаем splash.png и размываем.
            try
            {
                string path = System.IO.Path.Combine(
    System.IO.Path.Combine(Application.StartupPath, "Data"),
    "splash.png");
                if (!System.IO.File.Exists(path))
                    path = "splash.png";   // рабочая директория уже = Data

                if (System.IO.File.Exists(path))
                {
                    using (var src = new System.Drawing.Bitmap(path))
                    {
                        _editorSplashBg = BlurBitmap(src, 6);
                    }
                }
            }
            catch { _editorSplashBg = null; }

            _editorSplash = new SplashForm
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.CenterScreen,
                Size = new Size(720, 360),
                BackColor = System.Drawing.Color.FromArgb(20, 40, 60),
                TopMost = true,
                ShowInTaskbar = false
            };
            _editorSplashBack = new SplashForm
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.CenterScreen,
                Size = new Size(2560, 1440),
                BackColor = System.Drawing.Color.FromArgb(20, 40, 60),
                TopMost = false,
                ShowInTaskbar = false
            };

            // Отрисовка: фон (размытый splash.png) → затемнение → текст.
            _editorSplash.Paint += (s, ev) =>
            {
                var g = ev.Graphics;

                if (_editorSplashBg != null)
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(_editorSplashBg, _editorSplash.ClientRectangle);
                }

                // Затемняем фон, чтобы текст был читаемым.
                using (var br = new System.Drawing.SolidBrush(
                           System.Drawing.Color.FromArgb(140, 0, 0, 0)))
                {
                    g.FillRectangle(br, _editorSplash.ClientRectangle);
                }

                // Центральный текст.
                using (var sf = new System.Drawing.StringFormat())
                {
                    sf.Alignment = System.Drawing.StringAlignment.Center;
                    sf.LineAlignment = System.Drawing.StringAlignment.Center;

                    using (var font = new System.Drawing.Font("Verdana", 22f, System.Drawing.FontStyle.Bold))
                    using (var brush = new System.Drawing.SolidBrush(System.Drawing.Color.White))
                    {
                        g.DrawString(Localization.Ui("Splash", "Transedit\nЗагрузка...", "Transedit\nLoading..."), font, brush,
                                     _editorSplash.ClientRectangle, sf);
                    }
                }
            };
            _editorSplashBack.Show();
            _editorSplash.Show();
            _editorSplash.BringToFront();
            _editorSplash.Refresh();
            Application.DoEvents();
        }

        /// <summary>
        /// Дешёвое размытие: последовательные downscale + upscale.
        /// Для превью splash.png этого достаточно и работает быстро
        /// (нет попиксельных свёрток).
        /// </summary>
        private static System.Drawing.Bitmap BlurBitmap(System.Drawing.Bitmap src, int radius)
        {
            if (src == null) return null;

            System.Drawing.Bitmap current = new System.Drawing.Bitmap(src);

            for (int pass = 0; pass < 3; pass++)
            {
                int factor = Math.Max(2, radius * (pass + 1));
                int w = Math.Max(1, current.Width / factor);
                int h = Math.Max(1, current.Height / factor);

                var small = new System.Drawing.Bitmap(w, h);
                using (var g = System.Drawing.Graphics.FromImage(small))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    g.DrawImage(current, 0, 0, w, h);
                }

                var next = new System.Drawing.Bitmap(current.Width, current.Height);
                using (var g = System.Drawing.Graphics.FromImage(next))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(small, 0, 0, current.Width, current.Height);
                }

                current.Dispose();
                small.Dispose();
                current = next;
            }

            return current;
        }

        private sealed class SplashForm : Form
        {
            public SplashForm()
            {
                DoubleBuffered = true;
            }
        }

        private void HideEditorSplash()
        {
            if (_editorSplash != null && !_editorSplash.IsDisposed)
            {
                _editorSplash.Close();
                _editorSplash.Dispose();
                _editorSplashBack.Close();
                _editorSplashBack.Dispose();
            }
            _editorSplash = null;

            if (_editorSplashBg != null)
            {
                _editorSplashBg.Dispose();
                _editorSplashBg = null;
            }
            // в Dispose(bool) или в OnFormClosed
            renderPanel.MouseLeave -= panel_MouseLeave;
        }

        private void Editor_Form_Load(object sender, EventArgs e)
        {
            try
            {
                Refresh_Timer.Enabled = false;
                ShowEditorSplash();
                Logger.Log("EditorLoad", "Step 1: Splash shown");

                Directory.SetCurrentDirectory(Application.StartupPath + "\\Data");
                Logger.Log("EditorLoad", "Step 2: Dir changed");

                Logger.Log("EditorLoad", "Step 2.1: Before new DeviceOptions");
                DeviceOptions deviceOptions = new DeviceOptions();
                Logger.Log("EditorLoad", "Step 2.2: After new DeviceOptions");

                deviceOptions.vSync = false;
                Logger.Log("EditorLoad", "Step 2.3: After vSync");

                deviceOptions.windowed = true;
                Logger.Log("EditorLoad", "Step 2.4: After windowed");

                // ★ ПРОВЕРКА НА NULL
                if (renderPanel == null)
                {
                    Logger.Log("EditorLoad", "Step 2.5: FATAL! renderPanel is NULL");
                    throw new Exception("renderPanel is null! Check InitializeComponent().");
                }
                else
                {
                    Logger.Log("EditorLoad", "Step 2.5: renderPanel is OK");
                }

                deviceOptions.windowedX = renderPanel.Width;
                Logger.Log("EditorLoad", "Step 2.6: After windowedX");

                deviceOptions.windowedY = renderPanel.Height;
                Logger.Log("EditorLoad", "Step 2.7: After windowedY");

                deviceOptions.vertexProcessingMode = 1;
                Logger.Log("EditorLoad", "Step 3: DeviceOptions set");

                if (!MyDirect3D.InitializeWOpt(renderPanel, deviceOptions))
                {
                    MessageBox.Show(Localization.Ui("DeviceError", "Не удалось запустить Direct3D.", "Could not initialize Direct3D."), "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                    Close();
                    return;
                }
                Logger.Log("EditorLoad", "Step 4: D3D initialized");

                int vw = Math.Max(1, ClientSize.Width);
                int vh = Math.Max(1, ClientSize.Height - toolBar.Height - statusBar.Height);
                renderPanel.Size = new Size(vw, vh);
                MyDirect3D.Window_Width = vw;
                MyDirect3D.Window_Height = vh;
                MyDirect3D.viewport_x = null;
                Logger.Log("EditorLoad", "Step 5: Resized");

                MainForm.in_editor = true;
                MyDirect3D.вид_сверху = true;
                Road.качествоДороги = 5.0;
                Рельс.качество_рельсов = 5.0;
                Logger.Log("EditorLoad", "Step 6: Static settings");

                ApplyLocalization();
                Logger.Log("EditorLoad", "Step 7: Localization applied");

                Stop.неЗагружаемКартинки = true;
                Reset_World();
                без_игроков = new Игрок[0];
                Logger.Log("EditorLoad", "Step 8: World reset");

                toolBar_ButtonClick(this, new ToolBarButtonClickEventArgs(Edit_Button));
                Logger.Log("EditorLoad", "Step 9: ToolBar clicked");

                RefreshPanelSize(this, EventArgs.Empty);
                _editorReady = true;
                UpdateToolBarIcons();
                HideEditorSplash();
                Logger.Log("EditorLoad", "Step 10: Editor Ready");

                if (мир != null && мир.ВсеДороги != null && мир.ВсеДороги.Length > 0)
                    StartPrewarm();

                renderPanel.Size = new Size(2560, 1440);
                MyDirect3D.Window_Width = 2560;
                MyDirect3D.Window_Height = 1440;
                MyDirect3D.viewport_x = null;
                if (игроки != null && MyDirect3D.device != null)
                {
                    try { MyDirect3D.ResetViewports(игроки.Length); } catch { }
                }
                RefreshPanelSize(this, EventArgs.Empty);

                edit_panel.VisibleChanged += (s, ev) => RefreshPanelSize(this, EventArgs.Empty);
                narad_panel.VisibleChanged += (s, ev) => RefreshPanelSize(this, EventArgs.Empty);
                Resize += EditorWindowResize;

                string startDir = System.IO.Path.Combine(Application.StartupPath, "Cities");
                try
                {
                    EditorConfig.Load();

                    if (!string.IsNullOrEmpty(EditorConfig.LastEditorDir) &&
                        System.IO.Directory.Exists(EditorConfig.LastEditorDir))
                        startDir = EditorConfig.LastEditorDir;
                    else if (!string.IsNullOrEmpty(EditorConfig.LastEditorCity))
                    {
                        string dir = System.IO.Path.GetDirectoryName(EditorConfig.LastEditorCity);
                        if (!string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir))
                            startDir = dir;
                    }
                }
                catch { }

                if (openFileDialog != null) openFileDialog.InitialDirectory = startDir;
                if (saveFileDialog != null) saveFileDialog.InitialDirectory = startDir;
                if (openFileDialog != null) openFileDialog.RestoreDirectory = true;
                if (saveFileDialog != null) saveFileDialog.RestoreDirectory = true;
                Logger.Log("EditorLoad", "Step 11: All done successfully");
            }
            catch (Exception ex)
            {
                Logger.Log("Editor_Form_Load.FATAL", "Критическая ошибка при загрузке формы:\n" + ex.ToString());
                MessageBox.Show(this, Localization.Ui("EditorError", "Ошибка при загрузке редактора:\n", "Could not load the editor:\n") + ex.Message, "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        private bool escapeHeld, rotateHeld;

        private void HandleEscapeKey()
        {
            _lastWireValid = false;
            _curveAnchorSet = false;
            if (строящиеся_провода != null)
            {
                if (_pendingAction != null) ClearPendingAction();
                строящиеся_провода = null;
                if (Troll_lines_Button.Pushed && Troll_lines_Draw_Button.Pushed)
                    toolBar_ButtonClick(this, new ToolBarButtonClickEventArgs(Troll_lines_Edit_Button));
                return;
            }

            bool buildingRoad = Rail_Button.Pushed && (Rail_Build_Direct_Button.Pushed ||
                Rail_Build_Curve_Button.Pushed || Rail_Build_попутки_Button.Pushed || Rail_Build_встречки_Button.Pushed);
            if (строящаяся_дорога != null)
            {
                if (строящаяся_дорога.концы != null && строящаяся_дорога.концы.Length > 0)
                    _lastSplineStart = строящаяся_дорога.концы[0];
                строительство_дороги = Стадия_стоительства.Нет;
                _activeSnap = _candidateSnap = ActiveSnapKind.None;
                строящаяся_дорога = null;
                EnableControls(true);
                if (buildingRoad) toolBar_ButtonClick(this, new ToolBarButtonClickEventArgs(Rail_Edit_Button));
                return;
            }
            if (_pendingAction != null || строящаяся_остановка != null || строящийся_объект != null ||
                строящийся_светофор != null || строящийся_светофорный_сигнал != null ||
                строящийся_сигнал_сигнальной_системы != null || строящийся_элемент_сигнальной_системы != null)
            {
                if (_pendingAction != null) ClearPendingAction();
                строящаяся_остановка = null;
                строящийся_объект = null;
                строящийся_светофор = null;
                строящийся_светофорный_сигнал = null;
                строящийся_сигнал_сигнальной_системы = null;
                строящийся_элемент_сигнальной_системы = null;
                EnableControls(true);
                return;
            }

            // Снятие выделения — отдельный шаг перед выходом из режима.
            bool selected = false;
            foreach (ComboBox box in new ComboBox[] { Objects_Instance_Box, Splines_Instance_Box,
                Stops_Box, Park_Box, Route_Box, Route_Runs_Box, Narad_Box, Narad_Runs_Box,
                Signals_Box, Signals_Element_Box, Svetofor_Box, Svetofor_Element_Box })
            {
                if (box.SelectedIndex < 0) continue;
                box.SelectedIndex = -1;
                selected = true;
            }
            if (selected) { UpdateToolBarIcons(); return; }
            if (buildingRoad)
            {
                toolBar_ButtonClick(this, new ToolBarButtonClickEventArgs(Rail_Edit_Button));
                return;
            }
            if (!Edit_Button.Pushed || Rail_Button.Pushed || Troll_lines_Button.Pushed || Stops_Button.Pushed ||
                Park_Button.Pushed || Route_Button.Pushed || Signals_Button.Pushed ||
                Svetofor_Button.Pushed || Object_Button.Pushed)
            {
                toolBar_ButtonClick(this, new ToolBarButtonClickEventArgs(Edit_Button));
                return;
            }

            if (игрок == null || мир == null) return;
            // Esc меняет только масштаб, сохраняя позицию камеры.
            игрок.cameraPositionChange = Double3DPoint.Zero;
            MyDirect3D.масштаб = 10.0;
            if (MyDirect3D.карта)
            {
                MyDirect3D.карта = false;
                foreach (Road road in мир.ВсеДороги)
                    if (road is Рельс rail) rail.InvalidateMatrixCache();
            }
            UpdateStatusBar();
        }

        private void EditorDeactivate(object sender, EventArgs e)
        {
            ResetBuildKeys();
            escapeHeld = rotateHeld = shift = false;
            // ★ Не останавливаем рендер, пока открыты дочерние формы (StopListForm и т.п.):
            //   иначе телепорт по двойному клику не видно, пока не кликнешь обратно в редактор.
            //   OwnedForms заполняется автоматически, когда форма открыта через Show(this).
            if (OwnedForms != null && OwnedForms.Length > 0) return;
            if (WindowState == FormWindowState.Minimized) Refresh_Timer.Stop();
            else Refresh_Timer.Interval = 250; // Видимое неактивное окно тоже должно перерисовываться.
        }

        private bool wasMinimized;

        private void EditorWindowResize(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized)
            {
                wasMinimized = true;
                Refresh_Timer.Stop();
                return;
            }
            RefreshPanelSize(sender, e);
            if (!wasMinimized) return;
            wasMinimized = false;
            Refresh_Timer.Interval = 30;
            renderPanel.Invalidate();
            Refresh_Timer.Start();
        }

        private void EditorActivated(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized) return;
            Refresh_Timer.Interval = 30;
            if (_editorReady) RefreshPanelSize(sender, e);
            if (!Refresh_Timer.Enabled) Refresh_Timer.Enabled = true;
        }

        private void Find_MinRadius_Item_Click(object sender, EventArgs e)
		{
			double num = 0.0;
			Road road = null;
			Road[] всеДороги = мир.ВсеДороги;

			foreach (Road road2 in всеДороги)
			{
				if (road2.кривая && (num == 0.0 || road2.АбсолютныйРадиус < num)) { road = road2; num = road2.АбсолютныйРадиус; }
			}
			if (road != null)
			{
				игрок.cameraPosition.XZPoint = road.концы[0];
				MessageBox.Show(this, string.Format(Localization.current_.min_radius, num.ToString("0.00")), "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
			}
			else MessageBox.Show(this, Localization.current_.no_curves, "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		}

		private void Check_стыки_Item_Click(object sender, EventArgs e)
		{
			int num = 0;
			int num2 = 0;
			Road[] всеДороги = мир.ВсеДороги;
            MapGrid.Connect(всеДороги);
			foreach (Road road in всеДороги)
			{
				
				if (road.предыдущиеДороги.Length == 0) { num++; игрок.cameraPosition.XZPoint = road.концы[0]; }
				if (road.следующиеДороги.Length == 0) { num2++; игрок.cameraPosition.XZPoint = road.концы[1]; }
			}
			if (num > 0 && num2 > 0) MessageBox.Show(this, string.Format(Localization.current_.joints_begin_end, num.ToString(), num2.ToString()), "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			else if (num > 0) MessageBox.Show(this, string.Format(Localization.current_.joints_begin, num.ToString()), "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			else if (num2 > 0) MessageBox.Show(this, string.Format(Localization.current_.joints_end, num2.ToString()), "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			else MessageBox.Show(this, Localization.current_.joints_checked, "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		}

		private void ComputeAllTime_Item_Click(object sender, EventArgs e)
		{
			System.Collections.Generic.List<Trip> list = new System.Collections.Generic.List<Trip>();
			System.Collections.Generic.List<int> list2 = new System.Collections.Generic.List<int>();
			Route[] маршруты = мир.маршруты;
			foreach (Route route in маршруты)
			{
				list.AddRange(route.AllTrips);
				for (int j = 0; j < route.AllTrips.Count; j++) list2.Add(route.typeOfTransport);
			}
			for (int k = 0; k < list.Count; k++)
			{
				if (list[k].время_прибытия != 0.0) { list.RemoveAt(k); list2.RemoveAt(k); k--; }
			}
			if (list.Count == 0) { MessageBox.Show(this, Localization.current_.routes_computed, "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation); return; }
			Refresh_Timer.Enabled = false;
			for (int l = 0; l < list.Count; l++)
			{
				if (list[l].pathes.Length == 0) { MessageBox.Show(Localization.current_.route_failed, "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation); continue; }
				мир.time = 0.0;
				ComputeTimeDialog computeTimeDialog = new ComputeTimeDialog(мир, list2[l], list[l], игрок);
				computeTimeDialog.Text = $"{computeTimeDialog.Text} ({l + 1} {Localization.current_.of} {list.Count})";
				if (computeTimeDialog.ShowDialog(this) == DialogResult.Cancel) break;
				list[l].время_прибытия = мир.time;
			}
			мир.time = 0.0;
			Refresh_Timer.Enabled = true;
			Route_Runs_Box_SelectedIndexChanged(null, new EventArgs());
			modified = true;
		}

		private void Refresh_All_TripStop_Lists_Item_Click(object sender, EventArgs e)
		{
			мир.остановки.Sort((System.Collections.Generic.IComparer<Stop>)null);
			Route[] маршруты = мир.маршруты;
			foreach (Route route in маршруты)
				for (int j = 0; j < route.AllTrips.Count; j++)
					route.AllTrips[j].InitTripStopList();
			modified = true;
		}

        private void StartPrewarm()
        {
            if (мир == null || мир.ВсеДороги == null) return;

            // ★ Обновляем связи один раз, чтобы MatricesCount для рельсов
            //   посчитал правильное число сегментов (стрелки зависят от соседей).
            Road[] all = мир.ВсеДороги;
            MapGrid.Connect(all);

            _prewarmRoads = all;
            _prewarmIndex = 0;
            _prewarmActive = all.Length > 0;
        }

        private void PrewarmStep()
        {
            if (!_prewarmActive || _prewarmRoads == null) return;

            // ★ Не мешаем активному строительству — иначе пользователь
            //   почувствует просадку при перетаскивании превью.
            if (IsBuilding()) return;

            Road.PrewarmMode = true;
            try
            {
                int end = Math.Min(_prewarmIndex + PREWARM_PER_TICK, _prewarmRoads.Length);
                for (int i = _prewarmIndex; i < end; i++)
                {
                    Road r = _prewarmRoads[i];
                    if (r == null) continue;
                    try { r.PrewarmMatrixCache(); }
                    catch (Exception ex) { Logger.Log("Prewarm", ex.Message); }
                }
                _prewarmIndex = end;

                if (_prewarmIndex >= _prewarmRoads.Length)
                {
                    _prewarmActive = false;
                    _prewarmRoads = null;
                }
            }
            finally
            {
                Road.PrewarmMode = false;
            }
        }

        private int _lastRenderErrTick = 0;
        private int _renderErrSuppressed = 0;

        private void Refresh_Timer_Tick(object sender, EventArgs e)
        {
            if (!Refresh_Timer.Enabled || savingZip || WindowState == FormWindowState.Minimized) return;
            // После потери Direct3D Present может пропускать кадры без исключения.
            // Проверяем до BeginScene, пока таймер ещё включён для повторной попытки.
            if (MyDirect3D.device != null && !MyDirect3D.EnsureDeviceReady()) return;

            // ★ Прогрев кэша матриц: обрабатываем N объектов за тик.
            //   Так большая карта перестаёт «дёргаться» при первом пролёте.
            if (!loadingCity) PrewarmStep();

            // --- Пока мир не готов, рисуем splash вместо сцены. ---
            if (мир == null || игра == null || игроки == null || MyDirect3D.device == null)
            {
                try
                {
                    MyDirect3D.device.BeginScene();
                    MyDirect3D.device.Clear(ClearFlags.ZBuffer | ClearFlags.Target, 0, 1f, 0);
                    MyGUI.Splash();
                    MyDirect3D.device.EndScene();
                }
                catch (Exception ex)
                {
                    Logger.Log("Editor.Refresh_Timer_Tick.splash", ex.ToString());
                    Refresh_Timer.Enabled = false; // ★ ДОБАВИТЬ: останавливаем таймер при фатальной ошибке
                }
                return;
            }

            Refresh_Timer.Enabled = false;
            bool sceneOpen = false;
            bool gameRendered = false;

            try
            {
                // Пока что-то строится — обновляем позицию из ЖИВОЙ позиции курсора
                // (Control.MousePosition), а не из последнего MouseMove. Иначе при уходе
                // курсора за пределы renderPanel (правая панель, тулбар, край окна)
                // события перестают приходить и сплайн "зависает".
                if (!loadingCity && _editorReady && ContainsFocus && IsBuilding())
                {
                    try { process_mouse(mouse_args, click: false); }
                    catch (Exception ex) { Logger.Log("Editor.Refresh_Timer_Tick.pm", ex.ToString()); }
                }
                мир.Обновить_время();
                MyDirect3D.device.BeginScene();
                sceneOpen = true;

                MyDirect3D.ResetViewports(игроки.Length);
                MyDirect3D.SetViewport(-1);
                MyDirect3D.device.Clear(ClearFlags.ZBuffer | ClearFlags.Target, 0, 1f, 0);
            UpdateObjectHighlight();
            игра.EditorLight = loadingCity ? null : selectedSignal as Светофор;
                // ★ Включаем PreviewMode — все меши, попавшие в очередь Render(),
                //   отрисуются поверх сцены с отключённым Z-тестом. Тогда существующие
                //   дороги не будут «прогрызать» превью в точке привязки.
                if (loadingCity)
                {
                    // Карта появляется по мере загрузки. Превью и выделение ещё относятся к прежней карте.
                    игра.Render();
                    gameRendered = true;
                    return;
                }
                MeshObject.PreviewMode = true;
                try
                {
                    if (строящаяся_дорога != null)
                    {
                        if (Rail_Build_попутки_Button.Pushed)
                        {
                            if (Rail_Build_попутки1_Button.Pushed)
                            {
                                Road r1 = строящаяся_дорога1;
                                if (r1 != null) r1.Render();
                            }
                            else if (Rail_Build_попутки2_Button.Pushed)
                            {
                                Road r1 = строящаяся_дорога1;
                                Road r2 = строящаяся_дорога2;
                                if (r1 != null) r1.Render();
                                if (r2 != null) r2.Render();
                            }
                            else if (Rail_Build_попутки3_Button.Pushed)
                            {
                                Road r1 = строящаяся_дорога1;
                                Road r2 = строящаяся_дорога2;
                                Road r3 = строящаяся_дорога3;
                                if (r1 != null) r1.Render();
                                if (r2 != null) r2.Render();
                                if (r3 != null) r3.Render();
                            }
                        }
                        if (Rail_Build_встречки_Button.Pushed)
                        {
                            Road road3 = строящаяся_обратная_дорога;
                            Road road4 = строящаяся_обратная_дорога1;
                            Road road5 = строящаяся_обратная_дорога2;
                            if (Rail_Build_встречки1_Button.Pushed) road3?.Render();
                            else if (Rail_Build_встречки2_Button.Pushed) { road3?.Render(); road4?.Render(); }
                            else if (Rail_Build_встречки3_Button.Pushed) { road3?.Render(); road4?.Render(); road5?.Render(); }
                        }
                        строящаяся_дорога.Render();
                    }
                    else if (строящаяся_остановка != null) строящаяся_остановка.Render();
                    else if (строящийся_объект != null) строящийся_объект.Render();
                    else if (строящийся_светофор != null) строящийся_светофор.Render();
                    else if (строящийся_сигнал_сигнальной_системы != null) строящийся_сигнал_сигнальной_системы.Render();
                }
                finally
                {
                    MeshObject.PreviewMode = false;
                }

                // ★ Санитарная очистка: превью живёт, только пока активен его режим.
                //   Иначе при быстром переключении через tooltip остаются «залипшие»
                //   провода / сплайны / остановки у курсора.
                if (строящаяся_дорога != null
                    && !(Rail_Button.Pushed
                         && (Rail_Build_Direct_Button.Pushed || Rail_Build_Curve_Button.Pushed)))
                {
                    _curveAnchorSet = false;
                    строительство_дороги = Стадия_стоительства.Нет;
                    _activeSnap = ActiveSnapKind.None;
                    _candidateSnap = ActiveSnapKind.None;
                    строящаяся_дорога = null;
                    edit_panel.Enabled = true;
                }
                if (строящиеся_провода != null
                    && !(Troll_lines_Button.Pushed && Troll_lines_Draw_Button.Pushed))
                {
                    try { ClearPendingAction(); } catch { _pendingAction = null; }
                    строящиеся_провода = null;
                }
                if (строящаяся_остановка != null && !Stops_Button.Pushed)
                {
                    if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                    строящаяся_остановка = null;
                    edit_panel.Enabled = true;
                }
                if (строящийся_объект != null && !Object_Button.Pushed)
                {
                    if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                    строящийся_объект = null;
                    edit_panel.Enabled = true;
                }
                if (строящийся_светофор != null && !Svetofor_Button.Pushed)
                {
                    if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                    строящийся_светофор = null;
                    edit_panel.Enabled = true;
                }
                if (строящийся_светофорный_сигнал != null && !Svetofor_Button.Pushed)
                {
                    if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                    строящийся_светофорный_сигнал = null;
                    edit_panel.Enabled = true;
                }
                if (строящийся_сигнал_сигнальной_системы != null && !Signals_Button.Pushed)
                {
                    if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                    строящийся_сигнал_сигнальной_системы = null;
                    edit_panel.Enabled = true;
                }
                if (строящийся_элемент_сигнальной_системы != null && !Signals_Button.Pushed)
                {
                    if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                    строящийся_элемент_сигнальной_системы = null;
                    edit_panel.Enabled = true;
                }

                // RenderMeshesA() уже вызывается внутри Game.Render() — здесь дублировать не нужно.
                if (строящиеся_провода == null) игра.RenderWirePreview = null;
                else if (игра.RenderWirePreview == null) игра.RenderWirePreview = DrawWirePreview;
                if (!Signals_Button.Pushed) игра.RenderEditorContacts = null;
                else if (игра.RenderEditorContacts == null) игра.RenderEditorContacts = RenderSignalContacts;
                игра.Render();          // Game.Render() сам вызывает EndScene в конце
                gameRendered = true;
            }
            catch (SlimDX.Direct3D9.Direct3D9Exception ex)
            {
                Logger.Log("Editor.Refresh_Timer_Tick", "D3D: " + ex.Message);
            }
            catch (Exception ex)
            {
                int now = Environment.TickCount;
                if (now - _lastRenderErrTick > 1500)
                {
                    if (_renderErrSuppressed > 0)
                        Logger.Log("Editor.Refresh_Timer_Tick",
                            "(suppressed " + _renderErrSuppressed + " similar errors)");
                    _renderErrSuppressed = 0;
                    _lastRenderErrTick = now;
                    Logger.Log("Editor.Refresh_Timer_Tick", ex.ToString());
                }
                else
                {
                    _renderErrSuppressed++;
                }
            }
            finally
            {
                // Если игра не успела закрыть сцену (исключение до Game.Render) —
                // закрываем сами, иначе следующий BeginScene упадёт с INVALIDCALL.
                if (sceneOpen && !gameRendered)
                {
                    try { MyDirect3D.device.EndScene(); } catch { }
                }
                Refresh_Timer.Enabled = true;
                if (time_color > 0.0) time_color -= (double)Refresh_Timer.Interval / 500.0;
                if (!loadingCity && time_color <= 0.0 && раскрашены_рельсы) { time_color = 0.0; ОбновитьРаскрашенныеСплайны(); }
            }
        }

        private void DrawWirePreview()
        {
            var line = строящиеся_провода;
            if (line == null || loadingCity) return;
            int count = line.провода.Length / 2;
            MeshObject.PreviewMode = true;
            try
            {
                if (line.стадия == Стадия_стоительства.Второй_конец)
                    for (int i = count; i < line.провода.Length; i++) line.провода[i].Render();
                for (int i = 0; i < count; i++)
                {
                    line.провода[i].color = 0x003CFF;
                    line.провода[i].Render();
                }
            }
            finally { MeshObject.PreviewMode = false; }
            MeshObject.RenderList();
            MeshObject.RenderListA();
        }

        private bool TryBuildWithEnter(bool repeat)
        {
            if (мир == null || ActiveControl is TextBoxBase || ActiveControl is UpDownBase ||
                ActiveControl is ComboBox combo && (combo.DroppedDown || combo.DropDownStyle != ComboBoxStyle.DropDownList))
                return false;

            if (modelKey && Troll_lines_Button.Pushed && строящиеся_провода != null &&
                !(строящиеся_провода is Строящиеся_трамвайные_провода))
            {
                // Never discard a fixed endpoint when changing wire type.
                if (!repeat && строящиеся_провода.стадия == Стадия_стоительства.Нет)
                {
                    Troll_lines_Flag_Button.Pushed = true;
                    toolBar_ButtonClick(toolBar, new ToolBarButtonClickEventArgs(Troll_lines_Flag_Button));
                }
                return true;
            }
            if (modelKey && строящаяся_дорога != null && !Rail_Build_Curve_Button.Pushed &&
                строительство_дороги == Стадия_стоительства.Нет)
            {
                if (!repeat)
                {
                    Rail_Build_Direct_Button.Pushed = false;
                    Rail_Build_Curve_Button.Pushed = lastSplineWasCurve = true;
                    UpdateToolBarIcons();
                }
                return true;
            }
            if (IsBuilding())
            {
                if (!repeat)
                    PlaceWithEnter();
                return true;
            }
            if (_pendingAction != null || !edit_panel.Enabled || ActiveControl is ButtonBase) return false;

            ToolBarButton tool = null;
            Button add = null;
            if (Rail_Button.Pushed)
                tool = (modelKey || lastSplineWasCurve || Rail_Build_Curve_Button.Pushed) ? Rail_Build_Curve_Button : Rail_Build_Direct_Button;
            else if (Troll_lines_Button.Pushed)
                tool = Troll_lines_Draw_Button;
            else if (Object_Button.Pushed && Objects_Box.SelectedIndex >= 0)
                add = Objects_Add_Button;
            else if (Stops_Button.Pushed && Stops_Model_Box.SelectedIndex >= 0)
                add = Stops_Add_Button;
            else if (Svetofor_Button.Pushed && Svetofor_Box.SelectedIndex >= 0)
                add = Svetofor_Model_Box.SelectedIndex >= 0 ? Svetofor_Svetofor_Add_Button : Svetofor_Signal_Add_Button;
            else if (Signals_Button.Pushed && Signals_Box.SelectedIndex >= 0)
                add = Signals_Model_Box.SelectedIndex >= 0 ? Signals_Element_AddSignal_Button : Signals_Element_AddContact_Button;

            if (tool != null && tool.Visible && tool.Enabled && toolBar.Enabled)
            {
                if (!repeat)
                {
                    if (tool == Troll_lines_Draw_Button) Troll_lines_Flag_Button.Pushed = modelKey || lastWireWasTram;
                    toolBar_ButtonClick(toolBar, new ToolBarButtonClickEventArgs(tool));
                }
                return true;
            }
            if (add == null || !add.Visible || !add.Enabled) return false;
            if (!repeat) add.PerformClick();
            return true;
        }

        private bool IsBuilding()
        {
            return строящаяся_дорога != null
                || строящиеся_провода != null
                || строящийся_объект != null
                || строящаяся_остановка != null
                || строящийся_светофор != null
                || строящийся_светофорный_сигнал != null
                || строящийся_сигнал_сигнальной_системы != null
                || строящийся_элемент_сигнальной_системы != null;
        }

        /// <summary>
        /// Проходит по всем остановкам и выставляет тип транспорта
        /// в соответствии с материалом сплайна, к которому остановка привязана:
        ///   Рельс → только трамвай
        ///   Road  → троллейбус + автобус
        /// Плюс пересчитывает картинки остановок (там отображаются маршруты,
        /// подходящие под новый typeOfTransport).
        /// </summary>
        private void RefreshStopTypesBySpline_Item_Click(object sender, EventArgs e)
        {
            if (мир == null || мир.остановки == null) return;

            int railCount = 0;
            int roadCount = 0;
            int changed = 0;

            foreach (Stop stop in мир.остановки)
            {
                if (stop == null || stop.road == null) continue;

                bool wasTram = stop.typeOfTransport[0];
                bool wasTrol = stop.typeOfTransport[1];
                bool wasBus = stop.typeOfTransport[2];

                if (stop.road is Рельс)
                {
                    stop.typeOfTransport[0] = true;
                    stop.typeOfTransport[1] = false;
                    stop.typeOfTransport[2] = false;
                    railCount++;
                }
                else
                {
                    stop.typeOfTransport[0] = false;
                    stop.typeOfTransport[1] = true;
                    stop.typeOfTransport[2] = true;
                    roadCount++;
                }

                if (wasTram != stop.typeOfTransport[0] ||
                    wasTrol != stop.typeOfTransport[1] ||
                    wasBus != stop.typeOfTransport[2])
                {
                    changed++;
                }
            }

            // Перерисовываем таблички остановок (без картинок не получится —
            // там отображается расписание маршрутов, подходящих под новый тип).
            bool oldNoLoad = Stop.неЗагружаемКартинки;
            Stop.неЗагружаемКартинки = false;
            try
            {
                foreach (Stop s in мир.остановки)
                {
                    if (s != null) s.ОбновитьКартинку();
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Editor.RefreshStopTypes", ex.ToString());
            }
            Stop.неЗагружаемКартинки = oldNoLoad;

            Check_All_Stops_Boxes();
            ОбновитьРаскрашенныеСплайны();
            modified = true;

            MessageBox.Show(this,
                string.Format(Localization.Ui("StopSummary", "Обработано остановок: {0}\nНа рельсах (трамвай): {1}\nНа дорогах (троллейбус и автобус): {2}\nИзменено: {3}", "Stops processed: {0}\nOn tracks (tram): {1}\nOn roads (trolleybus and bus): {2}\nChanged: {3}"), мир.остановки.Count, railCount, roadCount, changed),
                "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void RefreshPanelSize(object sender, EventArgs e)
        {
            if (Sizable_Panel == null || renderPanel == null || WindowState == FormWindowState.Minimized ||
                ClientSize.Width <= 0 || ClientSize.Height <= 0) return;


            int editWidth = (edit_panel != null && edit_panel.Visible) ? edit_panel.Width : 0;
            int naradWidth = (narad_panel != null && narad_panel.Visible) ? narad_panel.Width : 0;
            int top = toolBar.Height;
            int bottom = statusBar.Height;

            // Sizable_Panel — растягивается под доступное место.
            Sizable_Panel.Location = new Point(0, top);
            Sizable_Panel.Width = Math.Max(1, ClientSize.Width - editWidth - naradWidth);
            Sizable_Panel.Height = Math.Max(1, ClientSize.Height - top - bottom);

            // renderPanel — ФИКСИРОВАН, всегда в (0,0) внутри панели.
            // Не центрируем и не ресайзим: он может выходить за границы
            // Sizable_Panel — тогда он просто обрезается справа/снизу.
            // Так центр renderPanel (Window_Width/2, Window_Height/2) всегда
            // висит в одной и той же точке экрана, и вид не «съезжает»,
            // когда открывается/закрывается боковая панель.
            renderPanel.Location = new Point(0, 0);
            if (renderPanel.Width != 2560 || renderPanel.Height != 1440)
                renderPanel.Size = new Size(2560, 1440);

            // D3D-окно = размеру renderPanel и меняется только при первом вызове.
            // Масштаб (10 px/м) не зависит от размера окна редактора.
            if (MyDirect3D.Window_Width != renderPanel.Width ||
                MyDirect3D.Window_Height != renderPanel.Height)
            {
                MyDirect3D.Window_Width = renderPanel.Width;
                MyDirect3D.Window_Height = renderPanel.Height;
                MyDirect3D.viewport_x = null;

                if (игроки != null && MyDirect3D.device != null)
                {
                    try { MyDirect3D.ResetViewports(игроки.Length); }
                    catch { }
                }
            }
        }
    }
}
