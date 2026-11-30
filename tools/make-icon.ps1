# Generates app.ico (folder with a document) using System.Drawing. Usage: powershell -File make-icon.ps1 <out.ico>
param([string]$Out = "app.ico")
Add-Type -AssemblyName System.Drawing

function New-Png([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $f = $s / 256.0

    function RR($x, $y, $w, $h, $r) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = $r * 2
        $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
        $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
        $p.CloseFigure(); return $p
    }

    # background tile
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point $s, $s), ([System.Drawing.Color]::FromArgb(20, 184, 166)), ([System.Drawing.Color]::FromArgb(17, 94, 89))
    $g.FillPath($bg, (RR (8*$f) (8*$f) (240*$f) (240*$f) (52*$f)))

    # folder back
    $back = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(204, 251, 241))
    $g.FillPath($back, (RR (40*$f) (70*$f) (80*$f) (40*$f) (10*$f)))
    $g.FillPath($back, (RR (40*$f) (88*$f) (176*$f) (122*$f) (14*$f)))

    # paper
    $paper = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $g.FillPath($paper, (RR (72*$f) (52*$f) (112*$f) (120*$f) (10*$f)))
    $line = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(148, 163, 184))
    foreach ($y in 76, 96, 116) { $g.FillPath($line, (RR (90*$f) ($y*$f) (76*$f) (9*$f) (4*$f))) }

    # folder front
    $front = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(45, 212, 191))
    $g.FillPath($front, (RR (40*$f) (124*$f) (176*$f) (90*$f) (14*$f)))

    # small heart (family)
    $heart = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $hp = New-Object System.Drawing.Drawing2D.GraphicsPath
    $hp.FillMode = 'Winding'
    $cx = 128*$f; $cy = 168*$f; $r = 13*$f
    $hp.AddEllipse($cx - 2*$r, $cy - $r, 2*$r, 2*$r)
    $hp.AddEllipse($cx, $cy - $r, 2*$r, 2*$r)
    $hp.AddPolygon(@((New-Object System.Drawing.PointF ($cx - 2*$r + 1*$f), ($cy + 0.3*$r)), (New-Object System.Drawing.PointF ($cx + 2*$r - 1*$f), ($cy + 0.3*$r)), (New-Object System.Drawing.PointF $cx, ($cy + 2.4*$r))))
    $g.FillPath($heart, $hp)

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) { ,(New-Png $s) }

$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$len); $bw.Write([UInt32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()
"wrote $Out"
