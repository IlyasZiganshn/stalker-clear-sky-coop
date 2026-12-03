using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ClearSkyCoop.Launcher
{
    public static class NetworkHelper
    {
        private sealed class AdapterCandidate
        {
            public string Ip;
            public string AdapterName;
            public IPAddress Broadcast;
            public int Score;
        }

        private static readonly string[] VirtualAdapterMarkers = new[]
        {
            "vethernet", "hyper-v", "wsl", "docker", "vmware",
            "virtualbox", "vbox", "npcap", "loopback", "teredo",
            "isatap", "bluetooth"
        };

        private static readonly string[] MeshVpnMarkers = new[]
        {
            "radmin", "zerotier", "hamachi", "tailscale", "wireguard"
        };

        public static string GetLocalIpAddress()
        {
            List<AdapterCandidate> candidates = CollectCandidates();
            return candidates.Count > 0 ? candidates[0].Ip : "127.0.0.1";
        }

        public static string GetActiveAdapterLabel()
        {
            List<AdapterCandidate> candidates = CollectCandidates();
            if (candidates.Count == 0) return "127.0.0.1 (Loopback)";
            AdapterCandidate best = candidates[0];
            string shortName = best.AdapterName ?? "";
            if (shortName.Length > 18) shortName = shortName.Substring(0, 15) + "...";
            return string.IsNullOrEmpty(shortName) ? best.Ip : string.Format("{0} ({1})", best.Ip, shortName);
        }

        public static List<IPAddress> GetSubnetBroadcastAddresses()
        {
            List<IPAddress> result = new List<IPAddress>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (AdapterCandidate c in CollectCandidates())
            {
                if (c.Broadcast == null) continue;
                string key = c.Broadcast.ToString();
                if (seen.Add(key)) result.Add(c.Broadcast);
            }

            return result;
        }

        private static List<AdapterCandidate> CollectCandidates()
        {
            List<AdapterCandidate> list = new List<AdapterCandidate>();
            try
            {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface ni in interfaces)
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    string combined = ((ni.Name ?? "") + " " + (ni.Description ?? "")).ToLowerInvariant();
                    bool isVirtualSwitch = ContainsAny(combined, VirtualAdapterMarkers);
                    bool isMeshVpn = ContainsAny(combined, MeshVpnMarkers);

                    IPInterfaceProperties props = ni.GetIPProperties();
                    bool hasGateway = false;
                    foreach (GatewayIPAddressInformation gw in props.GatewayAddresses)
                    {
                        if (gw != null && gw.Address != null &&
                            gw.Address.AddressFamily == AddressFamily.InterNetwork &&
                            !IPAddress.Any.Equals(gw.Address))
                        {
                            hasGateway = true;
                            break;
                        }
                    }

                    foreach (UnicastIPAddressInformation uni in props.UnicastAddresses)
                    {
                        if (uni.Address == null || uni.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] bytes = uni.Address.GetAddressBytes();
                        if (bytes.Length != 4 || bytes[0] == 127) continue;

                        bool isApipa = (bytes[0] == 169 && bytes[1] == 254);
                        int score = 0;

                        if (isVirtualSwitch) score -= 500;
                        if (isApipa) score -= 300;
                        if (hasGateway) score += 120;
                        if (isMeshVpn) score += 110;
                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                            ni.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet ||
                            ni.NetworkInterfaceType == NetworkInterfaceType.FastEthernetT) score += 60;
                        else if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 50;

                        IPAddress broadcast = null;
                        if (!isVirtualSwitch && !isApipa && uni.IPv4Mask != null)
                        {
                            byte[] mask = uni.IPv4Mask.GetAddressBytes();
                            if (mask.Length == 4)
                            {
                                byte[] bcast = new byte[4];
                                for (int i = 0; i < 4; i++)
                                {
                                    bcast[i] = (byte)(bytes[i] | ~mask[i]);
                                }
                                broadcast = new IPAddress(bcast);
                            }
                        }

                        list.Add(new AdapterCandidate
                        {
                            Ip = uni.Address.ToString(),
                            AdapterName = ni.Name,
                            Broadcast = broadcast,
                            Score = score
                        });
                    }
                }
            }
            catch { }

            list.Sort((a, b) => b.Score.CompareTo(a.Score));
            return list;
        }

        private static bool ContainsAny(string haystack, string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
            {
                if (haystack.IndexOf(needles[i], StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }
    }
}
