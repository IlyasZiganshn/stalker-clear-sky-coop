using System;
using System.IO;
using System.Diagnostics;

namespace ClearSkyCoop.Launcher
{
    public static class SessionLauncher
    {
        private static void EnableSessionMarkers(string runtimeRoot, int port)
        {
            try
            {
                string appData = ModDeployer.ResolveEffectiveAppDataDir(runtimeRoot);
                if (string.IsNullOrEmpty(appData)) appData = Path.Combine(runtimeRoot, "_appdata_");
                if (!Directory.Exists(appData)) Directory.CreateDirectory(appData);
                File.WriteAllText(Path.Combine(appData, "coop_lobby_mode"), "1");
                File.WriteAllText(Path.Combine(appData, "coop_host_port"), port.ToString());
            }
            catch { }
        }

        public static string SanitizePlayerName(string playerName)
        {
            string clean = string.IsNullOrWhiteSpace(playerName) ? "Player" : playerName.Trim();
            clean = clean.Replace("\"", "").Replace(";", "").Replace("\r", "").Replace("\n", "").Replace(" ", "_");
            if (clean.Length > 24) clean = clean.Substring(0, 24);
            return string.IsNullOrEmpty(clean) ? "Player" : clean;
        }

        public static string BuildHostArgs(int port, bool skipIntro = false)
        {
            return BuildHostArgs(port, "Player", skipIntro);
        }

        public static string BuildHostArgs(int port, string playerName, bool skipIntro = false)
        {
            string intro = skipIntro ? " -nogameintro" : "";
            string cleanName = SanitizePlayerName(playerName);
            return string.Format("-cs -nointro{0} -force_flushlog -exec \"coop_listen {1} {2}; start server(all/single/alife/new)\"",
                intro, port, cleanName);
        }

        public static string BuildJoinArgs(string hostIp, int port, string playerName, bool skipIntro = false)
        {
            string intro = skipIntro ? " -nogameintro" : "";
            string cleanName = SanitizePlayerName(playerName);
            return string.Format("-cs -nointro{0} -force_flushlog -exec \"coop_connect {1}:{2} {3}; start server(all/single/alife/new)\"",
                intro, hostIp, port, cleanName);
        }

        public static string ResolveGameExecutable(string gamePath)
        {
            if (string.IsNullOrEmpty(gamePath)) return string.Empty;

            string coopExe = Path.Combine(gamePath, @"bin\x64\ClearSkyCoopGame.exe");
            if (File.Exists(coopExe)) return coopExe;

            string engineExe = Path.Combine(gamePath, @"bin\x64\xrEngine.exe");
            return File.Exists(engineExe) ? engineExe : string.Empty;
        }

        public static Process StartHost(string rawGamePath, int port, out string error)
        {
            return StartHost(rawGamePath, port, "Player", false, out error);
        }

        public static Process StartHost(string rawGamePath, int port, bool skipIntro, out string error)
        {
            return StartHost(rawGamePath, port, "Player", skipIntro, out error);
        }

        public static Process StartHost(string rawGamePath, int port, string playerName, bool skipIntro, out string error)
        {
            error = null;
            if (port < 1 || port > 65535)
            {
                error = "Port must be between 1 and 65535.";
                return null;
            }
            try
            {
                string gamePath = ModDeployer.ResolveRuntimeRoot(rawGamePath);
                if (string.IsNullOrEmpty(gamePath) || !Directory.Exists(gamePath))
                {
                    error = "Invalid game directory: " + rawGamePath;
                    return null;
                }

                string exe = ResolveGameExecutable(gamePath);
                if (string.IsNullOrEmpty(exe))
                {
                    error = "Neither bin\\x64\\ClearSkyCoopGame.exe nor bin\\x64\\xrEngine.exe was found at:\n" + gamePath + "\n\nPlease deploy mod files under the Settings tab.";
                    return null;
                }

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = BuildHostArgs(port, playerName, skipIntro),
                    WorkingDirectory = gamePath,
                    UseShellExecute = false,
                    CreateNoWindow = false
                };

                EnableSessionMarkers(gamePath, port);
                return Process.Start(psi);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        public static Process StartClient(string rawGamePath, string hostIp, int port, string playerName, out string error)
        {
            return StartClient(rawGamePath, hostIp, port, playerName, false, out error);
        }

        public static Process StartClient(string rawGamePath, string hostIp, int port, string playerName, bool skipIntro, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(hostIp))
            {
                error = "Target host address cannot be empty.";
                return null;
            }
            if (port < 1 || port > 65535)
            {
                error = "Port must be between 1 and 65535.";
                return null;
            }
            try
            {
                string gamePath = ModDeployer.ResolveRuntimeRoot(rawGamePath);
                if (string.IsNullOrEmpty(gamePath) || !Directory.Exists(gamePath))
                {
                    error = "Invalid game directory: " + rawGamePath;
                    return null;
                }

                string exe = ResolveGameExecutable(gamePath);
                if (string.IsNullOrEmpty(exe))
                {
                    error = "Neither bin\\x64\\ClearSkyCoopGame.exe nor bin\\x64\\xrEngine.exe was found at:\n" + gamePath + "\n\nPlease deploy mod files under the Settings tab.";
                    return null;
                }

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = BuildJoinArgs(hostIp, port, playerName, skipIntro),
                    WorkingDirectory = gamePath,
                    UseShellExecute = false,
                    CreateNoWindow = false
                };

                EnableSessionMarkers(gamePath, port);
                return Process.Start(psi);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }
    }
}
