using Engine;
using System;
using System.Windows.Forms;

namespace Trancity
{
    public partial class Editor
    {
        // Physical keys in Russian layout: З, Х, Щ, Ъ.
        [Flags]
        private enum LaneKey { None = 0, Forward = 1, Reverse = 2, Both = 4 }
        // heldLanes хранит зажатые клавиши направлений, numberedLanes — те,
        // для которых уже ввели число. При отпускании переключаем направление
        // только после одиночного нажатия, иначе сбросили бы только что сделанный выбор.
        private LaneKey heldLanes, numberedLanes;
        private Keys combinedDigit;
        private bool modelKey;
        private Keys selectionKey;

        private Button SelectionButton(Keys key)
        {
            if (key == Keys.Oem5 || key == Keys.Oem102)
            {
                if (Object_Button.Pushed) return changeObject;
                if (Rail_Button.Pushed) return Splines_ChangeModel_Button;
                return null;
            }
            if (key != Keys.V && key != Keys.Oem7) return null;
            bool show = key == Keys.V;
            if (Object_Button.Pushed) return show ? Objects_ShowLocation_Button : Objects_EditLocation_Button;
            if (Stops_Button.Pushed) return show ? Stops_ShowLocation_Button : Stops_EditLocation_Button;
            if (Svetofor_Button.Pushed) return show ? Svetofor_Element_ShowLocation_Button : Svetofor_Element_EditLocation_Button;
            if (Signals_Button.Pushed) return show ? Signals_Element_ShowLocation_Button : Signals_Element_EditLocation_Button;
            if (show && Rail_Button.Pushed) return Splines_ShowLocation_Button;
            return null;
        }

        private bool SelectionShortcut(Keys key, bool repeat)
        {
            // Consume the chord even without a selection: Enter must not start a new placement.
            bool enter = key == Keys.Enter && selectionKey != Keys.None;
            if (!enter && key != Keys.V && key != Keys.Oem7 && key != Keys.Oem5 && key != Keys.Oem102)
                return false;
            var button = SelectionButton(enter ? selectionKey : key);
            if (button == null) return enter;
            if (repeat) return true;
            if (!enter && key != Keys.V)
                selectionKey = key;
            else if (!IsBuilding() && _pendingAction == null && button.Enabled && button.Visible)
                button.PerformClick();
            return true;
        }
        private bool lastWireWasTram, lastSplineWasCurve;

        private void PlaceWithEnter()
        {
            // Only new placements repeat. Moving an existing element ends on the first click.
            Button again = null;
            if (_pendingAction is AddObjectAction) again = Objects_Add_Button;
            else if (_pendingAction is AddStopAction) again = Stops_Add_Button;
            else if (_pendingAction is AddSignalSystemContactAction) again = Signals_Element_AddContact_Button;
            else if (_pendingAction is AddSignalSystemLightAction) again = Signals_Element_AddSignal_Button;
            else if (_pendingAction is AddLightSystemSignalAction) again = Svetofor_Signal_Add_Button;
            else if (_pendingAction is AddLightSystemLightAction) again = Svetofor_Svetofor_Add_Button;

            // Enter проходит через тот же обработчик, что и щелчок по карте.
            // Сохраняем модель до вызова, так как подтверждение меняет выбор в панели.
            var previous = строящийся_объект;
            var models = again == null ? null : CreationModels();
            int selected = models == null ? -1 : models.SelectedIndex;
            process_mouse(new MouseEventArgs(MouseButtons.Left, 1, mouse_args.X, mouse_args.Y, 0), click: true);
            ContinuePlacement(again, previous, models, selected);
        }

        private void ContinuePlacement(Button again, Объект previous, ComboBox models, int selected)
        {
            if (again == null || IsBuilding() || _pendingAction != null || !again.Enabled || !again.Visible) return;
            if (selected >= 0 && selected < models.Items.Count) models.SelectedIndex = selected;
            again.PerformClick();
            if (previous != null && строящийся_объект != null)
            {
                строящийся_объект.angle0 = previous.angle0;
                строящийся_объект.height0 = previous.height0;
                строящийся_объект.position = previous.position;
            }
        }

        private void ResetBuildKeys()
        {
            heldLanes = numberedLanes = LaneKey.None;
            selectionKey = Keys.None;
            combinedDigit = Keys.None;
            modelKey = false;
        }

        private ComboBox CreationModels()
        {
            if (Rail_Button.Pushed) return Splines_Models_Box;
            if (Object_Button.Pushed) return Objects_Box;
            if (Stops_Button.Pushed) return Stops_Model_Box;
            if (Signals_Button.Pushed) return Signals_Model_Box;
            if (Svetofor_Button.Pushed) return Svetofor_Model_Box;
            return null;
        }

        private bool BuildKey(Keys key, bool down, bool repeat)
        {
            LaneKey lane = key == Keys.P ? LaneKey.Forward :
                key == Keys.OemOpenBrackets ? LaneKey.Reverse :
                key == Keys.O ? LaneKey.Both : LaneKey.None;
            if (!down)
            {
                if (key == selectionKey) selectionKey = Keys.None;
                if (key == Keys.OemCloseBrackets) modelKey = false;
                if (key == combinedDigit) combinedDigit = Keys.None;
                if ((heldLanes & lane) == 0) return false;
                bool tap = (numberedLanes & lane) == 0;
                heldLanes &= ~lane;
                numberedLanes &= ~lane;
                if (lane == LaneKey.Both) combinedDigit = Keys.None;
                if (tap && Rail_Button.Pushed && строящаяся_дорога != null)
                {
                    bool both = !(Rail_Build_попутки_Button.Pushed && Rail_Build_встречки_Button.Pushed);
                    if (lane != LaneKey.Reverse)
                        Rail_Build_попутки_Button.Pushed = lane == LaneKey.Both ? both : !Rail_Build_попутки_Button.Pushed;
                    if (lane != LaneKey.Forward)
                        Rail_Build_встречки_Button.Pushed = lane == LaneKey.Both ? both : !Rail_Build_встречки_Button.Pushed;
                    UpdateToolBarIcons();
                }
                return true;
            }

            if (ActiveControl is TextBoxBase || ActiveControl is UpDownBase ||
                ActiveControl is ComboBox combo && (combo.DroppedDown || combo.DropDownStyle != ComboBoxStyle.DropDownList))
                return false;
            if (SelectionShortcut(key, repeat)) return true;
            if (key == Keys.OemCloseBrackets && (Troll_lines_Button.Pushed || CreationModels() != null))
            {
                modelKey = true;
                return true;
            }
            if (!Rail_Button.Pushed) return false;
            if (строящаяся_дорога == null)
            {
                if (lane == LaneKey.None || repeat || !splines_aviable || !toolBar.Enabled ||
                    !edit_panel.Enabled || _pendingAction != null || IsBuilding()) return false;
                var tool = modelKey || lastSplineWasCurve ? Rail_Build_Curve_Button : Rail_Build_Direct_Button;
                if (!tool.Visible || !tool.Enabled) return false;
                toolBar_ButtonClick(toolBar, new ToolBarButtonClickEventArgs(tool));
                if (строящаяся_дорога == null) return false;
            }
            if (lane != LaneKey.None)
            {
                if (!repeat) heldLanes |= lane;
                return true;
            }

            int n = key >= Keys.D1 && key <= Keys.D6 ? key - Keys.D0 :
                key >= Keys.NumPad1 && key <= Keys.NumPad6 ? key - Keys.NumPad0 : 0;
            if (n == 0 || heldLanes == LaneKey.None) return false;
            // Щ задаёт общую нумерацию: 1–3 по ходу движения, 4–6 навстречу.
            // Совместное удержание З и Х задаёт одно количество сразу для обоих направлений.
            bool shared = (heldLanes & LaneKey.Both) != 0;
            if (repeat || (shared && combinedDigit != Keys.None)) return true;
            if (!shared && n > 3) return false;
            if (shared) combinedDigit = key;
            numberedLanes |= heldLanes;
            if (shared ? n <= 3 : (heldLanes & LaneKey.Forward) != 0)
                SetLaneCount(true, n);
            if (shared ? n > 3 : (heldLanes & LaneKey.Reverse) != 0)
                SetLaneCount(false, shared ? n - 3 : n);
            UpdateToolBarIcons();
            return true;
        }

        private void SetLaneCount(bool forward, int count)
        {
            (forward ? Rail_Build_попутки_Button : Rail_Build_встречки_Button).Pushed = true;
            (forward ? Rail_Build_попутки1_Button : Rail_Build_встречки1_Button).Pushed = count == 1;
            (forward ? Rail_Build_попутки2_Button : Rail_Build_встречки2_Button).Pushed = count == 2;
            (forward ? Rail_Build_попутки3_Button : Rail_Build_встречки3_Button).Pushed = count == 3;
        }

        private void CycleCreationModel(int notches)
        {
            var box = CreationModels();
            if (box == null || box.Items.Count < 2 || box.DroppedDown) return;
            int count = box.Items.Count;
            if (!IsBuilding())
            {
                if (box.Enabled)
                    box.SelectedIndex = ((box.SelectedIndex - notches) % count + count) % count;
                return;
            }
            if (строящийся_объект != null && _pendingAction is AddObjectAction)
            {
                // Keep the instance referenced by the pending action and its transform.
                var item = строящийся_объект;
                int nextIndex = ((box.SelectedIndex - notches) % count + count) % count;
                if (nextIndex == box.SelectedIndex) return;
                var next = new Объект(box.GetItemText(box.Items[nextIndex]), item.x0, item.y0, item.angle0, item.height0);
                try
                {
                    next.CreateMesh();
                    item.SwapModel(next);
                    box.SelectedIndex = nextIndex;
                }
                catch (Exception ex) { Logger.Log("Editor.ObjectPreview", ex.ToString()); }
                return;
            }
            // A live spline cannot change class between its two endpoints.
            if (строящаяся_дорога == null || SplineLoader.splines == null) return;
            int index = box.SelectedIndex;
            for (int i = 0; i < count; i++)
            {
                index = (index - Math.Sign(notches) + count) % count;
                if (index == box.SelectedIndex) return;
                var model = SplineLoader.splines[index];
                if ((model.type == 1) == (строящаяся_дорога is Рельс)) continue;
                box.SelectedIndex = index;
                строящаяся_дорога.name = model.name;
                строящаяся_дорога.model = null;
                строящаяся_дорога.CreateMesh();
                return;
            }
        }
    }
}
