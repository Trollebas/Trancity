using Engine;
using System;
using System.Collections.Generic;

namespace Trancity
{
	public partial class Editor
	{
		private abstract class EditorAction
		{
			protected Editor _parent;

			public Editor Parent
			{
				set { _parent = value; }
			}

            internal WireFlagsSnapshot BeforeWireSnapshot;
            internal WireFlagsSnapshot AfterWireSnapshot;

            public abstract void Do();
			public abstract void Undo();
		}

		private class AddRoadsAction : EditorAction
		{
			private readonly Road[] _roads;

			public AddRoadsAction(params Road[] roads)
			{
				_roads = roads;
			}

			public override void Do()
			{
				for (int i = 0; i < _roads.Length; i++)
				{
					_parent.мир.listДороги.Add(_roads[i]);
				}
				_parent.мир.InvalidateRoadsCache();
				MapGrid.Connect(_parent.мир.ВсеДороги, _roads);
				_parent.UpdateSplineTail(_roads, true);
			}

			public override void Undo()
			{
				for (int num = _roads.Length - 1; num >= 0; num--)
				{
					_parent.мир.listДороги.Remove(_roads[num]);
				}
				_parent.мир.InvalidateRoadsCache();
				MapGrid.Connect(_parent.мир.ВсеДороги, _roads);
				_parent.UpdateSplineTail(_roads, false);
			}
		}

		private class RemoveRoadAction : EditorAction
		{
			private int _index;
			private Road _road;

			public RemoveRoadAction(Road road)
			{
				_road = road;
			}

			public RemoveRoadAction(int index)
			{
				_index = index;
			}

			public override void Do()
			{
				if (_road != null)
				{
					_index = _parent.мир.listДороги.IndexOf(_road);
				}
				else
				{
					_road = (Road)_parent.мир.listДороги[_index];
				}
				_parent.мир.listДороги.RemoveAt(_index);
				_parent.мир.InvalidateRoadsCache();
				MapGrid.Connect(_parent.мир.ВсеДороги, new[] { _road });
				_parent.UpdateSplinesList();
			}

			public override void Undo()
			{
				_parent.мир.listДороги.Insert(_index, _road);
				_parent.мир.InvalidateRoadsCache();
				MapGrid.Connect(_parent.мир.ВсеДороги, new[] { _road });
				_parent.UpdateSplinesList();
			}
		}

        private class AddWiresAction : EditorAction
        {
            private readonly Контактный_провод[] _wires;

            public AddWiresAction(params Контактный_провод[] wires) { _wires = wires; }

            internal Контактный_провод[] Wires { get { return _wires; } }

            public override void Do()
            {
                // ★ На Redo возвращаем "после"-состояние; на первом Do — no-op.
                if (AfterWireSnapshot != null) AfterWireSnapshot.Restore();

                List<Контактный_провод> list = new List<Контактный_провод>(_parent.мир.контактныеПровода);
                list.AddRange(_wires);
                _parent.мир.контактныеПровода = list.ToArray();
            }

            public override void Undo()
            {
                List<Контактный_провод> list = new List<Контактный_провод>(_parent.мир.контактныеПровода);
                foreach (Контактный_провод item in _wires) list.Remove(item);
                _parent.мир.контактныеПровода = list.ToArray();

                // ★ Возвращаем чужие флаги в состояние до добавления.
                if (BeforeWireSnapshot != null) BeforeWireSnapshot.Restore();
            }
        }

        private class AddTramWireAction : EditorAction
        {
            private readonly Трамвайный_контактный_провод _wire;

            public AddTramWireAction(Трамвайный_контактный_провод wire) { _wire = wire; }

            internal Контактный_провод[] Wires { get { return new Контактный_провод[] { _wire }; } }

            public override void Do()
            {
                if (AfterWireSnapshot != null) AfterWireSnapshot.Restore();

                List<Трамвайный_контактный_провод> list =
                    new List<Трамвайный_контактный_провод>(_parent.мир.контактныеПровода2) { _wire };
                _parent.мир.контактныеПровода2 = list.ToArray();
            }

            public override void Undo()
            {
                List<Трамвайный_контактный_провод> list =
                    new List<Трамвайный_контактный_провод>(_parent.мир.контактныеПровода2);
                list.Remove(_wire);
                _parent.мир.контактныеПровода2 = list.ToArray();

                if (BeforeWireSnapshot != null) BeforeWireSnapshot.Restore();
            }
        }

        private class RemoveWiresAction : EditorAction
		{
			private readonly Контактный_провод[] _wires;

			public RemoveWiresAction(params Контактный_провод[] wires)
			{
				_wires = wires;
			}

			public override void Do()
			{
				List<Контактный_провод> list = new List<Контактный_провод>(_parent.мир.контактныеПровода);
				Контактный_провод[] wires = _wires;
				foreach (Контактный_провод item in wires)
				{
					list.Remove(item);
				}
				_parent.мир.контактныеПровода = list.ToArray();
			}

			public override void Undo()
			{
				List<Контактный_провод> list = new List<Контактный_провод>(_parent.мир.контактныеПровода);
				list.AddRange(_wires);
				_parent.мир.контактныеПровода = list.ToArray();
			}
		}

		private class RemoveTramWireAction : EditorAction
		{
			private readonly Трамвайный_контактный_провод _wire;

			public RemoveTramWireAction(Трамвайный_контактный_провод wire)
			{
				_wire = wire;
			}

			public override void Do()
			{
				List<Трамвайный_контактный_провод> list = new List<Трамвайный_контактный_провод>(_parent.мир.контактныеПровода2);
				list.Remove(_wire);
				_parent.мир.контактныеПровода2 = list.ToArray();
			}

			public override void Undo()
			{
				List<Трамвайный_контактный_провод> list = new List<Трамвайный_контактный_провод>(_parent.мир.контактныеПровода2)
                {
                    _wire
                };
				_parent.мир.контактныеПровода2 = list.ToArray();
			}
		}

		private class AddStopAction : EditorAction
		{
			private readonly Stop _stop;

			public AddStopAction(Stop stop)
			{
				_stop = stop;
			}

			public override void Do()
			{
				_parent.мир.остановки.Add(_stop);
				_parent.UpdateStopsList();
				_parent.Stops_Box.SelectedIndex = _parent.Stops_Box.Items.Count - 1;
			}

			public override void Undo()
			{
				int num = _parent.мир.остановки.IndexOf(_stop);
				if (num != _parent.мир.остановки.Count - 1)
				{
					throw new InvalidOperationException("Stops array does not ends with added stop");
				}
				_parent.мир.остановки.RemoveAt(num);
				_parent.UpdateStopsList();
			}
		}

		private class MoveStopAction : EditorAction
		{
			private readonly Stop _stop;
			private readonly Road _initialSpline;
			private Road _newSpline;
			private readonly double _initialDist;
            private double _newDist;

			public MoveStopAction(Stop obj)
			{
				_stop = obj;
				_initialSpline = obj.road;
				_initialDist = obj.distance;
			}

			public override void Do()
			{
				if (_newSpline == null)
				{
					_newSpline = _stop.road;
					_newDist = _stop.distance;
				}
				else
				{
					_stop.road = _newSpline;
					_stop.distance = _newDist;
					_stop.UpdatePosition(_parent.мир);
				}
			}

			public override void Undo()
			{
				_stop.road = _initialSpline;
				_stop.distance = _initialDist;
				_stop.UpdatePosition(_parent.мир);
			}
		}

        private class RemoveStopAction : EditorAction
        {
            private readonly int _index;
            private Stop _object;

            // ★ Ссылки на места в tripStopList, откуда остановка была удалена.
            //   Заполняются в Do(), восстанавливаются в Undo().
            private sealed class TripStopRef
            {
                public Trip Trip;
                public int Position;
                public TripStop Entry;
            }
            private readonly List<TripStopRef> _removedFromTrips = new List<TripStopRef>();

            public RemoveStopAction(int index)
            {
                _index = index;
            }

            public override void Do()
            {
                _object = _parent.мир.остановки[_index];
                _parent.мир.остановки.RemoveAt(_index);

                // ★ Убираем эту остановку из tripStopList всех рейсов всех маршрутов.
                //   Иначе после удаления остановка продолжает висеть в списке
                //   остановок рейса («Остановки...» в панели маршрута).
                _removedFromTrips.Clear();
                if (_parent.мир.маршруты != null)
                {
                    foreach (Route route in _parent.мир.маршруты)
                    {
                        if (route == null) continue;
                        foreach (Trip trip in route.AllTrips)
                        {
                            if (trip == null || trip.tripStopList == null) continue;
                            for (int i = trip.tripStopList.Count - 1; i >= 0; i--)
                            {
                                TripStop ts = trip.tripStopList[i];
                                if (ts != null && ReferenceEquals(ts.stop, _object))
                                {
                                    _removedFromTrips.Add(new TripStopRef
                                    {
                                        Trip = trip,
                                        Position = i,
                                        Entry = ts
                                    });
                                    trip.tripStopList.RemoveAt(i);
                                }
                            }
                        }
                    }
                }

                _parent.UpdateStopsList();
            }

            public override void Undo()
            {
                _parent.мир.остановки.Insert(_index, _object);

                // ★ Возвращаем остановку в те же позиции tripStopList, откуда её
                //   убрали. Идём с конца к началу — так вставки не сдвигают
                //   индексы следующих элементов.
                for (int i = _removedFromTrips.Count - 1; i >= 0; i--)
                {
                    TripStopRef r = _removedFromTrips[i];
                    if (r.Trip == null || r.Trip.tripStopList == null) continue;

                    int pos = r.Position;
                    if (pos < 0) pos = 0;
                    if (pos > r.Trip.tripStopList.Count) pos = r.Trip.tripStopList.Count;
                    r.Trip.tripStopList.Insert(pos, r.Entry);
                }
                _removedFromTrips.Clear();

                _parent.UpdateStopsList();
            }
        }

        private class SetTripStopListAction : EditorAction
		{
			private readonly Trip _trip;
			private List<TripStop> _oldTripStops;
			private readonly List<TripStop> _newTripStops;

			public SetTripStopListAction(Trip trip, List<TripStop> newTripStop)
			{
				_trip = trip;
				_newTripStops = newTripStop;
			}

			public override void Do()
			{
				_oldTripStops = _trip.tripStopList;
				_trip.tripStopList = _newTripStops;
			}

			public override void Undo()
			{
				_trip.tripStopList = _oldTripStops;
			}
		}

		private class AddDepotAction : EditorAction
		{
			private readonly Парк _depot;

			public AddDepotAction(Парк depot)
			{
				_depot = depot;
			}

			public override void Do()
			{
				List<Парк> list = new List<Парк>(_parent.мир.парки)
                {
                    _depot
                };
				_parent.мир.парки = list.ToArray();
				_parent.UpdateParksList();
				_parent.Park_Box.SelectedIndex = _parent.Park_Box.Items.Count - 1;
				_parent.Narad_Box_SelectedIndexChanged(null, null);
			}

			public override void Undo()
			{
				int num = _parent.Park_Box.SelectedIndex;
				List<Парк> list = new List<Парк>(_parent.мир.парки);
				list.Remove(_depot);
				_parent.мир.парки = list.ToArray();
				_parent.UpdateParksList();
				if (num >= list.Count)
				{
					num--;
				}
				_parent.Park_Box.SelectedIndex = num;
				_parent.Narad_Box_SelectedIndexChanged(null, null);
			}
		}

		private class RemoveDepotAction : EditorAction
		{
			private readonly int _index;
			private Парк _depot;

			public RemoveDepotAction(int index)
			{
				_index = index;
			}

			public override void Do()
			{
				List<Парк> list = new List<Парк>(_parent.мир.парки);
				_depot = _depot ?? list[_index];
				list.RemoveAt(_index);
				_parent.мир.парки = list.ToArray();
				_parent.UpdateParksList();
				_parent.Park_Box.SelectedIndex = _index - 1;
				_parent.Narad_Box_SelectedIndexChanged(null, null);
			}

			public override void Undo()
			{
				List<Парк> list = new List<Парк>(_parent.мир.парки);
				list.Insert(_index, _depot);
				_parent.мир.парки = list.ToArray();
				_parent.UpdateParksList();
				_parent.Park_Box.SelectedIndex = _index;
				_parent.Narad_Box_SelectedIndexChanged(null, null);
			}
		}

		private class SetDepotEnterAction : EditorAction
		{
			private Парк depot;
			private Road oldEnter;
			private Road newEnter;

			public SetDepotEnterAction(
                Парк depot, Road newEnter)
			{
				if (depot == null)
				{
					throw new ArgumentException("depot can not be null");
				}
				this.depot = depot;
				this.newEnter = newEnter;
				oldEnter = depot.въезд;
			}

			public override void Do()
			{
				depot.въезд = newEnter;
				_parent.ОбновитьРаскрашенныеСплайны();
			}

			public override void Undo()
			{
				depot.въезд = oldEnter;
				_parent.ОбновитьРаскрашенныеСплайны();
			}
		}

		private class SetDepotExitAction : EditorAction
		{
			private Парк depot;
			private Road oldExit;
			private Road newExit;

			public SetDepotExitAction(Парк depot, Road newExit)
			{
				if (depot == null)
				{
					throw new ArgumentException("depot can not be null");
				}
				this.depot = depot;
				this.newExit = newExit;
				oldExit = depot.выезд;
			}

			public override void Do()
			{
				depot.выезд = newExit;
				_parent.ОбновитьРаскрашенныеСплайны();
			}

			public override void Undo()
			{
				depot.выезд = oldExit;
				_parent.ОбновитьРаскрашенныеСплайны();
			}
		}

		private class ToggleDepotPathAction : EditorAction
		{
			private Парк depot;
			private Road road;
			private int roadIndex = -1;

			public ToggleDepotPathAction(Парк depot, Road road)
			{
				if (depot == null)
				{
					throw new ArgumentException("depot can not be null");
				}
				this.depot = depot;
				this.road = road;
			}

			public override void Do()
			{
				roadIndex = -1;
				for (int i = 0; i < depot.пути_стоянки.Length; i++)
				{
					if (depot.пути_стоянки[i] == road)
					{
						roadIndex = i;
						break;
					}
				}
				List<Road> list = new List<Road>(depot.пути_стоянки);
				if (roadIndex >= 0)
				{
					list.RemoveAt(roadIndex);
				}
				else
				{
					list.Add(road);
				}
				depot.пути_стоянки = list.ToArray();
				_parent.ОбновитьРаскрашенныеСплайны();
			}

			public override void Undo()
			{
				List<Road> list = new List<Road>(depot.пути_стоянки);
				if (roadIndex < 0)
				{
					if (list.Count == 0)
					{
						throw new InvalidOperationException("there is no depot roads, nothing to remove");
					}
					list.Remove(road);
				}
				else
				{
					list.Insert(roadIndex, road);
				}
				depot.пути_стоянки = list.ToArray();
				_parent.ОбновитьРаскрашенныеСплайны();
			}
		}

		private class AddRouteAction : EditorAction
		{
			private Route route;

			public AddRouteAction(Route route)
			{
				this.route = route;
			}

			public override void Do()
			{
				List<Route> list = new List<Route>(_parent.мир.маршруты);
				list.Add(route);
				_parent.мир.маршруты = list.ToArray();
				_parent.Route_Box.Items.Add(route.number);
				_parent.Route_Box.SelectedIndex = _parent.Route_Box.Items.Count - 1;
			}

			public override void Undo()
			{
				List<Route> list = new List<Route>(_parent.мир.маршруты);
				int index = list.Count - 1;
				if (list[index] != route)
				{
					throw new InvalidOperationException("last route in list is not lastly added");
				}
				list.RemoveAt(index);
				_parent.мир.маршруты = list.ToArray();
				_parent.Route_Box.Items.RemoveAt(index);
				_parent.RouteBoxSelectedIndexChanged(null, new EventArgs());
			}
		}

		private class RemoveRouteAction : EditorAction
		{
			private Route route;
			private int idx;

			public RemoveRouteAction(int idx)
			{
				this.idx = idx;
			}

			public override void Do()
			{
				route = _parent.мир.маршруты[idx];
				List<Route> list = new List<Route>(_parent.мир.маршруты);
				list.RemoveAt(idx);
				_parent.мир.маршруты = list.ToArray();
				_parent.Route_Box.Items.RemoveAt(idx);
				_parent.RouteBoxSelectedIndexChanged(null, new EventArgs());
			}

			public override void Undo()
			{
				if (route == null)
				{
					throw new InvalidOperationException("Undo called for unknown route");
				}
				List<Route> list = new List<Route>(_parent.мир.маршруты);
				list.Add(route);
				_parent.мир.маршруты = list.ToArray();
				_parent.Route_Box.Items.Add(route.number);
				_parent.Route_Box.SelectedIndex = _parent.Route_Box.Items.Count - 1;
			}
		}

		private class AddRouteTripAction : EditorAction
		{
			private Route route;
			private Trip trip;

			public AddRouteTripAction(Route route, Trip trip)
			{
				this.route = route;
				this.trip = trip;
			}

			public override void Do()
			{
				route.trips.Add(trip);
				int num = route.trips.Count - 1;
				int num2 = num + 1;
				if (_parent.выбранный_маршрут == route)
				{
					_parent.Route_Runs_Box.Items.Insert(num, Localization.Ui("TripPrefix", "Рейс ", "Trip ") + num2);
					_parent.Route_Runs_Box.SelectedIndex = num;
					_parent.Narad_Runs_Box_SelectedIndexChanged(null, new EventArgs());
				}
			}

			public override void Undo()
			{
				int index = route.trips.Count - 1;
				if (route.trips[index] != trip)
				{
					throw new InvalidOperationException("last trip in list is not previously added one");
				}
				route.trips.RemoveAt(index);
				if (route == _parent.выбранный_маршрут)
				{
					_parent.Route_Runs_Box.Items.RemoveAt(index);
					_parent.Route_Runs_Box_SelectedIndexChanged(null, new EventArgs());
					_parent.Narad_Runs_Box_SelectedIndexChanged(null, new EventArgs());
				}
			}
		}

		private class RemoveRouteTripAction : EditorAction
		{
			private Route route;
			private Trip trip;
			private int tripIdx;
			private object tripName;

			public RemoveRouteTripAction(Route route, int tripIdx)
			{
				this.route = route;
				this.tripIdx = tripIdx;
			}

			public override void Do()
			{
				if (tripIdx < route.trips.Count)
				{
					trip = route.trips[tripIdx];
					route.trips.RemoveAt(tripIdx);
				}
				else
				{
					trip = route.parkTrips[tripIdx - route.trips.Count];
					route.parkTrips.RemoveAt(tripIdx - route.trips.Count);
				}
				if (route == _parent.выбранный_маршрут)
				{
					tripName = _parent.Route_Runs_Box.Items[tripIdx];
					_parent.Route_Runs_Box.Items.RemoveAt(tripIdx);
					_parent.Route_Runs_Box_SelectedIndexChanged(null, new EventArgs());
					_parent.Narad_Runs_Box_SelectedIndexChanged(null, new EventArgs());
				}
			}

			public override void Undo()
			{
				if (trip.inPark)
				{
					route.parkTrips.Insert(tripIdx - route.trips.Count, trip);
				}
				else
				{
					route.trips.Insert(tripIdx, trip);
				}
				if (route == _parent.выбранный_маршрут)
				{
					_parent.Route_Runs_Box.Items.Insert(tripIdx, tripName);
				}
			}
		}

		private class ChangeRouteTripTypeAction : EditorAction
		{
			private Route route;
			private Trip trip;
			private int idx;

			public ChangeRouteTripTypeAction(Route route, Trip trip)
			{
				this.route = route;
				this.trip = trip;
			}

			private void toggleTripType()
			{
				idx = route.AllTrips.IndexOf(trip);
				if (_parent.выбранный_маршрут == route)
				{
					_parent.Route_Runs_Box.Items.RemoveAt(idx);
				}
				if (idx < route.trips.Count)
				{
					route.trips.Remove(trip);
					route.parkTrips.Add(trip);
					if (_parent.выбранный_маршрут == route)
					{
						_parent.Route_Runs_Box.Items.Add(Localization.Ui("DepotTripPrefix", "Парковый рейс ", "Depot trip ") + route.parkTrips.Count);
						_parent.Route_Runs_Box.SelectedIndex = _parent.Route_Runs_Box.Items.Count - 1;
					}
					return;
				}
				route.parkTrips.Remove(trip);
				route.trips.Add(trip);
				trip.inPark = false;
				if (_parent.выбранный_маршрут == route)
				{
					int num = route.trips.Count - 1;
					_parent.Route_Runs_Box.Items.Insert(num, Localization.Ui("TripPrefix", "Рейс ", "Trip ") + (num + 1));
					_parent.Route_Runs_Box.SelectedIndex = num;
				}
			}

			public override void Do() { toggleTripType(); }
			public override void Undo() { toggleTripType(); }
		}

		private class AddRouteOrderAction : EditorAction
		{
			private Route route;
			private Order order;

			public AddRouteOrderAction(Route route, Order order)
			{
				this.route = route;
				this.order = order;
			}

			public override void Do()
			{
				List<Order> list = new List<Order>(route.orders);
				list.Add(order);
				route.orders = list.ToArray();
				if (route == _parent.выбранный_маршрут)
				{
					_parent.Narad_Box.Items.Add(order.номер);
					_parent.Narad_Box.SelectedIndex = _parent.Narad_Box.Items.Count - 1;
				}
			}

			public override void Undo()
			{
				if (route.orders[route.orders.Length - 1] != order)
				{
					throw new InvalidOperationException("unexppected last added route order");
				}
				List<Order> list = new List<Order>(route.orders);
				int index = list.Count - 1;
				list.RemoveAt(index);
				route.orders = list.ToArray();
				if (route == _parent.выбранный_маршрут)
				{
					_parent.Narad_Box.Items.RemoveAt(index);
					_parent.Narad_Box_SelectedIndexChanged(null, new EventArgs());
				}
			}
		}

		private class RemoveRouteOrderAction : EditorAction
		{
			private Route route;
			private Order order;
			private int idx;

			public RemoveRouteOrderAction(Route route, int idx)
			{
				this.route = route;
				this.idx = idx;
			}

			public override void Do()
			{
				List<Order> list = new List<Order>(route.orders);
				order = list[idx];
				list.RemoveAt(idx);
				route.orders = list.ToArray();
				if (route == _parent.выбранный_маршрут)
				{
					_parent.Narad_Box.Items.RemoveAt(idx);
					_parent.Narad_Box_SelectedIndexChanged(null, new EventArgs());
				}
			}

			public override void Undo()
			{
				List<Order> list = new List<Order>(route.orders);
				list.Insert(idx, order);
				route.orders = list.ToArray();
				if (route == _parent.выбранный_маршрут)
				{
					_parent.Narad_Box.Items.Insert(idx, order.номер);
					_parent.Narad_Box.SelectedIndex = idx;
				}
			}
		}

		private class AddOrderTripAction : EditorAction
		{
			private Order order;
			private Trip trip;
			private int idx;

			public AddOrderTripAction(Order order, Trip trip)
			{
				this.order = order;
				this.trip = trip;
			}

			public override void Do()
			{
				List<Trip> list = new List<Trip>(order.рейсы);
				list.Add(trip);
				order.рейсы = list.ToArray();
				idx = order.рейсы.Length - 1;
				if (order == _parent.выбранный_наряд)
				{
					_parent.Narad_Runs_Box.Items.Add(Localization.Ui("TripPrefix", "Рейс ", "Trip ") + (idx + 1));
					_parent.Narad_Runs_Box.SelectedIndex = _parent.Narad_Runs_Box.Items.Count - 1;
				}
			}

			public override void Undo()
			{
				List<Trip> list = new List<Trip>(order.рейсы);
				list.RemoveAt(idx);
				order.рейсы = list.ToArray();
				if (order == _parent.выбранный_наряд)
				{
					_parent.Narad_Runs_Box.Items.RemoveAt(idx);
					_parent.Narad_Runs_Box_SelectedIndexChanged(null, new EventArgs());
				}
			}
		}

		private class RemoveOrderTripAction : EditorAction
		{
			private Order order;
			private Trip trip;
			private int idx;

			public RemoveOrderTripAction(Order order, int idx)
			{
				this.order = order;
				this.idx = idx;
			}

			public override void Do()
			{
				List<Trip> list = new List<Trip>(order.рейсы);
				trip = list[idx];
				list.RemoveAt(idx);
				order.рейсы = list.ToArray();
				if (order == _parent.выбранный_наряд)
				{
					_parent.Narad_Runs_Box.Items.RemoveAt(idx);
					_parent.Narad_Runs_Box_SelectedIndexChanged(null, new EventArgs());
				}
			}

			public override void Undo()
			{
				List<Trip> list = new List<Trip>(order.рейсы);
				list.Insert(idx, trip);
				order.рейсы = list.ToArray();
				if (order == _parent.выбранный_наряд)
				{
					_parent.Narad_Runs_Box.Items.Insert(idx, Localization.Ui("TripPrefix", "Рейс ", "Trip ") + (idx + 1));
					_parent.Narad_Runs_Box.SelectedIndex = idx;
				}
			}
		}

		private class AddSignalSystemAction : EditorAction
		{
			private Сигнальная_система signalSystem;

			public AddSignalSystemAction(Сигнальная_система s) { signalSystem = s; }

			public override void Do()
			{
				List<Сигнальная_система> list = new List<Сигнальная_система>(_parent.мир.сигнальныеСистемы);
				list.Add(signalSystem);
				_parent.мир.сигнальныеСистемы = list.ToArray();
				_parent.Signals_Box.Items.Add(Localization.Ui("System", "Система ", "System ") + list.Count);
				_parent.Signals_Box.SelectedIndex = _parent.Signals_Box.Items.Count - 1;
			}

			public override void Undo()
			{
				int num = _parent.мир.сигнальныеСистемы.Length - 1;
				if (_parent.мир.сигнальныеСистемы[num] != signalSystem)
				{
					throw new InvalidOperationException("last known added signal system is wrong");
				}
				List<Сигнальная_система> list = new List<Сигнальная_система>(_parent.мир.сигнальныеСистемы);
				list.RemoveAt(num);
				_parent.мир.сигнальныеСистемы = list.ToArray();
				_parent.Signals_Box.Items.RemoveAt(num);
				_parent.Signals_Box_SelectedIndexChanged(null, null);
			}
		}

		private class RemoveSignalSystemAction : EditorAction
		{
			private int idx;
			private Сигнальная_система signalSystem;

			public RemoveSignalSystemAction(int idx) { this.idx = idx; }

			public override void Do()
			{
				signalSystem = _parent.мир.сигнальныеСистемы[idx];
				List<Сигнальная_система> list = new List<Сигнальная_система>(_parent.мир.сигнальныеСистемы);
				list.RemoveAt(idx);
				_parent.мир.сигнальныеСистемы = list.ToArray();
				_parent.Signals_Box.Items.RemoveAt(idx);
				_parent.Signals_Box_SelectedIndexChanged(null, null);
			}

			public override void Undo()
			{
				List<Сигнальная_система> list = new List<Сигнальная_система>(_parent.мир.сигнальныеСистемы);
				list.Insert(idx, signalSystem);
				_parent.мир.сигнальныеСистемы = list.ToArray();
				_parent.Signals_Box.Items.Add(Localization.Ui("System", "Система ", "System ") + (idx + 1));
				_parent.Signals_Box.SelectedIndex = idx;
			}
		}

		private class AddSignalSystemContactAction : EditorAction
		{
			private Сигнальная_система signals;
			private Сигнальная_система.Контакт contact;

			public AddSignalSystemContactAction(Сигнальная_система s, Сигнальная_система.Контакт c)
			{
				signals = s;
				contact = c;
			}

			public override void Do()
			{
				signals.Добавить_элемент(contact);
				if (_parent.выбранная_сигнальная_система == signals)
				{
					_parent.UpdateSignalsControls(signals);
					_parent.Signals_Element_Box.SelectedIndex = _parent.Signals_Element_Box.Items.Count - 1;
				}
			}

			public override void Undo()
			{
				signals.Убрать_элемент(contact);
				if (_parent.выбранная_сигнальная_система == signals)
				{
					_parent.UpdateSignalsControls(signals);
					_parent.Signals_Element_Box.SelectedIndex = _parent.Signals_Element_Box.Items.Count - 1;
				}
			}
		}

		private class AddSignalSystemLightAction : EditorAction
		{
			private Сигнальная_система signals;
			private Visual_Signal light;

			public AddSignalSystemLightAction(Сигнальная_система s, Visual_Signal l)
			{
				signals = s;
				light = l;
			}

			public override void Do()
			{
				signals.Добавить_сигнал(light);
				if (_parent.выбранная_сигнальная_система == signals)
				{
					_parent.UpdateSignalsControls(signals);
					_parent.Signals_Element_Box.SelectedIndex = signals.vsignals.Count - 1;
				}
			}

			public override void Undo()
			{
				signals.Убрать_сигнал(light);
				if (_parent.выбранная_сигнальная_система == signals)
				{
					_parent.UpdateSignalsControls(signals);
					_parent.Signals_Element_Box.SelectedIndex = signals.vsignals.Count - 1;
				}
			}
		}

		private class MoveSignalSystemContactAction : EditorAction
		{
			private Сигнальная_система.Контакт contact;
			private Road initialSpline;
			private Road newSpline;
			private double initialDist;
			private double newDist;

			public MoveSignalSystemContactAction(Сигнальная_система.Контакт c)
			{
				contact = c;
				initialSpline = c.дорога;
				initialDist = c.расстояние;
			}

			public override void Do()
			{
				if (newSpline == null)
				{
					newSpline = contact.дорога;
					newDist = contact.расстояние;
				}
				else
				{
					contact.дорога = newSpline;
					contact.расстояние = newDist;
				}
			}

			public override void Undo()
			{
				contact.дорога = initialSpline;
				contact.расстояние = initialDist;
			}
		}

		private class MoveSignalSystemLightAction : EditorAction
		{
			private Visual_Signal light;
			private Road initialSpline;
			private Road newSpline;
			private Положение initialPlacement;
			private Положение newPlacement;

			public MoveSignalSystemLightAction(Visual_Signal c)
			{
				light = c;
				initialSpline = c.road;
				initialPlacement = c.положение;
			}

			public override void Do()
			{
				if (newSpline == null)
				{
					newSpline = light.road;
					newPlacement = light.положение;
				}
				else
				{
					light.road = newSpline;
					light.положение = newPlacement;
				}
			}

			public override void Undo()
			{
				light.road = initialSpline;
				light.положение = initialPlacement;
			}
		}

		private class RemoveSignalSystemContactAction : EditorAction
		{
			private Road road;
			private Сигнальная_система signals;
			private Сигнальная_система.Контакт contact;
			private int idx;
			private int ridx;

			public RemoveSignalSystemContactAction(Сигнальная_система s, Сигнальная_система.Контакт c, int i)
			{
				signals = s;
				contact = c;
				idx = i;
			}

			public override void Do()
			{
				road = contact.дорога;
				ridx = signals.Индекс_элемента(contact);
				signals.Убрать_элемент(contact);
				if (_parent.выбранная_сигнальная_система == signals)
				{
					_parent.UpdateSignalsControls(signals);
					_parent.Signals_Element_Box.SelectedIndex = idx - 1;
				}
			}

			public override void Undo()
			{
				signals.Вставить_элемент(ridx, contact);
				contact.дорога = road;
				if (_parent.выбранная_сигнальная_система == signals)
				{
					_parent.UpdateSignalsControls(signals);
					_parent.Signals_Element_Box.SelectedIndex = idx;
				}
			}
		}

		private class RemoveSignalSystemLightAction : EditorAction
		{
			private Road road;
			private Сигнальная_система signals;
			private Visual_Signal light;
			private int idx;
			private int ridx;

			public RemoveSignalSystemLightAction(Сигнальная_система s, Visual_Signal l, int i)
			{
				signals = s;
				light = l;
				idx = i;
			}

			public override void Do()
			{
				road = light.road;
				ridx = signals.Индекс_сигнала(light);
				signals.Убрать_сигнал(light);
				if (_parent.выбранная_сигнальная_система == signals)
				{
					_parent.UpdateSignalsControls(signals);
					_parent.Signals_Element_Box.SelectedIndex = idx - 1;
				}
			}

			public override void Undo()
			{
				signals.Вставить_сигнал(ridx, light);
				light.road = road;
				if (_parent.выбранная_сигнальная_система == signals)
				{
					_parent.UpdateSignalsControls(signals);
					_parent.Signals_Element_Box.SelectedIndex = idx;
				}
			}
		}

		private class AddLightSystemAction : EditorAction
		{
			private Светофорная_система lightSystem;

			public AddLightSystemAction(Светофорная_система s) { lightSystem = s; }

			public override void Do()
			{
				List<Светофорная_система> list = new List<Светофорная_система>(_parent.мир.светофорныеСистемы);
				list.Add(lightSystem);
				_parent.мир.светофорныеСистемы = list.ToArray();
				_parent.Svetofor_Box.Items.Add(Localization.Ui("System", "Система ", "System ") + list.Count);
				_parent.Svetofor_Box.SelectedIndex = _parent.Svetofor_Box.Items.Count - 1;
			}

			public override void Undo()
			{
				int num = _parent.мир.светофорныеСистемы.Length - 1;
				if (_parent.мир.светофорныеСистемы[num] != lightSystem)
				{
					throw new InvalidOperationException("last known added light system is wrong");
				}
				List<Светофорная_система> list = new List<Светофорная_система>(_parent.мир.светофорныеСистемы);
				list.RemoveAt(num);
				_parent.мир.светофорныеСистемы = list.ToArray();
				_parent.Svetofor_Box.Items.RemoveAt(num);
				_parent.Svetofor_Box_SelectedIndexChanged(null, new EventArgs());
			}
		}

		private class RemoveLightSystemAction : EditorAction
		{
			private int idx;
			private Светофорная_система lightSystem;

			public RemoveLightSystemAction(int idx) { this.idx = idx; }

			public override void Do()
			{
				lightSystem = _parent.мир.светофорныеСистемы[idx];
				List<Светофорная_система> list = new List<Светофорная_система>(_parent.мир.светофорныеСистемы);
				list.RemoveAt(idx);
				_parent.мир.светофорныеСистемы = list.ToArray();
				_parent.Svetofor_Box.Items.RemoveAt(idx);
				_parent.Svetofor_Box_SelectedIndexChanged(null, new EventArgs());
			}

			public override void Undo()
			{
				List<Светофорная_система> list = new List<Светофорная_система>(_parent.мир.светофорныеСистемы);
				list.Insert(idx, lightSystem);
				_parent.мир.светофорныеСистемы = list.ToArray();
				_parent.Svetofor_Box.Items.Add(Localization.Ui("System", "Система ", "System ") + (idx + 1));
				_parent.Svetofor_Box.SelectedIndex = idx;
			}
		}

		private class AddLightSystemLightAction : EditorAction
		{
			private Светофорная_система lights;
			private Светофор light;

			public AddLightSystemLightAction(Светофорная_система ls, Светофор l)
			{
				lights = ls;
				light = l;
			}

			public override void Do()
			{
				lights.светофоры.Add(light);
				if (_parent.выбранная_светофорная_система == lights)
				{
					_parent.UpdateSvetoforControls(lights);
					_parent.Svetofor_Element_Box.SelectedIndex = lights.светофоры.Count - 1;
				}
			}

			public override void Undo()
			{
				lights.светофоры.Remove(light);
				if (_parent.выбранная_светофорная_система == lights)
				{
					_parent.UpdateSvetoforControls(lights);
					_parent.Svetofor_Element_Box.SelectedIndex = lights.светофоры.Count - 1;
				}
			}
		}

		private class AddLightSystemSignalAction : EditorAction
		{
			private Светофорная_система lights;
			private Светофорный_сигнал signal;

			public AddLightSystemSignalAction(Светофорная_система ls, Светофорный_сигнал s)
			{
				lights = ls;
				signal = s;
			}

			public override void Do()
			{
				lights.светофорные_сигналы.Add(signal);
				if (_parent.выбранная_светофорная_система == lights)
				{
					_parent.UpdateSvetoforControls(lights);
					_parent.Svetofor_Element_Box.SelectedIndex = _parent.Svetofor_Element_Box.Items.Count - 1;
				}
			}

			public override void Undo()
			{
				lights.светофорные_сигналы.Remove(signal);
				if (_parent.выбранная_светофорная_система == lights)
				{
					_parent.UpdateSvetoforControls(lights);
					_parent.Svetofor_Element_Box.SelectedIndex = _parent.Svetofor_Element_Box.Items.Count - 1;
				}
			}
		}

		private class MoveLightSystemLightAction : EditorAction
		{
			private Светофор light;
			private Положение initialPlacement;
			private Положение newPlacement;
			private bool firstDo = true;

			public MoveLightSystemLightAction(Светофор l)
			{
				light = l;
				initialPlacement = l.положение;
			}

			public override void Do()
			{
				if (firstDo)
				{
					newPlacement = light.положение;
					firstDo = false;
				}
				else
				{
					light.положение = newPlacement;
				}
			}

			public override void Undo()
			{
				light.положение = initialPlacement;
			}
		}

		private class MoveLightSystemSignalAction : EditorAction
		{
			private Светофорный_сигнал signal;
			private Road initialSpline;
			private Road newSpline;
			private double initialDist;
			private double newDist;

			public MoveLightSystemSignalAction(Светофорный_сигнал s)
			{
				signal = s;
				initialSpline = s.дорога;
				initialDist = s.расстояние;
			}

			public override void Do()
			{
				if (newSpline == null)
				{
					newSpline = signal.дорога;
					newDist = signal.расстояние;
				}
				else
				{
					signal.дорога = newSpline;
					signal.расстояние = newDist;
				}
			}

			public override void Undo()
			{
				signal.дорога = initialSpline;
				signal.расстояние = initialDist;
			}
		}

		private class RemoveLightSystemLightAction : EditorAction
		{
			private Светофорная_система lights;
			private Светофор signal;
			private int idx;
			private int ridx;

			public RemoveLightSystemLightAction(Светофорная_система ls, int ri, int i)
			{
				lights = ls;
				ridx = ri;
				idx = i;
			}

			public override void Do()
			{
				signal = lights.светофоры[ridx];
				lights.светофоры.RemoveAt(ridx);
				if (_parent.выбранная_светофорная_система == lights)
				{
					_parent.UpdateSvetoforControls(lights);
					_parent.Svetofor_Element_Box.SelectedIndex = idx - 1;
				}
			}

			public override void Undo()
			{
				lights.светофоры.Insert(ridx, signal);
				if (_parent.выбранная_светофорная_система == lights)
				{
					_parent.UpdateSvetoforControls(lights);
					_parent.Svetofor_Element_Box.SelectedIndex = idx;
				}
			}
		}

		private class RemoveLightSystemSignalAction : EditorAction
		{
			private Road road;
			private Светофорная_система lights;
			private Светофорный_сигнал signal;
			private int idx;
			private int ridx;

			public RemoveLightSystemSignalAction(Светофорная_система ls, int ri, int i)
			{
				lights = ls;
				ridx = ri;
				idx = i;
			}

			public override void Do()
			{
				signal = lights.светофорные_сигналы[ridx];
				road = signal.дорога;
				lights.светофорные_сигналы.RemoveAt(ridx);
				if (_parent.выбранная_светофорная_система == lights)
				{
					_parent.UpdateSvetoforControls(lights);
					_parent.Svetofor_Element_Box.SelectedIndex = idx - 1;
				}
			}

			public override void Undo()
			{
				lights.светофорные_сигналы.Insert(ridx, signal);
				signal.дорога = road;
				if (_parent.выбранная_светофорная_система == lights)
				{
					_parent.UpdateSvetoforControls(lights);
					_parent.Svetofor_Element_Box.SelectedIndex = idx;
				}
			}
		}

		private class AddObjectAction : EditorAction
		{
			private Объект _object;

			public AddObjectAction(Объект obj) { _object = obj; }

			public override void Do()
			{
				_parent.мир.объекты.Add(_object);
				_parent.UpdateObjectsList(_parent.мир.объекты.Count - 1);
				_parent.Objects_Instance_Box.SelectedIndex = _parent.Objects_Instance_Box.Items.Count - 1;
			}

			public override void Undo()
			{
				int num = _parent.мир.объекты.IndexOf(_object);
				if (num != _parent.мир.объекты.Count - 1)
				{
					throw new InvalidOperationException("Objects array does not ends with added object");
				}
				_parent.мир.объекты.RemoveAt(num);
				_parent.UpdateObjectsList(_parent.мир.объекты.Count - 1);
			}
		}

		private class MoveObjectAction : EditorAction
		{
			private Объект _object;
			private Double3DPoint _initialPos;
			private Double3DPoint _newPos;
			private double _initialAngle;
			private double _newAngle;
			private bool _isDone;

			public MoveObjectAction(Объект obj)
			{
				_object = obj;
				_initialPos = obj.Position3D;
				_initialAngle = obj.direction;
			}

			public override void Do()
			{
				if (_isDone)
				{
					_parent.objectGrid = null;
                    _object.Position3D = _newPos;
					_object.angle0 = _newAngle;
				}
				else
				{
					_parent.objectGrid = null;
                    _newPos = _object.Position3D;
					_newAngle = _object.direction;
					_isDone = true;
				}
			}

			public override void Undo()
			{
				_parent.objectGrid = null;
                _object.Position3D = _initialPos;
				_object.angle0 = _initialAngle;
			}
		}

		private class RemoveObjectAction : EditorAction
		{
			private int _index;
			private Объект _object;

			public RemoveObjectAction(int index) { _index = index; }

			public override void Do()
			{
				_object = _parent.мир.объекты[_index];
				_parent.мир.объекты.RemoveAt(_index);
				_parent.UpdateObjectsList(_index);
			}

			public override void Undo()
			{
				_parent.мир.объекты.Insert(_index, _object);
				_parent.UpdateObjectsList(_index);
			}
		}
	}
}