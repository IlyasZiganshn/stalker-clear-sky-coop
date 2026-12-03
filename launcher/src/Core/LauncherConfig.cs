using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;

namespace ClearSkyCoop.Launcher
{
    public class LauncherConfig
    {
        private static string _resolvedConfigPath;

        public static string GetFallbackConfigPath()
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(Path.Combine(localApp, "ClearSkyCoop"), "launcher_config.ini");
        }

        public static string GetConfigPath()
        {
            if (!string.IsNullOrEmpty(_resolvedConfigPath)) return _resolvedConfigPath;

            string primary = null;
            try
            {
                string asmLoc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(asmLoc))
                {
                    string dir = Path.GetDirectoryName(asmLoc);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        primary = Path.Combine(dir, "launcher_config.ini");
                    }
                }
            }
            catch { }
            if (string.IsNullOrEmpty(primary))
                primary = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "launcher_config.ini");

            string fallback = GetFallbackConfigPath();
            if (File.Exists(primary))
                _resolvedConfigPath = primary;
            else if (File.Exists(fallback))
                _resolvedConfigPath = fallback;
            else
                _resolvedConfigPath = primary;

            return _resolvedConfigPath;
        }

        private static string ConfigPath
        {
            get { return GetConfigPath(); }
        }

        public static string SanitizeField(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("\r", " ").Replace("\n", " ").Replace("=", "-").Trim();
        }

        private static string SanitizeServerEntry(string entry)
        {
            return SanitizeField(entry).Replace(",", " ").Replace(";", " ");
        }

        public string PlayerName { get; set; }
        public string GamePath { get; set; }
        public string DirectIp { get; set; }
        public string DirectPort { get; set; }
        public string HostServerName { get; set; }
        public string HostPlayerName { get; set; }
        public int HostPort { get; set; }
        public bool HostBroadcast { get; set; }
        public bool HostSkipIntro { get; set; }
        public bool GlobalSkipIntro { get; set; }
        public List<string> RecentServers { get; set; }

        public LauncherConfig()
        {
            PlayerName = Environment.UserName;
            GamePath = "";
            DirectIp = "127.0.0.1";
            DirectPort = "27016";
            HostServerName = Environment.UserName + "'s Clear Sky Campaign";
            HostPlayerName = Environment.UserName;
            HostPort = 27016;
            HostBroadcast = true;
            HostSkipIntro = false;
            GlobalSkipIntro = false;
            RecentServers = new List<string>();
        }

        public static LauncherConfig Load()
        {
            return LoadFrom(ConfigPath);
        }

        public static LauncherConfig LoadFrom(string path)
        {
            LauncherConfig config = new LauncherConfig();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return config;

            try
            {
                string[] lines = File.ReadAllLines(path);
                foreach (string line in lines)
                {
                    string trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#") || trimmed.StartsWith(";")) continue;
                    int idx = trimmed.IndexOf('=');
                    if (idx <= 0) continue;
                    string key = trimmed.Substring(0, idx).Trim();
                    string val = trimmed.Substring(idx + 1).Trim();

                    switch (key.ToLowerInvariant())
                    {
                        case "playername": if (!string.IsNullOrEmpty(val)) config.PlayerName = SanitizeField(val); break;
                        case "gamepath": config.GamePath = SanitizeField(val); break;
                        case "directip": if (!string.IsNullOrEmpty(val)) config.DirectIp = SanitizeField(val); break;
                        case "directport":
                            int dp;
                            if (int.TryParse(val, out dp) && dp >= 1 && dp <= 65535)
                                config.DirectPort = dp.ToString();
                            break;
                        case "hostservername": if (!string.IsNullOrEmpty(val)) config.HostServerName = SanitizeField(val); break;
                        case "hostplayername": if (!string.IsNullOrEmpty(val)) config.HostPlayerName = SanitizeField(val); break;
                        case "hostport":
                            int hp;
                            if (int.TryParse(val, out hp) && hp >= 1 && hp <= 65535)
                                config.HostPort = hp;
                            break;
                        case "hostbroadcast": config.HostBroadcast = (val.ToLowerInvariant() == "true" || val == "1"); break;
                        case "hostskipintro": config.HostSkipIntro = (val.ToLowerInvariant() == "true" || val == "1"); break;
                        case "globalskipintro": config.GlobalSkipIntro = (val.ToLowerInvariant() == "true" || val == "1"); break;
                        case "recentservers":
                            if (!string.IsNullOrEmpty(val))
                            {
                                string[] parts = val.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                                foreach (var p in parts)
                                {
                                    string s = SanitizeServerEntry(p);
                                    if (!string.IsNullOrEmpty(s) && !config.RecentServers.Contains(s))
                                        config.RecentServers.Add(s);
                                }
                            }
                            break;
                    }
                }
            }
            catch { }
            return config;
        }

        public void Save()
        {
            SaveTo(ConfigPath, true);
        }

        public void SaveTo(string path, bool allowFallback)
        {
            if (HostPort < 1 || HostPort > 65535) HostPort = 27016;
            int directPortNum;
            if (!int.TryParse(DirectPort, out directPortNum) || directPortNum < 1 || directPortNum > 65535)
                DirectPort = "27016";

            List<string> cleanRecent = new List<string>();
            foreach (string r in RecentServers)
            {
                string cr = SanitizeServerEntry(r);
                if (!string.IsNullOrEmpty(cr) && !cleanRecent.Contains(cr)) cleanRecent.Add(cr);
            }

            List<string> lines = new List<string>
            {
                "# S.T.A.L.K.E.R. Clear Sky Co-op Launcher Settings",
                "PlayerName=" + SanitizeField(PlayerName),
                "GamePath=" + SanitizeField(GamePath),
                "DirectIp=" + SanitizeField(DirectIp),
                "DirectPort=" + SanitizeField(DirectPort),
                "HostServerName=" + SanitizeField(HostServerName),
                "HostPlayerName=" + SanitizeField(HostPlayerName),
                "HostPort=" + HostPort,
                "HostBroadcast=" + (HostBroadcast ? "1" : "0"),
                "HostSkipIntro=" + (HostSkipIntro ? "1" : "0"),
                "GlobalSkipIntro=" + (GlobalSkipIntro ? "1" : "0"),
                "RecentServers=" + string.Join(",", cleanRecent.ToArray())
            };

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllLines(path, lines);
            }
            catch
            {
                if (!allowFallback) throw;
                try
                {
                    string fb = GetFallbackConfigPath();
                    string fbDir = Path.GetDirectoryName(fb);
                    if (!string.IsNullOrEmpty(fbDir) && !Directory.Exists(fbDir)) Directory.CreateDirectory(fbDir);
                    File.WriteAllLines(fb, lines);
                    _resolvedConfigPath = fb;
                }
                catch { }
            }
        }

        public void AddRecentServer(string ip, int port)
        {
            if (string.IsNullOrWhiteSpace(ip) || port < 1 || port > 65535) return;
            string entry = SanitizeServerEntry(ip) + ":" + port;
            RecentServers.RemoveAll(s => string.Equals(s, entry, StringComparison.OrdinalIgnoreCase));
            RecentServers.Insert(0, entry);
            while (RecentServers.Count > 5) RecentServers.RemoveAt(RecentServers.Count - 1);
            Save();
        }
    }
}
