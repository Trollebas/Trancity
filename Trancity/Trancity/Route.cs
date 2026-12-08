using System.Collections.Generic;

namespace Trancity
{
	public class Route
	{
		public int typeOfTransport;

		public Order[] orders = new Order[0];

		public string number = "-";

		public List<Trip> parkTrips = new List<Trip>();

		public List<Trip> trips = new List<Trip>();

        private List<Trip> _allTripsCache;
        private int _allTripsHash = -1;
        public List<Trip> AllTrips
        {
            get
            {
                int tripsCount = (trips != null) ? trips.Count : 0;
                int parkCount = (parkTrips != null) ? parkTrips.Count : 0;
                int h = tripsCount * 397 + parkCount;

                if (_allTripsCache != null && _allTripsHash == h)
                    return _allTripsCache;

                var list = new List<Trip>();
                if (trips != null) list.AddRange(trips);
                if (parkTrips != null) list.AddRange(parkTrips);

                _allTripsCache = list;
                _allTripsHash = h;
                return _allTripsCache;
            }
        }

        public Route(int typeOfTransport, string number)
		{
			this.typeOfTransport = typeOfTransport;
			this.number = number;
		}
	}
}
