# Live 2-player Full Campaign Flow Test:
# Launches two isolated copies using our own ClearSkyCoopGame.exe (falls back to
# xrEngine.exe) with real Launcher command-line style. Without -SkipIntro the
# real Clear Sky Marsh intro cutscene and story mission run.
# Connects Host ("HostStalker") <-> Client ("PartnerStalker"), passes Pre-Match Lobby,
# completes cutscene sync + partner positioning, checks mission/task & story flag sync,
# and verifies joint co-op actions (movement, HUD, marker ping, gesture, door/world).

param(
    [string]$HostDir = 'local\game-host',
    [string]$ClientDir = 'local\game-client',
    [int]$Port = 27016,
    [string]$Server = 'all/single/alife/new',
    [int]$ClientDelaySeconds = 10,
    [int]$TimeoutSeconds = 110,
    [string]$HostName = 'HostStalker',
    [string]$ClientName = 'PartnerStalker',
    [switch]$SkipIntro,
    [switch]$Keep,
    [switch]$ShowLogs
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))

function Resolve-Copy([string]$path) {
    $full = if ([System.IO.Path]::IsPathRooted($path)) { $path } else { Join-Path $root $path }
    $exe = Join-Path $full 'bin\x64\ClearSkyCoopGame.exe'
    if (-not (Test-Path $exe)) {
        $exe = Join-Path $full 'bin\x64\xrEngine.exe'
    }
    if (-not (Test-Path $exe)) { throw "no engine at $exe" }
    $appData = Join-Path $full '_appdata_'
    if (-not (Test-Path $appData)) {
        $coopAppData = Join-Path $full '_appdata_coop_'
        if (Test-Path $coopAppData) { $appData = $coopAppData }
    }
    return [pscustomobject]@{
        Root    = $full
        Exe     = $exe
        AppData = $appData
        Logs    = (Join-Path $appData 'logs')
        Saves   = (Join-Path $appData 'savedgames')
    }
}

function Newest-Log([string]$logsDir, [datetime]$since) {
    if (-not (Test-Path $logsDir)) { return $null }
    Get-ChildItem $logsDir -Filter '*.log' -File |
        Where-Object { $_.LastWriteTime -ge $since } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
}

function Test-Pattern([string]$path, [string]$pattern) {
    return (Test-Path $path) -and (Select-String -Path $path -Pattern $pattern -Quiet)
}

Get-Process ClearSkyCoopGame,xrEngine -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

$hostCopy = Resolve-Copy $HostDir
$clientCopy = Resolve-Copy $ClientDir

Copy-Item (Join-Path $root 'gamedata\*') (Join-Path $hostCopy.Root 'gamedata') -Recurse -Force
Copy-Item (Join-Path $root 'gamedata\*') (Join-Path $clientCopy.Root 'gamedata') -Recurse -Force

if (Test-Path $hostCopy.Logs) { Get-ChildItem $hostCopy.Logs -Filter '*.log' | Remove-Item -Force -ErrorAction SilentlyContinue }
if (Test-Path $clientCopy.Logs) { Get-ChildItem $clientCopy.Logs -Filter '*.log' | Remove-Item -Force -ErrorAction SilentlyContinue }
foreach ($fn in 'coop_lobby_cmd.txt', 'coop_cmd.txt', 'coop_marker_cmd.txt', 'coop_gesture_cmd.txt', 'coop_revive_cmd.txt', 'coop_world_cmd.txt', 'coop_dialog_cmd.txt') {
    Remove-Item (Join-Path $hostCopy.AppData $fn) -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $clientCopy.AppData $fn) -Force -ErrorAction SilentlyContinue
}

# Temporarily stash existing Host saves so Host starts a clean New Game campaign with intro cutscene
$saveBackupDir = Join-Path ([System.IO.Path]::GetTempPath()) ('csc_saves_bak_' + [guid]::NewGuid().ToString('N'))
if (Test-Path $hostCopy.Saves) {
    $existingSaves = Get-ChildItem $hostCopy.Saves -File -ErrorAction SilentlyContinue
    if ($existingSaves -and $existingSaves.Count -gt 0) {
        New-Item -ItemType Directory -Force -Path $saveBackupDir | Out-Null
        foreach ($s in $existingSaves) { Move-Item $s.FullName $saveBackupDir -Force }
    }
}

Set-Content -Path (Join-Path $hostCopy.AppData 'coop_lobby_mode') -Value '1' -Encoding ASCII
Set-Content -Path (Join-Path $clientCopy.AppData 'coop_lobby_mode') -Value '1' -Encoding ASCII

$started = Get-Date
$introFlag = if ($SkipIntro) { ' -nogameintro' } else { '' }
$hostArgs = @('-cs', '-nointro')
$clientArgs = @('-cs', '-nointro')
if ($SkipIntro) {
    $hostArgs += '-nogameintro'
    $clientArgs += '-nogameintro'
}
$hostArgs += @('-force_flushlog', '-exec', "coop_listen $Port $HostName; start server($Server)")
$clientArgs += @('-force_flushlog', '-exec', "coop_connect 127.0.0.1:$Port $ClientName; start server($Server)")

$checks = [ordered]@{}
Write-Host "==> Starting Host ($HostName) & Client ($ClientName)..."
$hostProcess = Start-Process -FilePath $hostCopy.Exe -WorkingDirectory $hostCopy.Root -ArgumentList $hostArgs -PassThru
$clientProcess = $null

try {
    Start-Sleep -Seconds $ClientDelaySeconds
    $clientProcess = Start-Process -FilePath $clientCopy.Exe -WorkingDirectory $clientCopy.Root -ArgumentList $clientArgs -PassThru

    # Phase 1: Handshake + Pre-Match Lobby open on both
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $hostLog = $null
    $clientLog = $null
    while ((Get-Date) -lt $deadline) {
        $hostLog = Newest-Log $hostCopy.Logs $started
        $clientLog = Newest-Log $clientCopy.Logs $started
        if ($hostLog -and $clientLog) {
            if ((Test-Pattern $hostLog.FullName '\[coop_lobby\] In-game UICoopLobby opened') -and
                (Test-Pattern $clientLog.FullName '\[coop_lobby\] In-game UICoopLobby opened') -and
                (Test-Pattern $clientLog.FullName 'coop: joined ')) {
                break
            }
        }
        Start-Sleep -Milliseconds 500
    }

    $checks['1_peer_connected'] = ($hostLog -and $clientLog -and
        (Test-Pattern $hostLog.FullName "peer \d+ \('$ClientName'\) joined") -and
        (Test-Pattern $clientLog.FullName 'coop: joined '))
    $checks['2_lobby_opened_both'] = ($hostLog -and $clientLog -and
        (Test-Pattern $hostLog.FullName '\[coop_lobby\] In-game UICoopLobby opened') -and
        (Test-Pattern $clientLog.FullName '\[coop_lobby\] In-game UICoopLobby opened'))

    if ($checks['2_lobby_opened_both']) {
        # Phase 2: Skins, Chat, Ready -> wait for Host to see both Ready -> Host starts New Game
        Set-Content -Path (Join-Path $hostCopy.AppData 'coop_lobby_cmd.txt') -Value "skin cs_3`nchat Let's clear the swamps!`nready 1" -Encoding ASCII
        Set-Content -Path (Join-Path $clientCopy.AppData 'coop_lobby_cmd.txt') -Value "skin cs_2`nchat Ready!`nready 1" -Encoding ASCII

        $readyDeadline = (Get-Date).AddSeconds(15)
        while ((Get-Date) -lt $readyDeadline) {
            if ((Test-Pattern $hostLog.FullName '\[coop_lobby\] HOST Ready=true') -and
                (Test-Pattern $hostLog.FullName 'coop_lc_ready')) {
                break
            }
            Start-Sleep -Milliseconds 300
        }
        Start-Sleep -Milliseconds 500
        Set-Content -Path (Join-Path $hostCopy.AppData 'coop_lobby_cmd.txt') -Value "new_game" -Encoding ASCII

        $playDeadline = (Get-Date).AddSeconds(30)
        while ((Get-Date) -lt $playDeadline) {
            if ((Test-Pattern $hostLog.FullName '\[coop_lobby\] Closing lobby -> entering gameplay') -and
                (Test-Pattern $clientLog.FullName '\[coop_lobby\] Closing lobby -> entering gameplay') -and
                (Test-Pattern $hostLog.FullName 'remote player 1000 spawned') -and
                (Test-Pattern $clientLog.FullName 'remote player 1 spawned')) {
                break
            }
            Start-Sleep -Milliseconds 500
        }
    }

    $checks['3_lobby_entered_gameplay'] = ($hostLog -and $clientLog -and
        (Test-Pattern $hostLog.FullName '\[coop_lobby\] Closing lobby -> entering gameplay') -and
        (Test-Pattern $clientLog.FullName '\[coop_lobby\] Closing lobby -> entering gameplay'))
    $checks['4_remote_dolls_spawned'] = ($hostLog -and $clientLog -and
        (Test-Pattern $hostLog.FullName 'remote player 1000 spawned') -and
        (Test-Pattern $clientLog.FullName 'remote player 1 spawned'))

    # Wait up to 90s for Marsh intro cutscene (if running): pass Lebedev dialog when it opens & verify cutscene stop + first story mission
    $storyDeadline = (Get-Date).AddSeconds(90)
    $talkSkippedHost = $false
    $talkSkippedClient = $false
    while ((Get-Date) -lt $storyDeadline) {
        if ($hostLog -and $clientLog) {
            if ($SkipIntro) {
                if (Test-Pattern $hostLog.FullName '\[coop_story_flags\]') { break }
            } else {
                if (-not $talkSkippedHost -and (Test-Pattern $hostLog.FullName 'Loading script: dialogs_marsh\.script')) {
                    Start-Sleep -Seconds 2
                    Set-Content -Path (Join-Path $hostCopy.AppData 'coop_dialog_cmd.txt') -Value 'stop_talk' -Encoding ASCII
                    $talkSkippedHost = $true
                }
                if (-not $talkSkippedClient -and (Test-Pattern $clientLog.FullName 'Loading script: dialogs_marsh\.script')) {
                    Start-Sleep -Seconds 2
                    Set-Content -Path (Join-Path $clientCopy.AppData 'coop_dialog_cmd.txt') -Value 'stop_talk' -Encoding ASCII
                    $talkSkippedClient = $true
                }
                if ((Test-Pattern $hostLog.FullName '\[coop_cutscenes\] Cutscene stopped') -and
                    (Test-Pattern $hostLog.FullName '\[coop_tasks\] Task given') -and
                    (Test-Pattern $clientLog.FullName '\[coop_cutscenes\] Cutscene stopped') -and
                    (Test-Pattern $clientLog.FullName '\[coop_tasks\]')) {
                    break
                }
            }
        }
        Start-Sleep -Milliseconds 700
    }
    Start-Sleep -Seconds 2

    # Phase 3: Joint actions (movement + 3D marker ping + radial gesture + world sync)
    Set-Content -Path (Join-Path $hostCopy.AppData 'coop_cmd.txt') -Value 'coop_drive 0 2500f' -Encoding ASCII
    Set-Content -Path (Join-Path $clientCopy.AppData 'coop_cmd.txt') -Value 'coop_drive 0 2500f' -Encoding ASCII
    Set-Content -Path (Join-Path $hostCopy.AppData 'coop_marker_cmd.txt') -Value 'ping' -Encoding ASCII
    Set-Content -Path (Join-Path $clientCopy.AppData 'coop_gesture_cmd.txt') -Value 'gesture 4' -Encoding ASCII
    Set-Content -Path (Join-Path $hostCopy.AppData 'coop_world_cmd.txt') -Value "pstor mar_test_flag 1`ndoor mar_base_door_01 open" -Encoding ASCII

    Start-Sleep -Seconds 5

    # -SkipIntro deliberately bypasses the Marsh intro and its first story task,
    # so assert the live story/cutscene hooks and the real story-flag RPC instead.
    # The full intro run still asserts the actual cutscene + task sync.
    if ($SkipIntro) {
        $checks['5_cutscene_and_story_hooks_ok'] = ($hostLog -and $clientLog -and
            (Test-Pattern $hostLog.FullName '\[coop_story_flags\] Hooked xr_logic.pstor_store') -and
            (Test-Pattern $clientLog.FullName '\[coop_story_flags\] Synced pstor ') -and
            (Test-Pattern $hostLog.FullName '\[coop_cutscenes\] Cutscene UI hooks installed successfully') -and
            (Test-Pattern $clientLog.FullName '\[coop_cutscenes\] Cutscene UI hooks installed successfully'))
    } else {
        $checks['5_cutscene_and_story_hooks_ok'] = ($hostLog -and $clientLog -and
            (Test-Pattern $hostLog.FullName '\[coop_tasks\] Task given') -and
            (Test-Pattern $clientLog.FullName '\[coop_tasks\] Received task RPC|\[coop_tasks\] Synced task map spot') -and
            (Test-Pattern $hostLog.FullName '\[coop_cutscenes\] Cutscene started') -and
            (Test-Pattern $hostLog.FullName '\[coop_cutscenes\] Cutscene stopped'))
    }
    $checks['6_joint_actions_synced'] = ($hostLog -and $clientLog -and
        (Test-Pattern $clientLog.FullName '\[coop_markers\] Synced marker from') -and
        (Test-Pattern $hostLog.FullName '\[coop_gestures\] Synced gesture from') -and
        (Test-Pattern $clientLog.FullName '\[coop_story_flags\] Synced pstor actor\.mar_test_flag = 1') -and
        (Test-Pattern $clientLog.FullName '\[coop_world\] Synced world interaction: door/mar_base_door_01 -> open') -and
        (Test-Pattern $hostLog.FullName "exec from coop_cmd\.txt: 'coop_drive") -and
        (Test-Pattern $clientLog.FullName "exec from coop_cmd\.txt: 'coop_drive"))
    $checks['7_no_fatal_errors'] = ($hostLog -and $clientLog -and
        (-not (Test-Pattern $hostLog.FullName 'FATAL ERROR|LUA error')) -and
        (-not (Test-Pattern $clientLog.FullName 'FATAL ERROR|LUA error')))

    if ($ShowLogs -and $hostLog -and $clientLog) {
        Write-Host "`n--- Host Key Trace ---"
        Select-String -Path $hostLog.FullName -Pattern 'coop:|\[coop_' | Select-Object -Last 35 | ForEach-Object { Write-Host $_.Line }
        Write-Host "`n--- Client Key Trace ---"
        Select-String -Path $clientLog.FullName -Pattern 'coop:|\[coop_' | Select-Object -Last 35 | ForEach-Object { Write-Host $_.Line }
    }
}
finally {
    if (-not $Keep) {
        foreach ($p in @($hostProcess, $clientProcess)) {
            if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
        }
    }
    if (Test-Path $saveBackupDir) {
        New-Item -ItemType Directory -Force -Path $hostCopy.Saves | Out-Null
        Get-ChildItem $saveBackupDir -File | ForEach-Object { Copy-Item $_.FullName $hostCopy.Saves -Force }
        Remove-Item $saveBackupDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host "`n==> Full Campaign Flow Results (SkipIntro=$SkipIntro):"
$failed = $false
foreach ($k in $checks.Keys) {
    $status = if ($checks[$k]) { 'ok' } else { 'FAIL'; $failed = $true }
    Write-Host ("  {0,-40} {1}" -f $k, $status)
}
if ($failed) {
    Write-Error "CAMPAIGN FLOW VERIFICATION FAILED"
    exit 1
}
Write-Host "`nALL FULL CAMPAIGN CHECKS PASSED"
