param([string]$Tag = 'before', [string]$Exe = 'D:\Unity Sources\100K\Builds\Overhaul_v5\probe2\DeepMine.exe', [string]$Sizes = '1280x720,1366x768,1280x800,1600x900,1917x1002,2560x1440,3440x1440,3840x2160', [string]$Set = 'short')
$S = Join-Path ([IO.Path]::GetTempPath()) 'DeepMine-PixelChecks'
New-Item -ItemType Directory -Path $S -Force | Out-Null
$runner = Join-Path $PSScriptRoot 'unity_queue.ps1'
foreach ($size in $Sizes.Split(',')) {
    $out = "$S\px_${Tag}_$size"
    $pa = "-batchmode -dmOffscreen $size -dmNewGame -dmSaveDir `"$S\s_px_${Tag}_$size`" -dmPixelShots `"$out`" -dmPixelSet $Set"
    & $runner -Name "px_${Tag}_$size" -Mode player -Exe $Exe -PlayerArgs $pa -TimeoutMinutes 6
    $n = (Get-ChildItem $out -Filter *.png -ErrorAction SilentlyContinue | Measure-Object).Count
    "$size exit=$LASTEXITCODE png=$n"
}
