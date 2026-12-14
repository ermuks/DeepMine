# Deep Mine - input check with real operating-system input.
#
#   powershell -ExecutionPolicy Bypass -File Tools\InputCheck\os_input_check.ps1
#
# Starts the built game in a window (new mine in a scratch folder, never the real save), then moves the real mouse
# pointer and presses real mouse buttons and keys through Windows (SendInput). The game runs as it does for a
# player; it only writes what it did with the input (probe.log) and where things are on screen (state.txt).
# The script reads those two files to aim and to judge. Result: Logs\InputCheck\os_input_check.txt
#
# It takes the mouse and keyboard for about a minute. Do not touch them meanwhile. If another window comes to the
# front the script stops sending at once.
param(
    [string]$Exe = "",
    [string]$OutDir = "",
    [int]$Width = 1600,
    [int]$Height = 900
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ($Exe -eq "") { $Exe = Join-Path $root "Builds\Windows\DeepMine.exe" }
if ($OutDir -eq "") { $OutDir = Join-Path $root "Logs\InputCheck" }
if (-not (Test-Path $Exe)) { Write-Output "Game not found: $Exe"; exit 2 }
New-Item -ItemType Directory -Force $OutDir | Out-Null
$saveDir = Join-Path $OutDir "save"
foreach ($f in @("state.txt", "state.tmp", "probe.log", "os_input_check.txt")) {
    $p = Join-Path $OutDir $f
    if (Test-Path $p) { Remove-Item $p -Force -Confirm:$false }
}

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class OsInput
{
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);

    public static void Move(int x, int y)
    {
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
        INPUT[] a = new INPUT[1];
        a[0].type = 0;
        a[0].u.mi.dx = (int)Math.Round((x - vx) * 65535.0 / Math.Max(1, vw - 1));
        a[0].u.mi.dy = (int)Math.Round((y - vy) * 65535.0 / Math.Max(1, vh - 1));
        a[0].u.mi.dwFlags = 0x0001 | 0x8000 | 0x4000;
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void Button(bool right, bool down)
    {
        INPUT[] a = new INPUT[1];
        a[0].type = 0;
        a[0].u.mi.dwFlags = right ? (down ? 0x0008u : 0x0010u) : (down ? 0x0002u : 0x0004u);
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void Key(ushort vk, bool down)
    {
        INPUT[] a = new INPUT[1];
        a[0].type = 1;
        a[0].u.ki.wVk = vk;
        a[0].u.ki.wScan = (ushort)MapVirtualKey(vk, 0);
        a[0].u.ki.dwFlags = down ? 0u : 2u;
        SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
    }
}
"@
[OsInput]::SetProcessDPIAware() | Out-Null

$log = New-Object System.Collections.Generic.List[string]
$script:passed = 0
$script:failed = 0
$script:aborted = $false
function Say([string]$s) { $log.Add($s); Write-Output $s }
function Check([string]$name, [bool]$ok, [string]$detail = "") {
    if ($ok) { $script:passed++ } else { $script:failed++ }
    $line = $(if ($ok) { "PASS  " } else { "FAIL  " }) + $name
    if ($detail -ne "") { $line += "   [" + $detail + "]" }
    Say $line
}
function Read-State {
    $path = Join-Path $OutDir "state.txt"
    for ($i = 0; $i -lt 40; $i++) {
        try {
            $h = @{}
            foreach ($l in [System.IO.File]::ReadAllLines($path)) {
                $k = $l.IndexOf("=")
                if ($k -gt 0) { $h[$l.Substring(0, $k)] = $l.Substring($k + 1) }
            }
            if ($h.ContainsKey("frame")) { return $h }
        } catch { }
        Start-Sleep -Milliseconds 100
    }
    throw "state.txt not readable"
}
function Fresh-State {
    # A state written after everything sent so far has been handled.
    $before = [int](Read-State)["frame"]
    for ($i = 0; $i -lt 30; $i++) {
        Start-Sleep -Milliseconds 150
        $s = Read-State
        if ([int]$s["frame"] -gt $before + 5) { return $s }
    }
    return Read-State
}
function Probe-Count([string]$name) {
    $path = Join-Path $OutDir "probe.log"
    if (-not (Test-Path $path)) { return 0 }
    $n = 0
    try {
        $fs = New-Object System.IO.FileStream($path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        $sr = New-Object System.IO.StreamReader($fs)
        while (-not $sr.EndOfStream) {
            $l = $sr.ReadLine()
            $body = $l.Substring($l.LastIndexOf("`t") + 1)
            if ($body -eq $name -or $body.StartsWith($name + " ")) { $n++ }
        }
        $sr.Dispose(); $fs.Dispose()
    } catch { }
    return $n
}
function In-Front { return [OsInput]::GetForegroundWindow() -eq $script:hwnd }
function Bring-Front {
    # Windows only lets a process take the foreground right after input of its own: an Alt tap is the usual way.
    for ($i = 0; $i -lt 6; $i++) {
        if (In-Front) { return $true }
        [OsInput]::Key(0x12, $true); [OsInput]::Key(0x12, $false)
        [OsInput]::ShowWindow($script:hwnd, 9) | Out-Null
        [OsInput]::SetForegroundWindow($script:hwnd) | Out-Null
        Start-Sleep -Milliseconds 400
    }
    return (In-Front)
}
function Guard {
    if ($script:aborted) { throw "stopped" }
    if (In-Front) { return $true }
    $script:aborted = $true
    Say "STOPPED: another window came to the front; nothing more was sent."
    throw "stopped"
}
function Screen-Point([string]$xy) {
    $parts = $xy.Split(",")
    $pt = New-Object OsInput+POINT
    $pt.X = 0; $pt.Y = 0
    [OsInput]::ClientToScreen($script:hwnd, [ref]$pt) | Out-Null
    $rc = New-Object OsInput+RECT
    [OsInput]::GetClientRect($script:hwnd, [ref]$rc) | Out-Null
    return @(($pt.X + [int]$parts[0]), ($pt.Y + ($rc.Bottom - $rc.Top) - [int]$parts[1]))
}
function Move-To([string]$xy) {
    if (-not (Guard)) { return }
    $p = Screen-Point $xy
    # Arrive as a hand does, over a few positions: a pointer that jumps and presses in one go is not what a mouse sends.
    [OsInput]::Move($p[0] - 6, $p[1] - 4)
    Start-Sleep -Milliseconds 40
    [OsInput]::Move($p[0] - 2, $p[1] - 1)
    Start-Sleep -Milliseconds 40
    [OsInput]::Move($p[0], $p[1])
    Start-Sleep -Milliseconds 120
}
function Press([bool]$right, [bool]$down) {
    if (-not (Guard)) { return }
    [OsInput]::Button($right, $down)
    Start-Sleep -Milliseconds 90
}
function Click-At([string]$xy, [bool]$right = $false) {
    Move-To $xy
    Press $right $true
    Press $right $false
}
function Drag-By([string]$fromXy, [int]$dx, [int]$dy, [int]$steps = 12) {
    $parts = $fromXy.Split(",")
    for ($i = 1; $i -le $steps; $i++) {
        $x = [int]$parts[0] + [int]($dx * $i / $steps)
        $y = [int]$parts[1] + [int]($dy * $i / $steps)
        Move-To ("" + $x + "," + $y)
    }
}
function Tap([int]$vk) {
    if (-not (Guard)) { return }
    [OsInput]::Key([uint16]$vk, $true)
    Start-Sleep -Milliseconds 70
    [OsInput]::Key([uint16]$vk, $false)
    Start-Sleep -Milliseconds 130
}
$VK = @{ Esc = 0x1B; Space = 0x20; C = 0x43; G = 0x47; M = 0x4D; V = 0x56; U = 0x55 }

$gameArgs = @("-dmInputProbe", "`"$OutDir`"", "-dmProbeSetup", "-dmNewGame", "-dmNoMenu", "-dmSaveDir", "`"$saveDir`"", "-screen-width", "$Width", "-screen-height", "$Height", "-screen-fullscreen", "0", "-logFile", "`"$(Join-Path $OutDir 'player.log')`"")
$proc = Start-Process -FilePath $Exe -ArgumentList $gameArgs -PassThru
try {
    $deadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $deadline -and -not (Test-Path (Join-Path $OutDir "state.txt"))) { Start-Sleep -Milliseconds 250 }
    if (-not (Test-Path (Join-Path $OutDir "state.txt"))) { throw "the game did not start reporting within 60 s" }
    $proc.Refresh()
    while ((Get-Date) -lt $deadline -and $proc.MainWindowHandle -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 200; $proc.Refresh() }
    $script:hwnd = $proc.MainWindowHandle
    Start-Sleep -Seconds 2
    if (-not (Bring-Front)) { throw "the game window could not be brought to the front; nothing was sent" }
    Start-Sleep -Milliseconds 500
    $s = Read-State
    Say "Real operating-system input (Windows SendInput: pointer moves, mouse buttons, keys) sent to the running game window."
    Say ("Game: " + $Exe)
    Say ("Window " + $s["screen"] + ", in front: " + (In-Front) + ". Setup given by developer tools, not earned: two standing workers, instant return unlocked.")
    Say ""

    # Bring the pointer into the window before the first click.
    Move-To ("" + [int]($Width * 0.45) + "," + [int]($Height * 0.75))
    Move-To ("" + [int]($Width * 0.5) + "," + [int]($Height * 0.7))
    Start-Sleep -Milliseconds 300
    Say "1. HUD and windows take the pointer"
    Move-To $s["ui.upgrades"]
    $s = Fresh-State
    Check "pointer over the Upgrades button counts as over the UI" ($s["over_ui"] -eq "True") ("game sees the pointer at " + $s["pointer"] + ", view at " + $s["focus"])
    Press $false $true
    Press $false $false
    $s = Fresh-State
    Check "left click on the Upgrades button opens the window" ($s["panel"] -eq "Upgrades") ("open: " + $s["panel"])
    $orders = Probe-Count "order"
    # The window is docked at the right: aim at its header (the middle of the screen is the mine now).
    $centre = "" + [int]($Width / 2) + "," + [int]($Height / 2)
    if ($s.ContainsKey("ui.panel_header")) { $centre = $s["ui.panel_header"] }
    Click-At $centre $true
    $s = Fresh-State
    Check "right click on the open window gives my miner no order" ((Probe-Count "order") -eq $orders -and $s["pending"] -eq "0") ("over window: " + $s["over_ui"])
    Tap $VK.Esc
    $s = Fresh-State
    Check "Esc closes the window" ($s["panel"] -eq "None") ("open: " + $s["panel"])
    Say ""

    Say "2. Right button = orders for my miner (one click, one swing)"
    $cells = [int]$s["cells"]
    $swings = [int]$s["swings"]
    Click-At $s["pt.rock"] $true
    Start-Sleep -Milliseconds 300
    Check "right click on ground gives one strike order" ((Probe-Count "order dig") -eq 1)
    $until = (Get-Date).AddSeconds(20)
    do { Start-Sleep -Milliseconds 400; $s = Read-State } while ((Get-Date) -lt $until -and [int]$s["cells"] -le $cells)
    Check "the order is carried out (ground removed)" ([int]$s["cells"] -gt $cells) ("cells mined: " + ([int]$s["cells"] - $cells))
    Start-Sleep -Milliseconds 3000
    $s = Fresh-State
    Check "one click was exactly one swing: my miner does not keep digging" (([int]$s["swings"] - $swings) -eq 1 -and $s["pending"] -eq "0") ("swings: " + ([int]$s["swings"] - $swings) + ", waiting orders: " + $s["pending"])
    Click-At $s["pt.rock"] $true
    Click-At $s["pt.rock"] $true
    Click-At $s["pt.rock"] $true
    $s = Fresh-State
    Check "three quick clicks wait their turn" ((Probe-Count "order dig") -eq 4 -and [int]$s["pending"] -ge 2) ("waiting orders: " + $s["pending"])
    Tap $VK.Esc
    $s = Fresh-State
    Check "Esc cancels my miner's waiting orders" ((Probe-Count "cancel_orders") -eq 1 -and $s["pending"] -eq "0")
    Start-Sleep -Milliseconds 1500
    Say ""

    Say "3. Select tool (V): click selects, drag moves the view"
    Tap $VK.Space
    Start-Sleep -Milliseconds 1200
    $s = Fresh-State
    Click-At $s["pt.worker0"]
    $s = Fresh-State
    Check "left click on a worker selects that worker" ($s["selected"] -ne "none") ("selected: " + $s["selected"])
    $selected = $s["selected"]
    $focus = $s["focus"]
    Move-To $s["pt.sky"]
    Press $false $true
    Drag-By $s["pt.sky"] -200 80
    Press $false $false
    $s = Fresh-State
    Check "a left drag moves the view and keeps the selection" ($s["focus"] -ne $focus -and $s["following"] -eq "False" -and $s["selected"] -eq $selected -and (Probe-Count "pan_begin") -eq 1) ("view " + $focus + " -> " + $s["focus"])
    Tap $VK.Space
    Start-Sleep -Milliseconds 1200
    $s = Fresh-State
    Check "Space returns the view to my miner" ($s["following"] -eq "True")
    Say ""

    Say "4. Area tool (M)"
    Tap $VK.M
    $s = Fresh-State
    Check "M switches to the area tool" ($s["mode"] -eq "Zone") ("mode: " + $s["mode"])
    $a = $s["pt.area_a"].Split(","); $b = $s["pt.area_b"].Split(",")
    Move-To $s["pt.area_a"]
    Press $false $true
    Drag-By $s["pt.area_a"] ([int]$b[0] - [int]$a[0]) ([int]$b[1] - [int]$a[1])
    Press $false $false
    $s = Fresh-State
    Check "a drag sets the work area for the selected worker and the area tool stays up" ($s["zones"] -eq "1" -and $s["mode"] -eq "Zone" -and (Probe-Count "area_set") -eq 1) ("workers with an area: " + $s["zones"] + ", mode: " + $s["mode"])
    Move-To $s["pt.area_a"]
    Press $false $true
    Drag-By $s["pt.area_a"] 160 -120
    Tap $VK.Esc
    $s = Fresh-State
    $mid = ($s["mode"] -eq "Zone") -and ((Probe-Count "area_cancel esc") -eq 1)
    Press $false $false
    $s = Fresh-State
    Check "Esc during the drag cancels the area and keeps the area tool" ($mid -and (Probe-Count "area_set") -eq 1 -and $s["zones"] -eq "1") ("mode: " + $s["mode"])
    Tap $VK.Esc
    Tap $VK.Esc
    $s = Fresh-State
    Check "Esc leaves the area tool, Esc again clears the selection" ($s["mode"] -eq "Normal" -and $s["selected"] -eq "none") ("mode: " + $s["mode"] + ", selected: " + $s["selected"])
    Tap $VK.M
    $s = Fresh-State
    $a = $s["pt.area_a"].Split(","); $b = $s["pt.area_b"].Split(",")
    Move-To $s["pt.area_a"]
    Press $false $true
    Drag-By $s["pt.area_a"] ([int]$b[0] - [int]$a[0]) ([int]$b[1] - [int]$a[1])
    Press $false $false
    $s = Fresh-State
    Check "with nobody selected a drag sets no area (never everyone by default)" ((Probe-Count "area_refused no_target") -eq 1 -and (Probe-Count "area_set") -eq 1 -and $s["zone_targets"] -eq "0" -and $s["zones"] -eq "1") ("targets: " + $s["zone_targets"] + ", workers with an area: " + $s["zones"])
    if ($s.ContainsKey("ui.zone_all")) {
        Click-At $s["ui.zone_all"]
        $s = Fresh-State
        Check "a click on the Everyone switch chooses all workers on purpose" ($s["zone_all"] -eq "True" -and $s["zone_targets"] -eq $s["crew"]) ("targets: " + $s["zone_targets"] + " of " + $s["crew"])
        Move-To $s["pt.area_a"]
        Press $false $true
        Drag-By $s["pt.area_a"] ([int]$b[0] - [int]$a[0]) ([int]$b[1] - [int]$a[1])
        Press $false $false
        $s = Fresh-State
        Check "then a drag sets the area for every worker and the tool stays up" ($s["zones"] -eq $s["crew"] -and (Probe-Count "area_set") -eq 2 -and $s["mode"] -eq "Zone") ("workers with an area: " + $s["zones"] + " of " + $s["crew"])
    } else {
        Check "the area tool shows an Everyone switch" $false
    }
    Tap $VK.V
    $s = Fresh-State
    Check "V returns to the select tool" ($s["mode"] -eq "Normal")
    Tap $VK.Esc
    Say ""

    Say "5. Typing in a text field"
    Tap $VK.C
    $s = Fresh-State
    Check "C opens the crew window" ($s["panel"] -eq "Crew") ("open: " + $s["panel"])
    if ($s.ContainsKey("ui.search")) {
        Click-At $s["ui.search"]
        $s = Fresh-State
        $recalls = Probe-Count "recall"
        $tools = Probe-Count "tool"
        Tap $VK.V; Tap $VK.M; Tap $VK.G; Tap $VK.U
        $s = Fresh-State
        Check "the field has the keyboard and the typed keys arrive in it as text" ($s["kb_captured"] -eq "True" -and $s["field_text"].Length -gt 0) ("field now holds " + $s["field_text"].Length + " character(s)")
        Check "V, M, G and U typed there do nothing to the game" ($s["mode"] -eq "Normal" -and $s["panel"] -eq "Crew" -and (Probe-Count "recall") -eq $recalls -and (Probe-Count "tool") -eq $tools) ("mode: " + $s["mode"] + ", open: " + $s["panel"])
        Tap $VK.Esc
    } else {
        Check "the crew window has a search field" $false
    }
    Tap $VK.Esc
    $s = Fresh-State
    Check "Esc closes the window again" ($s["panel"] -eq "None") ("open: " + $s["panel"])
    Say ""

    Say "6. Instant return (G)"
    Click-At $s["pt.air"] $true
    Start-Sleep -Milliseconds 2500
    $s = Fresh-State
    $away = $s["player"]
    for ($i = 0; $i -lt 6; $i++) { Tap $VK.G }
    $s = Fresh-State
    $px = [double]($s["player"].Split(",")[0])
    Check "G pressed six times in a row returns my miner once; the other five do nothing" ((Probe-Count "recall Done") -eq 1 -and (Probe-Count "recall AtCamp") -eq 5 -and [Math]::Abs($px) -lt 1.5 -and $s["pending"] -eq "0" -and $s["recalls"] -eq "1") ("miner " + $away + " -> " + $s["player"] + ", returns: " + (Probe-Count "recall Done") + ", ignored: " + (Probe-Count "recall AtCamp"))
    Start-Sleep -Milliseconds 2000
    $s2 = Fresh-State
    Check "two seconds later my miner still stands at the camp" ($s2["player"] -eq $s["player"]) ("miner at " + $s2["player"])
    Click-At $s2["pt.air"] $true
    Start-Sleep -Milliseconds 2000
    Tap $VK.G
    $s3 = Fresh-State
    $px3 = [double]($s3["player"].Split(",")[0])
    Check "no waiting time: G a few seconds later returns my miner again at once" ((Probe-Count "recall Done") -eq 2 -and [Math]::Abs($px3) -lt 1.5) ("returns: " + (Probe-Count "recall Done") + ", miner at " + $s3["player"])
    if ($s3.ContainsKey("ui.recall")) {
        Click-At $s3["pt.air"] $true
        Start-Sleep -Milliseconds 1500
        $s4 = Fresh-State
        Click-At $s4["ui.recall"]
        $s5 = Fresh-State
        $px5 = [double]($s5["player"].Split(",")[0])
        Check "a click on the Return button does the same" ((Probe-Count "recall Done") -eq 3 -and [Math]::Abs($px5) -lt 1.5) ("returns: " + (Probe-Count "recall Done") + ", miner at " + $s5["player"])
    } else {
        Check "the Return button is on the miner card" $false
    }
    Say ""
    Say ("Result: " + $script:passed + " passed, " + $script:failed + " failed" + $(if ($script:aborted) { " (stopped early)" } else { "" }) + ".")
}
catch {
    if ($_.Exception.Message -ne "stopped") { Say ("ERROR: " + $_.Exception.Message) }
    Say ("Result so far: " + $script:passed + " passed, " + $script:failed + " failed, run not completed.")
    $script:failed++
}
finally {
    if (-not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 1500 }
    if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -Confirm:$false }
    [System.IO.File]::WriteAllLines((Join-Path $OutDir "os_input_check.txt"), $log)
}
if ($script:failed -gt 0 -or $script:aborted) { exit 1 }
exit 0
