#requires -Version 7.2
# Run from any directory. The only outputs are under Logs/Overhaul_v5/runs/<Name>.
# Crew = office only. Join = normal field participation. Control = the same
# field pilot with four shortcut mechanisms disabled from 300 m in a source copy.
[CmdletBinding()]
param(
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_-]{0,36}$')]
    [string]$Name = ('RelayMatrix' + (Get-Date -Format yyyyMMddHHmmss)),
    [ValidateRange(1,15)]
    [int]$Jobs = [Math]::Max(1,[Math]::Min(10,[Environment]::ProcessorCount - 1))
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$dir = "Logs/Overhaul_v5/runs/$Name"
$sim = 'Tools/Economy/Playthrough'
$runner = 'Tools/Economy/RunRelayMatrix.ps1'
$game = 'Assets/DeepMinePrototype/Scripts'
$copy = "$dir/NoAssistance"
$dc = Join-Path $HOME '.codex/tools/dev-check/check.cjs'
$checking = (Test-Path -LiteralPath $dc) -and (Get-Command node -ErrorAction SilentlyContinue)
$policy = @{
    'ContinuousPilot.cs' = 'FA61B0B98379474E7D8940E8470FC0ECF5CB1AC2BC834A3315F66D7690A82AE9'
    'NovicePilot.cs' = '4AD957B3B20974606A90E9EE6508739968B75530333E0F8D502ED9D8265C5493'
    'PromotionPilot.cs' = 'E377D04E4338999AC17D23984F050D0694A3BEADBFC7A57F8236F8D7553AA5C4'
    'DigPilot.cs' = '4953632FC897E5DDACF8D7568FDE860310321CC2404FAB5CCF7F3118A08CD8AA'
    'ShopPilot.cs' = '9EFE91CC6B31E34C22E094E1364345F5ABB26F964A724C01898A24B212BD9563'
    'Run.cs' = 'A160962372C6DEBAF381345B2F71E362DE2271FD4AB7BD289A45606CC950A55F'
}
$inputs = @($runner,"$sim/HaulObserver.cs","$sim/Playthrough.csproj",'Assets/DeepMinePrototype/Art/MaterialCatalog.json')
$inputs += $policy.Keys | ForEach-Object { "$sim/$_" }
$inputs += 'Balance','Tools','Upgrades','WorldGen','Recruitment','ResumeData','Dialogue','Localization','Progression' |
    ForEach-Object { "Assets/DeepMinePrototype/Data/$_.json" }

function Assert-RelayPilot {
    foreach ($file in $policy.Keys) {
        $value = [IO.File]::ReadAllBytes("$root/$sim/$file")
        $lf = [Text.Encoding]::UTF8.GetString($value).Replace([Environment]::NewLine,[string][char]10)
        $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($lf)))
        if ($hash -ne $policy[$file]) { throw "Pilot changed: $file. Preserve the original policy for this comparison." }
    }
}

function Set-ControlGuard([string]$File,[string]$Find,[string]$Replacement) {
    $path = "$root/$copy/$File.cs"
    $raw = [IO.File]::ReadAllText($path)
    if ($raw.IndexOf($Find,[StringComparison]::Ordinal) -lt 0 -or
        $raw.IndexOf($Find,[StringComparison]::Ordinal) -ne $raw.LastIndexOf($Find,[StringComparison]::Ordinal)) {
        throw "Review control guard in $File. Expected one match."
    }
    [IO.File]::WriteAllText($path,$raw.Replace($Find,$Replacement))
}

function Start-RelayCheck($Id,$Folder,$Files,$Dll,$Seed) {
    if (!$checking) { return }
    $task = "$Name-$Id"
    node $dc start --task $task --goal 'Relay matrix' --keep 'Frozen strategy' --case 'Stall or no oil pipe' --file $runner | Out-Null
    if ($LASTEXITCODE) { throw "Failed to start $task" }
    $params = @('arm','--task',$task,'--test',$Id)
    if ($Dll) {
        $params += @('--build',$Dll,'--seed',$Seed,'--report',"$Folder/result.json",'--log',"$Folder/runner.txt")
    } else {
        $params += @('--source','--report',"$Folder/compile.json",'--log',"$Folder/build.log")
    }
    foreach ($file in $Files) { $params += @('--input',$file) }
    $a = node $dc @params | ConvertFrom-Json
    if (!$a.run) { throw "Failed to arm $task. $($a.detail)" }
    return $a.run
}

function Complete-RelayCheck($Id,$Run,$Code) {
    if ($checking) {
        node $dc finish --task "$Name-$Id" --run $Run --code $Code | Out-Host
        if ($LASTEXITCODE) { throw "Unverified result for $Id" }
    }
    if ($Code) { throw "$Id failed with exit code $Code" }
}

function Build-RelayPilot($Kind,$Source) {
    $folder = "$dir/build-$Kind"
    New-Item -Path $folder -ItemType Directory | Out-Null
    $files = $inputs + @('Core/GameWorld.Colony','Core/GameWorld.Continuous','Core/GameWorld.Express',
        'Core/GameWorld.Passage','Core/GameWorld.Relay','Characters/CrewManager.Shortcut',
        'Characters/PlayerAgent','Characters/ColonyDigPlan','Core/GameWorld.Return' |
        ForEach-Object { "$Source/$_.cs" })
    $run = Start-RelayCheck "build-$Kind" $folder $files
    dotnet build "$sim/Playthrough.csproj" -c Release "-p:Game=$root/$Source" "-p:BaseIntermediateOutputPath=$root/$folder/obj/" -o "$root/$folder/bin" |
        Set-Content "$folder/build.log"
    $code = $LASTEXITCODE
    $dll = "$folder/bin/Playthrough.dll"
    $failed = [int]($code -ne 0 -or !(Test-Path $dll))
    @{ total=1; failed=$failed; status=$(if ($failed) {'failed'} else {'passed'}) } | ConvertTo-Json | Set-Content "$folder/compile.json"
    Complete-RelayCheck "build-$Kind" $run $code
    if ($failed) { throw "Build output missing: $dll" }
    return $dll
}

function Complete-RelayTrial($Trial) {
    $p = $Trial.Process
    if (!$p.WaitForExit(2400000)) { throw "Timeout waiting for $($Trial.Id), PID $($p.Id)" }
    $p.WaitForExit()
    $code = $p.ExitCode
    $p.Dispose()
    $folder = "$dir/$($Trial.Id)"
    Set-Content "$folder/exit.txt" $code
    Complete-RelayCheck $Trial.Id $Trial.Run $code
    $r = Get-Content "$folder/result.json" -Raw | ConvertFrom-Json
    if ($r.status -ne 'passed' -or !$r.installed -or $r.depth -ne 1000 -or $r.seed -ne $Trial.Seed -or
        $r.join -ne ($Trial.Mode -ne 'crew') -or ($Trial.Mode -eq 'crew' -and ($r.auto -or $r.picks -or $r.turns)) -or
        ($r.stages.depth -join ',') -ne '3,10,25,50,100,200,300,400,500,600,700,800,900,1000') {
        throw "Incomplete campaign or wrong condition in $folder"
    }
    Write-Host "Finished $($Trial.Id), $([Math]::Round($r.real,1)) play seconds"
}

Push-Location $root
$oldBatch = $env:DEEP_MINE_BATCH_PARTS
$oldMeals = $env:DEEP_MINE_MIX_MEALS
try {
    Assert-RelayPilot
    if (Test-Path $dir) { throw "Use a fresh run name. $dir exists." }
    New-Item -ItemType Directory -Path $dir | Out-Null
    foreach ($area in 'Core','Characters','Terrain','Navigation','Dialogue','Facilities','Environment','Economy') {
        New-Item -ItemType Directory -Path "$copy/$area" | Out-Null
        Get-ChildItem -LiteralPath "$game/$area" -File -Filter '*.cs' |
            Copy-Item -Destination "$copy/$area/"
    }
    Set-ControlGuard Core/GameWorld.Express 'public int ExpressDigPercent => !ContinuousMining' 'public int ExpressDigPercent => StageDeepMeters >= 300 || !ContinuousMining'
    Set-ControlGuard Core/GameWorld.Express 'if (!(actor is WorkerAgent a) || !IsExpress(a)) return 1f;' 'if (StageDeepMeters >= 300 || !(actor is WorkerAgent a) || !IsExpress(a)) return 1f;'
    Set-ControlGuard Characters/CrewManager.Shortcut 'if (newLanes.Count == 0 || spliceBudget' 'if (w.StageDeepMeters >= 300 || newLanes.Count == 0 || spliceBudget'
    Set-ControlGuard Core/GameWorld.Colony 'if (ContinuousMining) TickRelay(dt);' 'if (ContinuousMining && StageDeepMeters < 300) TickRelay(dt);'
    $production = Build-RelayPilot main $game
    $control = Build-RelayPilot control $copy
    $env:DEEP_MINE_BATCH_PARTS = '1'
    $env:DEEP_MINE_MIX_MEALS = '1'
    $pending = @()
    $seeds = 1318,2165,611,34265,974316
    foreach ($seed in $seeds) {
        foreach ($mode in 'crew','join','control') {
            if ($pending.Count -ge $Jobs) {
                Complete-RelayTrial $pending[0]
                $pending = @($pending | Select-Object -Skip 1)
            }
            $id = "$seed-$mode"
            $folder = "$dir/$id"
            New-Item -ItemType Directory -Path $folder | Out-Null
            $dll = if ($mode -eq 'control') { $control } else { $production }
            $action = if ($mode -eq 'crew') { '--continuous-crew' } else { '--continuous-join' }
            $run = Start-RelayCheck $id $folder $inputs $dll $seed
            $opts = @{
                FilePath='dotnet'; ArgumentList=@(('"' + "$root/$dll" + '"'),('"' + "$root/$folder" + '"'),$seed,$action)
                WorkingDirectory=$root; PassThru=$true
                RedirectStandardOutput="$folder/runner.txt"; RedirectStandardError="$folder/err.txt"
            }
            if ($IsWindows) { $opts.WindowStyle = 'Hidden' }
            $process = Start-Process @opts
            $pending += [pscustomobject]@{ Process=$process; Id=$id; Run=$run; Mode=$mode; Seed=$seed }
            Write-Host "Started $id, PID $($process.Id)"
        }
    }
    foreach ($trial in $pending) { Complete-RelayTrial $trial }
    Assert-RelayPilot
    foreach ($seed in $seeds) {
        $first = Get-Content "$dir/$seed-join/depth.csv" -TotalCount 8
        $second = Get-Content "$dir/$seed-control/depth.csv" -TotalCount 8
        if (Compare-Object $first $second -SyncWindow 0) { throw "Different start through 300 m for $seed" }
        $co = @(Import-Csv "$dir/$seed-control/haul.csv" | Where-Object { [double]$_.depth -ge 300 })
        if ($co.Count -eq 0 -or [int]$co[-1].assistedHits -ne 0 -or $co[0].splices -ne $co[-1].splices -or
            $co[0].savedSeconds -ne $co[-1].savedSeconds -or (Import-Csv "$dir/$seed-control/relay.csv" | Where-Object event -eq 'arrive')) {
            throw "Control received shortcut assistance after 300 m for $seed"
        }
    }
    @{ status='passed'; total=15; failed=0; pilot=$policy; seeds=$seeds } | ConvertTo-Json | Set-Content "$dir/matrix.json"
    Write-Host "Verified 15 oil endings under $dir"
} finally {
    $env:DEEP_MINE_BATCH_PARTS = $oldBatch
    $env:DEEP_MINE_MIX_MEALS = $oldMeals
    Pop-Location
}
