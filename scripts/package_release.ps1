# package_release.ps1
# Prepares a complete, self-contained distribution package for the 2nd PC / player.

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$legacySetupDir = Join-Path $repoRoot 'release\ClearSkyCoop_Setup'
$releaseDir = Join-Path $repoRoot 'release\ClearSkyCoop'
$zipPath = Join-Path $repoRoot 'release\ClearSkyCoop_Player_Setup.zip'

Write-Host "==> Creating release distribution at: $releaseDir"

foreach ($dirToClean in @($legacySetupDir, $releaseDir)) {
    if (Test-Path $dirToClean) {
        Remove-Item -Path $dirToClean -Recurse -Force
    }
}
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

# 1. Always rebuild Launcher cleanly before packaging
$launcherBuild = Join-Path $repoRoot 'launcher\build.ps1'
& $launcherBuild | Out-Null
$launcherExe = Join-Path $repoRoot 'ClearSkyCoopLauncher.exe'
if (-not (Test-Path $launcherExe)) {
    throw "ClearSkyCoopLauncher.exe missing after build"
}
Copy-Item -Path $launcherExe -Destination (Join-Path $releaseDir 'ClearSkyCoopLauncher.exe') -Force
Write-Host "  [+] Built and copied ClearSkyCoopLauncher.exe"

# 2. Copy bin\x64 binaries (excluding huge .pdb debug files)
$targetBin = Join-Path $releaseDir 'bin\x64'
New-Item -ItemType Directory -Path $targetBin -Force | Out-Null

$binarySources = @(
    (Join-Path $repoRoot 'bin\x64'),
    (Join-Path $repoRoot 'engine\src\bin\x64\Release')
)
foreach ($srcBin in $binarySources) {
    if (-not (Test-Path $srcBin)) { continue }
    Get-ChildItem -Path $srcBin -File | Where-Object { $_.Extension -ne '.pdb' } | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $targetBin $_.Name) -Force
    }
}

# Also copy utils if any non-pdb
$srcUtils = Join-Path $srcBin 'utils'
if (Test-Path $srcUtils) {
    $targetUtils = Join-Path $targetBin 'utils'
    New-Item -ItemType Directory -Path $targetUtils -Force | Out-Null
    Get-ChildItem -Path $srcUtils -File | Where-Object { $_.Extension -ne '.pdb' } | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $targetUtils $_.Name) -Force
    }
}
Write-Host "  [+] Copied OpenXRay x64 runtime binaries and DLLs to bin\x64"

# 3. Copy gamedata scripts
$srcGamedata = Join-Path $repoRoot 'gamedata'
if (Test-Path $srcGamedata) {
    $targetGamedata = Join-Path $releaseDir 'gamedata'
    Copy-Item -Path $srcGamedata -Destination $targetGamedata -Recurse -Force
    Write-Host "  [+] Copied gamedata scripts"
}

# 3.1 Copy diagnostic script
$targetScripts = Join-Path $releaseDir 'scripts'
New-Item -ItemType Directory -Path $targetScripts -Force | Out-Null
Copy-Item -Path (Join-Path $repoRoot 'scripts\collect_diagnostics.ps1') -Destination $targetScripts -Force
Write-Host "  [+] Copied scripts\collect_diagnostics.ps1"

# 4. Create bilingual player instructions
$instructionRu = @"
=====================================================================
  S.T.A.L.K.E.R.: ЧИСТОЕ НЕБО - КООПЕРАТИВНЫЙ МОД (ДЛЯ НАПАРНИКА)
=====================================================================

ТРЕБОВАНИЯ:
- На втором ПК должна быть установлена S.T.A.L.K.E.R.: Clear Sky (1.5.10).
  Оригинальные файлы игры НЕ изменяются — мод создаёт отдельную изолированную
  папку coop_game\ рядом с лаунчером.
- Сеть: локальная сеть (LAN), виртуальная сеть (Radmin/ZeroTier/Hamachi) или
  подключение по IP и UDP-порту 27016.

УСТАНОВКА (1 МИНУТА):
---------------------------------------------------------------------
1. Распакуйте архив ClearSkyCoop_Player_Setup.zip в любую папку (например C:\ClearSkyCoop).
2. Запустите ClearSkyCoopLauncher.exe.
3. Откройте вкладку 'Settings':
   - Убедитесь, что путь к оригинальной Clear Sky определён (иначе 'Browse...' / 'Auto-detect').
   - Нажмите 'Deploy runtime' — создастся папка coop_game\ с отдельным ClearSkyCoopGame.exe
     (при необходимости используется xrEngine.exe). В статусе должно быть 'Isolated runtime ready'.
   - Нажмите 'Firewall', если Windows блокирует подключение игры.

МЕНЮ ИГРЫ:
---------------------------------------------------------------------
- Собственное меню Clear Sky Co-op: 'NEW CO-OP CAMPAIGN', 'DIFFICULTY',
  'LOAD SAVED GAME', 'SETTINGS'.
- 'DIFFICULTY' переключает Novice/Stalker/Veteran/Master; 'NEW CO-OP CAMPAIGN'
  создаёт хост на порту из лаунчера и открывает то же лобби.
- Запуск меню, лобби и полный локальный цикл двух процессов пройдены (7/7 проверок).
  Прохождение на двух физических машинах требует ручного playtest'а и пока
  не подтверждено.

КАК ИГРАТЬ (ХОСТ - 1-Й ПК):
---------------------------------------------------------------------
1. Вкладка 'Host co-op session' -> укажите HostCallsign, порт (27016) -> 'Start game'.
2. Для подключения по сети нажмите 'Copy invite code' или 'Copy IP' и
   отправьте код/IP напарнику.

ПОДКЛЮЧЕНИЕ (КЛИЕНТ - 2-Й ПК):
---------------------------------------------------------------------
1. Вкладка 'Sessions' -> укажите ник в поле Name.
2. Подключитесь одним из способов:
   - По коду/IP: вставьте приглашение в поле Direct Host и нажмите 'Connect'
     (для проверки NAT есть кнопка 'Check NAT').
   - По локальной сети / VPN: выберите сервер в списке и нажмите 'Join game'.

УПРАВЛЕНИЕ В ИГРЕ:
---------------------------------------------------------------------
- Лобби: выберите скин, общайтесь в чате лобби и нажмите 'Ready'.
- Удерживайте [USE] (F) рядом с раненым напарником (до 3 м) — реанимация за 3 сек.
- [Колёсико мыши / Mouse3] — поставить 3D-метку / пинг для команды.
- [T] (клавиши 1-8 или клик) — колесо жестов и эмоций.
=====================================================================
"@

$instructionEn = @"
=====================================================================
  S.T.A.L.K.E.R.: CLEAR SKY CO-OP MOD (PLAYER SETUP PACKAGE)
=====================================================================

REQUIREMENTS:
- Installed S.T.A.L.K.E.R.: Clear Sky (v1.5.10) on the 2nd PC.
  Vanilla files stay untouched; the launcher builds an isolated coop_game\ runtime.
- Network: LAN, virtual LAN (Radmin/ZeroTier/Hamachi), or direct IP/port 27016.

SETUP:
---------------------------------------------------------------------
1. Extract ClearSkyCoop_Player_Setup.zip anywhere (e.g. C:\ClearSkyCoop).
2. Run ClearSkyCoopLauncher.exe.
3. Open 'Settings' -> verify vanilla Clear Sky path -> click 'Deploy runtime'.
   The isolated runtime starts through ClearSkyCoopGame.exe (xrEngine.exe is kept as fallback).
   Click 'Firewall' if Windows blocks the game connection.

GAME MENU:
---------------------------------------------------------------------
- Own menu: 'NEW CO-OP CAMPAIGN', 'DIFFICULTY', 'LOAD SAVED GAME', 'SETTINGS'.
- 'DIFFICULTY' cycles Novice/Stalker/Veteran/Master; 'NEW CO-OP CAMPAIGN'
  hosts on the launcher's port and opens the same in-game lobby.
- The menu, in-game lobby and full local two-process cycle passed (7/7 checks).
  Playing on two physical machines still requires a manual playtest and is
  not confirmed.

HOW TO PLAY:
---------------------------------------------------------------------
- Host ('Host co-op session'): set HostCallsign and port 27016, click 'Start game',
  then share 'Copy invite code' or 'Copy IP'.
- Join ('Sessions'): enter Name, select a LAN host and click 'Join game', or enter
  the host address and port and click 'Connect'.
- In-game lobby: pick skin, chat, click 'Ready'; host starts Continue / New Game.
  The full local two-process cycle passed; a two-machine playtest is still required.
- Controls: Hold [USE] (F) to revive downed teammates | [Mouse3] Ping | [T] Gestures.
=====================================================================
"@

Set-Content -Path (Join-Path $releaseDir 'ИНСТРУКЦИЯ.txt') -Value $instructionRu -Encoding utf8
Set-Content -Path (Join-Path $releaseDir 'INSTRUCTIONS.txt') -Value $instructionEn -Encoding utf8
Write-Host "  [+] Created ИНСТРУКЦИЯ.txt and INSTRUCTIONS.txt"

# 5. Create ZIP Archive with top-level ClearSkyCoop/ folder
if (Test-Path $zipPath) {
    Remove-Item -Path $zipPath -Force
}

Write-Host "==> Compressing into $zipPath..."
Compress-Archive -Path $releaseDir -DestinationPath $zipPath -CompressionLevel Optimal

$zipSizeMb = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)
Write-Host "==> DONE! Package ready: $zipPath ($zipSizeMb MB)"
