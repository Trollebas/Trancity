using SlimDX;
using SlimDX.Direct3D9;
using SlimDX.DirectInput;
using Engine;
using System;
using System.Drawing;
using Trancity;
using System.Windows.Forms;

namespace Common
{
    public class MyMenu
    {
        private MyControlPage current_page;
        private MyControlPage settings_page;
        private readonly MyControlPage hud_page = new MyControlPage();
        private MyControlPage main_page;

        private TestTexture bg;
        private TestTexture btn_bg;

        private int _mouseX, _mouseY, _previousX, _previousY;
        private bool _lastMouseLeft = false;
        private int _lastHoldTick = 0;
        private int _hoveredIndex = -1;

        private int _settingsStartY = MyDirect3D.Window_Height / 2 - 350;
        private int _btnX = 40;
        private int _headerX = 50;
        private const int ValueLeft = 470;
        private static readonly int[] SettingsRows = { 40, 170, 300, 390, 470, 560 };
        private static readonly int[] HudRows = { 60, 120, 180, 240, 300, 400, 450 };

        private void DrawValue(string text, int row, Color color, int indent = 0)
        {
            var font = MyGUI.menu_value_font ?? MyGUI.default_font;
            font.DrawString(null, text, ValueLeft + 14 + indent, _settingsStartY + row + (MyDirect3D.Window_Width < 850 ? 8 : 6), color);
        }


        public MyMenu()
        {
            main_page = new MyControlPage();
            settings_page = new MyControlPage();

            main_page.Add(new MyButton(Localization.current_.Menu_Continue ?? "Continue", _btnX, MyDirect3D.Window_Height / 2 - 145, Continuous));
            main_page.Add(new MyButton(Localization.current_.Menu_Settings ?? "Settings", _btnX, MyDirect3D.Window_Height / 2 - 64, OpenSettings));
            main_page.Add(new MyButton(Localization.current_.Menu_Exit ?? "Exit", _btnX, MyDirect3D.Window_Height / 2 + 16, Exit));

            int sy = _settingsStartY;

            // Группа 1: Графика
            settings_page.Add(new MyButton(Localization.current_.Menu_DistPlus ?? "Draw Distance +", _btnX, sy + 40, (s, e) => GameSettings.RenderDistance += 100f));
            settings_page.Add(new MyButton(Localization.current_.Menu_DistMinus ?? "Draw Distance -", _btnX, sy + 80, (s, e) => GameSettings.RenderDistance = Math.Max(100f, GameSettings.RenderDistance - 100f)));
            settings_page.Add(new MyButton(Localization.current_.Menu_ResetDist ?? "Reset Distance", _btnX, sy + 120, (s, e) => GameSettings.RenderDistance = GameSettings.DefaultRenderDistance));

            settings_page.Add(new MyButton(Localization.current_.Menu_FovPlus ?? "FOV +", _btnX, sy + 170, (s, e) => GameSettings.FOV = Math.Min(110f, GameSettings.FOV + 5f)));
            settings_page.Add(new MyButton(Localization.current_.Menu_FovMinus ?? "FOV -", _btnX, sy + 210, (s, e) => GameSettings.FOV = Math.Max(30f, GameSettings.FOV - 5f)));
            settings_page.Add(new MyButton(Localization.current_.Menu_ResetFov ?? "Reset FOV", _btnX, sy + 250, (s, e) => GameSettings.FOV = GameSettings.DefaultFOV));

            settings_page.Add(new MyButton(Localization.current_.Menu_ToggleLOD ?? "Toggle LOD", _btnX, sy + 300, (s, e) => GameSettings.UseLOD = !GameSettings.UseLOD));

            // Группа 2: Время
            settings_page.Add(new MyButton(Localization.current_.Menu_TimePlus ?? "Time +1 Hour", _btnX, sy + 390, AddHour));
            settings_page.Add(new MyButton(Localization.current_.Menu_TimeMinus ?? "Time -1 Hour", _btnX, sy + 430, SubHour));
            settings_page.Add(new MyButton(Localization.current_.Menu_SpeedToggle ?? "Speed ×1–×5", _btnX, sy + 470, (s, e) => GameSettings.GameSpeed = GameSettings.GameSpeed >= 5f ? 1f : GameSettings.GameSpeed + 1f));

            // Группа 3: Управление
            settings_page.Add(new MyButton(Localization.current_.Menu_ExpSteering ?? "Exp. Steering", _btnX, sy + 560, (s, e) => Game.keyboard_steering_hold_mode = !Game.keyboard_steering_hold_mode));

            hud_page.Add(new MyButton(Localization.Hud("HudVehicle", "Транспорт", "Transport"), _btnX, sy + 60, (s,e) => Game.show_transport_info = !Game.show_transport_info));
            hud_page.Add(new MyButton(Localization.Hud("HudClock", "Часы", "Clock"), _btnX, sy + 120, (s,e) => Game.show_time = !Game.show_time));
            hud_page.Add(new MyButton(Localization.Hud("HudDebug", "Отладка", "Debug"), _btnX, sy + 180, (s,e) => MainForm.debug = !MainForm.debug));
            hud_page.Add(new MyButton(Localization.Hud("HudOutline", "Обводка текста", "Text outline"), _btnX, sy + 240, (s,e) => MyGUI.text_outline = !MyGUI.text_outline));
            hud_page.Add(new MyButton(Localization.Hud("HudServer", "Сервер", "Server"), _btnX, sy + 300, (s,e) => Game.show_server_info = !Game.show_server_info));
            var form = MainForm.instance;
            hud_page.Add(new MyButton(Localization.current_.sound ?? "Sound", _btnX, sy + 400,
                (s,e) => form.ApplySound(form.настройки.noSound, form.настройки.soundVolume)));
            hud_page.Add(new MyButton(Localization.current_.Menu_VolumeUp ?? "Volume +", _btnX, sy + 450,
                (s,e) => form.ApplySound(!form.настройки.noSound, form.настройки.soundVolume + 1)));
            hud_page.Add(new MyButton(Localization.current_.Menu_VolumeDown ?? "Volume -", _btnX, sy + 500,
                (s,e) => form.ApplySound(!form.настройки.noSound, form.настройки.soundVolume - 1)));
            hud_page.Add(new MyButton(Localization.current_.Menu_VolumeReset ?? "Reset to 80%", _btnX, sy + 550,
                (s,e) => form.ApplySound(!form.настройки.noSound, 80)));

            // Общий нижний блок обеих страниц. На низких экранах сокращаем отступы.
            int menuY = Math.Min(sy + 695, MyDirect3D.Window_Height - 55);
            int linkY = Math.Min(sy + 630, menuY - 50);
            settings_page.Add(new MyButton(Localization.Hud("HudSettings", "HUD и звук", "HUD and sound"),
                _btnX, linkY, (s,e) => SelectPage(hud_page), MyButton.PageLink.Next));
            hud_page.Add(new MyButton(Localization.Hud("HudBack", "Графика и игра", "Graphics and game"),
                _btnX, linkY, (s,e) => SelectPage(settings_page), MyButton.PageLink.Previous));
            foreach (var page in new[] { settings_page, hud_page })
                page.Add(new MyButton(Localization.current_.Menu_Back ?? "Back to menu", _btnX, menuY, CloseSettings, MyButton.PageLink.Menu));

            current_page = main_page;

            btn_bg = new TestTexture("buttons_background.png");
            bg = new TestTexture("menu_background.png");
        }

        public void Draw()
        {
            MyDirect3D.Alpha = true;
            MyGUI.sprite.Begin(SpriteFlags.None);
            MyGUI.DrawFSTexture(bg, 0, 0, vhscale: false, new Color4(Color.FromArgb(255, Color.FromArgb(16777215))));
            MyGUI.DrawCSTexture(btn_bg, 0, 0, current_page == main_page ? 400 : 480, MyDirect3D.Window_Height, new Color4(Color.FromArgb(255, Color.FromArgb(16777215))));
            foreach (MyButton button in current_page.childs) button.DrawLinkBackground();
            if (current_page != main_page && MyGUI.white_tex?.texture != null)
            {
                bool hud = current_page == hud_page;
                int width = Math.Min(hud ? 255 : 365, MyDirect3D.Window_Width - ValueLeft - 8);
                foreach (int row in hud ? HudRows : SettingsRows)
                    MyGUI.DrawCSTexture(MyGUI.white_tex, ValueLeft, _settingsStartY + row, Math.Max(1, width), 40,
                        new Color4(Color.FromArgb(188, 0, 0, 0)));
            }
            MyGUI.sprite.End();

            // Отрисовка кнопок (теперь они будут подсвечиваться белым благодаря selectedpos)
            current_page.Draw();

            var fontBig = MyGUI.default_font;
            var fontSmall = MyGUI.default_font_small != null ? MyGUI.default_font_small : MyGUI.default_font;

            if (current_page == settings_page && fontBig != null)
            {
                int sy = _settingsStartY;

                // --- Группа 1: Графика ---
                fontBig.DrawString(null, Localization.current_.Menu_Graphics ?? "GRAPHICS", _headerX, sy, Color.Yellow);
                DrawValue((Localization.current_.Menu_DistLabel ?? "Dist:") + " " + GameSettings.RenderDistance + Localization.Ui("MeterUnit", " м", " m"), SettingsRows[0], Color.White);
                DrawValue((Localization.current_.Menu_FovLabel ?? "FOV:") + " " + GameSettings.FOV.ToString("0.0") + "°", SettingsRows[1], Color.White);

                string lodText = GameSettings.UseLOD ? (Localization.current_.Menu_LodOn ?? "ON") : (Localization.current_.Menu_LodOff ?? "OFF");
                DrawValue((Localization.current_.Menu_LodLabel ?? "LOD:") + " " + lodText, SettingsRows[2], Color.White);

                // --- Группа 2: Время ---
                fontBig.DrawString(null, Localization.current_.Menu_TimeSpeed ?? "TIME & SPEED", _headerX, sy + 357, Color.Yellow);

                var world = MainForm.instance != null ? MainForm.instance._игра.мир : null;
                if (world != null)
                {
                    string currentTimeStr = ConvertTime.TimeFromSeconds(world.time % 86400.0);
                    DrawValue((Localization.current_.Menu_CurrentTime ?? "Current Time:").TrimEnd() + " " + currentTimeStr, SettingsRows[3], Color.LightGreen);
                }
                DrawValue((Localization.current_.Menu_SpeedLabel ?? "Speed: ").TrimEnd() + " " + GameSettings.GameSpeed + "x", SettingsRows[4], Color.White);

                // --- Группа 3: Управление ---
                fontBig.DrawString(null, Localization.current_.Menu_Controls ?? "CONTROLS", _headerX, sy + 533, Color.Yellow);
                string steerText = Game.keyboard_steering_hold_mode ? (Localization.current_.Menu_SteerOn ?? "ON") : (Localization.current_.Menu_SteerOff ?? "OFF");
                DrawValue((Localization.current_.Menu_ExpSteerLabel ?? "Exp. Steer:") + " " + steerText, SettingsRows[5], Color.White);
            }

            // Отрисовка нашего красного курсора
            if (current_page == hud_page && fontBig != null)
            {
                fontBig.DrawString(null, Localization.Hud("HudTitle", "HUD", "HUD"), _headerX, _settingsStartY, Color.Yellow);
                var audio = MainForm.instance.настройки;
                fontBig.DrawString(null, (Localization.current_.sound ?? "Sound").ToUpperInvariant(), _headerX, _settingsStartY + 368, Color.Yellow);
                string soundState = audio.noSound ? Localization.Hud("HudOff", "ВЫКЛ", "OFF") : Localization.Hud("HudOn", "ВКЛ", "ON");
                DrawValue(soundState, HudRows[5], audio.noSound ? Color.White : Color.LightGreen);
                DrawValue(audio.soundVolume + "%", HudRows[6], Color.White);
                bool[] values = { Game.show_transport_info, Game.show_time, MainForm.debug, MyGUI.text_outline, Game.show_server_info };
                Key[] keys = { KeyBindings.ToggleTransportHUD, KeyBindings.ToggleTimeHUD, KeyBindings.ToggleDebug, KeyBindings.ToggleTextOutline, Key.F5 };
                for (int i = 0; i < values.Length; i++)
                {
                    string state = values[i] ? Localization.Hud("HudOn", "ВКЛ", "ON") : Localization.Hud("HudOff", "ВЫКЛ", "OFF");
                    DrawValue(state, HudRows[i], values[i] ? Color.LightGreen : Color.White);
                    DrawValue("[" + keys[i] + "]", HudRows[i], Color.LightSkyBlue, 100);
                }
            }
            if (fontSmall != null)
            {
                fontSmall.DrawString(null, "X", _mouseX - 5, _mouseY - 10, Color.Red);
            }
        }

        public void Refresh()
        {
            // 1. Обновляем координаты мыши
            if (MainForm.instance != null)
            {
                Point p = MainForm.instance.PointToClient(Cursor.Position);
                _mouseX = p.X;
                _mouseY = p.Y;
            }

            // 2. Определяем, на какую кнопку наведена мышь
            _hoveredIndex = -1;
            bool inXBounds = (_mouseX >= _btnX && _mouseX <= _btnX + 400);

            if (inXBounds)
            {
                for (int i = 0; i < current_page.childs.Count; i++)
                {
                    var button = (MyButton)current_page.childs[i];
                    if (_mouseY >= button.y && _mouseY < button.y + 40) { _hoveredIndex = i; break; }
                }
            }
            if (_hoveredIndex >= 0 && (_mouseX != _previousX || _mouseY != _previousY || (Control.MouseButtons & MouseButtons.Left) != 0))
            {
                current_page.selectedpos = _hoveredIndex;
            }

            // 3. Читаем ФИЗИЧЕСКОЕ состояние ввода
            _previousX = _mouseX;
            _previousY = _mouseY;
            bool leftDown = (Control.MouseButtons & MouseButtons.Left) == MouseButtons.Left;
            bool enterDown = MyDirectInput.Key_State[Key.Return];

            // 4. Проверяем, нужно ли срабатывание (мышь наведена и нажата, ИЛИ нажат Enter)
            bool shouldTrigger = (leftDown && _hoveredIndex >= 0) || enterDown;

            bool repeat = current_page == settings_page &&
                (current_page.selectedpos == 0 || current_page.selectedpos == 1 ||
                 current_page.selectedpos == 3 || current_page.selectedpos == 4);
            repeat |= current_page == hud_page && (current_page.selectedpos == 6 || current_page.selectedpos == 7);
            bool trigger = shouldTrigger && (!_lastMouseLeft ||
                (repeat && Environment.TickCount - _lastHoldTick > 150));
            _lastMouseLeft = leftDown || enterDown;
            if (trigger) _lastHoldTick = Environment.TickCount;
            if (trigger)
            {
                MyDirectInput.Key_State[Key.Return] = true;
                // Принудительно ставим "свежее" нажатие для системы edge-detection
                MyDirectInput.Key_State.keyticks[(int)Key.Return] = 1;
            }
            else
            {
                MyDirectInput.Key_State[Key.Return] = false;
                MyDirectInput.Key_State.keyticks[(int)Key.Return] = 0;
            }

            // 6. Обработка стрелок клавиатуры
            if (MyDirectInput.Key_State[Key.UpArrow]) current_page.selectedpos--;
            if (MyDirectInput.Key_State[Key.DownArrow]) current_page.selectedpos++;

            current_page.selectedpos = (current_page.selectedpos + current_page.childs.Count) % current_page.childs.Count;
            current_page.selectedpos = Math.Abs(current_page.selectedpos);

            // 7. Вызываем обновление страницы (именно тут срабатывает кнопка)
            for (int i = 0; i < current_page.childs.Count; i++)
                ((MyButton)current_page.childs[i]).selected = i == current_page.selectedpos;
            current_page.Refresh();

            // ★ 8. ВОЗВРАЩАЕМ ФИЗИЧЕСКОЕ СОСТОЯНИЕ ENTER
            MyDirectInput.Key_State[Key.Return] = enterDown;
            MyDirectInput.Key_State.keyticks[(int)Key.Return] = 0; // Очищаем, чтобы не залипло
        }

        private void AddHour(object sender, EventArgs e)
        {
            var world = MainForm.instance != null ? MainForm.instance._игра.мир : null;
            if (world == null) return;
            world.time += 3600.0;
            if (world.time >= 97200.0) world.time -= 86400.0;
            SyncTransport(world);
        }

        private void SubHour(object sender, EventArgs e)
        {
            var world = MainForm.instance != null ? MainForm.instance._игра.мир : null;
            if (world == null) return;
            world.time -= 3600.0;
            if (world.time < 10800.0) world.time += 86400.0;
            SyncTransport(world);
        }

        private void SyncTransport(World world)
        {
            foreach (Transport t in world.транспорты)
            {
                if (t.наряд == null) continue;
                Trip trip = t.рейс;
                Road road = null;
                double dist = 0;
                bool fromPark = false;

                world.Найти_положение_наряда(t.наряд, ref trip, ref road, ref dist, ref fromPark);

                if (road != null)
                {
                    t.SetPosition(road, dist, 0.0, Double3DPoint.Zero, DoublePoint.Zero, world);
                    t.рейс = trip;
                    t.рейс_index = 0;
                    t.stopIndex = 0;
                    t.nextStop = null;
                    t.ИнициализироватьПорядокОстановок(world.time);
                }
            }
        }

        private void SelectPage(MyControlPage page)
        {
            current_page = page;
            page.selectedpos = 0;
            _lastMouseLeft = true;
        }

        private void OpenSettings(object sender, EventArgs e)
        {
            current_page = settings_page;
            current_page.selectedpos = 0;
            _lastMouseLeft = true;
        }

        private void CloseSettings(object sender, EventArgs e)
        {
            current_page = main_page;
            current_page.selectedpos = 0;
            _lastMouseLeft = true;
        }

        private void Continuous(object sender, EventArgs e) { MyDirectInput.Key_State[Key.Escape] = true; }
        private void Exit(object sender, EventArgs e) { MyDirectInput.alt_f4 = true; }
    }
}