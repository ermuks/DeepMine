using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private const float OilFinish = 4.8f;
        private UiKit.UiButton hubOil, oilBack, oilReplay;
        private RectTransform oilRoot;
        private Image oilTube, oilJet;
        private RectTransform oilTip, risingOil, crossingOil, tankOil;
        private Text oilTitle, oilCaption, oilYield;
        private RectTransform wellOptions;
        private readonly UiKit.UiButton[] wells = new UiKit.UiButton[2];
        private readonly Text[] wellContributions = new Text[2];
        private Text wellSummary;
        private int lastSteady, lastPressure, lastLegacy, lastSamples;
        private readonly RectTransform[] oilSpray = new RectTransform[18];
        private readonly RectTransform[] wellLights = new RectTransform[8];
        private UiKit.Bar oilBar;
        private float oilTime;
        private int oilStep, oilMeters;
        private MineLampSave oilRecord;
        private RectTransform oilLamp;
        private int ShownWell => oilRecord?.well ?? w.Exploration.Well;
        private int ShownLitres => oilRecord?.litres ?? w.FirstOilLitres(ShownWell);
        // A 10-litre difference must remain visible in the two choices.
        private static string Litres(int value) =>
            value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " L";

        public bool OilEndingOpen => oilRoot != null;
        public bool OilEndingFinished => OilEndingOpen && oilTime >= OilFinish;
        public RectTransform OilInstallRect => hubOil != null && hubOil.Rt.gameObject.activeInHierarchy ? hubOil.Rt : null;
        public RectTransform OilContinueRect => OilEndingOpen ? oilBack.Rt : null;
        public RectTransform OilReplayRect => OilEndingOpen ? oilReplay.Rt : null;
        public RectTransform OilWellRect(int index) => wellOptions != null && wellOptions.gameObject.activeInHierarchy &&
            (uint)index < 2 ? wells[index].Rt : null;

        private string WellName(int index) => index == 0
            ? DigText("대량 채취·점등", "Steady·Lights", "大量採取・点灯")
            : DigText("고압 분출 쇼", "Geyser show", "高圧噴出ショー");

        private void TickWellOptions()
        {
            if (hubOil == null || hubRoot == null || !w.CanInstallOilPipe) return;
            if (wellOptions != null)
            {
                if (lastLegacy != w.OilLegacyYield || lastSamples != w.OilSamplesUsed ||
                    lastSteady != w.FirstOilLitres(0) || lastPressure != w.FirstOilLitres(1))
                    RefreshWellOptions();
                return;
            }
            // Put both estimates above the existing install button. The free
            // default remains available if the crew made the whole descent.
            var report = (RectTransform)hubOil.Rt.parent;
            report.sizeDelta = new Vector2(HubActionWidth, 176);
            UiKit.TopStrip(hubOil.Rt, 0, 0, 124, 52);
            wellOptions = UiKit.Rect("Reservoir survey", report);
            UiKit.TopStrip(wellOptions, 28, 28, 8, 100);
            var plate = MineArt.ShiftPlate(wellOptions);
            UiKit.Stretch(plate.rectTransform,-28,-8,-28,-8);
            plate.raycastTarget = true;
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
                wells[i].SetSelected(w.Exploration.Well == i, true);
            }
            RefreshWellOptions();
        }

        private void RefreshWellOptions()
        {
            lastLegacy = w.OilLegacyYield;
            lastSamples = w.OilSamplesUsed;
            lastSteady = w.FirstOilLitres(0);
            lastPressure = w.FirstOilLitres(1);
            wellSummary.text = DigText("원유 시료 ", "Oil samples ", "原油の試料 ") + lastSamples + "/" + GameWorld.SurveyLimit +
                (lastLegacy > 0 ? "   ·   " + DigText("이전 기록 +", "Legacy +", "旧記録 +") + lastLegacy + " L" : "") +
                "   ·   " +
                (w.Exploration.Well == 1 ? DigText("물보라 등잔", "Spray lantern", "しぶきの灯り") :
                    DigText("황동 등잔", "Brass lantern", "真鍮の灯り"));
            wellContributions[0].text = DigText("인부가 쓴 길 ", "Haul routes ", "運搬に使った道 ") + w.OilRoutes +
                "/" + GameWorld.OilRouteLimit + "   +" + w.OilRoutes * GameWorld.LitresPerRoute + " L";
            wellContributions[1].text = DigText("직접 연쇄 ", "Pick chains ", "手掘りの連鎖 ") + w.OilChains +
                "/" + GameWorld.OilChainLimit + "   +" + w.OilChains + " L";
            wells[0].SetText(WellName(0) + " " + Litres(lastSteady));
            wells[1].SetText(WellName(1) + " " + Litres(lastPressure));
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
            for (int i = 0; i < wells.Length; ++i) wells[i].SetSelected(i == index);
            RefreshWellOptions();
        }

        private void OpenOilEnding()
        {
            if (stageBusy || OilEndingOpen || !w.FinalStage || w.StagePhase != StagePhase.Hub) return;
            if (!w.OilPipeInstalled)
            {
                if (!w.InstallOilPipe()) return;
                MineAudio.Cue("install");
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
            else MineAudio.Cue("open");
            oilRecord = w.HasOilRecord ? w.CaptureMineLamp() : null;
            hubRoot.gameObject.SetActive(false);
            hubHiddenForSheet = true;
            oilRoot = UiKit.Rect("First oil", layer);
            UiKit.Stretch(oilRoot, 0, 0, 0, 0);
            UiKit.OwnCanvas(oilRoot, true);
            MineArt.SurfaceView(oilRoot);
            var shade = UiKit.Flat("Dusk", oilRoot, new Color(.05f, .04f, .12f, .70f));
            shade.raycastTarget = true;
            UiKit.Stretch(shade.rectTransform, 0, 0, 0, 0);
            var board = UiKit.Rect("Oil field", oilRoot);
            UiKit.Center(board, 0, 0, 1272, 684);
            MineArt.ShiftPlate(board, true);
            for (int i = 0; i < 4; i++) MineArt.Rivet(board, 12 + i % 2 * 1242, 12 + i / 2 * 654);

            var art = UiKit.Rect("From the reservoir to the surface", board);
            UiKit.TopLeft(art, 30, 30, 672, 624);
            UiKit.Stretch(MineArt.Frame(art, MineArt.Ink).rectTransform, -6, -6, -6, -6);
            UiKit.Stretch(UiKit.Icon(art, MineArt.OilPanorama(), 672, Color.white).rectTransform, 0, 0, 0, 0);
            oilTube = UiKit.Icon(art, MineArt.OilCasing(), 48, Color.white);
            UiKit.TopLeft(oilTube.rectTransform, 94 * 3, 78 * 3, 16 * 3, 106 * 3);
            oilTube.type = Image.Type.Filled;
            oilTube.fillMethod = Image.FillMethod.Vertical;
            oilTube.fillOrigin = (int)Image.OriginVertical.Top;
            oilTip = UiKit.Icon(art, MineArt.OilIntake(), 60, Color.white).rectTransform;
            risingOil = UiKit.Flat("Oil up the well", art, MineArt.Paint(0xffad42)).rectTransform;
            crossingOil = UiKit.Flat("Oil to the tank", art, MineArt.Paint(0xffad42)).rectTransform;
            tankOil = UiKit.Flat("Sight glass", art, MineArt.Paint(0xf49b35)).rectTransform;
            if (ShownWell == 1)
            {
                oilJet = UiKit.Icon(art, MineArt.OilFountain(), 102, Color.white);
                UiKit.TopLeft(oilJet.rectTransform, 161 * 3, 12 * 3, 34 * 3, 30 * 3);
                oilJet.type = Image.Type.Filled;
                oilJet.fillMethod = Image.FillMethod.Vertical;
                oilJet.fillOrigin = (int)Image.OriginVertical.Bottom;
                for (int i = 0; i < oilSpray.Length; ++i)
                {
                    var drop = UiKit.Icon(art, MineArt.OilDrop(), 12, Color.white);
                    drop.name = "Oil spray";
                    oilSpray[i] = drop.rectTransform;
                }
            }
            else
            {
                for (int i = 0; i < wellLights.Length; ++i)
                {
                    var bulb = UiKit.Flat("Derrick light", art, MineArt.Paint(i % 2 == 0 ? 0xffdd7a : 0xffefa9));
                    wellLights[i] = bulb.rectTransform;
                    int level = i / 2;
                    int x = 81 + 4 * level;
                    UiKit.TopLeft(wellLights[i], (i % 2 == 0 ? x : 201 - x) * 3, (62 - 15 * level) * 3, 9, 9);
                }
            }
            var glint = UiKit.Flat("Meniscus", tankOil, MineArt.Paint(0xffee9d));
            UiKit.TopStrip(glint.rectTransform, 0, 0, 0, 3);
            for (int i = 0; i < 3; i++)
            {
                var mark = UiKit.Line(art, i == 0 ? "0 m" : i == 1 ? "500 m" : "1,000 m",
                    Theme.F18, Theme.Bone, TextAnchor.MiddleRight);
                UiKit.TopLeft(mark.rectTransform, 10, 78 * 3 - 15 + i * 159, 88, 30);
            }

            var info = UiKit.Rect("Record", board);
            UiKit.TopLeft(info, 744, 30, 480, 624);
            UiKit.TopLeft(MineArt.Title(info).rectTransform, 40, 6, 400, 80);
            oilTitle = UiKit.Line(info, "", 30, Theme.Amber, TextAnchor.MiddleCenter);
            UiKit.TopStrip(oilTitle.rectTransform, 0, 0, 102, 48);
            oilCaption = UiKit.Line(info, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            UiKit.TopStrip(oilCaption.rectTransform, 0, 0, 152, 36);
            oilBar = UiKit.MakeBar(info, Theme.Positive);
            UiKit.TopStrip(UiKit.BarRect(oilBar), 4, 4, 198, 14);
            var earnings = oilRecord == null ? w.Wallet.LifetimeEarnedCents :
                System.Numerics.BigInteger.Parse(oilRecord.lifetimeIncome, System.Globalization.CultureInfo.InvariantCulture);
            OilStat(info, 234, "pickaxe", "stage.oil_depth", UiFmt.Length(w.StageGoalDepth));
            OilStat(info, 294, "helmet", "goal.crew", UiFmt.Count(oilRecord?.crew ?? w.Crew.ActiveCount));
            OilStat(info, 354, "coin", "goal.earned", UiFmt.Money(earnings));
            oilYield = UiKit.Line(info, WellName(ShownWell) + "  ·  " +
                Litres(ShownLitres), Theme.F18, Theme.Positive, TextAnchor.MiddleCenter);
            UiKit.TopStrip(oilYield.rectTransform, 0, 0, 420, 36);
            var lamp = UiKit.Button(info, UiKit.Ic("map"), LampCaption, Theme.F18, ButtonKind.Secondary, OpenLamp);
            MineArt.ShiftButton(lamp);
            oilLamp = lamp.Rt;
            oilLamp.name = "OilLamp";
            UiKit.TopLeft(oilLamp, 0, 470, 480, 52);

            oilReplay = UiKit.Button(info, UiKit.Ic("play"), loc.T("tut.skip"), Theme.F18,
                ButtonKind.Secondary, SkipOrReplayOil);
            UiKit.TopLeft(oilReplay.Rt, 0, 538, 202, 62);
            MineArt.ShiftButton(oilReplay);
            oilBack = UiKit.Button(info, UiKit.Ic("exit"), loc.T("stage.oil_back"), Theme.F18,
                ButtonKind.Light, () => StageBack());
            UiKit.TopLeft(oilBack.Rt, 218, 538, 262, 62);
            MineArt.ShiftButton(oilBack);
            SetOilTime(DeviceSettings.ReduceMotion ? OilFinish : 0f);
        }

        private void OilStat(RectTransform parent, float y, string icon, string key, string value)
        {
            UiKit.TopLeft(UiKit.Icon(parent, UiKit.Ic(icon), 28, Color.white).rectTransform, 10, y + 6, 28, 28);
            var title = UiKit.Line(parent, loc.T(key), Theme.F18, Theme.Mid, TextAnchor.MiddleLeft);
            UiKit.TopLeft(title.rectTransform, 52, y, 228, 40);
            var number = UiKit.Line(parent, value, Theme.F24, Theme.Bone, TextAnchor.MiddleRight);
            UiKit.TopLeft(number.rectTransform, 268, y, 202, 40);
        }

        private void SkipOrReplayOil()
        {
            if (!OilEndingOpen) return;
            SetOilTime(OilEndingFinished ? 0f : OilFinish);
        }

        private void TickOilEnding()
        {
            if (!OilEndingFinished && !host.MenuOpen && !SystemOpen)
                SetOilTime(DeviceSettings.ReduceMotion ? OilFinish : Mathf.Min(OilFinish, oilTime + UiTime.Delta));
        }

        // One pixel of the 224 x 208 cutaway spans three canvas units. The pipe drops
        // first, then the oil reaches the elbow and finally fills the surface tank.
        private void SetOilTime(float time)
        {
            oilTime = time;
            if (time <= 0 || DeviceSettings.ReduceMotion) oilStep = oilMeters = -1;
            float lower = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.18f, 2.5f, time));
            int length = Mathf.RoundToInt(106 * lower);
            oilTube.fillAmount = length / 106f;
            UiKit.TopLeft(oilTip, 92 * 3, (74 + length) * 3, 20 * 3, 9 * 3);
            bool pressure = ShownWell == 1;
            float elbow = pressure ? 3.04f : 3.6f;
            float tank = pressure ? 3.32f : 4.05f;
            int rise = Mathf.RoundToInt(145 * Mathf.InverseLerp(2.55f, elbow, time));
            UiKit.TopLeft(risingOil, 100 * 3, (181 - rise) * 3, 12, rise * 3);
            int across = Mathf.RoundToInt(78 * Mathf.InverseLerp(elbow, tank, time));
            UiKit.TopLeft(crossingOil, 100 * 3, 36 * 3, across * 3, 12);
            if (pressure)
            {
                // Reveal the central jet first. The outer drops separate at
                // its crest and fall in two waves. No screen flash or shake.
                float age = time - tank;
                float jet = Mathf.Min(Mathf.InverseLerp(0, .24f, age), Mathf.InverseLerp(1.31f, .88f, age));
                oilJet.fillAmount = DeviceSettings.ReduceMotion ? 0 : Mathf.Round(30 * jet) / 30;
                for (int i = 0; i < oilSpray.Length; ++i)
                {
                    float t = (age - .18f - .068f * (i / 2)) / .72f;
                    bool alive = !DeviceSettings.ReduceMotion && t > 0 && t < 1;
                    oilSpray[i].gameObject.SetActive(alive);
                    if (!alive) continue;
                    int dx = 4 + Mathf.RoundToInt((12 + (i * 13) % 24) * t);
                    int x = 178 + (i % 2 == 0 ? dx : -dx);
                    int y = 15 + Mathf.RoundToInt(27 * t * t - (18 + i % 5 * 3) * t * (1 - t));
                    int pixel = i % 3 == 0 ? 3 : 2;
                    UiKit.TopLeft(oilSpray[i], x * 3 - 2 * pixel, y * 3, 5 * pixel, 6 * pixel);
                }
            }
            else
            {
                for (int i = 0; i < wellLights.Length; ++i)
                    wellLights[i].gameObject.SetActive(time >= 3.68f + (i / 2) * .27f);
            }
            float fill = Mathf.InverseLerp(tank, pressure ? 3.88f : OilFinish, time);
            int scale = Mathf.Max(1000, Mathf.Max(ShownLitres, oilRecord?.steadyLitres ?? w.FirstOilLitres(0)));
            int height = Mathf.RoundToInt(26 * fill * ShownLitres / scale);
            oilYield.gameObject.SetActive(time >= tank);
            tankOil.gameObject.SetActive(height > 0);
            UiKit.TopLeft(tankOil, 164 * 3, (74 - height) * 3, 28 * 3, height * 3);
            oilBar.Set(time / OilFinish);
            int step = time < 2.5f ? 0 : time < OilFinish ? 1 : 2;
            if (step != oilStep)
            {
                oilStep = step;
                oilTitle.color = step == 2 ? Theme.Positive : Theme.Amber;
                oilTitle.text = loc.T(step == 0 ? "stage.oil_lower" : step == 1 ? "stage.oil_pump" : "stage.oil_success");
                oilReplay.SetText(loc.T(step == 2 ? "stage.oil_replay" : "tut.skip"));
                oilReplay.SetInteractable(!DeviceSettings.ReduceMotion);
                oilLamp.gameObject.SetActive(step == 2);
                if (step == 1) oilCaption.text = loc.T("toast.oil_field");
                if (step == 2) oilCaption.text = oilRecord != null ? loc.T("stage.oil_thanks") :
                    DigText("이전 광산 · 현재 기록", "Legacy mine · Current totals", "旧鉱山 · 現在の記録");
            }
            int meters = Mathf.RoundToInt(lower * (float)w.StageGoalDepth);
            if (step == 0 && oilMeters != meters)
            {
                oilMeters = meters;
                oilCaption.text = UiFmt.Length(meters) + " / " + UiFmt.Length(w.StageGoalDepth);
            }
        }

        private void CloseOilEnding()
        {
            if (!OilEndingOpen) return;
            oilRoot.gameObject.SetActive(false);
            Object.Destroy(oilRoot.gameObject);
            oilRoot = null;
            oilReplay = oilBack = null;
            oilRecord = null;
            oilLamp = null;
            oilTitle = oilCaption = null;
            oilTube = oilJet = null;
            oilBar = null;
            oilTip = risingOil = crossingOil = tankOil = null;
            if (hubRoot != null && !host.MenuOpen && !SystemOpen)
            {
                hubHiddenForSheet = false;
                hubRoot.gameObject.SetActive(true);
                RefreshHubUnlock();
            }
        }
    }

    // Draw once at the same pixel pitch as the surface painting. Only the
    // casing, intake and liquid layers move when the ending is replayed.
    internal static partial class MineArt
    {
        private static Sprite oilLandscape, oilSleeve, oilFoot, oilFountain, oilDrop;

        internal static Sprite OilFountain()
        {
            if (oilFountain != null) return oilFountain;
            var g = new Grid(34, 30);
            // A narrow column at the tank vent, with two curling crests.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 15; ++i)
                {
                    int x = 15 + side * i;
                    int y = 3 + (i - 9) * (i - 9) / 5;
                    g.Box(x, y, 3, i < 8 ? 6 : 3, 0xe46d2d);
                    g.Box(x, y, 3, 2, 0xffcf4d);
                    if (i >= 7 && i < 12) g.Dot(x + 1, y, 0xffef9d);
                }
            }
            for (int y = 0; y < 30; ++y)
            {
                int r = y < 5 ? 1 + y / 2 : y < 18 ? 4 : 3;
                g.Box(17 - r, y, 2 * r, 1, 0xe47a28);
                g.Box(18 - r, y, 2 * r - 2, 1, 0xffc344);
                if (y % 11 < 8) g.Box(16, y, 2, 1, 0xffef9d);
            }
            return oilFountain = g.Sprite("Oil fountain", 0);
        }

        internal static Sprite OilDrop()
        {
            if (oilDrop != null) return oilDrop;
            var g = new Grid(5, 6);
            g.Box(1, 1, 3, 5, 0xb55426);
            g.Box(0, 2, 5, 3, 0xe57a33);
            g.Box(1, 1, 3, 3, 0xffc744);
            g.Box(1, 1, 1, 2, 0xffef9d);
            g.Dot(2, 0, 0xffdf76);
            return oilDrop = g.Sprite("Oil droplet", 0);
        }

        internal static Sprite OilPanorama()
        {
            if (oilLandscape != null) return oilLandscape;
            var g = new Grid(224, 208);
            const int night = 0x171527, iron = 0x373246, rust = 0x985445;
            int[] sunset = {0x282952,0x413e71,0x704d82,0xb26080,0xec8768,0xffa561,0xffd888};
            for (int j = 0; j < sunset.Length; j++)
            {
                int y = j * 12;
                g.Box(0, y, 224, 12, sunset[j]);
                for (int i = 0; i < 20; i++) g.Box(g.Roll(224), y - g.Roll(3), 6 + g.Roll(19), 1, sunset[j]);
            }
            for (int j = 0; j < 35; j++) g.Dot(g.Roll(224), g.Roll(25), 0xf2d3b8);
            Spark(g, 34, 12, 1);
            Spark(g, 151, 17, 1);
            for (int j = -13; j <= 13; j++)
            {
                int half = (int)Mathf.Sqrt(169 - j*j);
                if (j != 4 && j != 8) g.Box(45 - half, 44 + j, 2 * half + 1, 1, 0xffeaad);
            }
            for (int layer = 0; layer < 3; layer++)
            {
                int tone = layer == 0 ? 0x9f576e : layer == 1 ? 0x654269 : 0x393355;
                for (int x = 0; x < 224; x++)
                {
                    int y = 54 + 9*layer + Mathf.RoundToInt(4*Mathf.Sin(x*.085f + layer*3) +
                        7*Mathf.Sin(x*.027f + layer) + 1.3f*Mathf.Sin(x*.27f));
                    g.Box(x, y, 1, 82-y, tone);
                }
            }
            for (int x = 1; x < 224; x += 5)
            {
                int h = 8 + g.Roll(17);
                for (int i = 0; i <= h; i++)
                {
                    int r = Mathf.Max(0, i / 4 - (i % 5 == 0 ? 1 : 0));
                    g.Box(x-r, 78-h+i, 2*r+1, 1, 0x24233f);
                }
            }

            // The cutaway shows a sequence of sediment bands leading to a
            // dark reservoir. A light edge separates the oil from the rock.
            int[] bands = {0x70463c,0x563844,0x442f40,0x332839,0x2a2336,0x221d30,0x1a1728};
            for (int j = 0; j < bands.Length; j++)
            for (int x = 0; x < 224; x++)
            {
                int y = 78 + j*19 + (j == 0 ? 0 : Mathf.RoundToInt(4*Mathf.Sin(x*.035f+j) + 2*Mathf.Sin(x*.073f)));
                g.Box(x, y, 1, 208-y, bands[j]);
                if (j > 0 && g.Roll(3) > 0) g.Box(x,y,1,1,0x674454);
            }
            for (int i = 0; i < 440; i++)
            {
                int x = g.Roll(224), y = 84 + g.Roll(124);
                g.Box(x,y,2+g.Roll(6),1+g.Roll(3),g.Roll(2) == 0 ? 0x35293a : 0x231e30);
            }
            for (int i = 0; i < 13; i++)
            {
                int x = g.Roll(218), y = 94 + g.Roll(70);
                for (int j = 0; j < 5; j++)
                {
                    int dx = x + g.Roll(7), dy = y + g.Roll(6);
                    g.Box(dx,dy,2,2,0x916050);
                    g.Dot(dx,dy,0xffc56e);
                }
            }
            for (int x = 35; x < 203; x++)
            {
                float u = (x-119) / 84f;
                int h = (int)(14 * Mathf.Sqrt(1-u*u));
                int y = 184 + Mathf.RoundToInt(2*Mathf.Sin(x*.12f)+2*Mathf.Sin(x*.04f));
                g.Box(x,y-h,1,2*h+1,0x10101d);
                g.Box(x,y-h,1,2,0x4b5e80);
                if (x % 13 < 9) g.Dot(x,y-h,0x7fbbbc);
            }
            for (int j = 0; j < 18; j++)
                g.Box(68 + g.Roll(97),178 + g.Roll(11),3 + g.Roll(8),1,0x263351);

            // The three depth labels sit on a ruler that shares its endpoints
            // with the moving intake.
            g.Box(36,78,1,107,0x96716a);
            for (int j = 0; j <= 10; j++)
            {
                int y = 78 + Mathf.RoundToInt(j*10.6f);
                g.Box(36,y,j%5 == 0 ? 9 : 4,1,0xe3b389);
                if (j % 5 == 0) g.Box(1,y-5,33,10,night);
            }
            g.Box(40,76,184,4,night);
            g.Box(40,77,184,1,0xd7905a);
            for (int x=40; x<224; x+=9) g.Box(x,80,7,2,0x422736);

            // Steel headframe, cable braces and the small pennant.
            for (int i = 0; i < 4; i++)
            {
                int x = 93 - i*4, y = 17 + i*15, width = 17 + i*8;
                g.Line(x,y,x-4,y+15,night,3);
                g.Line(x+width,y,x+width+4,y+15,night,3);
                g.Line(x,y,x+width+4,y+15,iron,2);
                g.Line(x+width,y,x-4,y+15,iron,2);
                g.Box(x-2,y,width+7,3,night);
                g.Box(x-2,y,width+7,1,rust);
            }
            g.Box(95,10,15,8,night);
            g.Box(97,12,11,4,0xffc357);
            g.Box(102,1,1,11,night);
            g.Box(103,2,11,5,0xd84e43);
            g.Box(103,2,11,1,0xffbd6f);
            g.Box(112,4,7,4,0xeb6340);
            g.Box(94,33,16,44,night);
            g.Box(96,34,12,43,0x70788b);
            g.Box(98,36,8,41,0x2a283b);
            g.Box(89,72,26,7,night);
            g.Box(91,73,22,4,0xe49149);
            g.Box(97,73,10,5,0x242639);

            // Elbow with a sight channel and a brass rimmed tank.
            g.Box(99,33,84,10,night);
            g.Box(99,34,82,7,0x8688a2);
            g.Box(99,36,81,4,0x202438);
            for (int x=118; x<=157; x+=17)
            {
                g.Box(x,31,5,14,night);
                g.Box(x+1,32,3,11,0xd38b4e);
            }
            g.Box(174,34,8,13,night);
            g.Box(176,36,4,14,0xe2a14a);
            g.Box(156,46,44,30,night);
            g.Box(158,46,40,28,0xb26540);
            g.Box(159,46,5,28,0xec944a);
            g.Box(160,43,36,4,night);
            g.Box(162,44,32,2,0xffca71);
            g.Box(162,46,32,30,night);
            g.Box(164,48,28,26,0x383348);
            for (int y=50; y<73; y+=5) g.Box(195,y,3,1,0xffc670);
            g.Box(154,74,48,3,night);
            g.Box(155,74,46,1,0xe0a468);
            // Weathered wood pump shed and illuminated panes.
            g.Box(48,62,23,14,night);
            g.Box(45,59,28,4,iron);
            g.Box(45,59,28,1,0xe39349);
            for (int x=51; x<67; x+=5) g.Box(x,65,4,5,0xffc665);
            oilLandscape = g.Sprite("First oil at sunset", 0);
            return oilLandscape;
        }

        internal static Sprite OilCasing()
        {
            if (oilSleeve != null) return oilSleeve;
            var g = new Grid(16,106);
            g.Box(1,0,14,106,0x121120);
            g.Box(2,0,12,106,0x748194);
            g.Box(3,0,1,106,0xc3d9d7);
            for (int y=3; y<105; y+=14)
            {
                g.Box(0,y,16,6,0x111023);
                g.Box(1,y+1,14,4,0xce7635);
                g.Box(1,y+1,14,1,0xffde7e);
                g.Dot(3,y+3,0xffde7e);
                g.Dot(12,y+3,0xffde7e);
            }
            g.Box(5,0,6,106,0x19172a);
            return oilSleeve = g.Sprite("Well casing",0);
        }

        internal static Sprite OilIntake()
        {
            if (oilFoot != null) return oilFoot;
            var g = new Grid(20,9);
            g.Box(0,0,20,6,0x171525);
            g.Box(1,1,18,4,0xe7943e);
            g.Box(1,1,18,1,0xffdc7a);
            for (int x=2; x<19; x+=4) g.Box(x,3,2,5,0x313245);
            g.Box(5,7,10,2,0x191621);
            return oilFoot = g.Sprite("Intake",0);
        }
    }
}
