# Central Unity runner for the Overhaul v5 work: one Unity process at a time, BelowNormal priority,
# timeout, and a real-save guard (hashes of the user's LocalLow saves must not change).
# Usage:
#   powershell -File Tools/Overhaul/unity_run.ps1 -Name editmode_baseline -Mode editmode
#   powershell -File Tools/Overhaul/unity_run.ps1 -Name playmode1 -Mode playmode
#   powershell -File Tools/Overhaul/unity_run.ps1 -Name build1 -Mode method -Method DeepMine.EditorTools.X.Y
#   powershell -File Tools/Overhaul/unity_run.ps1 -Name player1 -Mode player -Exe <path> -PlayerArgs "..."
param(
    [Parameter(Mandatory = $true)][string]$Name,
    [Parameter(Mandatory = $true)][ValidateSet('editmode', 'playmode', 'method', 'compile', 'player')][string]$Mode,
    [string]$Method = '',
    [string]$Filter = '',
    [string]$Exe = '',
    [string]$PlayerArgs = '',
    [string]$ExtraArgs = '',
    [int]$TimeoutMinutes = 40,
    [switch]$NoGraphics,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$version = ((Get-Content -LiteralPath "$project/ProjectSettings/ProjectVersion.txt" -TotalCount 1) -split ' ')[1]
$unity = if ($env:DEEP_MINE_UNITY) { $env:DEEP_MINE_UNITY } else { "$env:ProgramFiles/Unity/Hub/Editor/$version/Editor/Unity.exe" }
$outDir = Join-Path $project "Logs\Overhaul_v5\runs\$Name"
New-Item -ItemType Directory -Force $outDir | Out-Null
$saveDir = "$env:USERPROFILE\AppData\LocalLow\DeepMinePrototype\Deep Mine\saves"
$regKey = 'HKCU\Software\DeepMinePrototype\Deep Mine'
function Get-SaveHashes {
    $r = @{}
    if (Test-Path $saveDir) {
        Get-ChildItem $saveDir -File -Recurse | ForEach-Object { $r[$_.FullName] = (Get-FileHash $_.FullName -Algorithm SHA256).Hash }
    }
    return $r
}
# Refuse to run when another Unity editor or our own previous run holds the project.
$lock = Join-Path $project 'Temp\UnityLockfile'
# Only a Unity that has THIS project open blocks a run: an editor the user keeps open on another project is left alone
# and does not stop the queue (it did for 80 minutes on 12-05).
$projKey = $project.Replace('\', '/').ToLowerInvariant()
$busy = @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -and ($_.CommandLine.Replace('\', '/').ToLowerInvariant().Contains($projKey)) } | ForEach-Object { [pscustomobject]@{ Id = $_.ProcessId } })
if ($busy.Count -eq 0) { $busy = $null }
if ($Mode -ne 'player' -and $busy) {
    "BLOCKED: a Unity process is already running (pids: $($busy.Id -join ','))." | Tee-Object -FilePath "$outDir\runner.txt"
    exit 3
}
if ($Mode -ne 'player' -and (Test-Path $lock)) {
    try {
        $fs = [System.IO.File]::Open($lock, 'Open', 'ReadWrite', 'None'); $fs.Close()
    } catch {
        "BLOCKED: project lock is held by another process." | Tee-Object -FilePath "$outDir\runner.txt"
        exit 3
    }
}
# Player runs must stay windowless and point their saves away from the real LocalLow folder.
if ($Mode -eq 'player') {
    if ($PlayerArgs -notmatch '-batchmode') {
        "BLOCKED: player runs need -batchmode (no window, no focus)." | Tee-Object -FilePath "$outDir\runner.txt"
        exit 4
    }
    if ($PlayerArgs -notmatch '-dmSaveDir\s+(?:"([^"]*)"|(\S+))') {
        "BLOCKED: player runs need -dmSaveDir <isolated folder>." | Tee-Object -FilePath "$outDir\runner.txt"
        exit 4
    }
    $sd = if ($Matches[1]) { $Matches[1] } else { $Matches[2] }
    # The game takes the value as it is: only an absolute, space-free folder inside the run logs or the temp folder is
    # accepted (a truncated 'D:\Unity', a literal '%TEMP%' or a relative path would create folders elsewhere).
    $allowedRoots = @((Join-Path $project 'Logs\Overhaul_v5\runs'), [System.IO.Path]::GetFullPath($env:TEMP))
    $inRoot = $false
    if ($sd -notmatch '[%\s]' -and [System.IO.Path]::IsPathRooted($sd) -and $sd -notmatch 'LocalLow') {
        $full = [System.IO.Path]::GetFullPath($sd)
        foreach ($r in $allowedRoots) { if ($full.StartsWith($r.TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase)) { $inRoot = $true } }
    }
    if (-not $inRoot) {
        "BLOCKED: -dmSaveDir '$sd' must be an absolute folder without spaces or % inside $($allowedRoots -join ' or ')." | Tee-Object -FilePath "$outDir\runner.txt"
        exit 4
    }
    if ($Exe -match '\\Builds\\(Windows|Baseline)\\') {
        "NOTE: running a baseline build (read-only use)." | Add-Content "$outDir\runner.txt"
    }
}
if ($DryRun) {
    "DRYRUN OK: checks passed, nothing started." | Tee-Object -FilePath "$outDir\runner.txt"
    exit 0
}
# One pristine copy of the real saves, made before the first run and never overwritten.
$pristine = Join-Path $project 'Logs\Overhaul_v5\realsave_pristine'
if ((Test-Path $saveDir) -and -not (Test-Path $pristine)) {
    New-Item -ItemType Directory -Force $pristine | Out-Null
    Copy-Item (Join-Path $saveDir '*') $pristine -Recurse
}
$before = Get-SaveHashes
# Other files Unity itself writes under the game's LocalLow folder (Test Framework TestResults.xml, editor
# analytics) are copied first and put back after the run, so the folder ends exactly as it was.
$gameRoot = Split-Path $saveDir -Parent
$sideCopy = Join-Path $outDir 'locallow_side_before'
$sideFiles = @()
# Two lanes run side by side (editor tests and player captures). Each guard belongs to the lane that can write the
# thing: only editor runs write LocalLow side files (0 of 263 player runs did), only player runs write the prefs key.
$laneLock = Join-Path $project 'Logs\Overhaul_v5\runs\.player.lock'
function Test-PlayerLaneBusy {
    if (-not (Test-Path $laneLock)) { return $false }
    try { $h = [System.IO.File]::Open($laneLock, 'Open', 'ReadWrite', 'None'); $h.Close(); return $false } catch { return $true }
}
$playerBusyAtStart = $false
if ($Mode -ne 'player') { $playerBusyAtStart = Test-PlayerLaneBusy }
if ($Mode -ne 'player' -and (Test-Path $gameRoot)) {
    $sideFiles = Get-ChildItem $gameRoot -Recurse -File | Where-Object { $_.FullName -notlike "$saveDir*" }
    foreach ($f in $sideFiles) {
        $rel = $f.FullName.Substring($gameRoot.Length + 1)
        $dst = Join-Path $sideCopy $rel
        New-Item -ItemType Directory -Force (Split-Path $dst -Parent) | Out-Null
        Copy-Item $f.FullName $dst -Force
    }
}
$regBackup = Join-Path $outDir 'prefs_before.reg'
$prefsPath = 'HKCU:\Software\DeepMinePrototype\Deep Mine'
$hadPrefs = Test-Path -LiteralPath $prefsPath
if ($hadPrefs) {
    & reg.exe export $regKey $regBackup /y | Out-Null
    if ($LASTEXITCODE) { throw 'Cannot snapshot existing player preferences.' }
}
$log = Join-Path $outDir 'unity.log'
switch ($Mode) {
    'editmode' { $uargs = @('-batchmode', '-nographics', '-projectPath', "`"$project`"", '-runTests', '-testPlatform', 'EditMode', '-testResults', "`"$outDir\results.xml`"", '-logFile', "`"$log`"") }
    'playmode' { $uargs = @('-batchmode', '-projectPath', "`"$project`"", '-runTests', '-testPlatform', 'PlayMode', '-testResults', "`"$outDir\results.xml`"", '-logFile', "`"$log`"") ; if ($NoGraphics) { $uargs = @('-nographics') + $uargs } }
    'method' { $uargs = @('-batchmode', '-quit', '-projectPath', "`"$project`"", '-executeMethod', $Method, '-logFile', "`"$log`"") ; if ($NoGraphics) { $uargs = @('-nographics') + $uargs } }
    'compile' { $uargs = @('-batchmode', '-nographics', '-quit', '-projectPath', "`"$project`"", '-logFile', "`"$log`"") }
    'player' { $uargs = @($PlayerArgs, '-logFile', "`"$log`"") }
}
if ($Filter -ne '' -and ($Mode -eq 'editmode' -or $Mode -eq 'playmode')) { $uargs += @('-testFilter', "`"$Filter`"") }
if ($ExtraArgs -ne '' -and $Mode -ne 'player') { $uargs += @($ExtraArgs) }
$exePath = $unity
if ($Mode -eq 'player') { $exePath = $Exe }
$start = Get-Date
# Started inside the run folder, so a relative path the process writes stays there.
$p = Start-Process -FilePath $exePath -ArgumentList ($uargs -join ' ') -PassThru -WindowStyle Hidden -WorkingDirectory $outDir
try { $p.PriorityClass = 'BelowNormal' } catch { }
"started pid=$($p.Id) at $start args=$($uargs -join ' ')" | Set-Content "$outDir\runner.txt"
$ok = $p.WaitForExit($TimeoutMinutes * 60 * 1000)
if (-not $ok) {
    "TIMEOUT after $TimeoutMinutes min; killing our pid $($p.Id)" | Add-Content "$outDir\runner.txt"
    Stop-Process -Id $p.Id -Force
}
$p.WaitForExit()
$code = $p.ExitCode
$after = Get-SaveHashes
$changed = @()
foreach ($k in $before.Keys) { if ($after[$k] -ne $before[$k]) { $changed += $k } }
foreach ($k in $after.Keys) { if (-not $before.ContainsKey($k)) { $changed += "$k(new)" } }
# Restore PlayerPrefs (window size etc.) the run may have changed.
$regAfter = Join-Path $outDir 'prefs_after.reg'
$hasPrefs = Test-Path -LiteralPath $prefsPath
$diff = $hadPrefs -and !$hasPrefs
if ($hadPrefs -and $hasPrefs) {
    & reg.exe export $regKey $regAfter /y | Out-Null
    if ($LASTEXITCODE) { throw 'Cannot inspect player preferences after the run.' }
    $diff = Compare-Object (Get-Content $regBackup) (Get-Content $regAfter)
}
# An editor run leaves the prefs alone while a player run is (or was at its start) active: that run restores them itself.
if ($Mode -ne 'player' -and ($playerBusyAtStart -or (Test-PlayerLaneBusy))) { $regNote = 'prefs left to the player lane' }
elseif ($diff) {
    & reg.exe import $regBackup | Out-Null
    if ($LASTEXITCODE) { throw "Cannot restore player preferences from $regBackup" }
    $regNote = 'prefs changed by run -> restored'
} elseif (!$hadPrefs -and $hasPrefs) { $regNote = 'new prefs left in place' }
else { $regNote = 'prefs unchanged' }
$sideNote = 'locallow side files unchanged'
$restored = @()
foreach ($f in $sideFiles) {
    $rel = $f.FullName.Substring($gameRoot.Length + 1)
    $src = Join-Path $sideCopy $rel
    if ((Get-FileHash $src).Hash -ne (Get-FileHash $f.FullName).Hash) {
        Copy-Item $src $f.FullName -Force
        (Get-Item $f.FullName).LastWriteTime = (Get-Item $src).LastWriteTime
        $restored += $rel
    }
}
$newSide = @()
if ($Mode -ne 'player' -and (Test-Path $gameRoot)) {
    foreach ($f in (Get-ChildItem $gameRoot -Recurse -File | Where-Object { $_.FullName -notlike "$saveDir*" })) {
        $rel = $f.FullName.Substring($gameRoot.Length + 1)
        if (-not (Test-Path (Join-Path $sideCopy $rel))) { $newSide += $rel }
    }
}
if ($restored.Count -gt 0) { $sideNote = "locallow side files restored: $($restored -join ',')" }
if ($newSide.Count -gt 0) { $sideNote += " NEW(left in place): $($newSide -join ',')" }
$regNote = "$regNote; $sideNote"
$dur = [int]((Get-Date) - $start).TotalSeconds
"exit=$code seconds=$dur realSaveChanged=$($changed -join ',') $regNote" | Add-Content "$outDir\runner.txt"
if (Test-Path "$outDir\results.xml") {
    $x = [xml](Get-Content "$outDir\results.xml")
    $r = $x.'test-run'
    "tests total=$($r.total) passed=$($r.passed) failed=$($r.failed) skipped=$($r.skipped) inconclusive=$($r.inconclusive) result=$($r.result)" | Add-Content "$outDir\runner.txt"
}
Get-Content "$outDir\runner.txt"
if ($changed.Count -gt 0) { exit 9 }
exit $code
