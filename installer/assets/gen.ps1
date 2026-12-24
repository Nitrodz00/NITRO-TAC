Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = "Stop"
$outDir = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path))
$iconPath = Join-Path $root "src\NitroTac.App\Assets\app-icon.png"

function C([int]$a, [int]$r, [int]$g, [int]$b) { return [System.Drawing.Color]::FromArgb($a, $r, $g, $b) }
function Brush([System.Drawing.Color]$c) { return New-Object System.Drawing.SolidBrush($c) }
function Font([float]$size, [bool]$bold) {
    $style = if ($bold) { [System.Drawing.FontStyle]::Bold } else { [System.Drawing.FontStyle]::Regular }
    return New-Object System.Drawing.Font("Segoe UI", $size, $style, [System.Drawing.GraphicsUnit]::Pixel)
}
function Setup-Graphics([System.Drawing.Bitmap]$bmp) {
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit
    return $g
}

# ---------------- wizard-side.png (404 x 772) ----------------
$w = 404; $h = 772
$bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = Setup-Graphics $bmp
$rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
$bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, (C 255 10 36 30), (C 255 4 12 12), 90)
$g.FillRectangle($bg, $rect)

for ($x = 0; $x -le $w; $x += 28) {
    $p = New-Object System.Drawing.Pen((C 13 0 255 56), 1)
    $g.DrawLine($p, $x, 0, $x, $h); $p.Dispose()
}
for ($y = 0; $y -le $h; $y += 28) {
    $p = New-Object System.Drawing.Pen((C 11 0 217 181), 1)
    $g.DrawLine($p, 0, $y, $w, $y); $p.Dispose()
}

foreach ($r in @(178, 150, 124)) {
    $pen = New-Object System.Drawing.Pen((C 42 0 255 56), 2)
    $g.DrawEllipse($pen, 202 - $r, 142 - $r, $r * 2, $r * 2); $pen.Dispose()
}
$glow = New-Object System.Drawing.SolidBrush((C 26 0 255 56))
$g.FillEllipse($glow, 78, 18, 248, 248); $glow.Dispose()

$stripeRect = New-Object System.Drawing.Rectangle(0, 0, $w, 5)
$stripe = New-Object System.Drawing.Drawing2D.LinearGradientBrush($stripeRect, (C 255 57 255 20), (C 255 0 217 181), 0)
$g.FillRectangle($stripe, $stripeRect)
$stripe.Dispose()

$border = New-Object System.Drawing.Pen((C 130 20 62 53), 1)
$g.DrawRectangle($border, 10, 10, ($w - 21), ($h - 21)); $border.Dispose()

$tilePath = New-Object System.Drawing.Drawing2D.GraphicsPath
$tilePath.AddArc(112, 52, 34, 34, 180, 90)
$tilePath.AddArc(258, 52, 34, 34, 270, 90)
$tilePath.AddArc(258, 198, 34, 34, 0, 90)
$tilePath.AddArc(112, 198, 34, 34, 90, 90)
$tilePath.CloseFigure()
$tileBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Rectangle(112, 52, 180, 180)), (C 240 11 38 32), (C 240 5 13 13), 45)
$g.FillPath($tileBrush, $tilePath)
$tilePen = New-Object System.Drawing.Pen((C 255 0 255 56), 2)
$g.DrawPath($tilePen, $tilePath)
$icon = [System.Drawing.Image]::FromFile($iconPath)
$g.DrawImage($icon, 138, 78, 128, 128)
$icon.Dispose(); $tilePen.Dispose(); $tilePath.Dispose()

$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$titleFont = Font 38 $true
$g.DrawString("NITRO TAC", $titleFont, (Brush (C 255 57 255 20)), (New-Object System.Drawing.RectangleF(0, 246, $w, 50)), $sf)
$subFont = Font 10.5 $true
$g.DrawString("GAMELOOP OPTIMIZATION CENTER", $subFont, (Brush (C 255 0 217 181)), (New-Object System.Drawing.RectangleF(0, 300, $w, 24)), $sf)
$titleFont.Dispose(); $subFont.Dispose()

$lineRect = New-Object System.Drawing.Rectangle(64, 336, ($w - 128), 2)
$lineBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($lineRect, (C 0 0 255 56), (C 255 0 255 56), 0)
$g.FillRectangle($lineBrush, $lineRect)

$features = @(
    "Display & Graphics profiles",
    "Device profiles & keymaps",
    "Boost Lab & Session Guard",
    "Network, Storage & PC Check",
    "Reversible, verified changes"
)
$featFont = Font 14.5 $false
$y = 380
foreach ($f in $features) {
    $dot = Brush (C 255 57 255 20)
    $g.FillEllipse($dot, 54, $y + 7, 7, 7); $dot.Dispose()
    $g.DrawString($f, $featFont, (Brush (C 255 235 245 242)), 74, $y)
    $y += 43
}
$featFont.Dispose()

$badgeRect = New-Object System.Drawing.Rectangle(54, 660, ($w - 108), 34)
$badgeBrush = New-Object System.Drawing.SolidBrush((C 40 0 217 181))
$g.FillRectangle($badgeBrush, $badgeRect)
$badgePen = New-Object System.Drawing.Pen((C 130 0 217 181), 1)
$g.DrawRectangle($badgePen, $badgeRect)
$smallFont = Font 10.5 $true
$g.DrawString("WINDOWS 10 / 11  -  x64  -  FREE", $smallFont, (Brush (C 255 184 200 200)), (New-Object System.Drawing.RectangleF(0, 668, $w, 22)), $sf)
$smallFont.Dispose()

$corner = New-Object System.Drawing.Pen((C 255 0 217 181), 2)
$g.DrawLines($corner, @((New-Object System.Drawing.Point(18, 742)), (New-Object System.Drawing.Point(18, 754)), (New-Object System.Drawing.Point(30, 754))))
$g.DrawLines($corner, @((New-Object System.Drawing.Point(($w - 18), 742)), (New-Object System.Drawing.Point(($w - 18), 754)), (New-Object System.Drawing.Point(($w - 30), 754))))
$corner.Dispose(); $badgePen.Dispose(); $badgeBrush.Dispose(); $lineBrush.Dispose(); $sf.Dispose(); $g.Dispose()
$bmp.Save((Join-Path $outDir "wizard-side.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()

# ---------------- wizard-back.png (1192 x 864) ----------------
$w = 1192; $h = 864
$bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = Setup-Graphics $bmp
$rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
$bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, (C 255 5 13 13), (C 255 4 10 10), 0)
$g.FillRectangle($bg, $rect)

foreach ($spec in @(
    @(1000, 610, 700, 500, (C 26 0 255 56)),
    @(1090, 760, 480, 360, (C 22 0 217 181)),
    @(160, 820, 520, 260, (C 15 0 255 56))
)) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddEllipse($spec[0] - $spec[2] / 2, $spec[1] - $spec[3] / 2, $spec[2], $spec[3])
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush($path)
    $pgb.CenterColor = $spec[4]
    $pgb.SurroundColors = @((C 0 5 13 13))
    $g.FillPath($pgb, $path)
    $pgb.Dispose(); $path.Dispose()
}

for ($x = 0; $x -le $w; $x += 54) {
    $p = New-Object System.Drawing.Pen((C 10 0 255 56), 1)
    $g.DrawLine($p, $x, 0, $x, $h); $p.Dispose()
}
for ($y = 0; $y -le $h; $y += 54) {
    $p = New-Object System.Drawing.Pen((C 9 0 217 181), 1)
    $g.DrawLine($p, 0, $y, $w, $y); $p.Dispose()
}

foreach ($r in @(160, 230, 305, 385)) {
    $pen = New-Object System.Drawing.Pen((C 28 0 255 56), 2)
    $g.DrawEllipse($pen, 1080 - $r, 690 - $r, $r * 2, $r * 2); $pen.Dispose()
}

$diagPen = New-Object System.Drawing.Pen((C 34 0 217 181), 2)
$g.DrawLine($diagPen, 850, $h, $w, 500)
$diagPen.Dispose()

$topRect = New-Object System.Drawing.Rectangle(0, 0, $w, 4)
$topBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($topRect, (C 255 57 255 20), (C 255 0 217 181), 0)
$g.FillRectangle($topBrush, $topRect)
$topBrush.Dispose()
$bottomPen = New-Object System.Drawing.Pen((C 180 20 62 53), 1)
$g.DrawLine($bottomPen, 0, ($h - 1), $w, ($h - 1)); $bottomPen.Dispose()

$dotBrush = New-Object System.Drawing.SolidBrush((C 36 0 217 181))
for ($x = 930; $x -le 1150; $x += 28) {
    for ($y = 56; $y -le 150; $y += 28) {
        $g.FillEllipse($dotBrush, $x, $y, 3, 3)
    }
}
$dotBrush.Dispose()

$g.Dispose()
$bmp.Save((Join-Path $outDir "wizard-back.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Host "Generated installer assets:"
Get-ChildItem $outDir -Filter "wizard-*.png" | ForEach-Object { Write-Host ("  " + $_.Name + " " + $_.Length + " bytes") }
