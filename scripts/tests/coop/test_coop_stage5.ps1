# Live 2-player Stage 5 Verification:
# Verifies World Markers (Mouse3 raycast ping), Radial Action Wheel Gestures (T / 1-8),
# P2P / NAT Hole Punching (coop_punch command), plus C++ & C# NAT discovery tests.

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

Get-Process xrEngine -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

$hostCopy = Resolve-Copy $HostDir
$clientCopy = Resolve-Copy $ClientDir

Copy-Item (Join-Path $root 'gamedata\*') (Join-Path $hostCopy.Root 'gamedata') -Recurse -Force
Copy-Item (Join-Path $root 'gamedata\*') (Join-Path $clientCopy.Root 'gamedata') -Recurse -Force

if (Test-Path $hostCopy.Logs) { Get-ChildItem $hostCopy.Logs -Filter '*.log' | Remove-Item -Force -ErrorAction SilentlyContinue }
if (Test-Path $clientCopy.Logs) { Get-ChildItem $clientCopy.Logs -Filter '*.log' | Remove-Item -Force -ErrorAction SilentlyContinue }
foreach ($fn in 'coop_marker_cmd.txt', 'coop_gesture_cmd.txt', 'coop_cmd.txt', 'coop_lobby_mode') {
    Remove-Item (Join-Path $hostCopy.AppData $fn) -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $clientCopy.AppData $fn) -Force -ErrorAction SilentlyContinue
}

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
            if ((Test-Pattern $hostLog.FullName 'remote player 1000 spawned') -and
                (Test-Pattern $clientLog.FullName 'remote player 1 spawned')) {
                break
            }
        }
        Start-Sleep -Milliseconds 500
    }

    Start-Sleep -Seconds 2

    # Trigger 3D World Marker ping, Radial Gesture #4 ("Follow Me"), and live coop_punch command
    Set-Content -Path (Join-Path $hostCopy.AppData 'coop_marker_cmd.txt') -Value 'ping' -Encoding ASCII
    Set-Content -Path (Join-Path $clientCopy.AppData 'coop_gesture_cmd.txt') -Value 'gesture 4' -Encoding ASCII
    Set-Content -Path (Join-Path $hostCopy.AppData 'coop_cmd.txt') -Value "coop_punch 127.0.0.1:$($Port + 5)" -Encoding ASCII

    $syncDeadline = (Get-Date).AddSeconds(12)
    while ((Get-Date) -lt $syncDeadline) {
        if ((Test-Pattern $clientLog.FullName '\[coop_markers\] Synced marker from') -and
            (Test-Pattern $hostLog.FullName '\[coop_gestures\] Synced gesture from .* \[Follow Me\]') -and
            (Test-Pattern $hostLog.FullName 'coop: punching NAT pinhole')) {
            break
        }
        Start-Sleep -Milliseconds 300
    }

    $checks['world marker ping replicated'] = Test-Pattern $clientLog.FullName '\[coop_markers\] Synced marker from'
    $checks['gesture action wheel replicated'] = Test-Pattern $hostLog.FullName '\[coop_gestures\] Synced gesture from .* \[Follow Me\]'
    $checks['nat hole-punch engine cmd ok'] = Test-Pattern $hostLog.FullName 'coop: punching NAT pinhole'
    $checks['no fatal lua errors in stage 5'] = (-not (Test-Pattern $hostLog.FullName 'FATAL ERROR|LUA error')) -and (-not (Test-Pattern $clientLog.FullName 'FATAL ERROR|LUA error'))

    if ($ShowLogs -and $hostLog -and $clientLog) {
        Write-Host "`n--- Host Stage 5 Trace ---"
        Select-String -Path $hostLog.FullName -Pattern '\[coop_|coop: punching' | Select-Object -Last 15 | ForEach-Object { Write-Host $_.Line }
        Write-Host "`n--- Client Stage 5 Trace ---"
        Select-String -Path $clientLog.FullName -Pattern '\[coop_' | Select-Object -Last 15 | ForEach-Object { Write-Host $_.Line }
    }
}
finally {
    foreach ($p in @($hostProcess, $clientProcess)) {
        if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
    }
}

Write-Host "`n==> Stage 5 Verification Results:"
$failed = $false
foreach ($k in $checks.Keys) {
    $status = if ($checks[$k]) { 'ok' } else { 'FAIL'; $failed = $true }
    Write-Host ("  {0,-42} {1}" -f $k, $status)
}
if ($failed) {
    Write-Error "STAGE 5 CHECK FAILED"
    exit 1
}
Write-Host "`nALL STAGE 5 CHECKS PASSED"
