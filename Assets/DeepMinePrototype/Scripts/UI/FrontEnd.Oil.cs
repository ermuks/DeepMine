using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private const float OilFinish = OilAnimation.Finish;
        private UiKit.UiButton hubOil, oilBack, oilReplay;
        private RectTransform oilRoot;
        private OilAnimation oilArt;
        private RectTransform oilMedal;
        private Text oilTitle, oilCaption, oilYield, oilUnlock;
        private RectTransform wellOptions;
        private readonly UiKit.UiButton[] wells = new UiKit.UiButton[2];
        private readonly Text[] wellContributions = new Text[2];
        private Text wellSummary;
        private int lastSteady, lastPressure, lastLegacy, lastSamples;
        private RectTransform oilFlight, oilBoard, oilInfo, oilTrack, oilBeat;
        private Text oilDepth, oilLegend, oilMemory;
        private Image oilPortrait;
        private string oilTravel;
        private readonly string[] oilValues = new string[7], oilLabels = new string[7];
        private readonly Sprite[] oilIcons = new Sprite[7];
        private CanvasGroup oilFade;
        private float oilTime;
        private int oilStep, oilAmount;
        private bool firstShowing, examiningMine;
        private MineLampSave oilRecord;
        private RectTransform oilLamp;
        private int ShownWell => oilRecord?.well ?? w.Exploration.Well;
        private int ShownLitres => oilRecord?.litres ?? w.FirstOilLitres(ShownWell);
        // A 10-litre difference must remain visible in the two choices.
        private static string Litres(int value) =>
            value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " L";

        public bool OilEndingOpen => oilRoot != null;
        public bool OilEndingFinished => OilEndingOpen && oilTime >= OilFinish;
        internal float OilElapsed => oilTime;
        public RectTransform OilInstallRect => hubOil != null && hubOil.Rt.gameObject.activeInHierarchy ? hubOil.Rt : null;
        public RectTransform OilContinueRect => OilEndingOpen ? oilBack.Rt : null;
        public RectTransform OilReplayRect => OilEndingOpen ? oilReplay.Rt : null;
        public RectTransform OilWellRect(int index) => wellOptions != null && wellOptions.gameObject.activeInHierarchy &&
            (uint)index < 2 ? wells[index].Rt : null;

        private string WellName(int index) => index == 0
            ? DigText("안정 채유", "Steady well", "安定採油")
            : DigText("고압 채유", "Pressure well", "高圧採油");

        private string InstallCaption() => WellName(w.Exploration.Well) +
            DigText(" 확정 · 송유관 설치", " · Confirm and install pipe", "を確定・送油管を設置");

        private void RefreshOilAction()
        {
            RefreshOilGoal(officeGoal);
            // A crew discovery can happen while the office is already visible.
            // Place the choices before exposing a permanent install action.
            TickWellOptions();
            var record = w.OilPipeInstalled ? w.CaptureMineLamp() : null;
            hubOil.SetKind(w.OilPipeInstalled ? ButtonKind.Secondary : ButtonKind.Light);
            hubOil.SetText(record != null && record.litres > 0
                ? Litres(record.litres) + "   " + DigText("다시 보기", "Replay", "再生")
                : w.OilPipeInstalled ? loc.T("stage.oil_replay") : InstallCaption());
            hubOil.SetIcon(record != null && record.litres > 0
                ? MineArt.FirstOilTrophy(record.well == 1)
                : w.OilPipeInstalled ? UiKit.Ic("play") : MineArt.RockClue(FindKind.Oil));
        }

        private void TickWellOptions()
        {
            if (hubOil == null || hubRoot == null) return;
            // The survey and later replay/lantern share this row with the crew
            // launcher. Keep it centred where possible, including after a resize.
            var report = (RectTransform)hubOil.Rt.parent;
            var pos = report.anchoredPosition;
            float left = manageCrew.Rt.anchoredPosition.x + manageCrew.Rt.rect.width + 12;
            float shift = Mathf.Max(0, Mathf.Ceil(left - (hud.LogicalSize.x - HubActionWidth) * .5f));
            if (pos.x != shift) report.anchoredPosition = new Vector2(shift, pos.y);
            if (!w.CanInstallOilPipe) return;
            if (wellOptions != null)
            {
                if (lastLegacy != w.OilLegacyYield || lastSamples != w.OilSamplesUsed ||
                    lastSteady != w.FirstOilLitres(0) || lastPressure != w.FirstOilLitres(1))
                    RefreshWellOptions();
                return;
            }
            // Put both estimates above the existing install button. The free
            // default remains available if the crew made the whole descent.
            report.sizeDelta = new Vector2(HubActionWidth, 216);
            UiKit.TopStrip(hubOil.Rt, 0, 0, 164, 52);
            wellOptions = UiKit.Rect("Reservoir survey", report);
            UiKit.TopStrip(wellOptions, 28, 28, 48, 100);
            var plate = MineArt.ShiftPlate(wellOptions);
            UiKit.Stretch(plate.rectTransform, -28, -8, -28, -48);
            plate.raycastTarget = true;
            var discovery = UiKit.Bold(wellOptions, DigText("유전 발견!", "Oil struck!", "油田発見！"),
                Theme.F32, Theme.Amber, TextAnchor.MiddleCenter);
            discovery.name = "Oil discovery";
            UiKit.TopStrip(discovery.rectTransform, 0, 0, -43, 42);
            wellSummary = UiKit.Line(wellOptions, "", Theme.F15, Theme.Bone, TextAnchor.MiddleCenter);
            UiKit.TopStrip(wellSummary.rectTransform, 0, 0, 0, 24);
            for (int i = 0; i < 2; ++i)
            {
                int index = i;
                var line = UiKit.Line(wellOptions, "", Theme.F15, i==0 ? Theme.Amber : Theme.Info, TextAnchor.MiddleCenter);
                line.name = i==0 ? "Haul yield" : "Chain yield";
                wellContributions[i] = line;
                UiKit.TopLeft(line.rectTransform, i * 302, 24, 290, 24);
                wells[i] = UiKit.Button(wellOptions, MineArt.RockClue(FindKind.Oil), "",
                    Theme.F18, ButtonKind.Secondary, () => ChooseWell(index));
                UiKit.TopLeft(wells[i].Rt, i * 302, 50, 290, 50);
                MineArt.ShiftButton(wells[i]);
                wells[i].SetSelectedColors(Theme.Amber,Theme.OnAmber);
            }
            RefreshWellOptions();
        }

        private void RefreshWellOptions()
        {
            lastLegacy = w.OilLegacyYield;
            lastSamples = w.OilSamplesUsed;
            lastSteady = w.FirstOilLitres(0);
            lastPressure = w.FirstOilLitres(1);
            wellSummary.text = DigText("시료 ", "Samples ", "試料 ") + lastSamples + "/" + GameWorld.SurveyLimit +
                (lastLegacy > 0 ? "   ·   " + DigText("이전 기록 +", "Legacy +", "旧記録 +") + lastLegacy + " L" : "") +
                "   ·   " +
                (w.Exploration.Well == 1 ? DigText("물보라 등잔", "Spray lantern", "しぶきの灯り") :
                    DigText("황동 등잔", "Brass lantern", "真鍮の灯り"));
            wellContributions[0].text = DigText("운반 지름길 ", "Haul routes ", "運搬の近道 ") + w.OilRoutes +
                "/" + GameWorld.OilRouteLimit + "   +" + w.OilRoutes * GameWorld.LitresPerRoute + " L";
            wellContributions[1].text = DigText("직접 연쇄 ", "Pick chains ", "手掘りの連鎖 ") + w.OilChains +
                "/" + GameWorld.OilChainLimit + "   +" + w.OilChains + " L";
            wells[0].SetText(WellName(0) + " " + Litres(lastSteady));
            wells[1].SetText(WellName(1) + " " + Litres(lastPressure));
            for (int i = 0; i < wells.Length; ++i)
            {
                bool selected = i == w.Exploration.Well;
                wells[i].SetIcon(selected ? UiKit.Ic("check") : MineArt.RockClue(FindKind.Oil));
                wells[i].SetSelected(selected, true);
            }
            wells[0].Tip(WellName(0), null,
                DigText("내가 뚫은 길을 짐 든 인부가 처음 쓰면 +7 L\n기본 720 L · 시료당 +56 L",
                    "First loaded crossing of a path you dug +7 L\nBase 720 L · +56 L per sample",
                    "自分で掘った道を荷物が通ると初回 +7 L\n基本 720 L · 試料ごとに +56 L"));
            wells[1].Tip(WellName(1), null,
                DigText("직접 일으킨 연쇄마다 +1 L\n기본 420 L · 시료당 +140 L",
                    "Each chain you trigger +1 L\nBase 420 L · +140 L per sample",
                    "手掘りの連鎖ごとに +1 L\n基本 420 L · 試料ごとに +140 L"));
        }

        private void ChooseWell(int index)
        {
            if (!w.SelectWell(index)) return;
            hubOil.SetText(InstallCaption());
            RefreshWellOptions();
        }

        private void OpenOilEnding()
        {
            if (stageBusy || OilEndingOpen || !w.FinalStage || w.StagePhase != StagePhase.Hub) return;
            firstShowing = !w.OilPipeInstalled;
            if (firstShowing)
            {
                if (!w.InstallOilPipe()) return;
                if (wellOptions != null)
                {
                    wellOptions.gameObject.SetActive(false);
                    ((RectTransform)hubOil.Rt.parent).sizeDelta = new Vector2(HubActionWidth, 52);
                    UiKit.Stretch(hubOil.Rt,0,0,0,0);
                }
                // The installation is permanent even if the player skips the scene or quits mid-animation.
                host.SaveGame();
                RefreshHubUnlock();
            }
            oilRecord = w.HasOilRecord ? w.CaptureMineLamp() : null;
            hubRoot.gameObject.SetActive(false);
            hubHiddenForSheet = true;
            oilRoot = UiKit.Rect("First oil", layer);
            UiKit.Stretch(oilRoot, 0, 0, 0, 0);
            UiKit.OwnCanvas(oilRoot, true);
            var shade = UiKit.Flat("Night",oilRoot,MineArt.Ink);
            shade.raycastTarget = true;
            UiKit.Stretch(shade.rectTransform,0,0,0,0);
            oilFlight = UiKit.Rect("Mine descent",oilRoot);
            UiKit.Stretch(oilFlight,0,0,0,0);
            oilBoard = UiKit.Rect("Our first kilometre",oilRoot);
            UiKit.Center(oilBoard,0,0,1496,836);
            MineArt.ShiftPlate(oilBoard,true);
            oilFade = oilBoard.gameObject.AddComponent<CanvasGroup>();
            for (int i=0;i<4;i++) MineArt.Rivet(oilBoard,12+i%2*1466,12+i/2*806);
            var gallery = UiKit.Rect("Mine atlas",oilBoard);
            UiKit.TopLeft(gallery,38,95,895,562);
            oilArt = new OilAnimation(oilFlight,gallery,w,ShownWell==1,InspectOilMine);
            oilTravel = (w.ColonyMeters*.001).ToString("N2",System.Globalization.CultureInfo.InvariantCulture)+" km";
            string hauls = DigText("누적 운반 ", "Loaded travel ", "累計運搬 ") + oilTravel;
            WorkerAgent oilMiner = null;
            foreach (var a in w.Crew.Workers)
                if (!a.Dismissing && a.LifetimeCellsMined > (oilMiner?.LifetimeCellsMined ?? 0)) oilMiner = a;

            var heading = FieldText(oilBoard,DigText("우리가 뚫은 1,000 m","Our first 1,000 m","みんなで掘った1,000 m"),
                38,20,570,60,38,Theme.Amber);
            heading.fontStyle = FontStyle.Bold;
            FieldText(oilBoard,DigText("클릭해 확대", "Click to enlarge", "クリックで拡大"),
                570,26,362,48,Theme.F18,Theme.Bone,TextAnchor.MiddleRight);
            FieldText(oilBoard,hauls,38,678,376,47,Theme.F24,Theme.Bone);
            FieldText(oilBoard,DigText("내 운반 지름길  ", "My haul shortcuts  ", "自分の運搬の近道  ")+w.PassageCount,
                410,678,520,47,Theme.F24,Theme.Amber,TextAnchor.MiddleRight);
            CreateOilFlight();
            // Freeze the captions alongside the survey even if the office keeps working.
            for (int i=0;i<7;i++) CaptureOilMemory(i,oilMiner);

            var info = oilInfo = UiKit.Rect("Record", oilBoard);
            UiKit.TopLeft(info,974,68,480,624);
            UiKit.TopLeft(MineArt.Title(info).rectTransform, 80, 0, 320, 64);
            oilTitle = FieldText(info, "", 0, 80, 480, 50, 36, Theme.Bone, TextAnchor.MiddleCenter);
            oilTitle.name = "Oil phase";
            oilTitle.fontStyle = FontStyle.Bold;
            var meter = FieldFrame(info, "First oil meter", 0, 144, 480, 126);
            oilYield = UiKit.Bold(meter, "", 60, Theme.Amber, TextAnchor.MiddleCenter);
            oilYield.name = "Oil counter";
            UiKit.TopStrip(oilYield.rectTransform, 0, 0, 2, 78);
            oilMedal = UiKit.Icon(meter, MineArt.FirstOilTrophy(ShownWell == 1), 96, Color.white).rectTransform;
            oilMedal.name = "First oil medal";
            UiKit.Center(oilMedal, -172, 0, 96, 96);
            oilCaption = FieldText(meter, "", 14, 77, 452, 36, Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            oilCaption.name = "Oil inscription";
            UiKit.TopLeft(UiKit.Flat("Rule",info,Theme.Hairline).rectTransform,8,286,464,2);
            var earnings = oilRecord == null ? w.Wallet.LifetimeEarnedCents :
                System.Numerics.BigInteger.Parse(oilRecord.lifetimeIncome, System.Globalization.CultureInfo.InvariantCulture);
            OilStat(info, 300, "pickaxe", "stage.oil_depth", UiFmt.Length(w.StageGoalDepth));
            OilStat(info, 340, "helmet", "goal.crew", UiFmt.Count(oilRecord?.crew ?? w.Crew.ActiveCount));
            OilStat(info, 380, "coin", "goal.earned", UiFmt.Money(earnings));
            // Installation enables the proof tasks. Crafting still requires mastery, materials and payment.
            oilUnlock = FieldText(info, DigText("3단계 장비 도전 해금", "Tier III gear challenges unlocked",
                "装備ランクIIIの課題を解放"), 0, 427, 480, 36, Theme.F18, Theme.Positive, TextAnchor.MiddleCenter);
            oilUnlock.name = "Oil gear challenges";
            string souvenir = w.HasLamp ? LampCaption : DigText("등잔에 갱도 새기기",
                "Engrave tunnels on a lantern", "坑道をランタンに刻む");
            var lamp = UiKit.Button(info, UiKit.Ic("map"), souvenir, Theme.F18, ButtonKind.Light, OpenLamp);
            MineArt.ShiftButton(lamp);
            oilLamp = lamp.Rt;
            oilLamp.name = "OilLamp";
            UiKit.TopLeft(oilLamp, 0, 470, 480, 52);

            oilReplay = UiKit.Button(info, UiKit.Ic("play"), loc.T("tut.skip"), Theme.F18,
                ButtonKind.Secondary, SkipOrReplayOil);
            UiKit.TopLeft(oilReplay.Rt, 0, 538, 202, 62);
            MineArt.ShiftButton(oilReplay);
            oilBack = UiKit.Button(info, UiKit.Ic("exit"), loc.T("stage.oil_back"), Theme.F18,
                ButtonKind.Secondary, () => StageBack());
            UiKit.TopLeft(oilBack.Rt, 218, 538, 262, 62);
            MineArt.ShiftButton(oilBack);
            SetOilTime(DeviceSettings.ReduceMotion ? OilFinish : 0f);
            if (DeviceSettings.ReduceMotion) MineAudio.Cue(firstShowing ? "install" : "open");
            else MineAudio.StartOilEnding(ShownWell == 1);
        }

        private void OilStat(RectTransform parent, float y, string icon, string key, string value)
        {
            UiKit.TopLeft(UiKit.Icon(parent, UiKit.Ic(icon), 28, Color.white).rectTransform, 10, y + 6, 28, 28);
            var title = UiKit.Line(parent, loc.T(key), Theme.F18, Theme.Mid, TextAnchor.MiddleLeft);
            UiKit.TopLeft(title.rectTransform, 52, y, 228, 40);
            var number = UiKit.Line(parent, value, Theme.F24, Theme.Bone, TextAnchor.MiddleRight);
            UiKit.TopLeft(number.rectTransform, 268, y, 202, 40);
        }

        private void InspectOilMine(float target)
        {
            if (!OilEndingFinished) return;
            if (!examiningMine)
            {
                examiningMine=true;
                oilFlight.gameObject.SetActive(true);
                oilBoard.gameObject.SetActive(false);
                oilReplay.Rt.SetParent(oilRoot,false);
                UiKit.Place(oilReplay.Rt,Vector2.one,Vector2.one,Vector2.one,new Vector2(-40,-38),new Vector2(214,56));
                oilReplay.SetIcon(UiKit.Ic("map"));
                oilReplay.SetText(DigText("전체 갱도","Full survey","坑道全体"));
                oilReplay.SetInteractable(true);
                oilPortrait.sprite=UiKit.Ic("map");
                oilLegend.text=DigText("누적 운반 거리","Loaded travel","累計運搬距離");
                oilMemory.text=oilTravel;
            }
            float d=Mathf.Clamp(target,0,1000);
            oilArt.Travel(0,d,true);
            oilDepth.text=Mathf.RoundToInt(d).ToString("N0",System.Globalization.CultureInfo.InvariantCulture)+" m";
            UiKit.TopLeft(oilTrack,0,116,d*.32f,6);
        }

        private void EndOilInspection()
        {
            examiningMine=false;
            oilReplay.SetIcon(UiKit.Ic("play"));
            oilStep=-1;
            SetOilTime(OilFinish);
        }

        private void SkipOrReplayOil()
        {
            if (examiningMine) { EndOilInspection(); return; }
            if (!OilEndingOpen) return;
            if (DeviceSettings.ReduceMotion) return;
            if (OilEndingFinished)
            {
                firstShowing = false;
                SetOilTime(0f);
                MineAudio.StartOilEnding(ShownWell == 1);
            }
            else
            {
                MineAudio.StopOilEnding();
                SetOilTime(OilFinish);
            }
        }

        private void TickOilEnding()
        {
            if (examiningMine) oilArt.RefreshInspection();
            if (!OilEndingFinished && !host.MenuOpen && !SystemOpen)
                SetOilTime(DeviceSettings.ReduceMotion ? OilFinish : Mathf.Min(OilFinish, oilTime + UiTime.Delta));
        }

        private void CreateOilFlight()
        {
            var top = UiKit.Flat("Survey depth",oilFlight,new Color(.04f,.04f,.10f,.88f)).rectTransform;
            UiKit.TopLeft(top,40,38,320,122);
            FieldText(top,DigText("우리 광산", "OUR MINE", "私たちの鉱山")+"    /    "+w.Seed,22,8,278,32,Theme.F18,Theme.Bone);
            oilDepth = FieldText(top,"",20,32,282,80,56,Theme.Amber);
            oilDepth.name = "Oil counter";
            oilDepth.fontStyle = FontStyle.Bold;
            oilTrack = UiKit.Flat("Descent progress",top,MineArt.Brass).rectTransform;
            oilBeat = UiKit.Flat("Field memories",oilFlight,new Color(.04f,.04f,.10f,.91f)).rectTransform;
            UiKit.Place(oilBeat,Vector2.zero,Vector2.zero,Vector2.zero,new Vector2(40,40),new Vector2(482,124));
            UiKit.TopLeft(UiKit.Flat("Gilt edge",oilBeat,MineArt.Brass).rectTransform,0,0,6,124);
            oilPortrait = UiKit.Icon(oilBeat,null,92,Color.white);
            UiKit.TopLeft(oilPortrait.rectTransform,18,16,92,92);
            oilLegend = FieldText(oilBeat,"",128,15,336,38,Theme.F18,Theme.Amber);
            oilMemory = FieldText(oilBeat,"",126,46,338,62,36,Theme.Bone);
            oilMemory.fontStyle = FontStyle.Bold;
        }

        private void CaptureOilMemory(int step, WorkerAgent oilMiner)
        {
            string Cells(long cells) => cells.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)
                + DigText(" 칸", " cells", " マス");
            Sprite icon;
            string label, value;
            if (step==0)
            {
                icon=UiKit.Ic("crew");
                label=DigText("우리 인력사무소","Our crew","私たちの仲間");
                value=w.Crew.ActiveCount+DigText("명의 인부"," miners","人の鉱員");
            }
            else if (step==1)
            {
                icon=UiKit.Ic("pickaxe");
                label=DigText("소장이 직접 판 땅","Dug by you","自分で掘った土");
                value=Cells(w.Player.LifetimeCellsMined);
            }
            else if (step==2 && oilMiner!=null)
            {
                icon=MinerPortrait.Standing(oilMiner.Variant,oilMiner.Stars);
                label=DigText("최다 채굴  ·  ","Most mined  ·  ","最多採掘  ·  ")+oilMiner.Name(loc.IsKorean);
                value=Cells(oilMiner.LifetimeCellsMined);
            }
            else if (step==2 || step==3)
            {
                icon=UiKit.Ic("backpack");
                label=DigText("짐을 지고 걸어온 거리","Distance carrying ore","荷物を運んだ距離");
                value=oilTravel;
            }
            else if (step==4)
            {
                icon=UiKit.Ic("map");
                label=DigText("인부들이 쓴 내 지름길","My shortcuts used by miners","仲間が使った自分の近道");
                value=UiFmt.Count(w.PassageCount)+DigText("곳"," paths","か所");
            }
            else
            {
                icon=MineArt.RockClue(FindKind.Oil);
                label=WellName(ShownWell);
                value=step==5 ? DigText("유전 발견","Oil field","油田発見") : DigText("유전 관통!","Oil struck!","油田に到達！");
            }
            oilIcons[step]=icon;
            oilLabels[step]=label;
            oilValues[step]=value;
        }

        private void SetOilTime(float time)
        {
            bool complete = time>=OilFinish;
            bool reduced = DeviceSettings.ReduceMotion;
            bool print = time>=OilAnimation.Reveal;
            if (time<=0 || reduced) oilStep=oilAmount=-1;
            oilTime=time;
            float depth=OilAnimation.Depth(time);
            int step = complete ? 8 : print ? 7 : time>=OilAnimation.Land ? 6 :
                time>=10.24f ? 5 : time>=8.35f ? 4 : time>=6.4f ? 3 : time>=4.4f ? 2 : time>=2.3f ? 1 : 0;
            if (oilStep!=step)
            {
                oilStep=step;
                oilFlight.gameObject.SetActive(!print);
                oilBoard.gameObject.SetActive(print);
                if (!print)
                {
                    oilPortrait.sprite=oilIcons[step];
                    oilLegend.text=oilLabels[step];
                    oilMemory.text=oilValues[step];
                }
                oilLamp.gameObject.SetActive(complete);
                oilUnlock.gameObject.SetActive(complete);
                oilBack.Rt.gameObject.SetActive(complete);
                oilMedal.gameObject.SetActive(complete && oilRecord!=null);
                oilReplay.SetInteractable(!reduced);
                if (step==0)
                {
                    oilReplay.Rt.SetParent(oilRoot,false);
                    UiKit.Place(oilReplay.Rt,Vector2.one,Vector2.one,Vector2.one,new Vector2(-40,-38),new Vector2(180,56));
                    oilReplay.SetText(loc.T("tut.skip"));
                }
                if (print)
                {
                    oilReplay.Rt.SetParent(oilInfo,false);
                    UiKit.TopLeft(oilReplay.Rt,0,538,202,62);
                    oilTitle.color=Theme.Amber;
                    oilTitle.text=complete ? loc.T("stage.oil_success") : loc.T("stage.oil_pump");
                    bool medal=complete && oilRecord!=null;
                    UiKit.TopStrip(oilYield.rectTransform,medal?104:0,0,2,78);
                    UiKit.TopStrip(oilCaption.rectTransform,medal?112:14,14,77,36);
                    oilCaption.text=!complete ? WellName(ShownWell) :
                        oilRecord==null ? DigText("이전 광산 · 현재 기록","Legacy mine · Current totals","旧鉱山 · 現在の記録") :
                        firstShowing ? DigText("첫 송유 기념패 획득","First oil medal earned","初送油の記念章を獲得") :
                        DigText("첫 송유 기록","First oil record","初送油の記録");
                    if (complete) oilReplay.SetText(loc.Current==Language.Japanese ? "もう一度見る" : loc.T("stage.oil_replay"));
                }
                oilAmount=-1;
            }
            if (!print)
            {
                oilArt.Travel(time,depth);
                int d=Mathf.RoundToInt(depth);
                if (oilAmount!=d)
                {
                    oilAmount=d;
                    oilDepth.text=d.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)+" m";
                    UiKit.TopLeft(oilTrack,0,116,d*.32f,6);
                }
                return;
            }
            float fill=Mathf.SmoothStep(0,1,Mathf.InverseLerp(OilAnimation.Reveal,OilFinish-.3f,time));
            oilFade.alpha=Mathf.InverseLerp(OilAnimation.Reveal,OilAnimation.Reveal+.26f,time);
            oilArt.Print(time);
            int amount=Mathf.RoundToInt(fill*ShownLitres);
            if (amount!=oilAmount)
            {
                oilAmount=amount;
                oilYield.text=Litres(amount);
            }
        }

        private void CloseOilEnding()
        {
            if (!OilEndingOpen) return;
            MineAudio.StopOilEnding();
            oilRoot.gameObject.SetActive(false);
            Object.Destroy(oilRoot.gameObject);
            examiningMine=false;
            oilRoot = null;
            oilReplay = oilBack = null;
            oilRecord = null;
            oilLamp = null;
            oilTitle = oilCaption = oilYield = oilUnlock = null;
            oilArt = null;
            oilFlight = oilBoard = oilInfo = oilTrack = oilBeat = null;
            oilDepth = oilLegend = oilMemory = null;
            oilFade = null;
            oilPortrait = null;
            oilMedal = null;
            if (hubRoot != null && !host.MenuOpen && !SystemOpen)
            {
                hubHiddenForSheet = false;
                hubRoot.gameObject.SetActive(true);
                RefreshHubUnlock();
            }
        }
    }
}
