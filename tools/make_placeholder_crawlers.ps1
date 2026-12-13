# Draws placeholder frames for the Tomb Mite (swap for PixelLab art later).
# Usage: powershell -File tools\make_placeholder_crawlers.ps1   (run from the repo root)
Add-Type -AssemblyName System.Drawing
$root = Join-Path (Get-Location) 'Content\sprites'

function New-Frame($w, $h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'None'; $g.PixelOffsetMode = 'Half'; $g.Clear([System.Drawing.Color]::Transparent)
    return @($bmp, $g)
}
function Save-Frame($bmp, $g, $dir, $i) {
    New-Item -ItemType Directory -Force $dir | Out-Null
    $g.Dispose(); $bmp.Save((Join-Path $dir ('frame_{0:000}.png' -f $i)), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
function C($hex, $a = 255) { $c = [System.Drawing.ColorTranslator]::FromHtml($hex); [System.Drawing.Color]::FromArgb($a, $c) }
function Fill($g, $col, $x, $y, $w, $h) { $b = New-Object System.Drawing.SolidBrush $col; $g.FillEllipse($b, [single]$x, [single]$y, [single]$w, [single]$h); $b.Dispose() }
function Rect($g, $col, $x, $y, $w, $h) { $b = New-Object System.Drawing.SolidBrush $col; $g.FillRectangle($b, [single]$x, [single]$y, [single]$w, [single]$h); $b.Dispose() }
function Line($g, $col, $wid, $x1, $y1, $x2, $y2) { $p = New-Object System.Drawing.Pen $col, $wid; $g.DrawLine($p, [single]$x1, [single]$y1, [single]$x2, [single]$y2); $p.Dispose() }

# ---------------------------------------------------------------- Tomb Mite: 24x16, faces right, feet at the bottom
function Draw-Mite($g, [int]$step, [double]$squash, [int]$alpha, [bool]$hurt) {
    $out = C '#1c161f' $alpha; $shell = C ($(if ($hurt) { '#f0e6ea' } else { '#5c4766' })) $alpha
    $shine = C '#9a7fa6' $alpha; $eye = C '#ff5a4a' $alpha; $leg = C '#2e2433' $alpha
    $g.ResetTransform(); $g.TranslateTransform(0, 16); $g.ScaleTransform(1, [single]$squash); $g.TranslateTransform(0, -16)
    for ($k = 0; $k -lt 3; $k++) {
        $x = 7 + $k * 5; $off = if ((($k + $step) % 2) -eq 0) { 2 } else { -1 }
        Line $g $leg 1 $x 11 ($x + $off - 1) 15; Line $g $leg 1 ($x + 1) 11 ($x + $off + 1) 15
    }
    Fill $g $out 3 3 17 11; Fill $g $shell 4 4 15 9
    Rect $g $shine 8 5 6 1; Rect $g $shine 7 6 2 1
    Line $g $out 1 11 4 11 12
    Fill $g $out 17 7 6 6; Fill $g $shell 18 8 4 4
    Rect $g $eye 20 9 1 1
    Line $g $out 1 21 8 23 ($(if ($step % 2) { 5 } else { 6 }))
}
$mite = Join-Path $root 'tomb_mite'
for ($i = 0; $i -lt 4; $i++) { $f = New-Frame 24 16; Draw-Mite $f[1] $i 1 255 $false; Save-Frame $f[0] $f[1] "$mite\walk" $i }
for ($i = 0; $i -lt 2; $i++) { $f = New-Frame 24 16; Draw-Mite $f[1] 0 1 255 $false; Save-Frame $f[0] $f[1] "$mite\idle" $i }
for ($i = 0; $i -lt 2; $i++) { $f = New-Frame 24 16; Draw-Mite $f[1] 0 (0.8 + $i * 0.15) 255 ($i -eq 0); Save-Frame $f[0] $f[1] "$mite\hurt" $i }
for ($i = 0; $i -lt 5; $i++) { $f = New-Frame 24 16; Draw-Mite $f[1] $i (0.9 - $i * 0.15) (255 - $i * 35) $false; Save-Frame $f[0] $f[1] "$mite\death" $i }
'Placeholder crawler frames written.'
