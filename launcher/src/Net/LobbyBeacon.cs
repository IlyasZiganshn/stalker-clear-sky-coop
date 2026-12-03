using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace ClearSkyCoop.Launcher
{
    public class LobbyServerInfo
    {
        public string ServerName { get; set; }
        public string HostName { get; set; }
        public string IP { get; set; }
        public int Port { get; set; }
        public string Level { get; set; }
        public int CurrentPlayers { get; set; }
        public int MaxPlayers { get; set; }
        public DateTime LastSeenUtc { get; set; }

        public string DisplayText
        {
            get
            {
                return string.Format("{0} ({1}:{2}) - {3} [{4}/{5} players]",
                    ServerName, IP, Port, Level, CurrentPlayers, MaxPlayers);
            }
        }
    }

    public class LobbyBeaconService : IDisposable
    {
        public const int DiscoveryPort = 27015;
        private const string BeaconHeader = "CS_COOP_BEACON_V1";

        private UdpClient _listenerClient;
        private Thread _broadcastThread;
        private Thread _listenThread;
        private volatile bool _running;

        private readonly ConcurrentDictionary<string, LobbyServerInfo> _servers =
            new ConcurrentDictionary<string, LobbyServerInfo>();

        public event Action<LobbyServerInfo> OnServerUpdated;
        public event Action<string> OnServerRemoved;

        public LobbyServerInfo HostInfo { get; set; }
        public bool IsBroadcasting { get; set; }
        public bool IsListening { get; private set; }
        public string ListenerError { get; private set; }

        public bool StartListener()
        {
            if (_running && IsListening) return true;

            ListenerError = null;
            UdpClient client = null;
            try
            {
                client = new UdpClient();
                client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                client.Client.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));

                _listenerClient = client;
                _running = true;
                IsListening = true;

                _listenThread = new Thread(ListenLoop) { IsBackground = true, Name = "LobbyListener" };
                _listenThread.Start();
                return true;
            }
            catch (Exception ex)
            {
                ListenerError = ex.Message;
                IsListening = false;
                _running = false;
                if (client != null)
                {
                    try { client.Close(); } catch { }
                }
                Console.WriteLine("Lobby listener bind error: " + ex.Message);
                return false;
            }
        }

        public void StartBroadcaster(LobbyServerInfo hostInfo)
        {
            HostInfo = hostInfo;
            IsBroadcasting = true;

            if (_broadcastThread == null || !_broadcastThread.IsAlive)
            {
                _broadcastThread = new Thread(BroadcastLoop) { IsBackground = true, Name = "LobbyBroadcaster" };
                _broadcastThread.Start();
            }
        }

        public void StopBroadcaster()
        {
            IsBroadcasting = false;
        }

        public static bool TryParseBeaconPacket(string text, string sourceIp, out LobbyServerInfo info)
        {
            info = null;
            if (string.IsNullOrEmpty(text) || !text.StartsWith(BeaconHeader + "|", StringComparison.Ordinal))
                return false;

            string[] parts = text.Split('|');
            if (parts.Length < 7) return false;

            int gamePort;
            int curPlayers;
            int maxPlayers;
            if (!int.TryParse(parts[3], out gamePort) || gamePort < 1 || gamePort > 65535) return false;
            if (!int.TryParse(parts[5], out curPlayers) || curPlayers < 0 || curPlayers > 64) return false;
            if (!int.TryParse(parts[6], out maxPlayers) || maxPlayers < 1 || maxPlayers > 64) return false;

            info = new LobbyServerInfo
            {
                ServerName = parts[1],
                HostName = parts[2],
                IP = string.IsNullOrEmpty(sourceIp) ? "127.0.0.1" : sourceIp,
                Port = gamePort,
                Level = string.IsNullOrEmpty(parts[4]) ? "marsh" : parts[4],
                CurrentPlayers = curPlayers,
                MaxPlayers = maxPlayers,
                LastSeenUtc = DateTime.UtcNow
            };
            return true;
        }

        private void BroadcastLoop()
        {
            using (UdpClient broadcaster = new UdpClient())
            {
                broadcaster.EnableBroadcast = true;
                IPEndPoint ep = new IPEndPoint(IPAddress.Broadcast, DiscoveryPort);

                while (_running && IsBroadcasting)
                {
                    if (HostInfo != null)
                    {
                        try
                        {
                            // Message format: HEADER|ServerName|HostName|GamePort|Level|CurPlayers|MaxPlayers
                            string msg = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}",
                                BeaconHeader,
                                Sanitize(HostInfo.ServerName),
                                Sanitize(HostInfo.HostName),
                                HostInfo.Port,
                                Sanitize(HostInfo.Level),
                                HostInfo.CurrentPlayers,
                                HostInfo.MaxPlayers);

                            byte[] data = Encoding.UTF8.GetBytes(msg);
                            try { broadcaster.Send(data, data.Length, ep); } catch { }

                            foreach (IPAddress subnetBcast in NetworkHelper.GetSubnetBroadcastAddresses())
                            {
                                try { broadcaster.Send(data, data.Length, new IPEndPoint(subnetBcast, DiscoveryPort)); } catch { }
                            }
                        }
                        catch { }
                    }
                    Thread.Sleep(1500);
                }
            }
        }

        private void ListenLoop()
        {
            IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);

            while (_running)
            {
                try
                {
                    if (_listenerClient == null || _listenerClient.Client == null) break;

                    // Non-blocking check or receive
                    if (_listenerClient.Available > 0)
                    {
                        byte[] data = _listenerClient.Receive(ref remoteEp);
                        string text = Encoding.UTF8.GetString(data);

                        LobbyServerInfo info;
                        if (TryParseBeaconPacket(text, remoteEp.Address.ToString(), out info))
                        {
                            string key = info.IP + ":" + info.Port;
                            _servers[key] = info;
                            if (OnServerUpdated != null)
                            {
                                OnServerUpdated(info);
                            }
                        }
                    }

                    // Check for aged-out servers (older than 4 seconds)
                    DateTime cutoff = DateTime.UtcNow.AddSeconds(-4);
                    foreach (var kvp in _servers)
                    {
                        if (kvp.Value.LastSeenUtc < cutoff)
                        {
                            LobbyServerInfo removed;
                            if (_servers.TryRemove(kvp.Key, out removed))
                            {
                                if (OnServerRemoved != null)
                                {
                                    OnServerRemoved(kvp.Key);
                                }
                            }
                        }
                    }

                    Thread.Sleep(100);
                }
                catch (ThreadAbortException) { break; }
                catch (Exception)
                {
                    Thread.Sleep(500);
                }
            }
        }

        public List<LobbyServerInfo> GetActiveServers()
        {
            return new List<LobbyServerInfo>(_servers.Values);
        }

        private static string Sanitize(string val)
        {
            if (string.IsNullOrEmpty(val)) return "Unknown";
            return val.Replace('|', '_');
        }

        public void Dispose()
        {
            _running = false;
            IsBroadcasting = false;

            try
            {
                if (_listenerClient != null)
                {
                    _listenerClient.Close();
                    _listenerClient = null;
                }
            }
            catch { }
        }
    }
}
