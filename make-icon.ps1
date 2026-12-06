# Generates OgreFalls/icon.ico (16-256 px, for the .exe) and OgreFalls/icon.png (256 px, for the
# game window and store pages) from a 16x16 pixel-art design. Re-run after editing the grid:
#   powershell -ExecutionPolicy Bypass -File make-icon.ps1
# Palette keys must differ by more than case: PowerShell hashtables ignore case.
Add-Type -AssemblyName System.Drawing

$grid = @(
    ".BBBBBBBBBBBBBB.",
    "BddddddddddddddB",
    "BddddggggggddddB",
    "BdddggggggggdddB",
    "BddhggggggggdddB",
    "BddegrrggrrgedB.",
    "BdddggggggggdddB",
    "BdddgggkkgggdddB",
    "BdddghggggghdddB",
    "BdddgwkkkkwgdddB",
    "BdddgwggggwgdddB",
    "BddddggggggddddB",
    "BdddddggggdddddB",
    "BddccccccccccddB",
    "BddccccccccccddB",
    ".BBBBBBBBBBBBBB."
)
$grid[5] = "BddegrrggrregddB"  # ears at both sides of the head

$palette = @{
    'B' = [System.Drawing.Color]::FromArgb(255, 150, 95, 40)    # bronze frame
    'g' = [System.Drawing.Color]::FromArgb(255, 112, 152, 70)   # ogre skin
    'h' = [System.Drawing.Color]::FromArgb(255, 84, 118, 52)    # skin shadow
    'e' = [System.Drawing.Color]::FromArgb(255, 96, 134, 60)    # ears
    'r' = [System.Drawing.Color]::FromArgb(255, 235, 55, 30)    # eyes
    'k' = [System.Drawing.Color]::FromArgb(255, 40, 28, 24)     # nose and mouth
    'w' = [System.Drawing.Color]::FromArgb(255, 245, 240, 220)  # tusks
    'c' = [System.Drawing.Color]::FromArgb(255, 112, 72, 40)    # hide tunic
}

# Background: night sky fading into a waterfall-blue at the bottom.
function Get-BackgroundColor([int]$x, [int]$y) {
    $t = $y / 15.0
    $stripe = if (($x -eq 2 -or $x -eq 13) -and $y -gt 3) { 30 } else { 0 }
    [System.Drawing.Color]::FromArgb(255, [int](24 + 30 * $t + $stripe), [int](36 + 70 * $t + $stripe), [int](70 + 110 * $t + $stripe))
}

function New-IconPng([int]$size) {
    $scale = $size / 16
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    for ($y = 0; $y -lt 16; $y++) {
        for ($x = 0; $x -lt 16; $x++) {
            $ch = [string]$grid[$y][$x]
            if ($ch -eq '.') { continue }
            $c = if ($ch -eq 'd') { Get-BackgroundColor $x $y } else { $palette[$ch] }
            $brush = New-Object System.Drawing.SolidBrush $c
            $g.FillRectangle($brush, [int]($x * $scale), [int]($y * $scale), [int]$scale, [int]$scale)
            $brush.Dispose()
        }
    }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

$outDir = Join-Path $PSScriptRoot 'OgreFalls'
$sizes = 16, 32, 48, 64, 128, 256
$pngs = @{}
foreach ($s in $sizes) { $pngs[$s] = New-IconPng $s }

[System.IO.File]::WriteAllBytes((Join-Path $outDir 'icon.png'), $pngs[256])

# .ico container holding PNG images (supported by Windows Vista and later).
$ms = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $ms
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($s in $sizes) {
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$pngs[$s].Length); $w.Write([UInt32]$offset)
    $offset += $pngs[$s].Length
}
foreach ($s in $sizes) { $w.Write([byte[]]$pngs[$s]) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $outDir 'icon.ico'), $ms.ToArray())
"Wrote icon.ico and icon.png to $outDir"
