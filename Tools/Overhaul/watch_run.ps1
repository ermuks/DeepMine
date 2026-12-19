# Live view of Unity queue runs: follows each run's unity.log and prints which test file is writing to the log,
# the elapsed time, and the result counts when the run ends. Read-only: it starts nothing and changes nothing.
param([string[]]$Names = @('final_edit_full', 'final_play', 'final_build'))
$runs = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../Logs/Overhaul_v5/runs'))
foreach ($name in $Names) {
    $dir = Join-Path $runs $name
    Write-Host "=== $name : waiting for the run to start ===" -ForegroundColor Cyan
    while (-not (Test-Path (Join-Path $dir 'unity.log'))) { Start-Sleep -Seconds 2 }
    $log = Join-Path $dir 'unity.log'
    $runner = Join-Path $dir 'runner.txt'
    $start = Get-Date
    $pos = 0L
    $current = ''
    $seen = 0
    $lastBeat = Get-Date
    $done = $false
    while (-not $done) {
        if ((Test-Path $runner) -and ((Get-Content $runner -Raw) -match 'exit=(-?\d+) seconds=(\d+)')) { $done = $true }
        try {
            $fs = [System.IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
            $fs.Position = $pos
            $sr = New-Object System.IO.StreamReader($fs)
            while ($null -ne ($line = $sr.ReadLine())) {
                if ($line -match 'Tests[/\\](EditMode|PlayMode)[/\\]([A-Za-z0-9_\.]+)\.cs') {
                    if ($Matches[2] -ne $current) {
                        $current = $Matches[2]
                        $seen++
                        Write-Host ("[{0,5:N0}s] {1,3}. {2}" -f ((Get-Date) - $start).TotalSeconds, $seen, $current)
                    }
                }
                elseif ($line -match 'error CS\d+|Build Finished|Building Player|Test run (completed|failed)|Saving results') {
                    Write-Host ("[{0,5:N0}s] {1}" -f ((Get-Date) - $start).TotalSeconds, $line.Trim()) -ForegroundColor Yellow
                }
            }
            $pos = $fs.Position
            $sr.Close()
        } catch { }
        if (((Get-Date) - $lastBeat).TotalSeconds -ge 30 -and -not $done) {
            Write-Host ("[{0,5:N0}s] ... running (log {1:N0} KB)" -f ((Get-Date) - $start).TotalSeconds, ($pos / 1KB)) -ForegroundColor DarkGray
            $lastBeat = Get-Date
        }
        if (-not $done) { Start-Sleep -Seconds 1 }
    }
    Write-Host (Get-Content $runner | Select-Object -Last 1) -ForegroundColor Cyan
    $xml = Join-Path $dir 'results.xml'
    if (Test-Path $xml) {
        [xml]$r = Get-Content $xml
        $t = $r.'test-run'
        Write-Host ("RESULT {0}: total {1}, passed {2}, failed {3}, inconclusive {4}, skipped {5}, {6:N0} s" -f $name, $t.total, $t.passed, $t.failed, $t.inconclusive, $t.skipped, [double]$t.duration) -ForegroundColor Green
        foreach ($c in $r.SelectNodes('//test-case[@result="Failed" or @result="Inconclusive"]')) {
            Write-Host ("  {0}: {1}" -f $c.result, $c.fullname) -ForegroundColor Red
        }
        Write-Host 'Slowest 5:'
        $cases = @($r.SelectNodes('//test-case')) | Sort-Object { [double]$_.duration } -Descending | Select-Object -First 5
        foreach ($c in $cases) { Write-Host ("  {0,6:N1} s  {1}" -f [double]$c.duration, $c.name) }
    }
}
Write-Host '=== all runs finished ===' -ForegroundColor Cyan
