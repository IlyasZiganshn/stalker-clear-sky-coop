using System;
using System.IO;
using System.Drawing;
using System.Threading;
using System.Diagnostics;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace ClearSkyCoop.Launcher
{
    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                SetProcessDPIAware();
            }
            catch { }

            try
            {
                using (Graphics dpiProbe = Graphics.FromHwnd(IntPtr.Zero))
                    Theme.InitScale(dpiProbe.DpiX);
            }
            catch { }

            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();

                if (cmd == "--detect" || cmd == "-detect")
                {
                    string path = GameLocator.DetectGamePath();
                    if (!string.IsNullOrEmpty(path))
                    {
                        Console.WriteLine(path);
                        return 0;
                    }
                    Console.Error.WriteLine("Clear Sky installation not detected");
                    return 1;
                }

                if (cmd == "--start-host")
                {
                    int port = args.Length >= 2 ? int.Parse(args[1]) : 27016;
                    string gamePath = GameLocator.DetectGamePath();
                    string err;
                    Process p = SessionLauncher.StartHost(gamePath, port, true, out err);
                    if (p != null)
                    {
                        Console.WriteLine("HOST_STARTED:" + p.Id);
                        return 0;
                    }
                    Console.Error.WriteLine("ERROR:" + err);
                    return 1;
                }

                if (cmd == "--deploy-isolated")
                {
                    string vanilla = args.Length >= 2 ? args[1] : GameLocator.DetectGamePath();
                    string isoRoot;
                    string err;
                    if (ModDeployer.DeployIsolatedRuntime(vanilla, out isoRoot, out err))
                    {
                        Console.WriteLine("ISOLATED_READY:" + isoRoot);
                        return 0;
                    }
                    Console.Error.WriteLine("DEPLOY_ERROR:" + err);
                    return 1;
                }

                if (cmd == "--host-cmd" && args.Length >= 2)
                {
                    int port = int.Parse(args[1]);
                    string name = args.Length >= 3 ? args[2] : "Player";
                    Console.WriteLine(SessionLauncher.BuildHostArgs(port, name));
                    return 0;
                }

                if (cmd == "--test-launcher")
                {
                    return RunLauncherSelfTests() ? 0 : 1;
                }

                if (cmd == "--join-cmd" && args.Length >= 4)
                {
                    string ip = args[1];
                    int port = int.Parse(args[2]);
                    string name = args[3];
                    Console.WriteLine(SessionLauncher.BuildJoinArgs(ip, port, name));
                    return 0;
                }

                if (cmd == "--test-lobby")
                {
                    Console.WriteLine("Running automated lobby discovery test on port 27015...");
                    using (LobbyBeaconService service = new LobbyBeaconService())
                    {
                        bool detected = false;
                        service.OnServerUpdated += (srv) =>
                        {
                            if (srv.ServerName == "AutomatedTestServer")
                            {
                                Console.WriteLine("Discovered server: " + srv.DisplayText);
                                detected = true;
                            }
                        };

                        service.StartListener();

                        LobbyServerInfo testServer = new LobbyServerInfo
                        {
                            ServerName = "AutomatedTestServer",
                            HostName = "TestHost",
                            IP = "127.0.0.1",
                            Port = 27016,
                            Level = "marsh",
                            CurrentPlayers = 1,
                            MaxPlayers = 4
                        };

                        service.StartBroadcaster(testServer);

                        // Wait up to 3 seconds for broadcast to arrive
                        for (int i = 0; i < 30; i++)
                        {
                            if (detected) break;
                            Thread.Sleep(100);
                        }

                        service.StopBroadcaster();

                        if (detected)
                        {
                            Console.WriteLine("LOBBY DISCOVERY TEST PASSED");
                            return 0;
                        }
                        else
                        {
                            Console.Error.WriteLine("LOBBY DISCOVERY TIMEOUT");
                            return 1;
                        }
                    }
                }

                if (cmd == "--test-nat")
                {
                    return NatTraversalService.RunAutomatedNatSelfTest() ? 0 : 1;
                }
            }

            // Normal GUI launch
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
                return 0;
            }
            catch (Exception ex)
            {
                string crashLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "launcher_crash.log");
                File.WriteAllText(crashLog, ex.ToString());
                Console.Error.WriteLine("LAUNCHER CRASH: " + ex);
                MessageBox.Show(ex.ToString(), "Launcher Crash Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static bool RunLauncherSelfTests()
        {
            string ip = NetworkHelper.GetLocalIpAddress();
            Console.WriteLine("LOCAL_IP=" + ip);
            if (string.IsNullOrEmpty(ip) || ip == "127.0.0.1")
            {
                Console.WriteLine("WARN: Loopback fallback IP detected");
            }

            string hostArgs = SessionLauncher.BuildHostArgs(27016, "Major Degtyarev", true);
            if (!hostArgs.Contains("coop_listen 27016 Major_Degtyarev") || !hostArgs.Contains("-nogameintro"))
            {
                Console.Error.WriteLine("FAIL: BuildHostArgs mismatch: " + hostArgs);
                return false;
            }

            LobbyServerInfo bad;
            if (LobbyBeaconService.TryParseBeaconPacket("CS_COOP_BEACON_V1|Srv|Host|notaport|marsh|x|4", "192.168.1.10", out bad))
            {
                Console.Error.WriteLine("FAIL: Malformed beacon packet should have been rejected");
                return false;
            }

            LobbyServerInfo good;
            if (!LobbyBeaconService.TryParseBeaconPacket("CS_COOP_BEACON_V1|Zone Squad|Scar|27016|marsh|1|4", "192.168.1.10", out good) ||
                good.Port != 27016 || good.CurrentPlayers != 1)
            {
                Console.Error.WriteLine("FAIL: Valid beacon packet failed to parse");
                return false;
            }

            string tmpCfg = Path.Combine(Path.GetTempPath(), "csc_test_cfg_" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                LauncherConfig cfg = new LauncherConfig
                {
                    PlayerName = "Scar=One\nLine2",
                    HostServerName = "Swamp=Coop",
                    HostPort = 27099,
                    DirectPort = "27099"
                };
                cfg.SaveTo(tmpCfg, false);
                LauncherConfig loaded = LauncherConfig.LoadFrom(tmpCfg);
                if (loaded.HostPort != 27099 || loaded.PlayerName.Contains("=") || loaded.PlayerName.Contains("\n"))
                {
                    Console.Error.WriteLine("FAIL: LauncherConfig sanitization roundtrip failed");
                    return false;
                }
            }
            finally
            {
                if (File.Exists(tmpCfg)) File.Delete(tmpCfg);
            }

            Console.WriteLine("LAUNCHER SELF TESTS PASSED");
            return true;
        }
    }
}
