# Deep Mine 게임 시스템과 코드 안내

플레이어는 사무실에서 인부를 성장시키고, 현장에 합류해 직접 굴을 파고, 다시 사무실로 돌아간다. 그동안 인부는 채굴과 운반을 이어 간다. 14개 지층을 내려가 1,000m 유전을 발견하고 송유관을 설치하면 목표를 달성한다.

이 문서는 [Main.unity](../Assets/DeepMinePrototype/Scenes/Main.unity)에서 시작하는 연속 채굴을 기준으로 한다. 아래 파일명은 [Scripts](../Assets/DeepMinePrototype/Scripts) 아래에 있다. 같은 이름으로 시작하는 `partial` 파일은 **하나의 객체와 상태를 공유한다**. 예를 들어 `GameWorld.Hiring.cs`와 `GameWorld.Stats.cs`는 같은 월드의 채용 처리와 능력치 계산을 각각 담는다.

## 한 프레임의 실행 순서

1. [GameBootstrap](../Assets/DeepMinePrototype/Scripts/Core/GameBootstrap.cs)의 `Awake`가 실행 옵션과 저장 경로를 정하고, `InitAll`이 연속 채굴 월드와 화면을 연결한다.
2. `Update`에서 입력과 일시정지를 처리한다. 기본 루프의 `RunFixedSteps`는 게임 시간을 1/60초 단위로 진행한다. 목욕탕은 `AdvanceBathhouse`에 들어온 실제 활동 시간을 따로 사용한다.
3. [GameWorld.Tick](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.cs)은 이전 위치를 기록하고, 시계·유지비·지형을 갱신한다. 이어서 플레이어, 인부, 갱도와 탐사, 지층 진행을 처리한다. 마그마와 동굴 통과 판정 뒤에 연속 채굴 진행도와 경로 탐색을 갱신한다.
4. `LateUpdate`가 카메라, 지형, 시설, 캐릭터, 이펙트와 사운드에 결과를 전달한다. 판매와 타격처럼 한 번 일어나는 사건은 `Sold`, `Struck` 등 이벤트로도 전달된다.

**사무실에 있어도 광산은 움직인다.** `StagePhase.Hub`는 플레이어가 있는 화면을 나타낸다. 작업 진행 여부는 `MineRunning`, 플레이어를 제외한 진행은 `DispatchOnly`, 합류 가능 여부는 `JoinDispatch`에서 확인한다. 배속, 실제 시간, 일시정지는 별도로 확인해야 한다.

| 사무실 진입과 출근 | 현재 연속 채굴 | 이전 교대제 검사 |
|---|---|---|
| 시작 상태 | 기본 인부 1명과 사무실에서 시작한다. | 초기 인부가 없고 첫 작업을 마친 뒤 사무실로 간다. |
| 현장 합류 | 소장만 출발하며 기존 작업과 시간이 이어진다. | 인부가 함께 출발하고 화면 전환 후 새 교대를 시작한다. |
| 확인할 검사 | `OfficeControlsWhileMining` | `OfficeControlsAndShift` |

일반 시작과 불러오기는 `InitAll(save)`를 호출한다. 교대제 검사만 초기화할 때 `continuousMining: false`를 명시한다. 두 검사는 같은 사무실에서 포인터, 키보드, 메뉴, 출입구 동작을 점검한다.

## 기능별 진입점

| 기능 | 어디에서 시작하나 | 상태를 결정하는 곳 |
|---|---|---|
| 시작·저장·이어하기 | [GameBootstrap.Session](../Assets/DeepMinePrototype/Scripts/Core/GameBootstrap.Session.cs) | `SaveSystem`이 캡처·복원·파일 교체를 맡는다. 기본 슬롯은 `MainSlot`이고 보관 저장은 별도 이름을 쓴다. 읽기 실패 시 기본 슬롯 쓰기를 막는다. |
| 조작과 채굴 조준 | [GameBootstrap.Controls](../Assets/DeepMinePrototype/Scripts/Core/GameBootstrap.Controls.cs), [FieldInput](../Assets/DeepMinePrototype/Scripts/Core/GameBootstrap.FieldInput.cs), [Pointer](../Assets/DeepMinePrototype/Scripts/Core/GameBootstrap.Pointer.cs) | 단축키와 카메라 전환, 클릭과 길게 누르기, 월드 대상 선택을 구분한다. 실제 명령은 `PlayerAgent`, 타격점 판정은 `StageDigAim`을 본다. |
| 사무실·파견·현장 합류 | [GameWorld.Continuous](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Continuous.cs), [Workshop](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Workshop.cs) | `StartDispatch`와 `JoinDispatch`가 참여 상태를 바꾼다. `GameWorld.Return`에서 복귀를, `GameWorld.Stage`에서 지층과 거점을 관리한다. |
| 인부의 작업 선택 | [CrewManager](../Assets/DeepMinePrototype/Scripts/Characters/CrewManager.cs), [ColonyDigPlan](../Assets/DeepMinePrototype/Scripts/Characters/ColonyDigPlan.cs) | `GameWorld.Crew`가 지시와 인부 생활을 관리한다. `CrewManager.Orders`는 구역·표지, `JobSearch`는 일감과 예약, `WorkFront`는 작업 지점과 재탐색을 담당한다. |
| 이동과 길찾기 | [CrewManager.Travel](../Assets/DeepMinePrototype/Scripts/Characters/CrewManager.Travel.cs), [GameWorld.Navigation](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Navigation.cs) | 이동·고립 처리와 목적지 생성을 구분한다. `NavGrid`는 통행 가능성, `PathScheduler`는 요청 처리량과 재사용, `HierarchicalPlanner`와 `PathSearch`는 경로 탐색을 담당한다. |
| 채굴·지형·위험 | [MiningService](../Assets/DeepMinePrototype/Scripts/Terrain/MiningService.cs), [GameWorld.Mining](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Mining.cs) | 채굴 권한과 지형 변경 후 `OnStrikeCompleted`에서 깊이·발견·수익을 반영한다. `MagmaSim`과 `GameWorld.Exploration`에서 마그마와 탐사 결과를 살핀다. |
| 운반·판매·수레 | [CrewManager.Hauling](../Assets/DeepMinePrototype/Scripts/Characters/CrewManager.Hauling.cs), [Cart](../Assets/DeepMinePrototype/Scripts/Characters/CrewManager.Cart.cs) | `HandOff`는 짐의 소유자를 바꾼다. `SellBackpack`은 판매 영수증을 받아 납품·재료·수익을 반영한다. 발견 즉시 정산하는 `PayImpact` 경로도 있다. |
| 지름길·보급 | [GameWorld.Passage](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Passage.cs), [Relay](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Relay.cs) | 통로 성립, `CrewManager.Shortcut`의 경로 활용, `GameWorld.Express`의 효과, 보급 썰매의 실제 도착을 나누어 본다. `GameWorld.Colony`에 통행과 납품 기록이 있다. |
| 지반·시설·거점 | [GameWorld.Terrain](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Terrain.cs), [Outposts](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Outposts.cs) | 지형 선로딩·기초 보호·굴착과 거점 계획·건설·철거를 분리했다. 배치와 실제 굴착은 같은 방 크기를 사용한다. 시설 목록은 `FacilityManager`가 갖는다. |
| 돈·구매·유지비 | [Economy](../Assets/DeepMinePrototype/Scripts/Economy/Economy.cs), [Upkeep](../Assets/DeepMinePrototype/Scripts/Economy/Upkeep.cs) | `Wallet`이 잔고와 지출을 기록한다. `SaleService`는 판매, `UpgradeService`는 강화, `EconomyPrice`는 해당 가격의 센트 단위 상한과 반올림을 처리한다. `Fmt`는 표시를 담당한다. |
| 채용·뽑기·능력치 | [GameWorld.Hiring](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Hiring.cs), [Draw](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Draw.cs), [Stats](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Stats.cs) | 이력서 생성은 `RecruitmentService`가 맡는다. 뽑기는 견적과 전체 지급 가능 여부를 확인한 뒤 결제·지급한다. `WorkerStatsOf`가 채용 미리보기와 실제 능력치의 공통 출발점이다. |
| 인부 육성·장비 | [GameWorld.Staff](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Staff.cs), [Ranks](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Ranks.cs), [Gear](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Gear.cs) | 인부별 훈련·승급·장비 숙련을 관리한다. 승급과 장비 제작은 `Workshop`의 같은 재료 재고를 쓴다. `Supplies`와 `Bathhouse`는 소모품과 목욕탕 경험치를 관리한다. |
| 탐사·유물·엔딩 | [GameWorld.Stage](../Assets/DeepMinePrototype/Scripts/Core/GameWorld.Stage.cs), [FrontEnd.Oil](../Assets/DeepMinePrototype/Scripts/UI/FrontEnd.Oil.cs) | 탐사와 유물은 `Exploration`, `Relics`, `RelicEffects`에서 처리한다. `CanInstallOilPipe`와 `InstallOilPipe`가 엔딩 조건과 달성을 결정한다. `OilMineSurvey`, `OilAnimation`, `MineAudio.Ending`이 연출을 맡는다. |
| 사무실·현장 화면 | [FrontEnd.Stage](../Assets/DeepMinePrototype/Scripts/UI/FrontEnd.Stage.cs), [SkillWeb](../Assets/DeepMinePrototype/Scripts/UI/FrontEnd.SkillWeb.cs), [HudController](../Assets/DeepMinePrototype/Scripts/UI/HudController.cs) | `FrontEnd.*`에서 기능별 화면을 찾는다. `HudController.*`는 현장 표시와 알림, `MineIcons`는 공통 아이콘 선택, `Presentation`은 실제 월드 표현을 맡는다. |

## 변경 후 무엇을 비교할까

| 변경한 경로 | 먼저 볼 검사 | 비교할 값 |
|---|---|---|
| 입력·시작·저장 | `ControlSchemeTests`, `StageDigAimTests`, `TitleMenuTests`, `KeptSaveTests`, `SaveLoadTests` | 클릭 1회당 명령 수, 기본 슬롯과 보관 저장 구분, 재접속 후 상태 |
| 채굴·이동·운반 | `WorkerSearchTests`, `WorkerRecoveryTests`, `RouteReuseTests`, `CrewYieldTests`, `RelayTests` | 같은 시드의 도달 시간, 유효타, 운반, 사고, 보급 도착 |
| 채용·성장·소비 | `DrawTests`, `BathhouseTests`, `GearTests`, `HardRockTests`, `UpgradeOverhaulTests` | 미리보기와 실제 수치, 구입 전후 잔고·재료, 난수 호출 순서 |
| 화면·실행 파일 | `OfficePlayTests`, `UiBPanelTests`, `FieldPlayTests`, `JitWarmupSafetyTests`, Windows 통합 검사 | 입력과 표시, 시작 목록의 유효성, 빌드에 포함된 데이터·음원·프레임 |

검사는 실제 플레이어의 저장 폴더와 분리한다. [인계 문서](../HANDOFF.md)의 재현 절차와 [공략 설명](../Tools/Economy/Playthrough/README.md)을 참고한다. [RunRelayMatrix.ps1](../Tools/Economy/RunRelayMatrix.ps1)은 5개 시드에 사무실 전용, 현장 합류, 300m 이후 지름길 보조를 끈 대조군을 적용한다. 완주 여부와 지층별 기록을 함께 비교한다. [Windows.ps1](../Tools/Build/Windows.ps1)은 빌드 입력이 커밋된 상태에서 실행한다.

## 삭제 전에 확인할 경계

- 구형 저장 파일에는 제빵소 자료가 남을 수 있다. `BakerySave`는 [목욕탕](Bathhouse.md)으로 이어지는 읽기 호환 코드다. `EconomyMigration`, `ProgressionMigration`과 이전 교대 규칙을 쓰는 테스트도 별도 용도가 있다.
- Unity 생명 주기 메서드, 초기화 특성, 씬·프리팹 참조, 자동화 인수, JIT 목록은 일반 호출 검색만으로 사용 여부를 판정할 수 없다. 기존 스크립트의 `.meta`와 직렬화 필드 이름을 유지한다.
- [시뮬레이터 프로젝트](../Tools/Economy/Playthrough/Playthrough.csproj)는 런타임의 일부 파일만 컴파일한다. 새 도메인 코드를 분리하면 이 프로젝트와 Unity 양쪽에서 같은 로직이 실행되는지 확인한다. `Logs` 아래의 실험용 사본은 이 문서의 기준에서 제외한다.
