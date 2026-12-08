using System.Collections.Generic;

namespace Trancity
{
	public class Светофорная_система
	{
		public double время_зелёного;

		public double время_переключения_на_зелёный;

		public double начало_работы;

		public double окончание_работы;

		public List<Светофорный_сигнал> светофорные_сигналы = new List<Светофорный_сигнал>();

		public List<Светофор> светофоры = new List<Светофор>();

		public double цикл = 1.0;

		private bool green;

		private bool yellow;

		private bool red;

		public void CreateMesh()
		{
			foreach (Светофор item in светофоры)
			{
				item.CreateMesh();
			}
		}

		public void Render()
		{
			foreach (Светофор item in светофоры)
			{
				item.Custom_render(green, yellow, red);
			}
		}

        public void Обновить(World мир)
        {
            green = false;
            yellow = false;
            red = false;
            Сигналы сигнал = Сигналы.Нет;

            // ★ Если окно не задано вообще (0/0) или задано как 0/86400 —
            //   подставляем стандартное 03:00–27:00. Раньше при 0/0 система
            //   всегда считалась «вне окна», и светофоры гасли навсегда.
            double beg = начало_работы;
            double end = окончание_работы;
            if (beg <= 0.0 && end <= 0.0)
            {
                beg = 10800.0;
                end = 97200.0;
            }
            else if (beg == 0.0 && end == 86400.0)
            {
                beg = 10800.0;
                end = 97200.0;
            }

            // Нормализуем время (оно может быть «следующие сутки»).
            double t = мир.time % 172800.0;

            if (t < beg || t >= end)
            {
                // Ночной режим — мигающий жёлтый. НЕ оставляем Сигналы.Нет,
                // иначе автопилот проедет «на пустой сигнал».
                yellow = (t % 1.0) < 0.5;
                сигнал = yellow ? Сигналы.Жёлтый : Сигналы.Нет;
            }
            else
            {
                double num = (t - beg - время_переключения_на_зелёный) % цикл;
                if (num < 0) num += цикл;

                if (num < время_зелёного)
                {
                    сигнал = Сигналы.Зелёный;
                    green = num < время_зелёного - 4.0 || (num % 1.0) >= 0.5;
                }
                else if (num < время_зелёного + 2.0)
                {
                    сигнал = Сигналы.Жёлтый;
                    yellow = true;
                }
                else
                {
                    сигнал = Сигналы.Красный;
                    red = true;
                    if (num >= цикл - 2.0) yellow = true;
                }
            }

            foreach (Светофорный_сигнал item in светофорные_сигналы)
            {
                item.сигнал = сигнал;
            }
        }
    }
}
