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
        private MyControlPage main_page;

        private TestTexture bg;
        private TestTexture btn_bg;

        private int _mouseX, _mouseY;
        private bool _lastMouseLeft = false;
        private int _lastHoldTick = 0;
        private int _hoveredIndex = -1;

        private int _settingsStartY = MyDirect3D.Window_Height / 2 - 350;
        private int _btnX = 40;
        private int _headerX = 50;
        private int _valX = 400;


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
            settings_page.Add(new MyButton(Localization.current_.Menu_SpeedToggle ?? "Speed x2 / x1", _btnX, sy + 470, (s, e) => GameSettings.GameSpeed = GameSettings.GameSpeed == 1f ? 5f : 1f));

            // Группа 3: Управление
            settings_page.Add(new MyButton(Localization.current_.Menu_ExpSteering ?? "Exp. Steering", _btnX, sy + 560, (s, e) => Game.keyboard_steering_hold_mode = !Game.keyboard_steering_hold_mode));

            // Кнопка назад
            settings_page.Add(new MyButton(Localization.current_.Menu_Back ?? "Back", _btnX, sy + 630, CloseSettings));

            current_page = main_page;

            btn_bg = new TestTexture("buttons_background.png");
            bg = new TestTexture("menu_background.png");
        }

        public void Draw()
        {
            MyDirect3D.Alpha = true;
            MyGUI.sprite.Begin(SpriteFlags.None);
            MyGUI.DrawFSTexture(bg, 0, 0, vhscale: false, new Color4(Color.FromArgb(255, Color.FromArgb(16777215))));
            MyGUI.DrawCSTexture(btn_bg, 0, 0, 400, MyDirect3D.Window_Height, new Color4(Color.FromArgb(255, Color.FromArgb(16777215))));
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
                fontSmall.DrawString(null, (Localization.current_.Menu_DistLabel ?? "Dist:") + " " + GameSettings.RenderDistance + "m", _valX, sy + 60, Color.White);
                fontSmall.DrawString(null, (Localization.current_.Menu_FovLabel ?? "FOV:") + " " + GameSettings.FOV.ToString("0.0") + "°", _valX, sy + 190, Color.White);

                string lodText = GameSettings.UseLOD ? (Localization.current_.Menu_LodOn ?? "ON") : (Localization.current_.Menu_LodOff ?? "OFF");
                fontSmall.DrawString(null, (Localization.current_.Menu_LodLabel ?? "LOD:") + " " + lodText, _valX, sy + 310, Color.White);

                // --- Группа 2: Время ---
                fontBig.DrawString(null, Localization.current_.Menu_TimeSpeed ?? "TIME & SPEED", _headerX, sy + 357, Color.Yellow);

                var world = MainForm.instance != null ? MainForm.instance._игра.мир : null;
                if (world != null)
                {
                    string currentTimeStr = ConvertTime.TimeFromSeconds(world.time % 86400.0);
                    fontSmall.DrawString(null, (Localization.current_.Menu_CurrentTime ?? "Current Time:") + currentTimeStr, _valX, sy + 400, Color.LightGreen);
                }
                fontSmall.DrawString(null, (Localization.current_.Menu_SpeedLabel ?? "Speed: ") + GameSettings.GameSpeed + "x", _valX, sy + 480, Color.White);

                // --- Группа 3: Управление ---
                fontBig.DrawString(null, Localization.current_.Menu_Controls ?? "CONTROLS", _headerX, sy + 533, Color.Yellow);
                string steerText = Game.keyboard_steering_hold_mode ? (Localization.current_.Menu_SteerOn ?? "ON") : (Localization.current_.Menu_SteerOff ?? "OFF");
                fontSmall.DrawString(null, (Localization.current_.Menu_ExpSteerLabel ?? "Exp. Steer:") + " " + steerText, _valX, sy + 570, Color.White);
            }

            // Отрисовка нашего красного курсора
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
            int sy = _settingsStartY;
            bool inXBounds = (_mouseX >= _btnX && _mouseX <= _btnX + 400);

            if (current_page == settings_page)
            {
                if (_mouseY >= sy + 30 && _mouseY < sy + 70) _hoveredIndex = 0;
                else if (_mouseY >= sy + 70 && _mouseY < sy + 110) _hoveredIndex = 1;
                else if (_mouseY >= sy + 110 && _mouseY < sy + 150) _hoveredIndex = 2; // Reset Dist
                else if (_mouseY >= sy + 160 && _mouseY < sy + 200) _hoveredIndex = 3; // FOV+
                else if (_mouseY >= sy + 200 && _mouseY < sy + 240) _hoveredIndex = 4; // FOV-
                else if (_mouseY >= sy + 240 && _mouseY < sy + 280) _hoveredIndex = 5; // Reset FOV
                else if (_mouseY >= sy + 290 && _mouseY < sy + 330) _hoveredIndex = 6; // Toggle LOD
                else if (_mouseY >= sy + 380 && _mouseY < sy + 420) _hoveredIndex = 7; // Time+
                else if (_mouseY >= sy + 420 && _mouseY < sy + 460) _hoveredIndex = 8; // Time-
                else if (_mouseY >= sy + 460 && _mouseY < sy + 500) _hoveredIndex = 9; // Speed
                else if (_mouseY >= sy + 550 && _mouseY < sy + 590) _hoveredIndex = 10; // Exp Steering
                else if (_mouseY >= sy + 620 && _mouseY < sy + 660) _hoveredIndex = 11; // Back

                if (!inXBounds) _hoveredIndex = -1;
            }
            else
            {
                int cy = MyDirect3D.Window_Height / 2;
                if (_mouseY >= cy - 160 && _mouseY <= cy - 110) _hoveredIndex = 0;
                else if (_mouseY >= cy - 80 && _mouseY <= cy - 30) _hoveredIndex = 1;
                else if (_mouseY >= cy && _mouseY <= cy + 50) _hoveredIndex = 2;

                if (!inXBounds) _hoveredIndex = -1;
            }

            if (_hoveredIndex >= 0)
            {
                current_page.selectedpos = _hoveredIndex;
            }

            // 3. Читаем ФИЗИЧЕСКОЕ состояние ввода
            bool leftDown = (Control.MouseButtons & MouseButtons.Left) == MouseButtons.Left;
            bool enterDown = MyDirectInput.Key_State[Key.Return];

            // 4. Проверяем, нужно ли срабатывание (мышь наведена и нажата, ИЛИ нажат Enter)
            bool shouldTrigger = (leftDown && _hoveredIndex >= 0) || enterDown;

            bool trigger = false;
            if (shouldTrigger)
            {
                // Срабатывает раз в 150 мс
                if (Environment.TickCount - _lastHoldTick > 150)
                {
                    _lastHoldTick = Environment.TickCount;
                    trigger = true;
                }
            }
            else
            {
                _lastHoldTick = 0;
            }

            // ★ 5. ИМИТАЦИЯ НАЖАТИЯ ДЛЯ ДВИЖКА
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

            current_page.selectedpos %= current_page.childs.Count;
            current_page.selectedpos = Math.Abs(current_page.selectedpos);

            // 7. Вызываем обновление страницы (именно тут срабатывает кнопка)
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
                    t.ИнициализироватьПорядокОстановок();
                }
            }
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