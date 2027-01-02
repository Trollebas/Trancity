using Engine;
using SlimDX;
using SlimDX.Direct3D9;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Trancity;

namespace Common
{
	public class MyGUI
	{
		public static int load_max = 600;

		public static int load_status = -1;

        public static bool text_outline = false;   // обводка HUD-текста
        public static SlimDX.Direct3D9.Font default_font_small;
        public static SlimDX.Direct3D9.Font menu_value_font;

        public static int progress_color = 16777215;

		public static SlimDX.Direct3D9.Font default_font;

		public static SlimDX.Direct3D9.Font splash_font_big;

        public static SlimDX.Direct3D9.Font splash_font_city;

        public static SlimDX.Direct3D9.Font splash_font_status;

		public static TestTexture splash_tex;

		public static string splash_title = "";

        public static string splash_title_city = "";
        public static Sprite sprite;

		public static string status_string = "";

		public static string[] stringlist = new string[13];

		public static TestTexture white_tex;
        // ★ Цвет, взятый из white.bmp. Используется и для шкалы загрузки,
        //   и для текста статуса — чтобы они всегда совпадали.
        public static Color4 white_tex_color = new Color4(1f, 1f, 1f, 1f);

        public static void Initialize()
		{
			default_font = new SlimDX.Direct3D9.Font(MyDirect3D.device, new System.Drawing.Font("Verdana", 16f));
            using (var face = new System.Drawing.Font("Verdana", MyDirect3D.Window_Width < 850 ? 14f : 17f, FontStyle.Bold))
                menu_value_font = new SlimDX.Direct3D9.Font(MyDirect3D.device, face);
            default_font_small = new SlimDX.Direct3D9.Font(MyDirect3D.device,new System.Drawing.Font("Verdana", 11f, FontStyle.Bold));
            splash_font_city = new SlimDX.Direct3D9.Font(MyDirect3D.device, new System.Drawing.Font("Arial", 35f, FontStyle.Strikeout));
            splash_font_big = new SlimDX.Direct3D9.Font(MyDirect3D.device, new System.Drawing.Font("Verdana", 80f, FontStyle.Bold));
			splash_font_status = new SlimDX.Direct3D9.Font(MyDirect3D.device, new System.Drawing.Font("Verdana", 30f));
			sprite = new Sprite(MyDirect3D.device);
            splash_tex = new TestTexture("splash.png");
            white_tex_color = ReadTexColor("progress_color.bmp");
            white_tex = new TestTexture("progress_color.bmp");
        }

        private static string _white_tex_path = "";

        /// <summary>
        /// Создаёт Color4, выставляя поля явно. В используемой версии SlimDX
        /// конструктор Color4(r,g,b,a) читает аргументы как (A,R,G,B), поэтому
        /// безопаснее заполнять поля напрямую.
        /// </summary>
        private static Color4 RGBA(float r, float g, float b, float a)
        {
            Color4 c = new Color4();
            c.Red = r;
            c.Green = g;
            c.Blue = b;
            c.Alpha = a;
            return c;
        }

        /// <summary>
        /// Ищет white.bmp в тех же местах, что и TestTexture, читает его цвет
        /// и запоминает точный путь. Пишет путь и RGB в лог — чтобы можно было
        /// сразу увидеть, какой файл грузится на самом деле.
        /// </summary>
        private static Color4 ReadTexColor(string filename)
        {
            // ★ Ищем в тех же местах, где мог бы искать TestTexture.
            string[] candidates = new string[]
            {
        filename,                                                  // как передали
        System.IO.Path.Combine("Data", filename),                  // cwd\Data
        System.IO.Path.Combine(Application.StartupPath, filename), // exe\filename
        System.IO.Path.Combine(System.IO.Path.Combine(Application.StartupPath, "Data"), filename),
            };

            string found = null;
            foreach (string c in candidates)
            {
                try { if (System.IO.File.Exists(c)) { found = c; break; } }
                catch { }
            }
            if (found == null) return RGBA(1f, 1f, 1f, 1f);

            try
            {
                using (var bmp = new System.Drawing.Bitmap(found))
                {
                    int w = bmp.Width, h = bmp.Height;
                    int r = 0, g = 0, b = 0, n = 0;
                    // усредняем 9 точек, чтобы JPEG-мусор по краям не влиял
                    for (int ix = 0; ix < 3; ix++)
                        for (int iy = 0; iy < 3; iy++)
                        {
                            int px = ix * (w - 1) / 2;
                            int py = iy * (h - 1) / 2;
                            var c = bmp.GetPixel(px, py);
                            r += c.R; g += c.G; b += c.B; n++;
                        }
                    float rf = r / (255f * n);
                    float gf = g / (255f * n);
                    float bf = b / (255f * n);
                    _white_tex_path = found;
                    return RGBA(rf, gf, bf, 1f);
                }
            }
            catch (Exception ex)
            {
                Logger.Log("MyGUI.ReadTexColor", "read fail: " + ex.Message);
                return new Color4(1f, 1f, 1f, 1f);
            }
        }

        /// <summary>
        /// Освобождает ресурсы, созданные на Device. Вызывается ПЕРЕД device.Reset,
        /// иначе Reset упадёт с D3DERR_INVALIDCALL.
        /// </summary>
        public static void ReleaseDeviceResources()
        {
            MyButton.ReleaseFonts();
            try { default_font?.Dispose(); } catch { }
            try { default_font_small?.Dispose(); } catch { }
            try { menu_value_font?.Dispose(); } catch { }
            menu_value_font = null;
            try { splash_font_big?.Dispose(); } catch { }
            try { splash_font_city?.Dispose(); } catch { }
            try { splash_font_status?.Dispose(); } catch { }
            try { sprite?.Dispose(); } catch { }
            try { splash_tex?.Dispose(); } catch { }
            try { white_tex?.Dispose(); } catch { }

            default_font = null;
            default_font_small = null;
            splash_font_big = null;
            splash_font_city = null;
            splash_font_status = null;
            sprite = null;
            splash_tex = null;
            white_tex = null;
        }

        public static void DrawSplash(Color4 color)
		{
			DrawFSTexture(splash_tex, 0, 0, vhscale: false, color);
		}

        public static void Splash()
        {
            if (MainForm.in_editor) return;
            if (MyDirect3D.device == null) return;
            Splash(16777215);
        }

        public static void Splash(int color)
        {
            if (MyDirect3D.device == null) return;

            // ★ Если окно свёрнуто или невидимо — не пытаемся рисовать сплэш.
            //   Present() на fullscreen-устройстве в свёрнутом окне блокирует
            //   поток, и загрузка встаёт намертво.
            if (MainForm.instance != null &&
                (MainForm.instance.WindowState == FormWindowState.Minimized ||
                 !MainForm.instance.Visible))
                return;

            // ★ Если устройство потеряно — тоже не рисуем и не Present'им.
            //   ТестCooperativeLevel вернёт DeviceLost/DeviceNotReset,
            //   и мы тихо выходим, чтобы не словить исключение.
            try
            {
                // TestCooperativeLevel() возвращает SlimDX.Result.
                // Сравниваем его напрямую с элементами перечисления ResultCode.
                // В некоторых версиях SlimDX у Result нет полей DeviceLost/DeviceNotReset,
                // поэтому используем ResultCode — так код компилируется везде.
                Result rc = MyDirect3D.device.TestCooperativeLevel();
                if (rc == ResultCode.DeviceLost || rc == ResultCode.DeviceNotReset)
                    return;
            }
            catch { return; }

            Color4 color2 = new Color4(color);
            MyDirect3D.device.Clear(ClearFlags.ZBuffer | ClearFlags.Target, 0, 1f, 0);
            MyDirect3D.device.BeginScene();
            sprite.Begin(SpriteFlags.None);
            DrawSplash(color2);

            // ★ Один и тот же цвет — из white.bmp — и для шкалы, и для текста статуса.
            //   Текстура white_tex уже имеет нужный цвет — рисуем её с белым
            //   множителем, чтобы цвет сохранился как есть.
            Color4 color4 = RGBA(1f, 1f, 1f, 1f);
            Color color3 = Color.FromArgb(
                255,
                (int)Math.Round(white_tex_color.Red * 255f),
                (int)Math.Round(white_tex_color.Green * 255f),
                (int)Math.Round(white_tex_color.Blue * 255f));
            if (load_status >= 0)
            {
                int num = 5;
                int num2 = 30;
                int num3 = MyDirect3D.Window_Width / 2 - load_max / 2;
                int num4 = MyDirect3D.Window_Height - 100;
                DrawCSTexture(white_tex, num3 - num, num4 - num, 2 * num + load_max, num, color4);
                DrawCSTexture(white_tex, num3 - num, num4 + num2, 2 * num + load_max, num, color4);
                DrawCSTexture(white_tex, num3 - num, num4, num, num2, color4);
                DrawCSTexture(white_tex, num3 + load_max, num4, num, num2, color4);
                if (load_status > 0)
                    DrawCSTexture(white_tex, num3, num4, load_status, num2, color4);
            }
            sprite.End();
            splash_font_big.DrawString(null, splash_title,
                new Rectangle(0, 0, MyDirect3D.Window_Width, 300),
                DrawTextFormat.VerticalCenter | DrawTextFormat.Center, Color.Black);
            splash_font_city.DrawString(null, splash_title_city,
                new Rectangle(0, 150, MyDirect3D.Window_Width, 300),
                DrawTextFormat.VerticalCenter | DrawTextFormat.Center, Color.Black);
            splash_font_status.DrawString(null, status_string,
                new Rectangle(0, MyDirect3D.Window_Height - 300, MyDirect3D.Window_Width, 250),
                DrawTextFormat.VerticalCenter | DrawTextFormat.Center, color3);
            MyDirect3D.device.EndScene();
            MyDirect3D.device.Present();
        }

        public static void DrawCSTexture(TestTexture uitex, int x, int y, int w, int h, Color4 color)
		{
			sprite.Draw(uitex.texture, new Rectangle(0, 0, w, h), null, new Vector3(x, y, 0f), color);
		}

		public static void DrawFSTexture(TestTexture uitex, int x, int y, bool vhscale, Color4 color)
		{
			float num = (float)uitex.size.Height / (float)uitex.size.Width;
			float num2 = (float)uitex.size.Height / 768f * Math.Max((float)(MyDirect3D.Window_Height - y) / (float)uitex.size.Height, (float)(MyDirect3D.Window_Width - x) / (float)uitex.size.Width);
			sprite.Transform = Matrix.Scaling(num2, num2 * num, 1f);
			sprite.Draw(uitex.texture, null, new Vector3(x, y, 0f), color);
			sprite.Transform = Matrix.Identity;
		}

		public static List<Control> FindControl(Control ctrl, string target)
		{
			List<Control> list = new List<Control>();
			if (ctrl.Name == target)
			{
				list.Add(ctrl);
			}
			foreach (Control control in ctrl.Controls)
			{
				list.AddRange(FindControl(control, target));
			}
			return list;
		}

		public static List<MenuItem> FindMenuItems(Menu menu, string target)
		{
			List<MenuItem> list = new List<MenuItem>();
			foreach (MenuItem menuItem in menu.MenuItems)
			{
				list.AddRange(FindMenuItemsPr(menuItem, target));
			}
			return list;
		}

		private static List<MenuItem> FindMenuItemsPr(MenuItem menu, string target)
		{
			List<MenuItem> list = new List<MenuItem>();
			if (menu.Name == target)
			{
				list.Add(menu);
			}
			foreach (MenuItem menuItem in menu.MenuItems)
			{
				list.AddRange(FindMenuItemsPr(menuItem, target));
			}
			return list;
		}
	}
}
