using Common;
using Engine;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace Trancity
{
	public partial class Editor
	{
        private int _lastSplineCheckTick;

        [DllImport("user32.dll")]
        private static extern int SendMessage(IntPtr hWnd, int wMsg, IntPtr wParam, IntPtr lParam);
        private const int WM_SETREDRAW = 0x000B;

        /// <summary>
        /// Проверяет, совместим ли сплайн с уже заданным типом парка.
        /// Показывает MessageBox и возвращает false при несовместимости.
        /// </summary>
        private bool CheckParkSplineCompatibility(Парк park, Road road)
        {
            if (park == null || road == null) return true;

            int parkType = GetParkTransportType(park);
            if (parkType == -1) return true;   // пустой парк — тип определит этот сплайн

            bool roadIsRail = road is Рельс;
            bool parkIsTram = (parkType == 0);

            if (parkIsTram && !roadIsRail)
            {
                MessageBox.Show(this,
                    "Вы пытаетесь создать парк для трамвая на дорогах.",
                    "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return false;
            }
            if (!parkIsTram && roadIsRail)
            {
                MessageBox.Show(this,
                    "Вы пытаетесь создать парк для автомобильного транспорта на рельсах.",
                    "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return false;
            }
            return true;
        }

        public DoublePoint cursor_pos
        {
            get
            {
                if (игрок == null || игрок.cameraPosition == null) return new DoublePoint(0.0, 0.0);
                if (renderPanel == null || MyDirect3D.масштаб <= 0.0) return new DoublePoint(0.0, 0.0);

                Point topLeft = renderPanel.PointToScreen(Point.Empty);
                int cx = topLeft.X + renderPanel.Width / 2;
                int cy = topLeft.Y + renderPanel.Height / 2;

                double dx = (Control.MousePosition.X - cx) / MyDirect3D.масштаб;
                double dy = (Control.MousePosition.Y - cy) / MyDirect3D.масштаб;
                return new DoublePoint(игрок.cameraPosition.x + dx, игрок.cameraPosition.z - dy);
            }
        }

        private void panel_MouseDown(object sender, MouseEventArgs e)
        {
            if (игрок == null || игрок.cameraPosition == null) return;
            if (мир == null || мир.ВсеДороги == null) return;

            mouse_args = e;

            if (e.Button == MouseButtons.Right)
            {
                _rmbDownPos = new Point(e.X, e.Y);
                _rmbDownTime = Environment.TickCount;
                _rmbIsDrag = false;
                dragging = false;
                drag_point = new Point(e.X, e.Y);
                return;   // НЕ вызываем process_mouse — решение примем на MouseUp
            }

            process_mouse(e, click: true);
        }

        private void panel_MouseLeave(object sender, EventArgs e)
        {
            if (Cursor_x_Status == null || Cursor_y_Status == null) return;
            Cursor_x_Status.Text = "";
            Cursor_y_Status.Text = "";
        }

        private void panel_MouseMove(object sender, MouseEventArgs e)
        {
            if (игрок == null || игрок.cameraPosition == null) return;
            if (мир == null || мир.ВсеДороги == null) return;
            if (Cursor_x_Status == null || Cursor_y_Status == null) return;

            mouse_args = e;

            // --- Правая кнопка: клик vs перетаскивание ---
            bool rmbHeld = (Control.MouseButtons & MouseButtons.Right) != 0;
            if (rmbHeld)
            {
                if (!_rmbIsDrag)
                {
                    int dx = e.X - _rmbDownPos.X;
                    int dy = e.Y - _rmbDownPos.Y;
                    if (dx * dx + dy * dy > 16)
                        _rmbIsDrag = true;
                }
                if (_rmbIsDrag)
                {
                    dragging = true;
                    DoublePoint dp = new DoublePoint(-e.X + drag_point.X, e.Y - drag_point.Y);
                    dp /= MyDirect3D.масштаб;
                    игрок.cameraPosition.XZPoint += dp;
                    drag_point = new Point(e.X, e.Y);
                }
            }
            else
            {
                dragging = false;
            }

            // --- Throttle обработки: не чаще ~60 раз в секунду, только при строительстве ---
            bool building =
                строящаяся_дорога != null
                || строящиеся_провода != null
                || строящийся_объект != null
                || строящаяся_остановка != null
                || строящийся_светофор != null
                || строящийся_светофорный_сигнал != null
                || строящийся_сигнал_сигнальной_системы != null
                || строящийся_элемент_сигнальной_системы != null;

            int nowTick = Environment.TickCount;
            if (!building || nowTick - _lastProcessMouseTick >= 15)
            {
                _lastProcessMouseTick = nowTick;
                process_mouse(e, click: false);
            }

            //Cursor_x_Status.Text = "x: " + (cursor_pos.x / 1000.0).ToString("0.000") + " км";
           // Cursor_y_Status.Text = "y: " + (cursor_pos.y / 1000.0).ToString("0.000") + " км";
        }

        private void panel_MouseUp(object sender, MouseEventArgs e)
        {
            if (игрок == null) return;
            mouse_args = e;

            if (e.Button == MouseButtons.Right)
            {
                bool wasDrag = _rmbIsDrag;
                dragging = false;
                _rmbIsDrag = false;

                if (!wasDrag)
                {
                    // Одиночный ПКМ без движения — отмена.
                    CancelActiveAction();
                }
            }
        }

        private void panel_MouseWheel(object sender, MouseEventArgs e)
        {
            bool ctrlHeld = (Control.ModifierKeys & Keys.Control) != 0;
            bool shiftHeld = (Control.ModifierKeys & Keys.Shift) != 0;
            if (игрок == null || игрок.cameraPosition == null) return;
            if (мир == null) return;

            double angStep = (e.Delta > 0 ? 1.0 : -1.0) * Math.PI / 36.0;
            double offStep = (e.Delta > 0 ? 0.2 : -0.2);
            double hStep = (e.Delta > 0 ? 0.2 : -0.2);   // высота, шаг 0.2

            // ---- 1. Строящийся сплайн ----
            if (строящаяся_дорога != null)
            {
                // ★ Ctrl + Shift + колесо = изменить ширину (только для дорог, не рельсов).
                //   Меняем сразу оба конца — ширина полотна задаётся парой ширина[0]/[1],
                //   и в режиме «Нет» (стартовое превью) она должна быть одинаковой.
                if (ctrlHeld && shiftHeld && !(строящаяся_дорога is Рельс))
                {
                    double wStep = (e.Delta > 0 ? 0.5 : -0.5);

                    if (строительство_дороги == Стадия_стоительства.Нет
                        || строительство_дороги == Стадия_стоительства.Первый_конец)
                    {
                        строящаяся_дорога.ширина[0] += wStep;
                        if (строящаяся_дорога.ширина[0] < 0.5) строящаяся_дорога.ширина[0] = 0.5;
                    }
                    if (строительство_дороги == Стадия_стоительства.Нет
                        || строительство_дороги == Стадия_стоительства.Второй_конец)
                    {
                        строящаяся_дорога.ширина[1] += wStep;
                        if (строящаяся_дорога.ширина[1] < 0.5) строящаяся_дорога.ширина[1] = 0.5;
                    }
                    строящаяся_дорога.InvalidateMatrixCache();
                }
                else if (ctrlHeld)
                {
                    // Ctrl + колесо = поднять/опустить конец(ы) сплайна.
                    if (строительство_дороги == Стадия_стоительства.Первый_конец || строительство_дороги == Стадия_стоительства.Нет)
                    {
                        строящаяся_дорога.высота[0] += hStep;
                        if (строящаяся_дорога.высота[0] < 0.0) строящаяся_дорога.высота[0] = 0.0;
                    }
                    if (строительство_дороги == Стадия_стоительства.Второй_конец || строительство_дороги == Стадия_стоительства.Нет)
                    {
                        строящаяся_дорога.высота[1] += hStep;
                        if (строящаяся_дорога.высота[1] < 0.0) строящаяся_дорога.высота[1] = 0.0;
                    }
                    строящаяся_дорога.InvalidateMatrixCache();
                }
                else
                {
                    строящаяся_дорога.направления[0] = WrapAngle(строящаяся_дорога.направления[0] + angStep);
                    if (строящаяся_дорога.кривая)
                        строящаяся_дорога.направления[1] = WrapAngle(строящаяся_дорога.направления[1] + angStep);
                }
                process_mouse(mouse_args, click: false);
                return;
            }

            // ---- 2. Провода (троллейбус/трамвай) ----
            if (строящиеся_провода != null)
            {
                if (ctrlHeld)
                {
                    if (строящиеся_провода.стадия == Стадия_стоительства.Первый_конец || строящиеся_провода.стадия == Стадия_стоительства.Нет)
                    {
                        строящиеся_провода.высота[0] += hStep;
                        if (строящиеся_провода.высота[0] < 0.0) строящиеся_провода.высота[0] = 0.0;
                    }
                    if (строящиеся_провода.стадия == Стадия_стоительства.Второй_конец || строящиеся_провода.стадия == Стадия_стоительства.Нет)
                    {
                        строящиеся_провода.высота[1] += hStep;
                        if (строящиеся_провода.высота[1] < 0.0) строящиеся_провода.высота[1] = 0.0;
                    }
                    строящиеся_провода.Обновить();
                }
                else
                {
                    строящиеся_провода.направление = WrapAngle(строящиеся_провода.направление + angStep);
                    строящиеся_провода.направления[0] = WrapAngle(строящиеся_провода.направления[0] + angStep);
                    строящиеся_провода.направления[1] = WrapAngle(строящиеся_провода.направления[1] + angStep);
                    строящиеся_провода.Обновить();
                }
                process_mouse(mouse_args, click: false);
                return;
            }

            // ---- 3. Объект ----
            if (строящийся_объект != null)
            {
                if (ctrlHeld)
                {
                    строящийся_объект.height0 += hStep;
                    if (строящийся_объект.height0 < 0.0) строящийся_объект.height0 = 0.0;
                }
                else
                {
                    строящийся_объект.angle0 = WrapAngle(строящийся_объект.angle0 + angStep);
                }
                UpdateStatusBar();
                return;
            }

            // ---- 4. Светофор ----
            if (строящийся_светофор != null)
            {
                if (ctrlHeld)
                {
                    строящийся_светофор.положение.высота += hStep;
                    if (строящийся_светофор.положение.высота < 0.0) строящийся_светофор.положение.высота = 0.0;
                }
                else
                {
                    строящийся_светофор.положение.отклонение =
                        Math.Round(строящийся_светофор.положение.отклонение + offStep, 1);
                }
                process_mouse(mouse_args, click: false);
                return;
            }

            // ---- 5. Сигнал сигнальной системы (Visual_Signal) ----
            if (строящийся_сигнал_сигнальной_системы != null)
            {
                if (ctrl)
                {
                    строящийся_сигнал_сигнальной_системы.положение.высота += hStep;
                    if (строящийся_сигнал_сигнальной_системы.положение.высота < 0.0)
                        строящийся_сигнал_сигнальной_системы.положение.высота = 0.0;
                }
                else
                {
                    строящийся_сигнал_сигнальной_системы.положение.отклонение =
                        Math.Round(строящийся_сигнал_сигнальной_системы.положение.отклонение + offStep, 1);
                }
                process_mouse(mouse_args, click: false);
                return;
            }

            // ---- 6. Масштаб (когда ничего не строим) ----
            if (e.Delta > 0 && MyDirect3D.масштаб < 50.0) MyDirect3D.масштаб += 1.0;
            if (e.Delta < 0 && MyDirect3D.масштаб > 1.0) MyDirect3D.масштаб -= 1.0;

            // Автопереключение карты: при отдалении до порога включаем режим карты,
            // при приближении — обратно. Порог 2.0 — чуть выше минимума 1.0, чтобы
            // «карта» успевала включиться до крайнего отдаления.
            const double mapThreshold = 2.0;
            bool wantMap = MyDirect3D.масштаб <= mapThreshold;

            if (wantMap != MyDirect3D.карта)
            {
                MyDirect3D.карта = wantMap;

                // Переключение стиля рендера дорог: сбрасываем кэши матриц у рельсов,
                // как это делается в Ctrl+W.
                foreach (Road дорога in мир.ВсеДороги)
                {
                    if (дорога is Рельс)
                        ((Рельс)дорога).InvalidateMatrixCache();
                }
            }

        }

        // значения поворота колёсиком
        private static double WrapAngle(double a)
        {
            while (a > Math.PI) a -= Math.PI * 2.0;
            while (a < -Math.PI) a += Math.PI * 2.0;
            return a;
        }

        internal void HandleMouseWheel(int delta)
        {
            // Превращаем «сырое» значение WM_MOUSEWHEEL в обычные MouseEventArgs.
            var args = new MouseEventArgs(MouseButtons.None, 0, 0, 0, delta);
            panel_MouseWheel(this, args);
        }

        private bool CancelActiveAction()
        {
            bool had = false;

            if (_pendingAction != null)
            {
                try { ClearPendingAction(); } catch { _pendingAction = null; }
                had = true;
            }

            if (строящаяся_дорога != null) { строящаяся_дорога = null; had = true; }
            if (строящиеся_провода != null) { строящиеся_провода = null; had = true; }
            if (строящаяся_остановка != null) { строящаяся_остановка = null; had = true; }
            if (строящийся_объект != null) { строящийся_объект = null; had = true; }
            if (строящийся_светофор != null) { строящийся_светофор = null; had = true; }
            if (строящийся_светофорный_сигнал != null) { строящийся_светофорный_сигнал = null; had = true; }
            if (строящийся_сигнал_сигнальной_системы != null) { строящийся_сигнал_сигнальной_системы = null; had = true; }
            if (строящийся_элемент_сигнальной_системы != null) { строящийся_элемент_сигнальной_системы = null; had = true; }

            if (Objects_Instance_Box.SelectedIndex >= 0) { Objects_Instance_Box.SelectedIndex = -1; had = true; }
            if (Splines_Instance_Box.SelectedIndex >= 0) { Splines_Instance_Box.SelectedIndex = -1; had = true; }

            if (had)
            {
                EnableControls(true);
                edit_panel.Enabled = true;
                UpdateStatusBar();
                _curveAnchorSet = false;
                _lastWireValid = false;
            }
            return had;
        }

        internal sealed class EditorMouseWheelFilter : IMessageFilter
        {
            private const int WM_MOUSEWHEEL = 0x020A;
            private readonly Editor _editor;

            public EditorMouseWheelFilter(Editor editor) { _editor = editor; }

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != WM_MOUSEWHEEL) return false;
                if (_editor == null || _editor.renderPanel == null) return false;
                if (!_editor.renderPanel.Visible) return false;

                var screenPt = Cursor.Position;
                var panelRect = _editor.renderPanel.RectangleToScreen(
                                    _editor.renderPanel.ClientRectangle);
                if (!panelRect.Contains(screenPt)) return false;

                int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                _editor.HandleMouseWheel(delta);
                return true;
            }
        }

        private void process_mouse(MouseEventArgs e, bool click)
		{
            if (!_editorReady) return;
            if (игрок == null || игрок.cameraPosition == null) return;
            if (мир == null) return;
            if (MyDirect3D.device == null) return;

            // Найти_ближайшее_положение проходит по ВСЕМ дорогам мира — это дорого.
            // Считаем его только тогда, когда результат реально будет использован:
            //   - при клике (установка объекта, парка, маршрута, выбор по клику),
            //   - при построении остановок / светофоров / сигналов (следят за курсором),
            //   - в режиме выбора существующего сплайна.
            // При построении сплайна/проводов/объекта положение не нужно.
            bool needPosition =
                click
                || строящаяся_остановка != null
                || строящийся_светофор != null
                || строящийся_светофорный_сигнал != null
                || строящийся_сигнал_сигнальной_системы != null
                || строящийся_элемент_сигнальной_системы != null
                || (строящаяся_дорога == null
                    && строящиеся_провода == null
                    && строящийся_объект == null);

            Положение положение = needPosition
                ? мир.Найти_ближайшее_положение(cursor_pos)
                : default(Положение);

            if (строящаяся_дорога == null)
            {
                if (Rail_Button.Pushed && click && e.Button == MouseButtons.Left)
                {
                    if (Spline_Select_mode_Box.Checked)
                    {
                        // ---- РЕЖИМ УДАЛЕНИЯ ----
                        Road target = положение.Дорога;

                        // Fallback: обычный поиск не нашёл — ищем ближайший сплайн
                        // в радиусе 5 м по концам или по bounding_sphere.
                        if (target == null)
                        {
                            DoublePoint cp = cursor_pos;
                            double bestDist = 5.0;
                            Road bestRoad = null;
                            Road[] array = мир.ВсеДороги;
                            for (int i = 0; i < array.Length; i++)
                            {
                                Road r = array[i];
                                if (r == null) continue;

                                double d0 = (r.концы[0] - cp).Modulus;
                                double d1 = (r.концы[1] - cp).Modulus;
                                double d = Math.Min(d0, d1);

                                if (r.bounding_sphere != null)
                                {
                                    double dSph = (r.bounding_sphere.position.XZPoint - cp).Modulus
                                                - r.bounding_sphere.radius;
                                    if (dSph < d) d = dSph;
                                }

                                if (d < bestDist) { bestDist = d; bestRoad = r; }
                            }
                            target = bestRoad;
                        }

                        if (target != null)
                        {
                            DoRegisterAction(new RemoveRoadAction(target));
                            modified = true;
                        }
                    }
                    else
                    {
                        // ---- РЕЖИМ ВЫБОРА ----
                        Splines_Instance_Box.SelectedIndex = FindSplinesComboIndex(положение.Дорога);
                        time_color = 2.0;
                        ОбновитьРаскрашенныеСплайны();
                    }
                }
            }
            else
			{
				строящаяся_дорога.кривая = Rail_Build_Curve_Button.Pushed;
				DoublePoint point = new DoublePoint(20.0, строящаяся_дорога.кривая ? 10.0 : 0.0);
				DoublePoint point2 = new DoublePoint(-20.0, строящаяся_дорога.кривая ? 10.0 : 0.0);
				DoublePoint doublePoint = (shift ? cursor_pos.RoundPoint : cursor_pos);
				if (ctrl && строящаяся_дорога.кривая && строительство_дороги != 0)
				{
                  //  Logger.Log("perf", "Структура обновлена: " + Environment.TickCount);
                    строящаяся_дорога.ОбновитьСтруктуру();
					if (строительство_дороги == Стадия_стоительства.Второй_конец)
					{
						DoublePoint doublePoint2 = строящаяся_дорога.концы[0] + new DoublePoint(строящаяся_дорога.направления[0] + Math.PI / 2.0);
						DoublePoint point3 = строящаяся_дорога.концы[0] - doublePoint2;
						DoublePoint point4 = new DoublePoint(Math.PI + строящаяся_дорога.направления[1] - строящаяся_дорога.направления[0]);
						point3.Multyply(ref point4);
						DoublePoint doublePoint3 = doublePoint2.Add(ref point3);
						DoublePoint doublePoint4 = doublePoint - строящаяся_дорога.концы[0];
						DoublePoint point5 = new DoublePoint(doublePoint3.Subtract(ref строящаяся_дорога.концы[0]).Angle);
						doublePoint4.Divide(ref point5);
						doublePoint4.y = 0.0;
						doublePoint4.Multyply(ref point5);
						doublePoint = doublePoint4.Add(ref строящаяся_дорога.концы[0]);
					}
					if (строительство_дороги == Стадия_стоительства.Первый_конец)
					{
						DoublePoint doublePoint5 = строящаяся_дорога.концы[1] + new DoublePoint(строящаяся_дорога.направления[1] + Math.PI / 2.0);
						DoublePoint point3 = строящаяся_дорога.концы[1] - doublePoint5;
						DoublePoint point4 = new DoublePoint(Math.PI + строящаяся_дорога.направления[0] - строящаяся_дорога.направления[1]);
						point3.Multyply(ref point4);
						DoublePoint doublePoint6 = doublePoint5.Add(ref point3);
						DoublePoint doublePoint7 = doublePoint - строящаяся_дорога.концы[1];
						DoublePoint point6 = new DoublePoint(doublePoint6.Subtract(ref строящаяся_дорога.концы[1]).Angle);
						doublePoint7.Divide(ref point6);
						doublePoint7.y = 0.0;
						doublePoint7.Multyply(ref point6);
						doublePoint = doublePoint7.Add(ref строящаяся_дорога.концы[1]);
					}
				}
				switch (строительство_дороги)
				{
				case Стадия_стоительства.Нет:
					строящаяся_дорога.концы[0] = doublePoint;
					строящаяся_дорога.концы[1] = doublePoint + point;
                        // ★ Захватываем закреплённый конец ДО первого пересчёта структуры.
                        if (строящаяся_дорога.кривая)
                        {
                            _curveAnchorPos = строящаяся_дорога.концы[0];
                            _curveAnchorDir = строящаяся_дорога.направления[0];
                            _curveAnchorSet = true;
                        }
                        break;
				case Стадия_стоительства.Второй_конец:
                        // ★ Якорь — концы[0]. Восстанавливаем ДО записи свободного конца,
                        //   чтобы snap/ctrl-логика ниже считала проекции от правильной точки.
                        if (строящаяся_дорога.кривая)
                        {
                            строящаяся_дорога.концы[0] = _curveAnchorPos;
                            строящаяся_дорога.направления[0] = _curveAnchorDir;
                        }
                        строящаяся_дорога.концы[1] = doublePoint;
                        break;
				case Стадия_стоительства.Первый_конец:
                        if (строящаяся_дорога.кривая)
                        {
                            строящаяся_дорога.концы[1] = _curveAnchorPos;
                            строящаяся_дорога.направления[1] = _curveAnchorDir;
                        }
                        строящаяся_дорога.концы[0] = doublePoint;
                        break;
				}
				bool flag = false;
				bool flag2 = false;
                if ((строящаяся_дорога.концы[1] - строящаяся_дорога.концы[0]).Modulus > 1.0)
                {
                    Road[] array = мир.Дороги;
                    if (строящаяся_дорога is Рельс) array = мир.Рельсы;

                    DoublePoint snapP0 = строящаяся_дорога.концы[0];
                    DoublePoint snapP1 = строящаяся_дорога.концы[1];
                    const double snapTol = 1.8;

                    bool stageStart = (строительство_дороги == Стадия_стоительства.Нет);
                    bool canSnapEnd0 = (строительство_дороги == Стадия_стоительства.Нет ||
                                        строительство_дороги == Стадия_стоительства.Первый_конец);
                    bool canSnapEnd1 = (строительство_дороги == Стадия_стоительства.Нет ||
                                        строительство_дороги == Стадия_стоительства.Второй_конец);

                    foreach (Road road in array)
                    {
                        if (road == null) continue;
                        if (ReferenceEquals(road, строящаяся_дорога)) continue;

                        if (road.bounding_sphere != null)
                        {
                            DoublePoint bp = road.bounding_sphere.position.XZPoint;
                            double rr = road.bounding_sphere.radius + snapTol;
                            if ((bp - snapP0).Modulus > rr && (bp - snapP1).Modulus > rr) continue;
                        }

                        // --- Проверки по концы[0] (это курсор в стадии "Нет") ---
                        if (canSnapEnd0)
                        {
                            // A: new[0] → road[1]  (начало нового к концу существующего)
                            if ((snapP0 - road.концы[1]).Modulus < snapTol)
                            {
                                flag2 = true;
                                строящаяся_дорога.концы[0] = road.концы[1];
                                строящаяся_дорога.направления[0] = road.направления[1] + Math.PI;
                                if (!строящаяся_дорога.кривая)
                                    строящаяся_дорога.направления[1] = строящаяся_дорога.направления[0] - Math.PI;
                                строящаяся_дорога.ширина[0] = road.ширина[1];
                                строящаяся_дорога.высота[0] = road.высота[1];
                                if (stageStart)
                                {
                                    строящаяся_дорога.ширина[1] = road.ширина[1];
                                    строящаяся_дорога.высота[1] = road.высота[1];
                                    строящаяся_дорога.концы[1] = строящаяся_дорога.концы[0]
                                        + new DoublePoint(строящаяся_дорога.направления[0]).Multyply(ref point);
                                }
                                break;
                            }
                            // D: new[0] → road[0]  (продление назад)
                            if ((snapP0 - road.концы[0]).Modulus < snapTol)
                            {
                                flag2 = true;
                                строящаяся_дорога.концы[0] = road.концы[0];
                                строящаяся_дорога.направления[0] = road.направления[0];
                                if (!строящаяся_дорога.кривая)
                                    строящаяся_дорога.направления[1] = строящаяся_дорога.направления[0] + Math.PI;
                                строящаяся_дорога.ширина[0] = road.ширина[0];
                                строящаяся_дорога.высота[0] = road.высота[0];
                                if (stageStart)
                                {
                                    строящаяся_дорога.ширина[1] = road.ширина[0];
                                    строящаяся_дорога.высота[1] = road.высота[0];
                                    строящаяся_дорога.концы[1] = строящаяся_дорога.концы[0]
                                        + new DoublePoint(строящаяся_дорога.направления[0]).Multyply(ref point);
                                }
                                break;
                            }
                        }

                        // --- Проверки по концы[1] — только когда уже не стадия "Нет" ---
                        if (!stageStart && canSnapEnd1)
                        {
                            // B: new[1] → road[0]
                            if ((snapP1 - road.концы[0]).Modulus < snapTol)
                            {
                                flag = true;
                                строящаяся_дорога.концы[1] = road.концы[0];
                                строящаяся_дорога.направления[1] = road.направления[0] + Math.PI;
                                if (!строящаяся_дорога.кривая)
                                    строящаяся_дорога.направления[0] = строящаяся_дорога.направления[1] - Math.PI;
                                строящаяся_дорога.ширина[1] = road.ширина[0];
                                строящаяся_дорога.высота[1] = road.высота[0];
                                break;
                            }
                            // C: new[1] → road[1]  (продление вперёд — направление без +PI)
                            if ((snapP1 - road.концы[1]).Modulus < snapTol)
                            {
                                flag = true;
                                строящаяся_дорога.концы[1] = road.концы[1];
                                строящаяся_дорога.направления[1] = road.направления[1];
                                if (!строящаяся_дорога.кривая)
                                    строящаяся_дорога.направления[0] = строящаяся_дорога.направления[1] + Math.PI;
                                строящаяся_дорога.ширина[1] = road.ширина[1];
                                строящаяся_дорога.высота[1] = road.высота[1];
                                break;
                            }
                        }
                    }
                }
				if (!строящаяся_дорога.кривая)
				{
					double num = Math.Abs(строящаяся_дорога.ширина[0] - строящаяся_дорога.ширина[1]) / 2.0;
					DoublePoint point7 = default(DoublePoint);
					if (строительство_дороги == Стадия_стоительства.Нет)
					{
						if (!flag2 && !flag)
						{
							строящаяся_дорога.концы[1] = строящаяся_дорога.концы[0] + new DoublePoint(строящаяся_дорога.направления[0]).Multyply(ref point);
							строящаяся_дорога.направления[1] = строящаяся_дорога.направления[0] + Math.PI;
							if (строящаяся_дорога.направления[1] > Math.PI) строящаяся_дорога.направления[1] -= Math.PI * 2.0;
						}
					}
					else if (строительство_дороги == Стадия_стоительства.Второй_конец)
					{
						DoublePoint doublePoint8 = строящаяся_дорога.концы[1] - строящаяся_дорога.концы[0];
						point7.CopyFromAngle(строящаяся_дорога.направления[0]);
						doublePoint8.Divide(ref point7);
						if (ctrl) doublePoint8.y = 0.0;
						else if (Math.Abs(doublePoint8.y) > num) doublePoint8.y = (double)Math.Sign(doublePoint8.y) * num;
						if (doublePoint8.x < 1.0) doublePoint8.x = 1.0;
						doublePoint8.Multyply(ref point7);
						строящаяся_дорога.концы[1] = doublePoint8.Add(ref строящаяся_дорога.концы[0]);
					}
					else if (строительство_дороги == Стадия_стоительства.Первый_конец)
					{
						DoublePoint doublePoint9 = строящаяся_дорога.концы[0] - строящаяся_дорога.концы[1];
						point7.CopyFromAngle(строящаяся_дорога.направления[1]);
						doublePoint9.Divide(ref point7);
						if (ctrl) doublePoint9.y = 0.0;
						else if (Math.Abs(doublePoint9.y) > num) doublePoint9.y = (double)Math.Sign(doublePoint9.y) * num;
						if (doublePoint9.x < 1.0) doublePoint9.x = 1.0;
						doublePoint9.Multyply(ref point7);
						строящаяся_дорога.концы[0] = doublePoint9.Add(ref строящаяся_дорога.концы[1]);
					}
				}
                // Структуру кривой обновляем максимум раз в 60 мс.
                int now = Environment.TickCount;

                // Структуру кривой пересчитываем ВСЕГДА — она дешёвая.
                // ★ Баг 1: при продлении фиксированный конец не должен «уплывать»
                //   при пересчёте структуры. Сохраняем и восстанавливаем его.
                if (строящаяся_дорога.кривая)
                {
                    bool fixStart = (строительство_дороги == Стадия_стоительства.Второй_конец);
                    bool fixEnd = (строительство_дороги == Стадия_стоительства.Первый_конец);
                    DoublePoint savedP = default(DoublePoint);
                    double savedDir = 0.0;
                    if (fixStart) { savedP = строящаяся_дорога.концы[0]; savedDir = строящаяся_дорога.направления[0]; }
                    else if (fixEnd) { savedP = строящаяся_дорога.концы[1]; savedDir = строящаяся_дорога.направления[1]; }

                    строящаяся_дорога.ОбновитьСтруктуру();

                    if (fixStart) { строящаяся_дорога.концы[0] = savedP; строящаяся_дорога.направления[0] = savedDir; }
                    else if (fixEnd) { строящаяся_дорога.концы[1] = savedP; строящаяся_дорога.направления[1] = savedDir; }
                }

                // Связи с соседями — тяжёлый проход, throttle.
                // ★ ФИКС: сверяем только с однотипными сплайнами — рельс с рельсами,
                //   дорога с дорогами. ОбновитьСледующиеДороги сам отсеивает чужие,
                //   но лучше не гонять его по всей карте.
                int nextUpdate = (строящаяся_дорога is Рельс) ? 150 : 33;
                if (now - _lastSplineCheckTick > nextUpdate)
                {
                    _lastSplineCheckTick = now;
                    Road[] snapArray = (строящаяся_дорога is Рельс) ? мир.Рельсы : мир.Дороги;
                    строящаяся_дорога.ОбновитьСледующиеДороги(snapArray);
                }

                строящаяся_дорога.InvalidateMatrixCache();

                строящаяся_дорога.InvalidateMatrixCache();
                if (click && e.Button == MouseButtons.Left)
				{
					switch (строительство_дороги)
					{
                        case Стадия_стоительства.Нет:
                            if (!flag2) строительство_дороги = (flag ? Стадия_стоительства.Первый_конец : Стадия_стоительства.Второй_конец);
                            else строительство_дороги = Стадия_стоительства.Второй_конец;
                            // ★ Захватываем якорь сразу при входе в стадию протяжки.
                            if (строящаяся_дорога.кривая)
                            {
                                if (строительство_дороги == Стадия_стоительства.Второй_конец)
                                {
                                    _curveAnchorPos = строящаяся_дорога.концы[0];
                                    _curveAnchorDir = строящаяся_дорога.направления[0];
                                }
                                else
                                {
                                    _curveAnchorPos = строящаяся_дорога.концы[1];
                                    _curveAnchorDir = строящаяся_дорога.направления[1];
                                }
                                _curveAnchorSet = true;
                            }
                            break;
                    case Стадия_стоительства.Второй_конец:
					case Стадия_стоительства.Первый_конец:
					{
						строительство_дороги = Стадия_стоительства.Нет;
						строящаяся_дорога.Color = 0;
						AddRoadsAction addRoadsAction = null;
						if (Rail_Build_попутки_Button.Pushed && Rail_Build_попутки2_Button.Pushed)
							addRoadsAction = new AddRoadsAction(строящаяся_дорога, строящаяся_дорога1);
						if (Rail_Build_попутки_Button.Pushed && Rail_Build_попутки3_Button.Pushed)
						{
							addRoadsAction = new AddRoadsAction(строящаяся_дорога, строящаяся_дорога1, строящаяся_дорога2);
							мир.listДороги.Add(строящаяся_дорога1);
							мир.listДороги.Add(строящаяся_дорога2);
							мир.InvalidateRoadsCache();
						}
						if (Rail_Build_встречки_Button.Pushed && Rail_Build_встречки1_Button.Pushed)
							addRoadsAction = new AddRoadsAction(строящаяся_дорога, строящаяся_обратная_дорога);
						if (Rail_Build_встречки_Button.Pushed && Rail_Build_встречки2_Button.Pushed)
							addRoadsAction = new AddRoadsAction(строящаяся_дорога, строящаяся_обратная_дорога, строящаяся_обратная_дорога1);
						if (Rail_Build_встречки_Button.Pushed && Rail_Build_встречки3_Button.Pushed)
							addRoadsAction = new AddRoadsAction(строящаяся_дорога, строящаяся_обратная_дорога, строящаяся_обратная_дорога1, строящаяся_обратная_дорога2);
						if (addRoadsAction == null) addRoadsAction = new AddRoadsAction(строящаяся_дорога);
						DoRegisterAction(addRoadsAction);
												modified = true;
						// ★ Баг 3: следующее превью должно стартовать от конца только что
						//   установленного сплайна.
						_lastSplineStart = строящаяся_дорога.концы[1];
                        _curveAnchorSet = false;
                        строящаяся_дорога = null;
						toolBar_ButtonClick(null, new ToolBarButtonClickEventArgs(null));
						break;
					}
					}
				}
			}
            if (строящиеся_провода == null)
            {
                if (Troll_lines_Button.Pushed && click && e.Button == MouseButtons.Left)
                {
                    if (ближайшие_провода != null)
                    {
                        DoRegisterAction(new RemoveWiresAction(ближайшие_провода));
                        modified = true;
                    }
                    else if (ближайший_провод != null)
                    {
                        DoRegisterAction(new RemoveTramWireAction(ближайший_провод));
                        modified = true;
                    }
                    else
                    {
                        // ---- Fallback: ищем ближайший провод по середине отрезка ----
                        DoublePoint cp = cursor_pos;

                        // 1) Пара троллейбусных проводов.
                        double bestPair = 3.0;
                        Контактный_провод pair0 = null, pair1 = null;
                        for (int i = 0; i < мир.контактныеПровода.Length - 1; i += 2)
                        {
                            var w1 = мир.контактныеПровода[i];
                            var w2 = мир.контактныеПровода[i + 1];
                            if (w1 == null || w2 == null) continue;

                            double mx = (w1.начало.x + w1.конец.x + w2.начало.x + w2.конец.x) * 0.25;
                            double my = (w1.начало.y + w1.конец.y + w2.начало.y + w2.конец.y) * 0.25;
                            double d = (new DoublePoint(mx, my) - cp).Modulus;

                            if (d < bestPair) { bestPair = d; pair0 = w1; pair1 = w2; }
                        }

                        if (pair0 != null)
                        {
                            DoRegisterAction(new RemoveWiresAction(pair0, pair1));
                            modified = true;
                        }
                        else
                        {
                            // 2) Одиночный трамвайный провод.
                            double bestTram = 3.0;
                            Трамвайный_контактный_провод tram = null;
                            for (int i = 0; i < мир.контактныеПровода2.Length; i++)
                            {
                                var w = мир.контактныеПровода2[i];
                                if (w == null) continue;

                                double mx = (w.начало.x + w.конец.x) * 0.5;
                                double my = (w.начало.y + w.конец.y) * 0.5;
                                double d = (new DoublePoint(mx, my) - cp).Modulus;

                                if (d < bestTram) { bestTram = d; tram = w; }
                            }

                            if (tram != null)
                            {
                                DoRegisterAction(new RemoveTramWireAction(tram));
                                modified = true;
                            }
                        }
                    }
                }
            }
            else
			{
				DoublePoint point8 = new DoublePoint(20.0, 0.0);
				DoublePoint point9 = new DoublePoint(-20.0, 0.0);
				DoublePoint doublePoint10 = (shift ? cursor_pos.RoundPoint : cursor_pos);
				switch (строящиеся_провода.стадия)
				{
				case Стадия_стоительства.Нет:
					строящиеся_провода.концы[0] = doublePoint10;
					строящиеся_провода.концы[1] = doublePoint10 + point8;
					break;
				case Стадия_стоительства.Второй_конец:
					строящиеся_провода.концы[1] = doublePoint10;
					break;
				case Стадия_стоительства.Первый_конец:
					строящиеся_провода.концы[0] = doublePoint10;
					break;
				}
				bool flag3 = false;
				bool flag4 = false;
				bool flag5 = строящиеся_провода is Строящиеся_трамвайные_провода;
				if ((строящиеся_провода.концы[1] - строящиеся_провода.концы[0]).Modulus > 1.0)
				{
					if (!flag5)
					{
                        for (int j = 0; j < мир.контактныеПровода.Length - 1; j += 2)
                        {
                            Контактный_провод контактный_провод = мир.контактныеПровода[j];
                            Контактный_провод контактный_провод2 = мир.контактныеПровода[j + 1];
                            DoublePoint[] начало;
                            const double wireSnapTol = 2.0;

                            // A: начало строящейся ≈ конец пары
                            if ((строящиеся_провода.стадия == Стадия_стоительства.Нет || строящиеся_провода.стадия == Стадия_стоительства.Первый_конец)
                                && (строящиеся_провода.концы[0] - (контактный_провод.конец + контактный_провод2.конец) / 2.0).Modulus < wireSnapTol)
                            {
                                flag4 = true;
                                строящиеся_провода.концы[0] = (контактный_провод.конец + контактный_провод2.конец) / 2.0;
                                начало = new DoublePoint[2] { контактный_провод.конец, контактный_провод2.конец };
                                строящиеся_провода.начало = начало;
                                double num2 = (контактный_провод2.конец - контактный_провод.конец).Angle - Math.PI / 2.0;
                                строящиеся_провода.направления[0] = num2;
                                строящиеся_провода.высота[0] = контактный_провод.высота[1];
                                if (строящиеся_провода.стадия == Стадия_стоительства.Нет)
                                {
                                    строящиеся_провода.высота[1] = контактный_провод.высота[1];
                                    DoublePoint doublePoint11 = контактный_провод.конец - контактный_провод2.конец;
                                    if (Math.Abs(Контактный_провод.расстояние_между_проводами - doublePoint11.Modulus) < 0.001)
                                        строящиеся_провода.направление = num2;
                                    else
                                        строящиеся_провода.направление = 2.0 * num2 - контактный_провод.направление;
                                    строящиеся_провода.направления[1] = строящиеся_провода.направление;
                                    строящиеся_провода.концы[1] = строящиеся_провода.концы[0] + new DoublePoint(строящиеся_провода.направление).Multyply(ref point8);
                                }
                                break;
                            }

                            // B: конец строящейся ≈ начало пары
                            if ((строящиеся_провода.стадия != 0 && строящиеся_провода.стадия != Стадия_стоительства.Второй_конец)
                                || !((строящиеся_провода.концы[1] - (контактный_провод.начало + контактный_провод2.начало) / 2.0).Modulus < wireSnapTol)) continue;
                            flag3 = true;
                            строящиеся_провода.концы[1] = (контактный_провод.начало + контактный_провод2.начало) / 2.0;
                            начало = new DoublePoint[2] { контактный_провод.начало, контактный_провод2.начало };
                            строящиеся_провода.конец = начало;
                            double num3 = (контактный_провод2.начало - контактный_провод.начало).Angle - Math.PI / 2.0;
                            строящиеся_провода.направления[1] = num3;
                            строящиеся_провода.высота[1] = контактный_провод.высота[0];
                            if (строящиеся_провода.стадия == Стадия_стоительства.Нет)
                            {
                                строящиеся_провода.высота[0] = контактный_провод.высота[0];
                                DoublePoint doublePoint11 = контактный_провод.начало - контактный_провод2.начало;
                                if (Math.Abs(Контактный_провод.расстояние_между_проводами - doublePoint11.Modulus) < 0.001)
                                    строящиеся_провода.направление = num3;
                                else
                                    строящиеся_провода.направление = 2.0 * num3 - контактный_провод.направление;
                                строящиеся_провода.направления[0] = строящиеся_провода.направление;
                                строящиеся_провода.концы[0] = строящиеся_провода.концы[1] + new DoublePoint(строящиеся_провода.направление).Multyply(ref point9);
                            }

                            // C: конец нового ≈ конец пары (продление)
                            if ((строящиеся_провода.стадия == Стадия_стоительства.Нет ||
                                 строящиеся_провода.стадия == Стадия_стоительства.Второй_конец)
                                && (строящиеся_провода.концы[1] - (контактный_провод.конец + контактный_провод2.конец) / 2.0).Modulus < wireSnapTol)
                            {
                                flag3 = true;
                                строящиеся_провода.концы[1] = (контактный_провод.конец + контактный_провод2.конец) / 2.0;
                                строящиеся_провода.конец = new DoublePoint[2] { контактный_провод.конец, контактный_провод2.конец };
                                double nC = (контактный_провод2.конец - контактный_провод.конец).Angle - Math.PI / 2.0;
                                строящиеся_провода.направления[1] = nC;
                                строящиеся_провода.высота[1] = контактный_провод.высота[1];
                                if (строящиеся_провода.стадия == Стадия_стоительства.Нет)
                                {
                                    строящиеся_провода.высота[0] = контактный_провод.высота[1];
                                    строящиеся_провода.направление = nC;
                                    строящиеся_провода.направления[0] = nC;
                                    строящиеся_провода.концы[0] = строящиеся_провода.концы[1]
                                        - new DoublePoint(nC).Multyply(ref point8);
                                }
                                break;
                            }

                            // D: начало нового ≈ начало пары (продление назад)
                            if ((строящиеся_провода.стадия == Стадия_стоительства.Нет ||
                                 строящиеся_провода.стадия == Стадия_стоительства.Первый_конец)
                                && (строящиеся_провода.концы[0] - (контактный_провод.начало + контактный_провод2.начало) / 2.0).Modulus < wireSnapTol)
                            {
                                flag4 = true;
                                строящиеся_провода.концы[0] = (контактный_провод.начало + контактный_провод2.начало) / 2.0;
                                строящиеся_провода.начало = new DoublePoint[2] { контактный_провод.начало, контактный_провод2.начало };
                                double nD = (контактный_провод2.начало - контактный_провод.начало).Angle - Math.PI / 2.0;
                                строящиеся_провода.направления[0] = nD;
                                строящиеся_провода.высота[0] = контактный_провод.высота[0];
                                if (строящиеся_провода.стадия == Стадия_стоительства.Нет)
                                {
                                    строящиеся_провода.высота[1] = контактный_провод.высота[0];
                                    строящиеся_провода.направление = nD;
                                    строящиеся_провода.направления[1] = nD;
                                    строящиеся_провода.концы[1] = строящиеся_провода.концы[0]
                                        + new DoublePoint(nD).Multyply(ref point8);
                                }
                                break;
                            }
                            break;
                        }
                    }
					else
					{
						for (int k = 0; k < мир.контактныеПровода2.Length; k++)
						{
							Трамвайный_контактный_провод трамвайный_контактный_провод = мир.контактныеПровода2[k];
							if ((строящиеся_провода.стадия == Стадия_стоительства.Нет || строящиеся_провода.стадия == Стадия_стоительства.Первый_конец) && (строящиеся_провода.концы[0] - трамвайный_контактный_провод.конец).Modulus < 1.0)
							{
								flag4 = true;
								строящиеся_провода.концы[0] = трамвайный_контактный_провод.конец;
								строящиеся_провода.начало = new DoublePoint[1] { трамвайный_контактный_провод.конец };
								if (!((Строящиеся_трамвайные_провода)строящиеся_провода).flag)
								{
									строящиеся_провода.направление = трамвайный_контактный_провод.направление;
									((Строящиеся_трамвайные_провода)строящиеся_провода).flag = true;
								}
								строящиеся_провода.высота[0] = трамвайный_контактный_провод.высота[1];
								if (строящиеся_провода.стадия == Стадия_стоительства.Нет)
								{
									строящиеся_провода.высота[1] = трамвайный_контактный_провод.высота[1];
									строящиеся_провода.направления[1] = строящиеся_провода.направление;
									строящиеся_провода.концы[1] = строящиеся_провода.концы[0] + new DoublePoint(строящиеся_провода.направление).Multyply(ref point8);
								}
								break;
							}
							if ((строящиеся_провода.стадия == Стадия_стоительства.Нет || строящиеся_провода.стадия == Стадия_стоительства.Второй_конец) && (строящиеся_провода.концы[1] - трамвайный_контактный_провод.начало).Modulus < 1.0)
							{
								flag3 = true;
								строящиеся_провода.концы[1] = трамвайный_контактный_провод.начало;
								строящиеся_провода.конец = new DoublePoint[1] { трамвайный_контактный_провод.начало };
								строящиеся_провода.высота[1] = трамвайный_контактный_провод.высота[0];
								if (строящиеся_провода.стадия == Стадия_стоительства.Нет)
								{
									строящиеся_провода.высота[0] = трамвайный_контактный_провод.высота[0];
									строящиеся_провода.направления[0] = строящиеся_провода.направление;
									строящиеся_провода.концы[0] = строящиеся_провода.концы[1] + new DoublePoint(строящиеся_провода.направление).Multyply(ref point9);
								}
								break;
							}
						}
					}
				}
				if (строящиеся_провода.стадия == Стадия_стоительства.Нет)
				{
					if (!flag4 && !flag3)
					{
						строящиеся_провода.концы[1] = строящиеся_провода.концы[0] + new DoublePoint(строящиеся_провода.направление).Multyply(ref point8);
						строящиеся_провода.начало = null;
						строящиеся_провода.конец = null;
						if (flag5) ((Строящиеся_трамвайные_провода)строящиеся_провода).flag = false;
					}
				}
				else if (строящиеся_провода.стадия == Стадия_стоительства.Второй_конец)
				{
					DoublePoint doublePoint12 = строящиеся_провода.концы[1] - строящиеся_провода.концы[0];
					DoublePoint point10 = new DoublePoint(строящиеся_провода.направление);
					doublePoint12.Divide(ref point10);
					if (ctrl) doublePoint12.y = 0.0;
					if (doublePoint12.x < 1.0) doublePoint12.x = 1.0;
					doublePoint12.Multyply(ref point10);
					строящиеся_провода.концы[1] = doublePoint12.Add(ref строящиеся_провода.концы[0]);
					if (!flag3) строящиеся_провода.конец = null;
				}
				else if (строящиеся_провода.стадия == Стадия_стоительства.Первый_конец)
				{
					DoublePoint doublePoint13 = строящиеся_провода.концы[0] - строящиеся_провода.концы[1];
					DoublePoint point11 = new DoublePoint(строящиеся_провода.направление + Math.PI);
					doublePoint13.Divide(ref point11);
					if (ctrl) doublePoint13.y = 0.0;
					if (doublePoint13.x < 1.0) doublePoint13.x = 1.0;
					doublePoint13.Multyply(ref point11);
					строящиеся_провода.концы[0] = doublePoint13.Add(ref строящиеся_провода.концы[1]);
					if (!flag4) строящиеся_провода.начало = null;
				}
				строящиеся_провода.Обновить();
				if (click && e.Button == MouseButtons.Left)
				{
					switch (строящиеся_провода.стадия)
					{
					case Стадия_стоительства.Нет:
						if (!flag4) строящиеся_провода.стадия = (flag3 ? Стадия_стоительства.Первый_конец : Стадия_стоительства.Второй_конец);
						else строящиеся_провода.стадия = Стадия_стоительства.Второй_конец;
						break;
					case Стадия_стоительства.Второй_конец:
					case Стадия_стоительства.Первый_конец:
						строящиеся_провода.стадия = Стадия_стоительства.Нет;
                            const int WireEditColor = 0xF2B65C;
                            строящиеся_провода.провода[0].color = WireEditColor;
                            if (!flag5) строящиеся_провода.провода[1].color = WireEditColor;
                            if (flag5)
						{
							строящиеся_провода.провода[0].обесточенный = false;
							Контактный_провод[] контактныеПровода = мир.контактныеПровода;
							foreach (Контактный_провод контактный_провод3 in контактныеПровода)
							{
								if (строящиеся_провода.провода[0].обесточенный) break;
								DoublePoint doublePoint14 = контактный_провод3.конец - контактный_провод3.начало;
								if (контактный_провод3.высота[0] != строящиеся_провода.провода[0].высота[0] || контактный_провод3.высота[1] != строящиеся_провода.провода[0].высота[1]) continue;
								DoublePoint doublePoint15 = строящиеся_провода.провода[0].начало - контактный_провод3.начало;
								DoublePoint doublePoint16 = строящиеся_провода.провода[0].конец - контактный_провод3.начало;
								doublePoint15.Angle -= doublePoint14.Angle;
								doublePoint16.Angle -= doublePoint14.Angle;
								if (Math.Sign(doublePoint15.y) != Math.Sign(doublePoint16.y))
								{
									double num4 = doublePoint15.x + (doublePoint16.x - doublePoint15.x) * (0.0 - doublePoint15.y) / (doublePoint16.y - doublePoint15.y);
									if (num4 > 0.001 && num4 < doublePoint14.Modulus - 0.001)
									{
										DoublePoint doublePoint11 = new DoublePoint(контактный_провод3.направление - строящиеся_провода.провода[0].направление);
										строящиеся_провода.провода[0].обесточенный = doublePoint11.Angle != 0.0;
									}
								}
							}
						}
						else
						{
							Трамвайный_контактный_провод[] контактныеПровода2 = мир.контактныеПровода2;
							foreach (Контактный_провод контактный_провод4 in контактныеПровода2)
							{
								DoublePoint doublePoint17 = контактный_провод4.конец - контактный_провод4.начало;
								for (int l = 0; l < 2; l++)
								{
									if (контактный_провод4.высота[0] != строящиеся_провода.провода[l].высота[0] || контактный_провод4.высота[1] != строящиеся_провода.провода[l].высота[1]) continue;
									DoublePoint doublePoint18 = строящиеся_провода.провода[l].начало - контактный_провод4.начало;
									DoublePoint doublePoint19 = строящиеся_провода.провода[l].конец - контактный_провод4.начало;
									doublePoint18.Angle -= doublePoint17.Angle;
									doublePoint19.Angle -= doublePoint17.Angle;
									if (Math.Sign(doublePoint18.y) != Math.Sign(doublePoint19.y))
									{
										double num5 = doublePoint18.x + (doublePoint18.x - doublePoint19.x) * doublePoint18.y / (doublePoint19.y - doublePoint18.y);
										if (num5 > 0.001 && num5 < doublePoint17.Modulus - 0.001)
											контактный_провод4.обесточенный = new DoublePoint(контактный_провод4.направление - строящиеся_провода.провода[l].направление).Angle != 0.0;
									}
								}
							}
							Контактный_провод[] контактныеПровода = мир.контактныеПровода;
							foreach (Контактный_провод контактный_провод5 in контактныеПровода)
							{
								DoublePoint doublePoint20 = контактный_провод5.конец - контактный_провод5.начало;
								for (int m = 0; m < 2; m++)
								{
									if (контактный_провод5.высота[0] != строящиеся_провода.провода[m].высота[0] || контактный_провод5.высота[1] != строящиеся_провода.провода[m].высота[1]) continue;
									DoublePoint doublePoint21 = строящиеся_провода.провода[m].начало - контактный_провод5.начало;
									DoublePoint doublePoint22 = строящиеся_провода.провода[m].конец - контактный_провод5.начало;
									doublePoint21.Angle -= doublePoint20.Angle;
									doublePoint22.Angle -= doublePoint20.Angle;
									if (Math.Sign(doublePoint21.y) == Math.Sign(doublePoint22.y)) continue;
									double num6 = doublePoint21.x + (doublePoint21.x - doublePoint22.x) * doublePoint21.y / (doublePoint22.y - doublePoint21.y);
									if (num6 > 0.001 && num6 < doublePoint20.Modulus - 0.001)
									{
										if (контактный_провод5.правый == строящиеся_провода.провода[m].правый)
										{
											контактный_провод5.обесточенный = true;
											строящиеся_провода.провода[m].обесточенный = true;
										}
										else if (new DoublePoint(контактный_провод5.направление - строящиеся_провода.провода[m].направление).Angle < 0.0) контактный_провод5.обесточенный = true;
										else строящиеся_провода.провода[m].обесточенный = true;
									}
								}
							}
						}
                        // ★ Запоминаем конечную точку, чтобы следующее превью
						//   автоматически стартовало от неё.
						_lastWireStart  = строящиеся_провода.концы[1];
						_lastWireDir    = строящиеся_провода.направление;
						_lastWireHeight = строящиеся_провода.высота[1];
						_lastWireTram   = flag5;
						_lastWireValid  = true;
						DoPendingAction();
                        ОбновитьРаскрашенныеПровода();
                        modified = true;
						строящиеся_провода = null;
						toolBar_ButtonClick(null, new ToolBarButtonClickEventArgs(null));
						break;
					}
				}
			}
            int now2 = Environment.TickCount;
            if (now2 - _lastStatusBarTick > 60)
            {
                _lastStatusBarTick = now2;
                UpdateStatusBar();
            }
            if (строящаяся_остановка != null && положение.Дорога != null)
            {
                строящаяся_остановка.road = положение.Дорога;
                строящаяся_остановка.distance = положение.расстояние;

                // Автовыбор типа транспорта по типу сплайна:
                //   Рельс → только трамвай
                //   Road  → троллейбус + автобус
                if (положение.Дорога is Рельс)
                {
                    строящаяся_остановка.typeOfTransport[0] = true;   // трамвай
                    строящаяся_остановка.typeOfTransport[1] = false;  // троллейбус
                    строящаяся_остановка.typeOfTransport[2] = false;  // автобус
                }
                else
                {
                    строящаяся_остановка.typeOfTransport[0] = false;
                    строящаяся_остановка.typeOfTransport[1] = true;
                    строящаяся_остановка.typeOfTransport[2] = true;
                }

                // Если эта остановка сейчас показана в панели «Остановки»,
                // синхронизируем чекбоксы, чтобы пользователь сразу видел результат.
                if (Stops_Box.SelectedIndex >= 0
                    && Stops_Box.SelectedIndex < мир.остановки.Count
                    && ReferenceEquals(мир.остановки[Stops_Box.SelectedIndex], строящаяся_остановка))
                {
                    TramwayBox.Checked = строящаяся_остановка.typeOfTransport[0];
                    TrolleybusBox.Checked = строящаяся_остановка.typeOfTransport[1];
                    BusBox.Checked = строящаяся_остановка.typeOfTransport[2];
                }

                строящаяся_остановка.UpdatePosition(мир);
                if (click && e.Button == MouseButtons.Left)
                {
                    DoPendingAction();
                    строящаяся_остановка = null;
                    EnableControls(value: true);
                }
            }
            if (строящийся_элемент_сигнальной_системы != null && положение.Дорога != null)
			{
				строящийся_элемент_сигнальной_системы.дорога = положение.Дорога;
				строящийся_элемент_сигнальной_системы.расстояние = положение.расстояние;
				if (click && e.Button == MouseButtons.Left)
				{
					DoPendingAction();
					строящийся_элемент_сигнальной_системы = null;
					EnableControls(value: true);
				}
			}
			if (строящийся_сигнал_сигнальной_системы != null && положение.Дорога != null)
			{
				строящийся_сигнал_сигнальной_системы.road = положение.Дорога;
				строящийся_сигнал_сигнальной_системы.положение.расстояние = Math.Round(положение.расстояние);
				if (click && e.Button == MouseButtons.Left)
				{
					DoPendingAction();
					строящийся_сигнал_сигнальной_системы = null;
					EnableControls(value: true);
				}
			}
			if (строящийся_светофор != null && положение.Дорога != null)
			{
				строящийся_светофор.положение.Дорога = положение.Дорога;
				строящийся_светофор.положение.расстояние = Math.Round(положение.расстояние);
				if (click && e.Button == MouseButtons.Left)
				{
					DoPendingAction();
					строящийся_светофор = null;
					EnableControls(value: true);
				}
			}
			if (строящийся_светофорный_сигнал != null && положение.Дорога != null)
			{
				строящийся_светофорный_сигнал.дорога = положение.Дорога;
				строящийся_светофорный_сигнал.расстояние = положение.расстояние;
				if (click && e.Button == MouseButtons.Left)
				{
					DoPendingAction();
					строящийся_светофорный_сигнал = null;
					EnableControls(value: true);
				}
				ОбновитьРаскрашенныеСплайны();
			}
            if (click && e.Button == MouseButtons.Left && положение.Дорога != null)
            {
                if (Park_Button.Pushed && Park_Box.SelectedIndex >= 0)
                {
                    Парк depot = мир.парки[Park_Box.SelectedIndex];

                    // ★ Тип парка определяется первым назначенным сплайном.
                    //   Смешивать рельсы и дороги в одном парке нельзя.
                    if (CheckParkSplineCompatibility(depot, положение.Дорога))
                    {
                        if (Park_In_Button.Pushed)
                        { DoRegisterAction(new SetDepotEnterAction(depot, положение.Дорога)); modified = true; }
                        if (Park_Out_Button.Pushed)
                        { DoRegisterAction(new SetDepotExitAction(depot, положение.Дорога)); modified = true; }
                        if (Park_Rails_Button.Pushed)
                        { DoRegisterAction(new ToggleDepotPathAction(depot, положение.Дорога)); modified = true; }
                    }
                }

                if (Route_Button.Pushed && Route_Box.SelectedIndex >= 0 && Route_Runs_Box.SelectedIndex >= 0)
                {
                    Trip trip = выбранный_рейс;
                    if (trip != null)
                    {
                        int tt = выбранный_маршрут.typeOfTransport;

                        if (!IsRoadCompatibleWithTransport(положение.Дорога, tt))
                        {
                            MessageBox.Show(this,
                                "Вы пытаетесь создать рейс для " + GetTransportNameForMessages(tt)
                                + " на " + GetSplineCaseForMessages(положение.Дорога)
                                + ". Пожалуйста, смените тип выбранного ПС и попробуйте ещё раз",
                                "Transedit", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                            return;
                        }

                        List<Road> list2 = new List<Road>(trip.pathes);
                        if (trip.дорога_прибытия == положение.Дорога)
                            list2.RemoveAt(trip.pathes.Length - 1);
                        else if (trip.pathes.Length == 0
                                 || new List<Road>(trip.дорога_прибытия.следующиеДороги).Contains(положение.Дорога))
                            list2.Add(положение.Дорога);

                        trip.pathes = list2.ToArray();
                        Route_Runs_ToParkIndex_UpDown.Maximum = выбранный_рейс.pathes.Length;
                        ОбновитьРаскрашенныеСплайны();
                        modified = true;
                    }
                }
            }

            // --- Выбор существующих объектов кликом ---
            bool anyBuilding =
                строящаяся_дорога != null || строящиеся_провода != null ||
                строящаяся_остановка != null || строящийся_объект != null ||
                строящийся_светофор != null || строящийся_светофорный_сигнал != null ||
                строящийся_сигнал_сигнальной_системы != null ||
                строящийся_элемент_сигнальной_системы != null;

            if (click && e.Button == MouseButtons.Left && !anyBuilding)
            {
                if (Stops_Button.Pushed)
                    HandleStopClick(положение);

                else if (Svetofor_Button.Pushed)
                    TrySelectSvetoforAtCursor();

                else if (Signals_Button.Pushed)
                    TrySelectSignalAtCursor();
            }

            if (строящийся_объект != null)
            {
                строящийся_объект.position = cursor_pos;
                if (click && e.Button == MouseButtons.Left)
                {
                    DoPendingAction();
                    строящийся_объект = null;
                    EnableControls(value: true);
                    modified = true;
                }
            }
            else if (Object_Button.Pushed && мир.объекты.Count > 0 && click && e.Button == MouseButtons.Left)
            {
                double num8 = 250.0;
                int num9 = -1;
                DoublePoint cp = cursor_pos;
                for (int num10 = 0; num10 < мир.объекты.Count; num10++)
                {
                    var obj = мир.объекты[num10];
                    if (obj == null) continue;

                    DoublePoint pos = (obj.bounding_sphere != null)
                        ? obj.bounding_sphere.position.XZPoint
                        : obj.position;   // фолбэк для моделей без bbox

                    double modulus = (pos - cp).Modulus;
                    if (modulus < num8) { num8 = modulus; num9 = num10; }
                }
                if (num9 >= 0) Objects_Instance_Box.SelectedIndex = num9;
                return;
            }
            if (click && e.Button == MouseButtons.Left)
            {
                if (Stops_Button.Pushed && строящаяся_остановка == null)
                    TrySelectStopAtCursor();
                else if (Svetofor_Button.Pushed && строящийся_светофор == null && строящийся_светофорный_сигнал == null)
                    TrySelectSvetoforAtCursor();
                else if (Signals_Button.Pushed && строящийся_сигнал_сигнальной_системы == null && строящийся_элемент_сигнальной_системы == null)
                    TrySelectSignalAtCursor();
            }
            // ★ Удержание закреплённого конца кривой. Road.ОбновитьСтруктуру()
            //   для кривых пересчитывает оба конца, поэтому в конце каждого кадра
            //   возвращаем закреплённый конец на исходное место и пересчитываем
            //   структуру с корректным якорем. Так вся кривая вращается ВОКРУГ
            //   него, а не уезжает вместе со свободным концом.
            if (_curveAnchorSet
                && строящаяся_дорога != null
                && строящаяся_дорога.кривая
                && (строительство_дороги == Стадия_стоительства.Второй_конец
                    || строительство_дороги == Стадия_стоительства.Первый_конец))
            {
                if (строительство_дороги == Стадия_стоительства.Второй_конец)
                {
                    строящаяся_дорога.концы[0] = _curveAnchorPos;
                    строящаяся_дорога.направления[0] = _curveAnchorDir;
                }
                else
                {
                    строящаяся_дорога.концы[1] = _curveAnchorPos;
                    строящаяся_дорога.направления[1] = _curveAnchorDir;
                }
                // ★ Принудительно удерживаем якорь — после всех ОбновитьСтруктуру,
                //   snap-логики и ctrl-проекций. Так даже если Road.ОбновитьСтруктуру
                //   пересчитал оба конца, якорь вернётся на место ДО рендера.
                if (_curveAnchorSet
                    && строящаяся_дорога != null
                    && строящаяся_дорога.кривая
                    && строительство_дороги == Стадия_стоительства.Второй_конец)
                {
                    строящаяся_дорога.концы[0] = _curveAnchorPos;
                    строящаяся_дорога.направления[0] = _curveAnchorDir;
                    строящаяся_дорога.ОбновитьСтруктуру();
                }
                else if (_curveAnchorSet
                    && строящаяся_дорога != null
                    && строящаяся_дорога.кривая
                    && строительство_дороги == Стадия_стоительства.Первый_конец)
                {
                    строящаяся_дорога.концы[1] = _curveAnchorPos;
                    строящаяся_дорога.направления[1] = _curveAnchorDir;
                    строящаяся_дорога.ОбновитьСтруктуру();
                }
                строящаяся_дорога.ОбновитьСтруктуру();
                строящаяся_дорога.InvalidateMatrixCache();
            }
        }

        private int FindSplinesComboIndex(Road road)
        {
            var rails = мир.Рельсы;
            for (int i = 0; i < rails.Length; i++)
                if (ReferenceEquals(rails[i], road)) return i;
            var roads = мир.Дороги;
            for (int i = 0; i < roads.Length; i++)
                if (ReferenceEquals(roads[i], road)) return rails.Length + i;
            return -1;
        }

        private void HandleStopClick(Положение положение)
        {
            // Режим привязки сплайнов: toggle сплайн под курсором у ВЫБРАННОЙ остановки.
            if (Stops_Multi_Spline_Box.Checked
                && Stops_Box.SelectedIndex >= 0
                && положение.Дорога != null)
            {
                Stop stop = мир.остановки[Stops_Box.SelectedIndex];
                int num7 = -1;
                for (int n = 0; n < stop.частьПути.Length; n++)
                {
                    if (stop.частьПути[n] == положение.Дорога) { num7 = n; break; }
                }
                var list = new List<Road>(stop.частьПути);
                if (num7 >= 0) list.RemoveAt(num7);
                else list.Add(положение.Дорога);
                stop.частьПути = list.ToArray();
                ОбновитьРаскрашенныеСплайны();
                modified = true;
                return;
            }

            // Обычный клик — просто выбрать остановку, ближайшую к курсору.
            TrySelectStopAtCursor();
        }

        private void TrySelectStopAtCursor()
        {
            if (мир == null || мир.остановки == null || мир.остановки.Count == 0) return;

            DoublePoint cp = cursor_pos;
            double best = 20.0;   // порог в метрах
            int idx = -1;

            for (int i = 0; i < мир.остановки.Count; i++)
            {
                Stop s = мир.остановки[i];
                if (s == null || s.road == null) continue;
                DoublePoint p = s.road.НайтиКоординаты(s.distance, 0.0);
                double d = (p - cp).Modulus;
                if (d < best) { best = d; idx = i; }
            }
            if (idx >= 0) Stops_Box.SelectedIndex = idx;
        }

        private void TrySelectSvetoforAtCursor()
        {
            if (мир == null || мир.светофорныеСистемы == null) return;

            DoublePoint cp = cursor_pos;
            double best = 20.0;
            int sysIdx = -1, elemIdx = -1;

            for (int si = 0; si < мир.светофорныеСистемы.Length; si++)
            {
                var sys = мир.светофорныеСистемы[si];
                if (sys == null) continue;

                if (sys.светофоры != null)
                {
                    for (int ei = 0; ei < sys.светофоры.Count; ei++)
                    {
                        var s = sys.светофоры[ei];
                        if (s == null) continue;                          // <-- только null-проверка для ссылки

                        // Положение — struct, поэтому никакой проверки на null быть не может.
                        // Если координаты ещё не заданы (дороги нет) — просто пропускаем.
                        if (s.положение.Дорога == null) continue;

                        DoublePoint p = s.положение.Координаты.XZPoint;
                        double d = (p - cp).Modulus;
                        if (d < best) { best = d; sysIdx = si; elemIdx = ei; }
                    }
                }
                if (sys.светофорные_сигналы != null)
                {
                    for (int ei = 0; ei < sys.светофорные_сигналы.Count; ei++)
                    {
                        var s = sys.светофорные_сигналы[ei];
                        if (s == null || s.дорога == null) continue;
                        DoublePoint p = s.дорога.НайтиКоординаты(s.расстояние, 0.0);
                        double d = (p - cp).Modulus;
                        if (d < best) { best = d; sysIdx = si; elemIdx = sys.светофоры.Count + ei; }
                    }
                }
            }
            if (sysIdx >= 0)
            {
                Svetofor_Box.SelectedIndex = sysIdx;
                if (elemIdx >= 0 && elemIdx < Svetofor_Element_Box.Items.Count)
                    Svetofor_Element_Box.SelectedIndex = elemIdx;
            }
        }

        private void TrySelectSignalAtCursor()
        {
            if (мир == null || мир.сигнальныеСистемы == null) return;

            DoublePoint cp = cursor_pos;
            double best = 20.0;
            int sysIdx = -1, elemIdx = -1;

            for (int si = 0; si < мир.сигнальныеСистемы.Length; si++)
            {
                var sys = мир.сигнальныеСистемы[si];
                if (sys == null) continue;

                if (sys.vsignals != null)
                {
                    for (int ei = 0; ei < sys.vsignals.Count; ei++)
                    {
                        var s = sys.vsignals[ei];
                        if (s == null || s.road == null) continue;
                        DoublePoint p = s.road.НайтиКоординаты(s.положение.расстояние, 0.0);
                        double d = (p - cp).Modulus;
                        if (d < best) { best = d; sysIdx = si; elemIdx = ei; }
                    }
                }
                if (sys.элементы != null)
                {
                    for (int ei = 0; ei < sys.элементы.Count; ei++)
                    {
                        var c = sys.элементы[ei];
                        if (c == null || c.дорога == null) continue;
                        DoublePoint p = c.дорога.НайтиКоординаты(c.расстояние, 0.0);
                        double d = (p - cp).Modulus;
                        if (d < best) { best = d; sysIdx = si; elemIdx = sys.vsignals.Count + ei; }
                    }
                }
            }
            if (sysIdx >= 0)
            {
                Signals_Box.SelectedIndex = sysIdx;
                if (elemIdx >= 0 && elemIdx < Signals_Element_Box.Items.Count)
                    Signals_Element_Box.SelectedIndex = elemIdx;
            }
        }

        private void UpdateStatusBar()
		{
            // Двойная буферизация: без WM_SETREDRAW каждый SetText вызывает
            // перерисовку панели — отсюда мерцание.
            bool buffered = statusBar != null && statusBar.IsHandleCreated;
            if (buffered) SendMessage(statusBar.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);

            try
            {
                // Координаты курсора — тоже под буферизацией, чтобы не мерцало.
                DoublePoint cp = cursor_pos;
                Cursor_x_Status.Text = "x: " + (cp.x / 1000.0).ToString("0.000") + " км";
                Cursor_y_Status.Text = "y: " + (cp.y / 1000.0).ToString("0.000") + " км";
                Coord_x1_Status.Text = "";
			Coord_y1_Status.Text = "";
			Angle1_Status.Text = "";
			Coord_x2_Status.Text = "";
			Coord_y2_Status.Text = "";
			Radius_Status.Text = "";
			Angle_Status.Text = "";
			Angle2_Status.Text = "";
			Length_Status.Text = "";
			Wide0_Status.Text = "";
			Wide1_Status.Text = "";
			Height0_Status.Text = "";
			Height1_Status.Text = "";
			Maschtab.Text = "масштаб: " + MyDirect3D.масштаб.ToString("0.0");
			if (строящаяся_дорога != null)
			{
				double num = строящаяся_дорога.концы[0].x / 1000.0;
				Coord_x1_Status.Text = "x: " + num.ToString("0.000") + " км";
				num = строящаяся_дорога.концы[0].y / 1000.0;
				Coord_y1_Status.Text = "y: " + num.ToString("0.000") + " км";
				num = строящаяся_дорога.направления[0] * 180.0 / Math.PI;
				Angle1_Status.Text = num.ToString("0") + "°";
				num = строящаяся_дорога.концы[1].x / 1000.0;
				Coord_x2_Status.Text = "x: " + num.ToString("0.000") + " км";
				num = строящаяся_дорога.концы[1].y / 1000.0;
				Coord_y2_Status.Text = "y: " + num.ToString("0.000") + " км";
				num = строящаяся_дорога.направления[1] * 180.0 / Math.PI;
				Angle2_Status.Text = num.ToString("0") + "°";
				Length_Status.Text = "l: " + строящаяся_дорога.Длина.ToString("0.0") + " м";
				Wide0_Status.Text = "w1: " + строящаяся_дорога.ширина[0].ToString("0.0") + " м";
				Wide1_Status.Text = "w2: " + строящаяся_дорога.ширина[1].ToString("0.0") + " м";
				Height0_Status.Text = "h1: " + строящаяся_дорога.высота[0].ToString("0.0") + " м";
				Height1_Status.Text = "h2: " + строящаяся_дорога.высота[1].ToString("0.0") + " м";
				if (строящаяся_дорога.кривая)
				{
					Radius_Status.Text = "r: " + строящаяся_дорога.Радиус.ToString("0.0") + " м";
					num = (строящаяся_дорога.структура.угол0 + строящаяся_дорога.структура.угол1) * 180.0 / Math.PI;
					Angle_Status.Text = num.ToString("0") + "°";
				}
			}
			else if (строящиеся_провода != null)
			{
				double num = строящиеся_провода.концы[0].x / 1000.0;
				Coord_x1_Status.Text = "x: " + num.ToString("0.000") + " км";
				num = строящиеся_провода.концы[0].y / 1000.0;
				Coord_y1_Status.Text = "y: " + num.ToString("0.000") + " км";
				num = строящиеся_провода.направление * 180.0 / Math.PI;
				Angle1_Status.Text = num.ToString("0") + "°";
				num = строящиеся_провода.концы[1].x / 1000.0;
				Coord_x2_Status.Text = "x: " + num.ToString("0.000") + " км";
				num = строящиеся_провода.концы[1].y / 1000.0;
				Coord_y2_Status.Text = "y: " + num.ToString("0.000") + " км";
				num = (строящиеся_провода.направление + 2.0 * (строящиеся_провода.направления[1] - строящиеся_провода.направление)) * 180.0 / Math.PI;
				Angle2_Status.Text = num.ToString("0") + "°";
				DoublePoint doublePoint = строящиеся_провода.концы[1] - строящиеся_провода.концы[0];
				Length_Status.Text = "l: " + doublePoint.Modulus.ToString("0.0") + " м";
				Height0_Status.Text = "h1: " + строящиеся_провода.высота[0].ToString("0.0") + " м";
				Height1_Status.Text = "h2: " + строящиеся_провода.высота[1].ToString("0.0") + " м";
				Angle_Status.Text = (2.0 * (строящиеся_провода.направления[1] - строящиеся_провода.направление) * 180.0 / Math.PI).ToString("0") + "°";
			}
            else if (Stops_Button.Pushed)
            {
                double num = 11.0;
                if (строящаяся_остановка != null)
                {
                    Length_Status.Text = "d: " + строящаяся_остановка.distance.ToString("0.0") + " м";
                    num = строящаяся_остановка.distance;
                }
                else if (Stops_Box.SelectedIndex >= 0
                         && Stops_Box.SelectedIndex < мир.остановки.Count)
                {
                    Length_Status.Text = "d: " + мир.остановки[Stops_Box.SelectedIndex].distance.ToString("0.0") + " м";
                    num = мир.остановки[Stops_Box.SelectedIndex].distance;
                }
                if (num < 10.0) Radius_Status.Text = "critical d!";
            }
            else if (строящийся_светофор != null)
			{
				Length_Status.Text = "d: " + строящийся_светофор.положение.расстояние.ToString("0.0") + " м";
				Wide0_Status.Text = "offset:";
				Wide1_Status.Text = строящийся_светофор.положение.отклонение.ToString("0.0") + " м";
				Height0_Status.Text = "h: " + строящийся_светофор.положение.высота.ToString("0.0") + " м";
			}
			else if (строящийся_светофорный_сигнал != null)
			{
				Length_Status.Text = "d: " + строящийся_светофорный_сигнал.расстояние.ToString("0.0") + " м";
			}
			else if (строящийся_сигнал_сигнальной_системы != null)
			{
				Length_Status.Text = "d: " + строящийся_сигнал_сигнальной_системы.положение.расстояние.ToString("0.0") + " м";
				Wide0_Status.Text = "offset:";
				Wide1_Status.Text = строящийся_сигнал_сигнальной_системы.положение.отклонение.ToString("0.0") + " м";
				Height0_Status.Text = "h: " + строящийся_сигнал_сигнальной_системы.положение.высота.ToString("0.0") + " м";
			}
			else if (строящийся_элемент_сигнальной_системы != null)
			{
				Length_Status.Text = "d: " + строящийся_элемент_сигнальной_системы.расстояние.ToString("0.0") + " м";
			}
			else if (строящийся_объект != null)
			{
				Radius_Status.Text = "angle:";
				Angle_Status.Text = (строящийся_объект.angle0 * 180.0 / Math.PI).ToString("0") + "°";
				Height0_Status.Text = "h: " + строящийся_объект.height0.ToString("0.0") + " м";
			}
            }
            finally
            {
                if (buffered)
                {
                    SendMessage(statusBar.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                    statusBar.Refresh();
                }
            }
        }
	}
}