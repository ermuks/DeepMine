# Waits its turn, then runs unity_run.ps1 with the same arguments: one Unity editor or player at a time across every
# agent working in parallel. The turn is an exclusive lock on Logs\Overhaul_v5\runs\.runner.lock, released when the
# run ends (also when this script fails). Gives up with exit 5 after -WaitMinutes.
# Usage (same parameters as unity_run.ps1, plus -WaitMinutes):
#   & ./Tools/Overhaul/unity_queue.ps1 -Name wp2a_edit -Mode editmode -Filter ProgressionTests
# Fault injection (the only safe way: the swap happens while this process holds the lock, so no other agent's Unity run
# can compile the faulty source): -FaultTarget <file under Assets> -FaultSource <edited copy>. The original is restored
# byte-identically after the run and its SHA-256 is checked; a failed restore exits 8 and prints the backup path.
param(
    [Parameter(Mandatory = $true)][string]$Name,
    [Parameter(Mandatory = $true)][ValidateSet('editmode', 'playmode', 'method', 'compile', 'player')][string]$Mode,
    [string]$Method = '',
    [string]$Filter = '',
    [string]$Exe = '',
    [string]$PlayerArgs = '',
    [string]$ExtraArgs = '',
    [int]$TimeoutMinutes = 40,
    [int]$WaitMinutes = 90,
    [switch]$NoGraphics,
    [switch]$DryRun,
    [string]$FaultTarget = '',
    [string]$FaultSource = '',
    [switch]$Exclusive,
    [switch]$Reuse
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$runs = Join-Path $project 'Logs/Overhaul_v5/runs'
New-Item -ItemType Directory -Force $runs | Out-Null
# Two lanes: editor runs (tests, builds, compile) take .runner.lock, player runs take .player.lock, so one editor and
# one player can run at the same time. -Exclusive (timing measurements, fault injection) takes both.
$editorLock = Join-Path $runs '.runner.lock'
$playerLock = Join-Path $runs '.player.lock'
$deadline = (Get-Date).AddMinutes($WaitMinutes)
if ($FaultTarget -ne '') { $Exclusive = $true }
# -Reuse: an editmode/playmode/compile run with the same mode, filter and arguments, made after the last change under
# Assets, Packages and ProjectSettings, is answered from that earlier run instead of starting Unity again.
$reuseKey = ''
if ($Reuse -and $FaultTarget -eq '' -and ($Mode -eq 'editmode' -or $Mode -eq 'playmode' -or $Mode -eq 'compile')) {
    $newest = [datetime]::MinValue
    foreach ($d in @('Assets', 'Packages', 'ProjectSettings')) {
        foreach ($f in [System.IO.Directory]::EnumerateFiles((Join-Path $project $d), '*', 'AllDirectories')) {
            $t = [System.IO.File]::GetLastWriteTimeUtc($f)
            if ($t -gt $newest) { $newest = $t }
        }
    }
    $reuseKey = "$Mode|$Filter|$ExtraArgs|$NoGraphics"
    $index = Join-Path $runs '.reuse_index.txt'
    if (Test-Path $index) {
        $hit = $null
        foreach ($line in [System.IO.File]::ReadAllLines($index)) {
            $c = $line.Split("`t")
            if ($c.Length -eq 4 -and $c[0] -eq $reuseKey -and [datetime]::Parse($c[1]).ToUniversalTime() -ge $newest) { $hit = $c }
        }
        if ($null -ne $hit -and (Test-Path (Join-Path $runs "$($hit[2])\runner.txt"))) {
            "REUSED: run '$($hit[2])' has the same request and no source file changed since (its results: $runs\$($hit[2]))." | Write-Output
            Get-Content (Join-Path $runs "$($hit[2])\runner.txt") | Select-Object -Last 4 | Write-Output
            exit [int]$hit[3]
        }
    }
}
function Wait-Lock([string]$path) {
    $h = $null
    while ($null -eq $h) {
        try {
            $h = [System.IO.File]::Open($path, 'OpenOrCreate', 'ReadWrite', 'None')
        } catch {
            if ((Get-Date) -gt $deadline) {
                "BLOCKED: waited $WaitMinutes min for the Unity runner lock." | Write-Output
                exit 5
            }
            Start-Sleep -Seconds 5
        }
    }
    return $h
}
$fs2 = $null
if ($Exclusive) {
    $fs = Wait-Lock $editorLock
    $fs2 = Wait-Lock $playerLock
} elseif ($Mode -eq 'player') {
    $fs = Wait-Lock $playerLock
} else {
    $fs = Wait-Lock $editorLock
}
$startedUtc = (Get-Date).ToUniversalTime()
$faultBackup = ''
$faultHash = ''
$code = 1
try {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes("$Name $(Get-Date -Format o)")
    $fs.SetLength(0)
    $fs.Write($bytes, 0, $bytes.Length)
    $fs.Flush()
    $p = @{ Name = $Name; Mode = $Mode; Method = $Method; Filter = $Filter; Exe = $Exe; PlayerArgs = $PlayerArgs; ExtraArgs = $ExtraArgs; TimeoutMinutes = $TimeoutMinutes }
    if ($NoGraphics) { $p['NoGraphics'] = $true }
    if ($DryRun) { $p['DryRun'] = $true }
    $blocked = $false
    if ($FaultTarget -ne '') {
        $root = [IO.Path]::GetFullPath((Join-Path $project 'Assets')) + '\'
        $full = [IO.Path]::GetFullPath($FaultTarget)
        if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path -LiteralPath $full) -or -not (Test-Path -LiteralPath $FaultSource)) {
            "BLOCKED: -FaultTarget must be an existing file under Assets and -FaultSource must exist." | Write-Output
            $blocked = $true
        } else {
            $faultHash = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
            $faultBackup = Join-Path ([IO.Path]::GetFullPath($env:TEMP)) ('dm_fault_' + $Name + '_' + [IO.Path]::GetFileName($full))
            Copy-Item -LiteralPath $full -Destination $faultBackup -Force
            $FaultTarget = $full
            Copy-Item -LiteralPath $FaultSource -Destination $full -Force
            "FAULT: swapped $full (original sha256 $faultHash, backup $faultBackup)" | Write-Output
        }
    }
    if ($blocked) {
        $code = 4
    } else {
        & (Join-Path $PSScriptRoot 'unity_run.ps1') @p
        $code = $LASTEXITCODE
    }
} finally {
    if ($faultBackup -ne '') {
        Copy-Item -LiteralPath $faultBackup -Destination $FaultTarget -Force
        $after = (Get-FileHash -LiteralPath $FaultTarget -Algorithm SHA256).Hash
        if ($after -ne $faultHash) {
            "RESTORE FAILED: $FaultTarget sha256 $after differs from $faultHash; original kept at $faultBackup" | Write-Output
            $code = 8
        } else {
            Remove-Item -LiteralPath $faultBackup -Force
            "FAULT: restored $FaultTarget (sha256 verified $after)" | Write-Output
        }
    }
    $fs.Close()
    if ($null -ne $fs2) { $fs2.Close() }
}
if ($reuseKey -ne '' -and -not $DryRun -and ($code -eq 0 -or $code -eq 2)) {
    Add-Content -LiteralPath (Join-Path $runs '.reuse_index.txt') -Value ("$reuseKey`t" + $startedUtc.ToString('o') + "`t$Name`t$code")
}
$runner = Join-Path $runs "$Name\runner.txt"
if (Test-Path $runner) { Get-Content $runner | Select-Object -Last 4 | Write-Output }
exit $code
