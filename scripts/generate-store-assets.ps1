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

# Loaded once rather than per-asset: Image.FromFile keeps a lock on the file for the lifetime of
# the object, and the old per-call version never disposed them.
$LogoImage = [System.Drawing.Image]::FromFile($SourceLogo)

# WHY THE RING: the logo is a blue circle (#007ACC) on transparency, and the default Windows
# accent colour is #0078D4 — the same blue to the eye. Microsoft Store App Installer composites
# these tile assets onto a plate coloured with the system accent, ignoring the manifest's
# BackgroundColor entirely, so on a default-accent machine the circle merged into the plate and
# the icon read as a flat blue square. The ring guarantees a non-blue edge between the mark and
# whatever sits behind it.
#
# The ring width is a single absolute-pixel value, not two independently-rounded percentages: an
# earlier version computed the ring size and the logo size as separate `[int](Size * fraction)`
# truncations, and because those two roundings don't move together, small sizes ended up with an
# asymmetric ring — solid on two sides, a bare antialiased fringe on the other two (confirmed by
# decoding actual pixels, not just inspection). Deriving the logo's inset from the SAME ring-width
# value makes the band identical on all four sides by construction, at every size.
function Add-Logo {
    param($Graphics, [int]$X, [int]$Y, [int]$Size)

    $ringWidth = [Math]::Max(2, [int]([Math]::Round($Size * 0.05)))
    $Graphics.FillEllipse([System.Drawing.Brushes]::White, $X, $Y, $Size, $Size)

    $logoSize = $Size - (2 * $ringWidth)
    $Graphics.DrawImage($LogoImage, ($X + $ringWidth), ($Y + $ringWidth), $logoSize, $logoSize)
}

function New-SquareAsset {
    # -NoRing: for assets that render directly on the taskbar/Alt+Tab/jump-list with no plate
    # compositing at all (Square44x44Logo's targetsize-*/_altform-unplated siblings) — those
    # surfaces never had the accent-collision problem, so they stay plain transparent art, same as
    # generate-multisize-ico.ps1's .ico output.
    param([string]$Name, [int]$Size, [switch]$NoRing)

    $bmp = New-Object System.Drawing.Bitmap -ArgumentList $Size, $Size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    if ($NoRing) {
        # Deliberately no SmoothingMode here: generate-multisize-ico.ps1's .ico output only ever
        # sets InterpolationMode, and this branch is meant to be pixel-identical to that (same
        # source image, same plain DrawImage(0,0,Size,Size) call). SmoothingMode governs vector/fill
        # antialiasing (used below for FillEllipse's ring), but empirically also nudges DrawImage's
        # edge antialiasing by a pixel at small sizes — setting it here was what made these
        # supposedly-matching outputs actually diverge by 1px at 16-24px, caught by a pixel scan.
        $g.DrawImage($LogoImage, 0, 0, $Size, $Size)
    } else {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        Add-Logo -Graphics $g -X 0 -Y 0 -Size $Size
    }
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
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear($BackgroundColor)

    # Center the (square) source logo at LogoFraction of the shorter canvas dimension, preserving
    # its aspect ratio — a naive stretch-to-fill would distort a square logo on a wide canvas.
    $logoSize = [int]([Math]::Min($Width, $Height) * $LogoFraction)
    $x = [int](($Width - $logoSize) / 2)
    $y = [int](($Height - $logoSize) / 2)
    Add-Logo -Graphics $g -X $x -Y $y -Size $logoSize
    $g.Dispose()

    $path = Join-Path $OutDir "$Name.png"
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Generated $path ($Width x $Height)"
}

# Base (scale-100 / default) assets, unqualified filenames. Package.appxmanifest's
# <Properties><Logo> element specifically requires a non-resource-qualified file, so these bare
# names must exist regardless of the scale-qualified siblings generated below.
#
# Which assets are transparent vs. plated, and why:
#   * The square icon assets stay TRANSPARENT and rely on the white ring (see Add-Logo) to stay
#     legible on whatever plate the host surface draws. Baking an opaque background into them
#     instead produces a visible square-inside-a-square wherever the host plates the icon itself,
#     which App Installer always does.
#   * Wide310x150Logo and SplashScreen are banner-shaped, not icon-shaped: the source logo is
#     square, so they need a filled canvas to sit on regardless. They keep the $BackgroundColor
#     plate.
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

# Plating must match the base asset of the same name (see the block above), otherwise Windows
# would pick a plated or unplated variant depending purely on the display's DPI.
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
#
# The "_altform-unplated" sibling of each targetsize is what stops Windows from drawing the tile
# BackgroundColor plate behind the taskbar/Alt+Tab/Task Manager icon. Without it, a colored
# BackgroundColor reappears as a solid square behind the logo on machines other than the dev's.
foreach ($size in 16, 24, 32, 48, 256) {
    New-SquareAsset -Name "Square44x44Logo.targetsize-$size" -Size $size -NoRing
    New-SquareAsset -Name "Square44x44Logo.targetsize-${size}_altform-unplated" -Size $size -NoRing
}

$LogoImage.Dispose()
Write-Host "Store assets generated in $OutDir"
