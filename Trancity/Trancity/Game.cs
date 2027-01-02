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
    public static class GameSettings
    {
        public const float DefaultRenderDistance = 4000.0f; // ★ Стандартная дальность
        public const float DefaultFOV = 140f - 53.13f;             // Обратная шкала сохраняет исходный угол 53.13°

        
        public static float RenderDistance = 4000.0f; // Дальность прорисовки объектов (метры)
        public static float FOV = DefaultFOV;             // Значение в меню. Проекция использует обратную шкалу.
        public static bool UseLOD = true;
        public static float ProjectionFOV => 140f - FOV;
        public static bool ShowDetails(double distance) => !UseLOD || distance <= 850.0;
        [ThreadStatic] internal static bool StaticDetails;
        public static float GameSpeed = 1.0f;
    }
    public class Game
	{
        internal System.Windows.Forms.MethodInvoker RenderEditorContacts;
        internal Светофор EditorLight;
        internal System.Windows.Forms.MethodInvoker RenderWirePreview;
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



		private const int num = 1024;

		public static bool fmouse;

		public MyMenu menu;

		public static int col;

		public static int row;


        // ★ Режим рулевого управления клавиатурой.
        //   false — текущее поведение (руль крутится, само возвращается / остаётся).
        //   true  — руль НЕ возвращается сам. Держим ←/→ чтобы крутить,
        //           Пробел плавно возвращает руль к 0, Shift ускоряет вращение
        //           и возврат в 3 раза.
        public static bool keyboard_steering_hold_mode = false;

        // Флаги HUD (переключаются F7/F8)
        public static bool show_transport_info = true;
        public static bool show_server_info = true;
        public static bool show_time = true;

        private int _lastHudUpdateTick = 0;
        private string _hudTramText = "";
        private string _hudSpeedText = "";
        private string _hudRouteText = "";
        private string _hudTimeText = "";
        private string _hudNetText = "";
        private string _hudDebugText = "";
        private string _hudTransportDebugText = "";

        public static bool text_outline = false;   // было true

        private int _netSendCounter = 0;

        // ═══════════════════════════════════════════════════════════════════
        //  ★ Диагностика мыши/тачпада. Логирует только аномалии.
        // ═══════════════════════════════════════════════════════════════════
        private static int _mouseDiag_lastTick = 0;
        private static int _mouseDiag_linesThisSec = 0;
        private static readonly bool[] _mouseDiag_lastBtn = new bool[8];
        private static int _mouseDiag_lastX = 0;
        private static int _mouseDiag_lastY = 0;
        private static int _mouseDiag_lastZ = 0;

        private int _lastHudDrawTick = 0;

        /// <summary>
        /// Вызывается каждый кадр из Process_Input, когда есть mouse_State.
        /// Логирует:
        ///  - смену состояния кнопок;
        ///  - большие одиночные дельты по осям (дребезг);
        ///  - накопленный дрейф оси от 0 (не возвращается к нулю);
        ///  - z (колесо), если он не ноль.
        /// Rate-limit: не больше 20 строк в секунду.
        /// </summary>
        private static void MouseDiag_Tick(MouseState state, bool[] buttons,
                                           int x, int y, int z)
        {
            int now = Environment.TickCount;
            if (now - _mouseDiag_lastTick >= 1000)
            {
                _mouseDiag_lastTick = now;
                _mouseDiag_linesThisSec = 0;
            }
            if (_mouseDiag_linesThisSec >= 20) return;

            // 1) Кнопки — логируем ЛЮБУЮ смену состояния.
            for (int b = 0; b < buttons.Length && b < _mouseDiag_lastBtn.Length; b++)
            {
                if (buttons[b] != _mouseDiag_lastBtn[b])
                {
                    Logger.Log("MouseDiag",
                        "button[" + b + "] " + (_mouseDiag_lastBtn[b] ? "up" : "down")
                        + "  x=" + x + " y=" + y + " z=" + z);
                    _mouseDiag_lastBtn[b] = buttons[b];
                    _mouseDiag_linesThisSec++;
                }
            }

            // 2) Оси — большие одиночные значения.
            const int SPIKE = 100;
            if (Math.Abs(x) > SPIKE || Math.Abs(y) > SPIKE)
            {
                Logger.Log("MouseDiag",
                    "axis spike: x=" + x + " y=" + y + " z=" + z);
                _mouseDiag_linesThisSec++;
            }

            // 3) Ось держится в стороне от нуля — дрейф.
            //    Если за 5 кадров подряд x/y одинакового знака и не ноль —
            //    тачпад «залип».
            bool driftX = (x != 0 && Math.Sign(x) == Math.Sign(_mouseDiag_lastX)
                           && Math.Abs(x) > 3);
            bool driftY = (y != 0 && Math.Sign(y) == Math.Sign(_mouseDiag_lastY)
                           && Math.Abs(y) > 3);

            // 4) Колесо.
            bool zActive = (z != 0);

            if (driftX || driftY || zActive)
            {
                Logger.Log("MouseDiag",
                    "drift: x=" + x + " y=" + y + " z=" + z
                    + (driftX ? "  [x-drifting]" : "")
                    + (driftY ? "  [y-drifting]" : ""));
                _mouseDiag_linesThisSec++;
            }

            _mouseDiag_lastX = x;
            _mouseDiag_lastY = y;
            _mouseDiag_lastZ = z;
        }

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
            public string RouteNumber;
            public string OrderNumber;
            private double _lastMarkerYaw = double.NaN;

            private Transport _visual;
            private string _visualKey;
            private bool _hasVisualPlaced = false;
            private Double3DPoint _lastVisualPlaced;
            private Road _lastVisualRoad;

            private Route _lastAppliedRoute;
            private Order _lastAppliedOrder;

            private Объект _marker;
            private bool _hasMarkerPlaced = false;
            private Double3DPoint _lastMarkerPlaced;

            private static int _resolveState = 0;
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
                if (string.IsNullOrEmpty(name)) return null;
                var list = (type == 0) ? Модели.Трамваи
                         : (type == 1) ? Модели.Троллейбусы
                         : Модели.Автобусы;

                for (int i = 0; i < list.Count; i++)
                    if (list[i].name == name) return list[i];

                if (list.Count > 0)
                {
                    Logger.Log("RemotePlayer",
                        "model '" + name + "' (type " + type + ") not installed, " +
                        "falling back to '" + list[0].name + "'");
                    return list[0];
                }
                return null;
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

            /// <summary>
            /// ★ Применяет маршрут/наряд к визуалу. Ищем по номерам в своих
            ///   маршрутах, потому что индексы у клиента и хоста могут не совпадать.
            /// </summary>
            private void ApplyRouteAndOrder(World world)
            {
                if (_visual == null) return;

                Route foundRoute = null;
                if (!string.IsNullOrEmpty(RouteNumber) && world.маршруты != null)
                {
                    for (int i = 0; i < world.маршруты.Length; i++)
                    {
                        var r = world.маршруты[i];
                        if (r != null && r.number == RouteNumber) { foundRoute = r; break; }
                    }
                }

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

            public void SyncWorldMarker(World world)
            {
                if (!IsFinite(Position))
                {
                    Logger.Log("RemotePlayer", "bad position received, skipping sync");
                    return;
                }

                if (HasTransport)
                    TouchedByPlayer = true;

                // ────────────────────────────────────────────────────────────
                //  Транспорт есть.
                // ────────────────────────────────────────────────────────────
                if (HasTransport)
                {
                    string wantKey = TransportType + "|" + (ModelName ?? "");
                    if (_visual == null || _visualKey != wantKey)
                    {
                        _visual = CreateVisual(world);
                        _visualKey = wantKey;
                        _hasVisualPlaced = false;
                        _lastVisualRoad = null;
                        _lastAppliedRoute = null;
                        _lastAppliedOrder = null;

                        if (_visual != null)
                        {
                            try { _visual.CreateMesh(world); }
                            catch (Exception ex) { Logger.Log("RemotePlayer", "CreateMesh: " + ex.Message); }

                            try { _visual.UpdateBoundigBoxes(world); } catch { }

                            ApplyRouteAndOrder(world);
                        }
                    }

                    if (_visual != null)
                    {
                        bool shouldUpdate = !_hasVisualPlaced;

                        if (!shouldUpdate)
                        {
                            double dx = Position.x - _lastVisualPlaced.x;
                            double dz = Position.z - _lastVisualPlaced.z;
                            if ((dx * dx + dz * dz) > 0.5 * 0.5)
                                shouldUpdate = true;
                        }

                        Положение pos = default(Положение);
                        try
                        {
                            var pt = new DoublePoint(Position.x, Position.z);
                            if (_visual is Трамвай)
                                pos = world.Найти_ближайшее_положение(pt, world.Рельсы);
                            else
                                pos = world.Найти_ближайшее_положение(pt, world.Дороги);
                        }
                        catch { }

                        if (!shouldUpdate && pos.Дорога != null && pos.Дорога != _lastVisualRoad)
                            shouldUpdate = true;

                        if (shouldUpdate && pos.Дорога != null)
                        {
                            try
                            {
                                _visual.SetPosition(pos.Дорога, pos.расстояние, pos.отклонение,
                                                    Double3DPoint.Zero, DoublePoint.Zero, world);
                                _lastVisualRoad = pos.Дорога;
                                _lastVisualPlaced = Position;
                                _hasVisualPlaced = true;

                                try { _visual.UpdateBoundigBoxes(world); } catch { }
                            }
                            catch (Exception ex)
                            {
                                Logger.Log("RemotePlayer", "SetPosition: " + ex.Message);
                            }
                        }

                        ApplyRouteAndOrder(world);

                        _visual.скорость = Speed;
                        _visual.включен = (Flags & NetBinary.FlagPowered) != 0;
                        _visual.включены_фары = (Flags & NetBinary.FlagHeadlights) != 0;
                        _visual.аварийная_сигнализация = (Flags & NetBinary.FlagHazard) != 0;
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
                            // Не применять передачу отдельно от повреждённого режима.
                            if (кпа.ДопустимыйРежим(ctrl))
                            {
                                кпа.режим = ctrl;
                                кпа.передача = rev;
                            }
                        }

                        if (_visual is Трамвай тр2 && тр2.токоприёмник != null)
                            тр2.токоприёмник.поднимается = (Flags & NetBinary.FlagPantograph) != 0;
                        else if (_visual is Троллейбус тб2 && тб2.штанги != null)
                        {
                            bool raised = (Flags & NetBinary.FlagPantograph) != 0;
                            foreach (var sh in тб2.штанги) sh.поднимается = raised;
                        }
                    }
                }
                else
                {
                    if (_visual != null)
                    {
                        _visual = null;
                        _visualKey = null;
                        _hasVisualPlaced = false;
                        _lastVisualRoad = null;
                        _lastAppliedRoute = null;
                        _lastAppliedOrder = null;
                    }
                }

                // ────────────────────────────────────────────────────────────
                //  Маркер.
                // ────────────────────────────────────────────────────────────
                string markerModel = ResolveMarkerFile();
                if (markerModel == null) return;

                double markerY = Position.y + (HasTransport ? 4.5 : 1.0);
                var markerPos = new Double3DPoint(Position.x, markerY, Position.z);

                bool needRecreate = false;
                if (_marker == null || !_hasMarkerPlaced)
                {
                    needRecreate = true;
                }
                else
                {
                    double dx = markerPos.x - _lastMarkerPlaced.x;
                    double dy = markerPos.y - _lastMarkerPlaced.y;
                    double dz = markerPos.z - _lastMarkerPlaced.z;
                    if ((dx * dx + dy * dy + dz * dz) >= 1.0)
                        needRecreate = true;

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
                _lastVisualRoad = null;
                _lastAppliedRoute = null;
                _lastAppliedOrder = null;
                _hasMarkerPlaced = false;
                _lastMarkerYaw = double.NaN;
            }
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
            // ★ Не работаем, пока DirectInput не готов (не Acquire-нут или потерян).
            if (MyDirectInput.Mouse_State == null || MyDirectInput.Key_State == null)
                return;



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
          //  MouseDiag_Tick(mouse_State, buttons, x, y, z); //лог мыши

            if (MyDirectInput.alt_f4) return;
			if (!активна) menu.Refresh();

            int DeviceFor(Игрок player)
            {
                for (int i = 0; i < joystickDevices.Length; i++)
                    if (joystick_States[i] != null && player.inputGuid == deviceGuids[i]) return i;
                return -1;
            }

            bool GlobalAction(string name)
            {
                if (игроки == null || игроки.Length == 0) return key_State[KeyBindings.ByName(name).Current];
                foreach (var player in игроки)
                {
                    int device = DeviceFor(player);
                    if (PlayerBindingsStore.Get(player.bindingIndex).Pressed(name, key_State,
                        device < 0 ? null : joystick_FilteredStates[device])) return true;
                }
                return false;
            }
			// --- Глобальные переключатели HUD (работают всегда) ---
			if (GlobalAction("ToggleTransportHUD")) show_transport_info = !show_transport_info;
			if (GlobalAction("ToggleTimeHUD"))      show_time = !show_time;
			if (GlobalAction("ToggleDebug"))        MainForm.debug = !MainForm.debug;
            if (GlobalAction("ToggleTextOutline")) MyGUI.text_outline = !MyGUI.text_outline;
            if (GlobalAction("Screenshot"))         MyFeatures.MakeScreenshot(request: true);
            if (key_State[Key.F5]) show_server_info = !show_server_info;
          //  if (key_State[Key.F4]) keyboard_steering_hold_mode = !keyboard_steering_hold_mode;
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
			if (GlobalAction("LightUp"))
			{
				MyDirect3D.light_intency = Math.Min(MyDirect3D.light_intency + 0.1f, 1f);
				flag = true;
			}
			if (GlobalAction("LightDown"))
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

			if (!активна) return;

			if (GlobalAction("ToggleCamera")) MyDirect3D.вид_сверху = !MyDirect3D.вид_сверху;

            Игрок[] array = игроки;

            foreach (Игрок игрок in array)
            {
                int pi = игрок.bindingIndex;
                int deviceIndex = DeviceFor(игрок);
                var pad = deviceIndex < 0 ? null : joystick_FilteredStates[deviceIndex];
                var js = deviceIndex < 0 ? null : joystick_States[deviceIndex];
                var profile = PlayerBindingsStore.Get(pi);
                bool Press(string action) => profile.Pressed(action, key_State, pad);
                bool Held(string action) => profile.Pressed(action, key_State, pad, true);
                // --- F9: открепиться от транспорта ---
                if (Press("DetachTransport") && игрок.управляемыйОбъект != null)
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

                if ((buttons[1] && !_lastMouseButtons[1]) || Press("JoystickAttach"))
                    Привязывать(игрок, key_State.IsDirtyPressed(Key.LeftShift) || key_State.IsDirtyPressed(Key.RightShift));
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
                // Оси руля и педалей управляют камерой только при явной команде.
                if (js != null && Held("JoystickLookModifier"))
                {
                    var rotation = new DoublePoint(игрок.cameraRotation.x);
                    var delta = new DoublePoint(игрок.cameraPositionChange.x, игрок.cameraPositionChange.z) / rotation;
                    delta.x -= 0.2 * js.Y / MyDirectInput.AxisRange;
                    delta.y -= 0.5 * js.X / MyDirectInput.AxisRange;
                    игрок.cameraPositionChange.x = (delta * rotation).x;
                    игрок.cameraPositionChange.z = (delta * rotation).y;
                    int[] hats = js.GetPointOfViewControllers();
                    if (hats.Length > 0) игрок.cameraPositionChange.y += hats[0] == 0 ? 0.04 : hats[0] == 18000 ? -0.04 : 0;
                }
                else if (js != null && Held("JoystickLookActivate"))
                {
                    игрок.cameraRotationChange.x -= 0.05 * js.X / MyDirectInput.AxisRange;
                    игрок.cameraRotationChange.y -= 0.02 * js.Y / MyDirectInput.AxisRange;
                }
                if (игрок.управляемыйОбъект == null) continue;
                // Запоминаем транспорт, к которому игрок привязан — для диагностики.
                if (игрок.объектПривязки != null && игрок.управляемыйОбъект is Transport debugT)
                    Transport.DebugAttached = debugT;
                Transport transport2 = (Transport)игрок.управляемыйОбъект;
                // Возврат доступен и при привязке к боту. После перестановки пропускаем
                // остальные команды этого игрока до следующего опроса клавиатуры.
                if (Press("ReturnToRoad") && transport2.ВернутьНаДорогу(мир)) continue;
                if (pad != null && (Press("ToggleManual") || Press("ToggleAuto")))
                {
                    transport2.управление = Press("ToggleManual") ? Управление.Ручное : Управление.Автоматическое;
                }
                else if (pad == null)
                {
					if (Press("ToggleAuto"))
					{
						transport2.управление.автоматическое = !transport2.управление.автоматическое;
						// Переключение управления сохраняет прогресс текущего рейса.
					}
					if (Press("ToggleManual")) transport2.управление.ручное = !transport2.управление.ручное;
                }
                if (Press("Headlights") && (pad != null || transport2.управление.ручное))
                    transport2.включены_фары = !transport2.включены_фары;
					if (transport2.управление.ручное)
					{
                    if (Press("Power")) transport2.включен = !transport2.включен;

                        if (Press("DoorsDriver"))
						{
							if (!transport2.двери_водителя_закрыты) transport2.ОткрытьДвериВодителя(открыть: false);
							else if (!transport2.двери_водителя_открыты) transport2.ОткрытьДвериВодителя(открыть: true);
						}
						if (Press("DoorsAll"))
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
						if (Press("StandBrake")) transport2.stand_brake = !transport2.stand_brake;
					}
					if (игрок.объектПривязки != null)
					{
						if (key_State[Key.C])  transport2.SetCamera(0, игрок);
						if (key_State[Key.F2]) transport2.SetCamera(1, игрок);
						if (key_State[Key.F3]) transport2.SetCamera(2, игрок);
						if (key_State[Key.F4]) transport2.SetCamera(3, игрок);
					}
                if (!transport2.управление.ручное) continue;
                double gas = 0, brake = 0;
                if (js != null) PlayerBindingsStore.ReadPedals(js, profile, out gas, out brake);
                if (gas < 0.01) gas = 0;
                if (brake < 0.01) brake = 0;
                // Передаём отпускание педалей один раз, затем клавиатура может удерживать позицию.
                bool tram = transport2 is Трамвай;
                bool digitalPedals = Held(tram ? "ControllerUp" : "AirBrakeUp") ||
                    Held(tram ? "ControllerDown" : "AirBrakeDown") || Held("Neutral");
                bool applyPedals = !digitalPedals && (игрок.pedalsActive || gas > 0 || brake > 0);
                игрок.pedalsActive = gas > 0 || brake > 0;
				if (игрок.управляемыйОбъект is Трамвай)
				{
					Трамвай трамвай = (Трамвай)игрок.управляемыйОбъект;
						if (Press("Pantograph"))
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
                            if (applyPedals)
                                рКСУ.позиция_контроллера = brake > 0.05 ? рКСУ.позиция_min : (int)Math.Round(gas * рКСУ.позиция_max);
							if (Press("Reverser") && трамвай.скорость == 0.0 && рКСУ.позиция_контроллера == 0)
								рКСУ.позиция_реверсора = -рКСУ.позиция_реверсора;
							if (Press("ControllerDown") && рКСУ.позиция_контроллера > рКСУ.позиция_min) рКСУ.позиция_контроллера--;
							else if (Press("ControllerUp") && рКСУ.позиция_контроллера < рКСУ.позиция_max) рКСУ.позиция_контроллера++;
                            if (Press("Neutral"))
                            {
                                рКСУ.позиция_контроллера = 0;
                            }
                        }

							if (Press("TurnSignalLeft"))
							{
								if (трамвай.указатель_поворота >= 0) { трамвай.указатель_поворота = -1; трамвай.аварийная_сигнализация = false; }
								else трамвай.указатель_поворота = 0;
							}
							if (Press("TurnSignalRight"))
							{
								if (трамвай.указатель_поворота <= 0) { трамвай.указатель_поворота = 1; трамвай.аварийная_сигнализация = false; }
								else трамвай.указатель_поворота = 0;
							}
						
						if (Press("TurnLeft"))
                            трамвай.передняя_ось?.текущий_рельс?.ПеревестиВручную(трамвай, 0);
                        else if (Press("TurnRight"))
                            трамвай.передняя_ось?.текущий_рельс?.ПеревестиВручную(трамвай, 1);
                        if (Press("Hazard")) трамвай.аварийная_сигнализация = !трамвай.аварийная_сигнализация;
                }
				if (!(игрок.управляемыйОбъект is Троллейбус)) continue;
				Троллейбус троллейбус = (Троллейбус)игрок.управляемыйОбъект;

					if (троллейбус.штанги.Length == 2 && Press("Pantograph"))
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
                        if (applyPedals)
                        {
                            рКСУ.позиция_контроллера = brake > 0.05 ? -2 : (int)Math.Round(gas * 4);
                            рКСУ.пневматический_тормоз = brake > 0.05 ? brake : 0;
                        }
						if (Press("Reverser") && троллейбус.скорость == 0.0 && рКСУ.позиция_контроллера == 0)
							рКСУ.позиция_реверсора = -рКСУ.позиция_реверсора;

						if (Held("AirBrakeDown"))
						{
							if (рКСУ.пневматический_тормоз > 0.0 && рКСУ.пневматический_тормоз < 1.0) рКСУ.пневматический_тормоз += 0.05;
						}
						else if (Held("AirBrakeUp") && рКСУ.пневматический_тормоз > 0.0)
						{
							рКСУ.пневматический_тормоз -= 0.05;
							if (рКСУ.пневматический_тормоз < 0.0) рКСУ.пневматический_тормоз = 0.0;
						}

						if (Press("AirBrakeDown"))
						{
							if (рКСУ.позиция_контроллера > рКСУ.позиция_min) рКСУ.позиция_контроллера--;
							else if (рКСУ.пневматический_тормоз == 0.0) рКСУ.пневматический_тормоз = 0.05;
						}
						else if (Press("AirBrakeUp") && рКСУ.позиция_контроллера < рКСУ.позиция_max && рКСУ.пневматический_тормоз == 0.0)
							рКСУ.позиция_контроллера++;

                        if (Press("Neutral"))
                        {
                            рКСУ.позиция_контроллера = 0;
                            рКСУ.пневматический_тормоз = 0.0;
                        }

                        if (Press("BatteryPower") && троллейбус.ах != null)
							троллейбус.ах.включён = !троллейбус.ах.включён;
					}

					if (троллейбус.система_управления is Система_управления.КП_Авто)
					{
						var кП = (Система_управления.КП_Авто)троллейбус.система_управления;
                        if (applyPedals) кП.положение_педалей = gas - brake;
						if (Press("TransmissionDown") && кП.режим > 0 && ((кП.текущий_режим != "R" && кП.текущий_режим != "N") || (кП.положение_педалей == -1.0 && троллейбус.скорость == 0.0))) кП.режим--;
						if (Press("TransmissionUp") && кП.режим < кП.режимы.Length - 1 && ((кП.текущий_режим != "P" && кП.текущий_режим != "N") || (кП.положение_педалей == -1.0 && троллейбус.скорость == 0.0))) кП.режим++;

						if (Held("AirBrakeDown"))
						{
							if (кП.положение_педалей <= 0.0) { кП.положение_педалей -= World.прошлоВремени * 5.0 / 3.0; if (кП.положение_педалей < -1.0) кП.положение_педалей = -1.0; }
							if (кП.положение_педалей > 0.0) { кП.положение_педалей -= World.прошлоВремени * 5.0 / 3.0; if (кП.положение_педалей < 0.0) { кП.положение_педалей = 0.0; } }
						}
						else if (Held("AirBrakeUp"))
						{
							if (кП.положение_педалей >= 0.0) { кП.положение_педалей += World.прошлоВремени * 5.0 / 3.0; if (кП.положение_педалей > 1.0) кП.положение_педалей = 1.0; }
							if (кП.положение_педалей < 0.0) { кП.положение_педалей += World.прошлоВремени * 5.0 / 3.0; if (кП.положение_педалей > 0.0) { кП.положение_педалей = 0.0; } }
						}
                        if (Press("Neutral"))
                        {
                             // Выбег отпускает педали, сохраняя режим коробки.
                            кП.положение_педалей = 0.0;
                        }
                    }

                    if (js != null && profile.SteerAxis >= 0 && !Held("TurnLeft") && !Held("TurnRight")
                        && !(keyboard_steering_hold_mode && key_State.IsDirtyPressed(Key.Space)))
                    {
                        double steer = PlayerBindingsStore.GetAxisValue(js, profile.SteerAxis, profile.SteerInvert) / (double)MyDirectInput.AxisRange;
                        троллейбус.поворотРуля = PlayerBindingsStore.SteeringAngle(steer);
                    }
                    else if (!fmouse || js != null)
                    {
                        bool leftHeld = Held("TurnLeft");
                        bool rightHeld = Held("TurnRight");

                        if (keyboard_steering_hold_mode)
                        {
                            // ═══════════════════════════════════════════════════════════════
                            //   НОВЫЙ РЕЖИМ: руль не возвращается сам.
                            //   ← / → держат поворот, Пробел плавно возвращает к 0,
                            //   Shift ускоряет и вращение, и возврат в 3 раза.
                            // ═══════════════════════════════════════════════════════════════
                            bool shiftHeld = key_State.IsDirtyPressed(Key.LeftShift)
                                          || key_State.IsDirtyPressed(Key.RightShift);
                            double speedMul = shiftHeld ? 3.0 : 1.0;
                            double rate = 0.3 * World.прошлоВремени * speedMul;

                            bool centerHeld = key_State.IsDirtyPressed(Key.Space);

                            if (centerHeld)
                            {
                                // Плавный возврат к 0 с двух сторон.
                                if (троллейбус.поворотРуля > 0.0)
                                {
                                    троллейбус.поворотРуля -= rate;
                                    if (троллейбус.поворотРуля < 0.0) троллейбус.поворотРуля = 0.0;
                                }
                                else if (троллейбус.поворотРуля < 0.0)
                                {
                                    троллейбус.поворотРуля += rate;
                                    if (троллейбус.поворотРуля > 0.0) троллейбус.поворотРуля = 0.0;
                                }
                            }
                            else
                            {
                                // Если нажаты обе — руль стоит. Возврата нет.
                                if (leftHeld && !rightHeld) троллейбус.поворотРуля -= rate;
                                if (rightHeld && !leftHeld) троллейбус.поворотРуля += rate;
                            }
                        }
                        else
                        {
                            // ═══════════════════════════════════════════════════════════════
                            //   СТАРЫЙ РЕЖИМ: руль крутится от ←/→, но если клавиши
                            //   отпущены — плавно сам возвращается к нулю.
                            // ═══════════════════════════════════════════════════════════════
                            if (leftHeld && !rightHeld)
                            {
                                троллейбус.поворотРуля -= 0.3 * World.прошлоВремени;
                            }
                            else if (rightHeld && !leftHeld)
                            {
                                троллейбус.поворотРуля += 0.3 * World.прошлоВремени;
                            }
                            else
                            {
                                // Обе отпущены → автовозврат к 0.
                                double rate = 0.3 * World.прошлоВремени;
                                if (троллейбус.поворотРуля > 0.0)
                                {
                                    троллейбус.поворотРуля -= rate;
                                    if (троллейбус.поворотРуля < 0.0) троллейбус.поворотРуля = 0.0;
                                }
                                else if (троллейбус.поворотРуля < 0.0)
                                {
                                    троллейбус.поворотРуля += rate;
                                    if (троллейбус.поворотРуля > 0.0) троллейбус.поворотРуля = 0.0;
                                }
                            }
                        }
                    }
                    else if (!buttons[0]) троллейбус.поворотРуля += x * 0.001;

                    if (Press("TurnSignalLeft"))
					{
						if (троллейбус.указатель_поворота >= 0) { троллейбус.указатель_поворота = -1; троллейбус.аварийная_сигнализация = false; }
						else троллейбус.указатель_поворота = 0;
					}
					if (Press("TurnSignalRight"))
					{
						if (троллейбус.указатель_поворота <= 0) { троллейбус.указатель_поворота = 1; троллейбус.аварийная_сигнализация = false; }
						else троллейбус.указатель_поворота = 0;
					}
					if (Press("Hazard"))
					{
						if (троллейбус.аварийная_сигнализация) { троллейбус.аварийная_сигнализация = false; continue; }
						троллейбус.аварийная_сигнализация = true;
						троллейбус.указатель_поворота = 0;
					}
            }
            _lastMouseButtons = buttons;
            NetworkSend();
        }


        private static string SwitchKey(int player, string action)
        {
            Key key = KeyBindings.For(player, action);
            if (key == Key.LeftArrow) return "←";
            if (key == Key.RightArrow) return "→";
            if (key == Key.Comma) return ",";
            return key == Key.Unknown ? "—" : key.ToString();
        }

        private static string BranchDirection(Рельс rail, int branch)
        {
            Road[] branches = rail.следующиеДороги;
            if (branch < 0 || branch >= branches.Length || branches[branch] == null) return "—";
            Road next = branches[branch];
            double angle = RouteHints.ОтклонениеПродолжения(rail, next);
            if (next.кривая && Math.Abs(angle) < 0.35)
                angle = RouteHints.ИзгибСплайна(next);
            if (angle > 0.35) return Localization.Hud("HudLeft", "Налево", "Left");
            if (angle < -0.35) return Localization.Hud("HudRight", "Направо", "Right");
            return Localization.Hud("HudGoStraight", "Прямо", "Straight");
        }

        internal static string SwitchInfo(Трамвай tram, int player)
        {
            var axle = tram.передняя_ось;
            var rail = axle?.текущий_рельс;
            string none = Localization.Hud("HudNoSwitch", "Впереди нет", "None ahead");
            if (rail == null) return none;
            double distance = Math.Max(0, rail.Длина - axle.пройденное_расстояние_по_рельсу);
            string meters = Localization.Hud("HudMeters", "м", "m");
            for (int step = 0; step < 32; step++)
            {
                Road[] branches = rail.следующиеДороги;
                if (branches == null || branches.Length == 0)
                    return Localization.Hud("HudEndAhead", "Тупик через ", "Dead end in ") + distance.ToString("0.#") + " " + meters;
                if (branches.Length == 1)
                {
                    rail = branches[0] as Рельс;
                    if (rail == null || rail == axle.текущий_рельс) return none;
                    distance += rail.Длина;
                    continue;
                }

                bool here = step == 0;
                bool busy = here ? rail.ЗанятаДругим(tram) : rail.СтрелкаЗахвачена && rail.ВладелецСтрелки != tram;
                string state = busy ? Localization.Hud("HudSwitchBusy", "занята", "occupied")
                    : rail.РучнойПеревод ? Localization.Hud("HudSwitchManual", "вручную", "manual")
                    : rail.СтрелкаЗахвачена ? Localization.Hud("HudSwitchAuto", "автоматически", "automatic")
                    : Localization.Hud("HudSwitchFree", "свободна", "free");
                string text = distance.ToString("0.#") + " " + meters + " · " +
                    BranchDirection(rail, rail.следующий_рельс) + " · " + state;

                Road[] path = tram.рейс?.pathes;
                if (path != null && path.Length > 0)
                {
                    int start = tram.рейс_index;
                    if (start < 0 || start >= path.Length) start = 0;
                    int at = Array.IndexOf(path, rail, start);
                    if (at < 0 && here) at = Array.IndexOf(path, rail);
                    if (at < 0 && here) text += "\n" + Localization.Hud("HudOffRoute", "Вне маршрута", "Off route");
                    if (at >= 0 && at + 1 < path.Length)
                    {
                        int target = Array.IndexOf(branches, path[at + 1]);
                        if (target >= 0)
                            text += "\n" + Localization.Hud("HudSwitchRoute", "По маршруту: ", "Route: ") +
                                BranchDirection(rail, target);
                    }
                }
                if (busy) return text + "\n" + Localization.Hud("HudSwitchWait", "Пропустите другой трамвай", "Wait for the other tram");
                if (!here || distance > Рельс.ManualSwitchRange)
                    return text + "\n" + Localization.Hud("HudSwitchApproach", "Для перевода остановитесь на участке стрелки за 25 м или ближе", "Stop on the switch track within 25 m");
                if (!tram.управление.ручное)
                    return text + "\n" + SwitchKey(player, "ToggleManual") + Localization.Hud("HudSwitchEnable", " — включить ручное управление", " — enable manual control");
                if (tram.скорость != 0)
                    return text + "\n" + Localization.Hud("HudSwitchStop", "Для перевода остановитесь", "Stop to change the switch");
                if (!tram.двери_водителя_открыты)
                    return text + "\n" + SwitchKey(player, "DoorsDriver") + Localization.Hud("HudSwitchOpen", " — открыть дверь водителя", " — open driver's door");
                return text + "\n" + SwitchKey(player, "TurnLeft") + " — " + BranchDirection(rail, 0)
                    + "    " + SwitchKey(player, "TurnRight") + " — " + BranchDirection(rail, 1);
            }
            return none;
        }

        private static string SignalText(Сигналы signal)
        {
            switch (signal)
            {
                case Сигналы.Зелёный: return Localization.Hud("HudGreen", "Зелёный", "Green");
                case Сигналы.Жёлтый: return Localization.Hud("HudYellow", "Жёлтый", "Yellow");
                case Сигналы.Красный: return Localization.Hud("HudRed", "Красный", "Red");
                default: return Localization.Hud("HudNone", "Нет", "None");
            }
        }

        public void Render()
        {
            // Обычный (однопоточный) режим: весь рендер на главном потоке.
            RenderMain();
            RenderCore();
        }
        public void RenderCore()
		{
            // 1. Скорость игры
            if (мир != null)
                мир.time_speed = 1000.0 / GameSettings.GameSpeed;

            MeshObject.Stat_Reset();
            if (MyDirect3D.device == null) return;

            // ★ ВКЛЮЧАЕМ СЕРЫЙ ТУМАН
            if (MyDirect3D.device != null)
            {
                MyDirect3D.device.SetRenderState(RenderState.FogEnable, true);
                MyDirect3D.device.SetRenderState(RenderState.FogColor, Color.Gray.ToArgb()); // Серый цвет
                MyDirect3D.device.SetRenderState(RenderState.FogTableMode, FogMode.Linear);
                MyDirect3D.device.SetRenderState(RenderState.FogStart, GameSettings.RenderDistance * 0.5f);
                MyDirect3D.device.SetRenderState(RenderState.FogEnd, GameSettings.RenderDistance);
            }

            

            if (!MainForm.in_editor)
            {
                if (MainForm.instance == null) return;
                if (MainForm.instance.WindowState == FormWindowState.Minimized) return;
                if (!MainForm.instance.Visible) return;

                if ((DateTime.Now - MainForm.last_restore_time).TotalMilliseconds < 500)
                    return;

                try
                {
                    MyDirect3D._newDevice.BeginScene();
                }
                catch (SlimDX.Direct3D9.Direct3D9Exception ex)
                {
                    Logger.Log("Game.Render.BeginScene", ex.Message);
                    return;
                }

            }

            try
            {
                if (!MainForm.in_editor)
                {
                    MyDirect3D.ResetViewports(игроки.Length);
                    MyDirect3D.SetViewport(-1);
                    MyDirect3D.device.Clear(ClearFlags.ZBuffer | ClearFlags.Target, 0, 1f, 0);
                    if (!активна) { menu.Draw(); MyFeatures.MakeScreenshot(request: false); return; }
                }
                DrawFrame();
            }
            finally
            {
                MyDirect3D._newDevice.EndScene();
            }
        }

        private void DrawFrame()
        {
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
                if (SkyBox.draw)
                {
                    MyDirect3D.device.SetRenderState(RenderState.FogEnable, false); // ★ Отключаем туман для неба
                    мир.skybox.Render();
                    MyDirect3D.device.SetRenderState(RenderState.FogEnable, true);  // ★ Включаем обратно
                }

                // В редакторе дороги и объекты собираются в общие очереди материалов.
                if (MainForm.in_editor) мир.RenderMeshesA();
                мир.RenderMeshes();
                RenderEditorContacts?.Invoke();
                RenderRemoteTransports();
                if (MainForm.in_editor)
                {
                    // Прозрачные пиксели разметки и декора не должны записывать глубину.
                    var device = MyDirect3D.device;
                    int testEnabled = device.GetRenderState<int>(RenderState.AlphaTestEnable);
                    int func = device.GetRenderState<int>(RenderState.AlphaFunc);
                    int reference = device.GetRenderState<int>(RenderState.AlphaRef);
                    try
                    {
                        MyDirect3D.Alpha = true;
                        device.SetRenderState(RenderState.AlphaTestEnable, true);
                        device.SetRenderState(RenderState.AlphaFunc, Compare.Greater);
                        device.SetRenderState(RenderState.AlphaRef, 0);
                        MeshObject.RenderList();
                        MeshObject.RenderListA();
                    }
                    finally
                    {
                        device.SetRenderState(RenderState.AlphaTestEnable, testEnabled);
                        device.SetRenderState(RenderState.AlphaFunc, func);
                        device.SetRenderState(RenderState.AlphaRef, reference);
                        MyDirect3D.Alpha = false;
                    }
                }
                else
                {
                    MeshObject.RenderList();
                    MyDirect3D.Alpha = true;
                    мир.RenderMeshesA();
                    MeshObject.RenderListA();
                }

				MyDirect3D.Alpha = false;
            if (MainForm.in_editor && EditorLight != null && EditorLight.EditorSelected)
            {
                var gpu = MyDirect3D.device;
                int test = gpu.GetRenderState<int>(RenderState.ZFunc);
                int write = gpu.GetRenderState<int>(RenderState.ZWriteEnable);
                try
                {
                    gpu.SetRenderState(RenderState.ZFunc, Compare.Greater);
                    gpu.SetRenderState(RenderState.ZWriteEnable, false);
                    EditorLight.EditorOverlay = true;
                    EditorLight.Render();
                    MeshObject.RenderList();
                }
                finally
                {
                    EditorLight.EditorOverlay = false;
                    gpu.SetRenderState(RenderState.ZWriteEnable, write);
                    gpu.SetRenderState(RenderState.ZFunc, test);
                }
            }
            if (MainForm.in_editor) RenderWirePreview?.Invoke();


                // ★ ОПТИМИЗАЦИЯ HUD: обновляем текст 10 раз в секунду, а рисуем каждый кадр
                bool updateHud = (Environment.TickCount - _lastHudUpdateTick) >= 100;
                if (updateHud) _lastHudUpdateTick = Environment.TickCount;

                if (show_transport_info && игроки[i].управляемыйОбъект != null)
                {
                    Transport transport = (Transport)игроки[i].управляемыйОбъект;

                    // 1. ОБНОВЛЯЕМ ДАННЫЕ (только 10 раз в секунду)
                    if (updateHud)
                    {
                        _hudSpeedText = (transport.скорость * 3.6).ToString("###0.00");
                        string text2 = (!transport.управление.автоматическое) ? (transport.управление.ручное ? Localization.current_.ctrl_m : "-") : (transport.управление.ручное ? Localization.current_.ctrl_s : Localization.current_.ctrl_a);
                        
                        if (transport is Трамвай)
                        {
                            var трамвай = (Трамвай)transport;
                            string ctrl = "-";
                            if (трамвай.система_управления is Система_управления.РКСУ_Трамвай)
                            {
                                var р = (Система_управления.РКСУ_Трамвай)трамвай.система_управления;
                                switch (р.позиция_контроллера)
                                {
                                    case -5: ctrl = Localization.Hud("HudBrakeEmergency", "ТР", "EB"); break;
                                    case -4: ctrl = Localization.Hud("HudBrakeStep", "Т", "B") + "4"; break;
                                    case -3: ctrl = Localization.Hud("HudBrakeStep", "Т", "B") + "3"; break;
                                    case -2: ctrl = Localization.Hud("HudBrakeStep", "Т", "B") + "2"; break;
                                    case -1: ctrl = Localization.Hud("HudBrakeStep", "Т", "B") + "1"; break;
                                    case 0: ctrl = "0"; break;
                                    case 1: ctrl = Localization.Hud("HudShunt", "М", "M"); break;
                                    case 2: ctrl = Localization.Hud("HudPowerStep", "Х", "P") + "1"; break;
                                    case 3: ctrl = Localization.Hud("HudPowerStep", "Х", "P") + "2"; break;
                                    case 4: ctrl = Localization.Hud("HudPowerStep", "Х", "P") + "3"; break;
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
                                    if (трамвай.передняя_ось != null && трамвай.передняя_ось.текущий_рельс != null)
                                    {
                                        var r0 = трамвай.передняя_ось.текущий_рельс;
                                        double jDist, jAng;
                                        if (RouteHints.БлижайшийПоворот(r0,
                                                трамвай.передняя_ось.пройденное_расстояние_по_рельсу,
                                                трамвай.рейс.pathes, трамвай.рейс_index,
                                                100.0, out jDist, out jAng))
                                        {
                                            string text7 = Localization.current_.nr_pryamo;
                                            if (jAng > 0.35) text7 = Localization.current_.nr_left;
                                            else if (jAng < -0.35) text7 = Localization.current_.nr_right;
                                            route += "\n" + Localization.current_.nr + ": " + text7
                                                   + " (" + jDist.ToString("0") + " " + Localization.Hud("HudMeters", "м", "m") + ")";
                                        }
                                    }
                                }
                            }
                            _hudTramText = Localization.current_.tram_control + ": " + text2 + "\n" + Localization.current_.ctrl_pos + ": " + ctrl;
                            _hudRouteText = Localization.current_.route + ": " + route;
                        }
                        else if (transport is Троллейбус)
                        {
                            var троллейбус = (Троллейбус)transport;
                            string info = "-";
                            string title = Localization.Hud("HudUnknown", "неизвестный транспорт", "unknown vehicle");
                            if (троллейбус.система_управления is Система_управления.РКСУ_Троллейбус)
                            {
                                title = Localization.current_.trol_control;
                                var р = (Система_управления.РКСУ_Троллейбус)троллейбус.система_управления;
                                info = "\n" + Localization.current_.ctrl_pos + ": ";
                                switch (р.позиция_контроллера)
                                {
                                    case -2: info += Localization.Hud("HudBrakeStep", "Т", "B") + "2"; break;
                                    case -1: info += Localization.Hud("HudBrakeStep", "Т", "B") + "1"; break;
                                    case 0: info += "0"; break;
                                    case 1: info += Localization.Hud("HudShunt", "М", "M"); break;
                                    case 2: info += Localization.Hud("HudPowerStep", "Х", "P") + "1"; break;
                                    case 3: info += Localization.Hud("HudPowerStep", "Х", "P") + "2"; break;
                                    case 4: info += Localization.Hud("HudPowerStep", "Х", "P") + "3"; break;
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
                                    if (троллейбус.положение.Дорога != null)
                                    {
                                        double jDist, jAng;
                                        if (RouteHints.БлижайшийПоворот(
                                                троллейбус.положение.Дорога, троллейбус.положение.расстояние,
                                                троллейбус.рейс.pathes, троллейбус.рейс_index,
                                                100.0, out jDist, out jAng))
                                        {
                                            string text13 = Localization.current_.nr_pryamo;
                                            if (jAng > 0.35) text13 = Localization.current_.nr_left;
                                            else if (jAng < -0.35) text13 = Localization.current_.nr_right;
                                            route += "\n" + Localization.current_.nr + ": " + text13
                                                   + " (" + jDist.ToString("0") + " " + Localization.Hud("HudMeters", "м", "m") + ")";
                                        }
                                    }
                                }
                            }
                            _hudTramText = title + ": " + text2 + info;
                            _hudRouteText = Localization.current_.route + ": " + route;
                        }

                        // ★ ВЫЧИСЛЯЕМ ОТЛАДОЧНУЮ СТРОКУ
                        if (MainForm.debug)
                        {
                            // 1. Информация о сигнале светофора на следующем сплайне
                            string sigText = Localization.Hud("HudNone", "Нет", "None");
                            Road[] path = transport.рейс?.pathes;
                            int currentIndex = transport.рейс_index;
                            if (path != null && currentIndex >= -1 && currentIndex < path.Length - 1)
                            {
                                Road nextRoad = path[currentIndex + 1];
                                if (nextRoad != null)
                                {
                                    string type = nextRoad is Рельс ? Localization.Hud("HudRail", "рельсы", "rail") : Localization.Hud("HudRoad", "дорога", "road");
                                    string shape = nextRoad.кривая ? Localization.Hud("HudCurve", "кривая", "curve") : Localization.Hud("HudStraight", "прямая", "straight");
                                    string state = Localization.Hud("HudNone", "Нет", "None");

                                    foreach (var obj in nextRoad.objects)
                                    {
                                        if (obj is Светофорный_сигнал ss) { state = SignalText(ss.сигнал); break; }
                                        if (obj is Visual_Signal vs && vs.система != null) { state = SignalText(vs.система.сигнал); break; }
                                    }
                                    sigText = string.Format(Localization.Hud("HudSignalInfo", "{0} ({2}, {1})", "{0} on {1} {2}"), state, shape, type);
                                }
                            }

                            // 2. Состояние дверей
                            string doors = transport.двери_открыты ? Localization.Hud("HudOpen", "Открыты", "Open") : (transport.двери_закрыты ? Localization.Hud("HudClosed", "Закрыты", "Closed") : Localization.Hud("HudMoving", "В движении", "Moving"));

                            // 3. Сигнал поворота
                            string turn = Localization.Hud("HudNone", "Нет", "None");
                            if (transport.аварийная_сигнализация) turn = Localization.Hud("HudHazard", "Аварийка", "Hazard");
                            else if (transport.указатель_поворота == -1) turn = Localization.Hud("HudLeft", "Налево", "Left");
                            else if (transport.указатель_поворота == 1) turn = Localization.Hud("HudRight", "Направо", "Right");

                            // 4. Отклонение от центра (только для дорог)
                            string offsetText = "";
                            var pos = transport.текущее_положение;
                            if (pos.Дорога != null && !(pos.Дорога is Рельс))
                            {
                                offsetText = "\n" + Localization.Hud("HudOffset", "Смещение: ", "Offset: ") + pos.отклонение.ToString("#0.00") + Localization.Hud("HudMeters", "м", "m");
                            }

                            string switchText = transport is Трамвай tram
                                ? SwitchInfo(tram, игроки[i].bindingIndex)
                                : Localization.Hud("HudNone", "Нет", "None");

                            // ★ 6. Получаем текущую позицию контроллера
                            string ctrlPos = Localization.Hud("HudNone", "Нет", "None");
                            if (transport.система_управления is Система_управления.РКСУ_Трамвай rksu) ctrlPos = rksu.позиция_контроллера.ToString();
                            else if (transport.система_управления is Система_управления.РКСУ_Троллейбус rksuT) ctrlPos = rksuT.позиция_контроллера.ToString();
                            else if (transport.система_управления is Система_управления.КП_Авто kp) ctrlPos = kp.режим.ToString();

                            _hudTransportDebugText = "\n" + Localization.Hud("HudCurrent", "Остановка: ", "Current stop: ") + transport.DebugStopName(false) +
                                                     "\n" + Localization.Hud("HudNext", "Следующая: ", "Next stop: ") + transport.DebugStopName(true) +
                                                     "\n" + Localization.Hud("HudStopIndex", "Индекс: ", "Stop index: ") + transport.stopIndex +
                                                     "\n\nX: " + transport.Координаты3D.x.ToString("#0.0") +
                                                     "\nY: " + transport.Координаты3D.y.ToString("#0.0") +
                                                     "\nZ: " + transport.Координаты3D.z.ToString("#0.0") +
                                                     "\nrY: " + (transport.direction * 180.0 / Math.PI).ToString("#0.0") +
                                                     "\nrZ: " + (transport.НаправлениеY * 180.0 / Math.PI).ToString("#0.0") +
                                                     "\n\n" + Localization.Hud("HudSignal", "Сигнал: ", "Signal: ") + sigText +
                                                     "\n" + Localization.Hud("HudDoors", "Двери: ", "Doors: ") + doors +
                                                     "\n" + Localization.Hud("HudTurn", "Поворот: ", "Turn: ") + turn +
                                                     "\n" + Localization.Hud("HudSwitch", "Стрелка: ", "Switch: ") + switchText +
                                                     "\n" + SwitchKey(игроки[i].bindingIndex, "ReturnToRoad") +
                                                     Localization.Hud("HudReturnToRoad", " — вернуть на дорогу или рельсы и остановить", " — return to road or rails and stop") +
                                                     "\n" + Localization.Hud("HudController", "Позиция: ", "Controller: ") + ctrlPos +
                                                     offsetText;
                        }
                        else
                        {
                            _hudTransportDebugText = "";
                        }

                    }

                    // 2. РИСУЕМ КАЖДЫЙ КАДР (мерцания не будет)
                    DrawHudText(
                        _hudTramText
                        + "\n" + Localization.current_.speed + ": " + _hudSpeedText + " " + Localization.current_.speed_km
                        + "\n" + _hudRouteText,
                        15 + MyDirect3D.device.Viewport.X, 15 + MyDirect3D.device.Viewport.Y, Color.Black);

                    // ★ РИСУЕМ ОТЛАДКУ ИЗ КЭША
                    if (MainForm.debug && !string.IsNullOrEmpty(_hudTransportDebugText))
                    {
                        DrawHudText(
                            _hudTransportDebugText,
                            430 + MyDirect3D.device.Viewport.X,
                            15 + MyDirect3D.device.Viewport.Y,
                            Color.Black);
                    }
                }

                // ★ ЧАСЫ
                if (show_time && !MainForm.in_editor && MyDirect3D.device.Viewport.X + MyDirect3D.device.Viewport.Width == MyDirect3D.Window_Width && MyDirect3D.device.Viewport.Y == 0)
                {
                    if (updateHud) _hudTimeText = ConvertTime.TimeFromSeconds(мир.time % 86400.0);
                    DrawHudText(_hudTimeText, MyDirect3D.Window_Width - 105, 15, Color.Black);
                }

                // ★ DEBUG
                if (MainForm.debug && show_transport_info)
                {
                    if (updateHud)
                    {
                        _hudDebugText = "\ndTmax: " + World.dtmax.ToString("#0.000") + "\nFPS: " + MyDirect3D._newDevice.FPS.ToString("  00")
                            + "\nX: " + MyDirect3D.Camera_Position.x.ToString("#0.0") + "\nY: " + MyDirect3D.Camera_Position.y.ToString("#0.0") + "\nZ: " + MyDirect3D.Camera_Position.z.ToString("#0.0")
                            + "\nrY: " + MyDirect3D.Camera_Rotation.x.ToString("#0.000") + "\nrZ: " + MyDirect3D.Camera_Rotation.y.ToString("#0.000");
                    }
                    DrawHudText(_hudDebugText, new Rectangle(MyDirect3D.Window_Width - 160, 15, 160, 500), DrawTextFormat.Right, Color.Black);
                }

                // ★ СЕТЬ
                if (MainForm.Net != null && MainForm.Net.Role != NetRole.Off && show_transport_info && show_server_info)
                {
                    if (updateHud)
                    {
                        string role = MainForm.Net.Role == NetRole.Host ? Localization.Hud("HudHost", "ХОСТ", "HOST") : Localization.Hud("HudClient", "КЛИЕНТ", "CLIENT");
                        string status;
                        if (MainForm.Net.Connected)
                            status = role + " #" + MainForm.Net.MyPlayerId + " | " + Localization.Hud("HudPlayers", "Игроков: ", "Players: ") + (1 + _remotePlayers.Count);
                        else if (MainForm.Net.Role == NetRole.Host)
                            status = role + " #" + MainForm.Net.MyPlayerId + " | " + Localization.Hud("HudWaiting", "Ожидание игроков", "Waiting for players");
                        else
                            status = role + " | " + Localization.Hud("HudConnecting", "Соединение…", "Connecting…");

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
                                string kind = v.HasTransport ? Localization.Hud("HudInVehicle", "(в транспорте)", "(in vehicle)") : Localization.Hud("HudCamera", "(камера)", "(camera)");
                                status += "  • " + v.Name + " " + kind + " " + dist.ToString("0") + Localization.Hud("HudMeters", "м", "m") + "\n";
                            }
                        }
                        _hudNetText = status;
                    }

                    int vx = MyDirect3D.device.Viewport.X;
                    int vy = MyDirect3D.device.Viewport.Y;
                    int vw = MyDirect3D.device.Viewport.Width;
                    int hudW = Math.Min(360, vw - 20);
                    int hudX = vx + vw - hudW - 10;
                    int hudY = vy + 55;
                    if (hudX < vx + 10) hudX = vx + 10;

                    DrawHudText(_hudNetText, new Rectangle(hudX, hudY, hudW, 200), DrawTextFormat.Left, Color.White);
                }
            }
			MyFeatures.MakeScreenshot(request: false);
		}

       

        /// <summary>
        /// ★ Логическая часть рендера. Вызывается из MainThread в режиме -thread_test.
        ///   Здесь НЕТ обращений к D3D9-устройству: только работа с состоянием игры,
        ///   сетью и списком визуалов. Всё, что делает device-вызовы — в RenderThread.
        /// </summary>
        public void RenderMain()
        {
            // Сетевые сообщения обрабатываются только здесь — они меняют мир.
            NetworkApply();
            NetworkSend();

            // Убираем/пересоздаём маркеры и визуалы удалённых игроков.
            SyncRemoteMarkers();
        }

        /// <summary>
        /// ★ Отрисовочная часть. Вызывается из RenderThread в режиме -thread_test.
        ///   Здесь ВСЕ вызовы D3D9 (BeginScene/Clear/Draw/EndScene/Present).
        /// </summary>
        public void RenderThread()
        {
            RenderCore();
        }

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

        private static bool ClipAxis(double origin, double ray, double min, double max, ref double near, ref double far)
        {
            if (Math.Abs(ray) < 1e-8) return origin >= min && origin <= max;
            double a = (min - origin) / ray, b = (max - origin) / ray;
            near = Math.Max(near, Math.Min(a, b));
            far = Math.Min(far, Math.Max(a, b));
            return near <= far;
        }

        // Луч через центр экрана проверяем отдельно для каждого кузова состава.
        internal static Transport PickTransport(World world, Double3DPoint origin, Double3DPoint ray, bool preferCenter = false)
        {
            Transport hit = null, nearest = null;
            double best = 200, closest = 200;
            double bestOffset = double.PositiveInfinity;
            foreach (Transport item in world.транспорты)
            {
                double distance = (item.position - origin.XZPoint).Modulus;
                if (!(distance < 200)) continue;
                if (distance < closest) { nearest = item; closest = distance; }
                var tram = item as Трамвай.ОбычныйТрамвай;
                var bus = item as Троллейбус.ОбычныйТроллейбус;
                int tails = tram?.хвосты?.Length ?? bus?.хвосты?.Length ?? 0;
                for (int i = 0; i <= tails; i++)
                {
                    var center = item.Координаты3D;
                    double angle = item.direction;
                    if (i > 0 && tram != null)
                    {
                        var part = tram.Найти_часть(i);
                        center = part.Координаты3D;
                        angle = part.direction;
                    }
                    else if (i > 0 && bus != null)
                    {
                        var part = bus.Найти_часть(i);
                        center = part.координаты;
                        angle = part.направление.x;
                    }
                    double minX = -Math.Abs(item.length1), maxX = item.length0;
                    var points = i == 0 ? item.модель?.занятыеПоложения : item.модель?.занятыеПоложенияХвостов?[i - 1];
                    if (points != null && points.Length > 0)
                    {
                        minX = maxX = points[0].x;
                        foreach (var point in points)
                        {
                            minX = Math.Min(minX, point.x);
                            maxX = Math.Max(maxX, point.x);
                        }
                    }
                    var delta = origin - center;
                    double c = Math.Cos(angle), s = Math.Sin(angle);
                    double near = 0, far = 200;
                    if (!ClipAxis(delta.y, ray.y, 0, 3.2, ref near, ref far) ||
                        !ClipAxis(delta.x*c + delta.z*s, ray.x*c + ray.z*s, minX, maxX, ref near, ref far) ||
                        !ClipAxis(delta.z*c - delta.x*s, ray.z*c - ray.x*s, -item.width, item.width, ref near, ref far)) continue;
                    if (near <= 0) continue;
                    // При одинаковой глубине или с Shift выбираем секцию,
                    // центр которой ближе к лучу, даже за соседним кузовом.
                    delta.y -= 1.5;
                    double along = delta.x * ray.x + delta.y * ray.y + delta.z * ray.z;
                    double offset = delta.x * delta.x + delta.y * delta.y + delta.z * delta.z - along * along;
                    if (preferCenter || Math.Abs(near - best) < 0.01)
                    {
                        if (offset >= bestOffset) continue;
                    }
                    else if (near >= best) continue;
                    bestOffset = offset;
                    best = near;
                    hit = item;
                }
            }
            return hit ?? nearest;
        }

        private void Привязывать(Игрок игрок, bool preferCenter)
        {
            if (игрок.объектПривязки != null)
            {
                игрок.объектПривязки = null;
                return;
            }

            var origin = игрок.cameraPosition;
            var ray = new Double3DPoint(игрок.cameraRotation);
            if (MyDirect3D.вид_сверху)
            {
                origin.y = 50;
                ray = new Double3DPoint(0, -1, 0);
                preferCenter = true;
            }
            var controlledObject = PickTransport(мир, origin, ray, preferCenter);
            игрок.объектПривязки = controlledObject;
            if (игрок.управляемыйОбъект != null && игрок.управляемыйОбъект != controlledObject)
                игрок.управляемыйОбъект.управление = Управление.Автоматическое;
            игрок.управляемыйОбъект = controlledObject;
        }

        public void Сохранить(string filename) { }
	}
}
