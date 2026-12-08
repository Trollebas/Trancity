using Engine;
using System;
using System.Windows.Forms;

namespace Trancity
{
	public partial class Editor
	{
        
        /// <summary>
        /// Приводит видимость всех подкнопок тулбара в соответствие
        /// с их Pushed-флагами. Вызывать в самом конце toolBar_ButtonClick
        /// и после любых программных изменений Pushed-флагов.
        /// </summary>
        private void UpdateToolBarIcons()
        {
            if (!_editorReady) return;

            // --- Рельсы и дороги ---
            bool railMode = Rail_Button.Pushed;
            bool railBuild = railMode && (Rail_Build_Direct_Button.Pushed || Rail_Build_Curve_Button.Pushed);

            Rail_Edit_Button.Visible = railMode;
            Rail_Build_Direct_Button.Visible = railMode && splines_aviable;
            Rail_Build_Curve_Button.Visible = railMode && splines_aviable;
            Road_Button.Visible = railMode && splines_aviable;

            // Попутки и встречки имеют смысл только когда выбрана прямая или кривая.
            Rail_Build_попутки_Button.Visible = railBuild && splines_aviable;
            Rail_Build_встречки_Button.Visible = railBuild && splines_aviable;

            // Подкнопки попуток видны, только когда активна сама попутки-кнопка.
            bool popMode = Rail_Build_попутки_Button.Visible && Rail_Build_попутки_Button.Pushed;
            Rail_Build_попутки1_Button.Visible = popMode;
            Rail_Build_попутки2_Button.Visible = popMode;
            Rail_Build_попутки3_Button.Visible = popMode;

            bool встречMode = Rail_Build_встречки_Button.Visible && Rail_Build_встречки_Button.Pushed;
            Rail_Build_встречки1_Button.Visible = встречMode;
            Rail_Build_встречки2_Button.Visible = встречMode;
            Rail_Build_встречки3_Button.Visible = встречMode;

            // --- Контактная сеть ---
            bool trollMode = Troll_lines_Button.Pushed;
            Troll_lines_Edit_Button.Visible = trollMode;
            Troll_lines_Draw_Button.Visible = trollMode;
            Troll_lines_Flag_Button.Visible = trollMode && Troll_lines_Draw_Button.Pushed;

            // Flag (трамвайная КС) бессмысленна без активного режима рисования.
            Troll_lines_Flag_Button.Enabled = Troll_lines_Draw_Button.Pushed;
            if (!Troll_lines_Draw_Button.Pushed) Troll_lines_Flag_Button.Pushed = false;

            // --- Парки ---
            // Показываем подкнопки парков только когда открыта панель парков
            // И в ней что-то выбрано.
            bool parkMode = Park_Button.Pushed && Park_Box.SelectedIndex >= 0;
            Park_Edit_Button.Visible = parkMode;
            Park_In_Button.Visible = parkMode;
            Park_Out_Button.Visible = parkMode;
            Park_Rails_Button.Visible = parkMode;

            // Если панель парков открыта, но парк не выбран — прячем подкнопки,
            // но возвращаем их Pushed-флаги в дефолт.
            if (Park_Button.Pushed && Park_Box.SelectedIndex < 0)
            {
                Park_Edit_Button.Pushed = true;
                Park_In_Button.Pushed = false;
                Park_Out_Button.Pushed = false;
                Park_Rails_Button.Pushed = false;
            }
        }

        /// <summary>
        /// Обработка верхних кнопок панели игры
        /// </summary>
        private void toolBar_ButtonClick(object sender, ToolBarButtonClickEventArgs e)
        {
            // --- Файловые кнопки: не трогают режимы тулбара ---
            if (e.Button == New_Button) { New_Item_Click(sender, e); return; }
            if (e.Button == Open_Button) { Open_Item_Click(sender, e); return; }
            if (e.Button == Save_Button) { Save_Item_Click(sender, e); return; }
            if (e.Button == Run_Button) { RunItemClick(sender, e); return; }

            // --- Программный вызов (например, после завершения постройки сплайна) ---
            if (e.Button == null)
            {
                UpdateToolBarIcons();
                narad_panel.Visible = Route_Button.Pushed && Route_ShowNarads_Box.Checked;

                //   автоматически создаём новое превью сплайна, если мы
                //   всё ещё в режиме постройки и предыдущий уже зафиксирован.
                if (Rail_Button.Pushed
                    && (Rail_Build_Direct_Button.Pushed || Rail_Build_Curve_Button.Pushed)
                    && строящаяся_дорога == null
                    && мир != null)
                {
                    _splineUserRotated = false;
                    DoublePoint start = _lastSplineStart;
                    if (Road_Button.Pushed)
                    {
                        строящаяся_дорога = new Road(start.x, start.y, start.x + 20.0, start.y, 0.0, прямая: true, 5.0, 5.0);
                        _activeSnap = ActiveSnapKind.None;
                        _candidateSnap = ActiveSnapKind.None;
                        строящаяся_дорога.ОбновитьСледующиеДороги(мир.Дороги);
                    }
                    else
                    {
                        строящаяся_дорога = new Рельс(start.x, start.y, start.x + 20.0, start.y, 0.0, прямой: true);
                        _activeSnap = ActiveSnapKind.None;
                        _candidateSnap = ActiveSnapKind.None;
                        строящаяся_дорога.ОбновитьСледующиеДороги(мир.Рельсы);
                    }
                    строящаяся_дорога.name = Splines_Models_Box.Text;
                    строящаяся_дорога.CreateMesh();
                    строящаяся_дорога.Color = 255;
                    edit_panel.Enabled = false;
                }
                // ★ Авто-продолжение проводов. Условие: тот же режим (не
                //   трамвай→троллейбус), то же состояние Draw, превью уже нет.
                if (Troll_lines_Button.Pushed
                    && Troll_lines_Draw_Button.Pushed
                    && строящиеся_провода == null
                    && _lastWireValid
                    && _lastWireTram == Troll_lines_Flag_Button.Pushed)
                {
                    if (Troll_lines_Flag_Button.Pushed)
                    {
                        строящиеся_провода = new Строящиеся_трамвайные_провода();
                        RegisterPendingAction(new AddTramWireAction(
                            строящиеся_провода.провода[0] as Трамвайный_контактный_провод));
                        if (строящиеся_провода is Строящиеся_трамвайные_провода tw)
                            tw.flag = true;   // направление уже известно
                    }
                    else
                    {
                        строящиеся_провода = new Строящиеся_провода();
                        RegisterPendingAction(new AddWiresAction(
                            строящиеся_провода.провода[0], строящиеся_провода.провода[1]));
                    }
                    _wireSnapActive = false;

                    строящиеся_провода.концы[0] = _lastWireStart;
                    строящиеся_провода.направление = _lastWireDir;
                    строящиеся_провода.направления[0] = _lastWireDir;
                    строящиеся_провода.направления[1] = _lastWireDir;
                    строящиеся_провода.высота[0] = _lastWireHeight;
                    строящиеся_провода.высота[1] = _lastWireHeight;

                    DoublePoint offset = new DoublePoint(20.0, 0.0);
                    DoublePoint dirVec = new DoublePoint(_lastWireDir);
                    dirVec.Multyply(ref offset);
                    строящиеся_провода.концы[1] = _lastWireStart + dirVec;

                    строящиеся_провода.Обновить();
                }
                return;
            }

            // --- Кнопки-режимы (главные кнопки на тулбаре) ---
            // Каждая при включении: открывает свою панель, гасит Edit_Button и все
            // остальные режимы. Отжать такую кнопку нельзя — клик по ней всегда
            // либо включает, либо оставляет включённой.
            ToolBarButton modeBtn = null;
            Panel modePanel = null;

            if (e.Button == Rail_Button) { modeBtn = Rail_Button; modePanel = splines_panel; }
            else if (e.Button == Troll_lines_Button) { modeBtn = Troll_lines_Button; modePanel = null; } // у проводов нет своей панели
            else if (e.Button == Stops_Button) { modeBtn = Stops_Button; modePanel = stops_panel; }
            else if (e.Button == Park_Button) { modeBtn = Park_Button; modePanel = park_panel; }
            else if (e.Button == Route_Button) { modeBtn = Route_Button; modePanel = route_panel; }
            else if (e.Button == Signals_Button) { modeBtn = Signals_Button; modePanel = signals_panel; }
            else if (e.Button == Svetofor_Button) { modeBtn = Svetofor_Button; modePanel = svetofor_panel; }
            else if (e.Button == Object_Button) { modeBtn = Object_Button; modePanel = object_panel; }

            if (modeBtn != null)
            {
                // Pushed уже инвертирован WinForms. true = только что включили.
                if (modeBtn.Pushed)
                {
                    //   отменяем все незавершённые построения и
                    //   восстанавливаем edit_panel.Enabled, чтобы смена режима
                    //   не оставляла «залипшие» превью и неактивные поля.
                    // ★ КЛЮЧЕВОЙ ФИКС: гасим подкнопки рельсов и КС, иначе их Pushed
                    //   оставшиеся true в конце обработчика снова создадут превью.
                    if (modeBtn != Rail_Button)
                    {
                        Rail_Edit_Button.Pushed = true;
                        Rail_Build_Direct_Button.Pushed = false;
                        Rail_Build_Curve_Button.Pushed = false;
                        Rail_Build_попутки_Button.Pushed = false;
                        Rail_Build_встречки_Button.Pushed = false;
                        Rail_Build_попутки1_Button.Pushed = true;
                        Rail_Build_попутки2_Button.Pushed = false;
                        Rail_Build_попутки3_Button.Pushed = false;
                        Rail_Build_встречки1_Button.Pushed = true;
                        Rail_Build_встречки2_Button.Pushed = false;
                        Rail_Build_встречки3_Button.Pushed = false;
                    }
                    if (modeBtn != Troll_lines_Button)
                    {
                        Troll_lines_Edit_Button.Pushed = true;
                        Troll_lines_Draw_Button.Pushed = false;
                        Troll_lines_Flag_Button.Pushed = false;
                    }

                    _curveAnchorSet = false;
                    if (строящаяся_дорога != null)
                    {
                        строящаяся_дорога = null;
                        строительство_дороги = Стадия_стоительства.Нет;
                    }
                    _lastWireValid = false;
                    if (строящиеся_провода != null)
                    {
                        try { ClearPendingAction(); } catch { _pendingAction = null; }
                        _wireSnapActive = false;
                        строящиеся_провода = null;
                    }
                    if (строящаяся_остановка != null)
                    {
                        if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                        строящаяся_остановка = null;
                    }
                    if (строящийся_объект != null)
                    {
                        if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                        строящийся_объект = null;
                    }
                    if (строящийся_светофор != null)
                    {
                        if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                        строящийся_светофор = null;
                    }
                    if (строящийся_светофорный_сигнал != null)
                    {
                        if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                        строящийся_светофорный_сигнал = null;
                    }
                    if (строящийся_сигнал_сигнальной_системы != null)
                    {
                        if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                        строящийся_сигнал_сигнальной_системы = null;
                    }
                    if (строящийся_элемент_сигнальной_системы != null)
                    {
                        if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; }
                        строящийся_элемент_сигнальной_системы = null;
                    }
                    edit_panel.Enabled = true;

                    if (modePanel != null)
                    {
                        SetPanelControls(modePanel);
                        edit_panel.Visible = true;
                    }
                    else
                    {
                        // У КС нет панели — правим только edit_panel.Visible.
                        edit_panel.Visible = false;
                    }

                    Edit_Button.Pushed = false;

                    if (modeBtn != Rail_Button) Rail_Button.Pushed = false;
                    if (modeBtn != Troll_lines_Button) Troll_lines_Button.Pushed = false;
                    if (modeBtn != Stops_Button) Stops_Button.Pushed = false;
                    if (modeBtn != Park_Button) Park_Button.Pushed = false;
                    if (modeBtn != Route_Button) Route_Button.Pushed = false;
                    if (modeBtn != Signals_Button) Signals_Button.Pushed = false;
                    if (modeBtn != Svetofor_Button) Svetofor_Button.Pushed = false;
                    if (modeBtn != Object_Button) Object_Button.Pushed = false;
                }
                else
                {
                    // Попытка отжать — не даём, режим всегда включён, пока активен.
                    modeBtn.Pushed = true;
                }
            }
            else if (e.Button == Edit_Button)
            {
                edit_panel.Visible = false;

                Rail_Button.Pushed = false;
                Troll_lines_Button.Pushed = false;
                Stops_Button.Pushed = false;
                Park_Button.Pushed = false;
                Route_Button.Pushed = false;
                Signals_Button.Pushed = false;
                Svetofor_Button.Pushed = false;
                Object_Button.Pushed = false;

                // --- ДОБАВИТЬ: сброс подрежимов ---
                // Рельсы
                Rail_Edit_Button.Pushed = true;
                Rail_Build_Direct_Button.Pushed = false;
                Rail_Build_Curve_Button.Pushed = false;
                Rail_Build_попутки_Button.Pushed = false;
                Rail_Build_встречки_Button.Pushed = false;
                Rail_Build_попутки1_Button.Pushed = true;
                Rail_Build_попутки2_Button.Pushed = false;
                Rail_Build_попутки3_Button.Pushed = false;
                Rail_Build_встречки1_Button.Pushed = true;
                Rail_Build_встречки2_Button.Pushed = false;
                Rail_Build_встречки3_Button.Pushed = false;

                // КС
                Troll_lines_Edit_Button.Pushed = true;
                Troll_lines_Draw_Button.Pushed = false;
                Troll_lines_Flag_Button.Pushed = false;

                // Парки
                Park_Edit_Button.Pushed = true;
                Park_In_Button.Pushed = false;
                Park_Out_Button.Pushed = false;
                Park_Rails_Button.Pushed = false;

                // Если было создано превью сплайна — тоже снести.
                //  разблокировку edit_panel делаем ВСЕГДА, а не только
                //   при наличии превью сплайна.
                edit_panel.Enabled = true;
                if (строящаяся_дорога != null)
                {
                    строящаяся_дорога = null;
                    строительство_дороги = Стадия_стоительства.Нет;
                }
                if (строящиеся_провода != null)
                {
                    try { ClearPendingAction(); } catch { _pendingAction = null; }
                    _wireSnapActive = false;
                    строящиеся_провода = null;
                }
                if (строящаяся_остановка != null) { if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; } строящаяся_остановка = null; }
                if (строящийся_объект != null) { if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; } строящийся_объект = null; }
                if (строящийся_светофор != null) { if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; } строящийся_светофор = null; }
                if (строящийся_светофорный_сигнал != null) { if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; } строящийся_светофорный_сигнал = null; }
                if (строящийся_сигнал_сигнальной_системы != null) { if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; } строящийся_сигнал_сигнальной_системы = null; }
                if (строящийся_элемент_сигнальной_системы != null) { if (_pendingAction != null) try { ClearPendingAction(); } catch { _pendingAction = null; } строящийся_элемент_сигнальной_системы = null; }

                Edit_Button.Pushed = true;
            }

            // --- Подкнопки рельс и дорог ---
            if (e.Button == Rail_Edit_Button)
            {
                Rail_Edit_Button.Pushed = true;
                Rail_Build_Direct_Button.Pushed = false;
                Rail_Build_Curve_Button.Pushed = false;
                Rail_Build_попутки_Button.Pushed = false;
                Rail_Build_встречки_Button.Pushed = false;
            }
            else if (e.Button == Rail_Build_Direct_Button)
            {
                Rail_Edit_Button.Pushed = false;
                Rail_Build_Direct_Button.Pushed = true;
                Rail_Build_Curve_Button.Pushed = false;
                Rail_Build_попутки_Button.Pushed = false;
                Rail_Build_встречки_Button.Pushed = false;
            }
            else if (e.Button == Rail_Build_Curve_Button)
            {
                Rail_Edit_Button.Pushed = false;
                Rail_Build_Direct_Button.Pushed = false;
                Rail_Build_Curve_Button.Pushed = true;
                Rail_Build_попутки_Button.Pushed = false;
                Rail_Build_встречки_Button.Pushed = false;
            }

            if (e.Button == Rail_Build_попутки1_Button)
            {
                Rail_Build_попутки1_Button.Pushed = true;
                Rail_Build_попутки2_Button.Pushed = false;
                Rail_Build_попутки3_Button.Pushed = false;
            }
            else if (e.Button == Rail_Build_попутки2_Button)
            {
                Rail_Build_попутки1_Button.Pushed = false;
                Rail_Build_попутки2_Button.Pushed = true;
                Rail_Build_попутки3_Button.Pushed = false;
            }
            else if (e.Button == Rail_Build_попутки3_Button)
            {
                Rail_Build_попутки1_Button.Pushed = false;
                Rail_Build_попутки2_Button.Pushed = false;
                Rail_Build_попутки3_Button.Pushed = true;
            }

            if (e.Button == Rail_Build_встречки1_Button)
            {
                Rail_Build_встречки1_Button.Pushed = true;
                Rail_Build_встречки2_Button.Pushed = false;
                Rail_Build_встречки3_Button.Pushed = false;
            }
            else if (e.Button == Rail_Build_встречки2_Button)
            {
                Rail_Build_встречки1_Button.Pushed = false;
                Rail_Build_встречки2_Button.Pushed = true;
                Rail_Build_встречки3_Button.Pushed = false;
            }
            else if (e.Button == Rail_Build_встречки3_Button)
            {
                Rail_Build_встречки1_Button.Pushed = false;
                Rail_Build_встречки2_Button.Pushed = false;
                Rail_Build_встречки3_Button.Pushed = true;
            }
            if (e.Button == Road_Button)
            {
                // Кнопка визуальная: она отражает текущий тип сплайна (дорога/рельс)
                // и управляется выбором модели в Splines_Models_Box, а не кликом.
                // WinForms уже инвертировал Pushed — восстанавливаем прежнее значение.
                Road_Button.Pushed = !Road_Button.Pushed;
                UpdateToolBarIcons();
            }

            // --- Создание/снос превью сплайна при переключении Direct/Curve ---
            if (Rail_Build_Direct_Button.Pushed || Rail_Build_Curve_Button.Pushed)
            {
                if (строящаяся_дорога == null)
                {
                    _splineUserRotated = false;
                    DoublePoint start = _lastSplineStart;
                    if (Road_Button.Pushed)
                    {
                        строящаяся_дорога = new Road(start.x, start.y, start.x + 20.0, start.y, 0.0, прямая: true, 5.0, 5.0);
                        _activeSnap = ActiveSnapKind.None;
                        _candidateSnap = ActiveSnapKind.None;
                        строящаяся_дорога.ОбновитьСледующиеДороги(мир.Дороги);
                    }
                    else
                    {
                        строящаяся_дорога = new Рельс(start.x, start.y, start.x + 20.0, start.y, 0.0, прямой: true);
                        _activeSnap = ActiveSnapKind.None;
                        _candidateSnap = ActiveSnapKind.None;
                        строящаяся_дорога.ОбновитьСледующиеДороги(мир.Рельсы);
                    }
                    строящаяся_дорога.name = Splines_Models_Box.Text;
                    строящаяся_дорога.CreateMesh();
                    строящаяся_дорога.Color = 255;
                    edit_panel.Enabled = false;
                }
            }
            else if (строящаяся_дорога != null)
            {
                if (строящаяся_дорога.концы != null && строящаяся_дорога.концы.Length > 0)
                    _lastSplineStart = строящаяся_дорога.концы[0];
                строящаяся_дорога = null;
                edit_panel.Enabled = true;
            }

            // --- Подкнопки КС ---
            if (e.Button == Troll_lines_Edit_Button)
            {
                Troll_lines_Edit_Button.Pushed = true;
                Troll_lines_Draw_Button.Pushed = false;
            }
            else if (e.Button == Troll_lines_Draw_Button)
            {
                Troll_lines_Edit_Button.Pushed = false;
                Troll_lines_Draw_Button.Pushed = true;
            }

            if (Troll_lines_Draw_Button.Pushed)
            {
                if (e.Button == Troll_lines_Flag_Button)
                {
                    if (!Troll_lines_Draw_Button.Pushed)
                    {
                        Troll_lines_Flag_Button.Pushed = false;
                        UpdateToolBarIcons();
                        return;
                    }
                    // иначе WinForms инвертировал Pushed — оставляем как есть.
                }
                if (строящиеся_провода == null || e.Button == Troll_lines_Flag_Button)
                {
                    if (строящиеся_провода != null) ClearPendingAction();
                    if (!Troll_lines_Flag_Button.Pushed)
                    {
                        строящиеся_провода = new Строящиеся_провода();
                        RegisterPendingAction(new AddWiresAction(строящиеся_провода.провода[0], строящиеся_провода.провода[1]));
                    }
                    else
                    {
                        строящиеся_провода = new Строящиеся_трамвайные_провода();
                        RegisterPendingAction(new AddTramWireAction(строящиеся_провода.провода[0] as Трамвайный_контактный_провод));
                    }
                }

            }
            else if (строящиеся_провода != null) { ClearPendingAction(); _wireSnapActive = false; строящиеся_провода = null; }

            // --- Подкнопки парков ---
            if (e.Button == Park_Edit_Button) { Park_Edit_Button.Pushed = true; Park_In_Button.Pushed = false; Park_Out_Button.Pushed = false; Park_Rails_Button.Pushed = false; }
            else if (e.Button == Park_In_Button) { Park_Edit_Button.Pushed = false; Park_In_Button.Pushed = true; Park_Out_Button.Pushed = false; Park_Rails_Button.Pushed = false; }
            else if (e.Button == Park_Out_Button) { Park_Edit_Button.Pushed = false; Park_In_Button.Pushed = false; Park_Out_Button.Pushed = true; Park_Rails_Button.Pushed = false; }
            else if (e.Button == Park_Rails_Button) { Park_Edit_Button.Pushed = false; Park_In_Button.Pushed = false; Park_Out_Button.Pushed = false; Park_Rails_Button.Pushed = true; }

            // --- Привести видимость и панели в согласованное состояние ---
            UpdateToolBarIcons();
            narad_panel.Visible = Route_Button.Pushed && Route_ShowNarads_Box.Checked;
            ОбновитьРаскрашенныеСплайны();
            ОбновитьРаскрашенныеПровода();
            Check_All_Splines_Boxes();
            RefreshPanelSize(this, EventArgs.Empty);
        }



        private void Editor_Load(object sender, EventArgs e)
        {

        }
    }
}