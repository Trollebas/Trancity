using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Engine;

namespace Trancity
{
    public enum NetRole { Off, Host, Client }

    public class NetMessage
    {
        public int Type;
        public byte[] Payload;
        public int SenderPlayerId = -1;   // host-side routing
    }

    public static class NetMsg
    {
        public const int Hello           = 1;
        public const int Welcome         = 2;
        public const int PlayerState     = 3;   // устаревшее
        public const int WorldFrame      = 4;
        public const int Disconnect      = 5;
        public const int PlayerList      = 10;
        public const int PlayerJoined    = 11;
        public const int PlayerLeft      = 12;
        public const int PlayerTransform = 13;
        public const int SnapshotRequest = 20;
        public const int HostShutdown = 30;   // host -> client: «хост завершил игру»

    }

    public class NetGame : IDisposable
    {
        public const int DiscoveryPort   = 25566;
        public const int DefaultGamePort = 25567;
        private const string Magic = "TRANCITY_V1";

        public NetRole Role = NetRole.Off;
        public int     Port = DefaultGamePort;
        public string  GameName   = "Trancity";
        public string  PlayerName = "Player";
        public string  ConnectIp  = "127.0.0.1";

        public volatile bool Running   = false;
        private volatile bool _clientConnected = false;

        /// <summary>
        /// Хост: Connected = есть хотя бы один клиент (считается динамически).
        /// Клиент: Connected = установлено ли TCP-соединение с хостом.
        /// </summary>
        public bool Connected
        {
            get
            {
                if (Role == NetRole.Host)
                {
                    lock (_clientsLock) return _clients.Count > 0;
                }
                return _clientConnected;
            }
            set { _clientConnected = value; }
        }
        public int MyPlayerId = -1;
        /// <summary>
        /// ★ Клиент: true, если хост прислал HostShutdown. Устанавливается
        ///   в IO-потоке, читается в игровом цикле (MainForm.Idle).
        /// </summary>
        public volatile bool HostShutdownReceived = false;
        public string HostShutdownReason = null;
        public readonly Dictionary<int, string> KnownPlayers = new Dictionary<int, string>();
        public int NextRemotePlayerId = 1;

        // ─────────── host ───────────
        private class ClientConn
        {
            public TcpClient     Tcp;
            public NetworkStream Stream;
            public Thread        IoThread;
            public int           PlayerId = -1;
            public string        Name;
            public volatile bool Alive = true;
        }
        private readonly List<ClientConn> _clients = new List<ClientConn>();
        private readonly object _clientsLock = new object();

        // Отключения для поллинга Game'ом на хосте.
        private readonly Queue<int> _disconnects = new Queue<int>();
        private readonly object _disconnectsLock = new object();

        // ─────────── client ───────────
        private TcpClient     _clientTcp;
        private NetworkStream _clientStream;
        private readonly object _clientSendLock = new object();

        // ─────────── discovery ───────────
        private UdpClient _udpBeacon;
        private UdpClient _udpDiscover;
        private readonly Dictionary<string, DiscoveredGame> _discovered =
            new Dictionary<string, DiscoveredGame>();

        public class DiscoveredGame
        {
            public string Host;
            public int    Port;
            public string Name;
            public DateTime LastSeen;
            public override string ToString()
            { return Name + "  [" + Host + ":" + Port + "]"; }
        }

        private TcpListener  _tcpListener;
        private Thread       _beaconThread;
        private Thread       _acceptThread;
        private Thread       _clientIoThread;

        private readonly Queue<NetMessage> _incoming = new Queue<NetMessage>();
        private readonly object _incomingLock = new object();

        // ─────────────────────────────────────────────────────────
        //   Хост
        // ─────────────────────────────────────────────────────────

        public void StartHost()
        {
            Stop();
            Role = NetRole.Host;
            MyPlayerId = 0;
            Running = true;

            lock (KnownPlayers)
            {
                KnownPlayers.Clear();
                KnownPlayers[0] = PlayerName ?? "Host";
            }

            _tcpListener = new TcpListener(IPAddress.Any, Port);
            _tcpListener.Start();

            _udpBeacon = new UdpClient();
            _udpBeacon.EnableBroadcast = true;

            _beaconThread = new Thread(BeaconLoop) { IsBackground = true, Name = "Trancity.Beacon" };
            _beaconThread.Start();

            _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "Trancity.Accept" };
            _acceptThread.Start();

            Logger.Log("NetGame", "HOST on port " + Port + " (" + GameName + ")");
        }

        public void StartClient(string ip)
        {
            Stop();
            Role = NetRole.Client;
            ConnectIp = ip;
            Running = true;
            MyPlayerId = -1;

            if (string.IsNullOrEmpty(ConnectIp) || ConnectIp == "127.0.0.1" || ConnectIp == "localhost")
            {
                Logger.Log("NetGame",
                    "WARNING: connecting to loopback (" + ConnectIp + ")");
            }

            try
            {
                _udpDiscover = new UdpClient();
                _udpDiscover.ExclusiveAddressUse = false;
                _udpDiscover.Client.SetSocketOption(
                    SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _udpDiscover.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
                _beaconThread = new Thread(DiscoverLoop) { IsBackground = true, Name = "Trancity.Discover" };
                _beaconThread.Start();
            }
            catch (Exception ex) { Logger.Log("NetGame", "Discover bind fail: " + ex.Message); }

            _clientIoThread = new Thread(ClientConnectLoop) { IsBackground = true, Name = "Trancity.Connect" };
            _clientIoThread.Start();

            Logger.Log("NetGame", "CLIENT -> " + ip + ":" + Port);
        }

        public void StartDiscoveryOnly()
        {
            Stop();
            Role = NetRole.Client;
            Running = true;
            try
            {
                _udpDiscover = new UdpClient();
                _udpDiscover.ExclusiveAddressUse = false;
                _udpDiscover.Client.SetSocketOption(
                    SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _udpDiscover.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
                _beaconThread = new Thread(DiscoverLoop) { IsBackground = true, Name = "Trancity.DiscoverOnly" };
                _beaconThread.Start();
            }
            catch (Exception ex) { Logger.Log("NetGame", "Discovery-only bind fail: " + ex.Message); }
        }

        public void Stop()
        {
            Running = false;
            Connected = false;
            Role = NetRole.Off;

            lock (_clientsLock)
            {
                foreach (var c in _clients)
                {
                    c.Alive = false;
                    try { c.Stream?.Close(); } catch { }
                    try { c.Tcp?.Close(); }    catch { }
                }
                _clients.Clear();
            }

            try { if (_udpBeacon   != null) _udpBeacon.Close();   } catch { }
            try { if (_udpDiscover != null) _udpDiscover.Close(); } catch { }
            try { if (_tcpListener != null) _tcpListener.Stop();  } catch { }
            try { if (_clientStream != null) _clientStream.Close(); } catch { }
            try { if (_clientTcp != null) _clientTcp.Close(); } catch { }

            _udpBeacon = null; _udpDiscover = null;
            _tcpListener = null;
            _clientStream = null; _clientTcp = null;

            _beaconThread = null; _acceptThread = null; _clientIoThread = null;

            lock (_incomingLock) _incoming.Clear();
            lock (_disconnectsLock) _disconnects.Clear();
        }

        public void Dispose() { Stop(); }

        public bool TryDequeueDisconnect(out int playerId)
        {
            lock (_disconnectsLock)
            {
                if (_disconnects.Count == 0) { playerId = -1; return false; }
                playerId = _disconnects.Dequeue();
                return true;
            }
        }

        // ─────────────────────────────────────────────────────────
        //   Discovery
        // ─────────────────────────────────────────────────────────

        public List<DiscoveredGame> GetDiscoveredGames()
        {
            var list = new List<DiscoveredGame>();
            DateTime now = DateTime.UtcNow;
            lock (_discovered)
            {
                var dead = new List<string>();
                foreach (var kv in _discovered)
                {
                    if ((now - kv.Value.LastSeen).TotalSeconds > 5.0) dead.Add(kv.Key);
                    else list.Add(kv.Value);
                }
                foreach (var k in dead) _discovered.Remove(k);
            }
            return list;
        }

        private void BeaconLoop()
        {
            string payload = Magic + "|" + Port + "|" + (GameName ?? "Trancity");
            byte[] bytes = Encoding.UTF8.GetBytes(payload);

            var targets = new List<IPEndPoint>();
            targets.Add(new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));

            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;

                    System.Net.NetworkInformation.IPInterfaceProperties props;
                    try { props = ni.GetIPProperties(); } catch { continue; }
                    foreach (var ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        var mask = ua.IPv4Mask;
                        if (mask == null) continue;
                        byte[] ip = ua.Address.GetAddressBytes();
                        byte[] m  = mask.GetAddressBytes();
                        if (ip.Length != 4 || m.Length != 4) continue;

                        byte[] bcast = new byte[4];
                        bool meaningful = false;
                        for (int i = 0; i < 4; i++)
                        {
                            bcast[i] = (byte)(ip[i] | (~m[i] & 0xFF));
                            if ((bcast[i] & 0xFF) != (ip[i] & 0xFF)) meaningful = true;
                        }
                        if (!meaningful) continue;
                        targets.Add(new IPEndPoint(new IPAddress(bcast), DiscoveryPort));
                    }
                }
            }
            catch { }

            Logger.Log("NetGame.Beacon", "total broadcast targets: " + targets.Count);

            while (Running)
            {
                foreach (var ep in targets)
                {
                    try { _udpBeacon.Send(bytes, bytes.Length, ep); } catch { }
                }
                Thread.Sleep(1000);
            }
        }

        /// <summary>
        /// ★ Хост: рассылает всем клиентам команду «завершение игры».
        ///   Вызывается ПЕРЕД Stop()/Dispose() — иначе TCP-сессия закроется
        ///   раньше, чем данные уйдут.
        /// </summary>
        public void SendHostShutdown(string reason)
        {
            if (Role != NetRole.Host) return;

            try
            {
                byte[] payload = Encoding.UTF8.GetBytes(reason ?? "Хост завершил игру");

                // Отправляем всем сразу, потом даём TCP ~300 мс на flush.
                SendTo(NetMsg.HostShutdown, payload);
                System.Threading.Thread.Sleep(300);
            }
            catch (Exception ex)
            {
                Logger.Log("NetGame", "SendHostShutdown fail: " + ex.Message);
            }
        }

        private void DiscoverLoop()
        {
            while (Running)
            {
                try
                {
                    var remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _udpDiscover.Receive(ref remote);
                    string s = Encoding.UTF8.GetString(data);
                    if (!s.StartsWith(Magic + "|")) continue;
                    string[] parts = s.Split('|');
                    if (parts.Length < 3) continue;
                    int port;
                    if (!int.TryParse(parts[1], out port)) continue;

                    lock (_discovered)
                    {
                        string key = remote.Address + ":" + port;
                        DiscoveredGame g;
                        if (!_discovered.TryGetValue(key, out g))
                            _discovered[key] = g = new DiscoveredGame();
                        g.Host = remote.Address.ToString();
                        g.Port = port;
                        g.Name = parts[2];
                        g.LastSeen = DateTime.UtcNow;
                    }
                }
                catch { break; }
            }
        }

        // ─────────────────────────────────────────────────────────
        //   Host: accept + per-client IO
        // ─────────────────────────────────────────────────────────

        private void AcceptLoop()
        {
            while (Running)
            {
                try
                {
                    var tcp = _tcpListener.AcceptTcpClient();
                    var conn = new ClientConn
                    {
                        Tcp = tcp,
                        Stream = tcp.GetStream(),
                        Alive = true
                    };
                    lock (_clientsLock) _clients.Add(conn);

                    // ★ Хост: с этого момента есть хотя бы один живой клиент.
                    //   Без этого флага Game.cs не собирает и не рассылает WorldFrame.
                    Connected = true;

                    Logger.Log("NetGame", "Host: client connected " + tcp.Client.RemoteEndPoint);

                    var t = new Thread(HostClientIoLoop) { IsBackground = true, Name = "Trancity.HostIO" };
                    conn.IoThread = t;
                    t.Start(conn);
                }
                catch { break; }
            }
        }

        private void HostClientIoLoop(object state)
        {
            var conn = (ClientConn)state;
            byte[] header = new byte[8];
            try
            {
                while (Running && conn.Alive)
                {
                    ReadExact(conn.Stream, header, 8);
                    int len  = BitConverter.ToInt32(header, 0);
                    int type = BitConverter.ToInt32(header, 4);
                    if (len < 0 || len > 32 * 1024 * 1024) throw new IOException("bad length");
                    byte[] payload = new byte[len];
                    if (len > 0) ReadExact(conn.Stream, payload, len);

                    var msg = new NetMessage
                    {
                        Type = type,
                        Payload = payload,
                        SenderPlayerId = conn.PlayerId
                    };
                    lock (_incomingLock) _incoming.Enqueue(msg);
                }
            }
            catch (Exception ex)
            {
                Logger.Log("NetGame", "Host IO end: " + ex.Message);
            }

            conn.Alive = false;

            // Отключаем клиента: убираем из списка, шлём PlayerLeft остальным.
            lock (_clientsLock)
            {
                _clients.Remove(conn);
                if (_clients.Count == 0) Connected = false;   // ★ хост: клиентов больше нет
            }
            try { conn.Stream?.Close(); } catch { }
            try { conn.Tcp?.Close(); } catch { }

            if (conn.PlayerId >= 0)
            {
                lock (KnownPlayers) KnownPlayers.Remove(conn.PlayerId);
                Logger.Log("NetGame", "client id=" + conn.PlayerId + " disconnected");

                // Broadcast PlayerLeft
                SendTo(NetMsg.PlayerLeft, BitConverter.GetBytes(conn.PlayerId));

                // Локально сообщим Game через очередь.
                lock (_disconnectsLock) _disconnects.Enqueue(conn.PlayerId);
            }
        }

        // ─────────────────────────────────────────────────────────
        //   Client: single connect
        // ─────────────────────────────────────────────────────────

        private void ClientConnectLoop()
        {
            while (Running && !Connected)
            {
                try
                {
                    var c = new TcpClient();
                    c.Connect(ConnectIp, Port);
                    _clientTcp = c;
                    _clientStream = c.GetStream();
                    Connected = true;

                    SendTo(NetMsg.Hello, Encoding.UTF8.GetBytes(PlayerName ?? "Player"));
                    Logger.Log("NetGame", "Client connected to " + ConnectIp);

                    var t = new Thread(ClientIoLoop) { IsBackground = true, Name = "Trancity.ClientIO" };
                    _clientIoThread = t;
                    t.Start();
                    return;
                }
                catch (Exception ex)
                {
                    Logger.Log("NetGame", "connect fail: " + ex.Message);
                    Thread.Sleep(2000);
                }
            }
        }

        private void ClientIoLoop()
        {
            if (_udpDiscover != null) { try { _udpDiscover.Close(); } catch { } _udpDiscover = null; }

            byte[] header = new byte[8];
            var stream = _clientStream;
            try
            {
                while (Running && stream != null)
                {
                    ReadExact(stream, header, 8);
                    int len = BitConverter.ToInt32(header, 0);
                    int type = BitConverter.ToInt32(header, 4);
                    if (len < 0 || len > 32 * 1024 * 1024) throw new IOException("bad length");
                    byte[] payload = new byte[len];
                    if (len > 0) ReadExact(stream, payload, len);

                    // ★ Хост попрощался — фиксируем и выходим из цикла.
                    if (type == NetMsg.HostShutdown)
                    {
                        HostShutdownReason = payload.Length > 0
                            ? Encoding.UTF8.GetString(payload)
                            : "Хост завершил игру";
                        HostShutdownReceived = true;
                        Logger.Log("NetGame", "Host shutdown received: " + HostShutdownReason);
                        break;
                    }

                    lock (_incomingLock)
                        _incoming.Enqueue(new NetMessage { Type = type, Payload = payload });
                }
            }
            catch (Exception ex)
            {
                Logger.Log("NetGame", "IO end: " + ex.Message);
            }
            Connected = false;
        }

        private static void ReadExact(Stream s, byte[] buf, int len)
        {
            int off = 0;
            while (off < len)
            {
                int n = s.Read(buf, off, len - off);
                if (n <= 0) throw new IOException("EOF");
                off += n;
            }
        }

        // ─────────────────────────────────────────────────────────
        //   Sending
        // ─────────────────────────────────────────────────────────

        private static void WriteMsg(Stream s, int type, byte[] payload)
        {
            byte[] header = new byte[8];
            BitConverter.GetBytes(payload.Length).CopyTo(header, 0);
            BitConverter.GetBytes(type).CopyTo(header, 4);
            s.Write(header, 0, 8);
            if (payload.Length > 0) s.Write(payload, 0, payload.Length);
            s.Flush();
        }

        /// <summary>
        /// Хост: широковещательно всем клиентам.
        /// Клиент: в свой единственный stream.
        /// </summary>
        public void SendTo(int type, byte[] payload)
        {
            if (payload == null) payload = new byte[0];

            if (Role == NetRole.Host)
            {
                ClientConn[] snapshot;
                lock (_clientsLock) snapshot = _clients.ToArray();
                foreach (var c in snapshot)
                {
                    if (!c.Alive) continue;
                    try { WriteMsg(c.Stream, type, payload); }
                    catch { c.Alive = false; }
                }
            }
            else
            {
                var s = _clientStream;
                if (s == null) return;
                lock (_clientSendLock)
                {
                    try { WriteMsg(s, type, payload); }
                    catch (Exception ex)
                    {
                        Logger.Log("NetGame", "send fail: " + ex.Message);
                        Connected = false;
                    }
                }
            }
        }

        /// <summary>Хост: отправка конкретному игроку (для Welcome/PlayerList).</summary>
        public void SendToClient(int playerId, int type, byte[] payload)
        {
            if (Role != NetRole.Host) return;
            if (payload == null) payload = new byte[0];

            ClientConn target = null;
            lock (_clientsLock)
            {
                foreach (var c in _clients)
                    if (c.PlayerId == playerId) { target = c; break; }
            }
            if (target == null || !target.Alive) return;

            try { WriteMsg(target.Stream, type, payload); }
            catch { target.Alive = false; }
        }

        /// <summary>Хост: назначает новому клиенту id и запоминает.</summary>
        public void AssignPlayerId(TcpClient tcp, int playerId, string name)
        {
            lock (_clientsLock)
            {
                foreach (var c in _clients)
                    if (c.Tcp == tcp) { c.PlayerId = playerId; c.Name = name; }
            }
        }

        /// <summary>Хост: назначить по SenderPlayerId == -1 (Hello пришёл раньше назначения).</summary>
        public bool AssignFirstUnassignedId(int playerId, string name)
        {
            lock (_clientsLock)
            {
                foreach (var c in _clients)
                    if (c.PlayerId < 0)
                    {
                        c.PlayerId = playerId;
                        c.Name = name;
                        return true;
                    }
            }
            return false;
        }

        // ─────────────────────────────────────────────────────────
        //   Main-thread pump
        // ─────────────────────────────────────────────────────────

        public bool TryDequeue(out NetMessage msg)
        {
            lock (_incomingLock)
            {
                if (_incoming.Count == 0) { msg = null; return false; }
                msg = _incoming.Dequeue();
                return true;
            }
        }
    }

    // ---- NetBinary: без изменений ----
    public static class NetBinary
    {
        public const int FlagDoors          = 1;
        public const int FlagDriverDoors    = 2;
        public const int FlagHeadlights     = 4;
        public const int FlagIndicatorLeft  = 8;
        public const int FlagIndicatorRight = 16;
        public const int FlagHazard         = 32;
        public const int FlagPantograph     = 64;
        public const int FlagPowered        = 128;
        public const int FlagStandBrake     = 256;
        public const int FlagReverserBack   = 512;
        public const int FlagHasTransport   = 1024;
        public const int FlagMoving         = 2048;

        public static byte[] SerializeTransportState(
    int playerId, bool hasTransport, byte transportType, string modelName,
    Double3DPoint pos, double dirX, double dirY,
    double speed, int flags, int extra,
    string routeNumber, string orderNumber)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(playerId);
                w.Write(hasTransport);
                w.Write(transportType);

                byte[] nm = Encoding.UTF8.GetBytes(modelName ?? "");
                w.Write(nm.Length); w.Write(nm);

                w.Write(pos.x); w.Write(pos.y); w.Write(pos.z);
                w.Write(dirX); w.Write(dirY);
                w.Write(speed);
                w.Write(flags);
                w.Write(extra);

                byte[] rn = Encoding.UTF8.GetBytes(routeNumber ?? "");
                w.Write(rn.Length); w.Write(rn);

                byte[] on = Encoding.UTF8.GetBytes(orderNumber ?? "");
                w.Write(on.Length); w.Write(on);

                return ms.ToArray();
            }
        }

        public static bool TryDeserializeTransportState(byte[] data,
    out int playerId, out bool hasTransport, out byte transportType,
    out string modelName,
    out Double3DPoint pos, out double dirX, out double dirY,
    out double speed, out int flags, out int extra,
    out string routeNumber, out string orderNumber)
        {
            playerId = 0; hasTransport = false; transportType = 0;
            modelName = null; pos = default(Double3DPoint);
            dirX = dirY = speed = 0; flags = extra = 0;
            routeNumber = orderNumber = null;
            try
            {
                using (var ms = new MemoryStream(data))
                using (var r = new BinaryReader(ms))
                {
                    playerId = r.ReadInt32();
                    hasTransport = r.ReadBoolean();
                    transportType = r.ReadByte();

                    int len = r.ReadInt32();
                    modelName = Encoding.UTF8.GetString(r.ReadBytes(len));

                    pos = new Double3DPoint(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
                    dirX = r.ReadDouble(); dirY = r.ReadDouble();
                    speed = r.ReadDouble();
                    flags = r.ReadInt32();
                    extra = r.ReadInt32();

                    int rlen = r.ReadInt32();
                    routeNumber = Encoding.UTF8.GetString(r.ReadBytes(rlen));

                    int olen = r.ReadInt32();
                    orderNumber = Encoding.UTF8.GetString(r.ReadBytes(olen));
                }
                return true;
            }
            catch { return false; }
        }

        public static byte[] SerializePlayerList(Dictionary<int, string> players)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(players.Count);
                foreach (var kv in players)
                {
                    w.Write(kv.Key);
                    byte[] nm = Encoding.UTF8.GetBytes(kv.Value ?? "");
                    w.Write(nm.Length); w.Write(nm);
                }
                return ms.ToArray();
            }
        }

        public static void DeserializePlayerList(byte[] data, out Dictionary<int, string> players)
        {
            players = new Dictionary<int, string>();
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                int count = r.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    int id = r.ReadInt32();
                    int len = r.ReadInt32();
                    players[id] = Encoding.UTF8.GetString(r.ReadBytes(len));
                }
            }
        }

        public static byte[] SerializePlayerJoined(int id, string name)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(id);
                byte[] nm = Encoding.UTF8.GetBytes(name ?? "");
                w.Write(nm.Length); w.Write(nm);
                return ms.ToArray();
            }
        }

        public static void DeserializePlayerJoined(byte[] data, out int id, out string name)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                id = r.ReadInt32();
                int len = r.ReadInt32();
                name = Encoding.UTF8.GetString(r.ReadBytes(len));
            }
        }

        public static byte[] SerializeWorldFrame(double worldTime, List<byte[]> states)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(worldTime);
                w.Write(states.Count);
                foreach (var st in states)
                {
                    w.Write(st.Length); w.Write(st);
                }
                return ms.ToArray();
            }
        }

        public static void DeserializeWorldFrame(byte[] data, out double worldTime, out List<byte[]> states)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                worldTime = r.ReadDouble();
                int count = r.ReadInt32();
                states = new List<byte[]>(count);
                for (int i = 0; i < count; i++)
                {
                    int len = r.ReadInt32();
                    states.Add(r.ReadBytes(len));
                }
            }
        }
    }
}