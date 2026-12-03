# Live 2-player Stage 4 Verification:
# Verifies Pstor / Story flag replication, Door/World object sync, Surge sync,
# and Party Wipe reload signaling on real running OpenXRay Host + Client.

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
Remove-Item (Join-Path $hostCopy.AppData 'coop_world_cmd.txt') -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $clientCopy.AppData 'coop_world_cmd.txt') -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $hostCopy.AppData 'coop_lobby_mode') -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $clientCopy.AppData 'coop_lobby_mode') -Force -ErrorAction SilentlyContinue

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
    $checks['story flags & world hooks loaded'] = (Test-Pattern $clientLog.FullName '\[coop_story_flags\] Hooked') -and (Test-Pattern $hostLog.FullName '\[coop_story_flags\] Hooked')

    # Send story pstor flag, door state, surge sync, and party wipe signal from Host -> Client
    Set-Content -Path (Join-Path $hostCopy.AppData 'coop_world_cmd.txt') -Value "pstor esc_story_flag 42`ndoor mar_base_door_01 open`nsurge start`nwipe_test" -Encoding ASCII

    $syncDeadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $syncDeadline) {
        if ((Test-Pattern $clientLog.FullName '\[coop_story_flags\] Synced pstor actor\.esc_story_flag = 42') -and
            (Test-Pattern $clientLog.FullName '\[coop_world\] Synced world interaction: door/mar_base_door_01 -> open') -and
            (Test-Pattern $clientLog.FullName '\[coop_world\] Synced Surge event from host: state=start') -and
            (Test-Pattern $clientLog.FullName '\[coop_world\] Received Party Wipe sync from host')) {
            break
        }
        Start-Sleep -Milliseconds 300
    }

    $checks['pstor story flag replicated'] = Test-Pattern $clientLog.FullName '\[coop_story_flags\] Synced pstor actor\.esc_story_flag = 42'
    $checks['door state replicated'] = Test-Pattern $clientLog.FullName '\[coop_world\] Synced world interaction: door/mar_base_door_01 -> open'
    $checks['surge event replicated'] = Test-Pattern $clientLog.FullName '\[coop_world\] Synced Surge event from host: state=start'
    $checks['party wipe sync replicated'] = Test-Pattern $clientLog.FullName '\[coop_world\] Received Party Wipe sync from host'
    $checks['no fatal lua errors in stage 4'] = (-not (Test-Pattern $hostLog.FullName 'FATAL ERROR|LUA error')) -and (-not (Test-Pattern $clientLog.FullName 'FATAL ERROR|LUA error'))

    if ($ShowLogs -and $clientLog) {
        Write-Host "`n--- Client Stage 4 Trace ---"
        Select-String -Path $clientLog.FullName -Pattern '\[coop_' | Select-Object -Last 25 | ForEach-Object { Write-Host $_.Line }
    }
}
finally {
    foreach ($p in @($hostProcess, $clientProcess)) {
        if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
    }
}

Write-Host "`n==> Stage 4 Verification Results:"
$failed = $false
foreach ($k in $checks.Keys) {
    $status = if ($checks[$k]) { 'ok' } else { 'FAIL'; $failed = $true }
    Write-Host ("  {0,-42} {1}" -f $k, $status)
}
if ($failed) {
    Write-Error "STAGE 4 CHECK FAILED"
    exit 1
}
Write-Host "`nALL STAGE 4 CHECKS PASSED"
