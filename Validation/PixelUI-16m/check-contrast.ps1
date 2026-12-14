param([string]$ImageRoot = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
$table = Import-Csv -LiteralPath (Join-Path $PSScriptRoot 'regions.csv')
$data = foreach ($file in ($table | Group-Object Source)) {
    $regions = @($file.Group | ForEach-Object { $_.Label + ',' + $_.Crop })
    $name = $file.Name
    $resolution = $file.Group[0].Resolution
    $samples = & (Join-Path $PSScriptRoot 'measure-ui.ps1') -Image (Join-Path $ImageRoot $name) -Regions $regions
    foreach ($sample in $samples) {
        [pscustomobject]@{
            Source = $name
            Resolution = $resolution
            Label = $sample.Label
            Crop = $sample.Crop
            InkHeightPx = $sample.InkHeightPx
            Ratio = $sample.Ratio
            InkPixels = $sample.InkPixels
            MixedPct = $sample.MixedPct
        }
    }
}
if ($data.Count -ne $table.Count) { throw 'Missing samples' }
$data | Export-Csv -LiteralPath (Join-Path $PSScriptRoot 'measurements.csv') -Encoding utf8
$data | Where-Object {
    $_.Ratio -lt 4.5 -or $_.InkPixels -lt 10 -or
    $_.InkHeightPx -lt $(if ($_.Resolution -eq '1920x1080') {18} else {15})
} | Format-Table Source,Label,Crop,InkHeightPx,Ratio
$data | Group-Object Resolution | ForEach-Object {
    [pscustomobject]@{
        Resolution = $_.Name
        Count = $_.Count
        MinContrast = ($_.Group | Measure-Object Ratio -Minimum).Minimum
        MinInkHeight = ($_.Group | Measure-Object InkHeightPx -Minimum).Minimum
    }
} | Format-Table
