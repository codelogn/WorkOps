# Requires: assets/winwork-logo.png at the repo root
# Output: apps/desktop/WinWork.UI/winwork-logo.ico with multiple sizes for all Windows scenarios
$RepoRoot = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName System.Drawing

$sizes = @(16, 20, 24, 32, 40, 48, 64, 256)
$iconStreams = @()

# No ring here, deliberately: this .ico only ever feeds the taskbar, Alt+Tab, title bar, tray, and
# Explorer icon views — none of which composite the icon onto a colour we don't control, unlike
# Microsoft Store App Installer (see generate-store-assets.ps1, which DOES need a ring for exactly
# that reason). Adding one here previously made small taskbar sizes look worse, not better: integer
# rounding at 16-32px made the ring asymmetric (solid on two sides, a faint fringe on the other
# two), for a collision this file's actual surfaces never had in the first place.
$LogoImage = [System.Drawing.Image]::FromFile((Join-Path $RepoRoot 'assets\winwork-logo.png'))

foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap -ArgumentList $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($LogoImage, 0, 0, $size, $size)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $iconStreams += ,@($ms.ToArray(), $size)
    $bmp.Dispose()
}

# Write ICO header
$fs = [System.IO.File]::Open((Join-Path $RepoRoot 'apps/desktop/WinWork.UI/winwork-logo.ico'), [System.IO.FileMode]::Create)
$fs.WriteByte(0); $fs.WriteByte(0) # Reserved
$fs.WriteByte(1); $fs.WriteByte(0) # ICO type
$fs.WriteByte($sizes.Count); $fs.WriteByte(0) # Number of images

$offset = 6 + 16 * $sizes.Count
foreach ($entry in $iconStreams) {
    $img = $entry[0]; $size = $entry[1]
    $w = if ($size -eq 256) { 0 } else { $size }
    $fs.WriteByte([byte]$w) # Width
    $fs.WriteByte([byte]$w) # Height
    $fs.WriteByte(0) # Colors
    $fs.WriteByte(0) # Reserved
    $fs.WriteByte(1); $fs.WriteByte(0) # Color planes
    $fs.WriteByte(32); $fs.WriteByte(0) # Bits per pixel
    $fs.Write([BitConverter]::GetBytes($img.Length), 0, 4)
    $fs.Write([BitConverter]::GetBytes($offset), 0, 4)
    $offset += $img.Length
}
foreach ($entry in $iconStreams) {
    $img = $entry[0]
    $fs.Write($img, 0, $img.Length)
}
$fs.Close()
$LogoImage.Dispose()
Write-Host "Multi-size ICO generated: apps/desktop/WinWork.UI/winwork-logo.ico"