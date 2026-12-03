using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace ClearSkyCoop.Launcher
{
    public sealed class StunDiscoveryResult
    {
        public bool Success { get; set; }
        public string PublicIp { get; set; }
        public int PublicPort { get; set; }
        public string InviteCode { get; set; }
        public string StunServer { get; set; }
        public string Error { get; set; }
    }

    public static class NatTraversalService
    {
        private const uint StunMagicCookie = 0x2112A442u;
        private const ushort StunBindingRequest = 0x0001;
        private const ushort StunBindingSuccess = 0x0101;
        private const ushort AttrMappedAddress = 0x0001;
        private const ushort AttrXorMappedAddress = 0x0020;

        private static readonly string[] DefaultStunServers = new[]
        {
            "stun.l.google.com:19302",
            "stun.cloudflare.com:3478",
            "stun1.l.google.com:19302"
        };

        public static string EncodeInviteCode(string ipv4, int port)
        {
            IPAddress addr;
            if (!IPAddress.TryParse(ipv4, out addr) || addr.AddressFamily != AddressFamily.InterNetwork)
                return null;
            if (port <= 0 || port > 65535)
                return null;

            byte[] ipBytes = addr.GetAddressBytes();
            byte[] raw = new byte[6];
            raw[0] = ipBytes[0];
            raw[1] = ipBytes[1];
            raw[2] = ipBytes[2];
            raw[3] = ipBytes[3];
            raw[4] = (byte)((port >> 8) & 0xFF);
            raw[5] = (byte)(port & 0xFF);
            string b64 = Convert.ToBase64String(raw).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return "CS-" + b64;
        }

        public static bool TryDecodeTarget(string input, int fallbackPort, out string ipv4, out int port)
        {
            ipv4 = null;
            port = fallbackPort;
            if (string.IsNullOrWhiteSpace(input))
                return false;

            string trimmed = input.Trim();
            if (trimmed.StartsWith("CS-", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    string b64 = trimmed.Substring(3).Replace('-', '+').Replace('_', '/');
                    while (b64.Length % 4 != 0) b64 += "=";
                    byte[] raw = Convert.FromBase64String(b64);
                    if (raw.Length != 6) return false;
                    ipv4 = new IPAddress(new[] { raw[0], raw[1], raw[2], raw[3] }).ToString();
                    port = (raw[4] << 8) | raw[5];
                    return port > 0 && port <= 65535;
                }
                catch
                {
                    return false;
                }
            }

            string[] parts = trimmed.Split(':');
            if (parts.Length == 2)
            {
                int parsedPort;
                if (!int.TryParse(parts[1].Trim(), out parsedPort) || parsedPort <= 0 || parsedPort > 65535)
                    return false;
                ipv4 = parts[0].Trim();
                port = parsedPort;
                return !string.IsNullOrEmpty(ipv4);
            }

            ipv4 = trimmed;
            return port > 0 && port <= 65535;
        }

        public static byte[] BuildStunBindingRequest(byte[] txId)
        {
            byte[] pkt = new byte[20];
            pkt[0] = (byte)((StunBindingRequest >> 8) & 0xFF);
            pkt[1] = (byte)(StunBindingRequest & 0xFF);
            pkt[2] = 0;
            pkt[3] = 0;
            pkt[4] = (byte)((StunMagicCookie >> 24) & 0xFF);
            pkt[5] = (byte)((StunMagicCookie >> 16) & 0xFF);
            pkt[6] = (byte)((StunMagicCookie >> 8) & 0xFF);
            pkt[7] = (byte)(StunMagicCookie & 0xFF);
            Array.Copy(txId, 0, pkt, 8, 12);
            return pkt;
        }

        public static bool TryParseStunBindingResponse(byte[] data, int length, byte[] expectedTxId, out string ip, out int port)
        {
            ip = null;
            port = 0;
            if (data == null || length < 20) return false;

            ushort msgType = (ushort)((data[0] << 8) | data[1]);
            ushort attrLen = (ushort)((data[2] << 8) | data[3]);
            uint cookie = ((uint)data[4] << 24) | ((uint)data[5] << 16) | ((uint)data[6] << 8) | data[7];
            if (msgType != StunBindingSuccess || cookie != StunMagicCookie) return false;
            if (20 + attrLen > length) return false;

            for (int i = 0; i < 12; i++)
            {
                if (data[8 + i] != expectedTxId[i]) return false;
            }

            string fallbackIp = null;
            int fallbackPort = 0;
            int pos = 20;
            int end = 20 + attrLen;
            while (pos + 4 <= end)
            {
                ushort attrType = (ushort)((data[pos] << 8) | data[pos + 1]);
                ushort len = (ushort)((data[pos + 2] << 8) | data[pos + 3]);
                int valPos = pos + 4;
                int padded = (len + 3) & ~3;
                if (valPos + len > end) return false;

                if ((attrType == AttrXorMappedAddress || attrType == AttrMappedAddress) &&
                    len >= 8 && data[valPos + 1] == 0x01)
                {
                    int rawPort = (data[valPos + 2] << 8) | data[valPos + 3];
                    uint rawIp = ((uint)data[valPos + 4] << 24) | ((uint)data[valPos + 5] << 16) |
                                 ((uint)data[valPos + 6] << 8) | data[valPos + 7];
                    if (attrType == AttrXorMappedAddress)
                    {
                        rawPort ^= (int)(StunMagicCookie >> 16);
                        rawIp ^= StunMagicCookie;
                        ip = new IPAddress(new[]
                        {
                            (byte)((rawIp >> 24) & 0xFF),
                            (byte)((rawIp >> 16) & 0xFF),
                            (byte)((rawIp >> 8) & 0xFF),
                            (byte)(rawIp & 0xFF)
                        }).ToString();
                        port = rawPort;
                        return true;
                    }
                    else
                    {
                        fallbackIp = new IPAddress(new[] { data[valPos + 4], data[valPos + 5], data[valPos + 6], data[valPos + 7] }).ToString();
                        fallbackPort = rawPort;
                    }
                }
                pos = valPos + padded;
            }

            if (fallbackIp != null)
            {
                ip = fallbackIp;
                port = fallbackPort;
                return true;
            }
            return false;
        }

        public static StunDiscoveryResult DiscoverPublicEndpoint(int localPort = 0, string customServer = null, int timeoutMs = 1400)
        {
            var servers = new List<string>();
            if (!string.IsNullOrWhiteSpace(customServer))
                servers.Add(customServer.Trim());
            else
                servers.AddRange(DefaultStunServers);

            byte[] txId = new byte[12];
            new Random().NextBytes(txId);
            byte[] req = BuildStunBindingRequest(txId);

            foreach (string entry in servers)
            {
                string[] parts = entry.Split(':');
                string host = parts[0];
                int stunPort = parts.Length > 1 ? int.Parse(parts[1]) : 19302;

                try
                {
                    IPAddress[] addrs = Dns.GetHostAddresses(host);
                    IPAddress targetIp = null;
                    foreach (IPAddress a in addrs)
                    {
                        if (a.AddressFamily == AddressFamily.InterNetwork)
                        {
                            targetIp = a;
                            break;
                        }
                    }
                    if (targetIp == null) continue;

                    using (UdpClient client = localPort > 0 ? new UdpClient(localPort) : new UdpClient(0))
                    {
                        client.Client.ReceiveTimeout = timeoutMs;
                        IPEndPoint remote = new IPEndPoint(targetIp, stunPort);
                        client.Send(req, req.Length, remote);
                        IPEndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                        byte[] resp = client.Receive(ref sender);
                        string pubIp;
                        int pubPort;
                        if (TryParseStunBindingResponse(resp, resp.Length, txId, out pubIp, out pubPort))
                        {
                            return new StunDiscoveryResult
                            {
                                Success = true,
                                PublicIp = pubIp,
                                PublicPort = pubPort,
                                InviteCode = EncodeInviteCode(pubIp, pubPort),
                                StunServer = entry
                            };
                        }
                    }
                }
                catch
                {
                }
            }

            return new StunDiscoveryResult
            {
                Success = false,
                Error = "STUN servers unreachable (offline or symmetric firewall)."
            };
        }

        public static bool RunAutomatedNatSelfTest()
        {
            // 1. Invite code roundtrip
            string code = EncodeInviteCode("203.0.113.42", 27016);
            if (string.IsNullOrEmpty(code) || !code.StartsWith("CS-"))
            {
                Console.Error.WriteLine("NAT TEST FAIL: invalid invite code generated");
                return false;
            }
            string decIp;
            int decPort;
            if (!TryDecodeTarget(code, 27016, out decIp, out decPort) || decIp != "203.0.113.42" || decPort != 27016)
            {
                Console.Error.WriteLine("NAT TEST FAIL: invite decode mismatch");
                return false;
            }

            // 2. Live loopback RFC 5389 STUN responder + C# discovery client
            using (UdpClient fakeStun = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                int stunPort = ((IPEndPoint)fakeStun.Client.LocalEndPoint).Port;
                Exception threadErr = null;
                Thread responder = new Thread(() =>
                {
                    try
                    {
                        fakeStun.Client.ReceiveTimeout = 3000;
                        IPEndPoint src = new IPEndPoint(IPAddress.Any, 0);
                        byte[] req = fakeStun.Receive(ref src);
                        if (req == null || req.Length < 20) return;

                        byte[] resp = new byte[32];
                        resp[0] = 0x01; resp[1] = 0x01; // Binding Success
                        resp[2] = 0x00; resp[3] = 0x0C; // 12 bytes
                        resp[4] = 0x21; resp[5] = 0x12; resp[6] = 0xA4; resp[7] = 0x42;
                        Array.Copy(req, 8, resp, 8, 12);

                        resp[20] = 0x00; resp[21] = 0x20; // XOR-MAPPED-ADDRESS
                        resp[22] = 0x00; resp[23] = 0x08;
                        resp[24] = 0x00; resp[25] = 0x01;
                        int xorPort = src.Port ^ (int)(StunMagicCookie >> 16);
                        resp[26] = (byte)((xorPort >> 8) & 0xFF);
                        resp[27] = (byte)(xorPort & 0xFF);
                        byte[] ipBytes = src.Address.GetAddressBytes();
                        uint ipHost = ((uint)ipBytes[0] << 24) | ((uint)ipBytes[1] << 16) | ((uint)ipBytes[2] << 8) | ipBytes[3];
                        uint xorIp = ipHost ^ StunMagicCookie;
                        resp[28] = (byte)((xorIp >> 24) & 0xFF);
                        resp[29] = (byte)((xorIp >> 16) & 0xFF);
                        resp[30] = (byte)((xorIp >> 8) & 0xFF);
                        resp[31] = (byte)(xorIp & 0xFF);
                        fakeStun.Send(resp, resp.Length, src);
                    }
                    catch (Exception ex) { threadErr = ex; }
                });
                responder.IsBackground = true;
                responder.Start();

                StunDiscoveryResult res = DiscoverPublicEndpoint(0, "127.0.0.1:" + stunPort, 2000);
                responder.Join(2000);
                if (threadErr != null || !res.Success || res.PublicIp != "127.0.0.1" || string.IsNullOrEmpty(res.InviteCode))
                {
                    Console.Error.WriteLine("NAT TEST FAIL: live STUN discovery failed: " + (res.Error ?? ""));
                    return false;
                }
                Console.WriteLine("NAT DISCOVERY OK: {0}:{1} (code {2})", res.PublicIp, res.PublicPort, res.InviteCode);
            }

            Console.WriteLine("NAT TRAVERSAL TEST PASSED");
            return true;
        }
    }
}
