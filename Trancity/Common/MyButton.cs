using SlimDX;
using SlimDX.Direct3D9;
using SlimDX.DirectInput;
using System;
using System.Drawing;

namespace Common
{
	public class MyButton : MyControl
	{
		public enum PageLink { None, Previous, Next, Menu }
        private readonly PageLink link;
        private static readonly Color4 LinkText = new Color4(Color.FromArgb(142, 216, 255));
        private static readonly Color4 MenuText = new Color4(Color.FromArgb(255, 190, 96));
        private static readonly Color4 MenuFocus = new Color4(Color.FromArgb(255, 224, 161));
        private static readonly Color4 LinkFocus = new Color4(Color.FromArgb(255, 222, 113));

        public string text;

		public bool selected;

		public int x;

		public int y;

		private static readonly SlimDX.Direct3D9.Font[] fonts = new SlimDX.Direct3D9.Font[2];
        internal static void ReleaseFonts()
        {
            for (int i = 0; i < fonts.Length; i++)
            {
                fonts[i]?.Dispose();
                fonts[i] = null;
            }
        }

        private SlimDX.Direct3D9.Font font
        {
            get
            {
                bool navigation = link != PageLink.None;
                int index = navigation ? 1 : 0;
                if (fonts[index] == null)
                {
                    using (var face = new System.Drawing.Font("Verdana", navigation ? 20f : 30f,
                        navigation ? FontStyle.Bold : FontStyle.Regular))
                        fonts[index] = new SlimDX.Direct3D9.Font(MyDirect3D.device, face);
                }
                return fonts[index];
            }
        }

		private static Color4 selected_color = new Color4(Color.FromArgb(255, Color.FromArgb(16777215)));

		private static Color4 unselected_color = new Color4(Color.FromArgb(255, Color.FromArgb(11316396)));

		public event EventHandler Click;

		public MyButton(string _text, int _x, int _y, EventHandler _event, PageLink pageLink = PageLink.None)
		{
			link = pageLink;
            bool navigation = link != PageLink.None;
            text = navigation ? _text.Trim(' ', '<', '>') : _text;

			x = _x;
			y = _y;
			Click += _event;
		}

		public override void Refresh()
		{
			if (selected && MyDirectInput.Key_State[Key.Return])
			{
				this.Click(null, null);
			}
		}

		internal void DrawLinkBackground()
        {
            if (link == PageLink.None || MyGUI.white_tex?.texture == null) return;
            MyGUI.DrawCSTexture(MyGUI.white_tex, x, y, 400, 40,
                new Color4(Color.FromArgb(selected ? 210 : 120, 0, 0, 0)));
        }

        public override void Draw()
        {
            if (link != PageLink.None)
            {
                bool next = link == PageLink.Next;
                bool menu = link == PageLink.Menu;
                Color4 label = menu ? (selected ? MenuFocus : MenuText) : (selected ? selected_color : LinkText);
                Color4 arrow = menu ? (selected ? selected_color : MenuText) : (selected ? LinkFocus : LinkText);
                font.DrawString(null, text, x + (next ? 14 : 46), y + 3, label);
                font.DrawString(null, next ? "›" : "‹", x + (next ? 368 : 14), y + 2, arrow);
                return;
            }
			font.DrawString(null, text, x, y, selected ? selected_color : unselected_color);
		}
	}
}
