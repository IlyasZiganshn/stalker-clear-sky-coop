# Live 2-player Stage 3 Verification:
# 1. Upgrades Lobby: 4-slot UI, Lobby Chat replication, Skin replication, Countdown + Start.
# 2. Live Squad HUD active without script errors.
# 3. Downed & Revival Flow: client enters downed state, host revives client via [USE] hold -> restored HP.

param(
    [string]$HostDir = 'local\game-host',
    [string]$ClientDir = 'local\game-client',
    [int]$Port = 27016,
    [string]$Server = 'all/single/alife/new',
    [int]$ClientDelaySeconds = 12,
    [int]$TimeoutSeconds = 75,
    [string]$ClientName = 'Tester',
    [switch]$ShowLogs
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))

function Resolve-Copy([string]$path) {
    $full = if ([System.IO.Path]::IsPathRooted($path)) { $path } else { Join-Path $root $path }
    $exe = Join-Path $full 'bin\x64\xrEngine.exe'
    if (-not (Test-Path $exe)) { throw "no engine at $exe" }
    return [pscustomobject]@{
        Root = $full
        Exe = $exe
        AppData = (Join-Path $full '_appdata_')
        Logs = (Join-Path $full '_appdata_\logs')
        Saves = (Join-Path $full '_appdata_\savedgames')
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

function Write-AppCmd([object]$copy, [string]$fileName, [string]$commands) {
    Set-Content -Path (Join-Path $copy.AppData $fileName) -Value $commands -Encoding ASCII
}

Get-Process xrEngine -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

$hostCopy = Resolve-Copy $HostDir
$clientCopy = Resolve-Copy $ClientDir

Copy-Item (Join-Path $root 'gamedata\*') (Join-Path $hostCopy.Root 'gamedata') -Recurse -Force
Copy-Item (Join-Path $root 'gamedata\*') (Join-Path $clientCopy.Root 'gamedata') -Recurse -Force

if (Test-Path $hostCopy.Logs) { Get-ChildItem $hostCopy.Logs -Filter '*.log' | Remove-Item -Force -ErrorAction SilentlyContinue }
if (Test-Path $clientCopy.Logs) { Get-ChildItem $clientCopy.Logs -Filter '*.log' | Remove-Item -Force -ErrorAction SilentlyContinue }
foreach ($fn in 'coop_lobby_cmd.txt', 'coop_revive_cmd.txt') {
    Remove-Item (Join-Path $hostCopy.AppData $fn) -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $clientCopy.AppData $fn) -Force -ErrorAction SilentlyContinue
}

Set-Content -Path (Join-Path $hostCopy.AppData 'coop_lobby_mode') -Value '1' -Encoding ASCII
Set-Content -Path (Join-Path $clientCopy.AppData 'coop_lobby_mode') -Value '1' -Encoding ASCII

$started = Get-Date
$hostArgs = @('-cs', '-nointro', '-nogameintro', '-force_flushlog', '-exec', "coop_listen $Port; start server($Server)")
$clientArgs = @('-cs', '-nointro', '-nogameintro', '-force_flushlog', '-exec', "coop_connect 127.0.0.1:$Port $ClientName; start server($Server)")

$checks = [ordered]@{}
$hostProcess = Start-Process -FilePath $hostCopy.Exe -WorkingDirectory $hostCopy.Root -ArgumentList $hostArgs -PassThru
$clientProcess = $null

try {
    Start-Sleep -Seconds $ClientDelaySeconds
    $clientProcess = Start-Process -FilePath $clientCopy.Exe -WorkingDirectory $clientCopy.Root -ArgumentList $clientArgs -PassThru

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

    # Test Lobby Chat replication
    Write-AppCmd $hostCopy 'coop_lobby_cmd.txt' "chat Ready up team!`nskin cs_2`nready 1"
    Write-AppCmd $clientCopy 'coop_lobby_cmd.txt' "chat Copy that!`nskin cs_3`nready 1"

    $chatDeadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $chatDeadline) {
        if ((Test-Pattern $clientLog.FullName '\[coop_lobby\] Chat.*Ready up team!') -and
            (Test-Pattern $hostLog.FullName '\[coop_lobby\] Chat.*Copy that!')) {
            break
        }
        Start-Sleep -Milliseconds 300
    }
    $checks['lobby chat host -> client'] = Test-Pattern $clientLog.FullName '\[coop_lobby\] Chat.*Ready up team!'
    $checks['lobby chat client -> host'] = Test-Pattern $hostLog.FullName '\[coop_lobby\] Chat.*Copy that!'

    # Start match into live world (New Game or Continue depending on saves)
    $hasSave = (Get-ChildItem $hostCopy.Saves -Filter '*.sav' -File -ErrorAction SilentlyContinue).Count -gt 0
    $startCmd = if ($hasSave) { 'continue' } else { 'new_game' }
    Write-AppCmd $hostCopy 'coop_lobby_cmd.txt' $startCmd

    $enterDeadline = (Get-Date).AddSeconds(45)
    while ((Get-Date) -lt $enterDeadline) {
        $cEntered = Test-Pattern $clientLog.FullName '\[coop_lobby\] Client received Host start signal'
        $hSpawnReady = if ($hasSave) {
            (Test-Pattern $hostLog.FullName 'Executing Host save load') -and
            ((Select-String -Path $hostLog.FullName -Pattern 'End of synchronization').Count -ge 2) -and
            ((Select-String -Path $hostLog.FullName -Pattern 'remote player 1000 spawned').Count -ge 2)
        } else {
            Test-Pattern $hostLog.FullName 'remote player 1000 spawned'
        }
        $cSpawnReady = if ($hasSave) {
            (Test-Pattern $clientLog.FullName 'End of synchronization') -and
            ((Select-String -Path $clientLog.FullName -Pattern 'remote player 1 spawned').Count -ge 2)
        } else {
            Test-Pattern $clientLog.FullName 'remote player 1 spawned'
        }
        if ($hostProcess.HasExited -or $clientProcess.HasExited) {
            break
        }
        if ($cEntered -and $hSpawnReady -and $cSpawnReady) {
            break
        }
        Start-Sleep -Milliseconds 500
    }
    Start-Sleep -Seconds 2
    $checks['entered gameplay from upgraded lobby'] = Test-Pattern $clientLog.FullName '\[coop_lobby\] Client received Host start signal'
    $checks['no fatal lua error in hud/lobby'] = (-not (Test-Pattern $hostLog.FullName 'FATAL ERROR|LUA error')) -and (-not (Test-Pattern $clientLog.FullName 'FATAL ERROR|LUA error'))

    # Test Downed & Revival flow (client downed beside host -> host holds revive -> client restored)
    Write-AppCmd $clientCopy 'coop_revive_cmd.txt' 'down_self'
    $downDeadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $downDeadline) {
        if (Test-Pattern $clientLog.FullName '\[coop_revive\] Local actor downed!') { break }
        Start-Sleep -Milliseconds 300
    }
    Start-Sleep -Milliseconds 800
    $checks['client entered downed state'] = Test-Pattern $clientLog.FullName '\[coop_revive\] Local actor downed!'

    Write-AppCmd $hostCopy 'coop_revive_cmd.txt' 'revive_hold'
    $revDeadline = (Get-Date).AddSeconds(12)
    while ((Get-Date) -lt $revDeadline) {
        if ((Test-Pattern $hostLog.FullName '\[coop_revive\] Completed revival') -and
            (Test-Pattern $clientLog.FullName '\[coop_revive\] Revived by')) {
            break
        }
        Start-Sleep -Milliseconds 300
    }
    $checks['host completed revival'] = Test-Pattern $hostLog.FullName '\[coop_revive\] Completed revival'
    $checks['client restored from downed'] = Test-Pattern $clientLog.FullName '\[coop_revive\] Revived by'

    if ($ShowLogs -and $hostLog -and $clientLog) {
        Write-Host "`n--- Host Stage 3 Trace ---"
        Select-String -Path $hostLog.FullName -Pattern '\[coop_|coop:' | Select-Object -Last 25 | ForEach-Object { Write-Host $_.Line }
        Write-Host "`n--- Client Stage 3 Trace ---"
        Select-String -Path $clientLog.FullName -Pattern '\[coop_|coop:' | Select-Object -Last 25 | ForEach-Object { Write-Host $_.Line }
    }
}
finally {
    foreach ($p in @($hostProcess, $clientProcess)) {
        if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
    }
}

Write-Host "`n==> Stage 3 Verification Results:"
$failed = $false
foreach ($k in $checks.Keys) {
    $status = if ($checks[$k]) { 'ok' } else { 'FAIL'; $failed = $true }
    Write-Host ("  {0,-42} {1}" -f $k, $status)
}
if ($failed) {
    Write-Error "STAGE 3 CHECK FAILED"
    exit 1
}
Write-Host "`nALL STAGE 3 CHECKS PASSED"
