# Read-only PNG sampler. Give each screenshot or its containing directory.
# Example: ./Validation/ShaftWeb/measure.ps1 -Path $before,$after | Format-Table
# Compare matching resolutions and inspect both crops for nodes or labels first.
# Default crops: x 21-31% and 69-79%, y 30-70%. At 720p the old right lock
# overlaps that region. Use -InsetPct 15 for both captures if the sides are clear.
param(
    [Parameter(Mandatory=$true,Position=0)][string[]]$Path,
    [ValidateRange(0,40)][int]$InsetPct = 21
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

foreach ($item in $Path) {
    $file = Get-Item -LiteralPath $item
    if ($file.PSIsContainer) {
        $file = Get-Item -LiteralPath (Join-Path $file.FullName 'c01_web_new_game.png')
    }
    $bitmap = [System.Drawing.Bitmap]::FromFile($file.FullName)
    try {
        $width = [int][Math]::Round($bitmap.Width * 0.10)
        $inset = [int][Math]::Round($bitmap.Width * $InsetPct / 100.0)
        $top = [int][Math]::Round($bitmap.Height * 0.30)
        $height = $bitmap.Height - 2 * $top
        if ($width -lt 2 -or $height -lt 2) { throw "Image too small: $file" }
        $pixels = $width * $height
        $pairs = 2 * $pixels - $width - $height
        foreach ($side in 'L','R') {
            $left = if ($side -eq 'L') { $inset } else { $bitmap.Width - $inset - $width }
            $above = [double[]]::new($width)
            $sum = $sumSq = $sat = $peak = $change = 0.0
            $edges = 0
            for ($row = 0; $row -lt $height; $row++) {
                $prev = 0.0
                for ($col = 0; $col -lt $width; $col++) {
                    $c = $bitmap.GetPixel($left + $col, $top + $row)
                    # Luma Y' on encoded RGB channels (0-255), not linear luminance.
                    $y = 0.2126*$c.R + 0.7152*$c.G + 0.0722*$c.B
                    $sum += $y
                    $sumSq += $y*$y
                    $peak = [Math]::Max($peak, $y)
                    $sat += $c.GetSaturation()
                    # Every horizontal and vertical pair inside this crop counts once.
                    if ($col -gt 0) {
                        $d = [Math]::Abs($y - $prev)
                        $change += $d
                        if ($d -ge 8) { $edges++ }
                    }
                    if ($row -gt 0) {
                        $d = [Math]::Abs($y - $above[$col])
                        $change += $d
                        if ($d -ge 8) { $edges++ }
                    }
                    $prev = $above[$col] = $y
                }
            }
            $mean = $sum / $pixels
            [pscustomobject]@{
                Size = "$($bitmap.Width)x$($bitmap.Height)"
                Side = $side
                Crop = "$left,$top,$width,$height"
                MeanY = [Math]::Round($mean,3)
                StdY = [Math]::Round([Math]::Sqrt([Math]::Max(0.0, $sumSq/$pixels - $mean*$mean)),3)
                PeakY = [Math]::Round($peak,3)
                MeanHslSatPct = [Math]::Round(100*$sat/$pixels,2)
                MeanAbsDeltaY = [Math]::Round($change/$pairs,4)
                Edge8Pct = [Math]::Round(100.0*$edges/$pairs,3)
                Image = $file.FullName
            }
        }
    } finally { $bitmap.Dispose() }
}
