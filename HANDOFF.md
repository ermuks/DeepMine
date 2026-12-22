# Deep Mine 개발 인계

2026-12-20 기준 게임 코드 [f6381b4](https://github.com/ermuks/DeepMine/commit/f6381b489d0a666ccc96923deca57d145bdf693a). 기본 브랜치는 `main`이다. 이 문서는 새 PC에서 프로젝트를 열고, 아직 확인할 부분을 판단하고, 동일 조건으로 다시 검사하기 위한 기록이다.

## 1. 새 PC에서 열기

1. Windows에 Git과 Unity Hub를 설치하고 `ProjectSettings/ProjectVersion.txt`에 지정된 **6000.5.5f1** 에디터를 설치한다. Windows x64 빌드에 필요한 모듈을 함께 설치한다.
2. PowerShell에서 아래 명령을 실행한다. 저장소에 접근 가능한 GitHub 계정을 사용한다.

```powershell
git clone https://github.com/ermuks/DeepMine.git
Set-Location DeepMine
git status --short --branch
git log -2 --oneline
```

3. Unity Hub에서 `Assets`, `Packages`, `ProjectSettings`가 함께 있는 폴더를 추가한다. 첫 실행의 패키지 복원과 임포트를 기다린다. `Assets/DeepMinePrototype/Scenes/Main.unity`를 열고 Play를 누른다. 씬과 카탈로그가 커밋돼 있으므로 초기화 도구를 먼저 실행할 필요가 없다.
4. 새 게임에서 사무실 → 인부 파견 → 현장 합류 → 채굴 → 복귀까지 확인한다. 눈 표정 9종의 18개 PNG 원본은 `ArtSource/OfficeEyes/Frames`에 있다. 게임에 쓰는 음원은 `Assets/DeepMinePrototype/Resources/MineSound`에 포함했다. 개발용 생성 서비스 키가 없어도 실행할 수 있다.

개인 저장 데이터는 Git에 포함하지 않는다. 이어하기도 옮길 때는 양쪽 게임을 종료한 상태에서 `%USERPROFILE%\AppData\LocalLow\DeepMinePrototype\Deep Mine\saves` 폴더를 별도로 복사한다. 새 PC에 파일이 있다면 먼저 백업한다. 빌드, Unity 캐시, 세션별 임시 작업물, 원본 실행 로그도 버전 관리에서 제외한다.

## 2. 현재 플레이 흐름과 수정 지점

현재 작업 폴더의 [게임 시스템과 코드 안내](Docs/SYSTEMS.md)에 연속 채굴의 실행 순서와 분리된 코드의 위치를 정리했다. 이 문서의 과거 커밋과 검증 수치는 당시 기록으로 유지한다.

- 목표는 14개 지층을 거쳐 1,000m 유전에서 송유관을 설치하는 것이다. 사무실에 돌아와도 인부가 계속 일한다. 지층이 바뀔 때 인부를 강제로 재배치하지 않는다.
- 300m 거점부터 이전 거점에 실제 납품한 인부의 물량과 플레이어가 두 공간을 연결한 유효 통로를 이용한다. 보급 썰매는 이전 거점에서 통로를 지나 새 거점까지 직접 이동한다. 최대 두 번 보급하고 세 번째 단계는 현지 납품으로 채운다. 도중에 길이 막히거나 팻말·마그마가 가로막으면 도착으로 인정하지 않는다. 기존 채굴 효과 상한을 유지하며 수레가 새 돈이나 경험치를 지급하지 않는다.
- 이월 범위는 직전 지층이다. 예를 들어 600~700m 사이의 연결은 700m 거점에 보급할 수 있다. 900~1,000m에는 다음 거점이 없으므로 이 구간에 새로 판 길은 현지 운반에 쓰인다.
- 새 거점보다 높은 곳에 남긴 위치는 복귀할 때 재사용하지 않는다. 안전한 현장 위치는 유지한다. 합류 때 12m 이상 뒤처진 경우 인부가 실제 지나간 길을 따라가며, 직접 명령하면 자동 이동이 취소된다. 현장에 이미 있는 동안 강제로 이동시키지 않는다.

| 확인할 기능 | 주요 파일 |
|---|---|
| 연속 채굴, 거점 전환, 저장 | `Scripts/Core/GameWorld.Continuous.cs`, `GameWorld.Return.cs`, `GameWorld.Colony.cs` |
| 수동 개통 판정과 실제 보급 | `Scripts/Core/GameWorld.Passage.cs`, `GameWorld.Relay.cs`, `GameWorld.Express.cs` |
| 현장 합류와 인부 경로 | `Scripts/Characters/PlayerAgent.cs`, `ColonyDigPlan.cs`, `CrewManager.Shortcut.cs` |
| 보급 썰매와 지도 표시 | `Scripts/UI/FrontEnd.Colony.cs`, `FrontEnd.ColonyArt.cs`, `FrontEnd.Field.cs` |
| 공략과 수동 관측 | `Tools/Economy/Playthrough/ContinuousPilot.cs`, `HaulObserver.cs` |

`Scripts`는 `Assets/DeepMinePrototype` 아래에 있다. 이전 README의 100km 목표와 초기 스테이지 설계는 역사적 기록이다.

## 3. 확인한 내용과 남은 일

### 시드별 결과

[15회 전체 결과와 지층별 누적 시간](Docs/relay-matrix-20261220.csv)에서 조건별 측정값을 확인할 수 있다. 표의 시간은 **분과 초**다. 게임에서 해금된 배속을 적용했으며 메뉴를 읽거나 공략을 고민하는 사람의 시간은 포함하지 않았다. '재사용'은 700·800·900m 중 이전 지층의 길을 통과한 보급이 한 번 이상 도착한 거점 수, '뒤처짐'은 700m 이후 현장 표본 중 플레이어가 최심부보다 30m 넘게 뒤에 있던 횟수다. 마지막 행은 시간의 산술평균과 횟수의 합계다.

| 시드 | 인부만 | 합류 대조군 | 정상 합류 | 700m 이후 인부만 | 700m 이후 대조군 | 700m 이후 합류 | 재사용 | 뒤처짐 |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 611 | 60:18 | 31:45 | 31:40 | 3:50 | 2:27 | 2:29 | 3/3 | 0/48 |
| 1318 | 52:42 | 37:33 | 37:20 | 4:16 | 3:07 | 3:16 | 3/3 | 0/57 |
| 2165 | 51:11 | 35:48 | 35:44 | 3:01 | 2:45 | 2:53 | 3/3 | 1/49 |
| 34265 | 53:00 | 37:30 | 36:24 | 3:46 | 3:09 | 2:42 | 3/3 | 0/49 |
| 974316 | 53:02 | 36:52 | 36:32 | 3:11 | 2:27 | 2:16 | 2/3 | 0/45 |
| **평균·합계** | 54:02 | 35:54 | 35:32 | 3:37 | 2:47 | 2:43 | 14/15 | 1/248 |

### 판정과 남은 검증

**이전 지층을 재사용하는 동작은 확인했다. 후반의 선택이 매번 작업 시간을 단축한다는 주장은 근거가 부족하다.**

1. **우선 확인할 문제는 후반 개척의 편차다.** 300m부터는 정상 합류가 대조군보다 5개 시드에서 모두 빨랐다. 평균 차이는 21.81초였다. 700m 이후 차이는 평균 3.99초로 줄었다. 34265와 974316에서는 각각 27.73초, 11.30초 빨랐고, 611·1318·2165에서는 각각 1.98초, 9.04초, 8.05초 느렸다. 1318은 후반 거점 세 곳 모두에 두 번씩 보급하고도 뒤졌다. 다음 비교에서는 새 지름길 개통 직전과 직후의 인부별 왕복 시간, 채굴 대기, 실제로 바뀐 귀환 경로를 같은 작업면에서 대조한다. 인부 속도를 낮추거나 효과 상한을 높여 차이를 만들지 않는다.
2. **보급과 인부 통행을 나눠 봐야 한다.** 정상 합류 5회에서 300m 이후 35개 지층 중 31곳으로 보급 썰매가 59번 도착했다. 700m 이후에는 15곳 중 14곳, 총 27번이다. 34265에서 784m 통로는 800m 거점에 112.5m씩 두 번 운행했다. 974316의 800m 거점은 도착 기록이 없다. 유효한 개통 후보, 출발 재고, 길 막힘을 구분해 추적할 필요가 있다. 현재 관측값으로 원인을 단정할 수 없다.
3. **재합류 시 뒤처짐은 줄었다.** 이전 WinchPairs 비교의 700m 이후 30m 초과 이탈은 272개 현장 표본 중 133개였다. 이번 정상 합류는 248개 중 1개였다. 20게임초 사이의 짧은 정지나 클릭 반응은 이 수치에 잡히지 않는다. 실제 플레이에서 10배속 천장 파기와 연속 클릭, 이동 중 방향 취소를 확인한다.
4. **마그마는 여전히 위험하다.** 1318은 세 조건 모두 쓰러짐이 없었다. 974316 정상 합류에서 최심부 996.64m, 플레이어 좌표 (5.40, −994.50)에서 한 번 쓰러졌다. 해당 합류 후 세 번 채굴했고 엔딩까지 진행했다. 재현할 때는 966m 이후 합류와 5,913게임초 전후의 경고 가시성, 입력 중단 가능 시간, 회피 가능한 발판을 확인한다. 인부 쓰러짐은 15회 전체에서 0건이었다. 시드 5개만으로 모든 위험 지형이 검증되지는 않는다.
5. **실제 플레이 검증이 남아 있다.** 정상 합류의 평균은 배속 적용 35분 32초, 1배속 환산 약 1시간 45분이다. 첫 플레이 3시간 분량이나 반복 플레이 의욕을 입증하지 못했다. 처음 하는 사람이 내 통로와 인부의 작업 변화 사이의 관계를 설명할 수 있는지, 마지막 100m에서도 스스로 길을 개척하는지 관찰한다.
6. **새 PC 인수 확인**은 새 게임과 별도 백업한 기존 세이브에서 각각 진행한다. 진행 중 저장 → 재실행 → 보급 중복 및 통행 금지 확인 → 1km 유전 설치 순으로 확인한다. 16:9와 21:9에서 지도와 HUD가 겹치지 않는지 확인한다. 이번 검사 범위에 Windows 배포 빌드, 전체 Unity 회귀 검사와 다른 PC의 실제 장치 확인은 포함하지 않았다.

### 검증 범위

- Git에 담을 파일만 별도 경로에 풀어 Unity 6000.5.5f1에서 검사했다. 사용자 세이브와 분리했다. 최종 실행은 EditMode 47/47, PlayMode 6/6 통과, 두 실행 모두 종료 코드 0, 건너뜀 0건, 실제 세이브 변경 0건이다.
- EditMode는 동굴 7, 재합류 8, 연속 채굴 11, 지름길 2, 마그마 5, 통로 7, 보급 7개다. PlayMode에서는 현장 합류와 보급 썰매, 지도 갱신, 첫 운반 안내, 지층 전환, 팻말을 확인했다.
- 초기 검사에서 보호된 거점 바닥에 테스트용 갱도가 막히는 문제와 단독 인부 검사에서 두 번째 인부를 생성하는 문제를 발견했다. 검사 지형에 측면 출구를 두고 기존 인부를 사용하도록 검사 설정을 수정했다. 게임의 해금 기준과 마그마 피해, 인부의 기본 속도는 유지했다.
- 시뮬레이션은 이전 중단 기록을 이어 쓰지 않고 `RelayCommit1220`에서 새로 시작했다. 지원을 끈 조건과 정상 합류 조건은 300m까지 지층별 기록이 일치해야 한다. 비교 중에는 공략과 검사 입력을 수정하지 않는다. 로컬에서 `dev-check`를 사용한다면 실행 중 Git 커밋이 바뀌어도 검증이 중단되므로 종료 후 커밋한다.

CSV에서 시간은 초 단위다. `play`는 배속을 적용한 시간, `sim`은 1배속 게임 시간, `v300`과 `v700`은 해당 깊이부터 설치까지의 배속 적용 시간이다. `playAt...m`은 해당 깊이에 처음 도달한 시각이다. `hot`은 활성 마그마를 기록한 표본 수다. `late`로 시작하는 열은 700m 이후만 집계한다. `lateUsed`는 최초 적재 통행으로 인정한 개통 수로, 보급 썰매 이동과 별개다. `longest`는 최심부가 바뀔 때까지 걸린 가장 긴 게임 시간이다.

## 4. 동일 조건 재현

검사 환경은 Windows의 PowerShell 7.2 이상과 .NET 11 SDK를 기준으로 한다. Node.js 18 이상은 기존 보고서 및 빌드 검증에 사용한다. 개인용 `dev-check` 도구가 설치되지 않은 PC에서도 시뮬레이션을 실행할 수 있다.

```powershell
# 저장소 루트에서 실행한다. 사용 가능한 CPU와 메모리에 따라 동시 실행 수를 조절한다.
pwsh -NoProfile -File ./Tools/Economy/RunRelayMatrix.ps1 -Jobs 4
```

- 시드는 611, 1318, 2165, 34265, 974316이다. `crew`는 인부 단독, `join`은 정상 합류, `control`은 같은 공략으로 합류하되 300m부터 지름길 지원만 비활성화한 대조군이다.
- 대조군은 별도 복사본에서 운송 가속, 새 지름길에 맞춘 기존 경로 단축, 윈치의 채굴 지원, 이전 거점 보급을 함께 끈다. 세 조건의 차이로 보급 썰매 하나만의 순효과를 추정할 수 없다. `crew`와 `join`의 차이에는 직접 채굴과 구매 여건 변화도 포함된다.
- `Logs/Overhaul_v5/runs/RelayMatrix날짜시각/` 아래의 `matrix.json`이 15회 통과했는지 본다. 각 실행의 `exit.txt`가 0이고 `result.json`의 `installed`가 true여야 한다. `depth.csv`는 지층별 도달 시간, `observations.csv`는 20게임초 간격의 위치와 사고, `haul.csv`는 적재 통행과 지원 타격, `relay.csv`는 이전 거점 보급 기록이다.
- 지층별 `post` 이후 `cross`와 `arrive`가 순서대로 있어야 실제 재사용으로 센다. `stop`으로 끝난 운행은 제외한다. `relay.csv`의 도착 시점 좌표는 다음 출발점으로 초기화될 수 있어 경유 위치는 `cross` 행을 본다. 공략 해시나 300m까지의 동일 조건이 바뀌면 비교를 중지한다.

### Unity 검사

Unity에서 프로젝트를 닫은 뒤 아래 명령을 각각 실행한다. Unity Hub 기본 경로를 쓰지 않는 경우 먼저 `$env:DEEP_MINE_UNITY`에 `Unity.exe`의 전체 경로를 지정한다. 실행 이름은 매번 새로 만든다. 시뮬레이션과 동시 실행하면 패키지 관리자 연결이 지연될 수 있다.

```powershell
$id = Get-Date -Format yyyyMMddHHmmss
$tests = 'DeepMine.Tests.RelayTests;DeepMine.Tests.ContinuousJoinTests;DeepMine.Tests.ExpressRouteTests;DeepMine.Tests.ContinuousMineTests;DeepMine.Tests.PassageTests;DeepMine.Tests.MagmaTests;DeepMine.Tests.CaveTests'
pwsh -NoProfile -File ./Tools/Overhaul/unity_queue.ps1 -Name "RelayEdit$id" -Mode editmode -Filter $tests
if ($LASTEXITCODE) { throw 'EditMode 검사 중단' }

$id = Get-Date -Format yyyyMMddHHmmss
pwsh -NoProfile -File ./Tools/Overhaul/unity_queue.ps1 -Name "RelayPlay$id" -Mode playmode -Filter 'DeepMine.Tests.FieldFeedbackTests' -ExtraArgs '-dmOffscreen 1920x1080 -dmNoSound'
if ($LASTEXITCODE) { throw 'PlayMode 검사 중단' }
```

각 실행의 `Logs/Overhaul_v5/runs/<실행명>/runner.txt`에서 종료 코드와 `realSaveChanged=`가 비었는지 확인한다. `results.xml`에 대상 테스트 이름과 실제 통과 수가 있어야 한다. 패키지 복원이 중단되거나 검사 수가 0이면 통과로 간주하지 않는다.

### Windows 배포 빌드

저장소 루트에서 커밋된 입력으로 `./Tools/Build/Windows.ps1 -Verify`를 실행한다. 비표준 설치는 `-Unity $env:DEEP_MINE_UNITY`를 추가한다. 이 명령은 통합 빌드를 갱신하므로 이전 빌드와 섞지 않는다. `Builds/Windows/REVISION.txt`와 `git rev-parse HEAD`를 대조한다. 위의 지름길 전용 Unity 검사와 15회 비교는 따로 실행한다.
