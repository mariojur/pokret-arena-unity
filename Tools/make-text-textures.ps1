# Draws the textures that contain text: jerseys and advertising boards.
# Run from the project folder: powershell -ExecutionPolicy Bypass -File Tools/make-text-textures.ps1
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\Assets\Textures\LookTest'
New-Item -ItemType Directory -Force $out | Out-Null

function New-Canvas($width, $height, $color) {
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.ColorTranslator]::FromHtml($color))
    return $bitmap, $g
}

function Get-Brush($color) { New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($color)) }

function Add-Text($g, $text, $size, $x, $y, $color) {
    $font = New-Object System.Drawing.Font 'Arial Black', $size, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = 'Center'
    $format.LineAlignment = 'Center'
    $g.DrawString($text, $font, (Get-Brush $color), [single]$x, [single]$y, $format)
}

# The left half is the front of the shirt and the right half is the back, each 0.8 m wide and 0.7 m high.
function New-Jersey($file, $number, $base, $accent, $ink) {
    $bitmap, $g = New-Canvas 2048 1024 $base
    foreach ($left in 0, 1024) {
        $centre = $left + 512
        # A broad diagonal sash with a thin line beside it, kept on the torso.
        $g.SetClip((New-Object System.Drawing.Rectangle $left, 0, 1024, 1024))
        $sash = @(($centre - 330), 0, ($centre - 130), 0, ($centre + 330), 1024, ($centre + 130), 1024)
        $points = for ($i = 0; $i -lt 8; $i += 2) { New-Object System.Drawing.PointF $sash[$i], $sash[$i + 1] }
        $g.FillPolygon((Get-Brush $accent), [System.Drawing.PointF[]]$points)
        $g.ResetClip()
        # Sleeve ends, outside the torso on both sides.
        $g.FillRectangle((Get-Brush $accent), $left, 0, 62, 420)
        $g.FillRectangle((Get-Brush $accent), $left + 962, 0, 62, 420)
    }
    Add-Text $g $number 110 610 400 $ink
    Add-Text $g 'POKRET' 70 1536 250 $ink
    Add-Text $g $number 250 1536 440 $ink
    $g.Dispose()
    $bitmap.Save((Join-Path $out $file), 'Png')
}
New-Jersey 'Jersey_Home.png' '10' '#D81E2C' '#A80F22' '#FFFFFF'
New-Jersey 'Jersey_Keeper.png' '1' '#C6E81A' '#8FC412' '#12202B'

# Four boards stacked in one texture, read from the top.
$bitmap, $g = New-Canvas 2048 1024 '#0B1E4B'
$boards = @(
    @{ Text = 'POKRET ARENA'; Back = '#0A2A7A'; Ink = '#FFFFFF'; Mark = '#19D3FF' },
    @{ Text = 'IGRAJ CIJELIM TIJELOM'; Back = '#FF5A1F'; Ink = '#FFFFFF'; Mark = '#FFD21F' },
    @{ Text = ([string][char]0x160 + 'UT!   GOL!   OBRANA!'); Back = '#12A05C'; Ink = '#FFFFFF'; Mark = '#D7FF3E' },
    @{ Text = 'POKRET ARENA'; Back = '#F4F6FA'; Ink = '#D81E2C'; Mark = '#0A2A7A' }
)
for ($i = 0; $i -lt 4; $i++) {
    $top = $i * 256
    $g.FillRectangle((Get-Brush $boards[$i].Back), 0, $top, 2048, 256)
    foreach ($x in 70, 130, 1858, 1918) {
        $stripe = @((New-Object System.Drawing.PointF ($x + 30), $top), (New-Object System.Drawing.PointF ($x + 62), $top),
            (New-Object System.Drawing.PointF ($x + 2), ($top + 256)), (New-Object System.Drawing.PointF ($x - 30), ($top + 256)))
        $g.FillPolygon((Get-Brush $boards[$i].Mark), [System.Drawing.PointF[]]$stripe)
    }
    Add-Text $g $boards[$i].Text 120 1024 ($top + 132) $boards[$i].Ink
}
$g.Dispose()
$bitmap.Save((Join-Path $out 'AdBoards.png'), 'Png')
