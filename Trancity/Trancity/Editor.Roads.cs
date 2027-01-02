using Common;
using Engine;
using System;

namespace Trancity
{
	public partial class Editor
	{
		private enum Стадия_стоительства
		{
			Нет,
			Второй_конец,
			Первый_конец
		}

		private class Строящиеся_провода
		{
            
            public double[] высота = new double[2];
			public DoublePoint[] конец;
			public DoublePoint[] концы = new DoublePoint[2];
			public double направление;
			public double[] направления = new double[2];
			public DoublePoint[] начало;
			public Контактный_провод[] провода;
            private bool reverseLocked;
            private bool altWasDown, ignoreAlt;
            public Контактный_провод previewSnap;
            public bool previewReverse;

            public bool ReversePreview(bool down)
            {
                if (!down) ignoreAlt = false;
                if (reverseLocked && down && !altWasDown)
                {
                    reverseLocked = false;
                    ignoreAlt = true;
                }
                altWasDown = down;
                return reverseLocked || (down && !ignoreAlt);
            }

            public void StartPreview(bool reverse, bool down)
            {
                стадия = Стадия_стоительства.Нет;
                начало = конец = null;
                previewSnap = null;
                reverseLocked = reverse;
                altWasDown = down;
                ignoreAlt = false;
            }
            public double previewStart, previewEnd;
			public Стадия_стоительства стадия;

			public Строящиеся_провода()
			{
				провода = new Контактный_провод[4];
				Create();
			}

			public virtual void Обновить()
			{
                //направление = Math.Round(направление * 36.0 / Math.PI) * Math.PI / 36.0;
                //направления[0] = Math.Round(направления[0] * 72.0 / Math.PI) * Math.PI / 72.0;
                //направления[1] = Math.Round(направления[1] * 72.0 / Math.PI) * Math.PI / 72.0;
                направление = Math.Round(направление * 1800.0 / Math.PI) * Math.PI / 1800.0;
                направления[0] = Math.Round(направления[0] * 1800.0 / Math.PI) * Math.PI / 1800.0;
                направления[1] = Math.Round(направления[1] * 1800.0 / Math.PI) * Math.PI / 1800.0;
                концы[0].Angle -= направление;
				концы[1].Angle -= направление;
				направления[0] -= направление;
				направления[1] -= направление;
				double num = Контактный_провод.расстояние_между_проводами / 2.0;
                // ★ Кламп высоты — здесь, а не в panel_MouseWheel.
                //   Так ни один внешний код (PageDown, старые обработчики и т.п.)
                //   не сможет опустить провод ниже лимита.
                double minH = -Максимальная_глубина_провода;
                for (int i = 0; i < высота.Length; i++)
                    if (высота[i] < minH) высота[i] = minH;
                провода[0].начало.x = концы[0].x + num * Math.Tan(направления[0]);
				провода[0].начало.y = концы[0].y - num;
				провода[1].начало.x = концы[0].x - num * Math.Tan(направления[0]);
				провода[1].начало.y = концы[0].y + num;
				провода[0].конец.x = концы[1].x + num * Math.Tan(направления[1]);
				провода[0].конец.y = концы[1].y - num;
				провода[1].конец.x = концы[1].x - num * Math.Tan(направления[1]);
				провода[1].конец.y = концы[1].y + num;
				if (стадия == Стадия_стоительства.Первый_конец)
				{
					провода[2].начало = провода[0].начало - new DoublePoint(2.0 * направления[0]) * 20.0;
					провода[2].конец = провода[0].начало;
					провода[3].начало = провода[1].начало - new DoublePoint(2.0 * направления[0]) * 20.0;
					провода[3].конец = провода[1].начало;
				}
				else
				{
					провода[2].начало = провода[0].конец;
					провода[2].конец = провода[0].конец + new DoublePoint(2.0 * направления[1]) * 20.0;
					провода[3].начало = провода[1].конец;
					провода[3].конец = провода[1].конец + new DoublePoint(2.0 * направления[1]) * 20.0;
				}
				провода[0].высота[0] = высота[0];
				провода[0].высота[1] = высота[1];
				провода[1].высота[0] = высота[0];
				провода[1].высота[1] = высота[1];
				провода[2].высота[0] = высота[1];
				провода[2].высота[1] = высота[1];
				провода[3].высота[0] = высота[1];
				провода[3].высота[1] = высота[1];
				провода[0].начало.Angle += направление;
				провода[0].конец.Angle += направление;
				провода[1].начало.Angle += направление;
				провода[1].конец.Angle += направление;
				провода[2].начало.Angle += направление;
				провода[2].конец.Angle += направление;
				провода[3].начало.Angle += направление;
				провода[3].конец.Angle += направление;
				концы[0].Angle += направление;
				концы[1].Angle += направление;
				направления[0] += направление;
				направления[1] += направление;
				if (начало != null)
				{
					провода[0].начало = начало[0];
					провода[1].начало = начало[1];
				}
				if (конец != null)
				{
					провода[0].конец = конец[0];
					провода[1].конец = конец[1];
				}
			}

			protected virtual void Create()
			{
				for (int i = 0; i < провода.Length; i++)
				{
					провода[i] = new Контактный_провод(0.0, 0.0, 20.0, 0.0, i % 2 == 0);
					провода[i].CreateMesh();
					провода[i].color = ((i < 2) ? 255 : 4144959);
				}
			}
		}

		private class Строящиеся_трамвайные_провода : Строящиеся_провода
		{
			public bool flag;

			public Строящиеся_трамвайные_провода()
			{
				провода = new Контактный_провод[2];
				Create();
			}

			public override void Обновить()
			{
                //направление = Math.Round(направление * 36.0 / Math.PI) * Math.PI / 36.0;
                //направления[0] = Math.Round(направления[0] * 72.0 / Math.PI) * Math.PI / 72.0;
                //направления[1] = Math.Round(направления[1] * 72.0 / Math.PI) * Math.PI / 72.0;
                направление = Math.Round(направление * 1800.0 / Math.PI) * Math.PI / 1800.0;
                направления[0] = Math.Round(направления[0] * 1800.0 / Math.PI) * Math.PI / 1800.0;
                направления[1] = Math.Round(направления[1] * 1800.0 / Math.PI) * Math.PI / 1800.0;
                концы[0].Angle -= направление;
				концы[1].Angle -= направление;
				направления[0] -= направление;
				направления[1] -= направление;
                double minH = -Максимальная_глубина_провода;
                for (int i = 0; i < высота.Length; i++)
                    if (высота[i] < minH) высота[i] = minH;
                провода[0].начало.x = концы[0].x;
				провода[0].начало.y = концы[0].y;
				провода[1].начало.x = концы[0].x;
				провода[1].начало.y = концы[0].y;
				провода[0].конец.x = концы[1].x;
				провода[0].конец.y = концы[1].y;
				провода[1].конец.x = концы[1].x;
				провода[1].конец.y = концы[1].y;
				if (стадия == Стадия_стоительства.Первый_конец)
				{
					провода[1].начало = провода[0].начало - new DoublePoint(2.0 * направления[0]) * 20.0;
					провода[1].конец = провода[0].начало;
				}
				else
				{
					провода[1].начало = провода[0].конец;
					провода[1].конец = провода[0].конец + new DoublePoint(2.0 * направления[1]) * 20.0;
				}
				провода[0].высота[0] = высота[0];
				провода[0].высота[1] = высота[1];
				провода[1].высота[0] = высота[1];
				провода[1].высота[1] = высота[1];
				провода[0].начало.Angle += направление;
				провода[0].конец.Angle += направление;
				провода[1].начало.Angle += направление;
				провода[1].конец.Angle += направление;
				концы[0].Angle += направление;
				концы[1].Angle += направление;
				направления[0] += направление;
				направления[1] += направление;
				if (начало != null)
				{
					провода[0].начало = начало[0];
				}
				if (конец != null)
				{
					провода[0].конец = конец[0];
				}
			}

			protected override void Create()
			{
				for (int i = 0; i < провода.Length; i++)
				{
					провода[i] = new Трамвайный_контактный_провод(0.0, 0.0, 20.0, 0.0);
					провода[i].CreateMesh();
					провода[i].color = ((i < 1) ? 255 : 4144959);
				}
			}
		}

		public Road строящаяся_дорога1
		{
			get
			{
				if (строящаяся_дорога == null) return null;
				try
				{
                    if (строящаяся_дорога.кривая)
                        строящаяся_дорога.ОбновитьСтруктуру();
                    double num = строящаяся_дорога.ширина[0];
					double num2 = строящаяся_дорога.ширина[1];
					DoublePoint doublePoint = строящаяся_дорога.НайтиКоординаты(0.0, 0.0 - num);
					DoublePoint doublePoint2 = строящаяся_дорога.НайтиКоординаты(строящаяся_дорога.Длина, 0.0 - num2);
					double num3 = строящаяся_дорога.направления[0];
					double num4 = строящаяся_дорога.направления[1];
					Road road = ((!(строящаяся_дорога is Рельс)) ? new Road(doublePoint.x, doublePoint.y, doublePoint2.x, doublePoint2.y, num3, num4, num, num2) : (Road)new Рельс(doublePoint.x, doublePoint.y, doublePoint2.x, doublePoint2.y, num3, num4));
					road.высота[0] = строящаяся_дорога.высота[0];
					road.высота[1] = строящаяся_дорога.высота[1];
					road.кривая = строящаяся_дорога.кривая;
                    road.ОбновитьСтруктуру();
                    road.ОбновитьСледующиеДороги(мир.ВсеДороги);
					road.name = строящаяся_дорога.name;
					road.CreateMesh();
					if (строящаяся_дорога.Color == 255) road.Color = 16711680;
					return road;
				}
				catch { return null; }
			}
		}

		public Road строящаяся_дорога2
		{
			get
			{
				if (строящаяся_дорога == null) return null;
				try
				{
                    if (строящаяся_дорога.кривая)
                        строящаяся_дорога.ОбновитьСтруктуру();
                    double num = строящаяся_дорога.ширина[0];
					double num2 = строящаяся_дорога.ширина[1];
					DoublePoint doublePoint = строящаяся_дорога.НайтиКоординаты(0.0, -2.0 * num);
					DoublePoint doublePoint2 = строящаяся_дорога.НайтиКоординаты(строящаяся_дорога.Длина, -2.0 * num2);
					double num3 = строящаяся_дорога.направления[0];
					double num4 = строящаяся_дорога.направления[1];
					Road road = ((!(строящаяся_дорога is Рельс)) ? new Road(doublePoint.x, doublePoint.y, doublePoint2.x, doublePoint2.y, num3, num4, num, num2) : (Road)new Рельс(doublePoint.x, doublePoint.y, doublePoint2.x, doublePoint2.y, num3, num4));
					road.высота[0] = строящаяся_дорога.высота[0];
					road.высота[1] = строящаяся_дорога.высота[1];
					road.кривая = строящаяся_дорога.кривая;
                    road.ОбновитьСтруктуру();
                    road.ОбновитьСледующиеДороги(мир.ВсеДороги);
					road.name = строящаяся_дорога.name;
					road.CreateMesh();
					if (строящаяся_дорога.Color == 255) road.Color = 16711680;
					return road;
				}
				catch { return null; }
			}
		}

        public Road строящаяся_дорога3
        {
            get
            {
                if (строящаяся_дорога == null) return null;
                try
                {
                    if (строящаяся_дорога.кривая)
                        строящаяся_дорога.ОбновитьСтруктуру();
                    double num = строящаяся_дорога.ширина[0];
                    double num2 = строящаяся_дорога.ширина[1];
                    DoublePoint doublePoint = строящаяся_дорога.НайтиКоординаты(0.0, -3.0 * num);
                    DoublePoint doublePoint2 = строящаяся_дорога.НайтиКоординаты(строящаяся_дорога.Длина, -3.0 * num2);
                    double num3 = строящаяся_дорога.направления[0];
                    double num4 = строящаяся_дорога.направления[1];
                    Road road = ((!(строящаяся_дорога is Рельс))
                        ? new Road(doublePoint.x, doublePoint.y, doublePoint2.x, doublePoint2.y,
                                   num3, num4, num, num2)
                        : (Road)new Рельс(doublePoint.x, doublePoint.y, doublePoint2.x, doublePoint2.y,
                                          num3, num4));
                    road.высота[0] = строящаяся_дорога.высота[0];
                    road.высота[1] = строящаяся_дорога.высота[1];
                    road.кривая = строящаяся_дорога.кривая;
                    road.ОбновитьСтруктуру();
                    road.ОбновитьСледующиеДороги(мир.ВсеДороги);
                    road.name = строящаяся_дорога.name;
                    road.CreateMesh();
                    if (строящаяся_дорога.Color == 255) road.Color = 16711680;
                    return road;
                }
                catch { return null; }
            }
        }

        public Road строящаяся_обратная_дорога
        {
            get
            {
                if (строящаяся_дорога == null) return null;
                try
                {
                    if (строящаяся_дорога.кривая)
                        строящаяся_дорога.ОбновитьСтруктуру();
                    double num = строящаяся_дорога.ширина[0];
                    double num2 = строящаяся_дорога.ширина[1];
                    DoublePoint doublePoint = строящаяся_дорога.НайтиКоординаты(0.0, num);
                    DoublePoint doublePoint2 = строящаяся_дорога.НайтиКоординаты(строящаяся_дорога.Длина, num2);
                    double num3 = строящаяся_дорога.направления[0];
                    double num4 = строящаяся_дорога.направления[1];

                    Road road = ((!(строящаяся_дорога is Рельс))
    ? new Road(doublePoint2.x, doublePoint2.y, doublePoint.x, doublePoint.y,
               num4, num3, num2, num)
    : (Road)new Рельс(doublePoint2.x, doublePoint2.y, doublePoint.x, doublePoint.y,
                      num4, num3));

                    road.высота[0] = строящаяся_дорога.высота[1];
                    road.высота[1] = строящаяся_дорога.высота[0];
                    road.кривая = строящаяся_дорога.кривая;
                    road.ОбновитьСтруктуру();
                    road.ОбновитьСледующиеДороги(мир.ВсеДороги);
                    road.name = строящаяся_дорога.name;
                    road.CreateMesh();
                    if (строящаяся_дорога.Color == 255) road.Color = 16776960;
                    return road;
                }
                catch { return null; }
            }
        }

        public Road строящаяся_обратная_дорога1
        {
            get
            {
                if (строящаяся_дорога == null) return null;
                try
                {
                    if (строящаяся_дорога.кривая)
                        строящаяся_дорога.ОбновитьСтруктуру();
                    double num = строящаяся_дорога.ширина[0];
                    double num2 = строящаяся_дорога.ширина[1];
                    DoublePoint doublePoint = строящаяся_дорога.НайтиКоординаты(0.0, 2.0 * num);
                    DoublePoint doublePoint2 = строящаяся_дорога.НайтиКоординаты(строящаяся_дорога.Длина, 2.0 * num2);
                    double num3 = строящаяся_дорога.направления[0];
                    double num4 = строящаяся_дорога.направления[1];

                    Road road = ((!(строящаяся_дорога is Рельс))
    ? new Road(doublePoint2.x, doublePoint2.y, doublePoint.x, doublePoint.y,
               num4, num3, num2, num)
    : (Road)new Рельс(doublePoint2.x, doublePoint2.y, doublePoint.x, doublePoint.y,
                      num4, num3));

                    road.высота[0] = строящаяся_дорога.высота[1];
                    road.высота[1] = строящаяся_дорога.высота[0];
                    road.кривая = строящаяся_дорога.кривая;
                    road.ОбновитьСтруктуру();
                    road.ОбновитьСледующиеДороги(мир.ВсеДороги);
                    road.name = строящаяся_дорога.name;
                    road.CreateMesh();
                    if (строящаяся_дорога.Color == 255) road.Color = 16776960;
                    return road;
                }
                catch { return null; }
            }
        }

        public Road строящаяся_обратная_дорога2
        {
            get
            {
                if (строящаяся_дорога == null) return null;
                try
                {
                    if (строящаяся_дорога.кривая)
                        строящаяся_дорога.ОбновитьСтруктуру();
                    double num = строящаяся_дорога.ширина[0];
                    double num2 = строящаяся_дорога.ширина[1];
                    DoublePoint doublePoint = строящаяся_дорога.НайтиКоординаты(0.0, 3.0 * num);
                    DoublePoint doublePoint2 = строящаяся_дорога.НайтиКоординаты(строящаяся_дорога.Длина, 3.0 * num2);
                    double num3 = строящаяся_дорога.направления[0];
                    double num4 = строящаяся_дорога.направления[1];

                    Road road = ((!(строящаяся_дорога is Рельс))
    ? new Road(doublePoint2.x, doublePoint2.y, doublePoint.x, doublePoint.y,
               num4, num3, num2, num)
    : (Road)new Рельс(doublePoint2.x, doublePoint2.y, doublePoint.x, doublePoint.y,
                      num4, num3));

                    road.высота[0] = строящаяся_дорога.высота[1];
                    road.высота[1] = строящаяся_дорога.высота[0];
                    road.кривая = строящаяся_дорога.кривая;
                    road.ОбновитьСтруктуру();
                    road.ОбновитьСледующиеДороги(мир.ВсеДороги);
                    road.name = строящаяся_дорога.name;
                    road.CreateMesh();
                    if (строящаяся_дорога.Color == 255) road.Color = 16776960;
                    return road;
                }
                catch { return null; }
            }
        }
    }
}