using System.Collections.Generic;

namespace Trancity
{
	public class Trip
	{
		public bool inPark;

		public int inParkIndex;

		public double время_отправления;

		public double время_прибытия;

		public Road[] pathes = new Road[0];

		public List<TripStop> tripStopList;

		public Route route;

        public string str_время_отправления
        {
            get
            {
                int total = (int)время_отправления / 60;
                int h = total / 60, m = total % 60;
                if (h >= 24) h -= 24;
                return h.ToString("00") + ":" + m.ToString("00");
            }
        }

        public string str_время_прибытия
        {
            get
            {
                int total = (int)время_прибытия / 60;
                int h = total / 60, m = total % 60;
                if (h >= 24) h -= 24;
                return h.ToString("00") + ":" + m.ToString("00");
            }
        }

        public double длина_пути
		{
			get
			{
				double num = 0.0;
				Road[] array = pathes;
				foreach (Road road in array)
				{
					num += road.Длина;
				}
				return num;
			}
		}

		public Road дорога_отправления
		{
			get
			{
				if (pathes.Length != 0)
				{
					return pathes[0];
				}
				return null;
			}
		}

		public Road дорога_прибытия
		{
			get
			{
				if (pathes.Length != 0)
				{
					return pathes[pathes.Length - 1];
				}
				return null;
			}
		}

        public Trip Clone(double времяОтпр)
        {
            Trip trip = new Trip();
            trip.pathes = pathes;
            trip.inPark = inPark;
            trip.inParkIndex = inParkIndex;
            trip.время_отправления = времяОтпр;

            // ★ route_runs.time — это ДЛИТЕЛЬНОСТЬ рейса.
            //   narad.runs.time — абсолютное время отправления.
            //   Прибытие = отправление + длительность.
            trip.время_прибытия = времяОтпр + время_прибытия;

            trip.tripStopList = tripStopList == null ? null : new List<TripStop>(tripStopList);
            trip.route = route;
            return trip;
        }

        public void InitTripStopList()
		{
			tripStopList = AddToTripStopList();
		}

		public List<TripStop> AddToTripStopList()
		{
			List<TripStop> list = new List<TripStop>();
			bool flag = false;
			Road[] array = pathes;
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i] == null || array[i].objects == null) continue;
                foreach (object @object in array[i].objects)
				{
					if (!(@object is Stop stop) || !stop.typeOfTransport[route.typeOfTransport])
					{
						continue;
					}
					if (flag)
					{
						int j;
						for (j = 0; (j < list.Count - 1 || (list.Count == 1 && j == 0)) && list[list.Count - 1 - j].stop.distance > stop.distance && list[list.Count - 1 - j].stop.road == stop.road; j++)
						{
						}
						list.Insert(list.Count - j, new TripStop(stop, active: true));
					}
					else
					{
						list.Add(new TripStop(stop, active: true));
						flag = true;
					}
				}
				flag = false;
			}
			return list;
		}
	}
}
