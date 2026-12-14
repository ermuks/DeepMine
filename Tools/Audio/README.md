# Deep Mine 오디오

[채굴음 비교](../../Validation/FieldMine/materials/game.wav) · [실제 게임 출력](../../Validation/FieldMine/game.wav) · [측정 결과](../../Validation/FieldMine/frequencies.txt) · [녹음과 악보 출처](Credits.txt)

## 채굴 녹음

비교 녹음은 흙, 돌, 광석을 차례로 여섯 번씩 캔다. 먼저 약 0.43초 간격으로 듣고, 8.6초부터 같은 순서를 약 0.18초 간격으로 듣는다. 게임의 오디오 리스너에서 녹음한 실제 시각과 클립 이름은 [재생 기록](../../Validation/FieldMine/materials/events.csv)에 있다.

| 재질과 동작 | 실제 녹음과 편집 |
| --- | --- |
| 흙 | [모종삽이 부드러운 흙을 파는 소리](https://freesound.org/people/dhallcomposer/sounds/696531/)에 [삽이 흙과 자갈을 긁는 소리](https://freesound.org/people/guyburns/sounds/558413/)를 작게 섞었다. |
| 돌 | [돌끼리 부딪치는 소리](https://freesound.org/people/Nox_Sound/sounds/567701/)에 [돌이 쪼개지는 소리](https://freesound.org/people/SoundCollectah/sounds/109360/)와 [자갈이 구르는 소리](https://freesound.org/people/mananimal/sounds/252028/)를 더했다. |
| 광석 | [정원용 곡괭이](https://freesound.org/people/Sadiquecat/sounds/855629/)와 [곡괭이가 바위를 치는 녹음](https://freesound.org/people/guyburns/sounds/558412/)을 바탕으로 광석의 질감을 표현했다. 33~48ms 뒤에 작은 돌이 부딪치고 잔자갈이 흩어진다. |
| 휘두르기와 막힌 벽 | [막대가 공기를 가르는 소리](https://freesound.org/people/Sadiquecat/sounds/802470/)와 rubberduck의 air_03을 섞었다. 막힌 벽에는 [짧은 돌 타격](https://freesound.org/people/aerror/sounds/350749/)을 썼다. |

채굴에 추가한 CC0 녹음 9개의 발췌 구간 48개를 32kHz 모노 PCM으로 보관했다. [takes.csv](Recordings/Mining/takes.csv)에 원본 번호와 시작 시각, 길이를 밀리초로 기록했다. [mining.cjs](mining.cjs)에서 각 타격의 에너지를 200ms 기준으로 맞춘다. 게임에서는 플레이어와 작업자가 재질마다 여섯 가지를 섞어 한 번씩 소진한다. 한 묶음이 끝난 직후에도 방금 들은 소리는 건너뛴다. 음높이 변화는 ±1.2% 이내다.

## 버튼과 화면 전환 녹음

[새 버튼음](../../Validation/FoleyUI/after-ui.wav) · [이전 버튼음](../../Validation/FoleyUI/before-ui.wav) · [연속 클릭](../../Validation/FoleyUI/after-rapid.wav)

버튼, 화면 전환, 판매와 가방 알림에 쓰는 22개 효과음은 실물 녹음에서 잘라 쓴다. [recordings.cjs](recordings.cjs)에 각 구간의 시작과 끝, 재생 속도, 음량, 필터 설정이 있다. [Recordings](Recordings)에는 20개 원본을 모노 32kHz PCM으로 변환해 보관했다.

| 동작 | 사용한 녹음 |
| --- | --- |
| 기본 클릭 | [Wuzzy의 나무 주사위](https://opengameart.org/content/wooden-dice-on-wodden-table-roll)에서 튀기 전의 한 번의 접촉과 작게 스치는 종이 |
| 스위치, 열기와 닫기 | rubberduck의 [스위치와 나무](https://opengameart.org/content/100-cc0-sfx-2), [나무 상자](https://opengameart.org/node/85570) |
| 이력서와 고용 | 서로 다른 종이 마찰과 나무 접촉 |
| 강화 | 도구가 닿는 소리와 [dawith의 금속 뚜껑](https://opengameart.org/content/zippo-click-sound) |
| 판매와 완료 | [Jesús Lastra의 동전 녹음](https://opengameart.org/content/coins-sounds)과 나무 또는 종이 |
| 가방 알림 | 종이, 작은 돌과 나무 상자 |

동전 녹음에는 [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/)이 적용된다. 나머지 소품 녹음은 CC0이다. 빌드에는 [Credits.txt](Credits.txt)를 `Licenses/Audio.txt`로 포함한다.

## 게임에서 들려야 하는 것

| 장면 | 기존 문제 | 적용한 기준 |
| --- | --- | --- |
| 메뉴와 설정 | 여러 버튼에 같은 방식으로 음높이가 바뀌는 전자음이 들어갔다. | 자주 누르는 버튼은 서로 다른 나무 주사위 접촉 세 가지를 번갈아 쓴다. 화면 전환에는 한 번의 움직임만 남긴다. |
| 채굴 | 반복 타격이 인위적으로 들리고 재질 구분이 어려웠다. | 흙은 길게 스치는 결, 돌은 묵직한 접촉, 광석은 짧은 곡괭이 타격과 작은 파편으로 구분한다. |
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

프로젝트 루트에서 아래 명령으로 58개 효과음, 3개 환경음, 2개 음악 파트를 다시 만든다. 외부 패키지나 다운로드가 필요 없다.

```sh
node Tools/Audio/foley.cjs
node Tools/Audio/woodland.cjs
node Tools/Audio/check.cjs
node Tools/Audio/check-mining.cjs Assets/DeepMinePrototype/Resources/MineSound --check
node Tools/Audio/check-ui.cjs
node Validation/ClearMine/preview.cjs --foley-ui
```

## 검수 방법

9초 버튼음 비교는 같은 순서와 시각으로 재생하고 전체 K 가중 RMS를 맞췄다. 게임 녹음은 음량을 보정하지 않는다. 자동 플레이에서는 작업자나 폭발 시점이 조금씩 달라질 수 있다.

`node Tools/Audio/foley.cjs --mining-only`로 채굴 관련 효과음 23개만 다시 만든다. UI 녹음 22개만 다시 만들 때는 `--ui-only`를 쓴다.

`check-ui.cjs`는 22개 효과음의 음량을 10ms씩 묶어 1ms 간격으로 본다. 가방 획득음은 타격 후 125ms의 대기 구간을 제외한다. 최대 음량 구간이 50ms 뒤에 나오거나, 소리가 최대치에서 10dB 이상 줄어든 뒤 다시 최대치의 6dB 이내로 튀면 실패한다. 파일 끝 10ms의 무음도 확인한다. 이전 전자음과 유사한 소리를 찾기 위해 1~4ms 시차의 자기상관 최댓값이 0.45 이상이면 표시한다. 이는 프로젝트용 검사이며 청취 평가를 대신하지 않는다. 게임 출력 검사는 클릭 전후 60ms 안에 다른 버튼음이 겹치거나 출발 직전 0.5초 안에 기본 클릭음이 끼는지 확인한다.

Windows 플레이어에 아래 옵션을 추가한다. 저장 폴더는 매번 새 임시 경로를 쓴다. 이 모드는 조작과 자금을 주입하며, 마이크나 운영체제 전체 출력에 접근하지 않고 게임의 스테레오 리스너만 기록한다. `-dmMaterialReview`를 넣으면 전체 플레이 녹음을 저장한 후 배경음을 끄고 재질별 타격 36회를 `materials` 폴더에 별도로 녹음한다. 곡이 끝나고 다시 시작할 때까지 재생 위치도 확인하려면 `-dmSoundCycle`을 추가한다.

```text
-batchmode -dmOffscreen 1600x900 -dmChangeShots <결과폴더> -dmNewGame -dmNoMenu -dmPixelReview -dmSoundReview -dmSaveDir <빈폴더> -dmMaterialReview
```

```sh
node Tools/Audio/check.cjs Validation/FieldMine
node Tools/Audio/check-mining.cjs Backups/Before-FieldMine-9c36/MineSound Assets/DeepMinePrototype/Resources/MineSound Validation/FieldMine --check
```

- 주파수 분석은 32ms 한 창을 8ms씩 옮기며 측정한다. 대역별 에너지를 전체로 나눈 뒤 같은 재질의 비율을 평균한다. 250Hz 미만은 백분율, 고역은 dB로 표시한다.
- 예전에는 2.5kHz 이상이 −23dB보다 작으면 통과했다. 현재는 반복 타격과 이동의 경우 −22~−10dB 범위와 저음 비중 45% 이하를 모두 요구한다. 모든 효과음과 환경음, 동시 재생 시험에서 2.5kHz 이상은 −10dB 이하, 5kHz 이상은 −22dB 이하로 제한한다.
- Ring은 1kHz 위에서 주변 600Hz의 55% 이상이 약 100Hz 폭에 네 번 연속 몰리는지 검사한다. 가장 큰 프레임 대비 −21dB를 넘으면 실패한다. 음악이 포함된 구간은 기악음이 길게 유지되므로 별도 표시한다.
- 이 한계값은 프로젝트 회귀 검사 기준이다. 실제로 편안하게 들리는지는 버튼 연타, 한 번의 채굴, 작업자와 함께하는 지하 구간을 각각 들어보고 판단한다.
