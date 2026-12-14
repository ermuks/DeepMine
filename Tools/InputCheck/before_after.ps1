# Deep Mine - before/after screenshot pairs for the UI redesign review.
#
#   powershell -ExecutionPolicy Bypass -File Tools\InputCheck\before_after.ps1 -Before Logs\Redesign\r8_ui -After Logs\UiRedesign\runs\h2d_shots -Out Logs\UiRedesign\before_after
#
# For every shot name present in both folders (from the list below), writes one JPG: before on the left, after on the
# right, each at half size, with a caption line. Nothing else is touched.
param(
    [Parameter(Mandatory = $true)][string]$Before,
    [Parameter(Mandatory = $true)][string]$After,
    [Parameter(Mandatory = $true)][string]$Out
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null
$pairs = [ordered]@{
    "01_hud_new_game" = "새 게임 첫 화면"
    "02_tutorial_step1" = "튜토리얼 1단계"
    "03_menu_more" = "더보기 메뉴"
    "05_player_detail_open" = "내 광부 상세"
    "06_recruit_locked" = "잠긴 채용"
    "08_upgrades_player_poor" = "강화 창 (돈이 부족할 때)"
    "15_crew" = "인부 관리 (500명)"
    "16_crew_row_menu" = "인부 행 메뉴"
    "19_upgrades_Player" = "강화 창: 내 광부"
    "20_upgrades_Tools" = "강화 창: 도구"
    "22_upgrades_Crew" = "강화 창: 인부"
    "23_upgrades_Facilities" = "강화 창: 시설"
    "24_panel_Build" = "건설"
    "25_panel_Recruit" = "채용"
    "26_panel_Map" = "지도"
    "27_panel_Log" = "대화"
    "28_panel_Settings" = "설정"
    "29_panel_Goal" = "목표·통계"
    "32_paused_with_toasts" = "일시정지와 알림"
    "37_main_menu" = "메인 메뉴"
}
$jpeg = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq "image/jpeg" }
$quality = New-Object System.Drawing.Imaging.EncoderParameters(1)
$quality.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, [long]86)
$font = New-Object System.Drawing.Font("Malgun Gothic", 15, [System.Drawing.FontStyle]::Bold)
$small = New-Object System.Drawing.Font("Malgun Gothic", 13)
$bg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 14, 17, 24))
$mid = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 169, 178, 191))
$amber = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 242, 181, 68))
$bone = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 241, 238, 230))
$n = 0
foreach ($key in $pairs.Keys) {
    $a = Join-Path $Before ($key + ".png")
    $b = Join-Path $After ($key + ".png")
    if (-not (Test-Path $a) -or -not (Test-Path $b)) { continue }
    $ia = [System.Drawing.Image]::FromFile((Resolve-Path $a))
    $ib = [System.Drawing.Image]::FromFile((Resolve-Path $b))
    $w = 960; $h = 540; $gap = 8; $top = 36
    $bmp = New-Object System.Drawing.Bitmap(($w * 2 + $gap * 3), ($h + $top + $gap))
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.FillRectangle($bg, 0, 0, $bmp.Width, $bmp.Height)
    $g.DrawImage($ia, $gap, $top, $w, $h)
    $g.DrawImage($ib, $gap * 2 + $w, $top, $w, $h)
    $g.DrawString("변경 전", $font, $mid, $gap + 4, 7)
    $g.DrawString("변경 후", $font, $amber, $gap * 2 + $w + 4, 7)
    $g.DrawString($pairs[$key], $small, $bone, $gap * 2 + $w + 90, 9)
    $g.DrawString($pairs[$key], $small, $bone, $gap + 90, 9)
    $file = Join-Path $Out ($key + ".jpg")
    $bmp.Save($file, $jpeg, $quality)
    $g.Dispose(); $bmp.Dispose(); $ia.Dispose(); $ib.Dispose()
    $n++
}
Write-Output ("pairs written: " + $n + " -> " + $Out)
