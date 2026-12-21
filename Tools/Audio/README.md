# Deep Mine 오디오

현재 게임은 `Assets/DeepMinePrototype/Resources/MineSound`의 48 kHz PCM 파일 99개를 읽는다. 120초 스테레오 연주곡 한 곡, 지상·동굴·비 환경음 세 개, 모노 효과음 95개다. 배경음악은 Unity에서 스트리밍하고, 화면과 배속이 바뀌어도 재생을 이어 간다. 플레이 중에는 네트워크와 API 키가 필요 없다.

## 사무실과 현장

`Resources/ShiftSound`는 기존 99개 뱅크와 별개인 48 kHz 모노 효과음 19개다. 재생 시 기존 효과음의 음량·우선순위·동시 재생 제한을 공유한다. 원본을 다시 렌더링할 때는 저장소 루트에서 Python 3과 NumPy로 `python -B Tools/Audio/Shift.py`를 실행한다. 프로젝트의 기존 소리와 VSCO 단음을 사용한다.

- `join`, `cart`, `winch`, `passage`는 현장 합류, 거점에서의 수레 하역, 보급 도착, 새 지름길의 첫 유효 통과에 대응한다. 화면에서 먼 운반음은 줄어든다. 사무실이나 설정에서 일어난 작업은 현장 복귀 때 재생하지 않는다.
- `chip`은 빠른 연속 광석 타격에서 긴 금속음 사이를 채운다. `reservoir`는 최종 유전 발견 전용이다.
- `train`, `meal`, `bathe`, `forge`, `promote`는 인부 훈련, 식사, 입욕, 제작·가공, 승진의 성공음이다.
- `AudioBankTests`는 음원 구성과 피크를 검사한다. 사운드가 필요한 PlayMode 검사는 `-dmSoundReview`로 실행한다.

## 첫 송유 엔딩

송유관을 설치하거나 연출을 다시 보면 `Resources/FirstOil`의 48 kHz 스테레오 음원이 재생된다. 사무실 음악은 재생 위치를 유지한 채 작아진다. 음악 설정은 피아노와 마림바 연주에, 효과음 설정은 갱도와 채유 소리에 적용된다. 스킵과 닫기는 엔딩 음원만 멈춘다.

| 파일 | 시작 | 길이 | 내용 |
| --- | ---: | ---: | --- |
| FirstOilScore | 0초 | 17.6초 | 갱구의 주제가 다섯 구간의 점등과 기념패에서 다시 들린다. |
| FirstOilFoley | 0초 | 17.6초 | 설치, 갱목, 채굴, 수레, 지름길, 관통, 점등, 기념패 |
| FirstOilSteady 또는 FirstOilPressure | 11.5초 | 3.6초 | 선택한 유정의 펌프 또는 분출 |

게임은 완성된 WAV를 사용한다. 음원을 다시 만들 때만 Python 3과 NumPy로 저장소 루트에서 `python Tools/Audio/FirstOil.py`를 실행한다. 프로젝트에 있는 VSCO 단음과 MineSound 녹음을 사용한다. `OilAnimation`의 연출 시각을 바꾸면 렌더러와 `AudioBankTests`의 시각도 함께 확인한다.

## 음량과 재생

- `Eleven/bank.json`은 게임 파일 이름마다 실제로 사용한 ElevenLabs 생성 ID와 레이어, 길이, 속도를 기록한다. 파일명 끝의 `_1` 등은 같은 계열의 다른 테이크다.
- 짧은 UI·발소리는 가장 큰 100 ms, 채굴과 발견은 200 ms 구간의 K 가중 에너지로 맞춘다. 음악과 환경음은 400 ms 창, 100 ms 간격의 게이트 적용 통합 음량을 쓴다. 각 목표는 −20이며 서로 다른 측정 창의 값이 청감의 완전한 일치를 보장하지 않는다. 소스 피크 상한은 −4 dBFS다.
- 게임은 동시에 울리는 효과음의 게인 합을 제한하고, 반복되는 인부 소리와 발소리보다 플레이어의 입력과 발견을 우선한다. 스킬 창, 이력서, 인부 명단, 지도, 도감은 각각 별도의 전환음을 쓴다.
- 재질별 타격과 버튼의 5 kHz 이상 에너지 비율을 −20 ~ −9 dB로 검사한다. 광석은 짧은 금속 공명을 허용하고, 말소리처럼 길게 이어지는 좁은 대역의 울림이 있는지 따로 확인한다. 구형 96개 뱅크의 기존 고역 상한은 `--check --legacy`로 검사할 수 있다.
- 버튼과 목록에 포인터를 42 ms 이상 두면 호버 소리 3종 중 하나를 재생한다. 활성화 직후의 정지 포인터와 드래그는 제외한다. `-dmSoundReview -dmHoverReview` 조합으로 타이틀에서 호버가 한 번만 울리는지 확인한다.
- `Eleven/render.cjs`는 내려받은 원본을 로컬에서만 다룬다. FFmpeg 경로와 작업 디렉터리를 인자로 준다. 해당 디렉터리의 `source/<생성 ID>.mp3`와 `Eleven/bank.json`을 사용해 master 하위 폴더를 만든다. 실제 게임 폴더에는 검수한 결과만 반영한다.

```powershell
node Tools/Audio/Eleven/render.cjs $ffmpeg $work master
node Tools/Audio/Eleven/render.cjs $ffmpeg $work verify
node Tools/Audio/check.cjs
node Tools/Audio/check-ui.cjs
node Tools/Audio/check-mining.cjs Assets/DeepMinePrototype/Resources/MineSound --check
```

Unity에서 `AudioBankTests`는 리소스와 발견 분기를 확인한다. `AudioMixPlayTests`는 별도 저장 경로로 실행하고 `-dmSoundReview -dmMixFrames <출력폴더>`를 넘기면 실제 게임 내부에서 녹음한 game.wav, events.csv, levels.csv를 남긴다. Windows 자동화의 `-dmSoundCycle`은 자연스러운 곡 반복까지 기다린다.

## 이전 제작 방식 보관 기록

아래의 기존 제작 명령은 이전 음원을 다시 쓴다. 현재 뱅크를 유지하려면 위의 검증 명령을 사용한다.

## 전달받은 WAV 7개

원본은 [Recordings/Selected](Recordings/Selected)에 48kHz 스테레오 그대로 보관한다. [selected.cjs](selected.cjs)에서 녹음의 유효 구간을 잘라 32kHz 모노로 변환하고 재생 속도, 필터, 끝부분 감쇠를 적용한다.

| 원본 | 저장 이름 | 적용 위치 |
| --- | --- | --- |
| UI 클릭.wav | click.wav | 일반 버튼 3개 변형, 설정 토글 2개 변형 |
| 화면 전환 피치 조금 더 높게하고 더 짧게.wav | change.wav | 열기·닫기, 채굴 출발·복귀. 원본 4초에서 바람이 스치는 중심을 잘라 1.12~1.19배속으로 재생한다. 파일 길이는 0.36~0.59초다. |
| 곡괭이 흙쪽.wav | earth.wav | 흙, 원유 |
| 곡괭이 모래.wav | sand.wav | 모래, 자갈. 첫 접촉 뒤에 같은 파일에서 가져온 모래 마찰을 붙인다. |
| 곡괭이 사암같은 무딘거.wav | softrock.wav | 사암·석회암·석탄·오일셰일. 막힌 벽에는 더 짧게 쓴다. |
| 곡괭이 소리.wav | stone.wav | 일반 암석, 현무암, 화강암. 약 2.21kHz의 좁은 잔향을 줄인다. |
| 곡괭이 더 단단함.wav | ore.wav | 금속 광석, 보석, 흑요석, 편마암, 감람암 |

타격마다 가장 많이 파낸 재질군 하나를 선택한다. 플레이어와 작업자는 재질별 원음 한 개에서 재생 속도와 감쇠를 달리한 6개 변형을 섞어 한 번씩 소진한다. 한 묶음이 끝난 직후에도 방금 들은 소리는 건너뛴다. 런타임 피치 변화는 ±1.2%다. 곡괭이가 닿기 전에 나는 바람은 [mining.cjs](mining.cjs)에서 따로 만든다.

판매·채용·가방 알림 같은 개별 행동은 [recordings.cjs](recordings.cjs)의 소품 녹음을 유지한다. [Credits.txt](Credits.txt)는 Windows 빌드에 `Licenses/Audio.txt`로 포함한다.

## 게임에서 들려야 하는 것

| 장면 | 기존 문제 | 적용한 기준 |
| --- | --- | --- |
| 메뉴와 설정 | 여러 버튼에 같은 방식으로 음높이가 바뀌는 전자음이 들어갔다. | 화면 전환 또는 전용 효과가 있으면 같은 프레임의 일반 클릭은 생략한다. |
| 채굴 | 반복 타격이 인위적으로 들리고 재질 구분이 어려웠다. | 흙과 모래를 분리하고 암석은 무딘 소리, 일반 타격, 단단한 타격으로 나눈다. |
| 동료와 지하 | 2.12초짜리 폭발의 저음이 연달아 겹쳤다. | 폭발은 1.04초로 줄이고, 짧은 간격의 후속 폭발은 더 작게 낸다. 동굴 바람 사이에 물방울과 잔돌이 드문드문 들린다. |
| 배경음악 | 발현악기의 일정한 분산화음이 채굴 리듬과 겹쳤고 광산에서는 620Hz 위를 강하게 깎았다. | 피아노와 마림바를 같은 오디오 시각에 시작한다. 깊이 내려갈수록 마림바가 먼저 작아진다. 곡이 끝나면 채굴 중 26~50초, 그 외에는 8~15초간 환경음과 효과음만 남긴다. |

메뉴와 거점에서는 음악을 조금 더 앞으로 꺼낸다. 설정은 기존 F10의 전체, 음악, 효과음, 환경음 슬라이더를 그대로 쓴다. 슬라이더를 드래그하는 동안 매 프레임 소리를 내지 않는다.

## 비교한 설계

- [Stardew Valley 개발자 기록](https://www.stardewvalley.net/dev-update-16/)에서 곡 사이에 환경음을 들려주는 방식을 참고했다. 반복 작업 중 쉴 틈을 주고, 배경음이 비는 시간에도 장소의 소리를 유지한다.
- [A Short Hike 제작기](https://blog.playstation.com/?p=351732)에서 위치에 따라 악기별 음량을 바꾸는 방식을 참고했다. 지하로 내려갈 때 선율이 갑자기 처음으로 돌아가지 않는다.
- [Minetest Game의 실제 재질별 설정](https://github.com/luanti-org/minetest_game/blob/master/mods/default/functions.lua#L14-L45)에서는 암석 발걸음과 채굴 완료음의 게인이 각각 0.2와 1.0이고, 흙은 0.25와 1.0이다. Deep Mine은 발걸음과 타격의 음원 자체가 달라 별도로 균형을 맞췄다.
- [A Little to the Left 제작진 인터뷰](https://www.gamedeveloper.com/design/the-methodical-catharsis-of-tidying-in-a-little-to-the-left)의 재질에 따른 조작 피드백을 참고했다. 이력서와 고용은 종이가 스치는 소리에 나무가 닿는지로 구분했다.
- [Factorio 개발자 기록](https://www.factorio.com/blog/post/fff-396)에서 짧은 효과를 동작에 맞추는 방식을 살폈다. 이 프로젝트는 휘두르기, 실제 타격, 획득 시점을 구분한다. 여러 재질을 한 번에 파면 채굴 칸 수가 가장 많은 재질 하나만 울린다. 작업자 타격은 0.30초당 한 번으로 제한하며 플레이어 타격 직후 0.25초는 쉰다.

다른 게임의 음원은 사용하지 않았다. 수치 검사는 이 프로젝트의 WAV와 Unity 리스너 출력에만 적용했다.

## 악보와 렌더링

에드워드 맥도웰의 [《숲의 스케치》 1번 〈들장미에게〉](https://archive.org/details/woodlandsketches02macd/page/n5/mode/2up) 1~20마디와 29~51마디를 느리게 편곡했다. 1896년 초판 계열의 슈미트 47번 악보 2~3쪽에 있는 선율과 화음에서 중간 성부를 덜어내고 음역이 크게 올라가는 대목을 생략했다. 해당 인쇄본에는 1924년 갱신 표시가 있다. 두 악기 모두 [Versilian Studios의 VSCO 2 Community Edition](https://versilian-studios.com/vsco-community/) 단음 샘플을 사용한다. CC0 원문은 [VSCO/LICENSE.txt](VSCO/LICENSE.txt)에 있다.

VSCO 폴더에는 Upright Nr1의 pp RR1 일곱 음과 Marimba Outrigger의 네 음이 들어 있다. 원본 스테레오를 모노로 합치고 첫 4초와 2초만 각각 남긴 뒤 음량과 끝부분을 정리했다. 파일명 숫자는 MIDI 기준음이다. 두 파트는 스트리밍하고 환경음은 압축 상태로 유지하며 짧은 효과음은 메모리에 디코딩한다.

프로젝트 루트에서 아래 명령으로 70개 효과음, 3개 환경음, 2개 음악 파트를 다시 만든다. 외부 패키지나 다운로드가 필요 없다.

```sh
node Tools/Audio/foley.cjs
node Tools/Audio/woodland.cjs
node Tools/Audio/check.cjs
node Tools/Audio/check-mining.cjs Assets/DeepMinePrototype/Resources/MineSound --check
node Tools/Audio/check-ui.cjs
```

## 검수 방법

제품 녹음에는 별도 음량 보정을 하지 않는다. 재질 비교 순서는 흙, 모래, 무딘 암석, 일반 암석, 단단한 광물이다. 약 0.43초 간격으로 각각 6회, 다음에는 같은 순서로 약 0.18초 간격으로 각각 6회 재생한다.

`node Tools/Audio/foley.cjs --mining-only`로 채굴 관련 효과음 35개만 다시 만든다. UI 녹음 22개만 다시 만들 때는 `--ui-only`를 쓴다.

`check-ui.cjs`는 짧은 동작을 10ms, 저음이 점진적으로 커지는 전환음을 40ms 창으로 측정한다. 마지막 10ms의 무음과 두 번째 강한 타격이 없는지 검사한다. 클릭과 토글은 원음의 공격 구간과 상관계수 0.95 이상을 요구한다. 전환음은 길이 600ms 이내, 최대치 도달 70~240ms, 양 끝의 감쇠를 검사한다. 기존 소품음에는 주기성 검사를 유지한다.

Windows 플레이어에 아래 옵션을 추가한다. 저장 폴더는 매번 새 임시 경로를 쓴다. 이 모드는 조작과 자금을 주입하며, 마이크나 운영체제 전체 출력에 접근하지 않고 게임의 스테레오 리스너만 기록한다. `-dmMaterialReview`를 넣으면 전체 플레이 녹음을 저장한 후 배경음을 끄고 재질별 타격 60회를 `materials` 폴더에 별도로 녹음한다. 곡이 끝나고 다시 시작할 때까지 재생 위치도 확인하려면 `-dmSoundCycle`을 추가한다.

```text
-batchmode -dmOffscreen 1600x900 -dmChangeShots <결과폴더> -dmNewGame -dmNoMenu -dmPixelReview -dmSoundReview -dmSaveDir <빈폴더> -dmMaterialReview
```

```sh
node Tools/Audio/check.cjs <결과폴더>
node Tools/Audio/check-mining.cjs Assets/DeepMinePrototype/Resources/MineSound --check
```

- 주파수 분석은 32ms 한 창을 8ms씩 옮기며 측정한다. 대역별 에너지를 전체로 나눈 뒤 같은 재질의 비율을 평균한다. 250Hz 미만은 백분율, 고역은 dB로 표시한다.
- 예전에는 2.5kHz 이상이 −23dB보다 작으면 통과했다. 현재는 반복 타격과 이동의 경우 −22~−10dB 범위와 저음 비중 45% 이하를 모두 요구한다. 모든 효과음과 환경음, 동시 재생 시험에서 2.5kHz 이상은 −10dB 이하, 5kHz 이상은 −22dB 이하로 제한한다.
- Ring은 1kHz 위에서 주변 600Hz의 55% 이상이 약 100Hz 폭에 네 번 연속 몰리는지 검사한다. 가장 큰 프레임 대비 −21dB를 넘으면 실패한다. 음악이 포함된 구간은 기악음이 길게 유지되므로 별도 표시한다.
- 이 한계값은 프로젝트 회귀 검사 기준이다. 실제로 편안하게 들리는지는 버튼 연타, 한 번의 채굴, 작업자와 함께하는 지하 구간을 각각 들어보고 판단한다.
