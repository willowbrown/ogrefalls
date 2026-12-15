# Draws the OgreFalls icon, the Ogre King's head in front of the falls, and writes:
#   OgreFalls/icon.ico   16-256 px, for the .exe and both installers
#   OgreFalls/icon.png   256 px, the raylib game window's icon and the raylib Mac app's
#   OgreFallsUnity/Assets/OgreFalls/Settings/AppIcon.png   1024 px, the Unity build's icon (Windows and Mac)
# The picture is drawn with shapes on a 1024-unit canvas, so every size is sharp. 16 and 32 px get a simpler version
# (no frame or falls, a bigger head). Re-run after changing the drawing:
#   powershell -ExecutionPolicy Bypass -File make-icon.ps1
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
function Col([int]$r, [int]$g, [int]$b, [int]$a = 255) { [System.Drawing.Color]::FromArgb($a, $r, $g, $b) }
function P([float]$x, [float]$y) { New-Object System.Drawing.PointF $x, $y }

# Draws the icon on a 1024-unit canvas, scaled to $size pixels.
function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform($size / 1024.0, $size / 1024.0)
    $ink = Col 28 22 16
    # Small icons get thicker outlines so the shapes still read.
    $line = if ($size -le 32) { 30 } elseif ($size -le 64) { 20 } else { 14 }
    $pen = New-Object System.Drawing.Pen $ink, $line
    $pen.LineJoin = 'Round'

    function Rounded([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $p.AddArc($x, $y, 2*$r, 2*$r, 180, 90); $p.AddArc($x+$w-2*$r, $y, 2*$r, 2*$r, 270, 90)
        $p.AddArc($x+$w-2*$r, $y+$h-2*$r, 2*$r, 2*$r, 0, 90); $p.AddArc($x, $y+$h-2*$r, 2*$r, 2*$r, 90, 90)
        $p.CloseFigure(); $p
    }
    function Curve([System.Drawing.PointF[]]$pts, [float]$tension = 0.5) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $p.AddClosedCurve($pts, $tension); $p
    }
    function Fill($path, $c1, $c2, [float]$y1, [float]$y2) {
        $b = New-Object System.Drawing.Drawing2D.LinearGradientBrush (P 0 $y1), (P 0 $y2), $c1, $c2
        $g.FillPath($b, $path); $b.Dispose()
    }

    # Tiny icons (16 and 32 px) leave out the frame, the falls and the shoulders, and the head fills the square.
    $small = $size -le 32
    if ($small) {
        $bg = Rounded 0 0 1024 1024 200
        Fill $bg (Col 40 62 104) (Col 22 30 60) 0 1024
        $g.TranslateTransform(512, 560); $g.ScaleTransform(1.32, 1.32); $g.TranslateTransform(-512, -560)
    } else {
    # --- The badge: bronze rim, night sky, and the falls ---
    $rim = Rounded 24 24 976 976 190
    Fill $rim (Col 214 158 74) (Col 120 72 30) 24 1000
    $g.DrawPath($pen, $rim)
    $sky = Rounded 70 70 884 884 150
    Fill $sky (Col 18 26 58) (Col 34 78 128) 70 954
    $g.SetClip($sky)
    # The waterfall behind the head: pale streaks falling into spray.
    $fall = New-Object System.Drawing.Drawing2D.LinearGradientBrush (P 0 80), (P 0 960), (Col 120 190 230), (Col 220 245 255)
    $g.FillRectangle($fall, 300, 60, 424, 900); $fall.Dispose()
    $streak = New-Object System.Drawing.Pen (Col 255 255 255 150), 14
    foreach ($x in 330, 390, 470, 560, 640, 700) { $g.DrawLine($streak, $x, 60, $x + 6, 960) }
    $streak.Dispose()
    # Dark cliffs either side of the falls.
    $cliffB = New-Object System.Drawing.Drawing2D.LinearGradientBrush (P 0 60), (P 0 980), (Col 66 74 92), (Col 40 46 60)
    $g.FillPolygon($cliffB, [System.Drawing.PointF[]]@((P 60 60), (P 320 60), (P 300 300), (P 330 600), (P 290 980), (P 60 980)))
    $g.FillPolygon($cliffB, [System.Drawing.PointF[]]@((P 964 60), (P 704 60), (P 726 320), (P 694 620), (P 736 980), (P 964 980)))
    $cliffB.Dispose()
    # Spray where the falls land.
    $spray = New-Object System.Drawing.SolidBrush (Col 235 248 255 200)
    foreach ($c in @(@(340, 900, 160), @(684, 900, 160))) { $g.FillEllipse($spray, $c[0] - $c[2]/2, $c[1] - $c[2]/2, $c[2], $c[2]) }
    $spray.Dispose()
    $g.ResetClip()
    # Shoulders: a hide tunic with a fur collar.
    $g.SetClip($sky)
    $body = Curve ([System.Drawing.PointF[]]@((P 140 1000), (P 180 830), (P 340 770), (P 512 790), (P 684 770), (P 844 830), (P 884 1000))) 0.4
    Fill $body (Col 150 98 52) (Col 96 60 30) 770 1000
    $g.DrawPath($pen, $body)
    $fur = Curve ([System.Drawing.PointF[]]@((P 250 850), (P 380 800), (P 512 830), (P 644 800), (P 774 850), (P 640 900), (P 512 880), (P 384 900))) 0.5
    Fill $fur (Col 200 190 170) (Col 150 136 112) 800 900
    $g.DrawPath($pen, $fur)
    $g.ResetClip()
    $g.DrawPath($pen, $sky)
    }

    $skin1 = Col 138 178 78; $skin2 = Col 78 118 46

    # --- Ears ---
    foreach ($side in -1, 1) {
        $ex = 512 + $side * 300
        $ear = Curve ([System.Drawing.PointF[]]@((P (512 + $side*215) 420), (P ($ex + $side*95) 330), (P ($ex + $side*60) 480), (P (512 + $side*225) 560))) 0.4
        Fill $ear $skin1 $skin2 330 560; $g.DrawPath($pen, $ear)
        $inner = Curve ([System.Drawing.PointF[]]@((P (512 + $side*240) 440), (P ($ex + $side*55) 380), (P ($ex + $side*30) 470), (P (512 + $side*240) 520))) 0.4
        $ib = New-Object System.Drawing.SolidBrush (Col 96 128 52); $g.FillPath($ib, $inner); $ib.Dispose()
    }

    # --- Head: broad at the jaw, like an upturned pear ---
    $head = Curve ([System.Drawing.PointF[]]@(
        (P 512 250), (P 650 270), (P 735 360), (P 765 520), (P 780 680), (P 720 820), (P 512 870),
        (P 304 820), (P 244 680), (P 259 520), (P 289 360), (P 374 270))) 0.55
    Fill $head $skin1 $skin2 250 870
    # Shading down one side.
    $g.SetClip($head)
    $shade = New-Object System.Drawing.SolidBrush (Col 40 70 20 60)
    $g.FillEllipse($shade, 600, 220, 420, 700); $shade.Dispose()
    $g.ResetClip()
    $g.DrawPath($pen, $head)

    # --- Crown (the Ogre King) ---
    $crown = New-Object System.Drawing.Drawing2D.GraphicsPath
    $crown.AddPolygon([System.Drawing.PointF[]]@((P 372 300), (P 352 150), (P 432 220), (P 512 110), (P 592 220), (P 672 150), (P 652 300)))
    Fill $crown (Col 255 216 90) (Col 196 130 30) 110 300
    $g.DrawPath($pen, $crown)
    $gem = New-Object System.Drawing.SolidBrush (Col 200 40 40)
    $g.FillEllipse($gem, 482, 220, 60, 60); $g.DrawEllipse($pen, 482, 220, 60, 60); $gem.Dispose()

    # --- Heavy brow ---
    $brow = Curve ([System.Drawing.PointF[]]@((P 300 380), (P 420 385), (P 512 430), (P 604 385), (P 724 380), (P 700 430), (P 512 490), (P 324 430))) 0.35
    Fill $brow (Col 96 136 56) (Col 64 98 36) 375 470
    $g.DrawPath($pen, $brow)

    # --- Eyes: small, glaring, under the brow ---
    foreach ($side in -1, 1) {
        $cx = 512 + $side * 110
        $eye = Curve ([System.Drawing.PointF[]]@((P ($cx - $side*66) 470), (P ($cx + $side*58) 500), (P $cx 538))) 0.4
        $eb = New-Object System.Drawing.SolidBrush (Col 255 226 90); $g.FillPath($eb, $eye); $eb.Dispose()
        $g.DrawPath($pen, $eye)
        $pb = New-Object System.Drawing.SolidBrush (Col 150 20 10)
        $g.FillEllipse($pb, $cx - 20 - $side * 10, 482, 40, 42); $pb.Dispose()
    }

    # --- Nose: broad and flat ---
    $nose = Curve ([System.Drawing.PointF[]]@((P 512 470), (P 560 560), (P 600 610), (P 512 640), (P 424 610), (P 464 560))) 0.5
    Fill $nose (Col 150 190 90) (Col 92 132 54) 470 640
    $g.DrawPath($pen, $nose)
    $nb = New-Object System.Drawing.SolidBrush $ink
    $g.FillEllipse($nb, 460, 595, 34, 24); $g.FillEllipse($nb, 530, 595, 34, 24); $nb.Dispose()

    # --- Mouth: wide underbite with a row of lower teeth and two great tusks ---
    $mouth = Curve ([System.Drawing.PointF[]]@((P 352 700), (P 512 680), (P 672 700), (P 640 770), (P 512 790), (P 384 770))) 0.5
    $mb = New-Object System.Drawing.SolidBrush (Col 70 20 24); $g.FillPath($mb, $mouth); $mb.Dispose()
    $g.SetClip($mouth)
    $tooth = New-Object System.Drawing.SolidBrush (Col 240 232 200)
    foreach ($tx in 430, 485, 540, 595) { $g.FillRectangle($tooth, $tx - 6, 735, 34, 60) }
    $tooth.Dispose()
    $g.ResetClip()
    $g.DrawPath($pen, $mouth)
    foreach ($side in -1, 1) {
        $bx = 512 + $side * 125
        $tusk = New-Object System.Drawing.Drawing2D.GraphicsPath
        $tusk.AddBezier((P ($bx - 36) 772), (P ($bx - 30) 680), (P ($bx + $side*10) 620), (P ($bx + $side*24) 585))
        $tusk.AddBezier((P ($bx + $side*24) 585), (P ($bx + 30) 650), (P ($bx + 40) 700), (P ($bx + 36) 768))
        $tusk.CloseFigure()
        Fill $tusk (Col 255 250 230) (Col 214 200 160) 590 770
        $g.DrawPath($pen, $tusk)
    }

    $pen.Dispose(); $g.Dispose()
    $bmp
}

function Get-PngBytes([int]$size) {
    $bmp = New-IconBitmap $size
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

$outDir = Join-Path $PSScriptRoot 'OgreFalls'
$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = @{}
foreach ($s in $sizes) { $pngs[$s] = Get-PngBytes $s }

[System.IO.File]::WriteAllBytes((Join-Path $outDir 'icon.png'), $pngs[256])
$unityIcon = Join-Path $PSScriptRoot 'OgreFallsUnity\Assets\OgreFalls\Settings\AppIcon.png'
if (Test-Path (Split-Path $unityIcon)) { [System.IO.File]::WriteAllBytes($unityIcon, (Get-PngBytes 1024)) }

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
"Wrote icon.ico and icon.png to $outDir, and the Unity build's AppIcon.png"
