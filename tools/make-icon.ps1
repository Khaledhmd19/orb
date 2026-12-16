param([string]$Out = "$PSScriptRoot\..\src\Orb\Assets\orb.ico")
Add-Type -AssemblyName System.Drawing

function New-Frame([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)

    $m = $s * 0.04
    $r = $s * 0.24
    $w = $s - 2 * $m
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($m, $m, 2 * $r, 2 * $r, 180, 90)
    $path.AddArc($m + $w - 2 * $r, $m, 2 * $r, 2 * $r, 270, 90)
    $path.AddArc($m + $w - 2 * $r, $m + $w - 2 * $r, 2 * $r, 2 * $r, 0, 90)
    $path.AddArc($m, $m + $w - 2 * $r, 2 * $r, 2 * $r, 90, 90)
    $path.CloseFigure()
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.PointF]::new(0, 0)), ([System.Drawing.PointF]::new($s, $s)), ([System.Drawing.Color]::FromArgb(255, 34, 36, 48)), ([System.Drawing.Color]::FromArgb(255, 8, 8, 12))
    $g.FillPath($bg, $path)

    $c = $s / 2
    $d = $s * 0.52
    $ox = $c - $d / 2
    $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $gd = $d * 1.7
    $glow.AddEllipse($c - $gd / 2, $c - $gd / 2, $gd, $gd)
    $gb = New-Object System.Drawing.Drawing2D.PathGradientBrush $glow
    $gb.CenterColor = [System.Drawing.Color]::FromArgb(110, 90, 130, 255)
    $gb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 90, 130, 255))
    $g.SetClip($path)
    $g.FillPath($gb, $glow)
    $g.ResetClip()

    $orb = New-Object System.Drawing.Drawing2D.GraphicsPath
    $orb.AddEllipse($ox, $ox, $d, $d)
    $ob = New-Object System.Drawing.Drawing2D.PathGradientBrush $orb
    $ob.CenterPoint = [System.Drawing.PointF]::new($c - $d * 0.14, $c - $d * 0.18)
    $ob.CenterColor = [System.Drawing.Color]::FromArgb(255, 235, 245, 255)
    $ob.SurroundColors = @([System.Drawing.Color]::FromArgb(255, 70, 90, 235))
    $g.FillPath($ob, $orb)

    $hl = New-Object System.Drawing.Drawing2D.GraphicsPath
    $hw = $d * 0.42
    $hh = $d * 0.24
    $hl.AddEllipse($c - $d * 0.30, $c - $d * 0.40, $hw, $hh)
    $hb = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.PointF]::new(0, $c - $d * 0.40)), ([System.Drawing.PointF]::new(0, $c - $d * 0.16)), ([System.Drawing.Color]::FromArgb(190, 255, 255, 255)), ([System.Drawing.Color]::FromArgb(0, 255, 255, 255))
    $g.FillPath($hb, $hl)

    $g.Dispose()
    return $bmp
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) {
    $bmp = New-Frame $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

$dir = Split-Path $Out
New-Item -ItemType Directory -Force $dir | Out-Null
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$pngs[$i].Length)
    $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Dispose()
$fs.Dispose()

$preview = Join-Path $env:TEMP "orb-icon-preview.png"
$big = New-Frame 256
$big.Save($preview, [System.Drawing.Imaging.ImageFormat]::Png)
$big.Dispose()
Write-Output $preview
