# Requires: assets/winwork-logo.png at the repo root
# Output: apps/desktop/WinWork.Package/Images/*.png — the full tile/icon asset set an MSIX
# manifest needs, including scale-qualified (100/125/150/200/400%) siblings for high-DPI displays
# and unplated targetsize- variants for a crisp taskbar/Alt+Tab/jump-list icon.
$RepoRoot = Split-Path $PSScriptRoot -Parent
$SourceLogo = Join-Path $RepoRoot 'assets\winwork-logo.png'
$OutDir = Join-Path $RepoRoot 'apps\desktop\WinWork.Package\Images'

Add-Type -AssemblyName System.Drawing

if (-not (Test-Path $OutDir)) {
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
}

# The app's own default background color (SettingsService.cs "BackgroundColor" default,
# #FF2B2D30) — used to pad the non-square assets so the logo isn't stretched out of proportion.
$BackgroundColor = [System.Drawing.Color]::FromArgb(0x2B, 0x2D, 0x30)

function New-SquareAsset {
    param([string]$Name, [int]$Size)

    $bmp = New-Object System.Drawing.Bitmap -ArgumentList $Size, $Size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage([System.Drawing.Image]::FromFile($SourceLogo), 0, 0, $Size, $Size)
    $g.Dispose()

    $path = Join-Path $OutDir "$Name.png"
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Generated $path ($Size x $Size)"
}

function New-PaddedAsset {
    param([string]$Name, [int]$Width, [int]$Height, [double]$LogoFraction = 0.6)

    $bmp = New-Object System.Drawing.Bitmap -ArgumentList $Width, $Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear($BackgroundColor)

    # Center the (square) source logo at LogoFraction of the shorter canvas dimension, preserving
    # its aspect ratio — a naive stretch-to-fill would distort a square logo on a wide canvas.
    $logoSize = [int]([Math]::Min($Width, $Height) * $LogoFraction)
    $x = [int](($Width - $logoSize) / 2)
    $y = [int](($Height - $logoSize) / 2)
    $g.DrawImage([System.Drawing.Image]::FromFile($SourceLogo), $x, $y, $logoSize, $logoSize)
    $g.Dispose()

    $path = Join-Path $OutDir "$Name.png"
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Generated $path ($Width x $Height)"
}

# Base (scale-100 / default) assets, unqualified filenames. Package.appxmanifest's
# <Properties><Logo> element specifically requires a non-resource-qualified file, so these bare
# names must exist regardless of the scale-qualified siblings generated below.
New-SquareAsset -Name 'Square44x44Logo' -Size 44
New-SquareAsset -Name 'Square150x150Logo' -Size 150
New-SquareAsset -Name 'StoreLogo' -Size 50
New-PaddedAsset -Name 'Wide310x150Logo' -Width 310 -Height 150 -LogoFraction 0.7
New-PaddedAsset -Name 'SplashScreen' -Width 620 -Height 300 -LogoFraction 0.4

# Scale-qualified variants (100/125/150/200/400%), named "<Name>.scale-XXX.png". The manifest
# keeps referencing the bare "<Name>.png" above — Windows' resource loader (MRT) automatically
# matches it against these siblings by qualifier and picks the sharpest one for the display's
# DPI, instead of upscaling the base 100% image. Sizes match Microsoft's documented asset tables
# (also what Visual Studio's own MSIX packaging template generates).
# Keys are strings, not bare ints: OrderedDictionary ([ordered]@{}) also implements a positional
# int-indexer (IOrderedDictionary), and .NET overload resolution prefers that exact-type match
# over the object-key indexer when the key is an Int32 — so "$table[100]" silently reads
# "item at position 100" instead of "item keyed 100", returning nothing for every lookup here.
$squareScales = [ordered]@{ "100" = 44;  "125" = 55;  "150" = 66;  "200" = 88;  "400" = 176 }
$tileScales   = [ordered]@{ "100" = 150; "125" = 188; "150" = 225; "200" = 300; "400" = 600 }
$storeScales  = [ordered]@{ "100" = 50;  "125" = 63;  "150" = 75;  "200" = 100; "400" = 200 }
$wideScales   = [ordered]@{ "100" = @(310,150); "125" = @(388,188); "150" = @(465,225); "200" = @(620,300); "400" = @(1240,600) }
$splashScales = [ordered]@{ "100" = @(620,300); "125" = @(775,375); "150" = @(930,450); "200" = @(1240,600); "400" = @(2480,1200) }

foreach ($scale in $squareScales.Keys) { New-SquareAsset -Name "Square44x44Logo.scale-$scale" -Size $squareScales[$scale] }
foreach ($scale in $tileScales.Keys)   { New-SquareAsset -Name "Square150x150Logo.scale-$scale" -Size $tileScales[$scale] }
foreach ($scale in $storeScales.Keys)  { New-SquareAsset -Name "StoreLogo.scale-$scale" -Size $storeScales[$scale] }
foreach ($scale in $wideScales.Keys)   { $d = $wideScales[$scale]; New-PaddedAsset -Name "Wide310x150Logo.scale-$scale" -Width $d[0] -Height $d[1] -LogoFraction 0.7 }
foreach ($scale in $splashScales.Keys) { $d = $splashScales[$scale]; New-PaddedAsset -Name "SplashScreen.scale-$scale" -Width $d[0] -Height $d[1] -LogoFraction 0.4 }

# Unplated Square44x44Logo variants at fixed pixel sizes ("targetsize-N"). Windows requests these
# directly for the taskbar, Alt+Tab, and jump lists — bypassing scale-factor matching entirely —
# so they need to exist independently of the scale-qualified tile set above. The source logo
# already has a transparent background (no baked-in plate), so a plain resize is correctly
# "unplated" as-is.
foreach ($size in 16, 24, 32, 48, 256) {
    New-SquareAsset -Name "Square44x44Logo.targetsize-$size" -Size $size
}

Write-Host "Store assets generated in $OutDir"
