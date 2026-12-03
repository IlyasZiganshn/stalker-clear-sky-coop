using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ClearSkyCoop.Launcher
{
    public static class ModDeployer
    {
        public static string NormalizeGamePath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;

            string path = rawPath.Trim();
            // Strip quotes
            if ((path.StartsWith("\"") && path.EndsWith("\"")) ||
                (path.StartsWith("'") && path.EndsWith("'")))
            {
                path = path.Substring(1, path.Length - 2).Trim();
            }

            path = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            try
            {
                if (Directory.Exists(path))
                {
                    // Check if fsgame.ltx is in this directory
                    if (File.Exists(Path.Combine(path, "fsgame.ltx")))
                    {
                        return Path.GetFullPath(path);
                    }

                    // Check if user selected bin, bin\x64, bin\x86, etc.
                    if (path.EndsWith(@"\bin", StringComparison.OrdinalIgnoreCase) ||
                        path.EndsWith(@"\bin\x64", StringComparison.OrdinalIgnoreCase) ||
                        path.EndsWith(@"\bin\x86", StringComparison.OrdinalIgnoreCase))
                    {
                        DirectoryInfo parent = Directory.GetParent(path);
                        if (parent != null && File.Exists(Path.Combine(parent.FullName, "fsgame.ltx")))
                        {
                            return parent.FullName;
                        }
                        if (parent != null)
                        {
                            DirectoryInfo grandParent = parent.Parent;
                            if (grandParent != null && File.Exists(Path.Combine(grandParent.FullName, "fsgame.ltx")))
                            {
                                return grandParent.FullName;
                            }
                        }
                    }

                    // If user selected any subfolder where parent has fsgame.ltx
                    DirectoryInfo p = Directory.GetParent(path);
                    if (p != null && File.Exists(Path.Combine(p.FullName, "fsgame.ltx")))
                    {
                        return p.FullName;
                    }

                    return Path.GetFullPath(path);
                }
            }
            catch { }

            return path;
        }

        public static string GetIsolatedRuntimeDir()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                string loc = Path.GetDirectoryName(typeof(ModDeployer).Assembly.Location);
                if (!string.IsNullOrEmpty(loc)) baseDir = loc;
            }
            catch { }
            return Path.Combine(baseDir, "coop_game");
        }

        public static string ResolveEffectiveAppDataDir(string runtimeRoot)
        {
            string root = NormalizeGamePath(runtimeRoot);
            if (string.IsNullOrEmpty(root)) return string.Empty;

            try
            {
                string fsgame = Path.Combine(root, "fsgame.ltx");
                if (File.Exists(fsgame))
                {
                    foreach (string line in File.ReadAllLines(fsgame))
                    {
                        if (line.TrimStart().StartsWith(";")) continue;
                        if (Regex.IsMatch(line, @"^\s*\$app_data_root\$\s*=", RegexOptions.IgnoreCase))
                        {
                            string[] eq = line.Split(new[] { '=' }, 2);
                            if (eq.Length == 2)
                            {
                                string[] parts = eq[1].Split('|');
                                if (parts.Length >= 4)
                                {
                                    string rel = parts[3].Trim().TrimEnd('\\', '/');
                                    if (!string.IsNullOrEmpty(rel))
                                        return Path.Combine(root, rel);
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            string coopData = Path.Combine(root, "_appdata_coop_");
            if (Directory.Exists(coopData)) return coopData;
            return Path.Combine(root, "_appdata_");
        }

        public static bool IsIsolatedRuntimeReady(string vanillaGamePath)
        {
            string vanilla = NormalizeGamePath(vanillaGamePath);
            if (string.IsNullOrEmpty(vanilla) || !Directory.Exists(vanilla)) return false;

            string iso = GetIsolatedRuntimeDir();
            if (!IsModInstalled(iso)) return false;
            if (!File.Exists(Path.Combine(iso, @"gamedata\scripts\coop_main.script"))) return false;

            try
            {
                string fsgame = Path.Combine(iso, "fsgame.ltx");
                string expectedArch = vanilla.TrimEnd('\\', '/') + "\\";
                foreach (string line in File.ReadAllLines(fsgame))
                {
                    if (Regex.IsMatch(line, @"^\s*\$arch_dir\$\s*=", RegexOptions.IgnoreCase))
                    {
                        return line.IndexOf(expectedArch, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool IsModOrIsolatedReady(string gamePath)
        {
            return IsIsolatedRuntimeReady(gamePath) || IsModInstalled(gamePath);
        }

        public static bool HasGameExecutable(string gamePath)
        {
            if (string.IsNullOrEmpty(gamePath)) return false;
            return HasGameExecutableInDir(Path.Combine(gamePath, "bin", "x64"));
        }

        public static bool HasGameExecutableInDir(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            return File.Exists(Path.Combine(dir, "ClearSkyCoopGame.exe")) ||
                   File.Exists(Path.Combine(dir, "xrEngine.exe"));
        }

        public static bool IsAnyGameProcessRunning()
        {
            foreach (string name in new string[] { "ClearSkyCoopGame", "xrEngine" })
            {
                try
                {
                    if (Process.GetProcessesByName(name).Length > 0) return true;
                }
                catch { }
            }
            return false;
        }

        public static string ResolveRuntimeRoot(string gamePath)
        {
            if (IsIsolatedRuntimeReady(gamePath))
                return GetIsolatedRuntimeDir();
            return NormalizeGamePath(gamePath);
        }

        public static bool DeployIsolatedRuntime(string vanillaGamePath, out string isolatedRoot, out string error)
        {
            isolatedRoot = GetIsolatedRuntimeDir();
            error = null;
            try
            {
                string vanilla = NormalizeGamePath(vanillaGamePath);
                if (string.IsNullOrEmpty(vanilla) || !Directory.Exists(vanilla))
                {
                    error = "Vanilla Clear Sky path does not exist:\n" + vanillaGamePath;
                    return false;
                }

                if (!File.Exists(Path.Combine(vanilla, "fsgame.ltx")))
                {
                    error = "Selected folder does not contain fsgame.ltx:\n" + vanilla;
                    return false;
                }

                // Only block isolated game instances that are actually running
                try
                {
                    string isolatedBin = Path.Combine(isolatedRoot, @"bin\x64");
                    foreach (string procName in new string[] { "ClearSkyCoopGame", "xrEngine" })
                    {
                        foreach (Process p in Process.GetProcessesByName(procName))
                        {
                            try
                            {
                                if (p.MainModule == null) continue;
                                string exePath = Path.GetFullPath(p.MainModule.FileName);
                                if (exePath.StartsWith(isolatedBin, StringComparison.OrdinalIgnoreCase))
                                {
                                    error = "Isolated Co-op game is currently running. Close it before redeploying.";
                                    return false;
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                string checkedLog;
                string sourceBin = GetModSourceDir(out checkedLog);
                if (string.IsNullOrEmpty(sourceBin))
                {
                    error = "Mod binaries (bin\\x64\\ClearSkyCoopGame.exe or xrEngine.exe) not found.\n\nChecked paths:\n" + checkedLog;
                    return false;
                }

                if (!Directory.Exists(isolatedRoot))
                    Directory.CreateDirectory(isolatedRoot);

                SafeCopyDirectory(sourceBin, Path.Combine(isolatedRoot, @"bin\x64"));

                string srcGamedata = GetGamedataSourceDir();
                if (!string.IsNullOrEmpty(srcGamedata) && Directory.Exists(srcGamedata))
                {
                    SafeCopyDirectory(srcGamedata, Path.Combine(isolatedRoot, "gamedata"));
                }

                string vRoot = vanilla.TrimEnd('\\', '/') + "\\";
                string[] fsLines = new string[]
                {
                    "; Isolated Clear Sky Co-op virtual filesystem (vanilla directory stays untouched)",
                    "$arch_dir$              = false| false| " + vRoot,
                    "$game_arch_mp$          = false| false| $arch_dir$|            mp\\",
                    "$arch_dir_levels$       = false| false| $arch_dir$|            levels\\",
                    "$arch_dir_resources$    = false| false| $arch_dir$|            resources\\",
                    "$arch_dir_localization$ = false| false| $arch_dir$|            localization\\",
                    "$arch_dir_patches$      = false| true|  $arch_dir$|            patches\\",
                    "$game_data$             = true|  true|  $fs_root$|            gamedata\\",
                    "$game_ai$               = true|  false| $game_data$|          ai\\",
                    "$game_spawn$            = true|  false| $game_data$|          spawns\\",
                    "$game_levels$           = true|  false| $game_data$|          levels\\",
                    "$game_meshes$           = true|  true|  $game_data$|          meshes\\|       *.ogf;*.omf|   Game Object files",
                    "$game_anims$            = true|  true|  $game_data$|          anims\\|        *.anm;*.anms|  Animation files",
                    "$game_dm$               = true|  true|  $game_data$|          meshes\\|       *.dm|          Detail Model files",
                    "$game_shaders$          = true|  true|  $game_data$|          shaders\\",
                    "$game_sounds$           = true|  true|  $game_data$|          sounds\\",
                    "$game_textures$         = true|  true|  $game_data$|          textures\\",
                    "$game_config$           = true|  false| $game_data$|          configs\\",
                    "$game_weathers$         = true|  false| $game_config$|        environment\\weathers",
                    "$game_weather_effects$  = true|  false| $game_config$|        environment\\weather_effects",
                    "$textures$              = true|  true|  $game_data$|          textures\\",
                    "$level$                 = false| false| $game_levels$",
                    "$game_scripts$          = true|  false| $game_data$|          scripts\\|      *.script|      Game script files",
                    "$app_data_root$         = true|  false| $fs_root$|            _appdata_coop_\\",
                    "$logs$                  = true|  false| $app_data_root$|      logs\\",
                    "$screenshots$           = true|  false| $app_data_root$|      screenshots\\",
                    "$game_saves$            = true|  false| $app_data_root$|      savedgames\\",
                    "$downloads$             = false| false| $app_data_root$"
                };
                File.WriteAllLines(Path.Combine(isolatedRoot, "fsgame.ltx"), fsLines);

                string appDataDir = Path.Combine(isolatedRoot, "_appdata_coop_");
                Directory.CreateDirectory(appDataDir);
                Directory.CreateDirectory(Path.Combine(appDataDir, "logs"));
                Directory.CreateDirectory(Path.Combine(appDataDir, "savedgames"));
                Directory.CreateDirectory(Path.Combine(appDataDir, "screenshots"));

                string userLtx = Path.Combine(appDataDir, "user.ltx");
                if (!File.Exists(userLtx))
                {
                    File.WriteAllText(userLtx, "rs_always_active 1\r\n");
                }
                else
                {
                    string userContent = File.ReadAllText(userLtx);
                    if (!userContent.Contains("rs_always_active"))
                        File.AppendAllText(userLtx, "\r\nrs_always_active 1\r\n");
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool IsModInstalled(string gamePath)
        {
            string normPath = NormalizeGamePath(gamePath);
            if (string.IsNullOrEmpty(normPath) || !Directory.Exists(normPath)) return false;

            string netServerDll = Path.Combine(normPath, @"bin\x64\xrNetServer.dll");
            string gameDll = Path.Combine(normPath, @"bin\x64\xrGame.dll");
            string fsgame = Path.Combine(normPath, "fsgame.ltx");

            return HasGameExecutable(normPath) && File.Exists(netServerDll) && File.Exists(gameDll) && File.Exists(fsgame);
        }

        public static string GetModSourceDir()
        {
            string checkedLog;
            return GetModSourceDir(out checkedLog);
        }

        public static string GetModSourceDir(out string checkedLog)
        {
            List<string> candidateBases = new List<string>();

            try
            {
                string loc = Path.GetDirectoryName(typeof(ModDeployer).Assembly.Location);
                if (!string.IsNullOrEmpty(loc) && !candidateBases.Contains(loc))
                    candidateBases.Add(loc);
            }
            catch { }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (!string.IsNullOrEmpty(baseDir) && !candidateBases.Contains(baseDir))
                candidateBases.Add(baseDir);

            try
            {
                string curDir = Directory.GetCurrentDirectory();
                if (!string.IsNullOrEmpty(curDir) && !candidateBases.Contains(curDir))
                    candidateBases.Add(curDir);
            }
            catch { }

            string[] subPaths = new string[]
            {
                "",
                @"x64",
                @"bin\x64",
                @"bin",
                @"engine\src\bin\x64\Release",
                @"local\game-host\bin\x64",
                @"local\game-client\bin\x64"
            };

            List<string> testedPaths = new List<string>();

            foreach (string b in candidateBases)
            {
                DirectoryInfo dir = new DirectoryInfo(b);
                for (int level = 0; level < 6 && dir != null; level++)
                {
                    foreach (string sub in subPaths)
                    {
                        try
                        {
                            string candidate = string.IsNullOrEmpty(sub)
                                ? dir.FullName
                                : Path.GetFullPath(Path.Combine(dir.FullName, sub));

                            if (!testedPaths.Contains(candidate))
                            {
                                testedPaths.Add(candidate);
                                if (Directory.Exists(candidate))
                                {
                                    if (HasGameExecutableInDir(candidate) && File.Exists(Path.Combine(candidate, "xrNetServer.dll")))
                                    {
                                        checkedLog = string.Join("\n", testedPaths.ToArray());
                                        return candidate;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    dir = dir.Parent;
                }
            }

            // Also check known workspace paths if running under developer machine
            string[] knownDevPaths = new string[]
            {
                @"D:\projects\personal\Clear Sky - Coop\bin\x64",
                @"D:\projects\personal\Clear Sky - Coop\engine\src\bin\x64\Release",
                @"D:\projects\personal\Clear Sky - Coop\local\game-host\bin\x64"
            };

            foreach (string devPath in knownDevPaths)
            {
                if (!testedPaths.Contains(devPath))
                {
                    testedPaths.Add(devPath);
                    if (Directory.Exists(devPath))
                    {
                        if (HasGameExecutableInDir(devPath) && File.Exists(Path.Combine(devPath, "xrNetServer.dll")))
                        {
                            checkedLog = string.Join("\n", testedPaths.ToArray());
                            return devPath;
                        }
                    }
                }
            }

            checkedLog = string.Join("\n", testedPaths.ToArray());
            return null;
        }

        public static string GetGamedataSourceDir()
        {
            List<string> candidateBases = new List<string>();

            try
            {
                string loc = Path.GetDirectoryName(typeof(ModDeployer).Assembly.Location);
                if (!string.IsNullOrEmpty(loc) && !candidateBases.Contains(loc))
                    candidateBases.Add(loc);
            }
            catch { }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (!string.IsNullOrEmpty(baseDir) && !candidateBases.Contains(baseDir))
                candidateBases.Add(baseDir);

            foreach (string b in candidateBases)
            {
                DirectoryInfo dir = new DirectoryInfo(b);
                for (int i = 0; i < 6 && dir != null; i++)
                {
                    string candidate = Path.Combine(dir.FullName, "gamedata");
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                    dir = dir.Parent;
                }
            }

            string devGamedata = @"D:\projects\personal\Clear Sky - Coop\gamedata";
            if (Directory.Exists(devGamedata)) return devGamedata;

            return null;
        }

        public static void SafeCopyFile(string source, string destination)
        {
            if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                return;

            string destDir = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            if (File.Exists(destination))
            {
                try
                {
                    FileAttributes attrs = File.GetAttributes(destination);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(destination, attrs & ~FileAttributes.ReadOnly);
                    }
                }
                catch { }
            }

            File.Copy(source, destination, true);

            try
            {
                FileAttributes attrs = File.GetAttributes(destination);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(destination, attrs & ~FileAttributes.ReadOnly);
                }
            }
            catch { }
        }

        public static void SafeCopyDirectory(string sourceDir, string destinationDir)
        {
            DirectoryInfo dir = new DirectoryInfo(sourceDir);
            if (!dir.Exists) return;

            if (!Directory.Exists(destinationDir))
            {
                Directory.CreateDirectory(destinationDir);
            }

            try
            {
                FileAttributes dirAttrs = File.GetAttributes(destinationDir);
                if ((dirAttrs & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(destinationDir, dirAttrs & ~FileAttributes.ReadOnly);
                }
            }
            catch { }

            foreach (FileInfo file in dir.GetFiles())
            {
                string targetFilePath = Path.Combine(destinationDir, file.Name);
                SafeCopyFile(file.FullName, targetFilePath);
            }

            foreach (DirectoryInfo subDir in dir.GetDirectories())
            {
                string newDestinationDir = Path.Combine(destinationDir, subDir.Name);
                SafeCopyDirectory(subDir.FullName, newDestinationDir);
            }
        }

        public static bool DeployMod(string gamePath, out string error)
        {
            error = null;
            try
            {
                string normPath = NormalizeGamePath(gamePath);
                if (string.IsNullOrEmpty(normPath) || !Directory.Exists(normPath))
                {
                    error = "Game path does not exist:\n" + gamePath;
                    return false;
                }

                string fsgame = Path.Combine(normPath, "fsgame.ltx");
                if (!File.Exists(fsgame))
                {
                    error = "Selected directory does not appear to be S.T.A.L.K.E.R.: Clear Sky.\n'fsgame.ltx' was not found in:\n" + normPath;
                    return false;
                }

                // Check for running game instances that lock files
                try
                {
                    if (IsAnyGameProcessRunning())
                    {
                        error = "S.T.A.L.K.E.R.: Clear Sky (ClearSkyCoopGame.exe or xrEngine.exe) is currently running.\nPlease close the game before installing or updating mod files.";
                        return false;
                    }
                }
                catch { }

                string checkedLog;
                string sourceBin = GetModSourceDir(out checkedLog);
                if (string.IsNullOrEmpty(sourceBin))
                {
                    error = "Mod binaries (bin\\x64\\ClearSkyCoopGame.exe or xrEngine.exe) not found in launcher distribution.\n\nChecked paths:\n" + checkedLog;
                    return false;
                }

                // 1. Copy x64 binaries into <gamePath>\bin\x64
                string targetBin = Path.Combine(normPath, @"bin\x64");
                SafeCopyDirectory(sourceBin, targetBin);

                // 2. Deploy gamedata scripts if available
                string srcGamedata = GetGamedataSourceDir();
                if (!string.IsNullOrEmpty(srcGamedata) && Directory.Exists(srcGamedata))
                {
                    SafeCopyDirectory(srcGamedata, Path.Combine(normPath, "gamedata"));
                }

                // 3. Configure fsgame.ltx to use local _appdata_ and allow loose gamedata
                try
                {
                    FileAttributes fsAttrs = File.GetAttributes(fsgame);
                    if ((fsAttrs & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(fsgame, fsAttrs & ~FileAttributes.ReadOnly);
                    }

                    // Create backup if not already saved
                    string fsgameBak = Path.Combine(normPath, "fsgame.ltx.coop_backup");
                    if (!File.Exists(fsgameBak))
                    {
                        File.Copy(fsgame, fsgameBak, false);
                    }

                    string[] lines = File.ReadAllLines(fsgame);
                    bool appDataFound = false;
                    bool gameDataFound = false;

                    Regex appDataRegex = new Regex(@"^\s*\$app_data_root\$\s*=.*", RegexOptions.IgnoreCase);
                    Regex gameDataRegex = new Regex(@"^\s*\$game_data\$\s*=.*", RegexOptions.IgnoreCase);

                    List<string> updatedLines = new List<string>();
                    foreach (string line in lines)
                    {
                        if (appDataRegex.IsMatch(line))
                        {
                            updatedLines.Add("$app_data_root$         = true|  false| $fs_root$|            _appdata_\\");
                            appDataFound = true;
                        }
                        else if (gameDataRegex.IsMatch(line))
                        {
                            updatedLines.Add("$game_data$             = true|  true|  $fs_root$|            gamedata\\");
                            gameDataFound = true;
                        }
                        else
                        {
                            updatedLines.Add(line);
                        }
                    }

                    if (!appDataFound)
                    {
                        updatedLines.Insert(0, "$app_data_root$         = true|  false| $fs_root$|            _appdata_\\");
                    }
                    if (!gameDataFound)
                    {
                        updatedLines.Add("$game_data$             = true|  true|  $fs_root$|            gamedata\\");
                    }

                    File.WriteAllLines(fsgame, updatedLines.ToArray());
                }
                catch (Exception ex)
                {
                    error = "Failed to update fsgame.ltx: " + ex.Message;
                    return false;
                }

                // 4. Ensure _appdata_ directories exist
                string appDataDir = Path.Combine(normPath, "_appdata_");
                string logsDir = Path.Combine(appDataDir, "logs");
                string savesDir = Path.Combine(appDataDir, "savedgames");
                string shotsDir = Path.Combine(appDataDir, "screenshots");

                if (!Directory.Exists(appDataDir)) Directory.CreateDirectory(appDataDir);
                if (!Directory.Exists(logsDir)) Directory.CreateDirectory(logsDir);
                if (!Directory.Exists(savesDir)) Directory.CreateDirectory(savesDir);
                if (!Directory.Exists(shotsDir)) Directory.CreateDirectory(shotsDir);

                // 5. Ensure default user.ltx has rs_always_active 1 (prevents stalling on alt-tab)
                try
                {
                    string userLtx = Path.Combine(appDataDir, "user.ltx");
                    if (!File.Exists(userLtx))
                    {
                        File.WriteAllText(userLtx, "rs_always_active 1\r\n");
                    }
                    else
                    {
                        string userContent = File.ReadAllText(userLtx);
                        if (!userContent.Contains("rs_always_active"))
                        {
                            File.AppendAllText(userLtx, "\r\nrs_always_active 1\r\n");
                        }
                    }
                }
                catch { }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
