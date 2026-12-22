using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>Stage transitions, office hub and shared state for the stage screens.</summary>
    public sealed partial class FrontEnd
    {
        private const float StageFade = 0.35f;
        /// <summary>The panel on the right between digs: this share of the screen's width, at any size or aspect.</summary>
        public const float HubShare = 0.384f;
        private const float HubActionWidth = StripWidth - 32f;

        // Keep the stage screens' initializers together in their original declaration order.
        private static readonly Vector2 SkillSpacing = new Vector2(296f, 192f);
        private const float SkillDetailZoom = .83f;
        private const float SkillLabelZoom = .59f;
        private const float SkillTile = 112f;
        private const float SkillRim = 5f;
        private static readonly Color SkillRimColor = MineArt.Paint(0xffc34b);
        private static readonly Color SkillDark = MineArt.Paint(MineArt.DisabledFace);
        private static readonly Color SkillTrack = MineArt.Paint(0x141721);
        private const float SkillCheckSize = 36f;
        private const float SkillCardWidth = 392f;
        private const float SkillCardHeight = 148f;

        private StagePhase stageSeen = StagePhase.Running;
        private bool stageBusy;
        private RectTransform fadeRoot;
        private CanvasGroup fadeGroup;
        private RectTransform hubRoot;
        /// <summary>Between digs, once the stage's depth is dug: pays for the next stage (null when there is nothing to pay).</summary>
        private UiKit.UiButton hubUnlock;
        private Text hubBalance, hubIncome, hubIncomeLabel;
        private Text officeStratum, officeDepth;
        private RectTransform officeReport, activityIcons;
        private Text haulCount, recoveryCount;
        private Image recoveryIcon, earningsIcon;
        private bool reportNames;
        private UiKit.Bar officeProgress;
        private float reportDelay;
        private int reportLayer, reportDepth, reportMining, reportHauling, reportRecovering;
        private System.Numerics.BigInteger reportIncome, reportWallet;
        private Text hubCrewCount;
        private UiKit.UiButton skillClose;
        private bool hubHiddenForSheet;
        private RectTransform skillRoot;
        private RectTransform skillField;
        /// <summary>What the drag moves and the wheel scales: the settings, rails and tiles (the shaft stays).</summary>
        private RectTransform skillView;
        private float skillZoom = 1f;
        /// <summary>A wheel step runs this long, eased, about the point it was turned at.</summary>
        private const float SkillZoomTime = 0.2f;
        private float skillZoomT = -1f;
        private float skillZoomFrom;
        private float skillZoomTo;
        private Vector2 skillZoomAnchor;
        private Vector2 skillZoomPosFrom;
        /// <summary>A click on a lock whose key is off screen glides the view to the key (skillPanT below zero: none).</summary>
        private const float SkillPanTime = 0.35f;
        private float skillPanT = -1f;
        private Vector2 skillPanFrom;
        private Vector2 skillPanTo;
        private Text skillMoney;
        private string skillMoneyShown;
        private SkillNode[] skillNodes;
        private SkillNeedLine[] skillNeedLines;
        private RectTransform skillCard;
        private Text skillCardTitle;
        private Text skillCardEffect;
        /// <summary>A locked card's price, dim, on a row of its own (the card grows by SkillCardPriceRow for it).</summary>
        private Text skillCardPrice;
        private bool skillCardTall;
        private const float SkillCardPriceRow = 28f;
        /// <summary>Grid steps: a need is drawn as a line only up to this distance (beyond, it would cross the web).</summary>
        private const float SkillNeedReach = 1.7f;
        /// <summary>The needed tile's rim flashes once this long when a waiting tile is pointed at or clicked.</summary>
        private const float SkillPulseTime = 0.6f;
        private UiKit.UiButton skillCardBuy;
        private SkillNode skillCardNode;
        /// <summary>The card was clicked open: it stays when the pointer leaves (a hovered one closes).</summary>
        private bool skillCardPinned;
        /// <summary>Seconds the pointer has been off both the card's tile and the card.</summary>
        private float skillCardAway;
        /// <summary>Time to cross the gap from a tile to its card before a hovered card closes.</summary>
        private const float SkillCardGrace = 0.25f;
        private float skillPoll;
        private Vector2 skillMid;
        private int skillCount;

        /// <summary>The chain's later tiles carry a numeral after the name: II for levels 6-10, III, IV.</summary>
        private static readonly string[] TierNumeral = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI" };
        /// <summary>The bought tile's bounce: scale 1 -> 1.08 -> 0.97 -> 1.02 -> 0.99 -> 1, at these seconds.</summary>
        private static readonly float[] BuyBeat = { 0f, 0.08f, 0.18f, 0.28f, 0.37f, 0.45f };
        private static readonly float[] BuyScale = { 1f, 1.08f, 0.97f, 1.02f, 0.99f, 1f };
        /// <summary>Where each rim bar starts (its pivot), going clockwise from the top centre.</summary>
        private static readonly Vector2[] BarAnchor =
        {
            new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 1f)
        };

        public bool StageHubOpen
        {
            get { return hubRoot != null; }
        }

        public bool SkillWebOpen
        {
            get { return notebookRoot != null || skillRoot != null; }
        }

        public bool StageResumesOpen
        {
            get { return hubRoot != null && w.StagePhase==StagePhase.Hub; }
        }

        /// <summary>Esc's target: the preparation screen has a full-screen page (skills, resumes) open over it.</summary>
        public bool StagePageOpen
        {
            get { return ShiftReportOpen || MarketOpen || BathhouseOpen || WorkshopOpen || StaffOpen || SkillWebOpen || resumeRoot != null || OilEndingOpen || RelicBookOpen || LampOpen; }
        }

        public bool StageFading
        {
            get { return stageBusy; }
        }

        /// <summary>Escape between digs: closes the card, then the web. True if it did something.</summary>
        public bool StageBack()
        {
            if (ShiftReportOpen) { CloseShiftReport(); return true; }
            if (PlacingCrewSign) { CancelCrewSign(); return true; }
            if (MarketOpen) { CloseMarket(); MineAudio.Cue("back"); return true; }
            if (BathhouseOpen) { CloseBathhouse(); MineAudio.Cue("back"); return true; }
            if (WorkshopOpen) { CloseWorkshop(); MineAudio.Cue("back"); return true; }
            if (StaffOpen)
            {
                if (TryBackFromStaffPromotion()) MineAudio.Cue("back");
                else CloseStaff();
                return true;
            }
            if (LampOpen)
            {
                CloseLamp();
            }
            else if (ColonyMapOpen)
            {
                CloseColonyMap();
            }
            else if (RelicBookOpen)
            {
                CloseRelicBook();
            }
            else if (OilEndingOpen)
            {
                if (examiningMine) EndOilInspection();
                else CloseOilEnding();
            }
            else if (resumeRoot != null)
            {
                if (HandleDrawBack()) return true;
                CloseResumes();
            }
            else if (skillCard != null && skillCard.gameObject.activeSelf)
            {
                CloseSkillCard();
            }
            else if (skillRoot != null)
            {
                CloseSkillWeb();
            }
            else if (notebookRoot != null) CloseNotebook();
            else
            { return false; }
            MineAudio.Cue("back");
            return true;
        }

        private void TickStageScreens(float dt)
        {
            if (!w.StageRules)
            { return; }
            if (Commuting) TickCommute(dt);
            TickStageStrip(Commuting ? 0f : dt);
            TickRelics(dt);
            TickColonyView(dt);
            TickExplorationView(dt);
            TickCrewOrders(dt);
            TickLanternRange(dt);
            TickParty(dt);
            if (w.StagePhase != stageSeen && !stageBusy)
            {
                stageSeen = w.StagePhase;
                if (stageSeen == StagePhase.Hub)
                {
                    // A worker-only shift can finish while the owner is comparing
                    // parts. Keep the same bench open and rebuild the office behind it.
                    if (WorkshopOpen) ShowHub();
                    else FadeThrough(ShowHub);
                }
                else if (hubRoot != null)
                {
                    // The dig was started from somewhere else (a script): the screen just goes.
                    HideHub();
                }
            }
            if (hubRoot != null)
            {
                TryOpenShiftReport();
                // A sheet, the main menu or a full-screen page opens over the buttons: they step aside while it is up.
                bool sheet = hud.Panels.Open != PanelId.None || SystemOpen || host.MenuOpen ||
                    (StagePageOpen && !StaffOpen && !BathhouseOpen && !MarketOpen && !ShiftReportOpen);
                if (sheet != hubHiddenForSheet)
                {
                    hubHiddenForSheet = sheet;
                    hubRoot.gameObject.SetActive(!sheet);
                    if (!sheet)
                    {
                        reportDelay = 0;
                        RefreshHubUnlock();
                    }
                }
                if (!sheet && !Commuting && !ShiftReportOpen)
                {
                    if (w.ContinuousMining) TickMineReport(dt);
                    TickOffice(dt);
                    if(pendingPromotionReview!=null) OpenPendingPromotion();
                }
            }
            if (OilEndingOpen) TickOilEnding();
            if (MarketOpen) TickMarket();
            if (BathhouseOpen) TickBathhouse(dt);
            if (WorkshopOpen) TickWorkshop(dt);
            TickResumes(dt);
            TickSkillScreens(dt);
        }

        // ------------------------------------------------------------------ fade

        /// <summary>To black, the change behind it, and back.</summary>
        private void FadeThrough(Action change)
        {
            stageBusy = true;
            if (fadeRoot == null)
            {
                fadeRoot = UiKit.Rect("StageFade", layer);
                UiKit.Stretch(fadeRoot, 0, 0, 0, 0);
                UiKit.OwnCanvas(fadeRoot, true);
                fadeGroup = fadeRoot.gameObject.AddComponent<CanvasGroup>();
                Image black = UiKit.Flat("Black", fadeRoot, Color.black);
                black.raycastTarget = true;
                UiKit.Stretch(black.rectTransform, 0, 0, 0, 0);
            }
            fadeRoot.gameObject.SetActive(true);
            fadeRoot.SetAsLastSibling();
            fadeGroup.alpha = 0f;
            UiMotion.Alpha(fadeGroup, 1f, StageFade, Ease.OutCubic, 0f, () =>
            {
                change();
                fadeRoot.SetAsLastSibling();
                UiMotion.Alpha(fadeGroup, 0f, StageFade, Ease.OutCubic, 0.08f, () =>
                {
                    fadeRoot.gameObject.SetActive(false);
                    stageBusy = false;
                });
            });
        }

        // ------------------------------------------------------------------ between digs

        // All three pages place money, the page title and the back action against the same screen anchors.
        private RectTransform StageHeader(RectTransform parent, string title, out Text balance)
        {
            RectTransform frame = UiKit.Rect("Stage header", parent);
            UiKit.TopStrip(frame, 0, 0, 0, 92);
            MineArt.Lintel(frame, !string.IsNullOrEmpty(title));
            RectTransform controls = UiKit.Rect("Controls", frame);
            UiKit.TopStrip(controls, 16, 16, 2, 70);
            Image coin = UiKit.Icon(controls, UiKit.Ic("coin"), 32, Color.white);
            UiKit.TopLeft(coin.rectTransform, 24, 19, 32, 32);
            balance = UiKit.Line(controls, UiFmt.Money(w.Wallet.BalanceCents), Theme.F24, Theme.Amber, TextAnchor.MiddleLeft);
            balance.name = "Balance";
            UiKit.TopLeft(balance.rectTransform, 66, 12, 176, 46);
            if (!string.IsNullOrEmpty(title))
            {
                Text heading = UiKit.Line(controls, title, Theme.F32, Theme.Bone, TextAnchor.MiddleCenter);
                UiKit.Center(heading.rectTransform, 0, 0, 400, 52);
            }
            return controls;
        }

        // The mine and the office share the same reading order and scale.
        private Text officeGoal, fieldGoal;

        private Text PlaceStageProgress(Image emblem, Text stage, Text depth, UiKit.Bar bar)
        {
            UiKit.TopLeft(emblem.rectTransform, 12, 12, 44, 44);
            stage.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.TopLeft(stage.rectTransform, 66, 3, 128, 32);
            UiKit.TopLeft(depth.rectTransform, 200, 6, StripBar, 30);
            UiKit.TopLeft(UiKit.BarRect(bar), 200, 38, StripBar, 14);
            var goal = FieldText(stage.transform.parent, "", 66, 33, 128, 26, Theme.F15, Theme.Amber);
            goal.name = "Oil objective";
            RefreshOilGoal(goal);
            return goal;
        }

        private void RefreshOilGoal(Text goal)
        {
            if (goal == null) return;
            goal.text = w.OilPipeInstalled ? DigText("송유 완료", "Oil flowing", "送油完了") :
                w.OilFieldReached ? DigText("지하 1,000 m", "1,000 m", "地下1,000 m") :
                DigText("유전 1,000 m", "Oil at 1,000 m", "油田 1,000 m");
            goal.color = w.OilPipeInstalled ? Theme.Positive : Theme.Amber;
        }

        private void SetStageDepth(Text depth, double reached)
        {
            depth.color = w.StageCleared ? Theme.Positive : Theme.Bone;
            if (w.ContinuousMining && w.OilFieldReached)
            {
                // Discovery already names the depth at the left of this gauge.
                depth.text = w.OilPipeInstalled ? "1,000" + UiFmt.Nb + "m" : "100%";
                return;
            }
            if (!w.ContinuousMining && w.StageCleared && w.NextStageUnlocked)
            {
                depth.text = NextPost();
                return;
            }
            string current = UiFmt.Length(reached), target = UiFmt.Length(w.StageGoalDepth);
            string metres = UiFmt.Nb + "m";
            if (current.EndsWith(metres, StringComparison.Ordinal) && target.EndsWith(metres, StringComparison.Ordinal))
                current = current.Substring(0, current.Length - metres.Length);
            depth.text = current + " / " + target;
            if (depth.preferredWidth > StripBar)
                depth.text = reached.ToString("0.#", CultureInfo.InvariantCulture) + " / " +
                    w.StageGoalDepth.ToString("0.#", CultureInfo.InvariantCulture) + UiFmt.Nb + "m";
        }

        private string CrewCountText()
        {
            return loc.F("stage.crew_count", UiFmt.Count(w.Crew.ActiveCount));
        }

        private void ShowHub()
        {
            HideHub();
            hud.Panels.Close();
            hud.SetStageHub(true);
            host.CameraCtl.FollowBiasPixels = 0f;
            host.CameraCtl.FrameHub(true);
            hubRoot = UiKit.Rect("StageHub", layer);
            UiKit.Stretch(hubRoot, 0, 0, 0, 0);
            UiKit.OwnCanvas(hubRoot, true);
            BuildOffice();

            RectTransform header = StageHeader(officeControls, null, out hubBalance);
            BuildOfficeControls(header);
            var topCenter = new Vector2(.5f, 1);
            RectTransform top = UiKit.Rect("Shift report", officeControls);
            UiKit.Place(top, topCenter, topCenter, topCenter, new Vector2(0, -Theme.Edge), new Vector2(StripWidth, StripHeight));
            MineArt.ShiftPlate(top, true).raycastTarget = true;
            Image emblem = MineArt.ShiftEmblem(top, UiKit.Ic(w.StageCleared ? "check" : "pickaxe"));
            var stage = UiKit.Bold(top, loc.F("stage.title", w.StageNumber), Theme.F18, Theme.Bone, TextAnchor.MiddleLeft);
            var depth = UiKit.Line(top, "", Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            var bar = UiKit.MakeBar(top, w.StageCleared ? Theme.Positive : Theme.Amber);
            MineArt.ShiftGauge(bar);
            officeGoal = PlaceStageProgress(emblem, stage, depth, bar);
            bar.Set(w.StageProgress);
            double reached = Math.Max(0, Math.Min(w.StageDeepMeters, w.StageGoalDepth));
            SetStageDepth(depth, Math.Floor(reached * 10.0) / 10.0);
            hubIncomeLabel = UiKit.Line(top, loc.T("stage.shift_income"), Theme.F18, Theme.Bone, TextAnchor.MiddleCenter);
            hubIncome = UiKit.Line(top, "", Theme.F18, Theme.Positive, TextAnchor.MiddleCenter);
            hubIncome.name = "ShiftIncome";
            hubHiddenForSheet = false;
            if (w.ContinuousMining)
            {
                officeStratum = stage;
                officeDepth = depth;
                officeProgress = bar;
                reportLayer = reportDepth = reportMining = reportHauling = reportRecovering = -1;
                reportIncome = reportWallet = -1;
                reportDelay = 0;
                officeReport = top;
                activityIcons = UiKit.Rect("Crew counters", top);
                UiKit.TopLeft(activityIcons, 426, 5, 222, 28);
                Image Symbol(Transform parent, string icon, int x, int y)
                {
                    var image = UiKit.Icon(parent, UiKit.Ic(icon), 26, Color.white);
                    image.raycastTarget = false;
                    UiKit.TopLeft(image.rectTransform, x, y, 26, 26);
                    return image;
                }
                Symbol(activityIcons, "pickaxe", 0, 1);
                Symbol(activityIcons, "backpack", 78, 1);
                recoveryIcon = Symbol(activityIcons, "heart", 156, 1);
                earningsIcon = Symbol(top, w.TimedShifts ? "clock" : "coin", 454, 33);
                officeWasOnShift = w.OnShift;
                officeClockSeconds = -1;
                haulCount = FieldText(activityIcons, "", 108, 0, 46, 28, Theme.F18, Theme.Bone);
                recoveryCount = FieldText(activityIcons, "", 186, 0, 46, 28, Theme.F18, Theme.Bone);
                hubIncomeLabel.name = "Office crew activity";
                foreach (Text value in new[] { hubIncomeLabel, hubIncome, haulCount, recoveryCount })
                {
                    value.resizeTextForBestFit = true;
                    value.resizeTextMinSize = 13;
                    value.resizeTextMaxSize = Theme.F18;
                }
                reportNames = false;
                TickMineReport(0);
                return;
            }
            RefreshHubSales();

            bool oil = w.FinalStage && (w.CanInstallOilPipe || w.OilPipeInstalled);
            // No pre-shift loadout. The desk explains both permanent upgrades.
            if (!oil && !w.CanUnlockNextStage && (w.StageNumber != 1 || w.StageCleared || w.StageRuns > 1)) return;
            var actions = UiKit.Rect("Shift actions", officeControls);
            UiKit.Place(actions, topCenter, topCenter, topCenter, new Vector2(0,-Theme.Edge-StripHeight-8),
                new Vector2(HubActionWidth, 52));
            if (oil)
            {
                hubOil = UiKit.Button(actions, UiKit.Ic("pickaxe"), "", Theme.F18, ButtonKind.Light, OpenOilEnding);
                UiKit.Stretch(hubOil.Rt, 0, 0, 0, 0);
                MineArt.ShiftButton(hubOil);
                RefreshHubUnlock();
            }
            else if (w.CanUnlockNextStage)
            {
                int next = w.StageNumber + 1;
                string price = loc.F("stage.unlock",next) + "   " + UiFmt.Money(w.StageUnlockCost(next));
                hubUnlock = UiKit.Button(actions,UiKit.Ic("lock"),price,Theme.F18,ButtonKind.Light,UnlockNextStage);
                UiKit.Stretch(hubUnlock.Rt, 0, 0, 0, 0);
                MineArt.ShiftButton(hubUnlock);
                RefreshHubUnlock();
            }
            else BuildSaleTip(actions);
        }

        private string CrewActivity(out int working, out int hauling)
        {
            CountCrewActivity(out working, out hauling);
            return CrewActivityText(working, hauling, w.RecoveringCrew);
        }

        private string CrewActivityText(int working, int hauling, int resting) =>
            ColonyText("작업 ", "Working ", "作業 ") + working +
            ColonyText("   운반 ", "   Hauling ", "   運搬 ") + hauling +
            (resting > 0 ? ColonyText("   회복 ", "   Resting ", "   回復 ") + resting : "");

        private void CountCrewActivity(out int working, out int hauling)
        {
            working = hauling = 0;
            foreach (var worker in w.Crew.Workers)
            {
                if (worker.Dismissing || worker.Dismissed || worker.StageOut || worker.StageHidden) continue;
                switch (worker.State)
                {
                    case WorkerState.ReturningToCamp:
                    case WorkerState.Selling:
                        ++hauling;
                        break;
                    case WorkerState.Stopped:
                    case WorkerState.Stuck:
                    case WorkerState.Idle:
                    case WorkerState.WaitingNearPlayer:
                        break;
                    default:
                        ++working;
                        break;
                }
            }
        }

        private void ShowReportNames(bool show)
        {
            if (show == reportNames) return;
            reportNames = show;
            PaintCrewReport();
            RefreshHubSales();
        }

        private void PaintCrewReport()
        {
            const float left = 200 + StripBar + 12;
            if (w.TimedShifts && !w.OnShift)
            {
                activityIcons.gameObject.SetActive(false);
                earningsIcon.enabled = false;
                hubIncomeLabel.alignment = hubIncome.alignment = TextAnchor.MiddleCenter;
                UiKit.TopLeft(hubIncomeLabel.rectTransform, left, 5, 260, 28);
                UiKit.TopLeft(hubIncome.rectTransform, left, 33, 260, 27);
                hubIncomeLabel.text = w.ShiftPending ? ColonyText("근무 종료", "Off duty", "勤務終了") :
                    ColonyText("근무 준비", "Before work", "出勤準備");
                return;
            }
            activityIcons.gameObject.SetActive(!reportNames);
            earningsIcon.enabled = !reportNames;
            hubIncomeLabel.alignment = hubIncome.alignment = reportNames ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            if (reportNames)
            {
                UiKit.TopLeft(hubIncomeLabel.rectTransform, left, 5, StripWidth - left - 12, 28);
                UiKit.TopLeft(hubIncome.rectTransform, left, 33, StripWidth - left - 12, 27);
                hubIncomeLabel.text = CrewActivityText(reportMining, reportHauling, reportRecovering);
                return;
            }
            int offset = reportRecovering > 0 ? 0 : 39;
            UiKit.TopLeft(activityIcons, 426 + offset, 5, 222, 28);
            UiKit.TopLeft(hubIncomeLabel.rectTransform, 456 + offset, 5, 46, 28);
            UiKit.TopLeft(hubIncome.rectTransform, 484, 33, 180, 27);
            hubIncomeLabel.text = UiFmt.Count(reportMining);
            haulCount.text = UiFmt.Count(reportHauling);
            recoveryIcon.enabled = recoveryCount.enabled = reportRecovering > 0;
            if (reportRecovering > 0) recoveryCount.text = UiFmt.Count(reportRecovering);
        }

        private void TickMineReport(float dt)
        {
            reportDelay -= dt;
            if (reportDelay > 0 && reportLayer == w.StageNumber && (hubOil != null || !w.CanInstallOilPipe)) return;
            reportDelay = .25f;
            int tenths = (int)Math.Floor(Math.Max(0d, w.StageDeepMeters) * 10);
            if (tenths != reportDepth || reportLayer != w.StageNumber)
            {
                reportLayer = w.StageNumber;
                reportDepth = tenths;
                officeStratum.text = loc.F("stage.title", reportLayer);
                SetStageDepth(officeDepth, tenths / 10d);
                officeProgress.Set(w.StageProgress);
            }
            CountCrewActivity(out int working, out int hauling);
            reportCrewGrowth = CanImproveCrew();
            bool staffed = w.Crew.ActiveCount > 0;
            if (observeCrew.Rt.gameObject.activeSelf != staffed) observeCrew.Rt.gameObject.SetActive(staffed);
            if (manageCrew.Rt.gameObject.activeSelf != staffed) manageCrew.Rt.gameObject.SetActive(staffed);
            reportFirstDraw = !reportCrewGrowth && (!staffed || (w.StageNumber == 1 && w.DrawCount == 0)) && w.CanDraw(0, 1);
            observeCrew.SetInteractable(w.Crew.ActiveCount > w.RecoveringCrew);
            if (working != reportMining || hauling != reportHauling || w.RecoveringCrew != reportRecovering)
            {
                reportMining = working;
                reportHauling = hauling;
                reportRecovering = w.RecoveringCrew;
                PaintCrewReport();
            }
            if (reportWallet != w.Wallet.BalanceCents || reportIncome != w.StageEarnedCents ||
                (w.TimedShifts && officeClockSeconds != (int)Math.Ceiling(w.ShiftRemaining)))
                RefreshHubSales();

            // The crew can find the oil while the owner stays at the desk.
            // Add the action in place, without dismissing a worker or page.
            if (hubOil == null && w.FinalStage && (w.CanInstallOilPipe || w.OilPipeInstalled))
            {
                var actions = UiKit.Rect("Oil pipe", officeControls);
                var pivot = new Vector2(.5f, 1);
                UiKit.Place(actions, pivot, pivot, pivot, new Vector2(0, -Theme.Edge-StripHeight-8),
                    new Vector2(HubActionWidth, 52));
                hubOil = UiKit.Button(actions, UiKit.Ic("pickaxe"), "", Theme.F18, ButtonKind.Light, OpenOilEnding);
                UiKit.Stretch(hubOil.Rt, 0, 0, 0, 0);
                MineArt.ShiftButton(hubOil);
                RefreshHubUnlock();
            }
        }

        private void HideHub()
        {
            HideShiftReport();
            pendingPromotionReview=null;
            CloseMarket();
            CloseBathhouse();
            CloseRelicBook();
            CloseOilEnding();
            hubOil = null;
            CloseStaff();
            CloseSkillWeb();
            CloseNotebook();
            CloseResumes();
            if (hubRoot == null)
            { return; }
            hubRoot.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(hubRoot.gameObject);
            officeActors = null;
            officeRoom = officeControls = null;
            hud.SetStageHub(false);
            host.CameraCtl.FrameHub(false);
            host.CameraCtl.FollowBiasPixels = 0f;
            hubRoot = null;
            System.Array.Clear(officeProps, 0, officeProps.Length);
            officeLesson = null;
            hubRelicCount = null;
            hubUnlock = null;
            hubBalance = hubIncome = hubIncomeLabel = null;
            observeCrew = manageCrew = null;
            officeStratum = officeDepth = null;
            officeReport = activityIcons = null;
            haulCount = recoveryCount = null;
            recoveryIcon = earningsIcon = null;
            officeProgress = null;
            hubCrewCount = null;
        }

        private void RefreshHubSales()
        {
            if (hubIncome == null) return;
            hubBalance.text = UiFmt.Money(w.Wallet.BalanceCents);
            if (w.ContinuousMining)
            {
                reportWallet = w.Wallet.BalanceCents;
                reportIncome = w.StageEarnedCents;
                if (w.TimedShifts)
                {
                    officeClockSeconds = (int)Math.Ceiling(w.ShiftRemaining);
                    hubIncome.text = ShiftDayLabel() + "    " + UiFmt.Clock(officeClockSeconds);
                    hubIncome.color = w.OnShift && officeClockSeconds <= 10 ? Theme.Amber : Theme.Info;
                    return;
                }
                hubIncome.text = (reportNames ? loc.T("stage.shift_income") + "   " : "") + "+" + UiFmt.Money(reportIncome);
                hubIncome.color = reportIncome > 0 ? Theme.Positive : Theme.Mid;
                return;
            }
            hubIncome.text = "+" + UiFmt.Money(w.StageEarnedCents);
            hubIncome.color = w.StageEarnedCents > 0 ? Theme.Positive : Theme.Mid;
            const float left = 200 + StripBar + 12, width = StripWidth - left - 16;
            float amountWidth = Mathf.Ceil(hubIncome.preferredWidth);
            float labelWidth = Mathf.Ceil(hubIncomeLabel.preferredWidth);
            float spare = width - labelWidth - amountWidth - 12;
            if (spare < 0)
            {
                UiKit.TopLeft(hubIncomeLabel.rectTransform, left, 6, width, 26);
                UiKit.TopLeft(hubIncome.rectTransform, left, 32, width, 28);
            }
            else
            {
                float x = left + Mathf.Floor(spare * .5f);
                UiKit.TopLeft(hubIncomeLabel.rectTransform, x, 0, labelWidth, StripHeight);
                UiKit.TopLeft(hubIncome.rectTransform, x + labelWidth + 12, 0, amountWidth, StripHeight);
            }
        }

        /// <summary>The unlock button can be pressed only with the price in hand (skills bought in between change that).</summary>
        private void RefreshHubUnlock()
        {
            if (hubBalance != null) hubBalance.text = UiFmt.Money(w.Wallet.BalanceCents);
            if (hubCrewCount != null) hubCrewCount.text = UiFmt.Count(w.Crew.ActiveCount);
            if (hubOil != null) RefreshOilAction();
            if (hubUnlock == null)
            { return; }
            bool canUnlock = w.Wallet.BalanceCents >= w.StageUnlockCost(w.StageNumber + 1);
            hubUnlock.SetIcon(UiKit.Ic(canUnlock ? "pickaxe" : "lock"));
            hubUnlock.SetInteractable(canUnlock);
        }

        private void UnlockNextStage()
        {
            if (stageBusy || !w.UnlockNextStage())
            { return; }
            MineAudio.Cue("upgrade");
            // Paid: the screen is drawn again with the dig button now going down into the new stage.
            ShowHub();
        }

        /// <summary>For probes and shots. 0 skills, 1 dig, 2 resumes, 3 main, 4 relics.</summary>
        public RectTransform StageHubRect(int which)
        {
            if ((uint)which >= officeProps.Length || officeProps[which] == null) return null;
            return officeProps[which].isActiveAndEnabled ? officeProps[which].Bounds : null;
        }

        /// <summary>For probes: the button that pays for the next stage (null when it is not shown).</summary>
        public RectTransform StageUnlockRect
        {
            get { return hubRoot != null && hubRoot.gameObject.activeInHierarchy && hubUnlock != null ? hubUnlock.Rt : null; }
        }

        public RectTransform StageEndRect
        {
            get { return stripRoot != null && stripRoot.gameObject.activeSelf ? stripEnd.Rt : null; }
        }

        /// <summary>0 skills, 1 dig, 2 resumes, 3 main, 4 relics.</summary>
        public void StageHubPress(int which)
        {
            var target = StageHubRect(which);
            if (target != null) target.GetComponent<Button>().onClick.Invoke();
        }
    }

    /// <summary>On the skill web's root: drags (from anywhere in it) and the wheel, handed to the front end.</summary>
    public sealed class SkillPanZoom : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler
    {
        public Action<Vector2> Drag;
        public Action<Vector2, float> Wheel;

        public void OnBeginDrag(PointerEventData eventData)
        {
            MineAudio.Cue("paper");
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Drag != null)
            {
                Drag(eventData.delta);
            }
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (Wheel != null)
            {
                Wheel(eventData.position, eventData.scrollDelta.y);
            }
        }
    }
}
