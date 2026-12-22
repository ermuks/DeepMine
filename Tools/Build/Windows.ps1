# PowerShell 7 on Windows. Run from a clean checkout with Unity Hub's editor installed.
[CmdletBinding()]
param([switch]$Verify, [string]$Unity)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
# PixelGridTests compares sale-point atlas pixels with the source PNGs in the exported project.
$inputs = @('Assets','Packages','ProjectSettings','Tools/Audio','Tools/Build',
    'ArtSource/OfficeEyes/Frames','ArtSource/WorldPolish')
function Get-SourceRevision {
    $rev = git -C $root rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or $rev -notmatch '^[0-9a-f]{40}$') { throw 'No Git commit found.' }
    $dirty = git -C $root status --porcelain --untracked-files=all -- $inputs
    if ($LASTEXITCODE -ne 0 -or $dirty) { throw "Commit build inputs first. $dirty" }
    return $rev
}
function Invoke-GameProcess([string]$Path, [string]$Arguments, [string]$Log) {
    $argsLine = $Arguments + ' -logFile "' + $Log + '"'
    $process = Start-Process -FilePath $Path -ArgumentList $argsLine -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "$Path exited with $($process.ExitCode). See $Log" }
}
$revision = Get-SourceRevision
$version = ((Get-Content "$root/ProjectSettings/ProjectVersion.txt" -TotalCount 1) -split ' ')[1]
if (!$Unity) { $Unity = "$env:ProgramFiles/Unity/Hub/Editor/$version/Editor/Unity.exe" }
if (!(Test-Path -LiteralPath $Unity -PathType Leaf)) { throw "Missing Unity $version at $Unity" }

$id = [guid]::NewGuid().ToString('N')
$temp = (Get-Item -LiteralPath ([IO.Path]::GetTempPath())).FullName.TrimEnd('\')
$work = Join-Path $temp "DeepMine-$id"
$project = "$work/Project"
$val = "$root/Validation/Integrated/$($revision.Substring(0,12))"
$stage = "$root/Builds/Stage-$id"
$target = "$root/Builds/Windows"
New-Item -ItemType Directory -Path $project,$stage | Out-Null
New-Item -ItemType Directory -Path $val -Force | Out-Null
Write-Host "Building $revision from $project. Logs in $val"
try {
    git -C $root archive --format=tar "--output=$work/source.tar" $revision -- $inputs
    if ($LASTEXITCODE -ne 0) { throw 'Cannot export build inputs.' }
    tar.exe -xf "$work/source.tar" -C $project
    if ($LASTEXITCODE -ne 0) { throw 'Cannot extract build inputs.' }
    $editor = '-batchmode -nographics -projectPath "' + $project + '"'
    $build = $editor + ' -executeMethod DeepMine.EditorTools.DeepMineBuild.BuildWindowsBatch -dmBuildOut "' + $stage + '/DeepMine.exe"'
    Invoke-GameProcess $Unity $build "$val/build.log"
    if (!(Select-String -LiteralPath "$val/build.log" -SimpleMatch '[DeepMine] Build result: Succeeded' -Quiet)) {
        throw 'Missing successful Unity build report.'
    }

    # Check the actual serialized player assets as well as the source tree.
    $data = "$stage/DeepMine_Data"
    $eyes = Get-ChildItem -LiteralPath "$project/ArtSource/OfficeEyes/Frames" -File -Filter '*.png'
    if ($eyes.Count -ne 18) { throw 'Missing office eye frames' }
    foreach ($frame in $eyes) {
        $packed = Join-Path "$data/StreamingAssets/OfficeEyes/Frames" $frame.Name
        if ((Get-FileHash -LiteralPath $packed).Hash -ne (Get-FileHash -LiteralPath $frame.FullName).Hash) {
            throw "Wrong office PNG: $($frame.Name)"
        }
    }
    $source = "$project/Assets/DeepMinePrototype"
    $text = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes("$data/sharedassets0.assets")).Replace([string][char]13, '')
    $tables = Get-ChildItem -LiteralPath "$source/Data" -File -Filter '*.json'
    foreach ($file in $tables) {
        $expected = [IO.File]::ReadAllText($file.FullName).Replace([string][char]13, '').Trim()
        if (!$text.Contains($expected)) { throw "Missing or outdated table $($file.Name)" }
    }
    $resources = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$data/resources.assets"))
    $clips = Get-ChildItem -LiteralPath "$source/Resources/MineSound","$source/Resources/FirstOil","$source/Resources/ShiftSound" -File -Filter '*.wav'
    foreach ($clip in $clips) {
        if (!$resources.Contains($clip.BaseName)) { throw "Missing clip $($clip.Name)" }
    }
    if (!$tables -or !$clips) { throw 'Missing game data or sound bank.' }
    Write-Host "Checked $($tables.Count) tables and $($clips.Count) audio clip names."
    if ($Verify) {
        $tests = 'AiJumpRouteTests;AudioBankTests;CeilingDropTests;ControlSchemeTests;DigCommandTests;FrameEverywhereTests;GoalFieldTests;HierarchyTests;JumpPhysicsTests;JumpRouteCostTests;MovementMotorTests;NavigationTests;PlayerCommandTests;PortraitTests;RecruitTierTests;RouteReuseTests;SkillWebTests;StageDigAimTests;StageMovementSpeedTests;StageRulesTests;UiBPanelTests;UiCDeviceSettingsTests;UiCSystemPanelTests;UiCTutorialTests'
        $tests += ';MiningPoseTests;RenderViewTests;PixelGridTests;FollowLockTests;OcclusionWiringTests;FollowCameraTests'
        $tests += ';StageCrewDigTests;WorkerSearchTests;WorkerRecoveryTests'
        $tests += ';WorkShiftTests;BathhouseTests;OreMarketTests'
        $tests += ';PlayerHaulTests;PlayerHaulRouteTests;SoloStartTests;ContinuousJoinTests;ContinuousMineTests;CrewCadenceTests;ExpressRouteTests;RelayTests;PlayerTrainingTests;InstantRevenueTests;MagmaTests;VeinIncomeTests'
        $testArgs = $editor + ' -runTests -testPlatform EditMode -testFilter "' + $tests + '" -testResults "' + $val + '/EditMode.xml"'
        Invoke-GameProcess $Unity $testArgs "$val/editor.log"
        $result = ([xml](Get-Content -Raw -LiteralPath "$val/EditMode.xml")).'test-run'
        if ($result.result -ne 'Passed' -or [int]$result.passed -lt 1) { throw 'Check EditMode.xml' }
        $calendar = $result.SelectNodes(".//test-case[contains(@fullname,'.WorkShiftTests.') and @result='Passed']")
        if ($calendar.Count -lt 11) { throw 'Missing work shift or legacy save coverage in EditMode.xml' }
        $haulCases = @{ SoloStartTests = 4; PlayerHaulTests = 13; PlayerHaulRouteTests = 6 }
        foreach ($suite in $haulCases.Keys) {
            $passed = $result.SelectNodes(".//test-case[@classname='DeepMine.Tests.$suite' and @result='Passed']")
            if ($passed.Count -lt $haulCases[$suite]) { throw "Missing $suite coverage in EditMode.xml" }
        }
        Write-Host "Passed $($result.passed) edit mode tests."
        $motion = 'CameraStaysOnTheGridWhileTheWalkingMinerMovesThroughFractionalPixels;SwingMovesTheSamePickSpriteThroughFractionalAngles'
        $motionArgs = $editor + ' -runTests -testPlatform PlayMode -testFilter "' + $motion + '" -testResults "' + $val + '/Motion.xml"'
        Invoke-GameProcess $Unity $motionArgs "$val/motion.log"
        $motionResult = ([xml](Get-Content -Raw -LiteralPath "$val/Motion.xml")).'test-run'
        if ($motionResult.result -ne 'Passed' -or [int]$motionResult.passed -ne 2) { throw 'Check Motion.xml' }
        Write-Host 'Passed both play mode motion tests.'
        $shift = '-batchmode -projectPath "' + $project + '" -dmOffscreen 1600x900 -dmNoMenu -dmNewGame -dmTimedShifts'
        $shift += ' -dmSaveDir "' + $work + '/ShiftSave" -dmLobbyFrames "' + $val + '/Shift"'
        $shift += ' -runTests -testPlatform PlayMode -testFilter "WorkShiftPlayTests;PlayerHaulPlayTests;HudValuePlayTests" -testResults "' + $val + '/WorkShift.xml"'
        Invoke-GameProcess $Unity $shift "$val/shift.log"
        $shiftResult = ([xml](Get-Content -Raw -LiteralPath "$val/WorkShift.xml")).'test-run'
        if ($shiftResult.result -ne 'Passed' -or [int]$shiftResult.passed -lt 7) { throw 'Check WorkShift.xml' }
        Write-Host "Passed $($shiftResult.passed) shift and cargo UI tests."
        $play = '-batchmode -dmOffscreen 1600x900 -dmNewGame -dmNoMenu -dmPixelReview -dmShaftReview -dmSoundReview -dmMaterialReview'
        $play += ' -dmChangeShots "' + $val + '" -dmSaveDir "' + $work + '/Save"'
        Invoke-GameProcess "$stage/DeepMine.exe" $play "$val/player.log"
        if (!(Select-String -LiteralPath "$val/change_shots.txt" -Pattern '^Result: [1-9]\d* passed, 0 failed\.' -Quiet)) {
            throw 'Check change_shots.txt'
        }
        if (Select-String -LiteralPath "$val/player.log" -SimpleMatch 'Missing/unreadable terrain texture' -Quiet) {
            throw 'Player used fallback terrain textures. See player.log'
        }
        node "$project/Tools/Audio/check.cjs" $val | Set-Content "$val/levels.json"
        if ($LASTEXITCODE -ne 0) { throw 'Check levels.json' }
        node "$project/Tools/Audio/check-mining.cjs" "$source/Resources/MineSound" --check | Set-Content "$val/frequencies.txt"
        if ($LASTEXITCODE -ne 0) { throw 'Check frequencies.txt' }
        node "$project/Tools/Audio/check-ui.cjs" | Set-Content "$val/ui.csv"
        if ($LASTEXITCODE -ne 0) { throw 'Check ui.csv' }
    }

    New-Item -ItemType Directory -Path "$stage/Licenses" | Out-Null
    Copy-Item -LiteralPath "$source/Resources/PixelFonts/Attribution.txt","$source/Resources/PixelFonts/ofl.md" -Destination "$stage/Licenses"
    Copy-Item -LiteralPath "$project/Tools/Audio/Credits.txt" -Destination "$stage/Licenses/Audio.txt"
    Copy-Item -LiteralPath "$project/Tools/Audio/VSCO/LICENSE.txt" -Destination "$stage/Licenses/VSCO-CC0.txt"
    $revision | Set-Content -LiteralPath "$stage/REVISION.txt" -Encoding ascii
    if ((Get-SourceRevision) -ne $revision) { throw 'Sources changed during the build. Rebuild from the latest commit.' }
    $debug = Get-Item -LiteralPath "$stage/Deep Mine_BurstDebugInformation_DoNotShip" -ErrorAction SilentlyContinue
    if ($debug -and !$debug.LinkType -and $debug.Parent.FullName -eq (Resolve-Path -LiteralPath $stage).Path) {
        Move-Item -LiteralPath $debug.FullName -Destination "$val/Symbols-$id"
    }
    $buildRoot = Get-Item -LiteralPath "$root/Builds"
    if ($buildRoot.LinkType -or $buildRoot.Parent.FullName -ne $root) { throw 'Unexpected build path.' }
    $previous = $null
    if (Test-Path -LiteralPath $target) {
        $old = Get-Item -LiteralPath $target
        if ($old.LinkType -or $old.FullName -ne (Join-Path $buildRoot.FullName 'Windows') -or
            !(Test-Path -LiteralPath "$target/REVISION.txt")) { throw "Unmanaged build at $target" }
        $previous = "$root/Builds/Previous-$id"
        Move-Item -LiteralPath $old.FullName -Destination $previous
    }
    try {
        $ready = Get-Item -LiteralPath $stage
        if ($ready.LinkType -or $ready.FullName -ne (Join-Path $buildRoot.FullName "Stage-$id")) { throw 'Unexpected staging path.' }
        Move-Item -LiteralPath $ready.FullName -Destination $target
    } catch {
        if ($previous -and !(Test-Path -LiteralPath $target)) {
            $restore = Get-Item -LiteralPath $previous
            if (!$restore.LinkType -and $restore.FullName -eq (Join-Path $buildRoot.FullName "Previous-$id")) {
                Move-Item -LiteralPath $restore.FullName -Destination $target
            }
        }
        throw
    }
    Write-Host "Ready $target/DeepMine.exe ($revision)"
} finally {
    $tmpDir = Get-Item -LiteralPath $work
    if (!$tmpDir.LinkType -and $tmpDir.Parent.FullName -eq $temp -and $tmpDir.Name -eq "DeepMine-$id") {
        Remove-Item -LiteralPath $tmpDir.FullName -Recurse -Force
    }
}
