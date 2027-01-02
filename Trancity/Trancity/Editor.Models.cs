using Common;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Trancity
{
    public partial class Editor
    {
        private Button changeStop, changeLight, changeSignal, changeObject;
        private ToolTip stopTip;
        private int hoverStop = -1;
        private CheckBox colorObjects;
        private Объект highlightedObject;
        private void UpdateObjectHighlight()
        {
            if (highlightedObject != null) highlightedObject.EditorSelected = false;
            int index = Objects_Instance_Box.SelectedIndex;
            highlightedObject = !loadingCity && colorObjects.Checked && Object_Button.Pushed &&
                index >= 0 && index < мир.объекты.Count ? мир.объекты[index] : null;
            if (highlightedObject != null) highlightedObject.EditorSelected = true;
        }

        private void InitializeModelControls()
        {
            colorObjects = new CheckBox {
                Location = new Point(11, 300), Size = new Size(138, 44),
                Text = Localization.Ui("ColorObjects", "Выделять объекты с цветом", "Highlight objects in color")
            };
            object_panel.Controls.Add(colorObjects);
            changeObject = AddModelButton(object_panel, 164);
            changeStop = AddModelButton(stops_panel, 458);
            changeSignal = AddModelButton(signals_panel, 528);
            changeLight = AddModelButton(svetofor_panel, 680);
            stopTip = new ToolTip(components) { ShowAlways = true, Active = !KeyBindings.DisableTooltips };
            foreach (ComboBox combo in new[] { Stops_Box, Park_Box, Objects_Instance_Box, Objects_Box, Splines_Instance_Box, Splines_Models_Box,
                Stops_Model_Box, Signals_Model_Box, Svetofor_Model_Box, RollingStockBox, Narad_Park_Box, Signals_Element_Box, Svetofor_Element_Box })
                combo.DropDown += ResizeEditorList;
            var timer = new Timer(components) { Interval = 90 };
            timer.Tick += ShowStopTip;
            wheelLists = new[] { Stops_Box, Objects_Instance_Box, Objects_Box, Splines_Instance_Box, Splines_Models_Box };
            foreach (ComboBox field in wheelLists)
                field.DropDown += OnEditorListOpening;
            Stops_Box.DropDown += delegate { if (stopTip.Active) timer.Start(); };
            Stops_Box.DropDownClosed += delegate {
                timer.Stop();
                hoverStop = -1;
                stopTip.Hide(Stops_Box);
            };
        }

        private static void ResizeEditorList(object sender, EventArgs args)
        {
            ComboBox combo = (ComboBox)sender;
            int width = combo.Width;
            int limit = Math.Min(640, Screen.FromControl(combo).WorkingArea.Width);
            foreach (object item in combo.Items)
            {
                width = Math.Max(width, TextRenderer.MeasureText(combo.GetItemText(item), combo.Font).Width + SystemInformation.VerticalScrollBarWidth + 10);
                if (width >= limit) break;
            }
            combo.DropDownWidth = Math.Min(width, limit);
        }

        private Button AddModelButton(Panel panel, int top)
        {
            var button = new Button { Left = 11, Top = top, Width = 136, Height = 23, Enabled = false };
            button.Click += ChangeSelectedModel;
            panel.Controls.Add(button);
            return button;
        }

        private void LocalizeModelControls()
        {
            Route_TransportType_Box.SelectedIndexChanged -= RouteTransportTypeBoxSelectedIndexChanged;
            try
            {
                Route_TransportType_Box.Items[0] = Localization.Ui("TypeTram", "Трамвай", "Tram");
                Route_TransportType_Box.Items[1] = Localization.Ui("TypeTrolley", "Троллейбус", "Trolleybus");
                Route_TransportType_Box.Items[2] = Localization.Ui("TypeBus", "Автобус", "Bus");
            }
            finally { Route_TransportType_Box.SelectedIndexChanged += RouteTransportTypeBoxSelectedIndexChanged; }
            changeObject.Text = Localization.Ui("ChangeObject", "Изменить объект", "Change object");
            changeStop.Text = changeSignal.Text = changeLight.Text = Localization.Ui("ChangeModel", "Сменить модель", "Change model");
            openFileDialog.Filter = CityPackage.EditorFilter;
            openFileDialog.Title = Localization.Ui("OpenDialog", "Открыть город", "Open city");
            saveFileDialog.Title = Localization.Ui("SaveCity", "Сохранить город", "Save city");
        }

        // Раскрытый список ComboBox — отдельное окно. Читаем строку под
        // курсором, не меняя SelectedIndex при наведении.
        [StructLayout(LayoutKind.Sequential)]
        private struct ComboInfo
        {
            public int size;
            public Rectangle item, button;
            public int state;
            public IntPtr combo, edit, list;
        }

        [DllImport("user32.dll", EntryPoint = "GetComboBoxInfo")]
        private static extern bool ReadComboInfo(IntPtr handle, ref ComboInfo info);
        [DllImport("user32.dll", EntryPoint = "ScreenToClient")]
        private static extern bool ToListPoint(IntPtr handle, ref Point point);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr ListMessage(IntPtr handle, int message, IntPtr w, IntPtr l);

        [DllImport("user32.dll", EntryPoint = "GetWindowRect")]
        private static extern bool ListBounds(IntPtr handle, out Rectangle bounds);
        [DllImport("user32.dll", EntryPoint = "SetWindowPos")]
        private static extern bool MoveEditorList(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);

        private ComboBox[] wheelLists;
        private ComboBox wheelTarget;
        private int wheelDelta;

        private void OnEditorListOpening(object sender, EventArgs args)
        {
            ComboBox combo = (ComboBox)sender;
            wheelDelta = 0;
            // Windows размещает окно списка после события DropDown.
            combo.BeginInvoke(new MethodInvoker(delegate { PositionEditorList(combo); }));
        }

        private IntPtr ListWindow(ComboBox combo, out Rectangle bounds)
        {
            bounds = Rectangle.Empty;
            var info = new ComboInfo { size = Marshal.SizeOf(typeof(ComboInfo)) };
            Rectangle rect;
            if (combo.IsDisposed || !combo.DroppedDown || !ReadComboInfo(combo.Handle, ref info)
                || !ListBounds(info.list, out rect)) return IntPtr.Zero;
            // Win32 RECT хранит правую и нижнюю координаты вместо размеров.
            bounds = Rectangle.FromLTRB(rect.X, rect.Y, rect.Width, rect.Height);
            return info.list;
        }

        private void PositionEditorList(ComboBox combo)
        {
            Rectangle bounds;
            IntPtr list = ListWindow(combo, out bounds);
            if (list == IntPtr.Zero) return;
            Rectangle area = Screen.FromControl(combo).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(bounds.Left, area.Right - bounds.Width));
            if (x != bounds.Left)
                MoveEditorList(list, IntPtr.Zero, x, bounds.Top, 0, 0, 0x15); // NOSIZE | NOZORDER | NOACTIVATE
        }

        private bool ScrollEditorList(Point cursor, int delta)
        {
            if (wheelLists == null) return false;
            // Раскрытый список может перекрывать поле другой модели.
            foreach (ComboBox field in wheelLists)
                if (field.Visible && field.DroppedDown)
                    return ScrollList(field, cursor, delta);
            foreach (ComboBox field in wheelLists)
                if (ScrollList(field, cursor, delta)) return true;
            return false;
        }

        private bool ScrollList(ComboBox combo, Point cursor, int delta)
        {
            if (!combo.Visible || !combo.Enabled) return false;
            Rectangle bounds;
            IntPtr list = ListWindow(combo, out bounds);
            if (!bounds.Contains(cursor) && !combo.RectangleToScreen(combo.ClientRectangle).Contains(cursor))
                return false;
            if (wheelTarget != combo) { wheelTarget = combo; wheelDelta = 0; }
            wheelDelta += delta;
            int steps = wheelDelta / 120;
            wheelDelta %= 120;
            if (steps == 0 || combo.Items.Count == 0) return true;
            if (list == IntPtr.Zero)
            {
                combo.SelectedIndex = Math.Max(0, Math.Min(combo.Items.Count - 1, combo.SelectedIndex - steps));
                return true;
            }
            int top = ListMessage(list, 0x18e, IntPtr.Zero, IntPtr.Zero).ToInt32(); // LB_GETTOPINDEX
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines < 0) lines = Math.Max(1, bounds.Height / combo.ItemHeight - 1);
            int next = Math.Max(0, Math.Min(combo.Items.Count - 1, top - steps * lines));
            ListMessage(list, 0x197, new IntPtr(next), IntPtr.Zero); // LB_SETTOPINDEX
            if (combo == Stops_Box && stopTip.Active) ShowStopTipAt(cursor);
            return true;
        }

        private void ShowStopTip(object sender, EventArgs args)
        {
            ShowStopTipAt(Cursor.Position);
        }

        private void ShowStopTipAt(Point cursor)
        {
            var info = new ComboInfo { size = Marshal.SizeOf(typeof(ComboInfo)) };

            Point p = cursor;
            if (!Stops_Box.DroppedDown || !ReadComboInfo(Stops_Box.Handle, ref info) || !ToListPoint(info.list, ref p)) return;
            int row = ListMessage(info.list, 0x1a9, IntPtr.Zero, new IntPtr((p.Y << 16) | (p.X & 65535))).ToInt32();
            if ((row >> 16) != 0 || row < 0 || row >= Stops_Box.Items.Count) row = -1;
            if (row == hoverStop) return;
            hoverStop = row;
            stopTip.Hide(Stops_Box);
            if (row < 0) return;
            string text = Stops_Box.Items[row].ToString();
            int width = TextRenderer.MeasureText(text, Stops_Box.Font).Width + 32;
            var screen = Screen.FromPoint(cursor).WorkingArea;
            Rectangle popup;
            if (ListWindow(Stops_Box, out popup) == IntPtr.Zero) return;
            int left = popup.Left - width - 4;
            if (left < screen.Left && popup.Right + width + 4 <= screen.Right) left = popup.Right + 4;
            stopTip.Show(text, Stops_Box, Stops_Box.PointToClient(new Point(Math.Max(screen.Left, left), cursor.Y)), 15000);
        }

        private static void SelectModel(ComboBox box, ObjectModel model)
        {
            if (model != null && box.Items.Contains(model.name)) box.SelectedItem = model.name;
        }

        private sealed class ModelChange : EditorAction
        {
            private readonly MethodInvoker swap;
            internal ModelChange(MethodInvoker swap) { this.swap = swap; }
            public override void Do() { swap(); _parent.modified = true; }
            public override void Undo() { Do(); }
        }

        private void ApplyModel(MeshObject prepared, MethodInvoker swap)
        {
            if (!prepared.HasEditorMesh) throw new InvalidOperationException(Localization.Ui("MissingMesh", "Модель не загружена.", "Could not load the model."));
            DoRegisterAction(new ModelChange(swap));
        }

        private void ChangeSelectedModel(object sender, EventArgs args)
        {
            try
            {
                if (sender == changeObject && Objects_Instance_Box.SelectedIndex >= 0)
                {
                    var item = мир.объекты[Objects_Instance_Box.SelectedIndex];
                    string name = Objects_Box.Text;
                    if (name == item.filename || name.Length == 0) return;
                    var next = new Объект(name, item.x0, item.y0, item.angle0, item.height0);
                    next.CreateMesh();
                    ApplyModel(next, delegate {
                        objectGrid = null;
                        item.SwapModel(next);
                        int i = мир.объекты.IndexOf(item);
                        Objects_Instance_Box.SelectedIndex = -1;
                        Objects_Instance_Box.Items[i] = ObjectCaption(i);
                        Objects_Instance_Box.SelectedIndex = i;
                        SelectModel(Objects_Box, item.model);
                    });
                }
                else if (sender == changeStop && Stops_Box.SelectedIndex >= 0)
                {
                    var item = мир.остановки[Stops_Box.SelectedIndex];
                    string name = Stops_Model_Box.Text;
                    if (item.name == name || name.Length == 0) return;
                    var next = item.PrepareModel(name);
                    ApplyModel(next, delegate {
                        item.SwapModel(next);
                        int i = мир.остановки.IndexOf(item);
                        Stops_Box.SelectedIndex = -1;
                        Stops_Box.Items[i] = StopCaption(item);
                        Stops_Box.SelectedIndex = i;
                    });
                }
                else if (sender == changeSignal && Signals_Element_Box.SelectedIndex >= 0)
                {
                    var system = выбранная_сигнальная_система;
                    int i = Signals_Element_Box.SelectedIndex;
                    if (i >= system.vsignals.Count) return;
                    var item = system.vsignals[i];
                    string name = Signals_Model_Box.Text;
                    if (name == item.name || name.Length == 0) return;
                    var next = new Visual_Signal(system, name);
                    next.CreateMesh();
                    ApplyModel(next, delegate {
                        item.SwapModel(next);
                        Signals_Box.SelectedIndex = Array.IndexOf(мир.сигнальныеСистемы, system);
                        UpdateSignalsControls(system);
                        Signals_Element_Box.SelectedIndex = system.vsignals.IndexOf(item);
                    });
                }
                else if (sender == changeLight && Svetofor_Element_Box.SelectedIndex >= 0)
                {
                    var system = выбранная_светофорная_система;
                    int i = Svetofor_Element_Box.SelectedIndex;
                    if (i >= system.светофоры.Count) return;
                    var item = system.светофоры[i];
                    string name = Svetofor_Model_Box.Text;
                    if (name == item.name || name.Length == 0) return;
                    var next = new Светофор(name);
                    if (item.зелёная_стрелка <= next.tex_count) next.зелёная_стрелка = item.зелёная_стрелка;
                    if (item.жёлтая_стрелка <= next.tex_count) next.жёлтая_стрелка = item.жёлтая_стрелка;
                    if (item.красная_стрелка <= next.tex_count) next.красная_стрелка = item.красная_стрелка;
                    next.CreateMesh();
                    ApplyModel(next, delegate {
                        item.SwapModel(next);
                        Svetofor_Box.SelectedIndex = Array.IndexOf(мир.светофорныеСистемы, system);
                        UpdateSvetoforControls(system);
                        Svetofor_Element_Box.SelectedIndex = system.светофоры.IndexOf(item);
                    });
                }
            }
            catch (Exception ex)
            {
                Engine.Logger.Log("Editor.Model", ex.ToString());
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
