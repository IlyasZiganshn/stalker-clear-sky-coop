$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

# Reflection harnesses skip Program.Main, so enable DPI awareness here as well.
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class LauncherDpiHelper
{
    [DllImport("user32.dll")]
    public static extern bool SetProcessDPIAware();
}

public static class LauncherWindowCapture
{
    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")]
    public static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
}
'@
[void][LauncherDpiHelper]::SetProcessDPIAware()

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$exePath = Join-Path $repoRoot "ClearSkyCoopLauncher.exe"
$outDir = Join-Path $repoRoot "local\screenshots"
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
$assembly = [System.Reflection.Assembly]::LoadFrom($exePath)
$mainFormType = $assembly.GetType("ClearSkyCoop.Launcher.MainForm")

$scale = 1.0
if (-not [string]::IsNullOrEmpty($env:CLEARSKY_UI_SCALE)) {
    [void][double]::TryParse($env:CLEARSKY_UI_SCALE,
        [System.Globalization.NumberStyles]::Float,
        [System.Globalization.CultureInfo]::InvariantCulture,
        [ref]$scale)
}
$canvasWidth = [int][math]::Round(980 * $scale)
$canvasHeight = [int][math]::Round(620 * $scale)
$suffix = if ([math]::Abs($scale - 1.0) -gt 0.001) { "_" + [int][math]::Round($scale * 100) } else { "" }

$form = [Activator]::CreateInstance($mainFormType)

# Force handle creation and layout
$null = $form.Handle
$form.Width = $canvasWidth
$form.Height = $canvasHeight
# Keep the whole form on-screen: DrawToBitmap clips a centered oversized window.
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::Manual
$form.Location = [System.Drawing.Point]::new(0, 0)
$form.Show()
[System.Windows.Forms.Application]::DoEvents()

$pagesField = $mainFormType.GetField("_pages", [System.Reflection.BindingFlags]"NonPublic,Instance")
$navButtonsField = $mainFormType.GetField("_navButtons", [System.Reflection.BindingFlags]"NonPublic,Instance")
$switchPageMethod = $mainFormType.GetMethod("SwitchPage", [System.Reflection.BindingFlags]"NonPublic,Instance")
$pages = $pagesField.GetValue($form)
$navButtons = $navButtonsField.GetValue($form)

$pageNames = @("lobby", "host", "settings", "diag")

# Helper to check bounding box overlaps between visible child controls
function Check-Overlaps($container, $pageName) {
    $children = @()
    foreach ($ctrl in $container.Controls) {
        if ($ctrl.Visible -and $ctrl.Width -gt 0 -and $ctrl.Height -gt 0) {
            $children += $ctrl
            # If it's a ModernCard or panel, check its children too
            if ($ctrl.Controls.Count -gt 0) {
                Check-Overlaps $ctrl "$pageName -> $($ctrl.GetType().Name)"
            }
        }
    }
    for ($i = 0; $i -lt $children.Count; $i++) {
        for ($j = $i + 1; $j -lt $children.Count; $j++) {
            $c1 = $children[$i]
            $c2 = $children[$j]
            $r1 = [System.Drawing.Rectangle]::new($c1.Location, $c1.Size)
            $r2 = [System.Drawing.Rectangle]::new($c2.Location, $c2.Size)
            if ($r1.IntersectsWith($r2)) {
                # Ignore transparent labels or parent-child overlays if intended
                Write-Warning "OVERLAP in [$pageName]: $($c1.Text) ($($c1.GetType().Name) at $($c1.Location)) overlaps with $($c2.Text) ($($c2.GetType().Name) at $($c2.Location))"
            }
        }
    }
}

for ($i = 0; $i -lt $pages.Length; $i++) {
    # Activate page properly via SwitchPage
    $switchPageMethod.Invoke($form, @([int]$i))
    $form.PerformLayout()
    [System.Windows.Forms.Application]::DoEvents()

    Check-Overlaps $pages[$i] $pageNames[$i]

    $clientRect = [LauncherWindowCapture+RECT]::new()
    [void][LauncherWindowCapture]::GetClientRect($form.Handle, [ref]$clientRect)
    $captureWidth = $clientRect.Right - $clientRect.Left
    $captureHeight = $clientRect.Bottom - $clientRect.Top
    $bmp = New-Object System.Drawing.Bitmap $captureWidth, $captureHeight
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $g.GetHdc()
    $captured = [LauncherWindowCapture]::PrintWindow($form.Handle, $hdc, 2)
    $g.ReleaseHdc($hdc)
    $g.Dispose()
    if (-not $captured) { Write-Warning "PrintWindow failed for $($pageNames[$i])" }
    $outName = "launcher_page_$($pageNames[$i])$suffix.png"
    $outPath = Join-Path $outDir $outName
    $bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Rendered $outPath successfully"
}

$form.Dispose()
Write-Host "All launcher pages rendered and checked for overlaps."
