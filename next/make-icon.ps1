Add-Type -AssemblyName System.Drawing
$sizes = @(16,24,32,48,64,128,256)
$pngs = @()

function New-RoundRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

foreach ($s in $sizes) {
    $bmp = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAlias'

    # Nền: squircle gradient xanh dương -> cyan
    $bgPath = New-RoundRectPath 0 0 ([float]$s) ([float]$s) ([float]($s * 0.22))
    $bgRect = New-Object Drawing.RectangleF ([single]0), ([single]0), ([single]$s), ([single]$s)
    $brush = New-Object Drawing.Drawing2D.LinearGradientBrush $bgRect,
        ([Drawing.Color]::FromArgb(38,110,200)), ([Drawing.Color]::FromArgb(0,178,214)), 45
    $g.FillPath($brush, $bgPath)
    # Lớp sáng nhẹ ở góc trên-trái cho chiều sâu
    $hiBrush = New-Object Drawing.Drawing2D.LinearGradientBrush $bgRect,
        ([Drawing.Color]::FromArgb(70,255,255,255)), ([Drawing.Color]::FromArgb(0,255,255,255)), 135
    $g.FillPath($hiBrush, $bgPath)

    # Thân bàn phím trắng mờ, chiếm ~64% icon, căn giữa hơi thấp
    $kw = [float]($s * 0.64); $kh = [float]($s * 0.42)
    $kx = [float](($s - $kw) / 2); $ky = [float](($s - $kh) / 2 + $s * 0.02)
    $bodyPath = New-RoundRectPath $kx $ky $kw $kh ([float]($kh * 0.18))
    $bodyBrush = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(242, 246, 252))
    $g.FillPath($bodyBrush, $bodyPath)

    # Các phím: lưới 3 hàng x 6 cột + phím space rộng
    $keyColor = [Drawing.Color]::FromArgb(38, 110, 200)
    $keyBrush = New-Object Drawing.SolidBrush $keyColor
    $padX = $kw * 0.10; $padY = $kh * 0.16
    $gapX = $kw * 0.045; $gapY = $kh * 0.14
    $cols = 6; $rows = 3
    $keyW = ($kw - 2 * $padX - ($cols - 1) * $gapX) / $cols
    $keyH = ($kh * 0.52 - ($rows - 1) * $gapY) / $rows
    $keyR = [float]($keyH * 0.22)
    for ($r = 0; $r -lt $rows; $r++) {
        for ($c = 0; $c -lt $cols; $c++) {
            $x = $kx + $padX + $c * ($keyW + $gapX)
            $y = $ky + $padY + $r * ($keyH + $gapY)
            $kp = New-RoundRectPath $x $y $keyW $keyH $keyR
            $g.FillPath($keyBrush, $kp)
            $kp.Dispose()
        }
    }
    # Phím spacebar rộng ở hàng dưới
    $sbY = $ky + $padY + 3 * ($keyH + $gapY) - $gapY * 0.4
    if ($sbY + $keyH * 0.8 -lt $ky + $kh - $padY * 0.4) {
        $sbW = $kw - 2 * $padX
        $sbPath = New-RoundRectPath ($kx + $padX) $sbY $sbW ($keyH * 0.8) $keyR
        $g.FillPath($keyBrush, $sbPath)
        $sbPath.Dispose()
    }

    $g.Dispose()
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    "size $s -> png $($bytes.Length) bytes"
    $pngs += ,$bytes
    $bmp.Dispose()
}
$out = Join-Path $PSScriptRoot 'src\ictckey.ico'
$fs2 = [IO.File]::Create($out)
$bw = New-Object IO.BinaryWriter $fs2
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $bw.Write([byte]($s -band 255)); $bw.Write([byte]($s -band 255))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) { $bw.Write($pngs[$i]) }
$bw.Close()
"icon written $((Get-Item $out).Length) bytes"
