# Draws the app icon (a winding route on a deep-indigo squircle)
# into a multi-size .ico. Each size is drawn at 4x and downsampled. Run once; the output is committed.
param([string]$Out = "$PSScriptRoot\..\src\Rota\Assets\rota.ico")

Add-Type -AssemblyName System.Drawing

function New-Frame([int]$size) {
    $s = $size * 4
    $big = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($big)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    $m = [single]($s * 0.01); $w = [single]($s - 2 * $m); $d = [single]($s * 0.45)
    $sq = New-Object System.Drawing.Drawing2D.GraphicsPath
    $sq.AddArc($m, $m, $d, $d, 180, 90); $sq.AddArc($m + $w - $d, $m, $d, $d, 270, 90)
    $sq.AddArc($m + $w - $d, $m + $w - $d, $d, $d, 0, 90); $sq.AddArc($m, $m + $w - $d, $d, $d, 90, 90)
    $sq.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF 0, 0, $s, $s
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 44, 40, 92)), ([System.Drawing.Color]::FromArgb(255, 16, 14, 36)), 90
    $g.FillPath($bg, $sq)
    $g.TranslateTransform([single]($s / 2), [single]($s / 2)); $g.ScaleTransform(1.1, 1.1); $g.TranslateTransform([single](-$s / 2), [single](-$s / 2))

    # A winding route: start dot, curve, destination dot in the accent.
    $c = [System.Drawing.Color]::FromArgb(255, 240, 238, 250)
    $pen = New-Object System.Drawing.Pen $c, ([single]($s * 0.07))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddBezier([single]($s * 0.28), [single]($s * 0.72), [single]($s * 0.28), [single]($s * 0.40), [single]($s * 0.72), [single]($s * 0.60), [single]($s * 0.72), [single]($s * 0.30))
    $g.DrawPath($pen, $path)
    $wb = New-Object System.Drawing.SolidBrush $c
    $r0 = [single]($s * 0.075); $g.FillEllipse($wb, [single]($s * 0.28) - $r0, [single]($s * 0.72) - $r0, 2 * $r0, 2 * $r0)
    $ab = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 184, 92))
    $r1 = [single]($s * 0.095); $g.FillEllipse($ab, [single]($s * 0.72) - $r1, [single]($s * 0.30) - $r1, 2 * $r1, 2 * $r1)
    $g.Dispose()

    $small = New-Object System.Drawing.Bitmap $size, $size
    $g2 = [System.Drawing.Graphics]::FromImage($small)
    $g2.InterpolationMode = 'HighQualityBicubic'
    $g2.DrawImage($big, 0, 0, $size, $size)
    $g2.Dispose(); $big.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $small.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $small.Dispose()
    , $ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$frames = $sizes | ForEach-Object { , (New-Frame $_) }
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$fs = [System.IO.File]::Create($Out); $bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $b = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$b); $bw.Write([byte]$b); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$frames[$i].Length); $bw.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $bw.Write($f) }
$bw.Close()
"wrote $Out"


