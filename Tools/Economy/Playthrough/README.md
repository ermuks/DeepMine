# 인부와 자동 투척을 포함한 전체 진행 재현

저장소 루트에서 PowerShell 7, .NET 11 SDK, Node.js 18 이상을 사용한다. Unity 교차 검사는 `ProjectSettings/ProjectVersion.txt`에 명시된 에디터가 필요하다.

## 새 게임부터 송유관 설치까지

```powershell
$ErrorActionPreference = 'Stop'
$tools = Join-Path $PWD 'Tools/Economy/Playthrough'
$id = 'Team_' + [guid]::NewGuid().ToString('N')
$out = Join-Path $PWD "Logs/Overhaul_v5/runs/$id"
New-Item -ItemType Directory -Path $out | Out-Null

dotnet build "$tools/Playthrough.csproj" -c Release -o "$out/bin" "-p:BaseIntermediateOutputPath=$out/obj/"
if ($LASTEXITCODE -ne 0) { throw '빌드 실패' }
dotnet "$out/bin/Playthrough.dll" $out 20261127 14
if ($LASTEXITCODE -ne 0) { throw '시뮬레이션 중단' }
$result = Get-Content "$out/result.json" -Raw | ConvertFrom-Json
if ($result.status -ne 'passed' -or !$result.installed) { throw '송유관 설치 미확인' }
node Tools/Economy/skill_pacing.js --curve "$out/shifts.csv"
if ($LASTEXITCODE -ne 0) { throw '진행 기록 검산 실패' }
node "$tools/Report.js" "$out/shifts.csv" "$out/report.html"
if ($LASTEXITCODE -ne 0) { throw '보고서 생성 실패' }
```

매번 새 폴더를 쓴다. `shifts.csv`는 기존 파일을 덮어쓰지 않는다. 실행 인수는 결과 폴더, 시드, 최종 스테이지, 선택적 데이터 폴더 순서다. 기본 데이터는 `Assets/DeepMinePrototype/Data`이며 재료 표는 항상 프로젝트의 `Art/MaterialCatalog.json`에서 읽는다. 성공한 실행의 `report.html`은 오프라인에서 열 수 있다. 중단 후 남은 CSV는 부분 기록이다.

## 첫 플레이 가정과 채용 비교

위의 실행 명령에서 14 뒤에 `--novice --marginal`을 붙이면 매번 새 월드로 시작한다. 시드가 달라지면 지형과 입력 순서가 함께 달라진다. 출정에서는 월드 좌표에 일반 클릭과 이동 명령을 내리고, 귀환 후에는 살펴본 일부 스킬과 이력서, 개인 강화에만 돈을 쓴다. 생산 중인 출정은 1,200게임초에 자동으로 종료하지 않는다. 채굴이나 판매가 60게임초간 없으면 마치기를 누른 뒤 `idle`로 기록한다. `rest`는 플레이어가 소진된 뒤, `regroup`은 이동을 여러 차례 재시도한 뒤 스스로 귀환한 경우다.

- `decisions.csv`에 구매 대상과 단계 수, 선택한 배속, 추정 메뉴 시간 및 출근 시간을 기록한다. `shifts.csv`의 playSec은 출정 중 시뮬레이션 시간에 선택한 배속을 적용한 값이다.
- `marginal.csv`에는 구매 가능한 대기실을 메모리에 복제해 인부들이 120게임초 동안 일한 뒤 정상 귀환한 기록이 쌓인다. 플레이어는 대기하며 자동 투척은 유지한다. `hold`는 무투자, `hire`는 실제 이력서 한 장, `mine`은 채굴 속도 한 단계, `bundle`은 채용비 한도 내 여러 인부의 개인 강화다. 모든 분기에 같은 저장 상태를 복원한다.
- `netWalletCents`는 무투자 대비 최종 잔액 차이다. 비용 차감 전 생산 차이는 이 값에 `costCents`를 더한다. `roi`는 인부의 추가 판매액을 투자액으로 나눈 값으로, 유지비 반영 후의 순이익률과 구별한다.
- 이번 검증에서 별도 저장한 입력 재생 실험에는 세 주행의 하위 폴더 A, B, C가 있다. `node Tools/Economy/Playthrough/NoviceReport.js 출력폴더 입력재생폴더 주행1폴더 주행2폴더 주행3폴더`로 출정별 잔액·인원과 재생 결과를 대조하고 오프라인 보고서를 생성한다. 각 주행의 시드는 순서대로 20261127, 20261128, 20261129다.

## 좌우 탐사와 직하 채굴 비교

기본 경로는 가까운 단서나 유물 신호가 보이면 그쪽을 조준하고 인부를 가끔 집결시킨다. 비교하려면 기본 명령 뒤에 아래 옵션을 조합해 붙인다. 각 실행에 새 결과 폴더를 사용한다.

| 인수 | 바뀌는 조건 |
|---|---|
| `--shaft` | 단서와 유물 신호를 따라가지 않고 아래를 향해 판다. |
| `--no-orders` | 조작기가 집결·하향 지시를 내리지 않는다. |

기본 지형에서도 유물 배치가 달라질 수 있어 재현 시에는 지형과 유물 배치를 같은 시드로 고정한다. 같은 시드에서 기본 경로와 `--no-orders`, `--shaft --no-orders`를 실행하면 지시를 끈 상태에서 조준 정책의 영향을 비교할 수 있다. 자동 플레이 기록은 실제 이용자가 어떤 단서에 호기심을 느꼈는지 보여 주지 않는다.

- `shifts.csv`의 `leftAims`, `rightAims`는 각 출정에서 조작기가 단서나 유물 신호를 따라 좌우로 조준해 접수된 주문 수다. 발 위치에서 가로 거리가 12cm 이상이며 세로 거리의 절반 이상인 경우만 센다. 발판 정리·우회·수직 굴착은 제외한다. `leftPicks`, `rightPicks`는 이 주문과 일치하는 플레이어 타격이 실제 땅을 제거한 횟수다. 취소된 주문은 타격에 포함하지 않는다.
- `leftVeins`, `rightVeins`, `veinCells`는 출정 종료 시점까지 플레이어가 직접 발견한 좌우 광맥과 관련 칸의 누계다. 직하로 파다 우연히 발견할 수도 있으므로 탐사 타격과 별도로 집계한다. 기록이 모두 0이어도 깊이를 달성하면 다음 단계와 엔딩을 확인할 수 있다.
- `result.json`의 `stages`는 각 구간에서 발생한 조준·타격·발견과 즉시 정산 금액·횟수·칸 수, 소요 초를 기록한다. `firstAimSeconds`, `firstPickSeconds`, `firstVeinSeconds`, `firstPayoutSeconds`는 각각 첫 탐사 조준, 탐사 타격, 옆 광맥 발견, 광맥·균열 즉시 정산까지 걸린 시간이며 기록이 없으면 -1이다. 모든 시간에 출발 시점의 배속을 적용한다. `activeSeconds`는 모든 출정의 `playSec`를 더한 값이다.

### 첫 통과와 귀환 기록

`passages.csv`에는 출정별로 새로 생긴 통로 후보 수(`openings`), 적재 인부가 처음 통과한 횟수(`passages`), 귀환 요청부터 종료까지의 배속 적용 시간(`returnSec`)이 기록된다. 후보가 생긴 출정과 실제 통과한 출정은 다를 수 있다. `returnSec`은 주 갱도 시간에 포함된다. `result.json`의 `passageTrips`는 한 번 이상 통과가 일어난 출정 수다. `firstOilRecorded`는 최초 채취 기록의 존재를 검사한다. 등잔을 새겼는지와는 별개다.

## Unity 교차 검사

추가 비교를 할 때만 아래 환경 변수를 해당 Unity 프로세스에 설정한다. 기본 정책으로 돌아갈 때는 해제한다. 별도 경로로 끝낸 결과를 기본 정책의 성공으로 집계하지 않는다.

- `DEEP_MINE_TEAM_PROGRESS`에 새 로그 파일 경로를 지정하면 매 30게임초마다 최고 깊이, 현재 좌표, 체력, 판매 횟수를 기록한다. 출정 직후와 종료 시점도 남긴다.
- `DEEP_MINE_TRY_SIDE=1`은 장거리 재생 중 출정 후 120게임초가 지나도 출발 깊이보다 5cm 이상 내려가지 못하면 귀환을 요청한다. 다음 출정은 단서 추적을 끄고 기존 우회 조작을 좌우로 번갈아 쓴다. 우회 출정은 240게임초부터 같은 기준을 적용한다. 깊이 진전 없는 출정이 5번 이어지면 검사에 실패한다.

위 명령과 같은 PowerShell 세션에서 진행한다. 기존 `unity_queue.ps1`은 `D:\Unity Sources\100K`를 사용하므로 해당 프로젝트의 에디터를 닫고 실행한다. 같은 이름의 검사 파일이 이미 있다면 중복 복사하지 않는다.

```powershell
$tests = Join-Path $PWD 'Assets/DeepMinePrototype/Tests/EditMode'
$files = 'CampaignProbe.cs','DigPilot.cs','ShopPilot.cs'
foreach ($file in $files) {
    if (Test-Path -LiteralPath "$tests/$file") { throw "기존 파일 확인 필요 $file" }
}
foreach ($file in $files) {
    Copy-Item -LiteralPath "$tools/$file" -Destination $tests
}
$prev = $env:DEEP_MINE_TEAM_RESULT
$previousPost = $env:DEEP_MINE_POST_SAVE
try {
    $env:DEEP_MINE_TEAM_RESULT = $out
    $env:DEEP_MINE_POST_SAVE = Join-Path $out "post-700m.json"
    & ./Tools/Overhaul/unity_queue.ps1 -Name "${id}_Unity" -Mode editmode -Filter 'DeepMine.Tests.CampaignProbe.Compare;DeepMine.Tests.CampaignProbe.ReplayToBreakthrough' -NoGraphics
    if ($LASTEXITCODE -ne 0 -or !(Test-Path $env:DEEP_MINE_POST_SAVE)) { throw '700m 저장 검사 실패' }
    & ./Tools/Overhaul/unity_queue.ps1 -Name "${id}_Continue" -Mode editmode -Filter 'DeepMine.Tests.CampaignProbe.ReplayOil' -NoGraphics
    if ($LASTEXITCODE -ne 0) { throw 'Unity 검사 실패' }
} finally {
    $env:DEEP_MINE_TEAM_RESULT = $prev
    $env:DEEP_MINE_POST_SAVE = $previousPost
}
```

`Logs/Overhaul_v5/runs/<id>_Unity`와 `<id>_Continue`에서 `runner.txt`의 종료 코드 0과 빈 `realSaveChanged`, `results.xml`의 `DeepMine.Tests.CampaignProbe.Compare`, `ReplayToBreakthrough`, `ReplayOil`의 실행 및 통과를 함께 확인한다. 검사가 끝나면 임시 복사한 세 파일과 이번에 생성된 각 파일의 `.meta`만 정리한다. `Validation/StageBalance`의 동명 검사와 함께 넣지 않는다.

Unity에서는 같은 시드로 50m를 통과하고 다음 스테이지를 열 때까지 독립적으로 플레이한다. 10m까지의 회차별 시간·잔액·배속·고용·유물 수와 좌우 조준·타격·광맥 발견, 광맥·균열 즉시 정산 기록을 정확히 대조한다. 인부 경로의 차이가 이후 구매 순서를 바꿀 수 있으므로 최초 차이가 나타난 회차를 기록하고, 50m 누적 시간이 콘솔 결과의 15% 이내인지 검사한다. 이 기준은 초반 비교에만 쓴다. `ReplayToBreakthrough`는 새 게임으로 700m 거점까지 진행하고 저장한다. `ReplayOil`은 해당 파일을 새 월드에 불러와 잔액·인부·유물·배속과 누적 좌우 광맥 기록을 대조하고 1km까지 가서 송유관을 설치한다. 각 검사 제한은 240초다. 비교 기준은 시드 20261127의 기본 경로다.

콘솔은 1km까지 모든 회차에서 영수증과 유지비를 지갑 잔액에 맞춘다. Unity에서도 실제 판매 영수증을 검산하고 콘솔의 전체 장부를 읽어 무료 진입 13회, 실제 탐사·인계, 엔딩과 소요 시간을 확인한다. `entered`는 다음에 열리는 스테이지 번호다. 입장 비용과 별도로 기록한다. `relics`는 해당 회차까지 자동으로 획득한 유물 수다.

### 과거 원장 검산과 새 실행 비교

위의 `dotnet "$out/bin/Playthrough.dll" $out 20261127 14` 명령으로 **변경한 소스에서 새로 빌드한** 원장을 만든 뒤, 위 교차 검사 절차에서 `DEEP_MINE_TEAM_RESULT`를 그 폴더로 지정하고 `DeepMine.Tests.CampaignProbe.Compare`를 실행한다. 이 검사는 원장 검산과 실제 Unity 50m 재생을 모두 포함한다. 테스트용 세 파일도 같은 소스에서 복사해야 한다.

이전 빌드는 인벤토리를 비우려고 이동했고 유물 효과가 귀환 후 시작됐다. 따라서 과거 실행과 새 실행의 10m 기록과 50m 소요 시간이 달라질 수 있다. `Compare`는 과거 원장을 지정해도 같은 일치 기준을 적용한다. 과거 원장 자체를 검산하려면 위의 검사 파일 복사 뒤 아래 명령을 별도로 쓴다. 이 결과는 Unity 50m 재생 검증과 분리해 기록한다.

```powershell
$env:DEEP_MINE_TEAM_RESULT = $historicalResultDirectory  # 기존 shifts.csv 및 result.json이 든 폴더
& ./Tools/Overhaul/unity_queue.ps1 -Name "${id}_Ledger" -Mode editmode -Filter 'DeepMine.Tests.CampaignProbe.CompareLedger' -NoGraphics
```

## 인부 집중 육성과 분산 육성 비교

빌드된 실행기에 `dotnet <빌드경로>/Playthrough.dll <새 결과 폴더> 611 --growth`를 넘긴다. 시드별로 빈 결과 폴더를 사용한다. `growth.csv`에는 각 상황에서 같은 초기 저장을 복원하고 음식 사용처를 바꾼 결과가 담긴다.

- `hold`는 미투자 대조군이다. `one`, `two`, `miners`, `all`은 각각 한 명, 두 명, 채굴 담당 전원, 팀 전원에게 같은 총량의 음식을 배분한다. 승진은 직급 안의 등급을 채우고 돈과 재료가 충분할 때만 일어난다.
- `roster`와 `budgetXp`를 함께 구별한다. 12,000 XP에는 사원 팀과 사원·대리·과장 혼합 팀이 모두 있다. `activeSec`은 최대 120게임초이며 조기 종료가 가능하다. `depth120M`은 출발점에서 추가로 판 깊이다. `soldKg`은 마칠 때 팔린 짐까지 포함한다.
- `grossCents`는 매출, `netCents`는 같은 출정에서 승진비까지 차감한 금액이다. 일회성 승진비와 별도로 소모한 재료도 비교한다. 최종 채굴량만으로 장기 투자 회수 기간을 확정할 수 없다.
- 일반 캠페인의 `shifts.csv`에는 장비 선택값 대신 출정 시점의 `wedgeRank`와 `lanternRank`를 기록한다. 쐐기날은 채굴 범위, 탐사등은 배낭 용량 강화에 연결된다.

## 기록 해석

- 실제 게임 코드를 초당 60틱으로 진행한다. 매 회차 출발 시 보유한 최고 배속을 사용하며 `playSec = simSec / speed`다. `elapsed`는 프로그램 실행 경과 시간이다.
- 모든 경로에서 유물은 발견한 틱에 자동 획득한다. 유물 확인을 위한 별도 클릭이나 메뉴 시간은 집계하지 않는다. 직하 경로에서도 우연히 균열을 칠 수 있다.
- `colony.json`은 실제 채굴·운반 좌표와 판매 거점을 담는다. `shifts.csv`의 `picks`, `rallies`, `cartLoads`는 각각 해당 회차 타격 수, 집결 주문 수, 출정 종료 시 정산한 잔여 배낭 수다. `cartLoads`는 구버전과 열 이름만 같고 실제 수레 운행을 세지 않는다. 탐사 지점, 연쇄, 붕괴, 시료, 인계 및 운반 거리는 누적값이다. `kit`은 선택값이며 첫 3m에서 장비는 작동하지 않는다.
- 목표 깊이를 뚫으면 다음 거점이 열린다. 700m 이후에는 돌파 가속도 붙는다. 이동·채굴 속도는 1.5배, 2배, 2.5배로 증가하며 운반 용량은 2배, 3배, 4배가 된다. 인부의 이동 가속은 장화의 최고 배율인 4배까지만 적용한다.
- 대기실에서는 배속을 우선 구매하고, 실제 이력서와 스킬 가격을 비교하며 매 구매 후 배속을 다시 확인한다. 장비는 2~4단계 쐐기날, 5~7단계 탐사등, 8단계 이후 쐐기날을 쓴다. 최종 목표에서는 채취량이 큰 방식을 택해 송유관을 설치한다.
- 플레이어는 배낭이 가득 차거나 체력이 다하면 현장에서 자동 정산한다. `fieldSales`는 `sales`에 포함된 현장 정산 건수다. `hauls`는 플레이어와 인부의 모든 배낭 정산 건수 합계로, 플레이어가 실제로 거점에 다녀온 횟수와 다르다.
- `preHeartCents`는 이 출정에서 심장 유물을 보유하기 전에 판매한 금액이다. `heartCents`는 심장을 획득한 출정에만 이만큼 지급된다. 그 뒤 판매에는 효과가 이미 적용된다. `preHeartCents`가 없는 과거 기록은 귀환 후 획득 방식에 따라 해당 출정의 판매 전액을 소급한다.
- `playerCents`와 `crewCents`는 각각 플레이어와 인부가 배낭에서 판매한 금액이다. 플레이어가 광맥이나 균열을 터뜨리면 해당 타격으로 캔 모든 칸을 즉시 정산한다. `shifts.csv`의 `veinCents`, `veinPayouts`, `paidVeinCells`는 출정별 즉시 정산 금액·횟수·칸 수다. `result.json`의 `manualCents`는 `playerCents`와 `veinCents`의 합이다.
- 자동 투척은 매 출정 첫 60게임초에만 시작할 수 있고, 직접 채굴을 비롯한 모든 행동은 이 시간을 연장하지 않는다. `autoCents`는 폭발 시점의 정산 영수증 합계다. 광맥·균열과 자동 투척의 즉시 정산은 모두 운반 횟수에서 제외한다. 금액 열은 센트 단위다. `shopCents`는 강화와 고용 비용이며 해금비와 유지비는 별도다.
- `idle`은 활동 정체 또는 회차 한도에 따른 조기 종료다. 그때까지의 시간과 판매액은 포함한다. 조작과 소비는 자동 정책에 따른 결과다. 화면 렌더링, 사람의 판단 시간, 설치 연출은 채굴 시간에서 제외하며 메뉴 소요 시간은 보고서에서 따로 가정할 수 있다.

- 탐사 경로는 가까운 지점을 조준하고 가끔 동료를 부른다. 탐사등 없이 일반 균열을 따라갈 때는 노출 표면과의 거리를 최대 24 cm로 제한하며, 첫 스테이지는 가까운 후보 두 개까지만 사용한다. 화면 점유, 판단 시간, 개인차는 포함하지 않는다.
- `Report.js`의 출력 경로 뒤에 두 가지 이상 방식의 `result.json` 경로를 넣으면 비교표를 추가한다. 각 시드에서 같은 방식들을 실행하고 비교한다. 각 결과 파일 옆에 `shifts.csv`가 있으면 화면 상단에서 해당 경로의 단계별 기록을 선택할 수 있다. 기본 CSV 옆에 `colony.json`이 있으면 운반 기록도 시각화한다.

비교 파일 목록 마지막에 `--experiments`와 작업 지시와 용암 재접촉 검사의 `results.json` 두 경로를 차례로 붙이면 같은 조건끼리 짝지어 요약한다. 이 실험은 연속 캠페인과 별도로 인원과 장비를 고정해 조건을 바꾼 비교다.

## 인부만으로 100m 굴착

위에서 빌드한 콘솔에 `--crew`를 전달하면 600m부터 100m 간격으로 네 지점을 독립적으로 검사한다. 현재 구매 가능한 인부 스킬을 최대치로 설정하고 인부 22명을 배치한다. 플레이어, 자동 투척, 유물 없이 다음 경계에 도착하기까지 걸린 틱 수를 기록한다. 이 비용과 시간은 본편 진행 기록과 분리한다.

```powershell
dotnet "$out/bin/Playthrough.dll" "$out/drill" 20261127 --crew
if ($LASTEXITCODE -ne 0) { throw '최대 강화 인부 검사 실패' }
node "$tools/Report.js" "$out/shifts.csv" "$out/report-with-drill.html" "$out/drill/drill.json"
```
