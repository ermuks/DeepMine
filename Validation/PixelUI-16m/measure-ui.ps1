# Read-only PNG crop sampler. Regions use "name,x,y,width,height" from the top left.
# Use tightly cropped single-line text on a mostly uniform background.
param(
  [Parameter(Mandatory=$true)][string]$Image,
  [Parameter(Mandatory=$true)][string[]]$Regions
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$bitmap = [System.Drawing.Bitmap]::FromFile((Resolve-Path -LiteralPath $Image).Path)
$linear = [double[]]::new(256)
for ($i=0; $i -lt 256; $i++) {
  $v = $i/255.0
  $linear[$i] = if($v -le 0.04045){ $v/12.92 } else { [Math]::Pow(($v+0.055)/1.055,2.4) }
}
try {
  foreach($region in $Regions) {
    $id,$left,$top,$width,$height = $region.Split(',')
    $x,$y,$w,$h = [int]$left,[int]$top,[int]$width,[int]$height
    if ($x -lt 0 -or $y -lt 0 -or $w -le 0 -or $h -le 0 -or ($x + $w) -gt $bitmap.Width -or ($y+$h) -gt $bitmap.Height) { throw "Crop outside image: $region" }
    $n=$w*$h
    $lums=[double[]]::new($n)
    $levels=[int[]]::new($n)
    $i=0
    for ($row=0; $row -lt $h; $row++) {
      for ($col=0; $col -lt $w; $col++) {
        $c=$bitmap.GetPixel($x+$col,$y+$row)
        $r=$c.R; $g=$c.G; $b=$c.B
        $lums[$i] = 0.2126*$linear[$r] + 0.7152*$linear[$g] + 0.0722*$linear[$b]
        $levels[$i] = [Math]::Round(0.2126*$r + 0.7152*$g + 0.0722*$b)
        $i++
      }
    }
    $ordered=$levels.Clone()
    [Array]::Sort($lums)
    [Array]::Sort($ordered)
    $mid=[int][Math]::Floor($n*0.5)
    $tail=[int][Math]::Floor($n*0.01)
    $other=$n-1-$tail
    $bg=$ordered[$mid]
    $peak=[Math]::Max(($ordered[$other]-$bg), ($bg-$ordered[$tail]))
    $contrast=[Math]::Max((($lums[$other]+0.05)/($lums[$mid]+0.05)),(($lums[$mid]+0.05)/($lums[$tail]+0.05)))
    $first=$n; $last=-1; $ink=0; $partial=0; $visible=0
    for ($i=0; $i -lt $n; $i++) {
      $diff=[Math]::Abs($levels[$i]-$bg)
      if ($diff -ge $peak * 0.5 -and $diff -gt 0) {
        if($i -lt $first){ $first=$i }
        $last=$i; $ink++
      }
      if ($diff -ge $peak * 0.1 -and $diff -gt 0) { $visible++; if($diff -lt $peak*0.9){$partial++} }
    }
    $heightPx=if($last -lt 0){ 0 } else { 1+[Math]::Floor($last/$w)-[Math]::Floor($first/$w) }
    [pscustomobject]@{
      Label=$id; Crop="$x,$y,$w,$h"; InkHeightPx=$heightPx; Ratio=[Math]::Round($contrast,2)
      InkPixels=$ink; MixedPct=[Math]::Round(100.0*$partial/[Math]::Max(1,$visible),1)
    }
  }
} finally { $bitmap.Dispose() }