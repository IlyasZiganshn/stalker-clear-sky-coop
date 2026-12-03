# Generates a plain multi-resolution Windows icon for the launcher.
# Flat dark tile, muted blue frame, clear "CS" mark. No gradients or textures.

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$assetDir = Join-Path $repo 'launcher\assets'
if (-not (Test-Path $assetDir)) { New-Item -ItemType Directory -Path $assetDir -Force | Out-Null }
$icoPath = Join-Path $assetDir 'app.ico'
$pngPreview = Join-Path $assetDir 'app_icon_256.png'
$contactSheet = Join-Path $assetDir 'app_icon_contact.png'

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)

$bg = [System.Drawing.Color]::FromArgb(14, 20, 24)
$panel = [System.Drawing.Color]::FromArgb(24, 35, 42)
$line = [System.Drawing.Color]::FromArgb(74, 100, 115)
$signal = [System.Drawing.Color]::FromArgb(127, 179, 204)
$ink = [System.Drawing.Color]::FromArgb(233, 240, 242)
$muted = [System.Drawing.Color]::FromArgb(139, 160, 170)

function New-RoundedPath([int]$x, [int]$y, [int]$w, [int]$h, [int]$radius) {
    $r = [Math]::Max(1, [Math]::Min($radius, [Math]::Min([int]($w / 4), [int]($h / 4))))
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc($x, $y, $r * 2, $r * 2, 180, 90)
    $path.AddArc($x + $w - $r * 2, $y, $r * 2, $r * 2, 270, 90)
    $path.AddArc($x + $w - $r * 2, $y + $h - $r * 2, $r * 2, $r * 2, 0, 90)
    $path.AddArc($x, $y + $h - $r * 2, $r * 2, $r * 2, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconBitmap([int]$w) {
    $bmp = [System.Drawing.Bitmap]::new($w, $w, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit

    $g.Clear($bg)

    $margin = [Math]::Max(1, [int][Math]::Round($w * 0.08))
    $tileW = $w - $margin * 2
    $tile = New-RoundedPath $margin $margin $tileW $tileW ([int][Math]::Round($w * 0.10))
    $g.FillPath([System.Drawing.SolidBrush]::new($panel), $tile)
    $g.DrawPath([System.Drawing.Pen]::new($line, [single][Math]::Max(1, $w / 64.0)), $tile)

    $fontSize = [single][Math]::Max(8.5, $w * 0.46)
    $font = [System.Drawing.Font]::new('Segoe UI Semibold', $fontSize, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $sf = [System.Drawing.StringFormat]::new()
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $textRect = [System.Drawing.RectangleF]::new([single]$margin, [single]($margin - $w * 0.02), [single]$tileW, [single]$tileW)
    $g.DrawString('CS', $font, [System.Drawing.SolidBrush]::new($ink), $textRect, $sf)

    $barH = [Math]::Max(1, [int][Math]::Round($w * 0.045))
    $barW = [int][Math]::Round($tileW * 0.42)
    $barX = [int]($margin + ($tileW - $barW) / 2)
    $barY = [int]($margin + $tileW - [Math]::Max(3, [int][Math]::Round($w * 0.13)))
    $g.FillRectangle([System.Drawing.SolidBrush]::new($signal), [System.Drawing.Rectangle]::new($barX, $barY, $barW, $barH))

    $sf.Dispose()
    $font.Dispose()
    $tile.Dispose()
    $g.Dispose()
    return $bmp
}

function Get-BmpPayload([System.Drawing.Bitmap]$bmp) {
    $w = $bmp.Width; $h = $bmp.Height
    $ms = [System.IO.MemoryStream]::new()
    $bw = [System.IO.BinaryWriter]::new($ms)
    $bw.Write([int]40); $bw.Write([int]$w); $bw.Write([int]($h * 2))
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0); $bw.Write([int]0)
    $data = $bmp.LockBits([System.Drawing.Rectangle]::new(0, 0, $w, $h),
        [System.Drawing.Imaging.ImageLockMode]::ReadOnly,
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $row = [byte[]]::new($w * 4)
    for ($y = $h - 1; $y -ge 0; $y--) {
        $src = [IntPtr]::Add($data.Scan0, [int]($y * $data.Stride))
        [Runtime.InteropServices.Marshal]::Copy($src, $row, 0, ($w * 4))
        $bw.Write($row)
    }
    $bmp.UnlockBits($data)
    $maskRow = [int]([Math]::Ceiling($w / 32.0) * 4)
    $zero = [byte[]]::new($maskRow)
    for ($y = 0; $y -lt $h; $y++) { $bw.Write($zero) }
    $bw.Flush()
    return $ms.ToArray()
}

$entries = [System.Collections.Generic.List[object]]::new()
foreach ($size in $sizes) {
    $bmp = New-IconBitmap $size
    if ($size -eq 256) { $bmp.Save($pngPreview, [System.Drawing.Imaging.ImageFormat]::Png) }
    $entries.Add(@{ Size = $size; Data = [byte[]](Get-BmpPayload $bmp) })
    $bmp.Dispose()
}

$fs = [System.IO.File]::Create($icoPath)
$bw = [System.IO.BinaryWriter]::new($fs)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$entries.Count)
$offset = 6 + 16 * $entries.Count
foreach ($e in $entries) {
    $dim = [byte]0
    if ($e.Size -ne 256) { $dim = [byte]$e.Size }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim)
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([int]$e.Data.Length); $bw.Write([int]$offset)
    $offset += $e.Data.Length
}
foreach ($e in $entries) { $bw.Write([byte[]]$e.Data) }
$bw.Flush()
$fs.Dispose()

# Contact sheet for visual inspection at real pixel sizes.
$sheetW = 1600
$sheetH = 350
$sheet = [System.Drawing.Bitmap]::new($sheetW, $sheetH)
$g = [System.Drawing.Graphics]::FromImage($sheet)
$g.Clear($bg)
$captionFont = [System.Drawing.Font]::new('Consolas', 22, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
$captionBrush = [System.Drawing.SolidBrush]::new($muted)
$x = 22
foreach ($size in $sizes) {
    $bmp = New-IconBitmap $size
    $y = 12 + (256 - $size)
    $g.DrawImage($bmp, [System.Drawing.Rectangle]::new($x, $y, $size, $size))
    $bmp.Dispose()
    $label = "${size}px"
    $g.DrawString($label, $captionFont, $captionBrush, [single]$x, [single]278)
    $x += 165
}
$g.DrawString('Clear Sky co-op launcher icon - plain flat mark', $captionFont, $captionBrush, [single]22, [single]320)
$captionBrush.Dispose()
$captionFont.Dispose()
$g.Dispose()
$sheet.Save($contactSheet, [System.Drawing.Imaging.ImageFormat]::Png)

Write-Host "Icon written: $icoPath ($((Get-Item $icoPath).Length) bytes, $($sizes.Count) sizes: $($sizes -join ', '))"
Write-Host "Preview: $pngPreview"
Write-Host "Contact sheet: $contactSheet"
