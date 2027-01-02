namespace Trancity
{
	public class Светофорный_сигнал
	{
        internal Светофорная_система SystemOwner;

        internal double StopPosition(Road approach)
        {
            double line = расстояние;
            if (SystemOwner == null) return line;
            foreach (var light in SystemOwner.светофоры)
            {
                if (light == null) continue;
                var point = light.положение;
                double along = point.расстояние;
                if (point.Дорога != approach)
                {
                    if (point.Дорога == null || point.Дорога.следующиеДороги == null ||
                        System.Array.IndexOf(point.Дорога.следующиеДороги, approach) < 0) continue;
                    along -= point.Дорога.Длина;
                }
                // Не переносим стоп-линию к светофору другого перекрёстка.
                if (along <= расстояние && along >= расстояние - 15)
                    line = System.Math.Min(line, along);
            }
            return line;
        }
        private Road froad;

		public double расстояние;

		public Сигналы сигнал;

		public Road дорога
		{
			get
			{
				return froad;
			}
			set
			{
				if (froad != null)
				{
					froad.objects.Remove(this);
				}
				froad = value;
				if (value != null)
				{
					froad.objects.Add(this);
				}
			}
		}

		public Светофорный_сигнал(Road дорога, double расстояние)
		{
			this.дорога = дорога;
			this.расстояние = расстояние;
		}
	}
}
