using Common;
using Engine;
using SlimDX;
using SlimDX.Direct3D9;
using SlimDX.DirectInput;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;



namespace Trancity
{
	public class Game
	{
        public NetGame net;
        private readonly Dictionary<int, RemotePlayerVisual> _remotePlayers =
    new Dictionary<int, RemotePlayerVisual>();
        private int _netTransformCounter = 0;
        private byte[] _lastLocalTransform;
        private bool[] _lastMouseButtons = new bool[5];
        // .NET 2.0: своего Func<T,bool> нет — объявляем локально.
        private delegate bool JoyBtnCheck(string actionName);
        public bool активна = true;

		public Игрок[] игроки;

		public World мир;

		private int _транспортPosIndex;

		private const int num = 1024;

		public static bool fmouse;

		public MyMenu menu;

		public static int col;

		public static int row;

		// Флаги HUD (переключаются F7/F8)
		public static bool show_transport_info = true;
        public static bool show_server_info = true;
        public static bool show_time = true;

        public static bool text_outline = false;   // было true

        private int _netSendCounter = 0;

        private void NetworkSend()
        {
            var net = MainForm.Net;
            if (net == null || !net.Connected) return;
            if (net.MyPlayerId < 0) return;

            _netSendCounter++;
            if ((_netSendCounter % 3) != 0) return;

            if (игроки == null || игроки.Length == 0) return;
            var player = игроки[0];
            if (player == null) return;

            bool hasTransport = false;
            byte tType = 0;
            string modelName = "";
            Double3DPoint pos;
            double dirX, dirY, speed;
            int flags = 0;
            int extra = 0;

            var t = player.управляемыйОбъект as Transport;

            if (t != null && t.модель != null)
            {
                // ★ Не отправляем NaN/Inf — принимающая сторона на них падает.
                var tp = t.Координаты3D;
                bool posOk = !double.IsNaN(tp.x) && !double.IsInfinity(tp.x)
                          && !double.IsNaN(tp.y) && !double.IsInfinity(tp.y)
                          && !double.IsNaN(tp.z) && !double.IsInfinity(tp.z);

                if (!posOk)
                {
                    // Позиция ещё не установлена — считаем, что транспорта нет.
                    t = null;
                }
            }

            if (t != null && t.модель != null)
            {
                hasTransport = true;

                if (t is Трамвай) tType = 0;
                else if (t is Троллейбус)
                {
                    // Автобус — тоже ОбычныйТроллейбус в этом движке.
                    tType = (t.система_управления is Система_управления.КП_Авто) ? (byte)2 : (byte)1;
                }

                modelName = t.модель.name ?? "";

                pos = t.Координаты3D;
                dirX = player.cameraRotation.x;
                dirY = player.cameraRotation.y;
                speed = t.скорость;

                if (t.двери_открыты) flags |= NetBinary.FlagDoors;
                if (t.двери_водителя_открыты) flags |= NetBinary.FlagDriverDoors;
                if (t.включены_фары) flags |= NetBinary.FlagHeadlights;
                if (t.указатель_поворота < 0) flags |= NetBinary.FlagIndicatorLeft;
                if (t.указатель_поворота > 0) flags |= NetBinary.FlagIndicatorRight;
                if (t.аварийная_сигнализация) flags |= NetBinary.FlagHazard;
                if (t.включен) flags |= NetBinary.FlagPowered;
                if (t.stand_brake) flags |= NetBinary.FlagStandBrake;
                flags |= NetBinary.FlagHasTransport;
                if (Math.Abs(speed) > 0.05) flags |= NetBinary.FlagMoving;

                // Позиция контроллера и реверс — в extra (упаковка).
                int ctrl = 0, rev = 1;
                if (t.система_управления is Система_управления.РКСУ_Трамвай рт)
                {
                    ctrl = рт.позиция_контроллера;
                    rev = рт.позиция_реверсора;
                }
                else if (t.система_управления is Система_управления.РКСУ_Троллейбус ртр)
                {
                    ctrl = ртр.позиция_контроллера;
                    rev = ртр.позиция_реверсора;
                }
                else if (t.система_управления is Система_управления.КП_Авто кпа)
                {
                    ctrl = кпа.режим;
                    rev = кпа.передача;
                }
                // Младшие 16 бит: ctrl. Старшие 16 бит: rev.
                extra = (ctrl & 0xFFFF) | ((rev & 0xFFFF) << 16);

                if (t is Трамвай тр && тр.токоприёмник != null && тр.токоприёмник.поднят)
                    flags |= NetBinary.FlagPantograph;
                else if (t is Троллейбус тб && тб.штанги_подняты)
                    flags |= NetBinary.FlagPantograph;

                if (rev == -1) flags |= NetBinary.FlagReverserBack;
            }
            else
            {
                pos = player.cameraPosition;
                dirX = player.cameraRotation.x;
                dirY = player.cameraRotation.y;
                speed = 0.0;
            }

            // ★ Номер маршрута и наряда — строкой. На приёмнике найдём по номеру
            //   в своём мире, чтобы присвоить визуалу.
            string routeNumber = "";
            string orderNumber = "";
            if (hasTransport && t != null)
            {
                try { if (t.маршрут != null) routeNumber = t.маршрут.number ?? ""; } catch { }
                try { if (t.наряд != null) orderNumber = t.наряд.номер ?? ""; } catch { }
            }

            byte[] payload = NetBinary.SerializeTransportState(
                net.MyPlayerId, hasTransport, tType, modelName,
                pos, dirX, dirY, speed, flags, extra,
                routeNumber, orderNumber);

            if (net.Role == NetRole.Client) net.SendTo(NetMsg.PlayerTransform, payload);
            else if (net.Role == NetRole.Host) _lastLocalTransform = payload;
        }

        /// <summary>
        /// Убирает маркеры удалённых игроков из мира и очищает список.
        /// Вызывается при выходе из игры, до Net.Stop().
        /// </summary>
        public void NetworkShutdown()
        {
            if (мир != null && мир.объекты != null)
            {
                foreach (var v in _remotePlayers.Values)
                {
                    try { v.DisposeFrom(мир); } catch { }
                }
            }
            _remotePlayers.Clear();
        }

        /// <summary>
        /// Маркер удалённого игрока. Реальную модель не синхронизируем —
        /// вместо этого ставим в мир объект player.x и переставляем его,
        /// когда игрок сдвинулся больше чем на несколько метров.
        /// </summary>
        private sealed class RemotePlayerVisual
        {
            public int PlayerId;
            public bool HasVisual() { return _visual != null; }
            public string Name;
            public bool TouchedByPlayer = false;
            public Double3DPoint Position;
            public double Direction;
            public double DirectionY;
            public double Speed;
            public int Flags;
            public int Extra;
            public bool HasTransport;
            public byte TransportType;
            public string ModelName;
            private double _lastMarkerYaw = double.NaN;

            private Transport _visual;
            private bool _injectedIntoWorld;
            private string _visualKey;
            private bool _hasVisualPlaced = false;
            private Double3DPoint _lastVisualPlaced;
            // ─── Fallback: маркер, если транспорта у игрока нет (свободная камера). ───
            private Объект _marker;
            private bool _hasMarkerPlaced = false;
            private Double3DPoint _lastMarkerPlaced;
            public string RouteNumber;
            public string OrderNumber;

            private static int _resolveState = 0;   // 0=не искали, 1=нашли, 2=не нашли
            private static string _resolvedMarker = null;

            public RemotePlayerVisual(int id, string name)
            {
                PlayerId = id;
                Name = name ?? ("Player " + id);
            }

            private static string ResolveMarkerFile()
            {
                if (_resolveState == 2) return null;
                if (_resolveState == 1) return _resolvedMarker;

                try
                {
                    string cwd = System.IO.Directory.GetCurrentDirectory();
                    string objXml = System.IO.Path.Combine(
                        System.IO.Path.Combine(cwd, "Objects"),
                        System.IO.Path.Combine("RemotePlayer", "object.xml"));

                    if (System.IO.File.Exists(objXml))
                    {
                        _resolvedMarker = "RemotePlayer";
                        _resolveState = 1;
                        Logger.Log("RemotePlayer", "marker descriptor: " + objXml);
                        return _resolvedMarker;
                    }
                }
                catch { }

                _resolveState = 2;
                return null;
            }

            public void UpdateFrom(bool hasTransport, byte type, string model,
    Double3DPoint pos, double dir, double dirY,
    double speed, int flags, int extra,
    string routeNumber, string orderNumber)
            {
                HasTransport = hasTransport;
                TransportType = type;
                ModelName = model;
                Position = pos;
                Direction = dir;
                DirectionY = dirY;
                Speed = speed;
                Flags = flags;
                Extra = extra;
                RouteNumber = routeNumber;
                OrderNumber = orderNumber;
            }

            private static bool IsFinite(double v)
            {
                return !double.IsNaN(v) && !double.IsInfinity(v);
            }

            private static bool IsFinite(Double3DPoint p)
            {
                return IsFinite(p.x) && IsFinite(p.y) && IsFinite(p.z);
            }

            private static МодельТранспорта FindModel(string name, byte type)
            {
                var list = (type == 0) ? Модели.Трамваи
                         : (type == 1) ? Модели.Троллейбусы
                         : Модели.Автобусы;

                if (list == null || list.Count == 0)
                {
                    Logger.Log("RemotePlayer",
                        "no models of type " + type + " installed, can't render remote");
                    return null;
                }

                if (string.IsNullOrEmpty(name)) return list[0];

                for (int i = 0; i < list.Count; i++)
                    if (list[i].name == name) return list[i];

                // ★ Резервный вариант — первая доступная модель того же типа.
                Logger.Log("RemotePlayer",
                    "model '" + name + "' (type " + type + ") not installed, " +
                    "falling back to '" + list[0].name + "'");
                return list[0];
            }

            private Transport CreateVisual(World world)
            {
                var model = FindModel(ModelName, TransportType);
                if (model == null)
                {
                    Logger.Log("RemotePlayer", "model not found: type=" + TransportType
                        + " name='" + ModelName + "'");
                    return null;
                }

                if (!IsFinite(Position)) return null;

                try
                {
                    var parkedPark = (world.парки != null && world.парки.Length > 0) ? world.парки[0] : null;
                    var dummyRoute = new Route(TransportType, "-");
                    var dummyOrder = new Order(parkedPark, dummyRoute, "-", ModelName ?? "");

                    if (TransportType == 0)
                    {
                        var pos = world.Найти_ближайшее_положение(
                            new DoublePoint(Position.x, Position.z), world.Рельсы);
                        if (pos.Дорога == null)
                        {
                            Logger.Log("RemotePlayer", "no rail near (" + Position.x + "," + Position.z + ")");
                            return null;
                        }

                        var t = new Трамвай.ОбычныйТрамвай(
                            model, (Рельс)pos.Дорога, pos.расстояние,
                            Управление.Автоматическое, parkedPark, dummyRoute, dummyOrder);
                        Logger.Log("RemotePlayer", "created tram '" + ModelName + "'");
                        return t;
                    }
                    else
                    {
                        var pos = world.Найти_ближайшее_положение(
                            new DoublePoint(Position.x, Position.z), world.Дороги);
                        if (pos.Дорога == null)
                        {
                            Logger.Log("RemotePlayer", "no road near (" + Position.x + "," + Position.z + ")");
                            return null;
                        }

                        Double3DPoint d3 = default(Double3DPoint);
                        d3.XZPoint = pos.Дорога.НайтиКоординаты(pos.расстояние, 0.0);
                        d3.y = pos.Дорога.НайтиВысоту(pos.расстояние);
                        DoublePoint dir = new DoublePoint(
                            pos.Дорога.НайтиНаправление(pos.расстояние),
                            pos.Дорога.НайтиНаправлениеY(pos.расстояние));

                        var t = new Троллейбус.ОбычныйТроллейбус(
                            model, d3, dir,
                            Управление.Автоматическое, parkedPark, dummyRoute, dummyOrder);
                        t.SetPosition(pos.Дорога, pos.расстояние, pos.отклонение,
                                      Double3DPoint.Zero, DoublePoint.Zero, world);
                        Logger.Log("RemotePlayer", "created trolley/bus '" + ModelName + "'");
                        return t;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Log("RemotePlayer", "create visual fail: " + ex.Message);
                    return null;
                }
            }

            public void SyncWorldMarker(World world)
            {
                // ★ Защита от NaN/Infinity в позиции — не роняем рендер.
                if (!IsFinite(Position))
                {
                    Logger.Log("RemotePlayer", "bad position received, skipping sync");
                    return;
                }

                // ★ Как только транспорт «тронут» игроком — фиксируем это.
                //   До конца сессии мы считаем этот транспорт синхронизируемым.
                if (HasTransport)
                    TouchedByPlayer = true;

                // ────────────────────────────────────────────────────────────
                //  1. Визуальная модель транспорта (если он есть).
                // ────────────────────────────────────────────────────────────
                if (HasTransport)
                {
                    string wantKey = TransportType + "|" + (ModelName ?? "");
                    if (_visual == null || _visualKey != wantKey)
                    {
                        _visual = CreateVisual(world);
                        _visualKey = wantKey;
                        _hasVisualPlaced = false;
                        if (_visual != null)
                        {
                            try { _visual.CreateMesh(world); }
                            catch (Exception ex) { Logger.Log("RemotePlayer", "CreateMesh: " + ex.Message); }
                        }
                    }

                    // ★ Маршрут и наряд — отдельные от модели, потому что игрок может
                    //   сменить маршрут на ходу, а модель при этом та же.
                    if (_visual != null)
                        ApplyRouteAndOrder(world);
                    // ★ Временное решение: даём движку самому обработать визуал —
                    //   заполнить найденные_положения и добавить в очередь рендера.
                    //   AI и ручное управление отключены, чтобы движок не двигал наш фантом.
                    if (_visual != null && !_injectedIntoWorld)
                    {
                        _visual.управление.автоматическое = false;
                        _visual.управление.ручное = false;
                        try { world.транспорты.Add(_visual); } catch { }
                        _injectedIntoWorld = true;
                    }

                    if (_visual != null)
                    {
                        bool moved = !_hasVisualPlaced;
                        if (_hasVisualPlaced)
                        {
                            double dx = Position.x - _lastVisualPlaced.x;
                            double dz = Position.z - _lastVisualPlaced.z;
                            if ((dx * dx + dz * dz) > 1.0) moved = true;
                        }

                        if (moved)
                        {
                            try
                            {
                                var pt = new DoublePoint(Position.x, Position.z);
                                Положение pos;
                                if (_visual is Трамвай)
                                    pos = world.Найти_ближайшее_положение(pt, world.Рельсы);
                                else
                                    pos = world.Найти_ближайшее_положение(pt, world.Дороги);

                                if (pos.Дорога != null)
                                    _visual.SetPosition(pos.Дорога, pos.расстояние, pos.отклонение,
                                                        Double3DPoint.Zero, DoublePoint.Zero, world);

                                _lastVisualPlaced = Position;
                                _hasVisualPlaced = true;
                            }
                            catch (Exception ex)
                            {
                                Logger.Log("RemotePlayer", "SetPosition: " + ex.Message);
                            }
                        }

                        // Состояния транспорта применяем КАЖДЫЙ кадр — дёшево, зато
                        // фары/двери/поворотники отзываются мгновенно.
                        _visual.скорость = Speed;
                        _visual.включены_фары = (Flags & NetBinary.FlagHeadlights) != 0;
                        _visual.аварийная_сигнализация = (Flags & NetBinary.FlagHazard) != 0;
                        _visual.включен = (Flags & NetBinary.FlagPowered) != 0;
                        _visual.stand_brake = (Flags & NetBinary.FlagStandBrake) != 0;

                        if ((Flags & NetBinary.FlagIndicatorLeft) != 0) _visual.указатель_поворота = -1;
                        else if ((Flags & NetBinary.FlagIndicatorRight) != 0) _visual.указатель_поворота = 1;
                        else _visual.указатель_поворота = 0;

                        if ((Flags & NetBinary.FlagDoors) != 0) _visual.ОткрытьДвери(true);
                        else _visual.ОткрытьДвери(false);
                        if ((Flags & NetBinary.FlagDriverDoors) != 0) _visual.ОткрытьДвериВодителя(true);
                        else _visual.ОткрытьДвериВодителя(false);

                        int ctrl = (int)(short)(Extra & 0xFFFF);
                        int rev = (int)(short)((Extra >> 16) & 0xFFFF);

                        if (_visual.система_управления is Система_управления.РКСУ_Трамвай рт)
                        {
                            рт.позиция_контроллера = ctrl;
                            рт.позиция_реверсора = rev;
                        }
                        else if (_visual.система_управления is Система_управления.РКСУ_Троллейбус ртр)
                        {
                            ртр.позиция_контроллера = ctrl;
                            ртр.позиция_реверсора = rev;
                        }
                        else if (_visual.система_управления is Система_управления.КП_Авто кпа)
                        {
                            кпа.режим = ctrl;
                            кпа.передача = rev;
                        }

                        bool pantographUp = (Flags & NetBinary.FlagPantograph) != 0;

                        // ★ Трамвай: клиент сам ищет провод и сам анимирует подъём.
                        if (_visual is Трамвай тр2 && тр2.токоприёмник != null)
                        {
                            var tok = тр2.токоприёмник;
                            if (pantographUp)
                            {
                                // Если провод ещё не найден — ищем в СВОЁМ мире.
                                if (tok.Провод == null)
                                {
                                    try { tok.НайтиПровод(world.контактныеПровода2); } catch { }
                                }
                                tok.поднимается = true;
                            }
                            else
                            {
                                tok.поднимается = false;
                            }
                        }
                        // ★ Троллейбус: то же самое — каждая штанга ищет провод сама.
                        else if (_visual is Троллейбус тб2 && тб2.штанги != null)
                        {
                            foreach (var sh in тб2.штанги)
                            {
                                if (pantographUp)
                                {
                                    if (sh.Провод == null)
                                    {
                                        try { sh.НайтиПровод(world.контактныеПровода); } catch { }
                                    }
                                    sh.поднимается = true;
                                }
                                else
                                {
                                    sh.поднимается = false;
                                }
                            }
                        }
                    }
                }
                else
                {
                    // Транспорта нет — сносим визуал.
                    if (_visual != null) { _visual = null; _visualKey = null; _hasVisualPlaced = false; }
                }

                // ────────────────────────────────────────────────────────────
                //  2. Маркер игрока — рисуется ВСЕГДА (и в транспорте, и без).
                // ────────────────────────────────────────────────────────────
                string markerModel = ResolveMarkerFile();
                if (markerModel == null) return;

                // ★ Если игрок в транспорте — поднимаем маркер над крышей (~4.5 м).
                //   Если без транспорта — чуть над камерой (~1 м).
                double markerY = Position.y + (HasTransport ? 4.5 : 1.0);
                var markerPos = new Double3DPoint(Position.x, markerY, Position.z);

                // ──── Нужно ли пересоздавать маркер? ────
                bool needRecreate = false;

                if (_marker == null || !_hasMarkerPlaced)
                {
                    needRecreate = true;
                }
                else
                {
                    // 1) Сместились по позиции больше 1 м.
                    double dx = markerPos.x - _lastMarkerPlaced.x;
                    double dy = markerPos.y - _lastMarkerPlaced.y;
                    double dz = markerPos.z - _lastMarkerPlaced.z;
                    if ((dx * dx + dy * dy + dz * dz) >= 1.0)
                        needRecreate = true;

                    // 2) Повернулись больше ~3° (0.05 рад).
                    if (!needRecreate && !double.IsNaN(_lastMarkerYaw))
                    {
                        double d = Direction - _lastMarkerYaw;
                        while (d > Math.PI) d -= 2.0 * Math.PI;
                        while (d < -Math.PI) d += 2.0 * Math.PI;
                        if (Math.Abs(d) >= 0.05)
                            needRecreate = true;
                    }
                }

                if (!needRecreate) return;

                if (_marker != null)
                {
                    try { world.объекты.Remove(_marker); } catch { }
                    _marker = null;
                }

                try
                {
                    _marker = new Объект(markerModel,
                        markerPos.x, markerPos.z,
                        Direction,
                        markerPos.y);
                    _marker.CreateMesh();
                    world.объекты.Add(_marker);
                    _lastMarkerPlaced = markerPos;
                    _lastMarkerYaw = Direction;
                    _hasMarkerPlaced = true;
                }
                catch (Exception ex)
                {
                    Logger.Log("RemotePlayer", "marker create failed: " + ex.Message);
                    _marker = null;
                    _hasMarkerPlaced = false;
                }
            }

            public void RenderVisual()
            {
                if (_visual != null)
                {
                    try { _visual.Render(); }
                    catch (Exception ex) { Logger.Log("RemotePlayer", "Render: " + ex.Message); }
                }
            }

            public void DisposeFrom(World world)
            {
                if (_marker != null)
                {
                    try { world.объекты.Remove(_marker); } catch { }
                    _marker = null;
                }
                _visual = null;
                _visualKey = null;
                _hasVisualPlaced = false;
                _hasMarkerPlaced = false;
                _lastMarkerYaw = double.NaN;
                if (_visual != null && world != null && world.транспорты != null)
                {
                    try { world.транспорты.Remove(_visual); } catch { }
                }
                _visual = null;
                _injectedIntoWorld = false;
            }

            private void ApplyRouteAndOrder(World world)
            {
                if (_visual == null) return;

                // Ищем маршрут по номеру в своих маршрутах.
                Route foundRoute = null;
                if (!string.IsNullOrEmpty(RouteNumber) && world.маршруты != null)
                {
                    for (int i = 0; i < world.маршруты.Length; i++)
                    {
                        var r = world.маршруты[i];
                        if (r != null && r.number == RouteNumber) { foundRoute = r; break; }
                    }
                }

                // Ищем наряд в найденном маршруте по номеру.
                Order foundOrder = null;
                if (foundRoute != null && foundRoute.orders != null
                    && !string.IsNullOrEmpty(OrderNumber))
                {
                    for (int i = 0; i < foundRoute.orders.Length; i++)
                    {
                        var o = foundRoute.orders[i];
                        if (o != null && o.номер == OrderNumber) { foundOrder = o; break; }
                    }
                }

                // Не дёргаем SetRouteAndOrder каждый кадр — только при изменении.
                if (_lastAppliedRoute == foundRoute && _lastAppliedOrder == foundOrder)
                    return;

                try
                {
                    _visual.SetRouteAndOrderForNetwork(foundRoute, foundOrder);
                    _lastAppliedRoute = foundRoute;
                    _lastAppliedOrder = foundOrder;
                }
                catch (Exception ex)
                {
                    Logger.Log("RemotePlayer", "SetRouteAndOrder: " + ex.Message);
                }
            }

            private Route _lastAppliedRoute;
            private Order _lastAppliedOrder;
        }


        public void NetworkApply()
        {
            var net = MainForm.Net;
            if (net == null || net.Role == NetRole.Off) return;

            NetMessage msg;
            while (net.TryDequeue(out msg))
            {
                switch (msg.Type)
                {
                    case NetMsg.Hello:
                        {
                            if (net.Role != NetRole.Host) break;
                            string name = System.Text.Encoding.UTF8.GetString(msg.Payload);
                            int newId = net.NextRemotePlayerId++;
                            lock (net.KnownPlayers) net.KnownPlayers[newId] = name;

                            // ★ Привязываем новичка к первому неассайненному ClientConn.
                            net.AssignFirstUnassignedId(newId, name);

                            // Welcome и PlayerList — ТОЛЬКО новичку.
                            net.SendToClient(newId, NetMsg.Welcome, BitConverter.GetBytes(newId));

                            byte[] listPayload;
                            lock (net.KnownPlayers)
                                listPayload = NetBinary.SerializePlayerList(net.KnownPlayers);
                            net.SendToClient(newId, NetMsg.PlayerList, listPayload);

                            // А PlayerJoined — всем остальным.
                            byte[] joinedPayload = NetBinary.SerializePlayerJoined(newId, name);
                            net.SendTo(NetMsg.PlayerJoined, joinedPayload);

                            Logger.Log("NetGame", "assigned id=" + newId + " to '" + name + "'");
                            break;
                        }

                    case NetMsg.Welcome:
                        {
                            if (net.Role != NetRole.Client) break;
                            int id = BitConverter.ToInt32(msg.Payload, 0);
                            net.MyPlayerId = id;
                            Logger.Log("NetGame", "my assigned player id = " + id);
                            // ★ Сразу после Welcome просим у хоста текущее состояние.
                            net.SendTo(NetMsg.SnapshotRequest, new byte[0]);
                            break;
                        }

                    case NetMsg.PlayerList:
                        {
                            if (net.Role != NetRole.Client) break;
                            Dictionary<int, string> list;
                            NetBinary.DeserializePlayerList(msg.Payload, out list);
                            foreach (var kv in list)
                            {
                                if (kv.Key == net.MyPlayerId) continue;
                                if (!_remotePlayers.ContainsKey(kv.Key))
                                    _remotePlayers[kv.Key] = new RemotePlayerVisual(kv.Key, kv.Value);
                            }
                            break;
                        }

                    case NetMsg.PlayerJoined:
                        {
                            if (net.Role != NetRole.Client) break;
                            int id; string name;
                            NetBinary.DeserializePlayerJoined(msg.Payload, out id, out name);
                            if (id == net.MyPlayerId) break;
                            if (!_remotePlayers.ContainsKey(id))
                                _remotePlayers[id] = new RemotePlayerVisual(id, name);
                            Logger.Log("NetGame", "player joined: " + id + " '" + name + "'");
                            break;
                        }

                    case NetMsg.PlayerLeft:
                        {
                            int id = BitConverter.ToInt32(msg.Payload, 0);
                            RemotePlayerVisual v;
                            if (_remotePlayers.TryGetValue(id, out v))
                            {
                                v.DisposeFrom(мир);
                                _remotePlayers.Remove(id);
                            }
                            break;
                        }

                    case NetMsg.PlayerTransform:
                        {
                            if (net.Role == NetRole.Client)
                            {
                                // Хост прислал состояние кого-то из игроков.
                                ApplyIncomingTransform(msg.Payload);
                            }
                            else if (net.Role == NetRole.Host)
                            {
                                // Хост получил трансформ от клиента: применяем локально
                                // и запоминаем для рассылки в ближайшем WorldFrame.
                                _pendingHostRelay.Add(msg.Payload);
                                ApplyIncomingTransform(msg.Payload);
                            }
                            break;
                        }

                    case NetMsg.SnapshotRequest:
                        {
                            if (net.Role != NetRole.Host) break;
                            // Хост собирает своё состояние и рассылает как обычный PlayerTransform.
                            // Клиент через 1 тик получит его в ApplyIncomingTransform.
                            if (_lastLocalTransform != null)
                                net.SendTo(NetMsg.PlayerTransform, _lastLocalTransform);
                            Logger.Log("NetGame", "snapshot sent to new client");
                            break;
                        }

                    case NetMsg.WorldFrame:
                        {
                            if (net.Role != NetRole.Client) break;
                            double wt; List<byte[]> states;
                            NetBinary.DeserializeWorldFrame(msg.Payload, out wt, out states);
                            if (Math.Abs(мир.time - wt) > 0.2) мир.time = wt;
                            foreach (var st in states) ApplyIncomingTransform(st);
                            break;
                        }

                    case NetMsg.Disconnect:
                        net.Connected = false;
                        break;
                }
            }

            // ★ Хост: снимаем визуалы отключившихся игроков.
            //   PlayerLeft им уже разослан внутри NetGame, осталось только
            //   убрать их у себя.
            int goneId;
            while (net.TryDequeueDisconnect(out goneId))
            {
                RemotePlayerVisual v;
                if (_remotePlayers.TryGetValue(goneId, out v))
                {
                    v.DisposeFrom(мир);
                    _remotePlayers.Remove(goneId);
                }
            }

            // Хост: раз в ~100 мс собирает кадр со своим + чужими трансформами.
            if (net.Role == NetRole.Host && net.Connected)
            {
                _netTransformCounter++;
                if ((_netTransformCounter % 3) == 0)
                {
                    var list = new List<byte[]>();
                    if (_lastLocalTransform != null) list.Add(_lastLocalTransform);
                    list.AddRange(_pendingHostRelay);
                    _pendingHostRelay.Clear();

                    byte[] frame = NetBinary.SerializeWorldFrame(мир.time, list);
                    net.SendTo(NetMsg.WorldFrame, frame);
                }
            }
        }

        private void SyncRemoteMarkers()
        {
            if (_remotePlayers.Count == 0) return;
            if (мир == null || мир.объекты == null) return;

            foreach (var v in _remotePlayers.Values)
                v.SyncWorldMarker(мир);
        }
        private int _renderRemoteTick = 0;
        private void RenderRemoteTransports()
        {
            if (_remotePlayers.Count == 0) return;

            _renderRemoteTick++;
            if ((_renderRemoteTick % 100) == 1)
            {
                foreach (var kv in _remotePlayers)
                {
                    var v = kv.Value;
                    Logger.Log("RemotePlayer.Render",
                        "id=" + v.PlayerId
                        + " hasTransport=" + v.HasTransport
                        + " visual=" + (v.HasVisual() ? "yes" : "null")
                        + " pos=(" + v.Position.x.ToString("0") + ","
                        + v.Position.z.ToString("0") + ")");
                }
            }

            foreach (var v in _remotePlayers.Values) v.RenderVisual();
        }

        private readonly List<byte[]> _pendingHostRelay = new List<byte[]>();

        private void ApplyIncomingTransform(byte[] payload)
        {
            var net = MainForm.Net;
            if (net == null) return;

            int id; bool hasTransport; byte type; string model;
            Double3DPoint pos; double dirX, dirY, speed; int flags, extra;
            string routeNumber, orderNumber;

            if (!NetBinary.TryDeserializeTransportState(payload,
                    out id, out hasTransport, out type, out model,
                    out pos, out dirX, out dirY, out speed, out flags, out extra,
                    out routeNumber, out orderNumber))
                return;

            if (id == net.MyPlayerId) return;

            RemotePlayerVisual v;
            if (!_remotePlayers.TryGetValue(id, out v))
            {
                string name;
                lock (net.KnownPlayers)
                    if (!net.KnownPlayers.TryGetValue(id, out name)) name = "Player " + id;
                v = new RemotePlayerVisual(id, name);
                _remotePlayers[id] = v;
            }
            v.UpdateFrom(hasTransport, type, model, pos, dirX, dirY,
                         speed, flags, extra, routeNumber, orderNumber);
        }

        public void Process_Input()
		{

			if (активна && мир.транспорты.Count > 0)
			{
				_транспортPosIndex++;
				if (_транспортPosIndex >= мир.транспорты.Count) _транспортPosIndex = 0;

				foreach (Положение item in ((Transport)мир.транспорты[_транспортPosIndex]).найденные_положения)
				{
					if (item.Дорога != null) item.Дорога.занятыеПоложения.Remove(item);
				}
				((Transport)мир.транспорты[_транспортPosIndex]).НайтиВсеПоложения(мир);
				foreach (Положение item2 in ((Transport)мир.транспорты[_транспортPosIndex]).найденные_положения)
				{
					if (item2.Дорога != null) item2.Дорога.занятыеПоложения.Add(item2);
				}
                foreach (Transport item3 in мир.транспорты)
                {
                    if (item3.управление.автоматическое)
                    {
                        try
                        {
                            item3.АвтоматическиУправлять(мир);
                        }
                        catch (Exception ex)
                        {
                            Logger.Log("Game.AI", "AI crash for " + item3.GetType().Name + ": " + ex.ToString());
                            // Отключаем AI у сбойного ПС, чтобы не ломать остальной мир.
                            item3.управление.автоматическое = false;
                        }
                    }
                }
            }

			MouseState mouse_State = MyDirectInput.Mouse_State;
			FilteredKeyboardState key_State = MyDirectInput.Key_State;
			JoystickState[] joystick_States = MyDirectInput.Joystick_States;
			FilteredJoystickState[] joystick_FilteredStates = MyDirectInput.Joystick_FilteredStates;
			Joystick[] joystickDevices = MyDirectInput.JoystickDevices;
			Guid[] deviceGuids = MyDirectInput.DeviceGuids;
			bool[] buttons = mouse_State.GetButtons();
			int x = mouse_State.X;
			int y = mouse_State.Y;
			int z = mouse_State.Z;

			if (MyDirectInput.alt_f4) return;
			if (!активна) menu.Refresh();

			// --- Глобальные переключатели HUD (работают всегда) ---
			if (key_State[KeyBindings.ToggleTransportHUD]) show_transport_info = !show_transport_info;
			if (key_State[KeyBindings.ToggleTimeHUD])      show_time = !show_time;
			if (key_State[KeyBindings.ToggleDebug])        MainForm.debug = !MainForm.debug;
            if (key_State[KeyBindings.ToggleTextOutline]) MyGUI.text_outline = !MyGUI.text_outline;
            if (key_State[KeyBindings.Screenshot])         MyFeatures.MakeScreenshot(request: true);
            if (key_State[Key.F5]) show_server_info = !show_server_info;
            // ----------------------------------------------------

            if (key_State[Key.K])
            {
                foreach (var v in _remotePlayers.Values)
                {
                    if (!v.HasTransport) continue;

                    // Наводим камеру НА транспорт.
                    double dx = v.Position.x - игроки[0].cameraPosition.x;
                    double dz = v.Position.z - игроки[0].cameraPosition.z;
                    double dist = Math.Sqrt(dx * dx + dz * dz);
                    if (dist < 0.01) dist = 1.0;

                    // Ставим камеру в 25 м от трамвая.
                    игроки[0].cameraPosition = new Double3DPoint(
                        v.Position.x - dx / dist * 25.0,
                        v.Position.y + 8.0,
                        v.Position.z - dz / dist * 25.0);

                    // Смотрим на цель. Если окажется, что камера смотрит в противоположную
                    // сторону — поменяй знаки в atan2 на (-dx, -dz).
                    игроки[0].cameraRotation = new DoublePoint(
                        Math.Atan2(dx, dz),
                        -0.15);

                    игроки[0].cameraPositionChange = Double3DPoint.Zero;
                    игроки[0].cameraRotationChange = DoublePoint.Zero;

                    Logger.Log("Debug", "teleport to '" + v.Name
                        + "' at (" + v.Position.x.ToString("0.0") + ","
                        + v.Position.z.ToString("0.0") + ") dist=" + dist.ToString("0") + "m");
                    break;
                }
            }

            bool flag = false;
			if (key_State[KeyBindings.LightUp])
			{
				MyDirect3D.light_intency = Math.Min(MyDirect3D.light_intency + 0.1f, 1f);
				flag = true;
			}
			if (key_State[KeyBindings.LightDown])
			{
				MyDirect3D.light_intency = Math.Max(MyDirect3D.light_intency - 0.1f, 0f);
				flag = true;
			}
            if (flag) // земля и освещение
            {
                int num2 = (int)((float)MyDirect3D.light_color * MyDirect3D.light_intency);

                for (int i = 0; i < 11; i += 2)
                {
                    Light light = MyDirect3D.device.GetLight(i);
                    light.Diffuse = Color.FromArgb(num2, num2, num2);
                    light.Ambient = Color.FromArgb(num2, num2, num2);
                    MyDirect3D.device.SetLight(i, light);
                }

                // ★ Гасим глобальный ambient вместе с лампами.
                MyDirect3D.device.SetRenderState(
                    RenderState.Ambient,
                    Color.FromArgb(num2, num2, num2).ToArgb());
            }

            if (key_State[Key.Escape]) активна = !активна;
			for (int j = 0; j < joystickDevices.Length; j++)
				if (joystick_FilteredStates[j][9]) активна = !активна;

			if (!активна) return;

			if (key_State[KeyBindings.ToggleCamera]) MyDirect3D.вид_сверху = !MyDirect3D.вид_сверху;

            Игрок[] array = игроки;

            for (int pi = 0; pi < array.Length; pi++)
            {

                // один раз перед использованием
                int bAuto = KeyBindings.JoyButtonFor(pi, "ToggleAuto");
                int bManual = KeyBindings.JoyButtonFor(pi, "ToggleManual");
                int bPower = KeyBindings.JoyButtonFor(pi, "Power");
                int bDoorDrv = KeyBindings.JoyButtonFor(pi, "DoorsDriver");
                int bDoorAll = KeyBindings.JoyButtonFor(pi, "DoorsAll");
                int bHead = KeyBindings.JoyButtonFor(pi, "Headlights");
                int bPanto = KeyBindings.JoyButtonFor(pi, "Pantograph");
                int bRev = KeyBindings.JoyButtonFor(pi, "Reverser");
                int bStand = KeyBindings.JoyButtonFor(pi, "StandBrake");
                int bHazard = KeyBindings.JoyButtonFor(pi, "Hazard");
                int bTransUp = KeyBindings.JoyButtonFor(pi, "TransmissionUp");
                int bTransDn = KeyBindings.JoyButtonFor(pi, "TransmissionDown");
                Игрок игрок = array[pi];
                // --- F9: открепиться от транспорта ---
                if (key_State[KeyBindings.DetachTransport] && игрок.управляемыйОбъект != null)
				{
					игрок.управляемыйОбъект.управление = Управление.Автоматическое;
					игрок.управляемыйОбъект = null;
					игрок.объектПривязки = null;
				}
				// --------------------------------------

				if (игрок.управляемыйОбъект != null
				    && (игрок.управляемыйОбъект.position - игрок.cameraPosition.XZPoint).Modulus > 200.0)
				{
					игрок.управляемыйОбъект.управление = Управление.Автоматическое;
					игрок.управляемыйОбъект = null;
					игрок.объектПривязки = null;
				}

                int num3 = -1;
                for (int l = 0; l < joystickDevices.Length; l++)
                {
                    if (игрок.inputGuid == deviceGuids[l]) { num3 = l; break; }
                }

                if (num3 == -1)
                {
                    if (buttons[1] && !_lastMouseButtons[1]) Привязывать(игрок);

                    if (!MyDirect3D.вид_сверху)
                    {
                        if (!buttons[0])
                        {
                            игрок.cameraRotationChange.x -= 0.001 * x;
                            игрок.cameraRotationChange.y -= 0.001 * y;
                        }
                        else
                        {
                            DoublePoint dp = new DoublePoint(игрок.cameraPositionChange.x, игрок.cameraPositionChange.z)
                                             / new DoublePoint(игрок.cameraRotation.x);
                            dp.x -= 0.01 * y;
                            dp.y -= 0.01 * x;
                            игрок.cameraPositionChange.x = (dp * new DoublePoint(игрок.cameraRotation.x)).x;
                            игрок.cameraPositionChange.z = (dp * new DoublePoint(игрок.cameraRotation.x)).y;
                        }
                        игрок.cameraPositionChange.y += 0.001 * z;
                    }
                    else
                    {
                        MyDirect3D.масштаб += 0.001 * z;
                        if (MyDirect3D.масштаб <= 2.5) MyDirect3D.масштаб = 2.5;
                        if (buttons[0])
                        {
                            DoublePoint dp2 = new DoublePoint(игрок.cameraPositionChange.x, игрок.cameraPositionChange.z);
                            dp2.x += 0.01 * x;
                            dp2.y -= 0.01 * y;
                            игрок.cameraPositionChange.x = dp2.x;
                            игрок.cameraPositionChange.z = dp2.y;
                        }
                    }
                    _lastMouseButtons = buttons;
                }
                else
                {
                    FilteredJoystickState fjs = joystick_FilteredStates[num3];
                    JoystickState js = joystick_States[num3];

                    // ★ Все бинды читаем один раз на игрока.
                    int bAttach = KeyBindings.JoyButtonFor(pi, "JoystickAttach");
                    int bLookMod = KeyBindings.JoyButtonFor(pi, "JoystickLookModifier");
                    int bLookAct = KeyBindings.JoyButtonFor(pi, "JoystickLookActivate");

                    if (bAttach >= 0 && fjs[bAttach]) Привязывать(игрок);

                    double jx = 0.05 * js.X / 1024.0;
                    double jy = 0.02 * js.Y / 1024.0;
                    double jz = 0.05 * js.Z / 1024.0;

                    int[] povs = js.GetPointOfViewControllers();
                    int povRaw = (povs != null && povs.Length > 0) ? povs[0] : -1;
                    switch (povRaw)
                    {
                        case 0: jz = 0.04; break;
                        case 18000: jz = -0.04; break;
                        default: jz = 0.0; break;
                    }

                    bool lookModActive = (bLookMod >= 0 && fjs[bLookMod, false]);

                    if (игрок.управляемыйОбъект != null
                        && игрок.управляемыйОбъект is Безрельсовый_Транспорт
                        && игрок.управляемыйОбъект.управление.ручное)
                    {
                        if (!lookModActive)
                        {
                            bool lookActActive = false;
                            if (bLookAct >= 0)
                                lookActActive = fjs[bLookAct, false];
                            else
                            {
                                int defBtn = 6;
                                if (((Transport)игрок.управляемыйОбъект).система_управления
                                        is Система_управления.Автобусная)
                                    defBtn = 10;
                                lookActActive = fjs[defBtn, false];
                            }

                            if (lookActActive)
                            {
                                игрок.cameraRotationChange.x -= jx;
                                игрок.cameraRotationChange.y -= jy;
                            }
                        }
                        else
                        {
                            DoublePoint dp3 = new DoublePoint(игрок.cameraPositionChange.x, игрок.cameraPositionChange.z)
                                              / new DoublePoint(игрок.cameraRotation.x);
                            dp3.x -= 10.0 * jy;
                            dp3.y -= 10.0 * jx;
                            игрок.cameraPositionChange.x = (dp3 * new DoublePoint(игрок.cameraRotation.x)).x;
                            игрок.cameraPositionChange.z = (dp3 * new DoublePoint(игрок.cameraRotation.x)).y;
                            игрок.cameraPositionChange.y += jz;
                        }
                    }
                    else if (!lookModActive)
                    {
                        игрок.cameraRotationChange.x -= jx;
                        игрок.cameraRotationChange.y -= jy;
                    }
                    else
                    {
                        DoublePoint dp4 = new DoublePoint(игрок.cameraPositionChange.x, игрок.cameraPositionChange.z)
                                          / new DoublePoint(игрок.cameraRotation.x);
                        dp4.x -= 10.0 * jy;
                        dp4.y -= 10.0 * jx;
                        игрок.cameraPositionChange.x = (dp4 * new DoublePoint(игрок.cameraRotation.x)).x;
                        игрок.cameraPositionChange.z = (dp4 * new DoublePoint(игрок.cameraRotation.x)).y;
                        игрок.cameraPositionChange.y += jz;
                    }
                }

                if (игрок.управляемыйОбъект == null) continue;
                // Запоминаем транспорт, к которому игрок привязан — для диагностики.
                if (игрок.объектПривязки != null && игрок.управляемыйОбъект is Transport debugT)
                    Transport.DebugAttached = debugT;
                Transport transport2 = (Transport)игрок.управляемыйОбъект;

				if (num3 == -1)
				{
					if (key_State[KeyBindings.ToggleAuto])
					{
						transport2.управление.автоматическое = !transport2.управление.автоматическое;
						transport2.currentStop = (transport2.nextStop = null);
						transport2.stopIndex = 0;
					}
					if (key_State[KeyBindings.ToggleManual]) transport2.управление.ручное = !transport2.управление.ручное;

					if (transport2.управление.ручное)
					{
                        // стало (pi — индекс игрока в цикле)
                        if (key_State[KeyBindings.For(pi, "Power")])
                            transport2.включен = !transport2.включен;

                        if (key_State[KeyBindings.DoorsDriver])
						{
							if (!transport2.двери_водителя_закрыты) transport2.ОткрытьДвериВодителя(открыть: false);
							else if (!transport2.двери_водителя_открыты) transport2.ОткрытьДвериВодителя(открыть: true);
						}
						if (key_State[KeyBindings.DoorsAll])
						{
							if (!transport2.двери_закрыты) transport2.ОткрытьДвери(открыть: false);
							else if (!transport2.двери_открыты) transport2.ОткрытьДвери(открыть: true);
                            // Пометить, что игрок сам управлял дверями.
                            if (transport2 is Троллейбус тролл)
                                тролл._игрокОткрылДвериВручную = true;
                            else if (transport2 is Трамвай трам)
                                трам._игрокОткрылДвериВручную = true;
                        }
						// Индексы дверей 0..4 — правильные
						if (key_State[Key.D1]) { if (!transport2.ДверьЗакрыта(0)) transport2.ОткрытьДвери(0, false); else if (!transport2.ДверьОткрыта(0)) transport2.ОткрытьДвери(0, true); }
						if (key_State[Key.D2]) { if (!transport2.ДверьЗакрыта(1)) transport2.ОткрытьДвери(1, false); else if (!transport2.ДверьОткрыта(1)) transport2.ОткрытьДвери(1, true); }
						if (key_State[Key.D3]) { if (!transport2.ДверьЗакрыта(2)) transport2.ОткрытьДвери(2, false); else if (!transport2.ДверьОткрыта(2)) transport2.ОткрытьДвери(2, true); }
						if (key_State[Key.D4]) { if (!transport2.ДверьЗакрыта(3)) transport2.ОткрытьДвери(3, false); else if (!transport2.ДверьОткрыта(3)) transport2.ОткрытьДвери(3, true); }
						if (key_State[Key.D5]) { if (!transport2.ДверьЗакрыта(4)) transport2.ОткрытьДвери(4, false); else if (!transport2.ДверьОткрыта(4)) transport2.ОткрытьДвери(4, true); }
						if (key_State[KeyBindings.StandBrake]) transport2.stand_brake = !transport2.stand_brake;
						if (key_State[KeyBindings.Headlights])  transport2.включены_фары = !transport2.включены_фары;
					}
					if (игрок.объектПривязки != null)
					{
						if (key_State[Key.C])  transport2.SetCamera(0, игрок);
						if (key_State[Key.F2]) transport2.SetCamera(1, игрок);
						if (key_State[Key.F3]) transport2.SetCamera(2, игрок);
						if (key_State[Key.F4]) transport2.SetCamera(3, игрок);
					}
				}

				if (игрок.управляемыйОбъект is Трамвай)
				{
					Трамвай трамвай = (Трамвай)игрок.управляемыйОбъект;
					if (num3 == -1 && трамвай.управление.ручное)
					{
						if (key_State[KeyBindings.Pantograph])
						{
							if (трамвай.токоприёмник.опущен)
							{
								трамвай.токоприёмник.НайтиПровод(мир.контактныеПровода2);
								if (трамвай.токоприёмник.Провод != null) трамвай.токоприёмник.поднимается = true;
							}
							else if (трамвай.токоприёмник.поднят) трамвай.токоприёмник.поднимается = false;
						}
						if (key_State[Key.D6]) { if (!трамвай.ДверьЗакрыта(5)) трамвай.ОткрытьДвери(5, false); else if (!трамвай.ДверьОткрыта(5)) трамвай.ОткрытьДвери(5, true); }
						if (key_State[Key.D7]) { if (!трамвай.ДверьЗакрыта(6)) трамвай.ОткрытьДвери(6, false); else if (!трамвай.ДверьОткрыта(6)) трамвай.ОткрытьДвери(6, true); }
						if (key_State[Key.D8]) { if (!трамвай.ДверьЗакрыта(7)) трамвай.ОткрытьДвери(7, false); else if (!трамвай.ДверьОткрыта(7)) трамвай.ОткрытьДвери(7, true); }
						if (key_State[Key.D9]) { if (!трамвай.ДверьЗакрыта(8)) трамвай.ОткрытьДвери(8, false); else if (!трамвай.ДверьОткрыта(8)) трамвай.ОткрытьДвери(8, true); }
						if (key_State[Key.D0]) { if (!трамвай.ДверьЗакрыта(9)) трамвай.ОткрытьДвери(9, false); else if (!трамвай.ДверьОткрыта(9)) трамвай.ОткрытьДвери(9, true); }

						if (трамвай.система_управления is Система_управления.РКСУ_Трамвай)
						{
							var рКСУ = (Система_управления.РКСУ_Трамвай)трамвай.система_управления;
							if (key_State[KeyBindings.Reverser] && трамвай.скорость == 0.0 && рКСУ.позиция_контроллера == 0)
								рКСУ.позиция_реверсора = -рКСУ.позиция_реверсора;
							if (key_State[KeyBindings.ControllerDown] && рКСУ.позиция_контроллера > рКСУ.позиция_min) рКСУ.позиция_контроллера--;
							else if (key_State[KeyBindings.ControllerUp] && рКСУ.позиция_контроллера < рКСУ.позиция_max) рКСУ.позиция_контроллера++;
                            if (key_State[KeyBindings.Neutral])
                            {
                                рКСУ.позиция_контроллера = 0;
                            }
                        }

							if (key_State[KeyBindings.TurnSignalLeft])
							{
								if (трамвай.указатель_поворота >= 0) { трамвай.указатель_поворота = -1; трамвай.аварийная_сигнализация = false; }
								else трамвай.указатель_поворота = 0;
							}
							if (key_State[KeyBindings.TurnSignalRight])
							{
								if (трамвай.указатель_поворота <= 0) { трамвай.указатель_поворота = 1; трамвай.аварийная_сигнализация = false; }
								else трамвай.указатель_поворота = 0;
							}
						
						else if (трамвай.скорость == 0.0
						      && трамвай.двери_водителя_открыты
						      && трамвай.передняя_ось.текущий_рельс.следующие_рельсы.Length > 1
						      && трамвай.передняя_ось.пройденное_расстояние_по_рельсу > трамвай.передняя_ось.текущий_рельс.Длина - 8.0)
						{
							if (key_State[KeyBindings.TurnLeft])  трамвай.передняя_ось.текущий_рельс.следующий_рельс = 0;
							if (key_State[KeyBindings.TurnRight]) трамвай.передняя_ось.текущий_рельс.следующий_рельс = 1;
						}
						if (key_State[KeyBindings.Hazard]) трамвай.аварийная_сигнализация = !трамвай.аварийная_сигнализация;

					}
                    else if (num3 != -1)
                    {
                        FilteredJoystickState fjs2 = joystick_FilteredStates[num3];
                        JoystickState js2 = joystick_States[num3];
                        PlayerBindings pb2 = PlayerBindingsStore.Get(pi);

                        int pov = js2.GetPointOfViewControllers()[0];
                        if (pov >= 0) pov = (int)Math.Round((double)pov * 1.0 / 4500.0);

                        // ★ Читаем бинды один раз на игрока.
                        int b2ToggleAuto = KeyBindings.JoyButtonFor(pi, "ToggleAuto");
                        int b2Power = KeyBindings.JoyButtonFor(pi, "Power");
                        int b2Pantograph = KeyBindings.JoyButtonFor(pi, "Pantograph");
                        int b2DoorsDriver = KeyBindings.JoyButtonFor(pi, "DoorsDriver");
                        int b2DoorsAll = KeyBindings.JoyButtonFor(pi, "DoorsAll");
                        int b2Reverser = KeyBindings.JoyButtonFor(pi, "Reverser");

                        if (b2ToggleAuto >= 0 && fjs2[b2ToggleAuto])
                        {
                            трамвай.управление.автоматическое = !трамвай.управление.автоматическое;
                            трамвай.управление.ручное = !трамвай.управление.ручное;
                        }

                        if (трамвай.управление.ручное)
                        {
                            if (b2Power >= 0 && fjs2[b2Power])
                                трамвай.включен = !трамвай.включен;

                            if (b2Pantograph >= 0 && fjs2[b2Pantograph])
                            {
                                if (трамвай.токоприёмник.опущен)
                                {
                                    трамвай.токоприёмник.НайтиПровод(мир.контактныеПровода2);
                                    if (трамвай.токоприёмник.Провод != null)
                                        трамвай.токоприёмник.поднимается = true;
                                }
                                else if (трамвай.токоприёмник.поднят)
                                    трамвай.токоприёмник.поднимается = false;
                            }

                            if (b2DoorsDriver >= 0 && fjs2[b2DoorsDriver])
                            {
                                if (!трамвай.двери_водителя_закрыты) трамвай.ОткрытьДвериВодителя(false);
                                else if (!трамвай.двери_водителя_открыты) трамвай.ОткрытьДвериВодителя(true);
                            }
                            if (b2DoorsAll >= 0 && fjs2[b2DoorsAll])
                            {
                                if (!трамвай.двери_закрыты) трамвай.ОткрытьДвери(false);
                                else if (!трамвай.двери_открыты) трамвай.ОткрытьДвери(true);
                            }

                            if (трамвай.система_управления is Система_управления.РКСУ_Трамвай)
                            {
                                var рКСУ2 = (Система_управления.РКСУ_Трамвай)трамвай.система_управления;

                                // ★ Приоритет осям газа/тормоза, если они назначены.
                                bool useAxes = (pb2.ThrottleAxis >= 0 || pb2.BrakeAxis >= 0);

                                if (useAxes)
                                {
                                    double throttle = pb2.ThrottleAxis >= 0
                                        ? (PlayerBindingsStore.GetAxisValue(js2, pb2.ThrottleAxis, pb2.ThrottleInvert) + 1024.0) / 2048.0
                                        : 0.0;
                                    double brake = pb2.BrakeAxis >= 0
                                        ? (PlayerBindingsStore.GetAxisValue(js2, pb2.BrakeAxis, pb2.BrakeInvert) + 1024.0) / 2048.0
                                        : 0.0;

                                    if (throttle < 0.05) throttle = 0;
                                    if (brake < 0.05) brake = 0;

                                    if (brake > 0.05)
                                    {
                                        рКСУ2.позиция_контроллера = рКСУ2.позиция_min;
                                    }
                                    else
                                    {
                                        рКСУ2.позиция_контроллера = (int)Math.Round(throttle * рКСУ2.позиция_max);
                                    }
                                }
                                else
                                {
                                    // старое поведение: геймпад, Z-ось как «единая педаль»
                                    switch (-5 * js2.RotationZ / 1024)
                                    {
                                        case -5: рКСУ2.позиция_контроллера = -5; break;
                                        case -4: if (рКСУ2.позиция_контроллера > -4) рКСУ2.позиция_контроллера = -4; break;
                                        case -3: if (рКСУ2.позиция_контроллера > -3) рКСУ2.позиция_контроллера = -3; break;
                                        case -2: if (рКСУ2.позиция_контроллера > -2) рКСУ2.позиция_контроллера = -2; break;
                                        case -1: if (рКСУ2.позиция_контроллера > -1) рКСУ2.позиция_контроллера = -1; break;
                                        case 0:
                                            if (js2.RotationZ > 0) { if (рКСУ2.позиция_контроллера > 0) рКСУ2.позиция_контроллера = 0; }
                                            else if (js2.RotationZ < 0 && рКСУ2.позиция_контроллера < 0) рКСУ2.позиция_контроллера = 0;
                                            break;
                                        case 1: if (рКСУ2.позиция_контроллера < 1) рКСУ2.позиция_контроллера = 1; break;
                                        case 2: if (рКСУ2.позиция_контроллера < 1) рКСУ2.позиция_контроллера = 1; break;
                                        case 3: if (рКСУ2.позиция_контроллера < 2) рКСУ2.позиция_контроллера = 2; break;
                                        case 4: if (рКСУ2.позиция_контроллера < 3) рКСУ2.позиция_контроллера = 3; break;
                                        case 5: рКСУ2.позиция_контроллера = 4; break;
                                    }
                                }

                                if (b2Reverser >= 0 && fjs2[b2Reverser]
                                    && трамвай.скорость == 0.0
                                    && рКСУ2.позиция_контроллера == 0)
                                    рКСУ2.позиция_реверсора = -рКСУ2.позиция_реверсора;
                            }

                            switch (pov)
                            {
                                case 0: трамвай.указатель_поворота = 0; трамвай.аварийная_сигнализация = false; break;
                                case 2: трамвай.указатель_поворота = 1; трамвай.аварийная_сигнализация = false; break;
                                case 4: трамвай.указатель_поворота = 0; трамвай.аварийная_сигнализация = true; break;
                                case 6: трамвай.указатель_поворота = -1; трамвай.аварийная_сигнализация = false; break;
                            }
                        }
                    }
                }

				if (!(игрок.управляемыйОбъект is Троллейбус)) continue;
				Троллейбус троллейбус = (Троллейбус)игрок.управляемыйОбъект;

				if (num3 == -1)
				{
					if (!троллейбус.управление.ручное) continue;

					if (троллейбус.штанги.Length == 2 && key_State[KeyBindings.Pantograph])
					{
						if (троллейбус.штанги[0].Опущена && троллейбус.штанги[1].Опущена)
						{
							троллейбус.штанги[0].НайтиПровод(мир.контактныеПровода);
							if (троллейбус.штанги[0].Провод != null) троллейбус.штанги[0].поднимается = true;
							троллейбус.штанги[1].НайтиПровод(мир.контактныеПровода);
							if (троллейбус.штанги[1].Провод != null) троллейбус.штанги[1].поднимается = true;
						}
						else
						{
							троллейбус.штанги[0].поднимается = false;
							троллейбус.штанги[1].поднимается = false;
						}
					}

					if (троллейбус.система_управления is Система_управления.РКСУ_Троллейбус)
					{
						var рКСУ = (Система_управления.РКСУ_Троллейбус)троллейбус.система_управления;
						if (key_State[KeyBindings.Reverser] && троллейбус.скорость == 0.0 && рКСУ.позиция_контроллера == 0)
							рКСУ.позиция_реверсора = -рКСУ.позиция_реверсора;

						if (key_State.IsDirtyPressed(KeyBindings.AirBrakeDown))
						{
							if (рКСУ.пневматический_тормоз > 0.0 && рКСУ.пневматический_тормоз < 1.0) рКСУ.пневматический_тормоз += 0.05;
						}
						else if (key_State.IsDirtyPressed(KeyBindings.AirBrakeUp) && рКСУ.пневматический_тормоз > 0.0)
						{
							рКСУ.пневматический_тормоз -= 0.05;
							if (рКСУ.пневматический_тормоз < 0.0) рКСУ.пневматический_тормоз = 0.0;
						}

						if (key_State[KeyBindings.AirBrakeDown])
						{
							if (рКСУ.позиция_контроллера > рКСУ.позиция_min) рКСУ.позиция_контроллера--;
							else if (рКСУ.пневматический_тормоз == 0.0) рКСУ.пневматический_тормоз = 0.05;
						}
						else if (key_State[KeyBindings.AirBrakeUp] && рКСУ.позиция_контроллера < рКСУ.позиция_max && рКСУ.пневматический_тормоз == 0.0)
							рКСУ.позиция_контроллера++;

                        if (key_State[KeyBindings.Neutral])
                        {
                            рКСУ.позиция_контроллера = 0;
                            рКСУ.пневматический_тормоз = 0.0;
                        }

                        if (key_State[KeyBindings.BatteryPower] && троллейбус.ах != null)
							троллейбус.ах.включён = !троллейбус.ах.включён;
					}

					if (троллейбус.система_управления is Система_управления.КП_Авто)
					{
						var кП = (Система_управления.КП_Авто)троллейбус.система_управления;
						if (key_State[KeyBindings.TransmissionDown] && кП.режим > 0 && ((кП.текущий_режим != "R" && кП.текущий_режим != "N") || (кП.положение_педалей == -1.0 && троллейбус.скорость == 0.0))) кП.режим--;
						if (key_State[KeyBindings.TransmissionUp] && кП.режим < кП.режимы.Length - 1 && ((кП.текущий_режим != "P" && кП.текущий_режим != "N") || (кП.положение_педалей == -1.0 && троллейбус.скорость == 0.0))) кП.режим++;

						if (key_State.IsDirtyPressed(KeyBindings.AirBrakeDown))
						{
							if (кП.положение_педалей <= 0.0) { кП.положение_педалей -= World.прошлоВремени * 5.0 / 3.0; if (кП.положение_педалей < -1.0) кП.положение_педалей = -1.0; }
							if (кП.положение_педалей > 0.0) { кП.положение_педалей -= World.прошлоВремени * 5.0 / 3.0; if (кП.положение_педалей < 0.0) { кП.положение_педалей = 0.0; key_State.keyticks[208] = 1; } }
						}
						else if (key_State.IsDirtyPressed(KeyBindings.AirBrakeUp))
						{
							if (кП.положение_педалей >= 0.0) { кП.положение_педалей += World.прошлоВремени * 5.0 / 3.0; if (кП.положение_педалей > 1.0) кП.положение_педалей = 1.0; }
							if (кП.положение_педалей < 0.0) { кП.положение_педалей += World.прошлоВремени * 5.0 / 3.0; if (кП.положение_педалей > 0.0) { кП.положение_педалей = 0.0; key_State.keyticks[200] = 1; } }
						}
                        if (key_State[KeyBindings.Neutral])
                        {
                            кП.режим = 2;          // "N"
                            кП.положение_педалей = 0.0;
                        }
                    }

					if (!fmouse)
					{
						if (key_State.IsDirtyPressed(KeyBindings.TurnLeft))  троллейбус.поворотРуля -= 0.3 * World.прошлоВремени;
						if (key_State.IsDirtyPressed(KeyBindings.TurnRight)) троллейбус.поворотРуля += 0.3 * World.прошлоВремени;
					}
					else if (!buttons[0]) троллейбус.поворотРуля += x * 0.001;

					if (key_State[KeyBindings.TurnSignalLeft])
					{
						if (троллейбус.указатель_поворота >= 0) { троллейбус.указатель_поворота = -1; троллейбус.аварийная_сигнализация = false; }
						else троллейбус.указатель_поворота = 0;
					}
					if (key_State[KeyBindings.TurnSignalRight])
					{
						if (троллейбус.указатель_поворота <= 0) { троллейбус.указатель_поворота = 1; троллейбус.аварийная_сигнализация = false; }
						else троллейбус.указатель_поворота = 0;
					}
					if (key_State[KeyBindings.Hazard])
					{
						if (троллейбус.аварийная_сигнализация) { троллейбус.аварийная_сигнализация = false; continue; }
						троллейбус.аварийная_сигнализация = true;
						троллейбус.указатель_поворота = 0;
					}
					continue;
				}

                // Джойстик-ветка для троллейбуса
                FilteredJoystickState fjs3 = joystick_FilteredStates[num3];
                JoystickState js3 = joystick_States[num3];
                PlayerBindings pb3 = PlayerBindingsStore.Get(pi);

                int pov2 = js3.GetPointOfViewControllers()[0];
                if (pov2 >= 0) pov2 = (int)Math.Round((double)pov2 * 1.0 / 4500.0);

                // ★ Читаем бинды один раз на игрока.
                int b3ToggleAuto = KeyBindings.JoyButtonFor(pi, "ToggleAuto");
                int b3Headlights = KeyBindings.JoyButtonFor(pi, "Headlights");
                int b3Power = KeyBindings.JoyButtonFor(pi, "Power");
                int b3Pantograph = KeyBindings.JoyButtonFor(pi, "Pantograph");
                int b3DoorsDriver = KeyBindings.JoyButtonFor(pi, "DoorsDriver");
                int b3DoorsAll = KeyBindings.JoyButtonFor(pi, "DoorsAll");
                int b3Reverser = KeyBindings.JoyButtonFor(pi, "Reverser");
                int b3TransUp = KeyBindings.JoyButtonFor(pi, "TransmissionUp");
                int b3TransDown = KeyBindings.JoyButtonFor(pi, "TransmissionDown");

                if (b3ToggleAuto >= 0 && fjs3[b3ToggleAuto])
                {
                    троллейбус.управление.автоматическое = !троллейбус.управление.автоматическое;
                    троллейбус.управление.ручное = !троллейбус.управление.ручное;
                }
                if (b3Headlights >= 0 && fjs3[b3Headlights])
                    троллейбус.включены_фары = !троллейбус.включены_фары;

                if (!троллейбус.управление.ручное) continue;

                if (b3Power >= 0 && fjs3[b3Power])
                    троллейбус.включен = !троллейбус.включен;

                if (b3Pantograph >= 0 && fjs3[b3Pantograph] && троллейбус.штанги.Length > 1)
                {
                    if (троллейбус.штанги[0].Опущена && троллейбус.штанги[1].Опущена)
                    {
                        троллейбус.штанги[0].НайтиПровод(мир.контактныеПровода);
                        if (троллейбус.штанги[0].Провод != null) троллейбус.штанги[0].поднимается = true;
                        троллейбус.штанги[1].НайтиПровод(мир.контактныеПровода);
                        if (троллейбус.штанги[1].Провод != null) троллейбус.штанги[1].поднимается = true;
                    }
                    else
                    {
                        троллейбус.штанги[0].поднимается = false;
                        троллейбус.штанги[1].поднимается = false;
                    }
                }

                if (b3DoorsDriver >= 0 && fjs3[b3DoorsDriver])
                {
                    if (!троллейбус.двери_водителя_закрыты) троллейбус.ОткрытьДвериВодителя(false);
                    else if (!троллейбус.двери_водителя_открыты) троллейбус.ОткрытьДвериВодителя(true);
                }
                if (b3DoorsAll >= 0 && fjs3[b3DoorsAll])
                {
                    if (!троллейбус.двери_закрыты) троллейбус.ОткрытьДвери(false);
                    else if (!троллейбус.двери_открыты) троллейбус.ОткрытьДвери(true);
                }

                // ★ Руль: если назначена ось — с неё. Иначе fallback на X-ось геймпада.
                if (pb3.SteerAxis >= 0)
                {
                    double steer = PlayerBindingsStore.GetAxisValue(js3, pb3.SteerAxis, pb3.SteerInvert) / 1024.0;
                    if (Math.Abs(steer) < 0.05) steer = 0;
                    троллейбус.поворотРуля += steer * 1.5 * World.прошлоВремени;
                }
                else
                {
                    if (!fjs3[4, false] && !fjs3[6, false])
                        троллейбус.поворотРуля += 0.5 * World.прошлоВремени * js3.X / 1024.0;
                }

                // ---------- РКСУ ----------
                if (троллейбус.система_управления is Система_управления.РКСУ_Троллейбус)
                {
                    var рКСУ2 = (Система_управления.РКСУ_Троллейбус)троллейбус.система_управления;

                    bool useAxes = (pb3.ThrottleAxis >= 0 || pb3.BrakeAxis >= 0);
                    if (useAxes)
                    {
                        double throttle = pb3.ThrottleAxis >= 0
                            ? (PlayerBindingsStore.GetAxisValue(js3, pb3.ThrottleAxis, pb3.ThrottleInvert) + 1024.0) / 2048.0
                            : 0.0;
                        double brake = pb3.BrakeAxis >= 0
                            ? (PlayerBindingsStore.GetAxisValue(js3, pb3.BrakeAxis, pb3.BrakeInvert) + 1024.0) / 2048.0
                            : 0.0;

                        if (throttle < 0.05) throttle = 0;
                        if (brake < 0.05) brake = 0;

                        if (brake > 0.05)
                        {
                            рКСУ2.позиция_контроллера = -2;
                            рКСУ2.пневматический_тормоз = brake * 0.6;
                        }
                        else
                        {
                            рКСУ2.позиция_контроллера = (int)Math.Round(throttle * 4.0);
                            рКСУ2.пневматический_тормоз = 0.0;
                        }
                    }
                    else
                    {
                        double rz = -1.0 * js3.RotationZ / 1024.0;
                        if (rz >= -0.6) { рКСУ2.позиция_контроллера = (int)(4.0 * rz); рКСУ2.пневматический_тормоз = 0.0; }
                        else { рКСУ2.позиция_контроллера = -2; рКСУ2.пневматический_тормоз = (0.0 - (rz + 0.6)) / 0.4; }
                    }

                    if (b3Reverser >= 0 && fjs3[b3Reverser]
                        && троллейбус.скорость == 0.0
                        && рКСУ2.позиция_контроллера == 0)
                        рКСУ2.позиция_реверсора = -рКСУ2.позиция_реверсора;
                }

                // ---------- КП_Авто (АКПП) ----------
                if (троллейбус.система_управления is Система_управления.КП_Авто)
                {
                    var кП2 = (Система_управления.КП_Авто)троллейбус.система_управления;

                    bool useAxes = (pb3.ThrottleAxis >= 0 || pb3.BrakeAxis >= 0);
                    if (useAxes)
                    {
                        double throttle = pb3.ThrottleAxis >= 0
                            ? (PlayerBindingsStore.GetAxisValue(js3, pb3.ThrottleAxis, pb3.ThrottleInvert) + 1024.0) / 2048.0
                            : 0.0;
                        double brake = pb3.BrakeAxis >= 0
                            ? (PlayerBindingsStore.GetAxisValue(js3, pb3.BrakeAxis, pb3.BrakeInvert) + 1024.0) / 2048.0
                            : 0.0;
                        кП2.положение_педалей = throttle - brake;
                    }
                    else
                    {
                        double rz = -1.0 * js3.RotationZ / 1024.0;
                        кП2.положение_педалей = rz;
                    }

                    if (b3TransDown >= 0 && fjs3[b3TransDown]
                        && кП2.режим > 0
                        && ((кП2.текущий_режим != "R" && кП2.текущий_режим != "N")
                            || (кП2.положение_педалей == -1.0 && троллейбус.скорость == 0.0)))
                        кП2.режим--;

                    if (b3TransUp >= 0 && fjs3[b3TransUp]
                        && кП2.режим < кП2.режимы.Length - 1
                        && ((кП2.текущий_режим != "P" && кП2.текущий_режим != "N")
                            || (кП2.положение_педалей == -1.0 && троллейбус.скорость == 0.0)))
                        кП2.режим++;
                }

                switch (pov2)
                {
                    case 0: троллейбус.указатель_поворота = 0; троллейбус.аварийная_сигнализация = false; break;
                    case 2: троллейбус.указатель_поворота = 1; троллейбус.аварийная_сигнализация = false; break;
                    case 4: троллейбус.указатель_поворота = 0; троллейбус.аварийная_сигнализация = true; break;
                    case 6: троллейбус.указатель_поворота = -1; троллейбус.аварийная_сигнализация = false; break;
                }
            }
            NetworkSend();
        }
        public static int _deviceLostFailCount = 0;
        public void Render()
		{
            NetworkApply();
            NetworkSend();
            SyncRemoteMarkers();
            if (MyDirect3D.device == null) return;
            if (!MainForm.in_editor)
            {
                if (MainForm.instance == null) return;
                if (MainForm.instance.WindowState == FormWindowState.Minimized) return;
                if (!MainForm.instance.Visible) return;

                if ((DateTime.Now - MainForm.last_restore_time).TotalMilliseconds < 500)
                    return;

                bool deviceLost;
                try { deviceLost = MyDirect3D._newDevice.IsDeviceLost; }
                catch (SlimDX.Direct3D9.Direct3D9Exception)
                {
                    Game._deviceLostFailCount++;
                    if (Game._deviceLostFailCount == 1)
                        Logger.Log("Game.Render", "Device is not available, pausing render");
                    return;
                }
                Game._deviceLostFailCount = 0;

                if (deviceLost)
                {
                    if (!MyDirect3D.EnsureDeviceReady())
                        return;
                }

                try
                {
                    MyDirect3D._newDevice.BeginScene();
                    MyDirect3D.ResetViewports(игроки.Length);
                    MyDirect3D.SetViewport(-1);
                    MyDirect3D.device.Clear(ClearFlags.ZBuffer | ClearFlags.Target, 0, 1f, 0);
                }
                catch (SlimDX.Direct3D9.Direct3D9Exception ex)
                {
                    Logger.Log("Game.Render.BeginScene", ex.Message);
                    return;
                }

                if (!активна) { menu.Draw(); MyDirect3D._newDevice.EndScene(); return; }
            }
            for (int i = 0; i < игроки.Length; i++)
			{
				MyDirect3D.SetViewport(i);
				MyDirect3D.device.Clear(ClearFlags.ZBuffer | ClearFlags.Target, 46335, 1f, 0);
				игроки[i].cameraPosition.Add(ref игроки[i].cameraPositionChange);
				игроки[i].cameraPositionChange.Divide(3.0);
				игроки[i].cameraRotation.Add(ref игроки[i].cameraRotationChange);
				игроки[i].cameraRotationChange.Divide(3.0);
				if (Math.Abs(игроки[i].cameraRotation.x) > Math.PI) игроки[i].cameraRotation.x -= Math.PI * 2.0 * Math.Sign(игроки[i].cameraRotation.x);
				if (Math.Abs(игроки[i].cameraRotation.y) > Math.PI / 2.0) игроки[i].cameraRotation.y = Math.PI / 2.0 * Math.Sign(игроки[i].cameraRotation.y);
				MyDirect3D.SetCameraPos(игроки[i].cameraPosition, игроки[i].cameraRotation);
				col = (int)Math.Floor(игроки[i].cameraPosition.x / Ground.grid_size);
				row = (int)Math.Floor(игроки[i].cameraPosition.z / Ground.grid_size);
				MyDirect3D.ComputeFrustum();

                // земля
                // Material oldMat = MyDirect3D.device.Material;
                // Material groundMat = new Material();
                // // ★ Базовые значения. Умножение на light_intency будет внутри Ground.cs
                // groundMat.Diffuse = new Color4(1.0f, 1.0f, 1.0f);
                // groundMat.Ambient = new Color4(0.6f, 0.6f, 0.6f);
                // groundMat.Emissive = new Color4(0f, 0f, 0f);
                // groundMat.Specular = new Color4(0f, 0f, 0f);
                // groundMat.Power = 1f;
                //
                // MyDirect3D.device.Material = groundMat;
                // мир.земля.Render();
                // MyDirect3D.device.Material = oldMat;

                Material oldMat = MyDirect3D.device.Material;
                Material groundMat = new Material();
                // ★ Базовые значения — без множителя l.
                //   Модуляция яркости происходит в Ground.AdjustMaterial.
                groundMat.Diffuse = new Color4(1.0f, 1.0f, 1.0f);
                groundMat.Ambient = new Color4(0.6f, 0.6f, 0.6f);
                groundMat.Emissive = new Color4(0f, 0f, 0f);
                groundMat.Specular = new Color4(0f, 0f, 0f);
                groundMat.Power = 1f;
			   
                MyDirect3D.device.Material = groundMat;
                мир.земля.Render();
                MyDirect3D.device.Material = oldMat;


                // остальное из RenderMeshes2 — skybox:
                if (SkyBox.draw) мир.skybox.Render();

                мир.RenderMeshes();
                RenderRemoteTransports();
                MeshObject.RenderList();
                MyDirect3D.Alpha = true;
				мир.RenderMeshesA();
				MeshObject.RenderListA();
				MyDirect3D.Alpha = false;


                if (show_transport_info && игроки[i].управляемыйОбъект != null)
				{
					// HUD транспорта (без изменений в логике)
					Transport transport = (Transport)игроки[i].управляемыйОбъект;
					string text = (transport.скорость * 3.6).ToString("###0.00");
					string text2 = (!transport.управление.автоматическое) ? (transport.управление.ручное ? Localization.current_.ctrl_m : "-") : (transport.управление.ручное ? Localization.current_.ctrl_s : Localization.current_.ctrl_a);

					if (MainForm.debug)
					{
						string dbg = "\nCS: " + (transport.currentStop?.название ?? "") + "\nNS: " + (transport.nextStop?.название ?? "") + "\nSI: " + transport.stopIndex
							+ "\n\nX: " + transport.Координаты3D.x.ToString("#0.0") + "\nY: " + transport.Координаты3D.y.ToString("#0.0") + "\nZ: " + transport.Координаты3D.z.ToString("#0.0")
							+ "\nrY: " + (transport.direction * 180.0 / Math.PI).ToString("#0.0") + "\nrZ: " + (transport.НаправлениеY * 180.0 / Math.PI).ToString("#0.0");
                        DrawHudText(dbg, 420 + MyDirect3D.device.Viewport.X, 15 + MyDirect3D.device.Viewport.Y, Color.Black);
					}
                    

                    if (transport is Трамвай)
					{
						var трамвай = (Трамвай)transport;
						string ctrl = "-";
						if (трамвай.система_управления is Система_управления.РКСУ_Трамвай)
						{
							var р = (Система_управления.РКСУ_Трамвай)трамвай.система_управления;
							switch (р.позиция_контроллера)
							{
							case -5: ctrl = "ТР"; break; case -4: ctrl = "Т4"; break; case -3: ctrl = "Т3"; break;
							case -2: ctrl = "Т2"; break; case -1: ctrl = "Т1"; break; case 0: ctrl = "0"; break;
							case 1: ctrl = "М"; break; case 2: ctrl = "Х1"; break; case 3: ctrl = "Х2"; break; case 4: ctrl = "Х3"; break;
							}
							ctrl += "\n" + Localization.current_.reverse + ": " + (р.позиция_реверсора == 1 ? Localization.current_.forward : р.позиция_реверсора == -1 ? Localization.current_.back : "0");
						}
						ctrl += "\n" + (трамвай.токоприёмник.поднят ? Localization.current_.tk_on : Localization.current_.tk_off)
							+ "\n" + Localization.current_.parking_brake + " " + (трамвай.stand_brake ? Localization.current_.enable : Localization.current_.disable);
						string route = трамвай.маршрут.number + (трамвай.в_парк ? " (" + Localization.current_.route_in_park + ")" : "");
						if (трамвай.наряд != null)
						{
							route += "\n" + Localization.current_.order + ": " + трамвай.наряд.маршрут.number + "/" + трамвай.наряд.номер;
							if (трамвай.рейс != null)
							{
								if (мир.time < трамвай.рейс.время_отправления) route += "\n" + Localization.current_.departure_time + ": " + трамвай.рейс.str_время_отправления;
								route += "\n" + Localization.current_.arrival_time + ": " + трамвай.рейс.str_время_прибытия;
                                if (трамвай.рейс_index < трамвай.рейс.pathes.Length - 1 && трамвай.передняя_ось.текущий_рельс.следующие_рельсы.Length > 1 && (трамвай.рейс_index > 0 || трамвай.передняя_ось.текущий_рельс == трамвай.рейс.pathes[0]))
                                {
                                    Road road = трамвай.рейс.pathes[трамвай.рейс_index + 1];
                                    string text7 = Localization.current_.nr_pryamo;
                                    if (road.кривая)
                                    {
                                        if (road.СтепеньПоворота0 > 0.0)
                                        {
                                            text7 = Localization.current_.nr_right;
                                        }
                                        else if (road.СтепеньПоворота0 < 0.0)
                                        {
                                            text7 = Localization.current_.nr_left;
                                        }
                                    }
                                    route = route + "\n" + Localization.current_.nr + ": " + text7;
                                }
                            }
						}
                        DrawHudText(
                            Localization.current_.tram_control + ": " + text2 + "\n" + Localization.current_.ctrl_pos + ": " + ctrl
							+ "\n" + Localization.current_.speed + ": " + text + " " + Localization.current_.speed_km
							+ "\n" + Localization.current_.route + ": " + route,
							15 + MyDirect3D.device.Viewport.X, 15 + MyDirect3D.device.Viewport.Y, Color.Black);
					}
					else if (transport is Троллейбус)
					{
						var троллейбус = (Троллейбус)transport;
						string info = "-";
						string title = "неизвестно чем";
						if (троллейбус.система_управления is Система_управления.РКСУ_Троллейбус)
						{
							title = Localization.current_.trol_control;
							var р = (Система_управления.РКСУ_Троллейбус)троллейбус.система_управления;
							info = "\n" + Localization.current_.ctrl_pos + ": ";
							switch (р.позиция_контроллера)
							{
							case -2: info += "Т2"; break; case -1: info += "Т1"; break; case 0: info += "0"; break;
							case 1: info += "М"; break; case 2: info += "Х1"; break; case 3: info += "Х2"; break; case 4: info += "Х3"; break;
							}
							info += "\n" + Localization.current_.air_brake + ": " + (р.пневматический_тормоз * 100.0).ToString("0") + "%";
							info += "\n" + Localization.current_.reverse + ": " + (р.позиция_реверсора == 1 ? Localization.current_.forward : р.позиция_реверсора == -1 ? Localization.current_.back : "0");
							info += "\n" + (троллейбус.штанги_подняты ? Localization.current_.st_on : Localization.current_.st_off);
							info += "\n" + Localization.current_.trol + " " + (троллейбус.включен ? Localization.current_.enable : Localization.current_.disable);
						}
						else if (троллейбус.система_управления is Система_управления.КП_Авто)
						{
							title = Localization.current_.bus_control;
							var к = (Система_управления.КП_Авто)троллейбус.система_управления;
							info = "\n" + Localization.current_.gmod + ": " + к.текущий_режим + "\n" + Localization.current_.cur_pos + ": " + к.текущая_передача + "\n" + Localization.current_.pedal_pos + ": ";
							if (к.положение_педалей > 0.0) info += Localization.current_.gas + " ";
							if (к.положение_педалей < 0.0) info += Localization.current_.brake + " ";
							info += (Math.Abs(к.положение_педалей) * 100.0).ToString("0") + "%\n" + Localization.current_.engine + " " + (троллейбус.включен ? Localization.current_.enable : Localization.current_.disable);
						}
						info += "\n" + Localization.current_.parking_brake + " " + (троллейбус.stand_brake ? Localization.current_.enable : Localization.current_.disable);
						info += "\n" + Localization.current_.sterling + ": " + (троллейбус.поворотРуля > 0.0 ? (троллейбус.поворотРуля * 180.0 / Math.PI).ToString("0") + "° " + Localization.current_.ster_r
							: троллейбус.поворотРуля < 0.0 ? ((-троллейбус.поворотРуля) * 180.0 / Math.PI).ToString("0") + "° " + Localization.current_.ster_l
							: Localization.current_.nr_pryamo);
						string route = троллейбус.маршрут.number + (троллейбус.в_парк ? " (" + Localization.current_.route_in_park + ")" : "");
						if (троллейбус.наряд != null)
						{
							route += "\n" + Localization.current_.order + ": " + троллейбус.наряд.маршрут.number + "/" + троллейбус.наряд.номер;
							if (троллейбус.рейс != null)
							{
								if (мир.time < троллейбус.рейс.время_отправления) route += "\n" + Localization.current_.departure_time + ": " + троллейбус.рейс.str_время_отправления;
								route += "\n" + Localization.current_.arrival_time + ": " + троллейбус.рейс.str_время_прибытия;
                                if (троллейбус.рейс_index < троллейбус.рейс.pathes.Length - 1 && троллейбус.положение.Дорога != null && троллейбус.положение.Дорога.следующиеДороги.Length > 1 && (троллейбус.рейс_index > 0 || троллейбус.положение.Дорога == троллейбус.рейс.pathes[0]))
                                {
                                    Road road2 = троллейбус.рейс.pathes[троллейбус.рейс_index + 1];
                                    string text13 = Localization.current_.nr_pryamo;
                                    if (road2.кривая)
                                    {
                                        if (road2.СтепеньПоворота0 > 0.0)
                                        {
                                            text13 = Localization.current_.nr_right;
                                        }
                                        else if (road2.СтепеньПоворота0 < 0.0)
                                        {
                                            text13 = Localization.current_.nr_left;
                                        }
                                    }
                                    route = route + "\n" + Localization.current_.nr + ": " + text13;
                                }
                            }
						}
                        DrawHudText(
                            title + ": " + text2 + info
							+ "\n" + Localization.current_.speed + ": " + text + " " + Localization.current_.speed_km
							+ "\n" + Localization.current_.route + ": " + route,
							15 + MyDirect3D.device.Viewport.X, 15 + MyDirect3D.device.Viewport.Y, Color.Black);
					}
				}

				if (show_time
				    && !MainForm.in_editor
				    && MyDirect3D.device.Viewport.X + MyDirect3D.device.Viewport.Width == MyDirect3D.Window_Width
				    && MyDirect3D.device.Viewport.Y == 0)
				{
                    DrawHudText(ConvertTime.TimeFromSeconds(мир.time % 86400.0), MyDirect3D.Window_Width - 105, 15, Color.Black);
				}
				if (MainForm.debug && show_transport_info)
				{
					string dbg = "\ndTmax: " + World.dtmax.ToString("#0.000") + "\nFPS: " + MyDirect3D._newDevice.FPS.ToString("  00")
						+ "\nX: " + MyDirect3D.Camera_Position.x.ToString("#0.0") + "\nY: " + MyDirect3D.Camera_Position.y.ToString("#0.0") + "\nZ: " + MyDirect3D.Camera_Position.z.ToString("#0.0")
						+ "\nrY: " + MyDirect3D.Camera_Rotation.x.ToString("#0.000") + "\nrZ: " + MyDirect3D.Camera_Rotation.y.ToString("#0.000");
                    DrawHudText(dbg, new Rectangle(MyDirect3D.Window_Width - 160, 15, 160, 500), DrawTextFormat.Right, Color.Black);
				}
                // ──────── Сетевой HUD — рисуется ВСЕГДА, если сеть включена ────────
                if (MainForm.Net != null && MainForm.Net.Role != NetRole.Off && show_transport_info && show_server_info)
                {
                    string role = MainForm.Net.Role == NetRole.Host ? "HOST" : "CLIENT";
                    string status;
                    if (MainForm.Net.Connected)
                        status = role + " #" + MainForm.Net.MyPlayerId
                               + " | Игроков: " + (1 + _remotePlayers.Count);
                    else if (MainForm.Net.Role == NetRole.Host)
                        status = role + " #" + MainForm.Net.MyPlayerId + " | ожидание игроков";
                    else
                        status = role + " | Соединение…";

                    if (_remotePlayers.Count > 0)
                    {
                        status += "\n";
                        foreach (var kv in _remotePlayers)
                        {
                            var v = kv.Value;
                            double dx = v.Position.x - игроки[i].cameraPosition.x;
                            double dy = v.Position.y - игроки[i].cameraPosition.y;
                            double dz = v.Position.z - игроки[i].cameraPosition.z;
                            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);

                            string kind = v.HasTransport ? "(в транспорте)" : "(камера)";
                            status += "  • " + v.Name + " " + kind + " " + dist.ToString("0") + "м\n";
                        }
                    }

                    // ★ Рисуем вьюпорт-относительно и с внутренним отступом,
                    //   чтобы текст не залезал на часы (правый верхний угол) и не вылезал
                    //   за границы области своего игрока.
                    int vx = MyDirect3D.device.Viewport.X;
                    int vy = MyDirect3D.device.Viewport.Y;
                    int vw = MyDirect3D.device.Viewport.Width;

                    // Оценка ширины строки — ограничим блок, чтобы не выходил за вьюпорт.
                    int hudW = Math.Min(360, vw - 20);
                    int hudX = vx + vw - hudW - 10;

                    // Смещаем по вертикали ниже часов (часы рисуются в y≈15).
                    int hudY = vy + 55;

                    // Если вьюпорт совсем маленький — не даём координате уехать в минус.
                    if (hudX < vx + 10) hudX = vx + 10;

                    // Рисуем в прямоугольнике — DrawHudText сам обрежет слишком длинные строки.
                    var rect = new Rectangle(hudX, hudY, hudW, 200);
                    DrawHudText(status, rect, DrawTextFormat.Left, Color.White);
                }
            }
			MyFeatures.MakeScreenshot(request: false);
            MyDirect3D._newDevice.EndScene();
		}

		public void RenderMain() { /* не используется; оставлен как был для совместимости */ }

		public void RenderThread() { /* как было */ }

        /// <summary>
        /// Отрисовка HUD-текста с опциональной обводкой.
        /// Обводка рисуется 8 смещёнными копиями под цвет заливки, затем
        /// сверху — основной цвет. Значительно улучшает читаемость на
        /// пёстром фоне (трава, рельсы).
        /// </summary>
        private void DrawHudText(string text, int x, int y, Color color)
        {
            UpdateHudFontChoice();
            var font = _useSmallFont && MyGUI.default_font_small != null
                ? MyGUI.default_font_small
                : MyGUI.default_font;
            if (MyGUI.text_outline)
            {
                Color halo = Color.FromArgb(200, Color.White);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (dx != 0 || dy != 0)
                            font.DrawString(null, text, x + dx, y + dy, halo);
            }

            font.DrawString(null, text, x, y, color);
        }

        private void DrawHudText(string text, Rectangle rect, DrawTextFormat fmt, Color color)
        {
            UpdateHudFontChoice();
            var font = _useSmallFont && MyGUI.default_font_small != null
                ? MyGUI.default_font_small
                : MyGUI.default_font;
            if (MyGUI.text_outline)
            {
                Color halo = Color.FromArgb(200, Color.White);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (dx != 0 || dy != 0)
                            font.DrawString(null, text, new Rectangle(rect.X + dx, rect.Y + dy, rect.Width, rect.Height), fmt, halo);
            }

            font.DrawString(null, text, rect, fmt, color);
        }

        private bool _useSmallFont = false;
        private int _lastFontCheckW = 0;
        private int _lastFontCheckH = 0;

        private void UpdateHudFontChoice()
        {
            int w = MyDirect3D.Window_Width;
            int h = MyDirect3D.Window_Height;

            // Проверяем при смене разрешения — не каждый кадр.
            if (w == _lastFontCheckW && h == _lastFontCheckH) return;
            _lastFontCheckW = w;
            _lastFontCheckH = h;

            // Порог: если меньше 1280x720 — берём мелкий шрифт.
            _useSmallFont = (w < 1280 || h < 720);
        }

        private void Привязывать(Игрок игрок)
        {
            if (игрок.объектПривязки != null)
            {
                // ПКМ отвязывает только камеру. Транспорт остаётся под управлением
                // игрока (управляемыйОбъект не сбрасываем).
                // Полная отвязка транспорта — по F9 (DetachTransport).
                игрок.объектПривязки = null;
                return;
            }

            double num = 200.0;
            IVector объектПривязки = null;
            IControlledObject controlledObject = null;
            foreach (Transport item in мир.транспорты)
            {
                double modulus = (item.position - игрок.cameraPosition.XZPoint).Modulus;
                if (modulus < num) { num = modulus; объектПривязки = item; controlledObject = item; }
            }
            игрок.объектПривязки = объектПривязки;
            if (игрок.управляемыйОбъект != null && игрок.управляемыйОбъект != controlledObject)
                игрок.управляемыйОбъект.управление = Управление.Автоматическое;
            игрок.управляемыйОбъект = controlledObject;
        }

        public void Сохранить(string filename) { }
	}
}